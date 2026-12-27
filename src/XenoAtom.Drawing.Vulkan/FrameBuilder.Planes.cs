// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>A plane page prepared by <see cref="VulkanRenderer"/> before building a frame.</summary>
internal readonly record struct PreparedPlane(
    PlanePagePlan Plan,
    PlaneTexturePage? Page,
    RenderResult Result,
    RectF64 FullTarget,
    long ChargedPixels,
    bool IsSkippedByArea,
    bool HasAllLevels);

internal readonly struct PreparedPlaneKey(int targetId, PictureLayers? ownerLayers, int index, in Matrix3x2F64 matrix) : IEquatable<PreparedPlaneKey>
{
    private const double MoveQuantization = 1 << 20;

    public readonly int TargetId = targetId;
    public readonly PictureLayers? OwnerLayers = ownerLayers;
    public readonly int Index = index;
    public readonly double M11 = Canonical(matrix.M11);
    public readonly double M12 = Canonical(matrix.M12);
    public readonly double M21 = Canonical(matrix.M21);
    public readonly double M22 = Canonical(matrix.M22);
    public readonly double M31 = CanonicalMove(matrix.M31);
    public readonly double M32 = CanonicalMove(matrix.M32);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double Canonical(double value) => value == 0 ? 0.0 : value;

    // Quantize translation to 1/2^20 matching FrameBuilder.GetMatrixInTarget so unrounded preparation matrices hit _exact in O(1).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double CanonicalMove(double value)
    {
        var rounded = Math.Abs(value) < (1L << 32) ? Math.Round(value * MoveQuantization) / MoveQuantization : value;
        return rounded == 0 ? 0.0 : rounded;
    }

    public bool Equals(PreparedPlaneKey other)
        => TargetId == other.TargetId
        && ReferenceEquals(OwnerLayers, other.OwnerLayers)
        && Index == other.Index
        && M11.Equals(other.M11) && M12.Equals(other.M12)
        && M21.Equals(other.M21) && M22.Equals(other.M22)
        && M31.Equals(other.M31) && M32.Equals(other.M32);

    public override bool Equals(object? obj) => obj is PreparedPlaneKey other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(TargetId);
        hash.Add(RuntimeHelpers.GetHashCode(OwnerLayers));
        hash.Add(Index);
        hash.Add(M11);
        hash.Add(M12);
        hash.Add(M21);
        hash.Add(M22);
        hash.Add(M31);
        hash.Add(M32);
        return hash.ToHashCode();
    }
}

internal readonly struct PreparedPlaneBucketKey(int targetId, PictureLayers? ownerLayers, int index, long cellX, long cellY) : IEquatable<PreparedPlaneBucketKey>
{
    public readonly int TargetId = targetId;
    public readonly PictureLayers? OwnerLayers = ownerLayers;
    public readonly int Index = index;
    public readonly long CellX = cellX;
    public readonly long CellY = cellY;

    public bool Equals(PreparedPlaneBucketKey other)
        => TargetId == other.TargetId
        && ReferenceEquals(OwnerLayers, other.OwnerLayers)
        && Index == other.Index
        && CellX == other.CellX
        && CellY == other.CellY;

    public override bool Equals(object? obj) => obj is PreparedPlaneBucketKey other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(TargetId, RuntimeHelpers.GetHashCode(OwnerLayers), Index, CellX, CellY);
}

internal readonly record struct PreparedPlaneEntry(Matrix3x2F64 Matrix, int Next);

/// <summary>
/// Generic lookup table of prepared planes or spaces for the current frame, indexed by <see cref="PreparedPlaneKey"/>
/// with a 1-pixel spatial bucket for tiny floating-point drift inside halved or turned filter passes.
/// </summary>
internal sealed class PreparedTable<T>
{
    // Tolerances when reconstructing the pre-filter matrix via _planeToTarget inside halved/turned filter passes.
    private const double MaxMoveTolerance = 1e-3;
    private const double MaxLinearTolerance = 1e-5;
    private const double MaxBucketCoord = 1L << 50;

    private UnsafeList<T> _items = new();
    private UnsafeList<PreparedPlaneEntry> _entries = new();
    private UnsafeDictionary<PreparedPlaneKey, int> _exact = new();
    private UnsafeDictionary<PreparedPlaneBucketKey, int> _byBucket = new();

    public int Count => _items.Count;

    public void Clear()
    {
        _items.Clear();
        _entries.Clear();
        _exact.Clear();
        _byBucket.Clear();
    }

    public bool TryFindExact(int targetId, PictureLayers? layers, int itemIndex, in Matrix3x2F64 frameMatrix, out int index, out T prepared)
    {
        if (_exact.TryGetValue(new PreparedPlaneKey(targetId, layers, itemIndex, frameMatrix), out index))
        {
            prepared = _items[index];
            return true;
        }
        prepared = default!;
        return false;
    }

    public void Update(int index, in T prepared) => _items[index] = prepared;

    public void Add(int targetId, PictureLayers? layers, int itemIndex, in Matrix3x2F64 frameMatrix, in T prepared)
    {
        var exactKey = new PreparedPlaneKey(targetId, layers, itemIndex, frameMatrix);
        if (_exact.TryGetValue(exactKey, out var existingIndex))
        {
            _items[existingIndex] = prepared;
            return;
        }

        var index = _items.Count;
        _items.Add(prepared);
        var bucketKey = new PreparedPlaneBucketKey(targetId, layers, itemIndex, ToCell(frameMatrix.M31), ToCell(frameMatrix.M32));
        var next = _byBucket.TryGetValue(bucketKey, out var head) ? head : -1;
        _entries.Add(new PreparedPlaneEntry(frameMatrix, next));
        _byBucket[bucketKey] = index;
        _exact[exactKey] = index;
    }

    public bool TryFind(int targetId, PictureLayers? layers, int itemIndex, in Matrix3x2F64 frameMatrix, out T prepared)
    {
        if (_exact.TryGetValue(new PreparedPlaneKey(targetId, layers, itemIndex, frameMatrix), out var exactIndex))
        {
            prepared = _items[exactIndex];
            return true;
        }

        // Inside a halved or turned filter pass, reconstructing the root target matrix via _planeToTarget can leave
        // tiny floating-point drift. Check only the 1-pixel spatial cells within MaxMoveTolerance (O(1) per lookup).
        var minCellX = ToCell(frameMatrix.M31 - MaxMoveTolerance);
        var maxCellX = ToCell(frameMatrix.M31 + MaxMoveTolerance);
        var minCellY = ToCell(frameMatrix.M32 - MaxMoveTolerance);
        var maxCellY = ToCell(frameMatrix.M32 + MaxMoveTolerance);
        var bestIndex = -1;
        var bestDistance = double.PositiveInfinity;

        for (var cy = minCellY; cy <= maxCellY; cy++)
        {
            for (var cx = minCellX; cx <= maxCellX; cx++)
            {
                if (!_byBucket.TryGetValue(new PreparedPlaneBucketKey(targetId, layers, itemIndex, cx, cy), out var index))
                {
                    continue;
                }
                while (index >= 0)
                {
                    ref readonly var entry = ref _entries.UnsafeGetRefAt(index);
                    if (NearLinear(entry.Matrix.M11, frameMatrix.M11) && NearLinear(entry.Matrix.M12, frameMatrix.M12)
                        && NearLinear(entry.Matrix.M21, frameMatrix.M21) && NearLinear(entry.Matrix.M22, frameMatrix.M22))
                    {
                        var dx = Math.Abs(entry.Matrix.M31 - frameMatrix.M31);
                        var dy = Math.Abs(entry.Matrix.M32 - frameMatrix.M32);
                        if (dx <= MaxMoveTolerance && dy <= MaxMoveTolerance)
                        {
                            var dist = dx + dy;
                            if (dist < bestDistance)
                            {
                                bestDistance = dist;
                                bestIndex = index;
                            }
                        }
                    }
                    index = entry.Next;
                }
            }
        }

        if (bestIndex >= 0)
        {
            prepared = _items[bestIndex];
            return true;
        }

        prepared = default!;
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long ToCell(double coord) => (long)Math.Floor(Math.Clamp(coord, -MaxBucketCoord, MaxBucketCoord));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool NearLinear(double a, double b) => Math.Abs(a - b) <= MaxLinearTolerance * (1.0 + Math.Max(Math.Abs(a), Math.Abs(b)));
}

/// <summary>GPU-only per-child page state parallel to <see cref="SpacePlans.Children"/>.</summary>
internal struct PreparedSpaceChildData
{
    public PlaneTexturePage? Page;
    public RenderResult Result;
    public long ChargedPixels;
    public int MaxLevel;
    public bool WasNeeded;
}

/// <summary>A 3D space prepared once per frame by <see cref="VulkanRenderer"/>, referencing a <see cref="SpacePlan"/>.</summary>
internal readonly record struct PreparedSpace(
    SpacePlan Plan,
    RectF64 FullTarget,
    RectF64 Visible,
    long ChargedPixels,
    bool IsSkippedByArea,
    bool HasAllLevels);

/// <summary>
/// Per-frame prepared plane pages and 3D spaces shared between <see cref="VulkanRenderer"/> and <see cref="FrameBuilder"/>.
/// </summary>
internal sealed class PreparedPlaneTable
{
    public readonly PreparedTable<PreparedPlane> Planes = new();
    public readonly PreparedTable<PreparedSpace> Spaces = new();
    public readonly SpacePlans SpacePlans = new();

    /// <summary>GPU page state indexed identically to <see cref="SpacePlans.Children"/>.</summary>
    public UnsafeList<PreparedSpaceChildData> SpaceChildData = new();

    /// <summary>Per-group budget omission flag indexed identically to <see cref="SpacePlans.Groups"/>.</summary>
    public UnsafeList<bool> SpaceGroupOmittedByBudget = new();

    /// <summary>Limits encountered during plane preparation (depth, stack, or visit budget).</summary>
    public RenderLimitKinds OmittedBy;

    /// <summary>How many visible planes failed exact lookup in <see cref="FrameBuilder"/> (must stay 0; nonzero indicates a bug).</summary>
    public int MissedPlanes;

    public int Count => Planes.Count + Spaces.Count;

    public void Clear()
    {
        Planes.Clear();
        Spaces.Clear();
        SpacePlans.Clear();
        SpaceChildData.Clear();
        SpaceGroupOmittedByBudget.Clear();
        OmittedBy = RenderLimitKinds.None;
        MissedPlanes = 0;
    }
}

// Planes with perspective. Each plane's page was rasterized before the pass; FrameBuilder tiles its clipped convex polygon
// and attaches a GpuPlanePaint with BlendWay.Plane.
internal sealed partial class FrameBuilder
{
    private PicturePaths? _planePaths;

    // Moves the pixels of the page, without its way, to the ones of the target for which the planes were prepared. Only a filter has other pixels.
    private Matrix3x2F64 _planeToTarget = Matrix3x2F64.Identity;

    /// <summary>The plane pages prepared by the renderer before building this frame, or null when the picture has no planes.</summary>
    public PreparedPlaneTable? PreparedPlanes;

    /// <summary>Identifier of the target currently being built, matching the key used during preparation.</summary>
    public int PlaneTargetId;

    /// <summary>Remaining shared layer/plane pixel budget for this frame, or -1 to use the default budget.</summary>
    public long MaxLayerPixels = -1;

    private void ClearPlanes()
    {
        _planePaths?.RemoveFrom(0);
        _planeToTarget = Matrix3x2F64.Identity;
    }

    // For the content of a step, and for a picture that it draws.
    private Matrix3x2F64 GetPlaneToTarget(int halvingsX, int halvingsY, in Matrix3x2F64 turn)
        => Matrix3x2F64.CreateScale(Math.ScaleB(1, halvingsX), Math.ScaleB(1, halvingsY)) * turn * _planeToTarget;

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddPlane(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        ref readonly var plane = ref content.GetPlane(command);
        ref readonly var layer = ref content.GetPlaneLayer(plane);
        var combinedPass = plane.Transform * (Matrix4x4F64)transform;

        // A filter can turn mirrored pixels back at its end. In these, the front of a plane looks like its back.
        var isMirrored = _planeToTarget.Determinant < 0;

        // A non-perspective plane without Scale stays sharp (checking facing against the full combined transform),
        // unless flipped with nested planes inside (where a page keeps the outer flip from reversing inner IsBackHidden).
        if (plane.Options.Scale is null && PlaneMath.TryGetFlatMatrix(combinedPass, out var flat2D, out var isFlatBackFacing))
        {
            var isTargetBackFacing = isFlatBackFacing != isMirrored;
            if (plane.Options.IsBackHidden && isTargetBackFacing)
            {
                return;
            }
            var flatContent = content.GetContent(layer);
            if (!isTargetBackFacing || (flatContent.Effects & PictureEffects.HasPlanes) == 0)
            {
                if ((flatContent.Effects & (PictureEffects.Blends | PictureEffects.HasBackdrop)) == 0)
                {
                    Add(flatContent, flat2D, clip);
                }
                else
                {
                    AddLayer(flatContent, layer.GetContentInPixels(flat2D), 1f, isSeamless: false, flat2D, clip);
                }
                return;
            }
        }

        if (PreparedPlanes is null)
        {
            return;
        }

        // Clip against the current pass clip bounds (expanded by 2 px so clipping never introduces a fake antialiased edge inside the pass).
        var passTarget = ((RectF64)_clips[clip].Pixels).Inflate(2);
        Span<PointF64> targetVerts = stackalloc PointF64[PlaneMath.MaxClippedVertices];

        // Lookup maps from the current pass back to the root target matrix used during preparation (cancelling any halving or FilterPlan turn).
        // Halvings make each error larger, so that way back has no rounded numbers.
        var passMatrix = GetMatrixInTarget(transform);
        var lookupMatrix = _planeToTarget.IsIdentity ? passMatrix : GetExactMatrixInTarget(transform) * _planeToTarget;

        if (!PreparedPlanes.Planes.TryFind(PlaneTargetId, content.Layers, command.Shape, lookupMatrix, out var prepared))
        {
            // Only a plane that reaches into what is visible is a fault, if no limit left it out. A page with turned or larger pixels than the target also has some
            // beside that, and planes in them have no page. So only the pictures of the tests can show a fault there.
            if (PreparedPlanes.OmittedBy == RenderLimitKinds.None && _planeToTarget.IsIdentity
                && PlaneMath.TryClipPolygon(layer.Bounds, combinedPass, _clips[clip].Rect.Inflate(-1), targetVerts, out _, out var checkBack)
                && !(plane.Options.IsBackHidden && checkBack))
            {
                PreparedPlanes.MissedPlanes++;
                Debug.Fail("Prepared plane lookup failed for a visible plane.");
            }
            return;
        }

        AddLimit(prepared.Result.OmittedBy);
        _reducedBy |= prepared.Result.ReducedBy;
        if (prepared.Page is null)
        {
            return;
        }

        var pagePlan = prepared.Plan;
        if (!PlaneMath.TryClipPolygon(pagePlan.ContentBounds, combinedPass, passTarget, targetVerts, out var vertCount, out var isBackFacing))
        {
            return;
        }
        if (plane.Options.IsBackHidden && isBackFacing != isMirrored)
        {
            return;
        }

        var polyBounds = PlaneMath.ComputePolygonBounds(targetVerts[..vertCount]);
        if (IsOutside(polyBounds, clip))
        {
            return;
        }
        var polyPixels = Rect32.Intersect(polyBounds.RoundOut(), _clips[clip].Pixels);
        if (polyPixels.IsEmpty)
        {
            return;
        }

        // Compute the rebased 3x3 inverse homography in pass coordinates without _way (Plane.glsl subtracts _way from gl_FragCoord.xy).
        var combinedTarget = plane.Transform * (Matrix4x4F64)passMatrix;
        var targetBounds = polyBounds.Offset(new(-_way.Width, -_way.Height));
        var originX = Math.Floor(targetBounds.Left);
        var originY = Math.Floor(targetBounds.Top);
        PlaneMath.ComputePolygonCentroid(targetVerts[..vertCount], out var refPassX, out var refPassY);
        if (!PlaneMath.TryComputeInverseHomography(pagePlan.PageToLocal, combinedTarget, originX, originY, refPassX - _way.Width, refPassY - _way.Height, out var homography))
        {
            return;
        }

        EmitPlanePolygon(targetVerts[..vertCount], polyBounds, polyPixels, homography, prepared.Page, new Size32(pagePlan.PageWidth, pagePlan.PageHeight), pagePlan.MaxLevel, clip, isInPlaneSeamless: false);
    }

    // Shared polygon emission for standalone Plane() and Space() pieces: handles seamless interruption,
    // GpuPlanePaint, tile creation, image binding, and BlendWay.Plane (including SeamlessLayers overflow fallback).
    private void EmitPlanePolygon(
        ReadOnlySpan<PointF64> vertices,
        RectF64 polyBounds,
        Rect32 polyPixels,
        in PlaneHomography homography,
        PlaneTexturePage page,
        Size32 pageSize,
        int maxLevel,
        int clip,
        bool isInPlaneSeamless)
    {
        if (!isInPlaneSeamless && _isSeamless && !Layers.TryInterrupt(Layers.Level, Draws.Count))
        {
            AddLimit(RenderLimitKinds.Blending);
            return;
        }

        var paintIndex = Paints.Add(GpuPlanePaint.Create(homography, maxLevel, pageSize, Paints.Target));
        if (Paints.IsFull)
        {
            _commandsLeft = 0;
        }

        var firstDraw = Draws.Count;
        var path = PlaneMath.AddPolygonPath(ref _planePaths, vertices, polyBounds);
        var placement = new TilePlacement(polyBounds, null, Matrix3x2F64.Identity, _clips[clip].Pixels);
        if (placement.Visible.IsEmpty)
        {
            if (!isInPlaneSeamless && _isSeamless)
            {
                Layers.ContinueSeamless(Draws.Count);
            }
            return;
        }

        var tilesIndex = _cache.GetTilesOfCopy(path, FillRule.NonZero, null, placement);
        ref readonly var cached = ref _cache[tilesIndex];
        var isReady = cached.Job < 0;
        var place = new Size32(placement.X, placement.Y);
        var draw = AddDraw(new(paintIndex, _way.Width, _way.Height, -1f), isReady ? cached.Origin + place : default, clip);
        Images.Add(draw, page, paintIndex, 1);

        var waiting = new WaitingTiles { Index = tilesIndex, Place = place, IsOpaque = false, Clip = clip, Draw = draw, InstanceCount = Instances.Count };
        if (isReady)
        {
            AddTiles(waiting);
        }
        else
        {
            _waiting.Add(waiting);
        }

        // Always record BlendWay.Plane: in a seamless plane pass this is unused when lists fit, and automatically
        // drives back-to-front ordinary-edge rendering if seamless lists overflow maxBufferSize (RenderLimitKinds.SeamlessLayers).
        Layers.AddUse(new BlendUse
        {
            Mode = BlendMode.SourceOver,
            Way = BlendWay.Plane,
            FirstDraw = firstDraw,
            EndDraw = Draws.Count,
            Pixels = Rect32.Intersect(polyPixels, _cut),
            Group = Layers.AddGroup(),
        });

        if (!isInPlaneSeamless && _isSeamless)
        {
            Layers.ContinueSeamless(Draws.Count);
        }
    }
}
