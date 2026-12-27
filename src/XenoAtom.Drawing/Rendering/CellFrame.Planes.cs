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
        var fullTarget = (RectF64)_options.Visible;
        var combined = plane.Transform * (Matrix4x4F64)transform;

        Span<PointF64> targetVerts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        if (!PlaneMath.TryPlanPage(
            layer.Bounds, layer.ClipReach, combined, plane.Options, fullTarget,
            PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels,
            targetVerts, out var vertCount, out var pagePlan))
        {
            return;
        }

        if (pagePlan.IsScaleReduced)
        {
            _reducedBy |= RenderLimitKinds.ImageSize;
        }

        var polyBounds = ComputePolygonBounds(targetVerts[..vertCount]);
        var polyPixels = polyBounds.RoundOut();
        if (RectF64.Intersect(polyBounds, Clips[clip].Rect).IsEmpty)
        {
            return;
        }

        // Count plane page pixels against the shared layer pixel budget (independent of Area).
        var pageRect = new Rect32(0, 0, pagePlan.PageWidth, pagePlan.PageHeight);
        if (!TryTakePixels(pageRect))
        {
            return;
        }

        if (_isLeftOut || !IsVisible(polyPixels, clip))
        {
            return;
        }

        // Compute the rebased 3x3 inverse homography from target pixels to page pixels.
        var originX = Math.Floor(polyBounds.Left);
        var originY = Math.Floor(polyBounds.Top);
        ComputePolygonCentroid(targetVerts[..vertCount], out var refX, out var refY);
        if (!PlaneMath.TryComputeInverseHomography(pagePlan.PageToLocal, combined, originX, originY, refX, refY, out var homography))
        {
            return;
        }

        // Rent and render level 0 of the plane's page (with LCD text off and transparent background).
        var baseSurface = _shared.Surfaces.TryRent(pageRect);
        if (baseSurface is null)
        {
            LacksMemory = true;
            return;
        }

        var planeContent = content.GetContent(layer);
        var pageOptions = _options with
        {
            Matrix = pagePlan.ContentToPage,
            Visible = pageRect,
            Cut = pageRect,
            Way = default,
            DitheredBits = 0,
            Text = _options.Text with { Look = _options.Text.Look with { Order = SubpixelOrder.None } },
            SeamlessBounds = null,
            Blurs = _options.Blurs with { View = pageRect.Size },
            MaxCommands = _commandsLeft,
            MaxClips = _clipsLeft,
            MaxBlurredPixels = _blurredPixelsLeft,
            MaxLayers = _options.MaxLayers - _layerCount - 1,
        };

        var hasContent = DrawContent(planeContent, pageOptions, baseSurface, default);
        (_commandsLeft, _clipsLeft, _blurredPixelsLeft) = (_inner!.Frame._commandsLeft, _inner.Frame._clipsLeft, _inner.Frame._blurredPixelsLeft);
        if (!hasContent)
        {
            _shared.Surfaces.Return(baseSurface);
            return;
        }

        // In an EncodedSrgb frame, shapes inside the plane blended in encoded sRGB; decode to linear light for mipmaps and sampling.
        if (_options.IsEncoded)
        {
            DecodeEncodedSurface(baseSurface);
        }

        var firstLevel = _planeLevels.Count;
        _planeLevels.Add(baseSurface);

        // Generate mip levels 1..MaxLevel using the exact box filter of ImageReduce.glsl.
        var prev = baseSurface;
        var builtMaxLevel = 0;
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

        var planeIndex = Planes.Count;
        Planes.Add(new(firstLevel, builtMaxLevel + 1));

        // Add the convex polygon into the reusable path buffer and emit a tiled item with GpuPlanePaint.
        var paintIndex = _paints.Add(GpuPlanePaint.Create(homography, builtMaxLevel, pageRect.Size, _paints.Target, (uint)planeIndex));
        var path = AddPolygonPath(targetVerts[..vertCount], polyBounds);
        var tileResult = _batch.Add(path, FillRule.NonZero, null, Matrix3x2F64.Identity, GetView(clip));
        AddPixels(new CellItem
        {
            Kind = CellItemKind.Tiles,
            Index = tileResult,
            Color = new(0, 0, 0, 1),
            Paint = paintIndex + 1,
            FillRule = FillRule.NonZero,
            IsOpaque = false,
            Clip = clip,
        }, polyPixels, clip);
    }

    private PicturePath AddPolygonPath(ReadOnlySpan<PointF64> vertices, RectF64 bounds)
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

    private static void DecodeEncodedSurface(LightSurface surface)
    {
        const float minAlpha = 1f / 32768f;
        var rect = surface.Pixels;
        for (var y = rect.Top; y < rect.Bottom; y++)
        {
            var row = surface.GetRow(y);
            for (var x = 0; x < row.Length; x++)
            {
                var c = row[x];
                row[x] = c.W > minAlpha ? Color.FromPremultiplied(c).ToLinear() : default;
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
