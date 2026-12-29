// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>For each cell of a page, the last step of <see cref="LayerPlan"/> that draws there. A cell is as large as the ones of <see cref="DrawnCells"/>.</summary>
internal sealed class StepCells
{
    /// <summary>How many steps there can be.</summary>
    public const int MaxSteps = ushort.MaxValue;

    // The step and one, or 0 for none.
    private ushort[] _cells = [];
    private int _columns;
    private int _rows;

    /// <summary>Starts without a step.</summary>
    /// <param name="size">The pixels that can be drawn.</param>
    public void Clear(Size32 size)
    {
        (_columns, _rows) = (DrawnCells.GetCount(size.Width), DrawnCells.GetCount(size.Height));
        if (_cells.Length < _columns * _rows)
        {
            _cells = new ushort[_columns * _rows];
        }
        else
        {
            _cells.AsSpan(0, _columns * _rows).Clear();
        }
    }

    /// <summary>Gets the last step in the cells of some pixels.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="last">What is returned if no step in there is later. It is -1 for none.</param>
    public int GetLast(Rect32 pixels, int last)
    {
        var cells = DrawnCells.GetCells(pixels, _columns, _rows);
        for (var y = cells.Top; y < cells.Bottom; y++)
        {
            var row = _cells.AsSpan(y * _columns + cells.Left, cells.Right - cells.Left);
            if (row.Length < Vector128<ushort>.Count)
            {
                foreach (var cell in row)
                {
                    last = Math.Max(last, cell - 1);
                }
                continue;
            }
            for (int index; last + 2 <= ushort.MaxValue && (index = row.IndexOfAnyInRange((ushort)(last + 2), ushort.MaxValue)) >= 0; row = row[(index + 1)..])
            {
                last = row[index] - 1;
            }
        }
        return last;
    }

    /// <summary>Sets the step in the cells of some pixels. It is not before the ones that are there.</summary>
    public void Set(Rect32 pixels, int step)
    {
        var cells = DrawnCells.GetCells(pixels, _columns, _rows);
        for (var y = cells.Top; y < cells.Bottom; y++)
        {
            _cells.AsSpan(y * _columns + cells.Left, cells.Right - cells.Left).Fill((ushort)(step + 1));
        }
    }
}
