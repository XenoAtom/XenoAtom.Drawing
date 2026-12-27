// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>The part of a plane page that a frame reads, rasterized with its mip levels, which are stored in <see cref="CellFrame"/>.</summary>
/// <param name="FirstLevel">Index of level 0 in <see cref="CellFrame._planeLevels"/>.</param>
/// <param name="LevelCount">Number of mip levels available (at least 1).</param>
internal readonly record struct CellPlane(int FirstLevel, int LevelCount);

// Planes with perspective. What the frame reads of each plane is rasterized once into a pooled LightSurface mip pyramid using PlaneMath,
// and drawn as a tiled convex polygon with GpuPaintKind.Plane. A part of a frame only has its own part of each page.
internal sealed partial class CellFrame
{
    private PicturePaths? _planePaths;
    private UnsafeList<LightSurface> _planeLevels = new();

    /// <summary>The rasterized plane pages of this frame.</summary>
    public UnsafeList<CellPlane> Planes = new();

    /// <summary>Gets the mip levels of a rasterized plane.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<LightSurface> GetPlaneLevels(int index)
    {
        ref readonly var plane = ref Planes.UnsafeGetRefAt(index);
        return _planeLevels.AsSpan().Slice(plane.FirstLevel, plane.LevelCount);
    }

    private void ClearPlanes()
    {
        foreach (var surface in _planeLevels.AsSpan())
        {
            _shared.Surfaces.Return(surface);
        }
        _planeLevels.Clear();
        Planes.Clear();
        _planePaths?.RemoveFrom(0);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddPlane(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (!_isLeftOut && !HasPlace()) // What is left out still counts
        {
            AddLimitOf(content, command, transform, clip);
            return;
        }
        if (_layerCount >= _options.MaxLayers)
        {
            AddLimit(RenderLimitKinds.Nesting);
            return;
        }

        ref readonly var plane = ref content.GetPlane(command);
        ref readonly var layer = ref content.GetPlaneLayer(plane);
        var combined = plane.Transform * (Matrix4x4F64)transform;

        var fullTarget = _options.PlaneTarget.IsEmpty ? (RectF64)_options.Visible : _options.PlaneTarget;

        Span<PointF64> targetVerts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        if (!PlaneMath.TryPlanPage(
            layer.Bounds, layer.ClipReach, combined, plane.Options.Scale, fullTarget,
            PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels,
            targetVerts, out var vertCount, out var pagePlan))
        {
            return;
        }

        if (pagePlan.IsScaleReduced)
        {
            _reducedBy |= RenderLimitKinds.ImageSize;
        }

        var polyBounds = PlaneMath.ComputePolygonBounds(targetVerts[..vertCount]);
        var polyPixels = polyBounds.RoundOut();
        if (RectF64.Intersect(polyBounds, Clips[clip].Rect).IsEmpty)
        {
            return;
        }

        // Compute the rebased 3x3 inverse homography from target pixels to page pixels.
        var originX = Math.Floor(polyBounds.Left);
        var originY = Math.Floor(polyBounds.Top);
        PlaneMath.ComputePolygonCentroid(targetVerts[..vertCount], out var refX, out var refY);
        var isRegular = PlaneMath.TryComputeInverseHomography(pagePlan.PageToLocal, combined, originX, originY, refX, refY, out var homography);

        // Count plane page pixels against the shared layer pixel budget (independent of Area).
        var planeContent = content.GetContent(layer);
        var pixels = isRegular ? Rect32.Intersect(polyPixels, Clips[clip].Pixels) : default;
        if (!TryRasterizePlanePage(planeContent, pagePlan, homography, pixels, isClipped: false, out var planeIndex, out var builtMaxLevel))
        {
            return;
        }

        EmitPlanePolygon(targetVerts[..vertCount], polyBounds, polyPixels, homography, new Size32(pagePlan.PageWidth, pagePlan.PageHeight), planeIndex, builtMaxLevel, clip, isInSplitGroup: false);
    }

    private void EmitPlanePolygon(
        ReadOnlySpan<PointF64> vertices,
        RectF64 polyBounds,
        Rect32 polyPixels,
        in PlaneHomography homography,
        Size32 pageSize,
        int planeIndex,
        int builtMaxLevel,
        int clip,
        bool isInSplitGroup)
    {
        var paintIndex = _paints.Add(GpuPlanePaint.Create(homography, builtMaxLevel, pageSize, _paints.Target, (uint)planeIndex));
        var path = PlaneMath.AddPolygonPath(ref _planePaths, vertices, polyBounds);
        var tileResult = _batch.Add(path, FillRule.NonZero, null, Matrix3x2F64.Identity, GetView(clip));
        AddItem(new CellItem
        {
            Color = new(0, 0, 0, 1),
            Paint = paintIndex + 1,
            FillRule = FillRule.NonZero,
            IsOpaque = false,
            HasBackdrop = !isInSplitGroup && _isSeamless,
            HasNoWidening = isInSplitGroup,
        }, CellItemKind.Tiles, tileResult, polyPixels, clip);
    }

    // Charges the pixels of the whole page against the shared budget (independent of Area), renders level 0 of what the visible target pixels
    // read into a pooled LightSurface, decodes EncodedSrgb, repeats alignment padding, and builds mip levels 1..MaxLevel.
    private bool TryRasterizePlanePage(
        in PictureContent planeContent, in PlanePagePlan pagePlan, in PlaneHomography homography, Rect32 pixels, bool isClipped, out int planeIndex, out int builtMaxLevel)
    {
        planeIndex = -1;
        builtMaxLevel = 0;

        var pageRect = new Rect32(0, 0, pagePlan.PageWidth, pagePlan.PageHeight);
        if (!TryTakePixels(pageRect, morePixels: 0))
        {
            return false;
        }

        var contentRect = new Rect32(0, 0, pagePlan.ContentWidth, pagePlan.ContentHeight);
        var pageOptions = _options with
        {
            Matrix = pagePlan.ContentToPage,
            HasSharpEdges = _isSharp,
            Visible = contentRect,
            PlaneTarget = contentRect,
            Cut = contentRect,
            Way = default,
            IsClipped = isClipped,
            DitheredBits = 0,
            Text = _options.Text with { Look = _options.Text.Look with { Order = SubpixelOrder.None } },
            SeamlessBounds = null,
            Blurs = _options.Blurs with { View = contentRect.Size },
            MaxCommands = _commandsLeft,
            MaxClips = _clipsLeft,
            MaxBlurredPixels = _blurredPixelsLeft,
            MaxLayers = _options.MaxLayers - _layerCount - 1,
        };

        // Unlike GPU (where partial frames skip ordinary layers outside Area), all bands of a multi-band CPU frame
        // must make identical budget decisions; a surface-less pass counts commands, clips, blurs, filters, and nested planes.
        pixels = _isLeftOut ? default : Rect32.Intersect(pixels, _view);
        var region = pixels.IsEmpty ? default : PlaneMath.GetPageRegion(pagePlan, homography, pixels);
        var baseSurface = region.IsEmpty ? null : _shared.Surfaces.TryRent(region);
        var hasContent = DrawContent(planeContent, pageOptions, baseSurface, default);
        (_commandsLeft, _clipsLeft, _blurredPixelsLeft) = (_inner!.Frame._commandsLeft, _inner.Frame._clipsLeft, _inner.Frame._blurredPixelsLeft);
        if (baseSurface is null)
        {
            (LacksMemory, _lacksMemoryOfOthers) = (LacksMemory || !region.IsEmpty, _lacksMemoryOfOthers || !region.IsEmpty);
            return false;
        }
        if (!hasContent)
        {
            _shared.Surfaces.Return(baseSurface);
            return false;
        }

        // In an encoded frame, shapes inside the plane blended in encoded space; decode rows to linear sRGB light for mipmaps and sampling.
        if (_options.BlendSpace.IsEncoded())
        {
            DecodeEncodedSurface(baseSurface, pagePlan.ContentWidth, pagePlan.ContentHeight, _options.BlendSpace);
        }

        // Repeat the last drawn column/row into any alignment padding so 2^k mipmap halving keeps exact 2x2 weights without an edge halo.
        if (pagePlan.ContentWidth < pagePlan.PageWidth || pagePlan.ContentHeight < pagePlan.PageHeight)
        {
            RepeatEdgePixels(baseSurface, pagePlan.ContentWidth, pagePlan.ContentHeight);
        }

        var firstLevel = _planeLevels.Count;
        _planeLevels.Add(baseSurface);

        // Generate mip levels 1..MaxLevel using the exact box filter of ImageReduce.glsl.
        var prev = baseSurface;
        for (var level = 1; level <= pagePlan.MaxLevel; level++)
        {
            var nextSurface = _shared.Surfaces.TryRent(GetLevel(region, level));
            if (nextSurface is null)
            {
                (LacksMemory, _lacksMemoryOfOthers) = (LacksMemory || !_isLimited, _lacksMemoryOfOthers || !_isLimited); // A smaller part of the frame can have all levels
                _reducedBy |= RenderLimitKinds.LayerPixels;
                break;
            }
            HalveSurface(prev, nextSurface);
            _planeLevels.Add(nextSurface);
            prev = nextSurface;
            builtMaxLevel = level;
        }

        planeIndex = Planes.Count;
        Planes.Add(new(firstLevel, builtMaxLevel + 1));
        return true;
    }

    private static Rect32 GetLevel(Rect32 region, int level) => new(region.Left >> level, region.Top >> level, region.Right >> level, region.Bottom >> level);

    private static void DecodeEncodedSurface(LightSurface surface, int contentWidth, int contentHeight, BlendSpace blendSpace)
    {
        var pixels = surface.Pixels;
        for (var y = pixels.Top; y < Math.Min(pixels.Bottom, contentHeight); y++)
        {
            FilterKernels.DecodeRow(surface.GetRow(y)[..(Math.Min(pixels.Right, contentWidth) - pixels.Left)], blendSpace);
        }
    }

    private static void RepeatEdgePixels(LightSurface surface, int contentWidth, int contentHeight)
    {
        var pixels = surface.Pixels;
        if (contentWidth < pixels.Right)
        {
            for (var y = pixels.Top; y < Math.Min(pixels.Bottom, contentHeight); y++)
            {
                var row = surface.GetRow(y)[(contentWidth - 1 - pixels.Left)..];
                row[1..].Fill(row[0]);
            }
        }
        for (var y = contentHeight; y < pixels.Bottom; y++)
        {
            surface.GetRow(contentHeight - 1).CopyTo(surface.GetRow(y));
        }
    }

    // Exact match with ImageReduce.glsl for even sides. A page has them on each level that has a next one.
    private static void HalveSurface(LightSurface source, LightSurface destination)
    {
        var pixels = destination.Pixels;
        for (var y = pixels.Top; y < pixels.Bottom; y++)
        {
            var row0 = source.GetRow(y * 2);
            var row1 = source.GetRow(y * 2 + 1);
            var row = destination.GetRow(y);
            for (var x = 0; x < row.Length; x++)
            {
                var color0 = 0.5f * row0[x * 2] + 0.5f * row0[x * 2 + 1];
                var color1 = 0.5f * row1[x * 2] + 0.5f * row1[x * 2 + 1];
                row[x] = 0.5f * color0 + 0.5f * color1;
            }
        }
    }
}
