// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>Draws the rows of cells of a <see cref="CellFrame"/>. Each thread needs one of its own.</summary>
/// <remarks>
/// <para>
/// First it looks at the items of a row from the topmost one down, and puts each at the front of the lists of its cells. An opaque item that
/// covers a whole cell closes it: nobody sees what is below. So a list has only what can be seen, and in the order in which it is drawn.
/// </para>
/// <para>
/// Then it finishes one cell after the other. It begins with the background, if there is one. As long as items with one color cover the whole cell, it
/// is one color. Its pixels are needed only from the first other item on. While a layer is drawn, it has pixels of its own.
/// </para>
/// </remarks>
internal sealed partial class CellPainter
{
    private const int TileSize = TileBuilder.TileSize;
    private const int TileShift = 4;

    // An item that covers a cell completely has no tile.
    private const int WholeCell = CellClipper.WholeCell;

    private readonly CellClipper _clipper = new();
    private readonly ImageSampler _sampler = new();
    private readonly FadedImage _fadedImage = new();

    // The pixels of a cell, how much of them an item covers, and their colors if it has a paint.
    private readonly float[] _cell = new float[TileBlendKernels.CellLength];
    private readonly float[] _coverage = new float[TileSize * TileSize];
    private readonly float[] _colors = new float[TileBlendKernels.CellLength];

    // For a text with a coverage for each color: the three coverages, and the pixels of the target.
    private readonly float[] _coverageOfColors = new float[3 * TileSize * TileSize];
    private readonly float[] _below = new float[TileBlendKernels.CellLength];

    // What is in no layer has the level 0, and the content of a layer one more than the layer. An item of a level cannot be seen if the cell hides this
    // one or a lower one.
    private const byte Open = 255;

    // For each cell of the row, the first entry of its list, or -1, and the lowest level that is hidden, or Open. If this is 0, the cell is closed.
    private UnsafeList<int> _first = new();
    private UnsafeList<byte> _hiddenFrom = new();
    private UnsafeList<Entry> _entries = new();
    private int _mostEntries;
    private int _openCount;

    // The level of the next items.
    private int _level;

    // Whether a cell can have flags.
    private bool _hasLayers;

    // Whether the pixels of level 0 have samples, because they are the ones of a seamless layer.
    private bool _isSeamless;

    // The cells that are drawn.
    private int _firstColumn;
    private int _columnCount;
    private int _paintedEntries;

    /// <summary>Draws a row of cells.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="row">The row. It is one of <see cref="CellFrame.Cells"/>.</param>
    /// <param name="target">What gets the pixels.</param>
    public void DrawRow(CellFrame frame, int row, in CellTarget target)
    {
        var top = frame.GetTopItem(row);
        PrepareLayers(frame.LayerDepth, frame.SeamlessLevels);
        _fadedImage.Clear();
        if (target.HasPixelsOfFourBytes)
        {
            _textColors.Begin(target, frame.TextWeight);
        }
        if (top >= 0 || target.Background is not null)
        {
            _isSeamless = false;
            DrawCells(frame, top, row, frame.Cells.Left, frame.Cells.Width, openLayer: 0, target);
        }
    }

    /// <summary>Draws a row of what a blurred backdrop reads: what is below it, in the same layer, and also below that if the layer is open.</summary>
    /// <param name="frame">The frame. All blurred backdrops below this one have their pictures.</param>
    /// <param name="backdrop">The backdrop.</param>
    /// <param name="row">The row of cells. It has some pixels of <see cref="CellBackdrop.Source"/>.</param>
    /// <param name="target">What gets these pixels.</param>
    public void DrawRowBelow(CellFrame frame, in CellBackdrop backdrop, int row, in CellTarget target)
    {
        PrepareLayers(frame.LayerDepth, frame.SeamlessLevels >> backdrop.LayerCount);
        _isSeamless = backdrop.IsInSeamlessLayer;
        if (_isSeamless)
        {
            _levels[0].PrepareSamples();
        }
        var cells = CellFrame.GetCellIndices(backdrop.Source);
        DrawCells(frame, frame.RowsBelow[backdrop.FirstRowBelow + row - cells.Top], row, cells.Left, cells.Width, backdrop.OpenLayer, target);
    }

    /// <summary>Gets about how many bytes the lists have needed for a row since the last call. Those that are not counted are small.</summary>
    public long TakeListSize()
    {
        var size = (long)_mostEntries * Unsafe.SizeOf<Entry>();
        _mostEntries = 0;
        return size;
    }

    private void DrawCells(CellFrame frame, int top, int row, int firstColumn, int columnCount, int openLayer, in CellTarget target)
    {
        (_firstColumn, _columnCount) = (firstColumn, columnCount);
        _entries.Clear();
        _first.UnsafeSetCount(columnCount);
        _first.AsSpan().Fill(-1);
        _hiddenFrom.UnsafeSetCount(columnCount);
        _hiddenFrom.AsSpan().Fill(Open);
        (_openCount, _level) = (columnCount, 0);
        BeginText(columnCount);
        _firstOfRows = -1;
        _hasLayers = frame.LayerDepth > 0 || frame.HasBackdrops;
        if (_hasLayers)
        {
            BeginLayers(frame.LayerDepth, target.ContinuesTarget && !target.IsBitmap);
        }
        _clipper.Begin(frame, row, firstColumn, columnCount);
        if (openLayer > 0)
        {
            EnterOpenLayers(frame, openLayer, row);
        }
        // Each Next is smaller than the current index, also when a layer hides its contents. A lower
        // bound on the index limits the work between checks without a counter per item.
        var interval = frame.Cancellation is null ? int.MaxValue : FrameCancellation.BatchSize(columnCount);
        var i = top;
        while (i >= 0 && _openCount > 0)
        {
            var first = Math.Max(0, i - interval + 1);
            for (; i >= first && _openCount > 0;)
            {
                if (_entries.Count + _topEntries > frame.MaxEntries - columnCount && columnCount > 1)
                {
                    var half = columnCount / 2;
                    DrawCells(frame, top, row, firstColumn, half, openLayer, target);
                    DrawCells(frame, top, row, firstColumn + half, columnCount - half, openLayer, target);
                    return;
                }
                ref readonly var rowItem = ref frame.RowItems.UnsafeGetRefAt(i);
                ref readonly var item = ref frame.Items.UnsafeGetRefAt(rowItem.Item);
                i = rowItem.Next;
                var clip = item.Clip == 0 ? default : _clipper.GetCells(item.Clip);
                switch (item.Kind)
                {
                    case CellItemKind.Tiles:
                        AddTiles(frame, rowItem, item, clip);
                        break;
                    case CellItemKind.Rect:
                        AddRect(frame, rowItem.Item, item, row, clip);
                        break;
                    case CellItemKind.Glyph:
                        AddGlyph(rowItem.Item, item, clip, target);
                        break;
                    case CellItemKind.Shape:
                        AddShape(frame, rowItem.Item, item, row, clip);
                        break;
                    case CellItemKind.Backdrop:
                        AddBackdrop(frame, rowItem.Item, item, row, clip);
                        break;
                    case CellItemKind.LayerStart when _level == 0:
                        i = -1; // Only what is in this layer is drawn
                        break;
                    case CellItemKind.LayerStart:
                        LeaveLayer(frame, rowItem.Item, item);
                        break;
                    case CellItemKind.LayerEnd:
                        if (!TryEnterLayer(frame, rowItem.Item, item, row, clip))
                        {
                            i = frame.RowItems.UnsafeGetRefAt(rowItem.FirstTile).Next; // What is below its start
                        }
                        break;
                }
            }
            if (i >= 0 && _openCount > 0)
            {
                frame.Cancellation?.Check();
            }
        }

        _mostEntries = Math.Max(_mostEntries, _entries.Count);
        // Each entry can have up to 255 edges. A glyph above the other items is just a small image.
        if (frame.Cancellation is not null && (_entries.Count >= 256 || _topEntries >= FrameCancellation.Interval || columnCount > 512))
        {
            _paintedEntries = 0;
            PaintCells<LongRow>(frame, row, firstColumn, columnCount, target);
        }
        else
        {
            PaintCells<ShortRow>(frame, row, firstColumn, columnCount, target);
        }
    }

    // Decide once per row. The short loops and all frames without a token have no counter per entry.
    private readonly struct ShortRow;
    private readonly struct LongRow;

    // Many cells with just under 256 entries each can take as long as a single cell with all those entries.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void CheckEntry<TRow>(CellFrame frame) where TRow : struct
    {
        if (typeof(TRow) == typeof(LongRow) && (++_paintedEntries & 255) == 0)
        {
            frame.Cancellation?.Check();
        }
    }

    private void PaintCells<TRow>(CellFrame frame, int row, int firstColumn, int columnCount, in CellTarget target) where TRow : struct
    {
        // Cells beside each other often have the same color, such as the background.
        var (start, count, last) = (0, 0, default(Vector4));
        for (var column = 0; column < columnCount; column++)
        {
            if (typeof(TRow) == typeof(LongRow) && (column & 15) == 15)
            {
                frame.Cancellation?.Check();
            }
            var isOneColor = _grounds.UnsafeGetRefAt(column) != TextGround.NoText
                ? TryGetGround<TRow>(frame, column, target, out var color)
                : HasLayers(column) ? DrawCellWithLayers<TRow>(frame, column, row, target, out color) : DrawCell<TRow>(frame, column, row, target, out color);
            if (isOneColor && count > 0 && column == start + count && color == last)
            {
                count++;
                continue;
            }
            if (isOneColor)
            {
                if (count > 0)
                {
                    target.Fill(firstColumn + start, row, count, last);
                }
                (start, count, last) = (column, 1, color);
            }
        }
        if (count > 0)
        {
            target.Fill(firstColumn + start, row, count, last);
        }
        if (_topGlyphs.Count > 0)
        {
            DrawTopGlyphs(frame, row, target);
            DrawOtherTextCells<TRow>(frame, row, target);
            _mostEntries = Math.Max(_mostEntries, _entries.Count);
        }
    }

    // The columns count from the first one that is drawn, here and in all lists. What the clip shows of the cells is empty if it hides nothing.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Add(int column, int item, int tile, bool closes, ReadOnlySpan<CellPart> clip)
    {
        ref var hiddenFrom = ref _hiddenFrom.UnsafeGetRefAt(column);
        if (hiddenFrom <= _level)
        {
            return;
        }
        var isCut = false;
        if (!clip.IsEmpty && clip[column] != CellPart.All)
        {
            if (clip[column] == CellPart.None)
            {
                return;
            }
            (isCut, closes) = (true, false);
        }
        ref var first = ref _first.UnsafeGetRefAt(column);
        _entries.Add(new(first, item, tile, isCut));
        first = _entries.Count - 1;
        if (closes)
        {
            Hide(ref hiddenFrom, _level);
        }
    }

    // Hides what is below in a cell: in the same layer and in the ones in it, or everything.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Hide(ref byte hiddenFrom, int level)
    {
        hiddenFrom = (byte)level;
        if (level == 0)
        {
            _openCount--;
        }
    }

    private void AddTiles(CellFrame frame, in CellRowItem rowItem, in CellItem item, ReadOnlySpan<CellPart> clip)
    {
        var result = frame.Batch.GetResult(item.Index);
        var origin = (result.Origin.X >> TileShift) - _firstColumn;
        if (item.IsOnlyCut)
        {
            AddTilesInCutCells(result, rowItem, origin, clip);
            return;
        }
        foreach (ref readonly var span in result.Spans.Slice(rowItem.FirstSpan, rowItem.SpanCount))
        {
            int first = origin + span.Column, end = Math.Min(first + span.Width, _columnCount);
            for (var column = Math.Max(first, 0); column < end; column++)
            {
                Add(column, rowItem.Item, WholeCell, item.IsOpaque, clip);
            }
        }
        for (var i = rowItem.FirstTile; i < rowItem.FirstTile + rowItem.TileCount; i++)
        {
            var column = origin + result.Tiles[i].Column;
            if ((uint)column < (uint)_columnCount)
            {
                Add(column, rowItem.Item, i, closes: false, clip);
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddTilesInCutCells(in TileBatchResult result, in CellRowItem rowItem, int origin, ReadOnlySpan<CellPart> clip)
    {
        foreach (ref readonly var span in result.Spans.Slice(rowItem.FirstSpan, rowItem.SpanCount))
        {
            int first = origin + span.Column, end = Math.Min(first + span.Width, _columnCount);
            for (var column = Math.Max(first, 0); column < end; column++)
            {
                if (clip[column] == CellPart.Some)
                {
                    Add(column, rowItem.Item, WholeCell, closes: false, clip);
                }
            }
        }
        for (var i = rowItem.FirstTile; i < rowItem.FirstTile + rowItem.TileCount; i++)
        {
            var column = origin + result.Tiles[i].Column;
            if ((uint)column < (uint)_columnCount && clip[column] == CellPart.Some)
            {
                Add(column, rowItem.Item, i, closes: false, clip);
            }
        }
    }

    // An image has no edges that a clip can cut. Another item is there for the cells where one does.
    private void AddGlyph(int index, in CellItem item, ReadOnlySpan<CellPart> clip, in CellTarget target)
    {
        var (first, end) = GetColumns(item.Pixels);
        var hasOneColor = item.Paint == 0 && (item.HasSubpixels ? target.HasSubpixelsOfFourBytes : target.HasPixelsOfFourBytes);
        var next = -1;
        for (var column = first; column < end; column++)
        {
            if (!clip.IsEmpty && clip[column] != CellPart.All)
            {
                continue;
            }
            if (hasOneColor && IsTop(column))
            {
                AddTopGlyph(index, column, column == next);
                next = column + 1;
            }
            else
            {
                Add(column, index, tile: 0, closes: false, clip: default);
            }
        }
    }

    private void AddRect(CellFrame frame, int index, in CellItem item, int row, ReadOnlySpan<CellPart> clip)
    {
        // Along the sides, a cell is covered partly.
        var rect = frame.Rects[item.Index];
        var (first, end) = GetColumns(item.Pixels);
        var hasWholeRow = HasWholeRow(rect, row);
        for (var column = first; column < end; column++)
        {
            var isWhole = hasWholeRow && HasWholeColumn(rect, column);
            Add(column, index, isWhole ? WholeCell : 0, isWhole && item.IsOpaque, clip);
        }
    }

    // Whether a rectangle covers a whole cell.
    private bool IsWhole(RectF64 rect, int column, int row) => HasWholeRow(rect, row) && HasWholeColumn(rect, column);

    // Whether it covers the cells of a row from the top to the bottom.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool HasWholeRow(RectF64 rect, int row)
    {
        var top = row * (double)TileSize;
        return rect.Top <= top && rect.Bottom >= top + TileSize;
    }

    // Whether it covers the cells of a column from the left to the right.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool HasWholeColumn(RectF64 rect, int column)
    {
        var left = (_firstColumn + column) * (double)TileSize;
        return rect.Left <= left && rect.Right >= left + TileSize;
    }

    private void AddShape(CellFrame frame, int index, in CellItem item, int row, ReadOnlySpan<CellPart> clip)
    {
        ref readonly var shape = ref frame.Shapes.UnsafeGetRefAt(item.Index);
        var (first, end) = GetColumns(item.Pixels);
        for (var column = first; column < end; column++)
        {
            if (_hiddenFrom[column] <= _level || (!clip.IsEmpty && clip[column] == CellPart.None))
            {
                continue;
            }
            var part = shape.GetPart((_firstColumn + column) * TileSize, row * TileSize);
            if (part != CellPart.None)
            {
                Add(column, index, part == CellPart.All ? WholeCell : 0, part == CellPart.All && item.IsOpaque, clip);
            }
        }
    }

    // The columns that some pixels touch.
    private (int First, int End) GetColumns(Rect32 pixels)
        => (Math.Max((pixels.Left >> TileShift) - _firstColumn, 0), Math.Min(((pixels.Right + TileSize - 1) >> TileShift) - _firstColumn, _columnCount));

    private bool HasLayers(int column) => _hasLayers && _flags.UnsafeGetRefAt(column) != CellFlags.None;

    // Writes a cell, or returns true if one color replaces all of it, which the caller writes. Then it can write several at once.
    private bool DrawCell<TRow>(CellFrame frame, int column, int row, in CellTarget target, out Vector4 color) where TRow : struct
    {
        var hasBackground = target.Background is not null;
        var i = GetColor<TRow>(frame, column, target, out color, out var isOpaque);
        if (_first[column] < 0 && !hasBackground)
        {
            return false;
        }
        if (i < 0 && (isOpaque || hasBackground))
        {
            color.W = isOpaque ? 1 : color.W; // Not almost 1
            return true;
        }
        if (!isOpaque || !TryDrawImage(frame, column, row, target, i, color) && !TryDrawLines<TRow>(frame, column, row, target, i, color))
        {
            DrawPixels<TRow>(frame, column, row, target, i, color, isOpaque);
        }
        return false;
    }

    // Draws an image that is alone over one color, without the numbers of the cell between the image and the target.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryDrawImage(CellFrame frame, int column, int row, in CellTarget target, int i, Vector4 color)
    {
        ref readonly var entry = ref _entries.UnsafeGetRefAt(i);
        ref readonly var item = ref frame.Items.UnsafeGetRefAt(entry.Item);
        return entry.IsWhole && entry.Next < 0 && item.Paint != 0 && TryDrawImage(frame, item, _firstColumn + column, row, target, color);
    }

    // If each pixel of the target shows exactly one of the image, its bytes are copied or looked up. The bytes are the ones of DrawPixels in all ways.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryDrawImage(CellFrame frame, in CellItem item, int column, int row, in CellTarget target, Vector4 color)
    {
        ref readonly var paint = ref frame.Paints.Paints[item.Paint - 1];
        if ((GpuPaintKind)(paint.Flags & 0xFF) != GpuPaintKind.Image)
        {
            return false;
        }
        ref readonly var image = ref Unsafe.As<GpuPaint, GpuImage>(ref Unsafe.AsRef(in paint));
        if (image.TryGetCopy(out var way))
        {
            var pixels = frame.Images[(int)image.Texture].GetLevel(image.FirstLevel);
            var part = GpuImage.UnpackRect(image.First, image.End);
            if (item.IsOpaque ? target.TryCopy(column, row, pixels, part, way) : target.TryCopyFaded(column, row, pixels, part, way, _fadedImage, image.Target, item.Color.W, color))
            {
                return true;
            }
        }
        if (!item.IsOpaque || !target.CanWriteLight || (image.Target & GpuPaintTarget.Clipped) != 0 || image.Tint >= 0)
        {
            return false;
        }
        target.WriteLight(column, row, _sampler.ComputeLight(image, frame.Images, column * TileSize, row * TileSize));
        return true;
    }

    // Gets the color of a cell below its first entry that has pixels of its own. Returns this one, or -1 if there is none.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetColor<TRow>(CellFrame frame, int column, in CellTarget target, out Vector4 color, out bool isOpaque) where TRow : struct
    {
        color = target.Background.GetValueOrDefault();
        isOpaque = _hiddenFrom[column] == 0 || color.W >= 1;
        var i = _first[column];
        for (; i >= 0; i = _entries[i].Next)
        {
            CheckEntry<TRow>(frame);
            ref readonly var entry = ref _entries.UnsafeGetRefAt(i);
            if (!entry.IsWhole)
            {
                break;
            }
            ref readonly var item = ref frame.Items.UnsafeGetRefAt(entry.Item);
            if (item.Paint != 0)
            {
                break;
            }
            color = item.IsOpaque ? item.Color : color * (1 - item.Color.W) + item.Color;
        }
        return i;
    }

    // Draws some items over one color, and writes the cell. As a part of a caller, it is slower with the profile of the JIT.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawPixels<TRow>(CellFrame frame, int column, int row, in CellTarget target, int i, Vector4 color, bool isOpaque) where TRow : struct
    {
        int left = (_firstColumn + column) * TileSize, top = row * TileSize;
        var cell = _cell.AsSpan();
        TileBlendKernels.Fill(cell, color);
        var hasBelow = false;
        for (; i >= 0; i = _entries[i].Next)
        {
            CheckEntry<TRow>(frame);
            ref readonly var entry = ref _entries.UnsafeGetRefAt(i);
            ref readonly var item = ref frame.Items.UnsafeGetRefAt(entry.Item);
            if (item.HasSubpixels)
            {
                if (!isOpaque && target.Background is null && !hasBelow)
                {
                    // A pixel with one alpha cannot say how much of each color is seen below it.
                    target.ReadBelow(_firstColumn + column, row, cell, _below);
                    hasBelow = true;
                }
                DrawSubpixels(frame, item, left, top, cell, isOpaque);
                continue;
            }

            DrawItem(frame, entry, item, column, left, top, cell, isOpaque);
        }
        WriteCell(target, column, row, cell, isOpaque, hasBelow);
    }

    // Brings a finished cell to the target. If it already has what was there, only its changes count.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteCell(in CellTarget target, int column, int row, ReadOnlySpan<float> cell, bool isOpaque, bool hasBelow)
    {
        if (isOpaque)
        {
            target.Write(_firstColumn + column, row, cell);
        }
        else if (hasBelow)
        {
            target.WriteChanges(_firstColumn + column, row, cell, _below);
        }
        else
        {
            target.Blend(_firstColumn + column, row, cell);
        }
    }

    // Draws one item into the pixels of a cell, except a text with a coverage for each color.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void DrawItem(CellFrame frame, in Entry entry, in CellItem item, int column, int left, int top, Span<float> cell, bool isOpaque)
    {
        if (entry.IsWhole)
        {
            if (item.Paint == 0)
            {
                TileBlendKernels.Blend(cell, item.Color, isOpaque);
            }
            else if (item.IsOpaque)
            {
                ComputeColors(frame, item, left, top, TileBox.All, cell);
            }
            else
            {
                ComputeColors(frame, item, left, top, TileBox.All, _colors);
                TileBlendKernels.Blend(cell, _colors, isOpaque);
            }
            return;
        }

        var box = entry.Tile == WholeCell ? TileBox.All : GetCoverage(frame, item, entry.Tile, left, top);
        var hasWeight = item.IsText && frame.TextWeight > 0;
        if (hasWeight)
        {
            ApplyWeight(frame, item, left, top, box);
        }
        if (entry.IsCut && !_clipper.TryCut(item, entry.Tile, column, _coverage, _colors, ref box))
        {
            return;
        }
        if (item.Paint == 0)
        {
            TileBlendKernels.Blend(cell, _coverage, item.Color, box, isOpaque);
            return;
        }
        if (!hasWeight)
        {
            ComputeColors(frame, item, left, top, box, _colors);
        }
        TileBlendKernels.Blend(cell, _coverage, _colors, box, isOpaque);
    }

    // Gives the coverage of a text its weight. If it has a paint, this needs the colors, and they stay.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ApplyWeight(CellFrame frame, in CellItem item, int left, int top, TileBox box)
    {
        if (item.Paint == 0)
        {
            TextKernels.ApplyWeight(_coverage, TextKernels.GetLight(item.Color), frame.TextWeight, box);
        }
        else
        {
            ComputeColors(frame, item, left, top, box, _colors);
            TextKernels.ApplyWeight(_coverage, _colors, frame.TextWeight, box);
        }
    }

    // Draws a small glyph with a coverage for each color of a pixel.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawSubpixels(CellFrame frame, in CellItem item, int left, int top, Span<float> cell, bool isOpaque)
    {
        ref readonly var image = ref frame.GetGlyph(item, out var place);
        var box = GetBox(item.Pixels, left, top);
        for (var part = 0; part < 3; part++)
        {
            frame.Glyphs.Read(image, part, left - place.Left, top - place.Top, box, _coverageOfColors.AsSpan(part * TileSize * TileSize, TileSize * TileSize));
        }
        if (item.Paint == 0)
        {
            TileBlendKernels.Fill(_colors, item.Color);
        }
        else
        {
            ComputeColors(frame, item, left, top, box, _colors);
        }
        TextKernels.BlendSubpixels(cell, _coverageOfColors, _colors, frame.TextWeight, box, isOpaque);
    }

    private void ComputeColors(CellFrame frame, in CellItem item, int left, int top, TileBox box, Span<float> colors)
    {
        ref readonly var paint = ref frame.Paints.Paints[item.Paint - 1];
        switch ((GpuPaintKind)(paint.Flags & 0xFF))
        {
            case GpuPaintKind.Image or GpuPaintKind.ImageInParts:
                _sampler.Compute(frame.Paints, item.Paint - 1, frame.Images, item.Color.W, left, top, box, colors);
                break;
            case GpuPaintKind.FilteredLayer:
                BlurKernels.ReadCell(frame.Blurs[(int)Unsafe.BitCast<GpuPaint, GpuFilter>(paint).Texture], left - frame.Way.Width, top - frame.Way.Height, box, colors);
                break;
            case GpuPaintKind.Plane:
                var planePaint = Unsafe.BitCast<GpuPaint, GpuPlanePaint>(paint);
                _sampler.ComputePlane(planePaint, frame.GetPlaneLevels((int)planePaint.Texture), item.Color.W, left, top, box, colors);
                break;
            case GpuPaintKind.Shadow or GpuPaintKind.InnerShadow:
                ShadowKernels.Compute(paint, frame.Paints.Stops.AsSpan(), item.Color.W, left, top, box, colors);
                break;
            default:
                GradientKernels.Compute(paint, frame.Paints.Stops.AsSpan(), item.Color.W, left, top, box, colors);
                break;
        }
    }

    // How much of each pixel of a cell an item covers, and the pixels that it can touch.
    private TileBox GetCoverage(CellFrame frame, in CellItem item, int tileIndex, int left, int top)
    {
        if (item.Kind == CellItemKind.Tiles)
        {
            var result = frame.Batch.GetResult(item.Index);
            ref readonly var tile = ref result.Tiles[tileIndex];
            CellCoverage.Compute(tile, result.Edges, result.FirstEdge, item.FillRule, _coverage);
            return tile.Box;
        }

        var box = GetBox(item.Pixels, left, top);
        if (item.Kind == CellItemKind.Glyph)
        {
            ref readonly var image = ref frame.GetGlyph(item, out var place);
            frame.Glyphs.Read(image, 0, left - place.Left, top - place.Top, box, _coverage);
        }
        else
        {
            ComputeShape(frame, item, left, top, box);
        }
        return box;
    }

    private void ComputeShape(CellFrame frame, in CellItem item, int left, int top, TileBox box)
    {
        if (item.Kind == CellItemKind.Shape)
        {
            frame.Shapes.UnsafeGetRefAt(item.Index).Compute(left, top, box, _coverage);
        }
        else
        {
            CellCoverage.Compute(frame.Rects[item.Index], left, top, box, _coverage);
        }
    }

    // The pixels of an item that are in a cell.
    private static TileBox GetBox(Rect32 pixels, int left, int top)
        => new(Math.Max(pixels.Left - left, 0), Math.Max(pixels.Top - top, 0), Math.Min(pixels.Right - left, TileSize) - 1, Math.Min(pixels.Bottom - top, TileSize) - 1);

    // What an item does in a cell. The next one is drawn over it.
    private struct Entry(int next, int item, int tile, bool isCut)
    {
        // The lowest bit says whether it is cut.
        private readonly uint _item = (uint)item << 1 | (isCut ? 1u : 0);

        public int Next = next;

        /// <summary>The index of the tile in the result of the item, 0 if it has no tiles, or <see cref="WholeCell"/>.</summary>
        public readonly int Tile = tile;

        public readonly int Item => (int)(_item >> 1);

        /// <summary>Whether the clip of the item shows only some of the cell.</summary>
        public readonly bool IsCut => (_item & 1) != 0;

        /// <summary>Whether the whole cell gets the color of the item.</summary>
        public readonly bool IsWhole => Tile == WholeCell && !IsCut;
    }
}
