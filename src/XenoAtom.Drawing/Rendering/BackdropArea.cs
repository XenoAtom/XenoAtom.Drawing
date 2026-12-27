// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>Finds what a renderer must draw for a part of a frame, if it has a <see cref="Backdrop"/> or a <see cref="LayerOptions.BackdropFilter"/> with a blur.</summary>
/// <remarks>
/// Such a backdrop reads the pixels around its own ones. If only a part of them was drawn again, it would mix the colors of two frames. So where the part
/// touches a backdrop, this one is drawn completely, with all that it reads. This can touch another one.
/// </remarks>
internal static class BackdropArea
{
    // Each one finds the backdrops that touch the ones of the last one. More of them in a row are rare, and then the frame is drawn completely.
    private const int MaxPasses = 8;

    // As in PictureComparer: pictures can draw each other, and a thread can have too little stack.
    private const int MaxVisits = 1 << 20;
    private const int MaxDepth = 128;

    /// <summary>Gets the pixels that have to be drawn, so that all of them have the colors of the whole frame.</summary>
    /// <param name="content">The frame.</param>
    /// <param name="matrix">Moves it to pixels.</param>
    /// <param name="area">The pixels that are needed.</param>
    /// <param name="view">The pixels of the target.</param>
    /// <returns>These pixels in the target, and more of them around backdrops.</returns>
    public static PixelArea GetAreaToDraw(in PictureContent content, in Matrix3x2F64 matrix, in PixelArea area, Rect32 view)
    {
        var result = area.Intersect(view);
        if ((content.Effects & PictureEffects.HasBlurredBackdrop) == 0)
        {
            return result;
        }
        var visits = MaxVisits;
        for (var i = 0; i < MaxPasses; i++)
        {
            if (result.IsEmpty || (result.Count == 1 && result[0] == view))
            {
                return result;
            }
            var hasMore = false;
            if (!TryAdd(content, matrix, view, view, default, view, 0, ref visits, ref result, ref hasMore))
            {
                break;
            }
            if (!hasMore)
            {
                return result;
            }
        }
        return PixelArea.Everything.Intersect(view);
    }

    // A clip around a picture limits what it shows, not what a backdrop reads. Only a layer starts a new surface, unless it is open.
    // Reach is how far the blurs of the layers around it move what is in this content. Returns false if this takes too long.
    private static bool TryAdd(in PictureContent content, in Matrix3x2F64 matrix, RectF64 visible, RectF64 surface, SizeF64 reach, Rect32 view, int depth, ref int visits, ref PixelArea area, ref bool hasMore)
    {
        if ((content.Effects & PictureEffects.HasBlurredBackdrop) == 0 || visible.IsEmpty)
        {
            return true;
        }
        if (depth == MaxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            return false;
        }
        var everything = new SizeF64(view.Width, view.Height);
        foreach (ref readonly var command in content.Commands)
        {
            if (--visits < 0)
            {
                return false;
            }
            if (command.Kind is not (PictureCommandKind.Picture or PictureCommandKind.Layer or PictureCommandKind.Backdrop or PictureCommandKind.Plane or PictureCommandKind.Space))
            {
                continue;
            }
            var transform = content.GetTransform(command.Transform) * matrix;
            var inner = content.GetVisible(command, matrix, visible);
            switch (command.Kind)
            {
                case PictureCommandKind.Picture:
                    if (!TryAdd(((Picture)content.Objects[command.Shape]).Content, transform, inner, surface, reach, view, depth + 1, ref visits, ref area, ref hasMore))
                    {
                        return false;
                    }
                    break;
                case PictureCommandKind.Layer:
                    ref readonly var layer = ref content.GetLayer(command);
                    if (layer.Style.HasSharpEdges)
                    {
                        if (!TryAdd(content.GetContent(layer), transform, inner, surface, reach, view, depth + 1, ref visits, ref area, ref hasMore))
                        {
                            return false;
                        }
                        break;
                    }
                    SizeF64 blur = content.GetReach(layer, transform);
                    var outer = RectF64.Intersect(inner, content.GetBoundsInPixels(layer, transform).Inflate(1));
                    if (content.TryGetBackdropOfLayer(layer, out var backdrop))
                    {
                        AddBackdrop(RectF64.Intersect(outer, content.GetPixelsWithBackdrop(layer, backdrop, transform)),
                            HasBlurredBackdropInFilter(content, backdrop) ? everything : content.GetReachBelow(layer, backdrop, transform), GetReadable(content, backdrop, transform), ref area, ref hasMore);
                    }

                    // A region cuts the finished layer, but not what a backdrop in it can read. In an open layer, that is also what is below.
                    var filter = layer.Style.Filter;
                    var whole = filter.HasGraph && content.GetFilterGraph(filter, out _).HasRegions ? inner : outer;
                    if (HasBlurredBackdropInFilter(content, command))
                    {
                        AddBackdrop(outer, everything, whole, ref area, ref hasMore);
                    }
                    var pixels = Inflate(whole, blur);
                    if (!TryAdd(content.GetContent(layer), transform, pixels, layer.Style.IsOpen ? surface : pixels, reach + blur, view, depth + 1, ref visits, ref area, ref hasMore))
                    {
                        return false;
                    }
                    break;
                case PictureCommandKind.Plane:
                {
                    ref readonly var plane = ref content.GetPlane(command);
                    ref readonly var planeLayer = ref content.GetPlaneLayer(plane);
                    var planeContent = content.GetContent(planeLayer);
                    if (plane.Options.Scale is null && PlaneMath.TryGetFlatMatrix(plane.Transform * (Matrix4x4F64)transform, out var flat2D, out var isBackFacing)
                        && !(plane.Options.IsBackHidden && isBackFacing)
                        && (!isBackFacing || (planeContent.Effects & PictureEffects.HasPlanes) == 0))
                    {
                        var flatPixels = RectF64.Intersect(inner, planeLayer.GetContentInPixels(flat2D).Inflate(1));
                        if (!TryAdd(planeContent, flat2D, flatPixels, flatPixels, reach, view, depth + 1, ref visits, ref area, ref hasMore))
                        {
                            return false;
                        }
                    }
                    break;
                }
                case PictureCommandKind.Space:
                {
                    ref readonly var space = ref content.GetSpace(command);
                    ref readonly var spaceLayer = ref content.GetSpaceLayer(space);
                    var spaceContent = content.GetContent(spaceLayer);
                    var children = content.GetSpaceChildren(space);
                    for (var i = 0; i < children.Length; i++)
                    {
                        ref readonly var child = ref children[i];
                        if (child.IsExplicitPlane)
                        {
                            ref readonly var childCmd = ref spaceContent.Commands[child.FirstCommand];
                            ref readonly var plane = ref spaceContent.GetPlane(childCmd);
                            ref readonly var planeLayer = ref spaceContent.GetPlaneLayer(plane);
                            if (plane.Options.Scale is null && PlaneMath.TryGetFlatMatrix(plane.Transform * (Matrix4x4F64)transform, out var flat2D, out var isBackFacing)
                                && !(plane.Options.IsBackHidden && isBackFacing)
                                && (!isBackFacing || (planeLayer.Style.Effects & PictureEffects.HasPlanes) == 0))
                            {
                                var childInner = spaceContent.GetVisible(childCmd, transform, inner);
                                var flatPixels = RectF64.Intersect(childInner, planeLayer.GetContentInPixels(flat2D).Inflate(1));
                                if (!TryAdd(spaceContent.GetContent(planeLayer), flat2D, flatPixels, flatPixels, reach, view, depth + 1, ref visits, ref area, ref hasMore))
                                {
                                    return false;
                                }
                            }
                        }
                        else if ((child.Effects & PictureEffects.HasBlurredBackdrop) != 0)
                        {
                            var childContent = content.GetSpaceChildContent(space, child);
                            var childPixels = RectF64.Intersect(inner, child.Effects.GetPixels(child.ClipReach.GetPixels(child.Bounds, transform)).Inflate(1));
                            if (!TryAdd(childContent, transform, childPixels, childPixels, reach, view, depth + 1, ref visits, ref area, ref hasMore))
                            {
                                return false;
                            }
                        }
                    }
                    break;
                }
                default:
                    var changed = RectF64.Intersect(content.GetBoundsInPixels(command, matrix), inner);
                    SizeF64 reachBelow = HasBlurredBackdropInFilter(content, command) ? everything : content.GetReachOfBackdrop(command, transform);
                    AddBackdrop(changed, reachBelow, GetReadable(content, command, transform), ref area, ref hasMore);
                    break;
            }
        }
        return true;

        // The backdrop of a layer never reads what is beside its area.
        RectF64 GetReadable(in PictureContent content, in PictureCommand backdrop, in Matrix3x2F64 transform)
            => content.GetBackdrop(backdrop.Shape).HasGraph ? RectF64.Intersect(surface, transform.TransformBounds(content.GetRect(backdrop.Shape)).Inflate(1)) : surface;

        // What the backdrop can read is in the layer around it. The blur of this layer reads that for the pixels beside it.
        void AddBackdrop(RectF64 pixels, SizeF64 blur, RectF64 readable, ref PixelArea area, ref bool hasMore)
        {
            if (blur == default || pixels.IsEmpty)
            {
                return;
            }
            var (seen, isTouched) = (Inflate(pixels, reach), false);
            for (var i = 0; i < area.Count; i++)
            {
                isTouched |= seen.IntersectsWith(area[i]);
            }
            if (!isTouched)
            {
                return;
            }
            var needed = Rect32.Intersect(Inflate(RectF64.Intersect(Inflate(pixels, blur), readable), reach).RoundOut(), view);
            for (var i = 0; i < area.Count; i++)
            {
                if (area[i].Contains(needed))
                {
                    return;
                }
            }
            (area, hasMore) = (area.Union(needed), true);
        }
    }

    // A backdrop in a picture that a step draws reads this picture. Such a filter is rare, so it is drawn completely.
    private static bool HasBlurredBackdropInFilter(in PictureContent content, in PictureCommand command)
        => content.GetGraphWithPictures(command) is { } graph && (graph.EffectsOfPictures & PictureEffects.HasBlurredBackdrop) != 0;

    private static RectF64 Inflate(RectF64 rect, SizeF64 reach)
        => rect.IsEmpty ? default : new(rect.Left - reach.Width, rect.Top - reach.Height, rect.Right + reach.Width, rect.Bottom + reach.Height);
}
