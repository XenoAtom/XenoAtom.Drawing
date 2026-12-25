// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

// The layers. What is in one goes into a page, moved by whole pixels. So all shapes, clips and tiles work there as in the target of the frame.
// Then the page is drawn like an image that covers whole pixels.
internal sealed partial class FrameBuilder
{
    private UnsafeList<GpuInstance> _instancesOfPass = new();

    // Whether what comes next goes into a layer with joined edges.
    private bool _joinsEdges;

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
        var paints = Images.RemoveLayersWithoutTarget();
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
        AddLayer(content.GetContent(layer), layer.Bounds, command.Opacity, layer.JoinsEdges, transform, clip);
    }

    private void AddLayer(in PictureContent content, RectF64 outerBounds, float opacity, bool joinsEdges, in Matrix3x2F64 transform, int clip)
    {
        var bounds = RectF64.Intersect(transform.TransformBounds(outerBounds), _clips[clip].Rect);
        if (bounds.IsEmpty || opacity < Paint.MinAlpha)
        {
            return;
        }
        var pixels = bounds.RoundOut();
        if (!joinsEdges)
        {
            AddLayer(content, pixels, opacity, joinsEdges, transform, clip);
            return;
        }

        // The target with samples has a limited size. Whole pixels join without help, so a larger layer is several ones.
        var size = Layers.MaxSizeWithSamples;
        for (var top = pixels.Top; top < pixels.Bottom; top += size.Height)
        {
            for (var left = pixels.Left; left < pixels.Right; left += size.Width)
            {
                if ((left > pixels.Left || top > pixels.Top) && !TryReserveDraws(clip))
                {
                    return;
                }
                AddLayer(content, Rect32.Intersect(pixels, Rect32.FromSize(left, top, size.Width, size.Height)), opacity, joinsEdges, transform, clip);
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

    private void AddLayer(in PictureContent content, Rect32 pixels, float opacity, bool joinsEdges, in Matrix3x2F64 transform, int clip)
    {
        var firstDraw = Draws.Count;
        if (_clips.Count >= _maxClips || !Layers.TryBeginLayer(new(pixels.Width, pixels.Height), firstDraw, joinsEdges, out var page, out var place))
        {
            return;
        }

        // The clip only cuts the finished layer. In a layer, nothing opaque is below a text, and only the last target gets a pattern. The target
        // with samples has no depth.
        var way = new Size32(place.X - pixels.Left, place.Y - pixels.Top);
        var area = pixels.Offset(way);
        var (hasDepth, isInJoined, look, target, gradientCount) = (_hasDepth, _joinsEdges, _textLook, Paints.Target, Paints.GradientCount);
        (_hasDepth, _joinsEdges, _textLook, Paints.Target) = (!joinsEdges, joinsEdges, look with { Order = SubpixelOrder.None }, target & ~GpuPaintTarget.Dithered);
        Add(content, transform * Matrix3x2F64.CreateTranslation(way.Width, way.Height), AddClip(new ClipState { Rect = area, Pixels = area, Solid = area, Shape = GpuShape.None }));
        (_hasDepth, _joinsEdges, _textLook, Paints.Target) = (hasDepth, isInJoined, look, target);
        Layers.EndLayer(Draws.Count);

        if (Draws.Count == firstDraw || Paints.IsFull || Math.Max(Instances.Count, Solids.Count) > _maxInstances - MaxInstancesPerFormula)
        {
            return;
        }
        if (Paints.GradientCount == gradientCount)
        {
            target &= ~GpuPaintTarget.Dithered;
        }
        var index = Paints.Paints.Count;
        Paints.Paints.Add(AsPaint(new() { Offset = new(way.Width, way.Height), Flags = (uint)GpuPaintKind.Layer | (uint)target << 16 }));
        if (Paints.IsFull)
        {
            _commandsLeft = 0; // This was the last one that has a place
        }
        Images.Add(Draws.Count, page, index, 1);
        var draw = AddDraw(new System.Numerics.Vector4(index, 0, 0, -opacity), pixels.TopLeft, clip);
        AddSolid(new(0, 0, pixels.Width, pixels.Height), pixels.TopLeft, draw, isOpaque: false, clip);
    }
}
