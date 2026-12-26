// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

// Small text over one color, as in most cells of a page or an editor. Such a cell gets its color like all others, and then the pixels of its glyphs.
internal sealed partial class CellPainter
{
    private readonly TextColors _textColors = new();

    // The cells of the row that still need their glyphs.
    private UnsafeList<TextCell> _textCells = new();

    // For each column of pixels of a cell, a bit for each row in which a glyph covers something.
    private readonly ushort[] _coveredRows = new ushort[TileSize];

    // Takes a cell if it has nothing but small glyphs over an opaque color, and if there are tables for their colors.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryAddTextCell(CellFrame frame, int column, in CellTarget target, int first, Vector4 ground)
    {
        for (var i = first; i >= 0; i = _entries[i].Next)
        {
            ref readonly var entry = ref _entries.UnsafeGetRefAt(i);
            ref readonly var item = ref frame.Items.UnsafeGetRefAt(entry.Item);
            if (item.Kind != CellItemKind.Glyph || entry.IsCut || item.Paint != 0 || !_textColors.TryGet(target, ground, item.Color, item.HasSubpixels, out _))
            {
                return false;
            }
        }
        _textCells.Add(new(column, first, ground));
        return true;
    }

    // Draws the glyphs when all cells of the row have their colors.
    private void DrawTextCells(CellFrame frame, int row, in CellTarget target)
    {
        foreach (ref readonly var cell in _textCells.AsSpan())
        {
            if (!TryDrawGlyphs(frame, cell, row, target))
            {
                DrawPixels(frame, cell.Column, row, target, cell.First, cell.Ground, isOpaque: true);
            }
        }
        _textCells.Clear();
    }

    // Returns false if two glyphs cover the same pixel, or if the colors of other cells took the place of a table. Then all pixels are drawn again.
    private bool TryDrawGlyphs(CellFrame frame, in TextCell cell, int row, in CellTarget target)
    {
        int left = (_firstColumn + cell.Column) * TileSize, top = row * TileSize;
        _coveredRows.AsSpan().Clear();
        for (var i = cell.First; i >= 0; i = _entries[i].Next)
        {
            ref readonly var item = ref frame.Items.UnsafeGetRefAt(_entries.UnsafeGetRefAt(i).Item);
            ref readonly var image = ref frame.GetGlyph(item, out var place);
            if (!_textColors.TryGet(target, cell.Ground, item.Color, item.HasSubpixels, out var pixels))
            {
                return false;
            }
            var box = GetBox(item.Pixels, left, top);
            var coverage = frame.Glyphs.GetBytes(image, left + box.Left - place.Left, top + box.Top - place.Top);
            if (!target.TryDrawGlyph(_firstColumn + cell.Column, row, box, image, coverage, pixels, _coveredRows))
            {
                return false;
            }
        }
        return true;
    }

    private readonly struct TextCell(int column, int first, Vector4 ground)
    {
        public readonly Vector4 Ground = ground;
        public readonly int Column = column;

        /// <summary>The entry of its first glyph.</summary>
        public readonly int First = first;
    }
}
