// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>A rasterized plane page and its mip levels stored in <see cref="CellFrame"/>.</summary>
/// <param name="FirstLevel">Index of level 0 in <see cref="CellFrame._planeLevels"/>.</param>
/// <param name="LevelCount">Number of mip levels available (at least 1).</param>
internal readonly record struct CellPlane(int FirstLevel, int LevelCount);

// Planes with perspective. Each plane is rasterized once into a pooled LightSurface mip pyramid using PlaneMath,
// and drawn as a tiled convex polygon with GpuPaintKind.Plane.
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
        if (!HasPlace())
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

        // A non-perspective plane without Scale stays sharp (checking facing against the full combined transform, including any reflected filter turn),
        // unless flipped with nested planes inside (where a page keeps the outer flip from reversing inner IsBackHidden).
        if (plane.Options.Scale is null && PlaneMath.TryGetFlatMatrix(combined, out var flat2D, out var isBackFacing))
        {
            var isTargetBackFacing = isBackFacing != _options.IsMirrored;
            if (plane.Options.IsBackHidden && isTargetBackFacing)
            {
                return;
            }
            var flatContent = content.GetContent(layer);
            if (!isTargetBackFacing || (flatContent.Effects & PictureEffects.HasPlanes) == 0)
            {
                var flatBounds = layer.GetContentInPixels(flat2D);
                if ((flatContent.Effects & (PictureEffects.Blends | PictureEffects.HasBackdrop)) == 0)
                {
                    if (!RectF64.Intersect(flatBounds, Clips[clip].Rect).IsEmpty)
                    {
                        Add(flatContent, flat2D, clip);
                    }
                }
                else
                {
                    AddLayer(flatContent, flatBounds, new CellLayer
                    {
                        Opacity = 1f,
                        BlendMode = BlendMode.SourceOver,
                        InnerBounds = layer.Bounds,
                        ClipReach = layer.ClipReach,
                    }, flat2D, clip);
                }
                return;
            }
        }

        var fullTarget = _options.PlaneTarget.IsEmpty ? (RectF64)_options.Visible : _options.PlaneTarget;

        Span<PointF64> targetVerts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        if (!PlaneMath.TryPlanPage(
            layer.Bounds, layer.ClipReach, combined, plane.Options with { IsBackHidden = false }, fullTarget,
            PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels,
            targetVerts, out var vertCount, out var pagePlan)
            || (plane.Options.IsBackHidden && pagePlan.IsBackFacing != _options.IsMirrored))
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

        // Count plane page pixels against the shared layer pixel budget (independent of Area).
        var planeContent = content.GetContent(layer);
        var needsDraw = !_isLeftOut && IsVisible(polyPixels, clip);
        if (!TryRasterizePlanePage(planeContent, pagePlan, needsDraw, isClipped: false, out var planeIndex, out var builtMaxLevel))
        {
            return;
        }

        // Compute the rebased 3x3 inverse homography from target pixels to page pixels.
        var originX = Math.Floor(polyBounds.Left);
        var originY = Math.Floor(polyBounds.Top);
        PlaneMath.ComputePolygonCentroid(targetVerts[..vertCount], out var refX, out var refY);
        if (!PlaneMath.TryComputeInverseHomography(pagePlan.PageToLocal, combined, originX, originY, refX, refY, out var homography))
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

    // Charges page pixels against the shared budget (independent of Area), renders level 0 into a pooled LightSurface
    // when needsDraw is true, decodes EncodedSrgb, repeats alignment padding, and builds mip levels 1..MaxLevel.
    private bool TryRasterizePlanePage(in PictureContent planeContent, in PlanePagePlan pagePlan, bool needsDraw, bool isClipped, out int planeIndex, out int builtMaxLevel)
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
            IsMirrored = false,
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

        if (!needsDraw)
        {
            // Unlike GPU (where partial frames skip ordinary layers outside Area), all bands of a multi-band CPU frame
            // must make identical budget decisions; a surface-less pass counts commands, clips, blurs, filters, and nested planes.
            DrawContent(planeContent, pageOptions, surface: null, default);
            (_commandsLeft, _clipsLeft, _blurredPixelsLeft) = (_inner!.Frame._commandsLeft, _inner.Frame._clipsLeft, _inner.Frame._blurredPixelsLeft);
            return false;
        }

        var baseSurface = _shared.Surfaces.TryRent(pageRect);
        if (baseSurface is null)
        {
            LacksMemory = true;
            return false;
        }

        var hasContent = DrawContent(planeContent, pageOptions, baseSurface, default);
        (_commandsLeft, _clipsLeft, _blurredPixelsLeft) = (_inner!.Frame._commandsLeft, _inner.Frame._clipsLeft, _inner.Frame._blurredPixelsLeft);
        if (!hasContent)
        {
            _shared.Surfaces.Return(baseSurface);
            return false;
        }

        // In an EncodedSrgb frame, shapes inside the plane blended in encoded sRGB; decode rows to linear light for mipmaps and sampling.
        if (_options.IsEncoded)
        {
            DecodeEncodedSurface(baseSurface, pagePlan.ContentWidth, pagePlan.ContentHeight);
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
            var nextSize = ImageLevels.GetNextSize(prev.Pixels.Size);
            var nextSurface = _shared.Surfaces.TryRent(new Rect32(Point32.Zero, nextSize));
            if (nextSurface is null)
            {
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

    private static void DecodeEncodedSurface(LightSurface surface, int contentWidth, int contentHeight)
    {
        for (var y = 0; y < contentHeight; y++)
        {
            FilterKernels.DecodeRow(surface.GetRow(y)[..contentWidth]);
        }
    }

    private static void RepeatEdgePixels(LightSurface surface, int contentWidth, int contentHeight)
    {
        var pageWidth = surface.Pixels.Width;
        var pageHeight = surface.Pixels.Height;
        if (contentWidth < pageWidth)
        {
            for (var y = 0; y < contentHeight; y++)
            {
                var row = surface.GetRow(y);
                row[contentWidth..pageWidth].Fill(row[contentWidth - 1]);
            }
        }
        if (contentHeight < pageHeight)
        {
            var lastRow = surface.GetRow(contentHeight - 1);
            for (var y = contentHeight; y < pageHeight; y++)
            {
                lastRow.CopyTo(surface.GetRow(y));
            }
        }
    }

    // Exact match with ImageReduce.glsl: box filter over the 2x2 (or up to 3x3 for odd sizes) area in linear light.
    private static void HalveSurface(LightSurface source, LightSurface destination)
    {
        var srcSize = source.Pixels.Size;
        var dstSize = destination.Pixels.Size;
        for (var dy = 0; dy < dstSize.Height; dy++)
        {
            var (ry0, ry1, ry2) = GetShares(dy, srcSize.Height);
            var sy = dy * 2;
            var row0 = source.GetRow(sy);
            var row1 = ry1 > 0 ? source.GetRow(sy + 1) : default;
            var row2 = ry2 > 0 ? source.GetRow(sy + 2) : default;
            var dstRow = destination.GetRow(dy);

            for (var dx = 0; dx < dstSize.Width; dx++)
            {
                var (cx0, cx1, cx2) = GetShares(dx, srcSize.Width);
                var sx = dx * 2;
                var c0 = cx0 * row0[sx];
                if (cx1 > 0) c0 += cx1 * row0[sx + 1];
                if (cx2 > 0) c0 += cx2 * row0[sx + 2];
                var color = ry0 * c0;

                if (ry1 > 0)
                {
                    var c1 = cx0 * row1[sx];
                    if (cx1 > 0) c1 += cx1 * row1[sx + 1];
                    if (cx2 > 0) c1 += cx2 * row1[sx + 2];
                    color += ry1 * c1;
                }
                if (ry2 > 0)
                {
                    var c2 = cx0 * row2[sx];
                    if (cx1 > 0) c2 += cx1 * row2[sx + 1];
                    if (cx2 > 0) c2 += cx2 * row2[sx + 2];
                    color += ry2 * c2;
                }
                dstRow[dx] = color;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static (float S0, float S1, float S2) GetShares(int index, int size)
        {
            if (size == 1)
            {
                return (1f, 0f, 0f);
            }
            if ((size & 1) == 0)
            {
                return (0.5f, 0.5f, 0f);
            }
            var count = size / 2;
            var inv = 1f / size;
            return ((count - index) * inv, count * inv, (index + 1) * inv);
        }
    }
}
