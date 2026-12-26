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
    private const double CoplanarTolerance = 1e-11;
    private const double SingularTolerance = 1.0 / (1L << 48);
    private const int MaxSplitterCandidates = 16;

    private UnsafeList<InputPlane> _inputs = new();
    private UnsafeList<ClippedPlane> _planes = new();
    private UnsafeList<PlaneVertex> _vertices = new();
    private UnsafeList<Polygon> _polygons = new();
    private UnsafeList<PlanePiece> _output = new();

    // Scratch buffers reused across calls so steady-state frames allocate nothing.
    private UnsafeList<HomogeneousVertex> _homogA = new(12);
    private UnsafeList<HomogeneousVertex> _homogB = new(12);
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

            if (_polygons.Count >= MaxPieces || frame.Depth >= MaxSplitPlanes)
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

            var hitBudget = false;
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

                var classification = ClassifyAndSplit(polyIndex, splitterPlane, out var backPolyIndex, out var frontPolyIndex);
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
                        if (backPolyIndex >= 0)
                        {
                            _backScratch.Add(backPolyIndex);
                        }
                        if (frontPolyIndex >= 0)
                        {
                            _frontScratch.Add(frontPolyIndex);
                        }
                        if (_polygons.Count >= MaxPieces)
                        {
                            hitBudget = true;
                        }
                        break;
                }

                if (hitBudget)
                {
                    // Emit remaining polygons of this node into back/front without splitting further.
                    WasSplitLimited = true;
                    for (var rest = i + 1; rest < frame.Count; rest++)
                    {
                        if (rest == splitterSlot)
                        {
                            continue;
                        }
                        var remIndex = _polyPool[frame.Start + rest];
                        var remSide = ClassifyCentroid(remIndex, splitterPlane);
                        if (remSide < 0)
                        {
                            _backScratch.Add(remIndex);
                        }
                        else if (remSide > 0)
                        {
                            _frontScratch.Add(remIndex);
                        }
                        else
                        {
                            _coplanarScratch.Add(remIndex);
                        }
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

        var step = count <= MaxSplitterCandidates ? 1 : count / MaxSplitterCandidates;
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
        bool hasFront = false, hasBack = false;

        for (var i = 0; i < vertices.Length; i++)
        {
            var side = ClassifyVertex(vertices[i].X, vertices[i].Y, plane, splitter, out _);
            if (side > 0)
            {
                hasFront = true;
            }
            else if (side < 0)
            {
                hasBack = true;
            }
            if (hasFront && hasBack)
            {
                return SplitResult.Split;
            }
        }

        if (hasFront)
        {
            return SplitResult.Front;
        }
        return hasBack ? SplitResult.Back : SplitResult.Coplanar;
    }

    private int ClassifyCentroid(int polyIndex, in ClippedPlane splitter)
    {
        var poly = _polygons[polyIndex];
        var plane = _planes[poly.PlaneIndex];
        ComputeCentroid(poly, out var cx, out var cy);
        return ClassifyVertex(cx, cy, plane, splitter, out _);
    }

    private SplitResult ClassifyAndSplit(int polyIndex, in ClippedPlane splitter, out int backPolyIndex, out int frontPolyIndex)
    {
        backPolyIndex = -1;
        frontPolyIndex = -1;

        var poly = _polygons[polyIndex];
        var plane = _planes[poly.PlaneIndex];
        var count = poly.VertexCount;

        _splitDistances.Clear();
        _splitSides.Clear();
        bool hasFront = false, hasBack = false;

        for (var i = 0; i < count; i++)
        {
            var vertex = _vertices[poly.VertexStart + i];
            var side = ClassifyVertex(vertex.X, vertex.Y, plane, splitter, out var distance);
            _splitDistances.Add(distance);
            _splitSides.Add(side);
            if (side > 0)
            {
                hasFront = true;
            }
            else if (side < 0)
            {
                hasBack = true;
            }
        }

        if (!hasFront && !hasBack)
        {
            return SplitResult.Coplanar;
        }
        if (!hasFront)
        {
            return SplitResult.Back;
        }
        if (!hasBack)
        {
            return SplitResult.Front;
        }

        _splitFront.Clear();
        _splitBack.Clear();

        var distances = _splitDistances.AsSpan();
        var sides = _splitSides.AsSpan();
        var vertices = _vertices.AsSpan().Slice(poly.VertexStart, count);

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

        // Neither half had area (pathological sliver); classify by centroid so it is not lost or hung.
        return ClassifyCentroid(polyIndex, splitter) >= 0 ? SplitResult.Front : SplitResult.Back;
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

        var b = input.Bounds;
        var (x0, y0, z0, w0) = input.Transform.Transform(new PointF64(b.Left, b.Top));
        var (x1, y1, z1, w1) = input.Transform.Transform(new PointF64(b.Right, b.Top));
        var (x2, y2, z2, w2) = input.Transform.Transform(new PointF64(b.Right, b.Bottom));
        var (x3, y3, z3, w3) = input.Transform.Transform(new PointF64(b.Left, b.Bottom));

        if (!IsAllFinite(x0, y0, z0, w0) || !IsAllFinite(x1, y1, z1, w1)
            || !IsAllFinite(x2, y2, z2, w2) || !IsAllFinite(x3, y3, z3, w3))
        {
            return false;
        }

        if (w0 <= 0 && w1 <= 0 && w2 <= 0 && w3 <= 0)
        {
            return false;
        }

        // Exact power-of-two homogeneous normalization prevents overflow in target * w clip planes.
        var maxCoord = MaxAbs4(x0, y0, z0, w0);
        maxCoord = Math.Max(maxCoord, MaxAbs4(x1, y1, z1, w1));
        maxCoord = Math.Max(maxCoord, MaxAbs4(x2, y2, z2, w2));
        maxCoord = Math.Max(maxCoord, MaxAbs4(x3, y3, z3, w3));
        if (maxCoord == 0 || !double.IsFinite(maxCoord))
        {
            return false;
        }

        var hScale = InvPowerOfTwo(maxCoord);
        _homogA.Clear();
        _homogA.Add(new HomogeneousVertex(x0 * hScale, y0 * hScale, z0 * hScale, w0 * hScale));
        _homogA.Add(new HomogeneousVertex(x1 * hScale, y1 * hScale, z1 * hScale, w1 * hScale));
        _homogA.Add(new HomogeneousVertex(x2 * hScale, y2 * hScale, z2 * hScale, w2 * hScale));
        _homogA.Add(new HomogeneousVertex(x3 * hScale, y3 * hScale, z3 * hScale, w3 * hScale));

        var maxW = Math.Max(Math.Max(Math.Abs(_homogA[0].W), Math.Abs(_homogA[1].W)), Math.Max(Math.Abs(_homogA[2].W), Math.Abs(_homogA[3].W)));
        if (maxW == 0)
        {
            return false;
        }

        var wMin = Math.Max(maxW * MinWRatio, double.Epsilon);

        // Clip against w >= wMin and the four target half-spaces before dividing by w.
        if (!ClipHomogeneous(ref _homogA, ref _homogB, ClipPlaneKind.NearW, wMin)) return false;
        if (!ClipHomogeneous(ref _homogB, ref _homogA, ClipPlaneKind.Left, target.Left)) return false;
        if (!ClipHomogeneous(ref _homogA, ref _homogB, ClipPlaneKind.Right, target.Right)) return false;
        if (!ClipHomogeneous(ref _homogB, ref _homogA, ClipPlaneKind.Top, target.Top)) return false;
        if (!ClipHomogeneous(ref _homogA, ref _homogB, ClipPlaneKind.Bottom, target.Bottom)) return false;

        var clipped = _homogB.AsSpan();
        if (clipped.Length < 3)
        {
            return false;
        }

        // Compute an interior reference point in homogeneous space and project all vertices.
        double sumX = 0, sumY = 0, sumZ = 0, sumW = 0;
        _clippedVertices.Clear();
        for (var i = 0; i < clipped.Length; i++)
        {
            var hv = clipped[i];
            if (hv.W <= 0)
            {
                return false;
            }

            var px = hv.X / hv.W;
            var py = hv.Y / hv.W;
            var pz = hv.Z / hv.W;
            if (!double.IsFinite(px) || !double.IsFinite(py) || !double.IsFinite(pz))
            {
                return false;
            }

            // Clamp tiny rounding drift at the target clip boundary.
            px = Math.Clamp(px, target.Left, target.Right);
            py = Math.Clamp(py, target.Top, target.Bottom);

            _clippedVertices.Add(new PlaneVertex(px, py, IsCut: false));
            sumX += hv.X;
            sumY += hv.Y;
            sumZ += hv.Z;
            sumW += hv.W;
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

        // Analytic plane equation z(x, y) = A * (x - ox) + B * (y - oy) + C from exact homogeneous tangents at the clipped centroid.
        if (sumW <= 0)
        {
            return false;
        }
        var refX = sumX / sumW;
        var refY = sumY / sumW;
        var refZ = sumZ / sumW;
        if (!double.IsFinite(refX) || !double.IsFinite(refY) || !double.IsFinite(refZ))
        {
            return false;
        }

        if (!TryComputePlaneEquation(input.Transform, refX, refY, refZ, _originX, _originY, out var a, out var bCoef, out var c))
        {
            return false;
        }

        var planeIndex = _planes.Count;
        _planes.Add(new ClippedPlane(input.Id, input.Order, a, bCoef, c, isBackFacing));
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
        out double a, out double b, out double c)
    {
        a = b = c = 0;

        // Power-of-two scale rows 0 and 1 independently so tangent products never overflow or underflow.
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

        // Normalize tangent vectors to avoid overflow/underflow in 2x2 cross products.
        var maxDu = Math.Max(Math.Abs(dux), Math.Max(Math.Abs(duy), Math.Abs(duz)));
        var maxDv = Math.Max(Math.Abs(dvx), Math.Max(Math.Abs(dvy), Math.Abs(dvz)));
        if (maxDu == 0 || maxDv == 0 || !double.IsFinite(maxDu) || !double.IsFinite(maxDv))
        {
            return false;
        }

        var su = InvPowerOfTwo(maxDu);
        var sv = InvPowerOfTwo(maxDv);
        dux *= su; duy *= su; duz *= su;
        dvx *= sv; dvy *= sv; dvz *= sv;

        var p = dux * dvy;
        var q = duy * dvx;
        var det = p - q;
        if (!(Math.Abs(det) > (Math.Abs(p) + Math.Abs(q)) * SingularTolerance))
        {
            return false;
        }

        a = (duz * dvy - dvz * duy) / det;
        b = (dux * dvz - dvx * duz) / det;
        c = refZ - a * (refX - originX) - b * (refY - originY);
        return double.IsFinite(a) && double.IsFinite(b) && double.IsFinite(c);
    }

    private static bool ClipHomogeneous(ref UnsafeList<HomogeneousVertex> input, ref UnsafeList<HomogeneousVertex> output, ClipPlaneKind kind, double value)
    {
        output.Clear();
        var count = input.Count;
        if (count < 3)
        {
            return false;
        }

        var prev = input[count - 1];
        var prevDist = HomogeneousDistance(prev, kind, value);
        if (!double.IsFinite(prevDist))
        {
            return false;
        }
        var prevInside = prevDist >= 0;

        for (var i = 0; i < count; i++)
        {
            var curr = input[i];
            var currDist = HomogeneousDistance(curr, kind, value);
            if (!double.IsFinite(currDist))
            {
                return false;
            }
            var currInside = currDist >= 0;

            if (prevInside != currInside)
            {
                output.Add(IntersectHomogeneous(prev, prevDist, curr, currDist));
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double HomogeneousDistance(in HomogeneousVertex v, ClipPlaneKind kind, double value) => kind switch
    {
        ClipPlaneKind.NearW => v.W - value,
        ClipPlaneKind.Left => v.X - value * v.W,
        ClipPlaneKind.Right => value * v.W - v.X,
        ClipPlaneKind.Top => v.Y - value * v.W,
        _ => value * v.W - v.Y,
    };

    private static HomogeneousVertex IntersectHomogeneous(in HomogeneousVertex a, double da, in HomogeneousVertex b, double db)
    {
        if (Math.Abs(da) <= Math.Abs(db))
        {
            var denom = da - db;
            var t = denom == 0 ? 0.5 : Math.Clamp(da / denom, 0.0, 1.0);
            return new(
                a.X + (b.X - a.X) * t,
                a.Y + (b.Y - a.Y) * t,
                a.Z + (b.Z - a.Z) * t,
                a.W + (b.W - a.W) * t);
        }
        else
        {
            var denom = db - da;
            var t = denom == 0 ? 0.5 : Math.Clamp(db / denom, 0.0, 1.0);
            return new(
                b.X + (a.X - b.X) * t,
                b.Y + (a.Y - b.Y) * t,
                b.Z + (a.Z - b.Z) * t,
                b.W + (a.W - b.W) * t);
        }
    }

    private static PointF64 IntersectSplitEdge(in PlaneVertex front, double dFront, in PlaneVertex back, double dBack)
    {
        // Front has dFront > 0 and back has dBack < 0; interpolate from the nearer endpoint for accuracy and symmetry.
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private sbyte ClassifyVertex(double x, double y, in ClippedPlane polyPlane, in ClippedPlane splitter, out double distance)
    {
        var px = x - _originX;
        var py = y - _originY;

        var p1x = polyPlane.A * px;
        var p1y = polyPlane.B * py;
        var z1 = p1x + p1y + polyPlane.C;

        var p2x = splitter.A * px;
        var p2y = splitter.B * py;
        var z2 = p2x + p2y + splitter.C;

        distance = z1 - z2;
        if (double.IsInfinity(distance))
        {
            distance = z1 * 0.5 - z2 * 0.5;
        }

        if (!double.IsFinite(distance))
        {
            if (double.IsPositiveInfinity(z1) && !double.IsPositiveInfinity(z2) && !double.IsNaN(z2))
            {
                distance = double.MaxValue;
                return 1;
            }
            if (double.IsNegativeInfinity(z1) && !double.IsNegativeInfinity(z2) && !double.IsNaN(z2))
            {
                distance = -double.MaxValue;
                return -1;
            }
            if (double.IsPositiveInfinity(z2) && !double.IsPositiveInfinity(z1) && !double.IsNaN(z1))
            {
                distance = -double.MaxValue;
                return -1;
            }
            if (double.IsNegativeInfinity(z2) && !double.IsNegativeInfinity(z1) && !double.IsNaN(z1))
            {
                distance = double.MaxValue;
                return 1;
            }
            distance = 0;
            return 0;
        }

        var scale = (Math.Abs(p1x) + Math.Abs(p1y) + Math.Abs(polyPlane.C)) * 0.5
            + (Math.Abs(p2x) + Math.Abs(p2y) + Math.Abs(splitter.C)) * 0.5;
        var eps = Math.Max(scale * (2.0 * CoplanarTolerance), double.Epsilon);
        if (distance > eps)
        {
            return 1;
        }
        if (distance < -eps)
        {
            return -1;
        }
        return 0;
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

    private enum ClipPlaneKind : byte
    {
        NearW,
        Left,
        Right,
        Top,
        Bottom,
    }

    private enum SplitResult : byte
    {
        Coplanar,
        Back,
        Front,
        Split,
    }

    private readonly record struct InputPlane(int Id, int Order, RectF64 Bounds, Matrix4x4F64 Transform, bool IsBackHidden);

    private readonly record struct ClippedPlane(int Id, int Order, double A, double B, double C, bool IsBackFacing);

    private readonly record struct HomogeneousVertex(double X, double Y, double Z, double W);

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
