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

    /// <summary>Gets how many finished layers and backdrops the frame shows.</summary>
    public int DrawnLayerCount { get; private set; }

    /// <summary>Removes the layers whose page has no texture. What is below and above them stays.</summary>
    public void RemoveLayersWithoutTarget()
    {
        var (paints, draws) = (new HashSet<int>(), new List<int>());
        AddLimit(RenderLimitKinds.Memory);
        Images.RemoveLayersWithoutTarget(paints, draws);
        foreach (ref readonly var pass in Layers.Passes)
        {
            foreach (ref readonly var use in Layers.GetUses(pass))
            {
                if (use.Second is { Target: null })
                {
                    draws.Add(use.FirstDraw);
                }
            }
        }
        draws.Sort();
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
        var hasBackdrop = content.TryGetBackdropOfLayer(layer, out _);
        if (hasBackdrop)
        {
            SetBelow(transform);
        }
        DrawLayer(content, command, layer, transform, clip);
        if (hasBackdrop || layer.Style.IsOpen)
        {
            ContinueSeamless(); // Its backdrop or the ones in it can have interrupted what is around the layer
        }
    }

    private void DrawLayer(in PictureContent content, in PictureCommand command, in PictureLayer layer, in Matrix3x2F64 transform, int clip)
    {
        if (content.IsOnlyMoved(command, BlendSpace))
        {
            var isSharp = _isSharp;
            _isSharp |= layer.Style.HasSharpEdges;
            Add(content.GetContentWithoutLayer(layer), transform, clip);
            _isSharp = isSharp;
        }
        else if (layer.Style.Filter != default || !layer.Style.HasSpaceOf(BlendSpace))
        {
            AddFilteredLayer(content, layer, command.Opacity, transform, clip);
        }
        else
        {
            AddLayerWithoutFilter(content.GetContent(layer), layer, command.Opacity, transform, clip);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddLayerWithoutFilter(in PictureContent content, in PictureLayer layer, float opacity, in Matrix3x2F64 transform, int clip)
    {
        if (NeedsPage(content, layer, opacity, transform, clip, out var use))
        {
            AddLayerWithPage(content, use, transform, clip);
        }
    }

    // If a layer needs no page, it is drawn here, or nothing of it can be seen.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool NeedsPage(in PictureContent content, in PictureLayer layer, float opacity, in Matrix3x2F64 transform, int clip, out LayerUse use)
    {
        var mode = layer.Style.BlendMode;
        var pixels = GetPixelsOfLayer(layer.GetContentInPixels(transform), content.Effects, clip);
        use = new() { Opacity = opacity, IsSeamless = layer.Style.IsSeamless, Mode = mode, Pixels = pixels, Area = mode.ReachesOut() ? _clips[clip].Pixels : pixels };
        if (mode == BlendMode.SourceOver)
        {
            return !pixels.IsEmpty && opacity >= Paint.MinAlpha;
        }
        if (TryBlendDirectly(content, use, transform, clip))
        {
            return false;
        }
        use.Group = Layers.AddGroup();
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void SetBelow(in Matrix3x2F64 transform) => _below = GetBelow(transform);

    // The bounds are in pixels.
    private void AddLayer(in PictureContent content, RectF64 bounds, float opacity, bool isSeamless, in Matrix3x2F64 transform, int clip)
    {
        var pixels = GetPixelsOfLayer(bounds, content.Effects, clip);
        if (!pixels.IsEmpty && opacity >= Paint.MinAlpha)
        {
            AddLayerWithPage(content, new() { Opacity = opacity, IsSeamless = isSeamless, Pixels = pixels, Area = pixels }, transform, clip);
        }
    }

    // For a draw that has no command of its own.
    private bool TryReserveDraws(int clip)
    {
        if (_commandsLeft == 0)
        {
            return false;
        }
        _commandsLeft--;
        return TryReserveInnerDraw(clip);
    }

    // Draws the content into a page, and then the page.
    private void AddLayerWithPage(in PictureContent content, in LayerUse use, in Matrix3x2F64 transform, int clip)
    {
        if (TryBeginPage(content, use, transform, clip, out var open))
        {
            AddContent(content, null, use.IsSeamless, open.IsWhole, open.Page.HasDepth, open.Transform, open.WayOfContent, _view, open.Clip);
            EndPage(content, use, open, clip);
        }
    }

    // What the end of a layer has to know from its beginning.
    private struct OpenPage
    {
        public LayerPage Page;

        /// <summary>From the pixels around the layer to the ones of its page.</summary>
        public Size32 Way;

        /// <summary>From the pixels of the target to the ones of its page.</summary>
        public Size32 WayOfContent;

        /// <summary>The matrix for its content.</summary>
        public Matrix3x2F64 Transform;

        /// <summary>The pixels that are drawn when it is finished.</summary>
        public Rect32 Visible;

        /// <summary>The clip for its content.</summary>
        public int Clip;

        /// <summary>How many open layers are around it.</summary>
        public int OpenCount;

        /// <summary>Whether its page has all of its pixels.</summary>
        public bool IsWhole;
    }

    // Returns false if nothing of the layer is drawn.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryBeginPage(in PictureContent content, in LayerUse use, in Matrix3x2F64 transform, int clip, out OpenPage open)
    {
        open = default;
        var (pixels, firstDraw) = (use.Pixels, Draws.Count);
        var visible = GetVisible(pixels);
        if (visible.IsEmpty)
        {
            // The area can still have pixels around the layer that it changes.
            if (use.Mode.ReachesOut() && TryBeginBlending(use.Mode, use.Area, Layers.Level))
            {
                AddTransparentAround(use.Pixels, use.Area, clip);
                EndBlending(use.Mode, use.Area, use.Group, firstDraw);
            }
            return false;
        }

        var isWhole = content.Effects.InterruptsSamples(use.IsSeamless);
        var drawn = isWhole ? pixels : visible;
        if (_clips.Count >= _maxClips)
        {
            AddLimit(RenderLimitKinds.Shapes);
            return false;
        }
        var hasDepth = NeedsDepth(content, use.IsSeamless);
        if (!Layers.TryBeginLayer(new(drawn.Width, drawn.Height), firstDraw, use.IsSeamless, out open.Page, out var place, hasDepth))
        {
            return false;
        }

        // The clip only cuts the finished layer. In it, all of its pixels count, but the page only has a place for the ones that are drawn.
        var way = new Size32(place.X - drawn.Left, place.Y - drawn.Top);
        open.Clip = AddClipOfLayer(pixels.Offset(way), drawn.Offset(way));
        open.OpenCount = _openLayers.Count;
        if ((content.Effects & PictureEffects.IsOpen) != 0)
        {
            _openLayers.Add(new() { Level = Layers.Level, Way = _way + way, Pixels = drawn, Clip = clip, WayBelow = _way, DrawnBelow = _cut });
        }
        (open.Way, open.WayOfContent, open.Transform) = (way, _way + way, transform * Matrix3x2F64.CreateTranslation(way.Width, way.Height));
        (open.Visible, open.IsWhole) = (visible, isWhole);
        return true;
    }

    // Draws the finished page.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void EndPage(in PictureContent content, in LayerUse use, in OpenPage open, int clip)
    {
        _openLayers.UnsafeSetCount(open.OpenCount);
        var hasContent = Layers.HasDraws(Draws.Count);
        var isVisible = (hasContent || use.Mode.ReachesOut()) && HasPlaceForLayer()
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
            var index = Paints.Add(ImagePaints.AsPaint(new() { Offset = new(open.Way.Width, open.Way.Height), Flags = (uint)GpuPaintKind.Layer | (uint)paintTarget << 16 }));
            if (Paints.IsFull)
            {
                _commandsLeft = 0; // This was the last one that has a place
            }
            Images.Add(Draws.Count, open.Page, index, 1);
            color = new(index, 0, 0, -use.Opacity);
        }
        AddFinishedLayer(use, open.Visible, color, isEffect: false, clip);
    }

    private bool HasPlaceForLayer()
    {
        if (!Paints.IsFull && Math.Max(Instances.Count, Solids.Count) <= _maxInstances - MaxInstancesPerFormula)
        {
            return true;
        }
        AddLimit(RenderLimitKinds.Shapes);
        return false;
    }

    // The clip around what is in a layer, in its page, and the pixels of it that the page has.
    private int AddClipOfLayer(Rect32 pixels, Rect32 drawn) => AddClip(new ClipState { Rect = pixels, Pixels = pixels, Solid = pixels, Shape = GpuShape.None }, drawn);

    // A layer with at most a few direct shapes costs less to overdraw than to clear and write a depth target.
    private bool NeedsDepth(in PictureContent content, bool isSeamless)
    {
        // A filter sees a seamless layer as one finished image, not the shapes inside it.
        if (isSeamless)
        {
            return false;
        }
        if (content.Commands.Length > 3)
        {
            return true;
        }
        foreach (ref readonly var command in content.Commands)
        {
            // These commands can draw many overlapping shapes directly into this page.
            if (command.HasGlyphs || command.Kind is PictureCommandKind.Picture or PictureCommandKind.Space
                || (command.Kind == PictureCommandKind.Layer && content.IsOnlyMoved(command, BlendSpace)))
            {
                return true;
            }
        }
        return false;
    }

    // Draws what is in a layer. In it, nothing opaque is below a text, and only the last target gets a pattern. In a seamless layer, nothing is hidden by its depth.
    // With some bounds, the content is a seamless layer in this one. Whole means all pixels that the page has, and not only the ones of the area.
    private void AddContent(in PictureContent content, RectF64? seamlessBounds, bool isSeamless, bool isWhole, bool hasDepth, in Matrix3x2F64 transform, Size32 way, FilterView view, int clip)
    {
        var outer = (_hasDepth, _isSeamless, _textLook, Paints.Target, _cut, _way, _wayOfPaints, _view);
        var (firstOfArea, areaCount) = (_firstOfArea, _area.Count);
        if (isWhole)
        {
            _firstOfArea = areaCount;
            _area.Add(_clips[clip].Drawn.Offset(new(-way.Width, -way.Height)));
        }
        (_hasDepth, _isSeamless, _textLook) = (hasDepth && !isSeamless, isSeamless, _textLook with { Order = SubpixelOrder.None });
        Paints.Target &= ~GpuPaintTarget.Dithered;
        (_cut, _way, _wayOfPaints, _view) = (_clips[clip].Drawn, way, GetWayOfPaints(way, _clips[clip].Rect), view);
        if (seamlessBounds is { } bounds)
        {
            AddLayer(content, bounds, 1, isSeamless: true, transform, clip);
        }
        else
        {
            Add(content, transform, clip);
        }
        (_hasDepth, _isSeamless, _textLook, Paints.Target, _cut, _way, _wayOfPaints, _view) = outer;
        _firstOfArea = firstOfArea;
        _area.UnsafeSetCount(areaCount);
    }

    // Shows the visible pixels of a finished layer with a paint, or removes something from the ones below if it is empty.
    private void AddFinishedLayer(in LayerUse use, Rect32 visible, Vector4 paint, bool isEffect, int clip)
    {
        var pixels = use.Pixels;
        var firstDraw = Draws.Count;
        DrawnLayerCount++;
        var draw = AddDraw(paint, visible.TopLeft, clip);
        AddSolid(new(0, 0, visible.Width, visible.Height), visible.TopLeft, draw, isOpaque: false, clip);
        if (use.Mode == BlendMode.SourceOver)
        {
            if (isEffect)
            {
                AddEffect(visible, use.Group, firstDraw);
            }
            else if (IsLarge(pixels))
            {
                AddLargeArea(pixels, isOpaque: false, clip); // All of its pixels, not only the visible ones
            }
        }
        else
        {
            AddTransparentAround(pixels, use.Area, clip);
            EndBlending(use.Mode, use.Area, use.Group, firstDraw);
        }
    }
}
