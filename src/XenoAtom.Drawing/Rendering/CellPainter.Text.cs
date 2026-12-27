// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

// Small text with nothing above it, as nearly all text of a page or an editor. In the cells where this is so, its glyphs are in no list. When the cells
// of the row have their pixels, each glyph is drawn once over all of these that have the same color. A cell with more than one color below its text, or in
// which two glyphs cover the same pixel, is drawn with all of its glyphs instead.
internal sealed partial class CellPainter
{
    private readonly TextColors _textColors = new();

    // The glyphs, from the topmost one down.
    private UnsafeList<TopGlyph> _topGlyphs = new();

    // How many entries they need if all of their cells are drawn again.
    private int _topEntries;

    // For each cell what these glyphs need to know of it, and its color. Both are only there if there is such a glyph.
    private UnsafeList<TextGround> _grounds = new();
    private UnsafeList<Vector4> _groundColors = new();

    // For each cell that is drawn again, the first entry of its glyphs, or -1.
    private UnsafeList<int> _firstOfText = new();

    // For each column of pixels, a bit for each row in which a glyph covers something.
    private UnsafeList<ushort> _coveredRows = new();

    private enum TextGround : byte
    {
        NoText,

        // There is text, and nobody has looked at what is below it.
        Unknown,

        // It has one opaque color.
        OneColor,

        // All of it has to be drawn with entries of these glyphs.
        Pixels,
    }

    private void BeginText(int columnCount)
    {
        _topGlyphs.Clear();
        _topEntries = 0;
        _grounds.UnsafeSetCount(columnCount);
        _grounds.AsSpan().Clear();
        _groundColors.UnsafeSetCount(columnCount);
        _firstOfText.UnsafeSetCount(columnCount); // Not when they are needed: this can be in a later frame
        _coveredRows.UnsafeSetCount(columnCount * TileSize);
    }

    // Whether the next item has nothing but such glyphs above it in a cell. A layer around it is then drawn as if it was not there, because each other one
    // has an entry in the cells in which it is seen, and hides everything in the others.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsTop(int column) => _first.UnsafeGetRefAt(column) < 0 && _hiddenFrom.UnsafeGetRefAt(column) == Open;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddTopGlyph(int index, int column, bool continues)
    {
        _grounds.UnsafeGetRefAt(column) = TextGround.Unknown;
        _topEntries++;
        if (continues)
        {
            _topGlyphs.UnsafeGetRefAt(_topGlyphs.Count - 1).End++;
        }
        else
        {
            _topGlyphs.Add(new(index, column));
        }
    }

    // Gets the color below the glyphs of a cell, if it has one.
    private bool TryGetGround<TRow>(CellFrame frame, int column, in CellTarget target, out Vector4 color) where TRow : struct
    {
        color = default;
        var isOneColor = !HasLayers(column) && GetColor<TRow>(frame, column, target, out color, out var isOpaque) < 0 && isOpaque;
        color.W = 1;
        _grounds.UnsafeGetRefAt(column) = isOneColor ? TextGround.OneColor : TextGround.Pixels;
        _groundColors.UnsafeGetRefAt(column) = color;
        return isOneColor;
    }

    // Draws the glyphs when all cells of the row have their colors.
    private void DrawTopGlyphs(CellFrame frame, int row, in CellTarget target)
    {
        _coveredRows.AsSpan().Clear();
        var glyphs = _topGlyphs.AsSpan();
        while (glyphs.Length > FrameCancellation.Interval)
        {
            DrawGlyphs(frame, row, target, glyphs[^FrameCancellation.Interval..]);
            frame.Cancellation?.Check();
            glyphs = glyphs[..^FrameCancellation.Interval];
        }
        DrawGlyphs(frame, row, target, glyphs);
    }

    // AddTopGlyph recorded each range inside this row. Its columns index both ground lists.
    private void DrawGlyphs(CellFrame frame, int row, in CellTarget target, ReadOnlySpan<TopGlyph> glyphs)
    {
        for (var i = glyphs.Length - 1; i >= 0; i--)
        {
            ref readonly var glyph = ref glyphs[i];
            ref readonly var item = ref frame.Items.UnsafeGetRefAt(glyph.Item);
            for (int first = glyph.First, end; first < glyph.End; first = end)
            {
                end = first + 1;
                if (_grounds.UnsafeGetRefAt(first) != TextGround.OneColor)
                {
                    continue;
                }
                var color = _groundColors.UnsafeGetRefAt(first);
                while (end < glyph.End && _grounds.UnsafeGetRefAt(end) == TextGround.OneColor && _groundColors.UnsafeGetRefAt(end) == color)
                {
                    end++;
                }
                if (!TryDrawGlyph(frame, item, first, end, row, target, color))
                {
                    _grounds.AsSpan()[first..end].Fill(TextGround.Pixels);
                }
            }
        }
    }

    // Returns false if another glyph covers one of its pixels, or if its colors have no table yet.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryDrawGlyph(CellFrame frame, in CellItem item, int first, int end, int row, in CellTarget target, Vector4 ground)
    {
        if (!_textColors.TryGet(target, ground, item.Color, item.HasSubpixels, out var colors))
        {
            return false;
        }
        var pixels = Rect32.Intersect(item.Pixels, target.GetArea(_firstColumn + first, row, end - first));
        if (pixels.IsEmpty)
        {
            return true;
        }
        ref readonly var image = ref frame.GetGlyph(item, out var place);
        var coverage = frame.Glyphs.GetBytes(image, pixels.Left - place.Left, pixels.Top - place.Top);
        return target.TryDrawGlyph(pixels, pixels.Top - row * TileSize, image, coverage, colors, _coveredRows.AsSpan().Slice(pixels.Left - _firstColumn * TileSize, pixels.Width));
    }

    // Draws the cells that need more than a look into a table, or whose glyphs are not over one color. The entries of these glyphs come after all others.
    private void DrawOtherTextCells<TRow>(CellFrame frame, int row, in CellTarget target) where TRow : struct
    {
        if (!_grounds.AsSpan().Contains(TextGround.Pixels))
        {
            return;
        }
        _firstOfText.AsSpan().Fill(-1);
        foreach (ref readonly var glyph in _topGlyphs.AsSpan())
        {
            CheckEntry<TRow>(frame);
            for (var column = glyph.First; column < glyph.End; column++)
            {
                if (_grounds[column] == TextGround.Pixels)
                {
                    _entries.Add(new(_firstOfText[column], glyph.Item, tile: 0, isCut: false));
                    _firstOfText[column] = _entries.Count - 1;
                }
            }
        }
        for (var column = 0; column < _columnCount; column++)
        {
            if (_grounds[column] != TextGround.Pixels)
            {
                continue;
            }
            ref var next = ref _first.UnsafeGetRefAt(column);
            while (next >= 0)
            {
                CheckEntry<TRow>(frame);
                next = ref _entries.UnsafeGetRefAt(next).Next;
            }
            next = _firstOfText[column];
            var isOneColor = HasLayers(column) ? DrawCellWithLayers<TRow>(frame, column, row, target, out var color) : DrawCell<TRow>(frame, column, row, target, out color);
            if (isOneColor)
            {
                target.Fill(_firstColumn + column, row, 1, color);
            }
        }
    }

    // A glyph and cells beside each other in which it is. If something is above it in one of its cells, it has none, or several of these.
    private struct TopGlyph(int item, int column)
    {
        public readonly int Item = item;
        public readonly int First = column;
        public int End = column + 1;
    }
}
