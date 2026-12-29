// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Where something was drawn since a segment of the plan has begun, in cells of some pixels.</summary>
internal sealed class DrawnCells
{
    private const int CellShift = 5;

    // One bit for each cell. A row starts with a new number.
    private ulong[] _bits = [];
    private int _numbersPerRow;
    private int _rows;

    /// <summary>The segment, or -1 for none.</summary>
    public int Segment = -1;

    /// <summary>The first run of the plan that can have more draws, and the first draw that has no cells yet.</summary>
    public int Run;
    public int Draw;

    /// <summary>Starts without a cell.</summary>
    /// <param name="size">The pixels that can be drawn.</param>
    public void Clear(Size32 size)
    {
        _numbersPerRow = ((size.Width - 1) >> (CellShift + 6)) + 1;
        _rows = GetCount(size.Height);
        if (_bits.Length < _numbersPerRow * _rows)
        {
            _bits = new ulong[_numbersPerRow * _rows];
        }
        else
        {
            _bits.AsSpan(0, _numbersPerRow * _rows).Clear();
        }
    }

    /// <summary>Adds the cells of some pixels.</summary>
    public void Add(Rect32 pixels)
    {
        var (left, top, right, bottom) = GetCells(pixels, _numbersPerRow << 6, _rows);
        for (var y = top; y < bottom; y++)
        {
            for (var i = left >> 6; i << 6 < right; i++)
            {
                _bits[y * _numbersPerRow + i] |= GetMask(i, left, right);
            }
        }
    }

    /// <summary>Gets whether one of the cells of some pixels was added.</summary>
    public bool Contains(Rect32 pixels)
    {
        var (left, top, right, bottom) = GetCells(pixels, _numbersPerRow << 6, _rows);
        for (var y = top; y < bottom; y++)
        {
            for (var i = left >> 6; i << 6 < right; i++)
            {
                if ((_bits[y * _numbersPerRow + i] & GetMask(i, left, right)) != 0)
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Gets how many cells some pixels in a row need.</summary>
    public static int GetCount(int length) => ((length - 1) >> CellShift) + 1;

    /// <summary>Gets the cells of some pixels.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="columns">How many cells a row has.</param>
    /// <param name="rows">The number of rows.</param>
    public static (int Left, int Top, int Right, int Bottom) GetCells(Rect32 pixels, int columns, int rows)
    {
        const int roundUp = (1 << CellShift) - 1;
        var (left, top) = (Math.Max(pixels.Left, 0) >> CellShift, Math.Max(pixels.Top, 0) >> CellShift);
        var (right, bottom) = (Math.Min((pixels.Right + roundUp) >> CellShift, columns), Math.Min((pixels.Bottom + roundUp) >> CellShift, rows));
        return pixels.IsEmpty || right <= left || bottom <= top ? default : (left, top, right, bottom);
    }

    // The bits of a number that are from the left cell to the one before the right cell.
    private static ulong GetMask(int index, int left, int right)
    {
        var (first, end) = (Math.Max(left - (index << 6), 0), Math.Min(right - (index << 6), 64));
        return (ulong.MaxValue << first) & (ulong.MaxValue >> (64 - end));
    }
}
