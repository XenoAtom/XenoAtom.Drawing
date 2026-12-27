// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>16 × 16 pixels of a page with seamless layers, and the lists with all instances that can cover them.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuCell
{
    /// <summary>The column of the cell, and the row in the upper 16 bits.</summary>
    public uint Place;

    /// <summary>The first of its entries.</summary>
    public uint First;

    /// <summary>The number of its entries.</summary>
    public uint Count;

    /// <summary>The first entry of its block, which has the large instances.</summary>
    public uint FirstOfBlock;

    /// <summary>The number of entries of its block.</summary>
    public uint CountOfBlock;
}

/// <summary>An instance in a list.</summary>
/// <param name="instance">Its index and 1.</param>
/// <param name="box">The pixels of the cell or of the block that it can cover: the first column, the first row, the last column and the last row, with 8 bits each.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GpuCellEntry(uint instance, uint box)
{
    public readonly uint Instance = instance;
    public readonly uint Box = box;
}

/// <summary>
/// Sorts the instances of seamless layers into lists for some pixels each, so that a pixel finds all that can cover it. They are added from the last to
/// the first one, and what is behind something opaque is left out. It knows no object of the GPU.
/// </summary>
/// <remarks>
/// A small instance is in the lists of all cells that it touches. A large one is in the lists of the blocks, so a rectangle as large as the target has
/// some hundred entries and not some ten thousand.
/// </remarks>
/// <param name="maxBufferSize">How many bytes a shader can read from a buffer.</param>
internal sealed class CellLists(uint maxBufferSize)
{
    /// <summary>A cell has 16 pixels in each direction. The shaders have the same number.</summary>
    private const int CellShift = 4;

    private const int CellSize = 1 << CellShift;

    /// <summary>A block has 256 pixels in each direction, so a place in it has 8 bits.</summary>
    private const int BlockShift = 8;

    // In each direction.
    private const int CellsPerBlock = 1 << (BlockShift - CellShift);

    // What touches more cells goes into the lists of the blocks.
    private const int MaxCellsPerInstance = CellsPerBlock * CellsPerBlock;

    // But not if most cells of these blocks are far away from it. All of their pixels would look at a thin line that crosses the page.
    private const int MaxCellsPerTouchedCell = 4;

    internal const int DefaultMaxEntries = 1 << 22;

    // One bit for each row of a cell.
    private const ushort AllRows = ushort.MaxValue;

    private readonly int _maxCells = FrameBuilder.GetMaxCount<GpuCell>(maxBufferSize);
    private UnsafeList<Item> _items = new();
    private ushort[] _covered = []; // The rows of each cell that something opaque hides from side to side
    private int[] _counts = []; // For each list the number of its entries: the cells, and then the blocks
    private int[] _rows = [];
    private int _columns;
    private int _blockColumns;
    private int _blockRows;
    private Size32 _usedCells;

    /// <summary>The cells of all lists.</summary>
    public UnsafeList<GpuCell> Cells = new();

    /// <summary>The entries of all lists.</summary>
    public UnsafeList<GpuCellEntry> Entries = new();

    /// <summary>Gets or sets how many entries there can be: 32 MB. Tests have less.</summary>
    public int MaxEntries { get; set; } = Math.Min(DefaultMaxEntries, FrameBuilder.GetMaxCount<GpuCellEntry>(maxBufferSize));

    /// <summary>Gets whether there is no place for more entries, so that the lists cannot be complete.</summary>
    public bool IsFull => Entries.Count + _items.Count > MaxEntries;

    private int CellCount => _blockRows * CellsPerBlock * _columns;

    /// <summary>Removes the last cells and entries.</summary>
    /// <param name="cells">How many cells stay.</param>
    /// <param name="entries">How many entries stay.</param>
    public void Shrink(int cells, int entries)
    {
        Cells.UnsafeSetCount(cells);
        Entries.UnsafeSetCount(entries);
    }

    /// <summary>Removes all lists and frees their memory.</summary>
    public void Free()
    {
        (Cells, Entries, _items) = (new(), new(), new());
        (_covered, _counts, _rows) = ([], [], []);
    }

    /// <summary>Starts lists for all pixels of a page.</summary>
    /// <param name="size">The size of the page.</param>
    public void Begin(Size32 size)
    {
        const int blockSize = 1 << BlockShift;
        (_blockColumns, _blockRows) = ((size.Width + blockSize - 1) >> BlockShift, (size.Height + blockSize - 1) >> BlockShift);
        _columns = _blockColumns * CellsPerBlock;
        _usedCells = new((size.Width + CellSize - 1) >> CellShift, (size.Height + CellSize - 1) >> CellShift);
        var (cellCount, blockCount) = (CellCount, _blockColumns * _blockRows);
        if (_covered.Length < cellCount)
        {
            _covered = new ushort[cellCount];
        }
        if (_counts.Length < cellCount + blockCount)
        {
            _counts = new int[cellCount + blockCount];
        }
        if (_rows.Length < 2 * _usedCells.Height)
        {
            _rows = new int[2 * _usedCells.Height];
        }
        _counts.AsSpan(0, cellCount + blockCount).Clear();
        _items.Clear();

        // The cells of a block that are outside of the page need nothing.
        _covered.AsSpan(0, cellCount).Fill(AllRows);
        for (var y = 0; y < _usedCells.Height; y++)
        {
            _covered.AsSpan(y * _columns, _usedCells.Width).Clear();
        }
    }

    /// <summary>Adds an instance that is behind the ones before it.</summary>
    /// <param name="index">Its index.</param>
    /// <param name="pixels">All pixels that it can cover. They are in the page, and not empty.</param>
    /// <param name="isOpaque">Whether nothing behind these pixels can be seen.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(int index, Rect32 pixels, bool isOpaque)
    {
        int left = pixels.Left >> CellShift, top = pixels.Top >> CellShift, right = (pixels.Right - 1) >> CellShift, bottom = (pixels.Bottom - 1) >> CellShift;
        if ((right - left + 1) * (bottom - top + 1) > MaxCellsPerInstance)
        {
            AddLarge(index, pixels, isOpaque);
            return;
        }
        for (var y = top; y <= bottom; y++)
        {
            AddRow(index, pixels, y, left, right, isOpaque);
        }
    }

    /// <summary>Adds an instance with a formula that is turned.</summary>
    /// <param name="index">Its index.</param>
    /// <param name="pixels"><inheritdoc cref="Add" path="/param[@name='pixels']"/></param>
    /// <param name="shape">The formula.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void AddTurned(int index, Rect32 pixels, in GpuShape shape)
    {
        // The corners of the shape in pixels, with all pixels that its sides touch.
        var matrix = shape.Matrix;
        var determinant = matrix.X * matrix.W - matrix.Y * matrix.Z;
        var margin = new Vector2(new Vector2(matrix.X, matrix.Z).Length(), new Vector2(matrix.Y, matrix.W).Length()) * 1.5f;
        var half = shape.HalfSize + margin;
        Span<Vector2> corners = stackalloc Vector2[4];
        var sum = Vector2.Zero;
        for (var i = 0; i < 4; i++)
        {
            var place = new Vector2(i is 0 or 3 ? -half.X : half.X, i < 2 ? -half.Y : half.Y) - shape.Offset;
            corners[i] = new Vector2(matrix.W * place.X - matrix.Z * place.Y, matrix.X * place.Y - matrix.Y * place.X) / determinant + new Vector2(shape.X, shape.Y);
            sum += corners[i];
        }
        int first = pixels.Top >> CellShift, last = (pixels.Bottom - 1) >> CellShift;
        if (first == last || !float.IsFinite(sum.X + sum.Y))
        {
            Add(index, pixels, isOpaque: false);
            return;
        }

        // The columns of cells in each row.
        var rows = _rows.AsSpan();
        var count = 0;
        for (var y = first; y <= last; y++)
        {
            var (left, right) = GetColumns(corners, y << CellShift, (y + 1) << CellShift, pixels);
            (rows[2 * y], rows[2 * y + 1]) = (left, right);
            count += Math.Max(((right - 1) >> CellShift) - (left >> CellShift) + 1, 0);
        }
        if (count > MaxCellsPerInstance && AddTurnedToBlocks(index, pixels, corners, count))
        {
            return;
        }
        for (var y = first; y <= last; y++)
        {
            if (rows[2 * y] < rows[2 * y + 1])
            {
                AddRow(index, pixels, y, rows[2 * y] >> CellShift, (rows[2 * y + 1] - 1) >> CellShift, isOpaque: false);
            }
        }
    }

    /// <summary>Ends the lists of a page.</summary>
    /// <param name="cells">Its cells: the first one, and the end. A cell without an entry is left out.</param>
    /// <returns>Whether there is a place for them. Otherwise nothing is added.</returns>
    public bool TryEnd(out DrawRange cells)
    {
        cells = new(Cells.Count, Cells.Count);
        if (_items.Count == 0)
        {
            return true;
        }
        if (IsFull || Cells.Count > _maxCells - _usedCells.Width * _usedCells.Height)
        {
            return false;
        }

        // The counts become the places of the first entry of each list, and move on with each entry.
        var place = Entries.Count;
        var counts = _counts.AsSpan(0, CellCount + _blockColumns * _blockRows);
        var blocks = counts[CellCount..];
        foreach (ref var count in blocks)
        {
            (count, place) = (place, place + count);
        }
        var endOfBlocks = place;
        for (var y = 0; y < _usedCells.Height; y++)
        {
            var row = counts.Slice(y * _columns, _usedCells.Width);
            var firstBlock = y / CellsPerBlock * _blockColumns;
            for (var x = 0; x < row.Length; x++)
            {
                var block = firstBlock + x / CellsPerBlock;
                var countOfBlock = (block + 1 < blocks.Length ? blocks[block + 1] : endOfBlocks) - blocks[block];
                var count = row[x];
                row[x] = place;
                if (count + countOfBlock > 0)
                {
                    Cells.Add(new() { Place = (uint)x | ((uint)y << 16), First = (uint)place, Count = (uint)count, FirstOfBlock = (uint)blocks[block], CountOfBlock = (uint)countOfBlock });
                }
                place += count;
            }
        }

        Entries.UnsafeSetCount(place);
        var entries = Entries.AsSpan();
        foreach (ref readonly var item in _items.AsSpan())
        {
            entries[counts[item.List]++] = item.Entry;
        }
        _items.Clear();
        cells = cells with { End = Cells.Count };
        return true;
    }

    private void AddRow(int index, Rect32 pixels, int y, int left, int right, bool isOpaque)
    {
        const int lastPixel = CellSize - 1;
        int top = Math.Max(pixels.Top - (y << CellShift), 0), bottom = Math.Min(pixels.Bottom - 1 - (y << CellShift), lastPixel);
        var rows = GetRows(top, bottom);
        var box = ((uint)top << 8) | ((uint)bottom << 24);
        for (var x = left; x <= right; x++)
        {
            var list = y * _columns + x;
            ref var covered = ref _covered[list];
            if ((rows & ~covered) == 0)
            {
                continue;
            }
            int first = Math.Max(pixels.Left - (x << CellShift), 0), last = Math.Min(pixels.Right - 1 - (x << CellShift), lastPixel);
            _items.Add(new(list, new((uint)index + 1, box | (uint)first | ((uint)last << 16))));
            _counts[list]++;
            if (isOpaque && last - first == lastPixel)
            {
                covered |= rows;
            }
        }
    }

    // Returns false if the cells are better.
    private bool AddTurnedToBlocks(int index, Rect32 pixels, ReadOnlySpan<Vector2> corners, int cellCount)
    {
        int first = pixels.Top >> BlockShift, last = (pixels.Bottom - 1) >> BlockShift;
        for (var y = first; y <= last; y++)
        {
            var (left, right) = GetColumns(corners, y << BlockShift, (y + 1) << BlockShift, pixels);
            cellCount -= left < right ? (((right - 1) >> BlockShift) - (left >> BlockShift) + 1) * (MaxCellsPerInstance / MaxCellsPerTouchedCell) : 0;
        }
        if (cellCount < 0)
        {
            return false;
        }
        for (var y = first; y <= last; y++)
        {
            var (left, right) = GetColumns(corners, y << BlockShift, (y + 1) << BlockShift, pixels);
            if (left < right)
            {
                AddRowOfBlocks(index, pixels, y, left >> BlockShift, (right - 1) >> BlockShift);
            }
        }
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddLarge(int index, Rect32 pixels, bool isOpaque)
    {
        for (var y = pixels.Top >> BlockShift; y <= (pixels.Bottom - 1) >> BlockShift; y++)
        {
            AddRowOfBlocks(index, pixels, y, pixels.Left >> BlockShift, (pixels.Right - 1) >> BlockShift);
        }
        if (!isOpaque)
        {
            return;
        }

        // The columns that it covers from side to side.
        const int lastPixel = CellSize - 1;
        int left = (pixels.Left + lastPixel) >> CellShift, right = pixels.Right >> CellShift;
        for (var y = pixels.Top >> CellShift; y <= (pixels.Bottom - 1) >> CellShift && left < right; y++)
        {
            int top = Math.Max(pixels.Top - (y << CellShift), 0), bottom = Math.Min(pixels.Bottom - 1 - (y << CellShift), lastPixel);
            var row = _covered.AsSpan(y * _columns + left, right - left);
            if (bottom - top == lastPixel)
            {
                row.Fill(AllRows);
                continue;
            }
            var rows = GetRows(top, bottom);
            foreach (ref var covered in row)
            {
                covered |= rows;
            }
        }
    }

    private void AddRowOfBlocks(int index, Rect32 pixels, int y, int left, int right)
    {
        const int lastPixel = (1 << BlockShift) - 1;
        int top = Math.Max(pixels.Top - (y << BlockShift), 0), bottom = Math.Min(pixels.Bottom - 1 - (y << BlockShift), lastPixel);
        for (var x = left; x <= right; x++)
        {
            if (IsCovered(x, y))
            {
                continue;
            }
            int first = Math.Max(pixels.Left - (x << BlockShift), 0), last = Math.Min(pixels.Right - 1 - (x << BlockShift), lastPixel);
            var list = CellCount + y * _blockColumns + x;
            _items.Add(new(list, new((uint)index + 1, (uint)first | ((uint)top << 8) | ((uint)last << 16) | ((uint)bottom << 24))));
            _counts[list]++;
        }
    }

    // The bits of some rows of a cell.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ushort GetRows(int first, int last) => (ushort)((2 << last) - (1 << first));

    private bool IsCovered(int blockColumn, int blockRow)
    {
        for (var y = 0; y < CellsPerBlock; y++)
        {
            if (_covered.AsSpan((blockRow * CellsPerBlock + y) * _columns + blockColumn * CellsPerBlock, CellsPerBlock).ContainsAnyExcept(AllRows))
            {
                return false;
            }
        }
        return true;
    }

    // The first pixel of a shape with straight sides between two heights, and the one after the last. The first is not less than the second if there is none.
    private static (int Left, int Right) GetColumns(ReadOnlySpan<Vector2> corners, float top, float bottom, Rect32 pixels)
    {
        var (left, right) = (float.PositiveInfinity, float.NegativeInfinity);
        var from = corners[^1];
        foreach (var to in corners)
        {
            var (upper, lower) = from.Y < to.Y ? (from, to) : (to, from);
            if (upper.Y <= bottom && lower.Y >= top)
            {
                var slope = lower.Y > upper.Y ? (lower.X - upper.X) / (lower.Y - upper.Y) : 0;
                var first = upper.Y < top ? upper.X + (top - upper.Y) * slope : upper.X;
                var last = lower.Y > bottom ? upper.X + (bottom - upper.Y) * slope : lower.X;
                left = Math.Min(left, Math.Min(first, last));
                right = Math.Max(right, Math.Max(first, last));
            }
            from = to;
        }

        // Half a pixel is more than what the numbers lose here.
        return left > right ? (0, 0) : (Math.Max((int)MathF.Floor(left - 0.5f), pixels.Left), Math.Min((int)MathF.Ceiling(right + 0.5f), pixels.Right));
    }

    private readonly struct Item(int list, GpuCellEntry entry)
    {
        public readonly int List = list;
        public readonly GpuCellEntry Entry = entry;
    }
}
