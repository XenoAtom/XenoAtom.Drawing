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
    bool IsSkippedByArea);

internal readonly struct PreparedPlaneKey(int targetId, PictureLayers? ownerLayers, int planeIndex, in Matrix3x2F64 matrix) : IEquatable<PreparedPlaneKey>
{
    public readonly int TargetId = targetId;
    public readonly PictureLayers? OwnerLayers = ownerLayers;
    public readonly int PlaneIndex = planeIndex;
    public readonly double M11 = Canonical(matrix.M11);
    public readonly double M12 = Canonical(matrix.M12);
    public readonly double M21 = Canonical(matrix.M21);
    public readonly double M22 = Canonical(matrix.M22);
    public readonly double M31 = Canonical(matrix.M31);
    public readonly double M32 = Canonical(matrix.M32);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double Canonical(double value) => value == 0 ? 0.0 : value;

    public bool Equals(PreparedPlaneKey other)
        => TargetId == other.TargetId
        && ReferenceEquals(OwnerLayers, other.OwnerLayers)
        && PlaneIndex == other.PlaneIndex
        && M11.Equals(other.M11) && M12.Equals(other.M12)
        && M21.Equals(other.M21) && M22.Equals(other.M22)
        && M31.Equals(other.M31) && M32.Equals(other.M32);

    public override bool Equals(object? obj) => obj is PreparedPlaneKey other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(TargetId);
        hash.Add(RuntimeHelpers.GetHashCode(OwnerLayers));
        hash.Add(PlaneIndex);
        hash.Add(M11);
        hash.Add(M12);
        hash.Add(M21);
        hash.Add(M22);
        hash.Add(M31);
        hash.Add(M32);
        return hash.ToHashCode();
    }
}

internal readonly struct PreparedPlaneGroupKey(int targetId, PictureLayers? ownerLayers, int planeIndex) : IEquatable<PreparedPlaneGroupKey>
{
    public readonly int TargetId = targetId;
    public readonly PictureLayers? OwnerLayers = ownerLayers;
    public readonly int PlaneIndex = planeIndex;

    public bool Equals(PreparedPlaneGroupKey other)
        => TargetId == other.TargetId
        && ReferenceEquals(OwnerLayers, other.OwnerLayers)
        && PlaneIndex == other.PlaneIndex;

    public override bool Equals(object? obj) => obj is PreparedPlaneGroupKey other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(TargetId, RuntimeHelpers.GetHashCode(OwnerLayers), PlaneIndex);
}

internal readonly record struct PreparedPlaneEntry(Matrix3x2F64 Matrix, int Next);

/// <summary>
/// Lookup table of plane pages prepared for the current frame, indexed by <see cref="PreparedPlaneKey"/> with an O(1) bucket chain
/// for sub-pixel translation rounding inside halved filter passes. Never falls back to a different plane draw or target.
/// </summary>
internal sealed class PreparedPlaneTable
{
    // Translation rounding tolerance when reconstructing the pre-halving matrix from a halved/shifted filter pass.
    private const double MaxMoveTolerance = 1e-3;

    private UnsafeList<PreparedPlane> _items = new();
    private UnsafeList<PreparedPlaneEntry> _entries = new();
    private UnsafeDictionary<PreparedPlaneKey, int> _exact = new();
    private UnsafeDictionary<PreparedPlaneGroupKey, int> _byGroup = new();

    /// <summary>Limits encountered during plane preparation (depth, stack, or visit budget).</summary>
    public RenderLimitKinds OmittedBy;

    /// <summary>How many visible planes failed exact lookup in <see cref="FrameBuilder"/> (must stay 0; nonzero indicates a bug).</summary>
    public int MissedPlanes;

    public int Count => _items.Count;

    public void Clear()
    {
        _items.Clear();
        _entries.Clear();
        _exact.Clear();
        _byGroup.Clear();
        OmittedBy = RenderLimitKinds.None;
        MissedPlanes = 0;
    }

    public bool ContainsExact(int targetId, PictureLayers? layers, int planeIndex, in Matrix3x2F64 frameMatrix)
        => _exact.ContainsKey(new PreparedPlaneKey(targetId, layers, planeIndex, frameMatrix));

    public void Add(
        int targetId,
        PictureLayers? layers,
        int planeIndex,
        in Matrix3x2F64 frameMatrix,
        in PlanePagePlan plan,
        PlaneTexturePage? page,
        RenderResult result,
        bool isSkippedByArea = false)
    {
        var index = _items.Count;
        var exactKey = new PreparedPlaneKey(targetId, layers, planeIndex, frameMatrix);
        if (_exact.ContainsKey(exactKey))
        {
            return;
        }

        _items.Add(new PreparedPlane(plan, page, result, isSkippedByArea));
        var groupKey = new PreparedPlaneGroupKey(targetId, layers, planeIndex);
        var next = _byGroup.TryGetValue(groupKey, out var head) ? head : -1;
        _entries.Add(new PreparedPlaneEntry(frameMatrix, next));
        _byGroup[groupKey] = index;
        _exact[exactKey] = index;
    }

    public bool TryFind(int targetId, PictureLayers? layers, int planeIndex, in Matrix3x2F64 frameMatrix, out PreparedPlane prepared)
    {
        if (_exact.TryGetValue(new PreparedPlaneKey(targetId, layers, planeIndex, frameMatrix), out var exactIndex))
        {
            prepared = _items[exactIndex];
            return true;
        }

        // Inside a halved or shifted layer pass, reconstructing the pre-halving matrix can leave a tiny rounding error in M31/M32.
        // Require the linear part to match exactly and pick the nearest translation within a small fraction of a pixel.
        if (_byGroup.TryGetValue(new PreparedPlaneGroupKey(targetId, layers, planeIndex), out var index))
        {
            var bestIndex = -1;
            var bestDistance = double.PositiveInfinity;
            while (index >= 0)
            {
                ref readonly var entry = ref _entries.UnsafeGetRefAt(index);
                if (entry.Matrix.M11 == frameMatrix.M11 && entry.Matrix.M12 == frameMatrix.M12
                    && entry.Matrix.M21 == frameMatrix.M21 && entry.Matrix.M22 == frameMatrix.M22)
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
            if (bestIndex >= 0)
            {
                prepared = _items[bestIndex];
                return true;
            }
        }

        prepared = default;
        return false;
    }
}

// Planes with perspective. Each plane's page was rasterized before the pass; FrameBuilder tiles its clipped convex polygon
// and attaches a GpuPlanePaint with BlendWay.Plane.
internal sealed partial class FrameBuilder
{
    private PicturePaths? _planePaths;
    private int _planeHalvingsX;
    private int _planeHalvingsY;

    /// <summary>The plane pages prepared by the renderer before building this frame, or null when the picture has no planes.</summary>
    public PreparedPlaneTable? PreparedPlanes;

    /// <summary>Identifier of the target currently being built, matching the key used during preparation.</summary>
    public int PlaneTargetId;

    /// <summary>Remaining shared layer/plane pixel budget for this frame, or -1 to use the default budget.</summary>
    public long MaxLayerPixels = -1;

    private void ClearPlanes()
    {
        _planePaths?.RemoveFrom(0);
        _planeHalvingsX = 0;
        _planeHalvingsY = 0;
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddPlane(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (PreparedPlanes is null)
        {
            return;
        }

        ref readonly var plane = ref content.GetPlane(command);
        ref readonly var layer = ref content.GetPlaneLayer(plane);

        // Clip against the current pass clip bounds (expanded by 2 px so clipping never introduces a fake antialiased edge inside the pass).
        var passTarget = ((RectF64)_clips[clip].Pixels).Inflate(2);
        var combinedPass = plane.Transform * (Matrix4x4F64)transform;
        Span<PointF64> targetVerts = stackalloc PointF64[PlaneMath.MaxClippedVertices];

        // Lookup uses the target-space matrix before any filter halving (matching PreparePlanes).
        var passMatrix = GetMatrixInTarget(transform);
        var lookupMatrix = (_planeHalvingsX | _planeHalvingsY) == 0
            ? passMatrix
            : passMatrix * Matrix3x2F64.CreateScale(Math.ScaleB(1, _planeHalvingsX), Math.ScaleB(1, _planeHalvingsY));

        if (!PreparedPlanes.TryFind(PlaneTargetId, content.Layers, command.Shape, lookupMatrix, out var prepared))
        {
            // Only treat a missing lookup as a fault if the plane is actually visible and not omitted by preparation limits.
            if (PreparedPlanes.OmittedBy == RenderLimitKinds.None
                && PlaneMath.TryClipPolygon(layer.Bounds, combinedPass, passTarget, targetVerts, out var checkCount, out var checkBack)
                && !(plane.Options.IsBackHidden && checkBack)
                && !IsOutside(PlaneMath.ComputePolygonBounds(targetVerts[..checkCount]), clip))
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
        if (plane.Options.IsBackHidden && isBackFacing)
        {
            return;
        }

        var polyBounds = PlaneMath.ComputePolygonBounds(targetVerts[..vertCount]);
        if (IsOutside(polyBounds, clip))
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

        var polyPixels = Rect32.Intersect(polyBounds.RoundOut(), _clips[clip].Pixels);
        if (polyPixels.IsEmpty)
        {
            return;
        }

        // If inside a seamless layer, interrupt the seamless pass around the plane draw.
        if (_isSeamless && !Layers.TryInterrupt(Layers.Level, Draws.Count))
        {
            AddLimit(RenderLimitKinds.Blending);
            return;
        }

        var paintIndex = Paints.Add(GpuPlanePaint.Create(homography, pagePlan.MaxLevel, new Size32(pagePlan.PageWidth, pagePlan.PageHeight), Paints.Target));
        if (Paints.IsFull)
        {
            _commandsLeft = 0;
        }

        var firstDraw = Draws.Count;
        var path = PlaneMath.AddPolygonPath(ref _planePaths, targetVerts[..vertCount], polyBounds);
        var placement = new TilePlacement(polyBounds, null, Matrix3x2F64.Identity, _clips[clip].Pixels);
        if (placement.Visible.IsEmpty)
        {
            if (_isSeamless)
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
        Images.Add(draw, prepared.Page, paintIndex, 1);

        var waiting = new WaitingTiles { Index = tilesIndex, Place = place, IsOpaque = false, Clip = clip, Draw = draw, InstanceCount = Instances.Count };
        if (isReady)
        {
            AddTiles(waiting);
        }
        else
        {
            _waiting.Add(waiting);
        }

        Layers.AddUse(new BlendUse
        {
            Mode = BlendMode.SourceOver,
            Way = BlendWay.Plane,
            FirstDraw = firstDraw,
            EndDraw = Draws.Count,
            Pixels = Rect32.Intersect(polyPixels, _cut),
            Group = Layers.AddGroup(),
        });

        if (_isSeamless)
        {
            Layers.ContinueSeamless(Draws.Count);
        }
    }
}
