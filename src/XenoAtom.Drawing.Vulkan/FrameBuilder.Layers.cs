// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

// The layers. What is in one goes into a page, moved by whole pixels. So all shapes, clips and tiles work there as in the target of the frame.
// Then the page is drawn like an image that covers whole pixels.
internal sealed partial class FrameBuilder
{
    private UnsafeList<GpuInstance> _instancesOfPass = new();

    // Whether what comes next goes into a seamless layer.
    private bool _isSeamless;

    /// <summary>The passes of the frame, and the pages of its layers.</summary>
    public readonly LayerPlan Layers = new();

    /// <summary>Gets the instances of a pass, until the next call.</summary>
    /// <param name="pass">The pass, after <see cref="LayerPlan.Complete"/>.</param>
    /// <param name="all"><see cref="Solids"/> or <see cref="Instances"/>.</param>
    public ReadOnlySpan<GpuInstance> GetInstances(in LayerPass pass, ReadOnlySpan<GpuInstance> all)
    {
        if (!Layers.HasLayers)
        {
            return all;
        }
        var ranges = Layers.GetRanges(pass);
        if (ranges.Length == 1)
        {
            return Get(ranges[0], all);
        }
        _instancesOfPass.Clear();
        foreach (var range in ranges)
        {
            var instances = Get(range, all);
            var count = _instancesOfPass.Count;
            _instancesOfPass.UnsafeSetCount(count + instances.Length);
            instances.CopyTo(_instancesOfPass.AsSpan()[count..]);
        }
        return _instancesOfPass.AsSpan();

        static ReadOnlySpan<GpuInstance> Get(DrawRange range, ReadOnlySpan<GpuInstance> all) => all[ImageBatches.Find(range.First, all)..ImageBatches.Find(range.End, all)];
    }

    /// <summary>Removes the layers whose page has no texture. What is below and above them stays.</summary>
    public void RemoveLayersWithoutTarget()
    {
        var (paints, draws) = (new HashSet<int>(), new List<int>());
        Images.RemoveLayersWithoutTarget(paints, draws);
        Layers.LeaveOut(draws);
        var count = 0;
        foreach (ref readonly var instance in Instances.AsSpan())
        {
            var color = Draws[instance.DrawIndex].Color;
            if (color.W >= 0 || !paints.Contains((int)color.X))
            {
                Instances[count++] = instance;
            }
        }
        Instances.UnsafeSetCount(count);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddLayer(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        ref readonly var layer = ref content.GetLayer(command);
        if (layer.Style.Filter != default)
        {
            AddFilteredLayer(content, layer, command.Opacity, transform, clip);
        }
        else if (layer.Style.BlendMode == BlendMode.SourceOver)
        {
            AddLayer(content.GetContent(layer), layer.Bounds, command.Opacity, layer.Style.IsSeamless, transform, clip);
        }
        else
        {
            AddBlendedLayer(content.GetContent(layer), layer, command.Opacity, transform, clip);
        }
    }

    private void AddLayer(in PictureContent content, RectF64 outerBounds, float opacity, bool isSeamless, in Matrix3x2F64 transform, int clip)
    {
        var pixels = GetPixelsOfLayer(transform.TransformBounds(outerBounds), content.Effects, clip);
        if (!pixels.IsEmpty && opacity >= Paint.MinAlpha)
        {
            AddLayerInParts(content, new() { Opacity = opacity, IsSeamless = isSeamless, Pixels = pixels, Area = pixels }, transform, clip);
        }
    }

    private void AddLayerInParts(in PictureContent content, in LayerUse use, in Matrix3x2F64 transform, int clip)
    {
        var pixels = use.Pixels;
        if (!use.IsSeamless)
        {
            AddLayer(content, pixels, use, transform, clip);
            return;
        }

        // The target with samples has a limited size. Whole pixels have no seams, so a larger layer is several ones.
        var size = Layers.MaxSizeWithSamples;
        for (var top = pixels.Top; top < pixels.Bottom; top += size.Height)
        {
            for (var left = pixels.Left; left < pixels.Right; left += size.Width)
            {
                var part = Rect32.Intersect(pixels, Rect32.FromSize(left, top, size.Width, size.Height));
                if (part.TopLeft == pixels.TopLeft)
                {
                    AddLayer(content, part, use, transform, clip);
                }
                else if (TryReserveDraws(clip))
                {
                    AddLayer(content, part, use with { Pixels = part, Area = part }, transform, clip);
                }
                else
                {
                    return;
                }
            }
        }
    }

    // A layer is one command, and each of its other parts needs a draw too.
    private bool TryReserveDraws(int clip)
    {
        if (_commandsLeft == 0)
        {
            return false;
        }
        _commandsLeft--;
        return TryReserveInnerDraw(clip);
    }

    // Draws the layer, or one of its parts. The first part also draws around the whole layer.
    private void AddLayer(in PictureContent content, Rect32 pixels, in LayerUse use, in Matrix3x2F64 transform, int clip)
    {
        var firstDraw = Draws.Count;
        var visible = GetVisible(pixels);
        if (visible.IsEmpty)
        {
            // The area can still have pixels around the layer that it changes.
            if (use.Mode.ReachesOut() && TryBeginBlending(use.Mode, use.Area, Layers.Level))
            {
                AddTransparentAround(use.Pixels, use.Area, clip);
                EndBlending(use.Mode, use.Area, use.Group, firstDraw);
            }
            return;
        }

        // A blend mode or a backdrop ends the samples of the whole layer: a later shape does not know which part of a pixel the ones before it cover. This
        // is so in the area too, wherever the mode is. So such a layer is drawn completely.
        var isWhole = use.IsSeamless && (content.Effects & PictureEffects.Blends) != 0;
        var drawn = isWhole ? pixels : visible;
        if (_clips.Count >= _maxClips || !Layers.TryBeginLayer(new(drawn.Width, drawn.Height), firstDraw, use.IsSeamless, out var page, out var place))
        {
            return;
        }

        // The clip only cuts the finished layer. In it, all of its pixels count, but the page only has a place for the ones that are drawn.
        var way = new Size32(place.X - drawn.Left, place.Y - drawn.Top);
        var clipOfLayer = AddClipOfLayer(pixels.Offset(way), drawn.Offset(way));
        AddContent(content, null, use.IsSeamless, isWhole, transform * Matrix3x2F64.CreateTranslation(way.Width, way.Height), _way + way, _view, clipOfLayer);

        var hasContent = Layers.HasDraws(Draws.Count);
        var isVisible = (hasContent || use.Mode.ReachesOut()) && !Paints.IsFull && Math.Max(Instances.Count, Solids.Count) <= _maxInstances - MaxInstancesPerFormula
            && (use.Mode == BlendMode.SourceOver || TryBeginBlending(use.Mode, use.Area, Layers.Level - 1));
        Layers.EndLayer(Draws.Count);
        if (!isVisible)
        {
            return;
        }

        var color = Vector4.Zero;
        if (hasContent)
        {
            // The gradients of the picture count, not the ones that are drawn, or a part of the frame would have another pattern.
            var paintTarget = GetPaintTarget(use.Mode);
            if ((content.Effects & PictureEffects.HasSlowChanges) == 0)
            {
                paintTarget &= ~GpuPaintTarget.Dithered;
            }
            var index = Paints.Paints.Count;
            Paints.Paints.Add(ImagePaints.AsPaint(new() { Offset = new(way.Width, way.Height), Flags = (uint)GpuPaintKind.Layer | (uint)paintTarget << 16 }));
            if (Paints.IsFull)
            {
                _commandsLeft = 0; // This was the last one that has a place
            }
            Images.Add(Draws.Count, page, index, 1);
            color = new(index, 0, 0, -use.Opacity);
        }
        AddFinishedLayer(use, visible, color, isEffect: false, clip);
    }

    // The clip around what is in a layer, in its page, and the pixels of it that the page has.
    private int AddClipOfLayer(Rect32 pixels, Rect32 drawn) => AddClip(new ClipState { Rect = pixels, Pixels = pixels, Solid = pixels, Shape = GpuShape.None }, drawn);

    // Draws what is in a layer. In it, nothing opaque is below a text, and only the last target gets a pattern. The target with samples has no depth.
    // With some bounds, the content is a seamless layer in this one. Whole means all pixels that the page has, and not only the ones of the area.
    private void AddContent(in PictureContent content, RectF64? seamlessBounds, bool isSeamless, bool isWhole, in Matrix3x2F64 transform, Size32 way, Size32 view, int clip)
    {
        var outer = (_hasDepth, _isSeamless, _textLook, Paints.Target, _cut, _way, _view);
        var (firstOfArea, areaCount) = (_firstOfArea, _area.Count);
        if (isWhole)
        {
            _firstOfArea = areaCount;
            _area.Add(_clips[clip].Drawn.Offset(new(-way.Width, -way.Height)));
        }
        (_hasDepth, _isSeamless, _textLook) = (!isSeamless, isSeamless, _textLook with { Order = SubpixelOrder.None });
        Paints.Target &= ~GpuPaintTarget.Dithered;
        (_cut, _way, _view) = (_clips[clip].Drawn, way, view);
        if (seamlessBounds is { } bounds)
        {
            AddLayer(content, bounds, 1, isSeamless: true, transform, clip);
        }
        else
        {
            Add(content, transform, clip);
        }
        (_hasDepth, _isSeamless, _textLook, Paints.Target, _cut, _way, _view) = outer;
        _firstOfArea = firstOfArea;
        _area.UnsafeSetCount(areaCount);
    }

    // Shows the visible pixels of a finished layer with a paint, or removes something from the ones below if it is empty.
    private void AddFinishedLayer(in LayerUse use, Rect32 visible, Vector4 paint, bool isEffect, int clip)
    {
        var firstDraw = Draws.Count;
        var draw = AddDraw(paint, visible.TopLeft, clip);
        AddSolid(new(0, 0, visible.Width, visible.Height), visible.TopLeft, draw, isOpaque: false, clip);
        if (use.Mode == BlendMode.SourceOver)
        {
            if (isEffect)
            {
                AddEffect(visible, use.Group, firstDraw);
            }
            else if (IsLarge(visible))
            {
                AddLargeArea(visible, isOpaque: false, clip);
            }
        }
        else
        {
            AddTransparentAround(use.Pixels, use.Area, clip);
            EndBlending(use.Mode, use.Area, use.Group, firstDraw);
        }
    }
}
