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

    /// <summary>Gets a bit for each depth in which a layer has samples, from the lowest one on for the layers in no other.</summary>
    public ulong SeamlessLevels { get; private set; }

    /// <summary>Gets whether something changes what is below it without a layer.</summary>
    public bool HasBackdrops { get; private set; }

    /// <summary>Gets whether the cells only have numbers from 0 to 1.</summary>
    public bool IsClipped => _isClipped;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddLayer(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        ref readonly var layer = ref content.GetLayer(command);
        if (layer.Style.Filter.Deviation > 0)
        {
            throw new NotImplementedException();
        }
        var options = new CellLayer { Opacity = command.Opacity, BlendMode = layer.Style.BlendMode, Filter = CreateFilter(content, layer.Style.Filter), IsSeamless = layer.Style.IsSeamless };
        AddLayer(content.GetContent(layer), layer.Bounds, options, transform, clip);
    }

    private CellFilter CreateFilter(in PictureContent content, in PictureLayerFilter filter)
        => new(filter.Matrix > 0 ? content.GetColorMatrix(filter) : null, filter.Color is { } color ? GetValues(color) : null);

    // Adds what is in a layer, and how the finished layer is drawn.
    private void AddLayer(in PictureContent content, RectF64 bounds, in CellLayer layer, in Matrix3x2F64 transform, int clip)
    {
        // All decisions are the same ones in each part of a frame, except which items there are.
        var (mode, visible) = (layer.BlendMode, Clips[clip].Pixels);
        var reachesOut = mode.ReachesOut();
        bounds = RectF64.Intersect(transform.TransformBounds(bounds), Clips[clip].Rect);
        var pixels = bounds.IsEmpty || (mode == BlendMode.SourceOver && layer.Opacity < Paint.MinAlpha) ? Rect32.Empty : Rect32.Intersect(bounds.RoundOut(), visible);
        if ((pixels.IsEmpty && !reachesOut) || _layerCount == MaxLayers)
        {
            return;
        }

        var area = reachesOut ? visible : pixels;
        var (start, isAdded) = (Items.Count, !IsFull && area.IntersectsWith(_view));
        if (isAdded)
        {
            Items.Add(new() { Kind = CellItemKind.LayerStart, BlendMode = mode, IsSeamless = layer.IsSeamless, Pixels = Rect32.Intersect(area, _view) });

            // Also if it is empty: its mode can still change what is below it.
            LayerDepth = Math.Max(LayerDepth, _layerCount + 1);
            SeamlessLevels |= layer.IsSeamless ? 1UL << _layerCount : 0;
        }
        if (!pixels.IsEmpty)
        {
            AddContent(content, layer.IsSeamless, isLeftOut: !isAdded || !pixels.IntersectsWith(_view), transform, AddClip(new CellClip { Rect = pixels, Pixels = pixels, Solid = pixels }));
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

        AddWholePixels(new()
        {
            Kind = CellItemKind.LayerEnd,
            Color = new(0, 0, 0, layer.Opacity),
            BlendMode = mode,
            // A mode in it can remove a part of an opaque shape. It must also not see what is below the layer.
            IsOpaque = mode == BlendMode.SourceOver && layer.Opacity >= 1 && layer.Filter == default && (content.Effects & PictureEffects.Blends) == 0,
            IsSeamless = layer.IsSeamless,
            HasPattern = (content.Effects & PictureEffects.HasSlowChanges) != 0 && (_paints.Target & GpuPaintTarget.Dithered) != 0 && HasPattern(mode),
        }, reachesOut ? Clips[clip].Rect : pixels, area, layer.Filter, clip);
    }

    // What is in a layer. Only the last target gets a pattern against bands. A text cannot have a coverage for each color, because the layer has one alpha.
    private void AddContent(in PictureContent content, bool isSeamless, bool isLeftOut, in Matrix3x2F64 transform, int clip)
    {
        var outer = (_isLeftOut, _isSeamless, _textLook, _paints.Target);
        (_isLeftOut, _isSeamless) = (_isLeftOut || isLeftOut, isSeamless);
        _textLook = _textLook with { Order = SubpixelOrder.None };
        _paints.Target &= ~GpuPaintTarget.Dithered;
        _layerCount++;
        Add(content, transform, clip);
        _layerCount--;
        (_isLeftOut, _isSeamless, _textLook, _paints.Target) = outer;
    }

    // The numbers of a pattern must not go through the formula of a mode that mixes colors. The renderer for the GPU has the same rule.
    private static bool HasPattern(BlendMode mode) => mode is <= BlendMode.Multiply or BlendMode.Screen or BlendMode.Exclusion;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddBackdrop(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var filter = content.GetBackdrop(command.Shape);
        if (filter.Deviation > 0)
        {
            throw new NotImplementedException();
        }
        var bounds = RectF64.Intersect(transform.TransformBounds(content.GetRect(command.Shape)), Clips[clip].Rect);
        if (bounds.IsEmpty || filter == default || IsFull)
        {
            return;
        }
        var pixels = Rect32.Intersect(bounds.RoundOut(), Clips[clip].Pixels);
        if (pixels.IntersectsWith(_view))
        {
            HasBackdrops = true;
            AddWholePixels(new() { Kind = CellItemKind.Backdrop, Color = new(0, 0, 0, 1), BlendMode = BlendMode.Source }, pixels, pixels, CreateFilter(content, filter), clip);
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
                AddEndToRows(index, item.BlendMode.ReachesOut(), (item.Pixels.Top >> TileShift) - FirstRow, ((item.Pixels.Bottom + TileSize - 1) >> TileShift) - FirstRow);
            }
        }
    }
}
