// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>A plane page prepared by <see cref="VulkanRenderer"/> before building the main frame.</summary>
internal readonly record struct PreparedPlane(
    PictureLayers? OwnerLayers,
    int PlaneIndex,
    Matrix3x2F64 FrameMatrix,
    PlanePagePlan Plan,
    PlaneTexturePage? Page,
    RenderResult Result);

/// <summary>The list of planes prepared for the current frame, reused without allocations in the steady state.</summary>
internal sealed class PreparedPlaneList
{
    public UnsafeList<PreparedPlane> Items = new();

    public void Clear() => Items.Clear();

    public bool TryFind(PictureLayers? layers, int planeIndex, in Matrix3x2F64 frameMatrix, out PreparedPlane prepared)
    {
        var span = Items.AsSpan();
        var fallback = -1;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var item = ref span[i];
            if (ReferenceEquals(item.OwnerLayers, layers) && item.PlaneIndex == planeIndex)
            {
                if (item.FrameMatrix == frameMatrix)
                {
                    prepared = item;
                    return true;
                }
                if (fallback < 0)
                {
                    fallback = i;
                }
            }
        }
        if (fallback >= 0)
        {
            prepared = span[fallback];
            return true;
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

    /// <summary>The plane pages prepared by the renderer before building this frame, or null when the picture has no planes.</summary>
    public PreparedPlaneList? PreparedPlanes;

    /// <summary>How many pixels the plane pages of this frame consumed from the shared layer pixel budget.</summary>
    public long PlanePixelsUsed;

    private void ClearPlanes()
    {
        _planePaths?.RemoveFrom(0);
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

        // Lookup uses the target-space matrix (without _way) that PreparePlanes recorded.
        var targetMatrix = GetMatrixInTarget(transform);
        if (!PreparedPlanes.TryFind(content.Layers, command.Shape, targetMatrix, out var prepared))
        {
            return;
        }

        AddLimit(prepared.Result.OmittedBy);
        _reducedBy |= prepared.Result.ReducedBy;
        if (prepared.Page is null)
        {
            return;
        }

        var pagePlan = prepared.Plan;

        // Clip against the pass target in pass coordinates (with _way).
        var combinedPass = plane.Transform * (Matrix4x4F64)transform;
        var passTarget = new RectF64(0, 0, _view.Width + _way.Width, _view.Height + _way.Height);
        // For a layer page, _clips[0].Rect is the full pass bounds.
        var clipTarget = _clips[0].Rect;
        if (clipTarget.IsFinite && !clipTarget.IsEmpty)
        {
            passTarget = clipTarget;
        }

        Span<PointF64> targetVerts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        if (!PlaneMath.TryClipPolygon(pagePlan.ContentBounds, combinedPass, passTarget, targetVerts, out var vertCount, out var isBackFacing))
        {
            return;
        }
        if (plane.Options.IsBackHidden && isBackFacing)
        {
            return;
        }

        var polyBounds = ComputePolygonBounds(targetVerts[..vertCount]);
        if (IsOutside(polyBounds, clip))
        {
            return;
        }

        // Compute the rebased 3x3 inverse homography in target coordinates (Plane.glsl subtracts _way from gl_FragCoord.xy).
        var combinedTarget = plane.Transform * (Matrix4x4F64)targetMatrix;
        var targetBounds = polyBounds.Offset(new(-_way.Width, -_way.Height));
        var originX = Math.Floor(targetBounds.Left);
        var originY = Math.Floor(targetBounds.Top);
        ComputePolygonCentroid(targetVerts[..vertCount], out var refPassX, out var refPassY);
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
        var path = AddPlanePolygonPath(targetVerts[..vertCount], polyBounds);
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

    private PicturePath AddPlanePolygonPath(ReadOnlySpan<PointF64> vertices, RectF64 bounds)
    {
        _planePaths ??= new();
        Span<PathVerb> verbs = stackalloc PathVerb[PlaneMath.MaxClippedVertices + 1];
        verbs[0] = PathVerb.Move;
        for (var i = 1; i < vertices.Length; i++)
        {
            verbs[i] = PathVerb.Line;
        }
        verbs[vertices.Length] = PathVerb.Close;
        var pathIndex = _planePaths.Add(verbs[..(vertices.Length + 1)], vertices, bounds);
        return new(_planePaths, pathIndex);
    }

    private static RectF64 ComputePolygonBounds(ReadOnlySpan<PointF64> vertices)
    {
        double minX = vertices[0].X, maxX = vertices[0].X, minY = vertices[0].Y, maxY = vertices[0].Y;
        for (var i = 1; i < vertices.Length; i++)
        {
            var v = vertices[i];
            if (v.X < minX) minX = v.X;
            if (v.X > maxX) maxX = v.X;
            if (v.Y < minY) minY = v.Y;
            if (v.Y > maxY) maxY = v.Y;
        }
        return new(minX, minY, maxX, maxY);
    }

    private static void ComputePolygonCentroid(ReadOnlySpan<PointF64> vertices, out double cx, out double cy)
    {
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
}
