// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>How a layer is drawn.</summary>
internal struct CellLayer
{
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

    /// <summary>Gets whether it has a blur or a graph, for which its content needs a picture.</summary>
    public readonly bool HasSteps => Steps.Deviation > 0 || Steps.HasGraph;

    /// <summary>With such steps, gets a rectangle around all pixels that show something of it before them.</summary>
    /// <param name="matrix">Moves the layer to pixels.</param>
    public readonly RectF64 GetContentInPixels(in Matrix3x2F64 matrix) => matrix.TransformBounds(ClipReach.AddTo(InnerBounds, matrix));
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
        var (style, filter, bounds) = (layer.Style, layer.Style.Filter, content.GetBoundsInPixels(layer, transform));
        if (content.IsOnlyMoved(command))
        {
            if (!RectF64.Intersect(bounds, Clips[clip].Rect).IsEmpty)
            {
                Add(content.GetContent(layer), transform, clip);
            }
            return;
        }
        var options = new CellLayer
        {
            Opacity = command.Opacity, BlendMode = style.BlendMode, Filter = CreateFilter(content, filter), IsSeamless = style.IsSeamless,
            Steps = filter, InnerBounds = layer.Bounds, ClipReach = layer.ClipReach,
        };
        AddLayer(content.GetContent(layer), bounds, options, transform, clip);
    }

    private CellFilter CreateFilter(in PictureContent content, in PictureLayerFilter filter)
        => new(filter.Matrix > 0 ? content.GetColorMatrix(filter) : null, filter.Color is { } color ? GetValues(color) : null) { IsLuminanceMask = filter.IsLuminanceMask };

    // Adds what is in a layer, and how the finished layer is drawn. Its bounds are in pixels.
    private void AddLayer(in PictureContent content, RectF64 bounds, in CellLayer layer, in Matrix3x2F64 transform, int clip)
    {
        // All decisions are the same ones in each part of a frame, except which items there are. The first cells of a picture that is blurred can begin before
        // its pixels, but what is in the layer must not see more than these.
        var (mode, visible) = (layer.BlendMode, Rect32.Intersect(Clips[clip].Pixels, _cut));
        var reachesOut = mode.ReachesOut();
        bounds = RectF64.Intersect(bounds, Clips[clip].Rect);
        var pixels = bounds.IsEmpty || (mode == BlendMode.SourceOver && layer.Opacity < Paint.MinAlpha) ? Rect32.Empty : Rect32.Intersect(bounds.RoundOut(), visible);
        if (pixels.IsEmpty && !reachesOut)
        {
            return;
        }
        if (_layerCount >= _options.MaxLayers)
        {
            AddLimit(RenderLimitKinds.Nesting);
            return;
        }
        var hasSteps = layer.HasSteps;
        if (HasBackdrop(content) && !hasSteps && !pixels.IsEmpty)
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
        var hasSlowChanges = (content.Effects & PictureEffects.HasSlowChanges) != 0;
        if (!pixels.IsEmpty)
        {
            var isLeftOut = !isAdded || !pixels.IntersectsWith(_view);
            if (hasSteps)
            {
                if (!TryAddSteps(content, layer, isLeftOut, transform, pixels, out var hasBlur))
                {
                    Items.UnsafeSetCount(start);
                    return;
                }
                hasSlowChanges |= hasBlur;
            }
            else
            {
                var innerClip = isOneShape ? AddClip(pixels, pixels, ref Unsafe.NullRef<GpuShape>(), clip)
                    : AddClip(new CellClip { Rect = pixels, Pixels = pixels, Solid = pixels });
                AddContent(content, isSeamless, isLeftOut, transform, innerClip, pixels);
            }
        }
        if (!isAdded)
        {
            return;
        }
        if (Items.Count == start + 1 && !reachesOut && !IsFull)
        {
            // It is empty. If its start took the last place, this is not known, and the frame must stay full.
            Items.UnsafeSetCount(start);
            return;
        }

        // A mode in it can remove a part of an opaque shape. It must also not see what is below the layer.
        var isOpaque = mode == BlendMode.SourceOver && layer.Opacity >= 1 && layer.Filter == default && (hasSteps || (content.Effects & PictureEffects.Blends) == 0);
        var hasPattern = hasSlowChanges && HasPattern(mode);
        AddWholePixels(new()
        {
            Kind = CellItemKind.LayerEnd,
            Color = new(0, 0, 0, layer.Opacity),
            BlendMode = mode,
            IsOpaque = isOpaque,
            HasPattern = hasPattern,
            // Its shapes have the exact coverage. In the samples of a layer around it, they would get another one. The picture after some steps has no edges.
            ChangesNothing = isOpaque && !isSeamless && !hasPattern && (!_isSeamless || hasSteps),
        }, reachesOut ? Clips[clip].Rect : pixels, area, layer.Filter, isOneShape ? Everything : clip);
    }

    // What is in a layer. Only the last target gets a pattern against bands. A text cannot have a coverage for each color, because the layer has one alpha.
    private void AddContent(in PictureContent content, bool isSeamless, bool isLeftOut, in Matrix3x2F64 transform, int clip, Rect32 pixels)
    {
        var outer = (_isLeftOut, _isSeamless, _cut, _textLook, _paints.Target);
        (_isLeftOut, _isSeamless, _cut) = (_isLeftOut || isLeftOut, isSeamless, pixels);
        _textLook = _textLook with { Order = SubpixelOrder.None };
        _paints.Target &= ~GpuPaintTarget.Dithered;
        _layerCount++;
        Add(content, transform, clip);
        _layerCount--;
        (_isLeftOut, _isSeamless, _cut, _textLook, _paints.Target) = outer;
    }

    // Whether colors that change slowly get a pattern against bands. Its numbers must not go through the formula of a mode that mixes colors. The renderer
    // for the GPU has the same rule.
    private bool HasPattern(BlendMode mode)
        => (_paints.Target & GpuPaintTarget.Dithered) != 0 && mode is <= BlendMode.Multiply or BlendMode.Screen or BlendMode.Exclusion;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddBackdrop(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var filter = content.GetBackdrop(command.Shape);
        var bounds = RectF64.Intersect(transform.TransformBounds(content.GetRect(command.Shape)), Clips[clip].Rect);
        if (bounds.IsEmpty || filter == default)
        {
            return;
        }

        // The first cell of a picture that is blurred can begin before its pixels. A backdrop there would have nothing to read, and nobody sees it.
        var pixels = Rect32.Intersect(Rect32.Intersect(bounds.RoundOut(), Clips[clip].Pixels), _cut);
        if (pixels.IsEmpty)
        {
            return;
        }
        var isBlurred = filter.Deviation > 0;
        var backdrop = new CellBackdrop { Pixels = pixels, Cut = _cut, Ellipse = BlurEllipse.Create(filter.Deviation, transform) };
        if ((isBlurred && !TryGetNeededPixels(ref backdrop)) || !backdrop.Pixels.IntersectsWith(_view) || !HasPlace())
        {
            return;
        }
        HasBackdrops = true;
        var colors = CreateFilter(content, filter);
        var item = new CellItem { Kind = CellItemKind.Backdrop, Color = new(0, 0, 0, 1), BlendMode = BlendMode.Source, HasPattern = isBlurred && HasPattern(BlendMode.Source) };
        AddWholePixels(item, pixels, pixels, isBlurred ? AddBlur(backdrop, colors) : colors, clip);
        if (isBlurred)
        {
            // All of its pixels decide what its clip does, but the picture only has the ones that are needed.
            ref var added = ref Items.UnsafeGetRefAt(Items.Count - 1);
            added.Pixels = Rect32.Intersect(added.Pixels, backdrop.Pixels);
        }
    }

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
