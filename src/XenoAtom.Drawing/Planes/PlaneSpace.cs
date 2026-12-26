// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Planes;

/// <summary>One vertex of a clipped or split plane polygon in target coordinates.</summary>
/// <param name="X">The x coordinate in target space.</param>
/// <param name="Y">The y coordinate in target space.</param>
/// <param name="IsCut">Whether the outgoing edge from this vertex to the next one is an internal cut where a plane was split.</param>
internal readonly record struct PlaneVertex(double X, double Y, bool IsCut);

/// <summary>One convex piece of a plane in back-to-front painter's order.</summary>
/// <param name="PlaneId">The caller-supplied identifier of the plane.</param>
/// <param name="Order">The zero-based recording order of the plane in the space.</param>
/// <param name="VertexStart">Start index in <see cref="PlaneSpace.Vertices"/>.</param>
/// <param name="VertexCount">Number of vertices in the convex polygon (at least 3).</param>
/// <param name="Bounds">Bounding box of the piece in target coordinates.</param>
/// <param name="IsBackFacing">Whether the back face of the plane is shown.</param>
internal readonly record struct PlanePiece(int PlaneId, int Order, int VertexStart, int VertexCount, RectF64 Bounds, bool IsBackFacing);

/// <summary>
/// Clips flat planes in homogeneous space (<c>w &gt; 0</c> and target bounds), splits planes that cross, and sorts all pieces
/// from back to front with coplanar planes kept in recording order. Reusable without managed allocations in the steady state.
/// </summary>
internal sealed class PlaneSpace
{
    /// <summary>The maximum number of visible planes in one space that are split against each other.</summary>
    public const int MaxSplitPlanes = 256;

    /// <summary>The maximum total number of polygon pieces created while splitting a space.</summary>
    public const int MaxPieces = 16_384;

    private const double MinWRatio = 1e-9;
    private const double CoplanarTolerance = 1e-12;
    private const double SingularTolerance = 1.0 / (1L << 48);
    private const int MaxSplitterCandidates = 16;

    private UnsafeList<InputPlane> _inputs = new();
    private UnsafeList<ClippedPlane> _planes = new();
    private UnsafeList<PlaneVertex> _vertices = new();
    private UnsafeList<Polygon> _polygons = new();
    private UnsafeList<PlanePiece> _output = new();

    // Scratch buffers reused across calls so steady-state frames allocate nothing.
    private UnsafeList<LocalVertex> _localA = new(12);
    private UnsafeList<LocalVertex> _localB = new(12);
    private UnsafeList<PlaneVertex> _clippedVertices = new(12);
    private UnsafeList<PlaneVertex> _splitFront = new(16);
    private UnsafeList<PlaneVertex> _splitBack = new(16);
    private UnsafeList<double> _splitDistances = new(16);
    private UnsafeList<sbyte> _splitSides = new(16);

    // Connected-component and iterative BSP buffers.
    private UnsafeList<byte> _visited = new();
    private UnsafeList<int> _queue = new();
    private UnsafeList<int> _componentBuffer = new();
    private UnsafeList<int> _polyPool = new();
    private UnsafeList<int> _backScratch = new();
    private UnsafeList<int> _coplanarScratch = new();
    private UnsafeList<int> _frontScratch = new();
    private UnsafeList<BspFrame> _bspStack = new();
    private UnsafeList<SortEntry> _sortScratch = new();

    private double _originX;
    private double _originY;

    /// <summary>Gets whether splitting was skipped or cut short by <see cref="MaxSplitPlanes"/> or <see cref="MaxPieces"/>.</summary>
    public bool WasSplitLimited { get; private set; }

    /// <summary>Gets the resulting convex pieces in back-to-front painter's order.</summary>
    public ReadOnlySpan<PlanePiece> Pieces => _output.AsSpan();

    /// <summary>Gets the flat vertex buffer referenced by <see cref="Pieces"/>.</summary>
    public ReadOnlySpan<PlaneVertex> Vertices => _vertices.AsSpan();

    /// <summary>Gets the vertices of one piece.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<PlaneVertex> GetVertices(in PlanePiece piece) => _vertices.AsSpan().Slice(piece.VertexStart, piece.VertexCount);

    /// <summary>Resets the space for reuse without releasing its backing buffers.</summary>
    public void Clear()
    {
        _inputs.Clear();
        _planes.Clear();
        _vertices.Clear();
        _polygons.Clear();
        _output.Clear();
        _polyPool.Clear();
        _bspStack.Clear();
        WasSplitLimited = false;
    }

    /// <summary>Adds a plane to the space in recording order.</summary>
    /// <param name="id">Caller-defined identifier returned on each output piece.</param>
    /// <param name="bounds">The bounded rectangle on the plane at <c>z = 0</c>.</param>
    /// <param name="transform">The 4×4 matrix from plane coordinates to target homogeneous coordinates.</param>
    /// <param name="isBackHidden">Whether the plane is omitted when its back face is shown.</param>
    public void Add(int id, RectF64 bounds, in Matrix4x4F64 transform, bool isBackHidden = false)
        => _inputs.Add(new InputPlane(id, _inputs.Count, bounds, transform, isBackHidden));

    /// <summary>
    /// Clips a single plane against <c>w &gt; 0</c> and <paramref name="target"/> without sorting or splitting.
    /// Useful for planes recorded outside of a space.
    /// </summary>
    public bool TryClipSinglePlane(int id, RectF64 bounds, in Matrix4x4F64 transform, bool isBackHidden, RectF64 target, out PlanePiece piece)
    {
        Clear();
        if (!IsValidTarget(target))
        {
            piece = default;
            return false;
        }

        _originX = (target.Left + target.Right) * 0.5;
        _originY = (target.Top + target.Bottom) * 0.5;
        if (!TryClipPlane(new InputPlane(id, 0, bounds, transform, isBackHidden), target, out var polygonIndex))
        {
            piece = default;
            return false;
        }

        EmitPolygon(polygonIndex);
        piece = _output[0];
        return true;
    }

    /// <summary>Clips all added planes against <c>w &gt; 0</c> and <paramref name="target"/>, splits crossing planes, and sorts back to front.</summary>
    public void Build(RectF64 target)
    {
        _planes.Clear();
        _vertices.Clear();
        _polygons.Clear();
        _output.Clear();
        _polyPool.Clear();
        _bspStack.Clear();
        WasSplitLimited = false;

        if (!IsValidTarget(target) || _inputs.Count == 0)
        {
            return;
        }

        _originX = (target.Left + target.Right) * 0.5;
        _originY = (target.Top + target.Bottom) * 0.5;

        var inputs = _inputs.AsSpan();
        for (var i = 0; i < inputs.Length; i++)
        {
            TryClipPlane(inputs[i], target, out _);
        }

        var visibleCount = _polygons.Count;
        if (visibleCount == 0)
        {
            return;
        }

        if (visibleCount == 1)
        {
            EmitPolygon(0);
            return;
        }

        // Above the plane-splitting limit, sort only by centroid depth and recording order.
        if (visibleCount > MaxSplitPlanes)
        {
            WasSplitLimited = true;
            EmitSortedByCentroid(0, visibleCount, fromPool: false);
            return;
        }

        // Partition visible planes into connected components by 2D bounding-box overlap so disjoint cards never split each other.
        _visited.Clear();
        for (var i = 0; i < visibleCount; i++)
        {
            _visited.Add(0);
        }

        var visited = _visited.AsSpan();
        for (var seed = 0; seed < visibleCount; seed++)
        {
            if (visited[seed] != 0)
            {
                continue;
            }

            _queue.Clear();
            _componentBuffer.Clear();
            visited[seed] = 1;
            _queue.Add(seed);

            var head = 0;
            while (head < _queue.Count)
            {
                var current = _queue[head++];
                _componentBuffer.Add(current);
                var currentBounds = _polygons[current].Bounds;
                for (var other = 0; other < visibleCount; other++)
                {
                    if (visited[other] == 0 && BoundsOverlap(currentBounds, _polygons[other].Bounds))
                    {
                        visited[other] = 1;
                        _queue.Add(other);
                    }
                }
            }

            if (_componentBuffer.Count == 1)
            {
                EmitPolygon(_componentBuffer[0]);
                continue;
            }

            var start = _polyPool.Count;
            for (var i = 0; i < _componentBuffer.Count; i++)
            {
                _polyPool.Add(_componentBuffer[i]);
            }

            RunBsp(start, _componentBuffer.Count);
        }
    }

    private void RunBsp(int rootStart, int rootCount)
    {
        _bspStack.Clear();
        _bspStack.Add(new BspFrame(rootStart, rootCount, 0, false));

        while (_bspStack.Count > 0)
        {
            var top = _bspStack.Count - 1;
            var frame = _bspStack[top];
            _bspStack.RemoveAt(top);

            if (frame.Count <= 0)
            {
                continue;
            }

            if (frame.Count == 1)
            {
                EmitPolygon(_polyPool[frame.Start]);
                continue;
            }

            if (frame.IsEmit)
            {
                EmitSortedCoplanar(frame.Start, frame.Count);
                continue;
            }

            if (frame.Depth >= MaxSplitPlanes)
            {
                WasSplitLimited = true;
                EmitSortedByCentroid(frame.Start, frame.Count, fromPool: true);
                continue;
            }

            var splitterSlot = ChooseSplitter(frame.Start, frame.Count);
            var splitterPolyIndex = _polyPool[frame.Start + splitterSlot];
            var splitterPlaneIndex = _polygons[splitterPolyIndex].PlaneIndex;
            var splitterPlane = _planes[splitterPlaneIndex];

            _backScratch.Clear();
            _coplanarScratch.Clear();
            _frontScratch.Clear();
            _coplanarScratch.Add(splitterPolyIndex);

            for (var i = 0; i < frame.Count; i++)
            {
                if (i == splitterSlot)
                {
                    continue;
                }

                var polyIndex = _polyPool[frame.Start + i];
                var poly = _polygons[polyIndex];
                if (poly.PlaneIndex == splitterPlaneIndex)
                {
                    _coplanarScratch.Add(polyIndex);
                    continue;
                }

                // Only check the piece budget when a split is actually needed; never exceed MaxPieces and never flag a limit unless a split is skipped.
                var canSplit = _polygons.Count + 2 <= MaxPieces;
                var classification = ClassifyAndSplit(polyIndex, splitterPlane, canSplit, out var backPolyIndex, out var frontPolyIndex);
                switch (classification)
                {
                    case SplitResult.Coplanar:
                        _coplanarScratch.Add(polyIndex);
                        break;
                    case SplitResult.Back:
                        _backScratch.Add(polyIndex);
                        break;
                    case SplitResult.Front:
                        _frontScratch.Add(polyIndex);
                        break;
                    case SplitResult.Split:
                        _backScratch.Add(backPolyIndex);
                        _frontScratch.Add(frontPolyIndex);
                        break;
                    case SplitResult.BudgetExceeded:
                        WasSplitLimited = true;
                        var side = ClassifyCentroid(polyIndex, splitterPlane);
                        if (side < 0)
                        {
                            _backScratch.Add(polyIndex);
                        }
                        else if (side > 0)
                        {
                            _frontScratch.Add(polyIndex);
                        }
                        else
                        {
                            _coplanarScratch.Add(polyIndex);
                        }
                        break;
                }
            }

            // Push front, then coplanar, then back so popping executes back -> coplanar -> front (painter's order).
            if (_frontScratch.Count > 0)
            {
                var frontStart = AppendPool(_frontScratch.AsSpan());
                _bspStack.Add(new BspFrame(frontStart, _frontScratch.Count, frame.Depth + 1, false));
            }

            var coplanarStart = AppendPool(_coplanarScratch.AsSpan());
            _bspStack.Add(new BspFrame(coplanarStart, _coplanarScratch.Count, frame.Depth, true));

            if (_backScratch.Count > 0)
            {
                var backStart = AppendPool(_backScratch.AsSpan());
                _bspStack.Add(new BspFrame(backStart, _backScratch.Count, frame.Depth + 1, false));
            }
        }
    }

    private int ChooseSplitter(int start, int count)
    {
        if (count <= 2)
        {
            return 0;
        }

        // Ceiling division ensures at most MaxSplitterCandidates candidates are inspected.
        var step = Math.Max(1, (count + MaxSplitterCandidates - 1) / MaxSplitterCandidates);
        var bestSlot = 0;
        var bestSplits = int.MaxValue;
        var bestBalance = int.MaxValue;
        var bestOrder = int.MaxValue;

        for (var slot = 0; slot < count; slot += step)
        {
            var candPoly = _polygons[_polyPool[start + slot]];
            var candPlane = _planes[candPoly.PlaneIndex];
            int splits = 0, back = 0, front = 0;

            for (var i = 0; i < count; i++)
            {
                if (i == slot)
                {
                    continue;
                }

                var otherPoly = _polygons[_polyPool[start + i]];
                if (otherPoly.PlaneIndex == candPoly.PlaneIndex)
                {
                    continue;
                }

                switch (ClassifyPolygon(otherPoly, candPlane))
                {
                    case SplitResult.Back:
                        back++;
                        break;
                    case SplitResult.Front:
                        front++;
                        break;
                    case SplitResult.Split:
                        splits++;
                        back++;
                        front++;
                        break;
                }
            }

            var balance = Math.Abs(front - back);
            if (splits < bestSplits
                || (splits == bestSplits && balance < bestBalance)
                || (splits == bestSplits && balance == bestBalance && candPlane.Order < bestOrder))
            {
                bestSplits = splits;
                bestBalance = balance;
                bestOrder = candPlane.Order;
                bestSlot = slot;
                if (splits == 0 && balance <= 1)
                {
                    break;
                }
            }
        }

        return bestSlot;
    }

    private SplitResult ClassifyPolygon(in Polygon poly, in ClippedPlane splitter)
    {
        var plane = _planes[poly.PlaneIndex];
        var vertices = _vertices.AsSpan().Slice(poly.VertexStart, poly.VertexCount);
        ComputeDistances(vertices, plane, splitter, out var polyEps, out var minDist, out var maxDist);
        if (maxDist <= polyEps && minDist >= -polyEps)
        {
            return SplitResult.Coplanar;
        }
        if (maxDist <= polyEps)
        {
            return SplitResult.Back;
        }
        if (minDist >= -polyEps)
        {
            return SplitResult.Front;
        }
        return SplitResult.Split;
    }

    private int ClassifyCentroid(int polyIndex, in ClippedPlane splitter)
    {
        var poly = _polygons[polyIndex];
        var plane = _planes[poly.PlaneIndex];
        ComputeCentroid(poly, out var cx, out var cy);
        var scale = EvaluateDepthDifference(cx, cy, plane, splitter, 1.0, out var distance);
        if (!double.IsFinite(distance))
        {
            scale = EvaluateDepthDifference(cx, cy, plane, splitter, 0.25, out distance);
        }
        if (!double.IsFinite(distance))
        {
            return ClassifyInfinite(cx, cy, plane, splitter);
        }
        var eps = Math.Max(Math.Max(scale, plane.CErrorScale + splitter.CErrorScale) * CoplanarTolerance, double.Epsilon);
        return distance > eps ? 1 : distance < -eps ? -1 : 0;
    }

    private SplitResult ClassifyAndSplit(int polyIndex, in ClippedPlane splitter, bool canSplit, out int backPolyIndex, out int frontPolyIndex)
    {
        backPolyIndex = -1;
        frontPolyIndex = -1;

        var poly = _polygons[polyIndex];
        var plane = _planes[poly.PlaneIndex];
        var count = poly.VertexCount;
        var vertices = _vertices.AsSpan().Slice(poly.VertexStart, count);

        // Compute all vertex distances with a single common scale factor and one polygon-wide tolerance.
        ComputeDistances(vertices, plane, splitter, out var polyEps, out var minDist, out var maxDist);

        if (maxDist <= polyEps && minDist >= -polyEps)
        {
            return SplitResult.Coplanar;
        }
        if (maxDist <= polyEps)
        {
            return SplitResult.Back;
        }
        if (minDist >= -polyEps)
        {
            return SplitResult.Front;
        }

        if (!canSplit)
        {
            return SplitResult.BudgetExceeded;
        }

        // Once the polygon is confirmed to cross the splitter beyond tolerance, split along the exact d(x, y) = 0 line using exact sign
        // so the two halves partition the polygon cleanly with zero overlap and identical shared cut endpoints.
        _splitSides.Clear();
        var distances = _splitDistances.AsSpan();
        for (var i = 0; i < count; i++)
        {
            var d = distances[i];
            _splitSides.Add(d > 0 ? (sbyte)1 : d < 0 ? (sbyte)-1 : (sbyte)0);
        }

        _splitFront.Clear();
        _splitBack.Clear();
        var sides = _splitSides.AsSpan();

        for (var i = 0; i < count; i++)
        {
            var next = i + 1 == count ? 0 : i + 1;
            var v0 = vertices[i];
            var v1 = vertices[next];
            var s0 = sides[i];
            var s1 = sides[next];
            var isCut = v0.IsCut;

            // Emit v0 into the half-space(s) it belongs to before any split intersection on edge v0 -> v1.
            if (s0 >= 0)
            {
                _splitFront.Add(new PlaneVertex(v0.X, v0.Y, s0 == 0 && s1 < 0 ? true : isCut));
            }
            if (s0 <= 0)
            {
                _splitBack.Add(new PlaneVertex(v0.X, v0.Y, s0 == 0 && s1 > 0 ? true : isCut));
            }

            if (s0 > 0 && s1 < 0)
            {
                var hit = IntersectSplitEdge(v0, distances[i], v1, distances[next]);
                _splitFront.Add(new PlaneVertex(hit.X, hit.Y, true));
                _splitBack.Add(new PlaneVertex(hit.X, hit.Y, isCut));
            }
            else if (s0 < 0 && s1 > 0)
            {
                // Pass the front vertex first in both halves so both receive bit-identical coordinates.
                var hit = IntersectSplitEdge(v1, distances[next], v0, distances[i]);
                _splitFront.Add(new PlaneVertex(hit.X, hit.Y, isCut));
                _splitBack.Add(new PlaneVertex(hit.X, hit.Y, true));
            }
        }

        var frontValid = PreparePolygonFromScratch(ref _splitFront);
        var backValid = PreparePolygonFromScratch(ref _splitBack);

        if (frontValid && backValid)
        {
            frontPolyIndex = CommitPolygonFromScratch(poly.PlaneIndex, _splitFront.AsSpan());
            backPolyIndex = CommitPolygonFromScratch(poly.PlaneIndex, _splitBack.AsSpan());
            return SplitResult.Split;
        }
        if (frontValid)
        {
            return SplitResult.Front;
        }
        if (backValid)
        {
            return SplitResult.Back;
        }

        return ClassifyCentroid(polyIndex, splitter) >= 0 ? SplitResult.Front : SplitResult.Back;
    }

    private void ComputeDistances(
        ReadOnlySpan<PlaneVertex> vertices,
        in ClippedPlane polyPlane,
        in ClippedPlane splitter,
        out double polyEps,
        out double minDist,
        out double maxDist)
    {
        var scaleFactor = 1.0;
        var maxScale = Math.Max(polyPlane.CErrorScale, splitter.CErrorScale);
        var needRescale = false;

        _splitDistances.Clear();
        for (var i = 0; i < vertices.Length; i++)
        {
            var vScale = EvaluateDepthDifference(vertices[i].X, vertices[i].Y, polyPlane, splitter, 1.0, out var d);
            if (!double.IsFinite(d))
            {
                needRescale = true;
                break;
            }
            if (vScale > maxScale)
            {
                maxScale = vScale;
            }
            _splitDistances.Add(d);
        }

        if (needRescale)
        {
            // Apply a single common scale factor to all vertices so split interpolation stays geometrically exact.
            scaleFactor = 0.25;
            maxScale = Math.Max(polyPlane.CErrorScale, splitter.CErrorScale) * scaleFactor;
            _splitDistances.Clear();
            for (var i = 0; i < vertices.Length; i++)
            {
                var vScale = EvaluateDepthDifference(vertices[i].X, vertices[i].Y, polyPlane, splitter, scaleFactor, out var d);
                if (!double.IsFinite(d))
                {
                    var infSide = ClassifyInfinite(vertices[i].X, vertices[i].Y, polyPlane, splitter);
                    d = infSide > 0 ? double.MaxValue * 0.25 : infSide < 0 ? -double.MaxValue * 0.25 : 0;
                    vScale = Math.Abs(d);
                }
                if (vScale > maxScale)
                {
                    maxScale = vScale;
                }
                _splitDistances.Add(d);
            }
        }

        polyEps = Math.Max(maxScale * CoplanarTolerance, double.Epsilon);
        var span = _splitDistances.AsSpan();
        minDist = span[0];
        maxDist = span[0];
        for (var i = 1; i < span.Length; i++)
        {
            if (span[i] < minDist) minDist = span[i];
            if (span[i] > maxDist) maxDist = span[i];
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private double EvaluateDepthDifference(
        double x, double y,
        in ClippedPlane polyPlane,
        in ClippedPlane splitter,
        double factor,
        out double distance)
    {
        var px = x - _originX;
        var py = y - _originY;

        var p1x = polyPlane.A * factor * px;
        var p1y = polyPlane.B * factor * py;
        var c1 = polyPlane.C * factor;
        var z1 = p1x + p1y + c1;

        var p2x = splitter.A * factor * px;
        var p2y = splitter.B * factor * py;
        var c2 = splitter.C * factor;
        var z2 = p2x + p2y + c2;

        distance = z1 - z2;
        var s1 = Math.Abs(p1x) + Math.Abs(p1y) + Math.Abs(c1);
        var s2 = Math.Abs(p2x) + Math.Abs(p2y) + Math.Abs(c2);
        return Math.Max(s1, s2);
    }

    private int ClassifyInfinite(double x, double y, in ClippedPlane polyPlane, in ClippedPlane splitter)
    {
        var px = x - _originX;
        var py = y - _originY;
        var z1 = polyPlane.A * px + polyPlane.B * py + polyPlane.C;
        var z2 = splitter.A * px + splitter.B * py + splitter.C;
        if (double.IsPositiveInfinity(z1) && !double.IsPositiveInfinity(z2) && !double.IsNaN(z2)) return 1;
        if (double.IsNegativeInfinity(z1) && !double.IsNegativeInfinity(z2) && !double.IsNaN(z2)) return -1;
        if (double.IsPositiveInfinity(z2) && !double.IsPositiveInfinity(z1) && !double.IsNaN(z1)) return -1;
        if (double.IsNegativeInfinity(z2) && !double.IsNegativeInfinity(z1) && !double.IsNaN(z1)) return 1;
        return 0;
    }

    private static bool PreparePolygonFromScratch(ref UnsafeList<PlaneVertex> scratch)
    {
        DeduplicateVertices(ref scratch);
        if (scratch.Count < 3)
        {
            return false;
        }

        var twoArea = ComputeSignedDoubleArea(scratch.AsSpan());
        return double.IsFinite(twoArea) && twoArea != 0;
    }

    private int CommitPolygonFromScratch(int planeIndex, ReadOnlySpan<PlaneVertex> span)
    {
        var vertexStart = _vertices.Count;
        double minX = span[0].X, maxX = span[0].X, minY = span[0].Y, maxY = span[0].Y;
        for (var i = 0; i < span.Length; i++)
        {
            var v = span[i];
            _vertices.Add(v);
            if (v.X < minX) minX = v.X;
            if (v.X > maxX) maxX = v.X;
            if (v.Y < minY) minY = v.Y;
            if (v.Y > maxY) maxY = v.Y;
        }

        var polygonIndex = _polygons.Count;
        _polygons.Add(new Polygon(planeIndex, vertexStart, span.Length, new RectF64(minX, minY, maxX, maxY)));
        return polygonIndex;
    }

    private bool TryAddPolygonFromScratch(int planeIndex, ref UnsafeList<PlaneVertex> scratch, out int polygonIndex)
    {
        if (!PreparePolygonFromScratch(ref scratch))
        {
            polygonIndex = -1;
            return false;
        }
        polygonIndex = CommitPolygonFromScratch(planeIndex, scratch.AsSpan());
        return true;
    }

    private bool TryClipPlane(in InputPlane input, RectF64 target, out int polygonIndex)
    {
        polygonIndex = -1;
        if (!input.Bounds.IsFinite || input.Bounds.IsEmpty || !input.Transform.IsFinite)
        {
            return false;
        }

        // Normalize extreme or subnormal projective matrices by a positive power of two (invariant under homogeneous division).
        var m = NormalizeMatrix(input.Transform);
        var b = input.Bounds;

        // Determine the quad's maximum |W| and reject planes completely behind the viewer before clipping.
        var w0 = EvalLine(m.M14, m.M24, m.M44, b.Left, b.Top);
        var w1 = EvalLine(m.M14, m.M24, m.M44, b.Right, b.Top);
        var w2 = EvalLine(m.M14, m.M24, m.M44, b.Right, b.Bottom);
        var w3 = EvalLine(m.M14, m.M24, m.M44, b.Left, b.Bottom);
        if (!IsAllFinite(w0, w1, w2, w3))
        {
            return false;
        }
        if (w0 <= 0 && w1 <= 0 && w2 <= 0 && w3 <= 0)
        {
            return false;
        }

        var maxW = MaxAbs4(w0, w1, w2, w3);
        if (maxW == 0)
        {
            return false;
        }
        var wMin = Math.Max(maxW * MinWRatio, double.Epsilon);

        // Build the initial rectangle in local (u, v) space with exact line equations for its four edges.
        // Clipping in (u, v) using exact 2x2 line intersections avoids cancellation even when bounds are +-2^60.
        _localA.Clear();
        _localA.Add(new LocalVertex(b.Left, b.Top, 0, 1, -b.Top));
        _localA.Add(new LocalVertex(b.Right, b.Top, 1, 0, -b.Right));
        _localA.Add(new LocalVertex(b.Right, b.Bottom, 0, 1, -b.Bottom));
        _localA.Add(new LocalVertex(b.Left, b.Bottom, 1, 0, -b.Left));

        // 1. Near plane: M14*u + M24*v + (M44 - wMin) >= 0
        if (!ClipLocal(ref _localA, ref _localB, m.M14, m.M24, m.M44 - wMin)) return false;
        // 2. Left target plane: X - target.Left * W >= 0
        if (!ClipLocal(ref _localB, ref _localA, m.M11 - target.Left * m.M14, m.M21 - target.Left * m.M24, m.M41 - target.Left * m.M44)) return false;
        // 3. Right target plane: target.Right * W - X >= 0
        if (!ClipLocal(ref _localA, ref _localB, target.Right * m.M14 - m.M11, target.Right * m.M24 - m.M21, target.Right * m.M44 - m.M41)) return false;
        // 4. Top target plane: Y - target.Top * W >= 0
        if (!ClipLocal(ref _localB, ref _localA, m.M12 - target.Top * m.M14, m.M22 - target.Top * m.M24, m.M42 - target.Top * m.M44)) return false;
        // 5. Bottom target plane: target.Bottom * W - Y >= 0
        if (!ClipLocal(ref _localA, ref _localB, target.Bottom * m.M14 - m.M12, target.Bottom * m.M24 - m.M22, target.Bottom * m.M44 - m.M42)) return false;

        var clipped = _localB.AsSpan();
        if (clipped.Length < 3)
        {
            return false;
        }

        // Transform the already target-clipped local vertices and compute an exact interior reference point.
        double avgU = 0, avgV = 0;
        var invCount = 1.0 / clipped.Length;
        _clippedVertices.Clear();
        for (var i = 0; i < clipped.Length; i++)
        {
            var u = Math.Clamp(clipped[i].U, b.Left, b.Right);
            var v = Math.Clamp(clipped[i].V, b.Top, b.Bottom);
            var (hx, hy, hz, hw) = m.Transform(new PointF64(u, v));
            if (!IsAllFinite(hx, hy, hz, hw) || hw <= 0)
            {
                return false;
            }

            var px = hx / hw;
            var py = hy / hw;
            var pz = hz / hw;
            if (!double.IsFinite(px) || !double.IsFinite(py) || !double.IsFinite(pz))
            {
                return false;
            }

            px = Math.Clamp(px, target.Left, target.Right);
            py = Math.Clamp(py, target.Top, target.Bottom);

            _clippedVertices.Add(new PlaneVertex(px, py, IsCut: false));
            avgU += u * invCount;
            avgV += v * invCount;
        }

        DeduplicateVertices(ref _clippedVertices);
        if (_clippedVertices.Count < 3)
        {
            return false;
        }

        var twoArea = ComputeSignedDoubleArea(_clippedVertices.AsSpan());
        if (!double.IsFinite(twoArea) || twoArea == 0)
        {
            return false;
        }

        var isBackFacing = twoArea < 0;
        if (input.IsBackHidden && isBackFacing)
        {
            return false;
        }

        var (refHx, refHy, refHz, refHw) = m.Transform(new PointF64(avgU, avgV));
        if (!IsAllFinite(refHx, refHy, refHz, refHw) || refHw <= 0)
        {
            return false;
        }
        var refX = refHx / refHw;
        var refY = refHy / refHw;
        var refZ = refHz / refHw;
        if (!double.IsFinite(refX) || !double.IsFinite(refY) || !double.IsFinite(refZ))
        {
            return false;
        }

        if (!TryComputePlaneEquation(m, refX, refY, refZ, _originX, _originY, out var a, out var bCoef, out var c, out var cErrorScale))
        {
            return false;
        }

        var planeIndex = _planes.Count;
        _planes.Add(new ClippedPlane(input.Id, input.Order, a, bCoef, c, cErrorScale, isBackFacing));
        if (!TryAddPolygonFromScratch(planeIndex, ref _clippedVertices, out polygonIndex))
        {
            _planes.RemoveAt(_planes.Count - 1);
            return false;
        }

        return true;
    }

    private static bool TryComputePlaneEquation(
        in Matrix4x4F64 transform,
        double refX, double refY, double refZ,
        double originX, double originY,
        out double a, out double b, out double c, out double cErrorScale)
    {
        a = b = c = cErrorScale = 0;

        // Scale the 2D screen tangent components (dux, duy) and (dvx, dvy) independently of duz/dvz so steep depth slopes never underflow det.
        var maxRow0 = MaxAbs4(transform.M11, transform.M12, transform.M13, transform.M14);
        var maxRow1 = MaxAbs4(transform.M21, transform.M22, transform.M23, transform.M24);
        if (maxRow0 == 0 || maxRow1 == 0)
        {
            return false;
        }

        var s0 = InvPowerOfTwo(maxRow0);
        var s1 = InvPowerOfTwo(maxRow1);
        double m11 = transform.M11 * s0, m12 = transform.M12 * s0, m13 = transform.M13 * s0, m14 = transform.M14 * s0;
        double m21 = transform.M21 * s1, m22 = transform.M22 * s1, m23 = transform.M23 * s1, m24 = transform.M24 * s1;

        double dux = m11 - refX * m14, duy = m12 - refY * m14, duz = m13 - refZ * m14;
        double dvx = m21 - refX * m24, dvy = m22 - refY * m24, dvz = m23 - refZ * m24;

        var maxDuXy = Math.Max(Math.Abs(dux), Math.Abs(duy));
        var maxDvXy = Math.Max(Math.Abs(dvx), Math.Abs(dvy));
        if (maxDuXy == 0 || maxDvXy == 0 || !double.IsFinite(maxDuXy) || !double.IsFinite(maxDvXy) || !double.IsFinite(duz) || !double.IsFinite(dvz))
        {
            return false;
        }

        var eu = Math.Clamp(Math.ILogB(maxDuXy), -1022, 1022);
        var ev = Math.Clamp(Math.ILogB(maxDvXy), -1022, 1022);
        double ux = Math.ScaleB(dux, -eu), uy = Math.ScaleB(duy, -eu);
        double vx = Math.ScaleB(dvx, -ev), vy = Math.ScaleB(dvy, -ev);

        var p = ux * vy;
        var q = uy * vx;
        var det = p - q;
        if (!(Math.Abs(det) > (Math.Abs(p) + Math.Abs(q)) * SingularTolerance))
        {
            return false;
        }

        // Compute duzScaled = duz * 2^-eu and dvzScaled = dvz * 2^-ev with a shared exponent shift so extreme depth slopes never overflow or underflow.
        var maxZ = Math.Max(Math.Abs(duz), Math.Abs(dvz));
        if (maxZ == 0)
        {
            a = 0;
            b = 0;
        }
        else
        {
            var euz = duz == 0 ? int.MinValue : Math.ILogB(duz) - eu;
            var evz = dvz == 0 ? int.MinValue : Math.ILogB(dvz) - ev;
            var commonExp = Math.Max(euz, evz);
            var uz = duz == 0 ? 0 : Math.ScaleB(duz, -(eu + commonExp));
            var vz = dvz == 0 ? 0 : Math.ScaleB(dvz, -(ev + commonExp));
            a = Math.ScaleB((uz * vy - vz * uy) / det, commonExp);
            b = Math.ScaleB((ux * vz - vx * uz) / det, commonExp);
        }

        var dx = refX - originX;
        var dy = refY - originY;
        var ax = a * dx;
        var by = b * dy;
        c = refZ - ax - by;
        cErrorScale = Math.Abs(refZ) + Math.Abs(ax) + Math.Abs(by);
        return double.IsFinite(a) && double.IsFinite(b) && double.IsFinite(c) && double.IsFinite(cErrorScale);
    }

    private static bool ClipLocal(ref UnsafeList<LocalVertex> input, ref UnsafeList<LocalVertex> output, double ca, double cb, double cc)
    {
        output.Clear();
        var count = input.Count;
        if (count < 3 || !double.IsFinite(ca) || !double.IsFinite(cb) || !double.IsFinite(cc))
        {
            return false;
        }

        var maxLine = Math.Max(Math.Abs(ca), Math.Max(Math.Abs(cb), Math.Abs(cc)));
        if (maxLine == 0)
        {
            // 0 >= 0: whole polygon stays inside.
            for (var i = 0; i < count; i++) output.Add(input[i]);
            return true;
        }

        var scale = InvPowerOfTwo(maxLine);
        ca *= scale;
        cb *= scale;
        cc *= scale;

        if (ca == 0 && cb == 0)
        {
            if (cc < 0)
            {
                return false;
            }
            for (var i = 0; i < count; i++) output.Add(input[i]);
            return true;
        }

        var prev = input[count - 1];
        var prevDist = EvalLine(ca, cb, cc, prev.U, prev.V);
        if (!double.IsFinite(prevDist))
        {
            return false;
        }
        var prevInside = prevDist >= 0;

        for (var i = 0; i < count; i++)
        {
            var curr = input[i];
            var currDist = EvalLine(ca, cb, cc, curr.U, curr.V);
            if (!double.IsFinite(currDist))
            {
                return false;
            }
            var currInside = currDist >= 0;

            if (prevInside != currInside)
            {
                IntersectLocalEdge(prev, prevDist, curr, currDist, ca, cb, cc, out var iu, out var iv);
                // If exiting inside -> outside, the outgoing edge follows the clip line; otherwise it follows prev's edge line.
                if (prevInside)
                {
                    output.Add(new LocalVertex(iu, iv, ca, cb, cc));
                }
                else
                {
                    output.Add(new LocalVertex(iu, iv, prev.EdgeA, prev.EdgeB, prev.EdgeC));
                }
            }
            if (currInside)
            {
                output.Add(curr);
            }

            prev = curr;
            prevDist = currDist;
            prevInside = currInside;
        }

        return output.Count >= 3;
    }

    private static void IntersectLocalEdge(
        in LocalVertex a, double da,
        in LocalVertex b, double db,
        double ca, double cb, double cc,
        out double u, out double v)
    {
        // Solve the exact 2x2 line intersection between the edge's line (EdgeA*u + EdgeB*v + EdgeC = 0) and clip line (ca*u + cb*v + cc = 0).
        if (TrySolveLineIntersection(a.EdgeA, a.EdgeB, a.EdgeC, ca, cb, cc, out u, out v))
        {
            var minU = Math.Min(a.U, b.U);
            var maxU = Math.Max(a.U, b.U);
            var minV = Math.Min(a.V, b.V);
            var maxV = Math.Max(a.V, b.V);
            u = Math.Clamp(u, minU, maxU);
            v = Math.Clamp(v, minV, maxV);
            return;
        }

        // Fallback when lines are nearly parallel.
        if (Math.Abs(da) <= Math.Abs(db))
        {
            var denom = da - db;
            var t = denom == 0 ? 0.5 : Math.Clamp(da / denom, 0.0, 1.0);
            u = a.U + (b.U - a.U) * t;
            v = a.V + (b.V - a.V) * t;
        }
        else
        {
            var denom = db - da;
            var t = denom == 0 ? 0.5 : Math.Clamp(db / denom, 0.0, 1.0);
            u = b.U + (a.U - b.U) * t;
            v = b.V + (a.V - b.V) * t;
        }
    }

    private static bool TrySolveLineIntersection(double a1, double b1, double c1, double a2, double b2, double c2, out double u, out double v)
    {
        u = v = 0;
        var r1 = Math.Max(Math.Abs(a1), Math.Abs(b1));
        var r2 = Math.Max(Math.Abs(a2), Math.Abs(b2));
        if (r1 == 0 || r2 == 0)
        {
            return false;
        }

        var e1 = Math.Clamp(Math.ILogB(r1), -1022, 1022);
        var e2 = Math.Clamp(Math.ILogB(r2), -1022, 1022);
        double m11 = Math.ScaleB(a1, -e1), m12 = Math.ScaleB(b1, -e1);
        double m21 = Math.ScaleB(a2, -e2), m22 = Math.ScaleB(b2, -e2);

        var p = m11 * m22;
        var q = m12 * m21;
        var det = p - q;
        if (!(Math.Abs(det) > (Math.Abs(p) + Math.Abs(q)) * SingularTolerance))
        {
            return false;
        }

        double rhs1 = -c1, rhs2 = -c2;
        if (rhs1 == 0 && rhs2 == 0)
        {
            return true;
        }

        var er1 = rhs1 == 0 ? int.MinValue : Math.ILogB(rhs1) - e1;
        var er2 = rhs2 == 0 ? int.MinValue : Math.ILogB(rhs2) - e2;
        var commonExp = Math.Max(er1, er2);
        var k1 = rhs1 == 0 ? 0 : Math.ScaleB(rhs1, -(e1 + commonExp));
        var k2 = rhs2 == 0 ? 0 : Math.ScaleB(rhs2, -(e2 + commonExp));

        u = Math.ScaleB((k1 * m22 - m12 * k2) / det, commonExp);
        v = Math.ScaleB((m11 * k2 - k1 * m21) / det, commonExp);
        return double.IsFinite(u) && double.IsFinite(v);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double EvalLine(double a, double b, double c, double u, double v)
    {
        var au = a * u;
        var bv = b * v;
        // Sum the two largest-magnitude terms first so cancellation between huge opposite terms preserves the third term.
        double absAu = Math.Abs(au), absBv = Math.Abs(bv), absC = Math.Abs(c);
        if (absC <= absAu && absC <= absBv)
        {
            return (au + bv) + c;
        }
        if (absBv <= absAu)
        {
            return (au + c) + bv;
        }
        return (bv + c) + au;
    }

    private static Matrix4x4F64 NormalizeMatrix(in Matrix4x4F64 m)
    {
        var max = Math.Max(
            Math.Max(MaxAbs4(m.M11, m.M12, m.M13, m.M14), MaxAbs4(m.M21, m.M22, m.M23, m.M24)),
            Math.Max(MaxAbs4(m.M31, m.M32, m.M33, m.M34), MaxAbs4(m.M41, m.M42, m.M43, m.M44)));
        if (max == 0 || (max >= Math.ScaleB(1.0, -500) && max <= Math.ScaleB(1.0, 500)))
        {
            return m;
        }

        var scale = InvPowerOfTwo(max);
        return new(
            m.M11 * scale, m.M12 * scale, m.M13 * scale, m.M14 * scale,
            m.M21 * scale, m.M22 * scale, m.M23 * scale, m.M24 * scale,
            m.M31 * scale, m.M32 * scale, m.M33 * scale, m.M34 * scale,
            m.M41 * scale, m.M42 * scale, m.M43 * scale, m.M44 * scale);
    }

    private static PointF64 IntersectSplitEdge(in PlaneVertex front, double dFront, in PlaneVertex back, double dBack)
    {
        // Front has dFront > 0 and back has dBack < 0; both distances share a common scale factor.
        var span = dFront - dBack;
        if (!double.IsFinite(span))
        {
            dFront *= 0.5;
            dBack *= 0.5;
            span = dFront - dBack;
        }

        if (Math.Abs(dFront) <= Math.Abs(dBack))
        {
            var t = span == 0 ? 0.5 : Math.Clamp(dFront / span, 0.0, 1.0);
            return new(front.X + (back.X - front.X) * t, front.Y + (back.Y - front.Y) * t);
        }
        else
        {
            var t = span == 0 ? 0.5 : Math.Clamp(-dBack / span, 0.0, 1.0);
            return new(back.X + (front.X - back.X) * t, back.Y + (front.Y - back.Y) * t);
        }
    }

    private void EmitPolygon(int polyIndex)
    {
        var poly = _polygons[polyIndex];
        var plane = _planes[poly.PlaneIndex];
        _output.Add(new PlanePiece(plane.Id, plane.Order, poly.VertexStart, poly.VertexCount, poly.Bounds, plane.IsBackFacing));
    }

    private void EmitSortedCoplanar(int poolStart, int poolCount)
    {
        _sortScratch.Clear();
        for (var i = 0; i < poolCount; i++)
        {
            var polyIndex = _polyPool[poolStart + i];
            var order = _planes[_polygons[polyIndex].PlaneIndex].Order;
            _sortScratch.Add(new SortEntry(0, order, polyIndex));
        }

        _sortScratch.AsSpan().Sort(new SortEntryComparer());
        var entries = _sortScratch.AsSpan();
        for (var i = 0; i < entries.Length; i++)
        {
            EmitPolygon(entries[i].PolygonIndex);
        }
    }

    private void EmitSortedByCentroid(int start, int count, bool fromPool)
    {
        _sortScratch.Clear();
        for (var i = 0; i < count; i++)
        {
            var polyIndex = fromPool ? _polyPool[start + i] : start + i;
            var poly = _polygons[polyIndex];
            var plane = _planes[poly.PlaneIndex];
            ComputeCentroid(poly, out var cx, out var cy);
            var cz = plane.A * (cx - _originX) + plane.B * (cy - _originY) + plane.C;
            if (!double.IsFinite(cz))
            {
                cz = double.IsPositiveInfinity(cz) ? double.MaxValue : double.IsNegativeInfinity(cz) ? -double.MaxValue : 0;
            }
            _sortScratch.Add(new SortEntry(cz, plane.Order, polyIndex));
        }

        _sortScratch.AsSpan().Sort(new SortEntryComparer());
        var entries = _sortScratch.AsSpan();
        for (var i = 0; i < entries.Length; i++)
        {
            EmitPolygon(entries[i].PolygonIndex);
        }
    }

    private void ComputeCentroid(in Polygon poly, out double cx, out double cy)
    {
        var vertices = _vertices.AsSpan().Slice(poly.VertexStart, poly.VertexCount);
        double sx = 0, sy = 0;
        for (var i = 0; i < vertices.Length; i++)
        {
            sx += vertices[i].X;
            sy += vertices[i].Y;
        }
        var inv = 1.0 / vertices.Length;
        cx = sx * inv;
        cy = sy * inv;
    }

    private int AppendPool(ReadOnlySpan<int> indices)
    {
        var start = _polyPool.Count;
        for (var i = 0; i < indices.Length; i++)
        {
            _polyPool.Add(indices[i]);
        }
        return start;
    }

    private static void DeduplicateVertices(ref UnsafeList<PlaneVertex> vertices)
    {
        if (vertices.Count < 2)
        {
            return;
        }

        // When consecutive vertices coincide (A -> B -> C with A == B), the zero-length edge A->B disappears and B's outgoing IsCut applies to A->C.
        var write = 0;
        for (var read = 0; read < vertices.Count; read++)
        {
            var current = vertices[read];
            if (write > 0 && vertices[write - 1].X == current.X && vertices[write - 1].Y == current.Y)
            {
                vertices[write - 1] = current;
            }
            else
            {
                vertices[write++] = current;
            }
        }

        while (write > 1 && vertices[write - 1].X == vertices[0].X && vertices[write - 1].Y == vertices[0].Y)
        {
            write--;
        }

        while (vertices.Count > write)
        {
            vertices.RemoveAt(vertices.Count - 1);
        }
    }

    private static double ComputeSignedDoubleArea(ReadOnlySpan<PlaneVertex> vertices)
    {
        var originX = vertices[0].X;
        var originY = vertices[0].Y;
        var sum = 0.0;
        for (var i = 1; i + 1 < vertices.Length; i++)
        {
            var ax = vertices[i].X - originX;
            var ay = vertices[i].Y - originY;
            var bx = vertices[i + 1].X - originX;
            var by = vertices[i + 1].Y - originY;
            sum += ax * by - ay * bx;
        }
        return sum;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool BoundsOverlap(RectF64 a, RectF64 b)
        => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsValidTarget(RectF64 target)
        => target.IsFinite && !target.IsEmpty && double.IsFinite(target.Right - target.Left) && double.IsFinite(target.Bottom - target.Top);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsAllFinite(double a, double b, double c, double d)
        => double.IsFinite(a) && double.IsFinite(b) && double.IsFinite(c) && double.IsFinite(d);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double MaxAbs4(double a, double b, double c, double d)
        => Math.Max(Math.Max(Math.Abs(a), Math.Abs(b)), Math.Max(Math.Abs(c), Math.Abs(d)));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double InvPowerOfTwo(double value)
    {
        var exponent = Math.Clamp(Math.ILogB(value), -1022, 1022);
        return BitConverter.Int64BitsToDouble((long)(1023 - exponent) << 52);
    }

    private enum SplitResult : byte
    {
        Coplanar,
        Back,
        Front,
        Split,
        BudgetExceeded,
    }

    private readonly record struct InputPlane(int Id, int Order, RectF64 Bounds, Matrix4x4F64 Transform, bool IsBackHidden);

    private readonly record struct ClippedPlane(int Id, int Order, double A, double B, double C, double CErrorScale, bool IsBackFacing);

    private readonly record struct LocalVertex(double U, double V, double EdgeA, double EdgeB, double EdgeC);

    private readonly record struct Polygon(int PlaneIndex, int VertexStart, int VertexCount, RectF64 Bounds);

    private readonly record struct BspFrame(int Start, int Count, int Depth, bool IsEmit);

    private readonly record struct SortEntry(double Depth, int Order, int PolygonIndex);

    private readonly struct SortEntryComparer : IComparer<SortEntry>
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Compare(SortEntry left, SortEntry right)
        {
            var cmp = left.Depth.CompareTo(right.Depth);
            return cmp != 0 ? cmp : left.Order.CompareTo(right.Order);
        }
    }
}
