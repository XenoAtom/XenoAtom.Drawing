// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>How a layer is drawn.</summary>
internal struct CellLayer
{
    /// <summary>The index of the layer in its picture.</summary>
    public int Index;

    public float Opacity;
    public BlendMode BlendMode;
    public CellFilter Filter;

    /// <summary>Whether its pixels have samples, so that shapes that share an edge leave no seam between them.</summary>
    public bool IsSeamless;

    /// <summary>The filter of the layer in the picture. Its blur or its graph is drawn before <see cref="Filter"/>.</summary>
    public PictureLayerFilter Steps;

    /// <summary>With such steps, the bounds of what is in it before them.</summary>
    public RectF64 InnerBounds;

    /// <summary>How far outside of them its pixels can be.</summary>
    public ClipReach ClipReach;

    /// <summary>What its content and its steps mix, or null for the same as around it. A layer that has it has a picture of its own.</summary>
    public BlendSpace? BlendSpace;

    /// <summary>Whether it shows what is below it, with a <see cref="LayerOptions.BackdropFilter"/>.</summary>
    public bool HasBackdrop;

    /// <summary>Gets whether its content needs a picture: for a blur, a graph, or because it is mixed in another way.</summary>
    public readonly bool HasSteps => Steps.Deviation > 0 || Steps.HasGraph || BlendSpace is not null;
}

// The layers. The items of one are between two others: its start, and its end, which is the finished layer. So the painter can give each cell of it
// other pixels until the end, and leave out what nobody sees.
internal sealed partial class CellFrame
{
    /// <summary>How many layers can be in each other. What is in more is not drawn, as with the GPU.</summary>
    internal const int MaxLayers = 64;

    // How many layers there are around the next item.
    private int _layerCount;

    // Whether nothing gets an item: the layer around it has no place or is not in the view. Its commands still count.
    private bool _isLeftOut;

    // Whether the layer around the next item has samples.
    private bool _isSeamless;

    // For each layer around an item, where its start is in the rows: the index for a row is this and the row.
    private UnsafeList<int> _openLayers = new();

    /// <summary>What changes the finished layers, and what is below a <see cref="Backdrop"/>.</summary>
    public UnsafeList<CellFilter> Filters = new();

    /// <summary>Gets how many layers and backdrops have pixels of their own, without the ones that an opaque rectangle has removed.</summary>
    public int DrawnLayerCount { get; private set; }

    /// <summary>Gets how many layers are in each other.</summary>
    public int LayerDepth { get; private set; }

    /// <summary>
    /// Gets a bit for each depth in which a layer can have samples, from the lowest one on for the layers in no other. A cell leaves out a layer that
    /// changes nothing there, so what is in it can also be less deep.
    /// </summary>
    public ulong SeamlessLevels { get; private set; }

    /// <summary>Gets whether something changes what is below it without a layer.</summary>
    public bool HasBackdrops { get; private set; }

    /// <summary>Gets whether the cells only have numbers from 0 to 1.</summary>
    public bool IsClipped => _options.IsClipped;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddLayer(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        ref readonly var layer = ref content.GetLayer(command);
        if (!content.IsOnlyMoved(command, _options.BlendSpace))
        {
            AddLayerWithPixels(content, command, layer, transform, clip);
        }
        else if (layer.Style.ReachesOut || IsInClip(content, layer, transform, clip))
        {
            var isSharp = _isSharp;
            _isSharp |= layer.Style.HasSharpEdges;
            Add(content.GetContentWithoutLayer(layer), transform, clip);
            _isSharp = isSharp;
        }
    }

    // There can be any number of layers in each other that only move what is in them. So these two are methods of their own: they need much of the stack,
    // most of all without SIMD, and give it back before the next level.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool IsInClip(in PictureContent content, in PictureLayer layer, in Matrix3x2F64 transform, int clip)
        => !RectF64.Intersect(content.GetBoundsInPixels(layer, transform), Clips[clip].Rect).IsEmpty;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddLayerWithPixels(in PictureContent content, in PictureCommand command, in PictureLayer layer, in Matrix3x2F64 transform, int clip)
    {
        var bounds = CreateLayer(content, command, layer, transform, out var options);
        AddLayer(content.GetContent(layer, isClosed: options.HasSteps), bounds, options, transform, clip);
    }

    // Returns the bounds of the finished layer, in pixels.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private RectF64 CreateLayer(in PictureContent content, in PictureCommand command, in PictureLayer layer, in Matrix3x2F64 transform, out CellLayer options)
    {
        var (style, filter) = (layer.Style, layer.Style.Filter);
        var blendSpace = style.HasSpaceOf(_options.BlendSpace) ? null : style.BlendSpace;
        var hasBackdrop = content.TryGetBackdropOfLayer(layer, out _);
        _below = hasBackdrop ? GetBelow(transform) : null;
        options = new CellLayer
        {
            Index = command.Shape,
            Opacity = command.Opacity, BlendMode = style.BlendMode, Filter = CreateFilter(content, filter, blendSpace), IsSeamless = style.IsSeamless,
            Steps = filter, InnerBounds = layer.Bounds, ClipReach = layer.ClipReach, HasBackdrop = hasBackdrop, BlendSpace = blendSpace,
        };
        return content.GetBoundsInPixels(layer, transform);
    }

    // The space is the one of the pixels that it changes, if this is not the one of the frame.
    private CellFilter CreateFilter(in PictureContent content, in PictureLayerFilter filter, BlendSpace? blendSpace = null)
        => new(filter.Matrix > 0 ? content.GetColorMatrix(filter) : null, filter.Color is { } color ? GetValues(color) : null)
        {
            IsLuminanceMask = filter.IsLuminanceMask,
            Conversion = blendSpace is { } space ? _options.Mixing.GetConversionFrom(space) : GpuFilterColors.None,
        };

    // Adds what is in a layer, and how the finished layer is drawn. The bounds are the ones of the finished layer, in pixels.
    private void AddLayer(in PictureContent content, RectF64 bounds, in CellLayer layer, in Matrix3x2F64 transform, int clip)
    {
        if (!TryBeginLayer(content, bounds, layer, clip, out var open))
        {
            return;
        }
        if (open.HasSteps)
        {
            if (!TryAddSteps(content, layer, open.IsLeftOut, transform, open.Pixels, open.Visible, out var hasBlur))
            {
                RemoveStart(open.Start);
                return;
            }
            open.HasSlowChanges |= hasBlur;
        }
        else if (open.HasContent)
        {
            if ((content.Effects & PictureEffects.IsOpen) != 0)
            {
                open.IndexOfOpen = LayersOpenToBackdrops.Count;
                AddContentOfOpenLayer(content, open.IsSeamless, open.IsLeftOut, transform, open.InnerClip, open.Pixels);
            }
            else
            {
                AddContent(content, open.IsSeamless, open.IsLeftOut, transform, open.InnerClip, open.Pixels);
            }
        }
        if (open.IsAdded)
        {
            EndLayer(content, layer, open, clip);
        }
    }

    // What the end of a layer has to know from its beginning.
    private struct OpenLayer
    {
        public Rect32 Pixels;

        /// <summary>The pixels that its clip shows.</summary>
        public Rect32 Visible;

        /// <summary>Where the finished layer changes something.</summary>
        public Rect32 Area;

        /// <summary>The index of its first item.</summary>
        public int Start;

        /// <summary>The clip for its content.</summary>
        public int InnerClip;

        /// <summary>Its index in <see cref="LayersOpenToBackdrops"/>, or -1.</summary>
        public int IndexOfOpen;

        public bool IsAdded;
        public bool IsLeftOut;
        public bool IsSeamless;
        public bool IsOneShape;
        public bool HasSlowChanges;

        /// <summary>Whether its content is drawn into the frame, and is not empty.</summary>
        public bool HasContent;

        /// <summary>Whether its content is drawn into another picture, and is not empty.</summary>
        public bool HasSteps;
    }

    // Returns false if nothing of the layer is drawn.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryBeginLayer(in PictureContent content, RectF64 bounds, in CellLayer layer, int clip, out OpenLayer open)
    {
        open = new() { IndexOfOpen = -1 };
        // All decisions are the same ones in each part of a frame, except which items there are. The first cells of a picture that is blurred can begin before
        // its pixels, but what is in the layer must not see more than these.
        var (mode, visible) = (layer.BlendMode, Rect32.Intersect(Clips[clip].Pixels, _cut));
        var reachesOut = mode.ReachesOut();
        bounds = RectF64.Intersect(bounds, Clips[clip].Rect);
        var pixels = bounds.IsEmpty || (mode == BlendMode.SourceOver && layer.Opacity < Paint.MinAlpha) ? Rect32.Empty : Rect32.Intersect(bounds.RoundOut(), visible);
        if (pixels.IsEmpty && !reachesOut)
        {
            return false;
        }
        if (_layerCount >= _options.MaxLayers)
        {
            AddLimit(RenderLimitKinds.Nesting);
            return false;
        }
        var hasSteps = layer.HasSteps;
        if (HasBackdrop(content) && !pixels.IsEmpty)
        {
            // A layer ends where its content ends, but a backdrop repeats the last pixels, except the transparent ones that are added here.
            pixels = Rect32.Intersect(pixels.Inflate(1), visible);
        }

        // A single shape with a mode is mixed directly, as on the GPU. So the clip cuts the shape and not the finished layer, and where both have the same
        // edge, it counts once. Only the shapes of clips in a seamless layer prevent this, because they are made for its samples.
        var isOneShape = mode != BlendMode.SourceOver && !reachesOut && !hasSteps && layer.Filter == default && (!_isSeamless || Clips[clip].Shape == 0)
            && content.Commands is [{ CanHaveOpacityOfLayer: true } shape] && !PictureClip.CanHide(shape.Clip, content.Clips);

        // The samples of a layer with steps are in the picture that they read.
        var isSeamless = layer.IsSeamless && !hasSteps && !isOneShape;
        var area = reachesOut ? visible : pixels;
        var (start, isAdded) = (Items.Count, area.IntersectsWith(_view) && HasPlace());
        if (isAdded)
        {
            Items.Add(new() { Kind = CellItemKind.LayerStart, BlendMode = mode, IsSeamless = isSeamless, Pixels = Rect32.Intersect(area, _view) });

            // Also if it is empty: its mode can still change what is below it.
            LayerDepth = Math.Max(LayerDepth, _layerCount + 1);
            SeamlessLevels |= isSeamless ? (2UL << _layerCount) - 1 : 0;
        }
        (open.Pixels, open.Visible, open.Area, open.Start, open.IsAdded, open.IsSeamless, open.IsOneShape) = (pixels, visible, area, start, isAdded, isSeamless, isOneShape);
        open.HasSlowChanges = (content.Effects & PictureEffects.HasSlowChanges) != 0;
        if (!pixels.IsEmpty)
        {
            (open.HasSteps, open.HasContent) = (hasSteps, !hasSteps);
            open.IsLeftOut = !isAdded || !pixels.IntersectsWith(_view);
            if (!hasSteps)
            {
                open.InnerClip = isOneShape ? AddClip(pixels, pixels, ref Unsafe.NullRef<GpuShape>(), clip)
                    : AddClip(new CellClip { Rect = pixels, Pixels = pixels, Solid = pixels });
            }
        }
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void EndLayer(in PictureContent content, in CellLayer layer, in OpenLayer open, int clip)
    {
        var (mode, start, isSeamless, hasSteps) = (layer.BlendMode, open.Start, open.IsSeamless, layer.HasSteps);
        var reachesOut = mode.ReachesOut();
        if (Items.Count == start + 1 && !reachesOut && !IsFull)
        {
            // It is empty. If its start took the last place, this is not known, and the frame must stay full.
            RemoveStart(start);
            return;
        }

        // A mode in it can remove a part of an opaque shape. It must also not see what is below the layer.
        var isOpaque = mode == BlendMode.SourceOver && layer.Opacity >= 1 && layer.Filter == default && (hasSteps || (content.Effects & PictureEffects.Blends) == 0);
        var hasPattern = open.HasSlowChanges && HasPattern(mode);
        DrawnLayerCount += open.IsOneShape ? 0 : 1;
        AddWholePixels(new()
        {
            Kind = CellItemKind.LayerEnd,
            Color = new(0, 0, 0, layer.Opacity),
            BlendMode = mode,
            IsOpaque = isOpaque,
            HasPattern = hasPattern,
            HasBackdrop = layer.HasBackdrop || open.IndexOfOpen >= 0,
            // Its shapes have the exact coverage. In the samples of a layer around it, they would get another one. The picture after some steps has no edges.
            ChangesNothing = isOpaque && !isSeamless && !hasPattern && (!_isSeamless || hasSteps),
        }, reachesOut ? Clips[clip].Rect : open.Pixels, open.Area, layer.Filter, open.IsOneShape ? Everything : clip);
        if (open.IndexOfOpen >= 0)
        {
            LayersOpenToBackdrops.UnsafeGetRefAt(open.IndexOfOpen).End = Items.Count - 1;
        }
    }

    // Removes the start of a layer that has nothing, if it was added.
    private void RemoveStart(int index)
    {
        if (index < Items.Count)
        {
            if (index < _countedItems)
            {
                _rowItemCount -= CountRows(Items.UnsafeGetRefAt(index).Pixels);
                _countedItems = index;
            }
            _sureItems = 0;
            Items.UnsafeSetCount(index);
        }
    }

    // What is in a layer. Only the last target gets a pattern against bands. A text cannot have a coverage for each color, because the layer has one alpha.
    private void AddContent(in PictureContent content, bool isSeamless, bool isLeftOut, in Matrix3x2F64 transform, int clip, Rect32 pixels)
    {
        var outer = (_isLeftOut, _isSeamless, _cut, _textLook, _paints.Target, _openLayer);
        _openLayer = (content.Effects & PictureEffects.IsOpen) != 0 ? _openLayer : 0;
        (_isLeftOut, _isSeamless, _cut) = (_isLeftOut || isLeftOut, isSeamless, pixels);
        _textLook = _textLook with { Order = SubpixelOrder.None };
        _paints.Target &= ~GpuPaintTarget.Dithered;
        _layerCount++;
        Add(content, transform, clip);
        _layerCount--;
        (_isLeftOut, _isSeamless, _cut, _textLook, _paints.Target, _openLayer) = outer;
    }

    // Whether colors that change slowly get a pattern against bands. Its numbers must not go through the formula of a mode that mixes colors. The renderer
    // for the GPU has the same rule.
    private bool HasPattern(BlendMode mode)
        => (_paints.Target & GpuPaintTarget.Dithered) != 0 && mode is <= BlendMode.Multiply or BlendMode.Screen or BlendMode.Exclusion;

    // Adds an item that is a rectangle of whole pixels, which only its clip cuts.
    private void AddWholePixels(CellItem item, RectF64 rect, Rect32 pixels, in CellFilter filter, int clip)
    {
        if (filter != default)
        {
            Filters.Add(filter);
            item.Paint = Filters.Count;
        }
        rect = LeaveClipWithoutShape(rect, ref clip);
        AddItem(item, item.Kind, AddRect(rect), pixels, clip);
    }

    // Begins a layer in the rows of cells that it touches.
    private void AddStartToRows(int index, int row, int end)
    {
        _openLayers.Add(RowItems.Count - row);
        for (; row < end; row++)
        {
            AddToRow(row, new() { Item = index });
        }
    }

    // Ends the last layer in these rows, or removes it where it is empty.
    private void AddEndToRows(int index, bool reachesOut, int row, int end)
    {
        var start = _openLayers[_openLayers.Count - 1] + row;
        _openLayers.UnsafeSetCount(_openLayers.Count - 1);
        for (; row < end; row++, start++)
        {
            ref var top = ref _rows.UnsafeGetRefAt(row);
            if (top == start && !reachesOut)
            {
                top = RowItems.UnsafeGetRefAt(start).Next;
            }
            else
            {
                AddToRow(row, new() { Item = index, FirstTile = start });
            }
        }
    }

    // Ends the layers that have begun, when there is no place for another item.
    private void EndLayersInRows(int index)
    {
        for (var skippedCount = 0; index < Items.Count && _openLayers.Count > 0; index++)
        {
            ref readonly var item = ref Items.UnsafeGetRefAt(index);
            if (item.Kind == CellItemKind.LayerStart)
            {
                skippedCount++;
            }
            else if (item.Kind == CellItemKind.LayerEnd)
            {
                if (skippedCount > 0)
                {
                    skippedCount--;
                    continue;
                }
                AddEndToRows(index, item.BlendMode.ReachesOut(), (item.Pixels.Top >> TileShift) - _firstRow, GetEndCell(item.Pixels.Bottom) - _firstRow);
            }
        }
    }
}
