// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

internal sealed partial class CellPainter
{
    // The pixels of the last cell whose rows have one color each, one pixel for each row. The next cells of the row often have the same.
    private readonly byte[] _rows = new byte[TileSize * CellTarget.MaxBytesPerPixel];

    // What this cell has: its first entry, or -1, and the color below it.
    private int _firstOfRows;
    private Vector4 _groundOfRows;

    // Draws an opaque cell in which all pixels of a row have the same color, or all pixels of a column: only horizontal sides go through it, or only
    // vertical ones. One column stands for all of them then, or one row. Most sides of a user interface are like this. The bytes are the ones that all
    // pixels would get. Returns false if the cell has something else, which nearly always is its first item.
    private bool TryDrawLines(CellFrame frame, int column, int row, in CellTarget target, int first, Vector4 ground)
    {
        int left = (_firstColumn + column) * TileSize, top = row * TileSize;
        var (hasRows, hasColumns) = (target.IsBitmap, target.IsBitmap);
        var count = 0;
        for (var i = first; i >= 0 && (hasRows || hasColumns); i = _entries[i].Next)
        {
            if ((++count & (FrameCancellation.Interval - 1)) == 0)
            {
                frame.Cancellation?.Check();
            }
            ref readonly var entry = ref _entries.UnsafeGetRefAt(i);
            ref readonly var item = ref frame.Items.UnsafeGetRefAt(entry.Item);
            if (entry.IsCut || item.Paint != 0)
            {
                return false;
            }
            if (entry.Tile == WholeCell)
            {
                continue;
            }
            switch (item.Kind)
            {
                case CellItemKind.Rect:
                    var rect = frame.Rects[item.Index];
                    hasRows = hasRows && HasWholeColumn(rect, column);
                    hasColumns = hasColumns && HasWholeRow(rect, row);
                    break;
                case CellItemKind.Shape:
                    ref readonly var shape = ref frame.Shapes.UnsafeGetRefAt(item.Index);
                    hasRows = hasRows && shape.HasOneShareInRows(left);
                    hasColumns = hasColumns && shape.HasOneShareInColumns(top);
                    break;
                default:
                    return false;
            }
        }
        if (!hasRows && !hasColumns)
        {
            return false;
        }

        if (hasRows)
        {
            if (!HasSameRows(first, ground))
            {
                DrawLines(frame, left, top, first, ground, new(0, 0, 0, TileSize - 1));
                target.ConvertRows(_cell, _rows);
            }
            (_firstOfRows, _groundOfRows) = (first, ground);
            target.WriteRows(_firstColumn + column, row, _rows);
        }
        else
        {
            DrawLines(frame, left, top, first, ground, new(0, 0, TileSize - 1, 0));
            target.WriteColumns(_firstColumn + column, row, _cell);
        }
        return true;
    }

    // Draws the items into the pixels of a box.
    private void DrawLines(CellFrame frame, int left, int top, int first, Vector4 ground, TileBox pixels)
    {
        TileBlendKernels.Fill(_cell, ground, pixels);
        var count = 0;
        for (var i = first; i >= 0; i = _entries[i].Next)
        {
            if ((++count & (FrameCancellation.Interval - 1)) == 0)
            {
                frame.Cancellation?.Check();
            }
            ref readonly var entry = ref _entries.UnsafeGetRefAt(i);
            ref readonly var item = ref frame.Items.UnsafeGetRefAt(entry.Item);
            var box = GetBox(item.Pixels, left, top);
            box = new(Math.Max(box.Left, pixels.Left), Math.Max(box.Top, pixels.Top), Math.Min(box.LastColumn, pixels.LastColumn), Math.Min(box.LastRow, pixels.LastRow));
            if (entry.Tile == WholeCell)
            {
                box = pixels;
                _coverage.AsSpan().Fill(1);
            }
            else
            {
                ComputeShape(frame, item, left, top, box);
            }
            TileBlendKernels.Blend(_cell, _coverage, item.Color, box, isOpaque: true);
        }
    }

    // Whether a cell has the same rows as the last one with rows: the same items over the same color, and each item covers the whole cell in both, or in
    // none. Where it does not, only its upper and lower sides go through both cells. A frame can cover one cell, and only a part of the next one.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool HasSameRows(int first, Vector4 ground)
    {
        if (_firstOfRows < 0 || ground != _groundOfRows)
        {
            return false;
        }
        int i = first, j = _firstOfRows;
        for (; i >= 0 && j >= 0; (i, j) = (_entries[i].Next, _entries[j].Next))
        {
            if (_entries[i].Item != _entries[j].Item || _entries[i].Tile != _entries[j].Tile)
            {
                return false;
            }
        }
        return i == j;
    }
}
