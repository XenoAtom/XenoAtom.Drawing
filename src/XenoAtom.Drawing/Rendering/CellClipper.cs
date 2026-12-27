// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>Finds out what the clips of a <see cref="CellFrame"/> show of each cell of a row, and cuts items by them. Each thread needs one of its own.</summary>
/// <remarks>
/// <para>
/// Most cells are completely inside or outside of a clip, and need nothing more. In the others, the coverage of the item is multiplied by that of each
/// shape that cuts the cell, from the inside out.
/// </para>
/// <para>
/// A product is wrong where two edges go through the same pixel: half a pixel, cut by the same line, stays a half and does not become a quarter. These
/// pixels are computed one by one as the shader does it, with samples. So are the ones that the rectangle of the clip cuts between their sides.
/// </para>
/// </remarks>
internal sealed partial class CellClipper
{
    /// <summary>What stands for the tile of an item that covers a cell completely.</summary>
    public const int WholeCell = -1;

    private const int TileSize = TileBuilder.TileSize;
    private const int TileShift = 4;
    private const int PixelCount = TileSize * TileSize;

    // What is known about the clips of a row is forgotten when it is more than this.
    private const int MaxKnownCells = 1 << 22;

    // A smaller part of a pixel is nothing.
    private const float MinSize = 1f / 4096;

    private CellFrame? _frame;
    private int _row;
    private int _firstColumn;
    private int _columnCount;

    // For each clip of the frame, where its cells of the row begin in the list of cells, or -1 if they are not known.
    private UnsafeList<int> _firstCells = new();
    private UnsafeList<int> _knownClips = new();
    private UnsafeList<CellPart> _cells = new();
    private UnsafeList<CellPart> _partsOfTiles = new();

    // The shapes of a clip that cut a cell, from the inside out, and how much of its pixels each one shows. Items above each other often have the same
    // clip.
    private UnsafeList<Element> _elements = new();
    private float[] _visible = new float[PixelCount];
    private int _clipOfElements;
    private int _columnOfElements;

    private readonly float[] _share = new float[PixelCount];

    /// <summary>Begins with some cells of a row, and forgets the ones before.</summary>
    /// <param name="frame">The frame. It must stay as it is until the next call.</param>
    /// <param name="row">The row of cells of the target.</param>
    /// <param name="firstColumn">The first column of cells of the target.</param>
    /// <param name="columnCount">The number of cells.</param>
    public void Begin(CellFrame frame, int row, int firstColumn, int columnCount)
    {
        (_frame, _row, _firstColumn, _columnCount) = (frame, row, firstColumn, columnCount);
        Forget();
        var count = _firstCells.Count;
        if (count < frame.Clips.Count)
        {
            _firstCells.UnsafeSetCount(frame.Clips.Count);
            _firstCells.AsSpan()[count..].Fill(-1);
        }
        (_clipOfElements, _clipOfSamples) = (0, 0);
    }

    private void Forget()
    {
        foreach (var clip in _knownClips.AsSpan())
        {
            _firstCells[clip] = -1;
        }
        _knownClips.Clear();
        _cells.Clear();
    }

    /// <summary>Gets what a clip and the ones around it show of the cells.</summary>
    /// <param name="clip">The index of the clip.</param>
    /// <returns>A part for each cell, until the next call.</returns>
    public ReadOnlySpan<CellPart> GetCells(int clip)
    {
        if (_firstCells[clip] < 0 && _cells.Count > MaxKnownCells)
        {
            Forget();
        }
        var first = FindCells(clip); // It can make the list longer
        return _cells.AsSpan().Slice(first, _columnCount);
    }

    // The clips around it come first. Only the ones with a shape count, so there are 64 at most.
    private int FindCells(int index)
    {
        var first = _firstCells[index];
        if (first >= 0)
        {
            return first;
        }
        ref readonly var clip = ref _frame!.Clips.UnsafeGetRefAt(index);
        var outer = clip.Kind == CellClipKind.Rect ? clip.Shape : clip.Next;
        var firstOuter = outer == 0 ? -1 : FindCells(outer);
        first = _cells.Count;
        _cells.UnsafeSetCount(first + _columnCount);
        var cells = _cells.AsSpan().Slice(first, _columnCount);
        if (firstOuter < 0)
        {
            cells.Fill(CellPart.All);
        }
        else
        {
            _cells.AsSpan().Slice(firstOuter, _columnCount).CopyTo(cells);
        }

        // Nothing can be seen in the cells beside the rectangle, and the shape does not look at them
        var (start, end) = ApplyRect(clip.Rect, cells);
        if (clip.Kind == CellClipKind.Shape)
        {
            ApplyShape(_frame.ClipShapes.UnsafeGetRefAt(clip.Index), _firstColumn + start, cells[start..end]);
        }
        else if (clip.Kind == CellClipKind.Tiles)
        {
            ApplyTiles(clip, _firstColumn + start, cells[start..end]);
        }
        _firstCells[index] = first;
        _knownClips.Add(index);
        return first;
    }

    // Returns which cells have something of the rectangle.
    private (int Start, int End) ApplyRect(RectF64 rect, Span<CellPart> cells)
    {
        double left = _firstColumn * (double)TileSize, top = _row * (double)TileSize;
        if (rect.Top >= top + TileSize || rect.Bottom <= top)
        {
            cells.Clear();
            return default;
        }
        var first = (int)Math.Clamp(Math.Floor((rect.Left - left) / TileSize), 0, cells.Length);
        var end = (int)Math.Clamp(Math.Ceiling((rect.Right - left) / TileSize), first, cells.Length);
        cells[..first].Clear();
        cells[end..].Clear();
        cells = cells[first..end];
        if (cells.IsEmpty)
        {
            return default;
        }
        if (rect.Top > top || rect.Bottom < top + TileSize)
        {
            foreach (ref var cell in cells)
            {
                Cut(ref cell, CellPart.Some);
            }
            return (first, end);
        }
        if (rect.Left > left + first * TileSize)
        {
            Cut(ref cells[0], CellPart.Some);
        }
        if (rect.Right < left + end * (double)TileSize)
        {
            Cut(ref cells[^1], CellPart.Some);
        }
        return (first, end);
    }

    private void ApplyShape(in CellShape shape, int firstColumn, Span<CellPart> cells)
    {
        for (var i = 0; i < cells.Length; i++)
        {
            if (cells[i] != CellPart.None)
            {
                Cut(ref cells[i], shape.GetPart((firstColumn + i) * TileSize, _row * TileSize));
            }
        }
    }

    private void ApplyTiles(in CellClip clip, int firstColumn, Span<CellPart> cells)
    {
        var result = _frame!.ClipBatch.GetResult(_frame.TileClips.UnsafeGetRefAt(clip.Index).Tiles);
        if (result.IsLeftOut || result.HasTooManyLines)
        {
            cells.Clear(); // Nobody knows what it hides, so what is in it is left out too
            return;
        }

        _partsOfTiles.UnsafeSetCount(cells.Length);
        var parts = _partsOfTiles.AsSpan();
        parts.Clear();
        int row = _row - (result.Origin.Y >> TileShift), origin = (result.Origin.X >> TileShift) - firstColumn;
        for (var i = FindFirst(result.Spans, row); i < result.Spans.Length && result.Spans[i].Row == row; i++)
        {
            int first = Math.Max(origin + result.Spans[i].Column, 0), end = Math.Min(origin + result.Spans[i].Column + result.Spans[i].Width, parts.Length);
            if (first < end)
            {
                parts[first..end].Fill(CellPart.All);
            }
        }
        for (var i = FindFirst(result.Tiles, row, 0); i < result.Tiles.Length && result.Tiles[i].Row == row; i++)
        {
            var column = origin + result.Tiles[i].Column;
            if ((uint)column < (uint)parts.Length)
            {
                parts[column] = CellPart.Some;
            }
        }
        for (var i = 0; i < cells.Length; i++)
        {
            Cut(ref cells[i], clip.IsOut ? (CellPart)((int)CellPart.All - (int)parts[i]) : parts[i]);
        }
    }

    // Two parts of a cell can share something or not, so together they are some of it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Cut(ref CellPart cell, CellPart part) => cell = part < cell ? part : cell;

    // The first span from a row on. They are in the order of their rows.
    private static int FindFirst(ReadOnlySpan<TileSpan> spans, int row)
    {
        var (first, end) = (0, spans.Length);
        while (first < end)
        {
            var middle = (first + end) >>> 1;
            (first, end) = spans[middle].Row < row ? (middle + 1, end) : (first, middle);
        }
        return first;
    }

    // The first tile from a place on. They are in the order of their rows, and in a row of their columns.
    private static int FindFirst(ReadOnlySpan<PathTile> tiles, int row, int column)
    {
        var (first, end) = (0, tiles.Length);
        while (first < end)
        {
            var middle = (first + end) >>> 1;
            ref readonly var tile = ref tiles[middle];
            (first, end) = tile.Row < row || (tile.Row == row && tile.Column < column) ? (middle + 1, end) : (first, middle);
        }
        return first;
    }

    /// <summary>Cuts an item in a cell of which its clip shows only some.</summary>
    /// <param name="item">The item.</param>
    /// <param name="tile">The index of the tile in the result of the item, 0 if it has no tiles, or <see cref="WholeCell"/>.</param>
    /// <param name="column">The cell, from the first one of the row.</param>
    /// <param name="coverage">The coverage of the item, column by column. If it covers the whole cell, nobody has to fill this.</param>
    /// <param name="colors">The colors of its pixels, if it is a text whose weight depends on them. Otherwise they are not read.</param>
    /// <param name="box">The pixels that the item can touch. It gets the ones that can be seen of them.</param>
    /// <returns><c>false</c> if nothing can be seen.</returns>
    [SkipLocalsInit]
    public bool TryCut(in CellItem item, int tile, int column, Span<float> coverage, ReadOnlySpan<float> colors, ref TileBox box)
    {
        ref readonly var clip = ref _frame!.Clips.UnsafeGetRefAt(item.Clip);
        var corner = new Point32((_firstColumn + column) * TileSize, _row * TileSize);
        if (!TryCut(clip.Pixels, corner, ref box))
        {
            return false;
        }
        int left = box.Left, right = box.LastColumn + 1, top = box.Top, bottom = box.LastRow + 1;

        FindElements(item.Clip, column, corner);
        coverage = coverage[..PixelCount];
        if (tile == WholeCell)
        {
            if (_elements.Count == 0)
            {
                CellCoverage.Compute(clip.Rect, corner.X, corner.Y, box, coverage);
                return true;
            }
            coverage.Fill(1);
        }

        // The bytes of a tile have no samples. They are multiplied at the end.
        Span<float> share = _share;
        var hasShare = tile != WholeCell && HasBytes(item, tile);
        if (hasShare)
        {
            coverage.CopyTo(share);
            coverage.Fill(1);
        }

        // A bit for each pixel, column by column, that needs a closer look.
        Span<ushort> pixels = stackalloc ushort[TileSize];
        pixels.Clear();
        for (var i = 0; i < _elements.Count; i++)
        {
            var visible = _visible.AsSpan(i * PixelCount, PixelCount);
            if (!_elements[i].HasBytes)
            {
                TileBlendKernels.Multiply(coverage, visible, box, pixels);
                continue;
            }
            if (!hasShare)
            {
                share.Fill(1);
                hasShare = true;
            }
            TileBlendKernels.Multiply(share, visible, box);
        }
        if (hasShare)
        {
            TileBlendKernels.Multiply(coverage, share, box);
        }

        var rect = new RectF64(clip.Rect.Left - corner.X, clip.Rect.Top - corner.Y, clip.Rect.Right - corner.X, clip.Rect.Bottom - corner.Y);
        var rows = (rect.Top > top ? 1u << top : 0) | (rect.Bottom < bottom ? 1u << (bottom - 1) : 0);
        var allRows = (1u << bottom) - (1u << top);
        for (var x = left; x < right; x++)
        {
            var columnOfCoverage = coverage.Slice(x * TileSize, TileSize);
            var isCut = (x == left && rect.Left > left) || (x == right - 1 && rect.Right < right);
            var bits = (isCut ? ~0u : pixels[x] | rows) & allRows;
            if (bits != 0)
            {
                // A column of intersections can visit every edge of every clip for each pixel.
                _frame.Cancellation?.Check();
                do
                {
                    var y = BitOperations.TrailingZeroCount(bits);
                    columnOfCoverage[y] = GetCoverageOfPixel(item, tile, corner, rect, colors, x, y);
                    bits &= bits - 1;
                } while (bits != 0);
            }

            // Vectors also draw the rows beside the box.
            columnOfCoverage[(top & ~3)..top].Clear();
            columnOfCoverage[bottom..((bottom + 3) & ~3)].Clear();
        }
        return true;
    }

    // Leaves the pixels of a cell that are also in others.
    private static bool TryCut(Rect32 pixels, Point32 corner, ref TileBox box)
    {
        int left = Math.Max(box.Left, pixels.Left - corner.X), right = Math.Min(box.LastColumn + 1, pixels.Right - corner.X);
        int top = Math.Max(box.Top, pixels.Top - corner.Y), bottom = Math.Min(box.LastRow + 1, pixels.Bottom - corner.Y);
        if (left >= right || top >= bottom)
        {
            return false;
        }
        box = new(left, top, right - 1, bottom - 1);
        return true;
    }

    // Finds the shapes that cut a cell, and what they show of its pixels.
    private void FindElements(int clip, int column, Point32 corner)
    {
        if (_clipOfElements == clip && _columnOfElements == column)
        {
            return;
        }
        (_clipOfElements, _columnOfElements) = (clip, column);
        _elements.Clear();
        ref var clips = ref _frame!.Clips;
        for (var i = clips[clip].Shape; i != 0; i = clips[i].Next)
        {
            ref readonly var state = ref clips.UnsafeGetRefAt(i);
            var first = _elements.Count * PixelCount;
            if (first == _visible.Length)
            {
                Array.Resize(ref _visible, _visible.Length * 2);
            }
            var visible = _visible.AsSpan(first, PixelCount);
            if (state.Kind == CellClipKind.Shape)
            {
                ref readonly var shape = ref _frame.ClipShapes.UnsafeGetRefAt(state.Index);
                if (shape.GetPart(corner.X, corner.Y) == CellPart.Some)
                {
                    shape.Compute(corner.X, corner.Y, TileBox.All, visible);
                    _elements.Add(new() { Index = state.Index, Tile = WholeCell });
                }
                continue;
            }

            if (!TryGetTile(state, column, out var result, out var index))
            {
                continue; // It shows the whole cell
            }
            ref readonly var tile = ref result.Tiles[index];
            visible.Clear();
            CellCoverage.Compute(tile, result.Edges, result.FirstEdge, _frame.TileClips.UnsafeGetRefAt(state.Index).FillRule, visible);
            if (state.IsOut)
            {
                TileBlendKernels.Invert(visible);
            }
            _elements.Add(new() { Index = state.Index, Tile = index, IsOut = state.IsOut, HasBytes = (tile.Flags & TileFlags.HasCoverage) != 0 });
        }
    }

    // The tile of a clip that cuts a cell. Of a cell without one, everything or nothing is inside.
    private bool TryGetTile(in CellClip clip, int column, out TileBatchResult result, out int index)
    {
        result = _frame!.ClipBatch.GetResult(_frame.TileClips.UnsafeGetRefAt(clip.Index).Tiles);
        int tileRow = _row - (result.Origin.Y >> TileShift), tileColumn = _firstColumn + column - (result.Origin.X >> TileShift);
        index = FindFirst(result.Tiles, tileRow, tileColumn);
        return index < result.Tiles.Length && result.Tiles[index].Row == tileRow && result.Tiles[index].Column == tileColumn;
    }

    // GetCoverage of ShapeColor.glsl, from the box of the pixel on.
    private float GetCoverageOfPixel(in CellItem item, int tile, Point32 corner, RectF64 rect, ReadOnlySpan<float> colors, int x, int y)
    {
        double left = Math.Max(rect.Left, x), top = Math.Max(rect.Top, y);
        var box = new PixelBox((float)left, (float)top, (float)(Math.Min(rect.Right, x + 1) - left), (float)(Math.Min(rect.Bottom, y + 1) - top));
        if (!(box.Width >= MinSize && box.Height >= MinSize))
        {
            return 0;
        }

        var share = box.Width * box.Height;
        var coverage = 1f;
        var hasBytes = tile != WholeCell && HasBytes(item, tile);
        if (hasBytes)
        {
            var result = _frame!.Batch.GetResult(item.Index);
            share *= GetWeighted(GetByte(result, tile, x, y), item, colors, x, y);
        }
        else if (tile != WholeCell)
        {
            coverage = GetWeighted(GetCoverageOfItem(item, tile, corner, box), item, colors, x, y);
        }

        // Where a clip cuts a pixel that is only partly covered, the samples say what is left of both.
        var (mask, hasMask, firstElement) = (PixelCoverage.AllSamples, false, -1);
        for (var i = 0; i < _elements.Count; i++)
        {
            ref readonly var element = ref _elements.UnsafeGetRefAt(i);
            if (element.HasBytes)
            {
                share *= _visible[i * PixelCount + x * TileSize + y];
                continue;
            }
            var visible = GetCoverageOfElement(element, corner, box);
            if (PixelCoverage.IsPart(visible) && PixelCoverage.IsPart(coverage))
            {
                if (!hasMask)
                {
                    hasMask = true;
                    if (firstElement >= 0)
                    {
                        mask = GetMaskOfElement(_elements[firstElement], corner, box);
                    }
                    else if (tile != WholeCell && !hasBytes)
                    {
                        mask = GetMaskOfItem(item, tile, corner, box);
                    }
                }
                var visibleMask = GetMaskOfElement(element, corner, box);
                coverage = element.IsOut
                    ? coverage - PixelCoverage.GetIntersection(coverage, 1 - visible, mask, ~visibleMask & PixelCoverage.AllSamples)
                    : PixelCoverage.GetIntersection(coverage, visible, mask, visibleMask);
                mask &= visibleMask;
            }
            else
            {
                // If the shape covers the pixel, the first partial edge belongs to a clip.
                if (PixelCoverage.IsPart(visible) && coverage >= 0.999f)
                {
                    firstElement = i;
                }
                coverage *= visible;
            }
        }
        return coverage * share;
    }

    // The weight of a text comes before the clips: where one cuts a glyph is no edge of the glyph.
    private float GetWeighted(float coverage, in CellItem item, ReadOnlySpan<float> colors, int x, int y)
    {
        var strength = _frame!.TextWeight;
        if (!item.IsText || strength <= 0)
        {
            return coverage;
        }
        var light = item.Paint == 0 ? TextKernels.GetLight(item.Color) : TextKernels.GetLight(colors, x * TileSize + y);
        return TextKernels.GetWeighted(coverage, light, strength);
    }

    private bool HasBytes(in CellItem item, int tile)
        => item.Kind == CellItemKind.Tiles && (_frame!.Batch.GetResult(item.Index).Tiles[tile].Flags & TileFlags.HasCoverage) != 0;

    private float GetCoverageOfItem(in CellItem item, int tile, Point32 corner, in PixelBox box)
    {
        switch (item.Kind)
        {
            case CellItemKind.Tiles:
                var result = _frame!.Batch.GetResult(item.Index);
                return PixelCoverage.GetCoverage(result.Tiles[tile], GetEdges(result, tile), item.FillRule, box);
            case CellItemKind.Shape:
                return _frame!.Shapes.UnsafeGetRefAt(item.Index).GetCoverage(corner.X, corner.Y, box);
            default:
                var rect = _frame!.Rects[item.Index];
                double left = corner.X + (double)box.Left, top = corner.Y + (double)box.Top;
                var width = Math.Min(rect.Right, left + box.Width) - Math.Max(rect.Left, left);
                var height = Math.Min(rect.Bottom, top + box.Height) - Math.Max(rect.Top, top);
                return (float)(Math.Max(width, 0) * Math.Max(height, 0) / (box.Width * (double)box.Height));
        }
    }

    private uint GetMaskOfItem(in CellItem item, int tile, Point32 corner, in PixelBox box)
    {
        switch (item.Kind)
        {
            case CellItemKind.Tiles:
                var result = _frame!.Batch.GetResult(item.Index);
                return PixelCoverage.GetMask(result.Tiles[tile], GetEdges(result, tile), item.FillRule, box);
            case CellItemKind.Shape:
                return _frame!.Shapes.UnsafeGetRefAt(item.Index).GetMask(corner.X, corner.Y, box);
            default:
                var rect = _frame!.Rects[item.Index];
                return PixelCoverage.GetMask(new RectF64(rect.Left - corner.X, rect.Top - corner.Y, rect.Right - corner.X, rect.Bottom - corner.Y), box);
        }
    }

    private float GetCoverageOfElement(in Element element, Point32 corner, in PixelBox box)
    {
        if (element.Tile == WholeCell)
        {
            return _frame!.ClipShapes.UnsafeGetRefAt(element.Index).GetCoverage(corner.X, corner.Y, box);
        }
        ref readonly var clip = ref _frame!.TileClips.UnsafeGetRefAt(element.Index);
        var result = _frame.ClipBatch.GetResult(clip.Tiles);
        var inside = PixelCoverage.GetCoverage(result.Tiles[element.Tile], GetEdges(result, element.Tile), clip.FillRule, box);
        return element.IsOut ? 1 - inside : inside;
    }

    private uint GetMaskOfElement(in Element element, Point32 corner, in PixelBox box)
    {
        if (element.Tile == WholeCell)
        {
            return _frame!.ClipShapes.UnsafeGetRefAt(element.Index).GetMask(corner.X, corner.Y, box);
        }
        ref readonly var clip = ref _frame!.TileClips.UnsafeGetRefAt(element.Index);
        var result = _frame.ClipBatch.GetResult(clip.Tiles);
        var mask = PixelCoverage.GetMask(result.Tiles[element.Tile], GetEdges(result, element.Tile), clip.FillRule, box);
        return element.IsOut ? ~mask & PixelCoverage.AllSamples : mask;
    }

    private static ReadOnlySpan<TileEdge> GetEdges(in TileBatchResult result, int tile) => result.Edges.Slice(result.Tiles[tile].FirstEdge - result.FirstEdge, result.Tiles[tile].EdgeCount);

    private static float GetByte(in TileBatchResult result, int tile, int x, int y)
        => MemoryMarshal.AsBytes(result.Edges.Slice(result.Tiles[tile].FirstEdge - result.FirstEdge, TileCoverage.EdgesPerTile))[y * TileSize + x] * (1f / byte.MaxValue);

    /// <summary>A shape of a clip that cuts a cell.</summary>
    private struct Element
    {
        /// <summary>The index of the formula, or of the <see cref="CellTileClip"/>.</summary>
        public int Index;

        /// <summary>The index of the tile in the result of the clip, or <see cref="WholeCell"/> for a formula.</summary>
        public int Tile;

        public bool IsOut;
        public bool HasBytes;
    }
}
