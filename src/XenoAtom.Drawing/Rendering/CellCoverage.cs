// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing;

/// <summary>Computes how much of each pixel of a tile is covered, for the CPU renderer.</summary>
/// <remarks>
/// <para>
/// The result is the one of <see cref="TileCoverage"/>, which explains the rules, but as <see cref="float"/> and column by column: the pixel
/// (x, y) is at the index x * 16 + y. An edge changes the winding number of everything at its right, so the pixels add up from the left to
/// the right. In this order, a vector has pixels that are below each other, and nothing in it has to change its place.
/// </para>
/// <para>
/// Only the pixels in the box of a tile matter. Some rows above and below it are written too, because a vector has four.
/// </para>
/// </remarks>
internal static class CellCoverage
{
    private const int TileSize = TileBuilder.TileSize;
    private const int UnitShift = 11;

    // Two columns more take what an edge at the right side of the tile adds behind it.
    private const int DifferenceCount = (TileSize + 2) * TileSize;

    private const float PixelsPerUnit = 1f / TileBuilder.UnitsPerPixel;

    // More windings than these do not fit into the bytes of the samples.
    private const int MaxWindingOfSamples = sbyte.MaxValue;

    /// <summary>Computes the coverage of a tile.</summary>
    /// <param name="tile">The tile.</param>
    /// <param name="edges">The edges of its shape.</param>
    /// <param name="firstEdge">The number that <see cref="PathTile.FirstEdge"/> has for the first one of them.</param>
    /// <param name="fillRule">What is inside.</param>
    /// <param name="coverage">Gets the coverage of the 256 pixels, column by column, as far as they are in the box of the tile.</param>
    public static void Compute(in PathTile tile, ReadOnlySpan<TileEdge> edges, int firstEdge, FillRule fillRule, Span<float> coverage)
    {
        Debug.Assert(coverage.Length >= TileSize * TileSize);
        firstEdge = tile.FirstEdge - firstEdge;
        if ((tile.Flags & TileFlags.HasCoverage) != 0)
        {
            Convert(MemoryMarshal.AsBytes(edges.Slice(firstEdge, TileCoverage.EdgesPerTile)), coverage);
        }
        else
        {
            Compute(tile, edges.Slice(firstEdge, tile.EdgeCount), fillRule, coverage);
        }
    }

    /// <summary>Computes the coverage of a rectangle whose sides are horizontal and vertical.</summary>
    /// <param name="rect">The rectangle, in pixels. Each side can be outside of the cell.</param>
    /// <param name="left">The first column of pixels of the cell.</param>
    /// <param name="top">Its first row.</param>
    /// <param name="box">The pixels that are needed.</param>
    /// <param name="coverage">Gets the coverage, column by column, of these pixels, and of all others in their columns.</param>
    [SkipLocalsInit]
    public static void Compute(RectF64 rect, int left, int top, TileBox box, Span<float> coverage)
    {
        // How much of each row it covers is the same in all columns.
        Span<float> rows = stackalloc float[TileSize];
        for (var row = 0; row < rows.Length; row++)
        {
            rows[row] = GetOverlap(rect.Top - top, rect.Bottom - top, row);
        }
        ref var result = ref MemoryMarshal.GetReference(coverage[..(TileSize * TileSize)]);
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            var share = Vector128.Create(GetOverlap(rect.Left - left, rect.Right - left, column));
            for (var row = 0; row < TileSize; row += 4)
            {
                (Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(rows), (nuint)row) * share).StoreUnsafe(ref result, (nuint)(column * TileSize + row));
            }
        }

        static float GetOverlap(double start, double end, int pixel) => (float)Math.Max(Math.Min(end, pixel + 1) - Math.Max(start, pixel), 0);
    }

    [SkipLocalsInit]
    private static void Compute(in PathTile tile, ReadOnlySpan<TileEdge> edges, FillRule fillRule, Span<float> coverage)
    {
        var box = tile.Box;
        Unsafe.SkipInit(out Differences differences);
        ref var difference = ref Unsafe.As<Differences, float>(ref differences);

        // Whole columns, because a vector can begin above the box.
        var firstDifference = box.Left * TileSize;
        MemoryMarshal.CreateSpan(ref Unsafe.Add(ref difference, firstDifference), DifferenceCount - firstDifference).Clear();
        if ((tile.Flags & TileFlags.MayOverlap) == 0)
        {
            foreach (ref readonly var edge in edges)
            {
                AddEdge(edge, ref difference);
            }
            AddUp(ref difference, tile.Winding, fillRule, box, coverage);
            return;
        }

        var overlaps = default(Overlaps);
        var rows = 0u;
        foreach (ref readonly var edge in edges)
        {
            AddEdge(edge, ref difference);
            rows |= overlaps.Add(edge);
        }
        if (rows == 0)
        {
            AddUp(ref difference, tile.Winding, fillRule, box, coverage);
            return;
        }

        // The areas themselves are needed to decide which pixels take their samples.
        AddUpAreas(ref difference, tile.Winding, box);
        ApplyRule(ref difference, fillRule, box, coverage);
        for (; rows != 0; rows &= rows - 1)
        {
            var row = BitOperations.TrailingZeroCount(rows);
            ApplySamples(tile, edges, row, overlaps.GetPixels(row), fillRule, ref difference, coverage);
        }
    }

    // The bytes of a tile that has them in place of its edges are row by row.
    private static void Convert(ReadOnlySpan<byte> bytes, Span<float> coverage)
    {
        for (var x = 0; x < TileSize; x++)
        {
            var column = coverage.Slice(x * TileSize, TileSize);
            for (var y = 0; y < column.Length; y++)
            {
                column[y] = bytes[y * TileSize + x] * (1f / byte.MaxValue);
            }
        }
    }

    // For each pixel, the area at the right of the edge that it has more than its left neighbor, with the sign of the direction.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddEdge(in TileEdge edge, ref float difference)
    {
        // From the top to the bottom, without a branch that nobody can guess.
        var bits = Unsafe.As<TileEdge, ulong>(ref Unsafe.AsRef(in edge));
        uint start = (uint)bits, end = (uint)(bits >> 32);
        var isUp = end >> 16 < start >> 16;
        var (upper, lower) = (isUp ? end : start, isUp ? start : end);
        int top = (int)(upper >> 16), bottom = (int)(lower >> 16);
        if (top == bottom)
        {
            return; // It covers nothing
        }

        var sign = isUp ? -PixelsPerUnit : PixelsPerUnit;
        int row = top >> UnitShift, lastRow = (bottom - 1) >> UnitShift;
        int upperX = (int)(upper & 0xFFFF), lowerX = (int)(lower & 0xFFFF);
        if (upperX == lowerX)
        {
            // All edges that close a tile at its left are here.
            var share = 1 - (upperX & (TileBuilder.UnitsPerPixel - 1)) * PixelsPerUnit;
            ref var column = ref Unsafe.Add(ref difference, (nint)(upperX >> UnitShift) * TileSize);
            for (; row <= lastRow; row++)
            {
                var height = (Math.Min(bottom, (row + 1) << UnitShift) - Math.Max(top, row << UnitShift)) * sign;
                Unsafe.Add(ref column, row) += height * share;
                Unsafe.Add(ref column, row + TileSize) += height - height * share;
            }
            return;
        }

        float x = upperX * PixelsPerUnit, firstX = x, lastX = lowerX * PixelsPerUnit;
        var slope = (lowerX - upperX) * PixelsPerUnit / (bottom - top);
        while (true)
        {
            // The part in this row of pixels.
            var isLast = row == lastRow;
            var lowerY = isLast ? bottom : (row + 1) << UnitShift;
            var next = isLast ? lastX : firstX + (lowerY - top) * slope;
            var height = (lowerY - Math.Max(top, row << UnitShift)) * sign;
            float left = Math.Min(x, next), right = Math.Max(x, next);
            var first = (int)left;
            ref var pixel = ref Unsafe.Add(ref difference, (nint)first * TileSize + row);
            if (right <= first + 1)
            {
                var area = height * (first + 1 - 0.5f * (left + right));
                pixel += area;
                Unsafe.Add(ref pixel, TileSize) += height - area;
            }
            else
            {
                AddFlatPart(ref pixel, left - first, right - first, height);
            }
            if (isLast)
            {
                return;
            }
            (x, row) = (next, row + 1);
        }
    }

    // The part of an edge that goes through several pixels of a row. The coordinates count from the left side of the first one.
    private static void AddFlatPart(ref float pixel, float left, float right, float height)
    {
        // Between its ends, the area grows by the same number from each pixel to the next one.
        var perPixel = height / (right - left);
        var last = 0f;
        var area = 0.5f * (1 - left) * (1 - left) * perPixel;
        for (var end = 1; ; end++)
        {
            pixel += area - last;
            pixel = ref Unsafe.Add(ref pixel, TileSize);
            last = area;
            if (end >= right)
            {
                pixel += height - last;
                return;
            }

            // The pixel from here to the next side: what is at the right of the line in it.
            area = end + 1 < right ? (end + 0.5f - left) * perPixel : height - 0.5f * (right - end) * (right - end) * perPixel;
        }
    }

    // The sum from the left to the right, and what is inside for it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddUp(ref float difference, int winding, FillRule fillRule, TileBox box, Span<float> coverage)
    {
        ref var result = ref MemoryMarshal.GetReference(coverage);
        nuint first = (nuint)(box.Left * TileSize), end = (nuint)((box.LastColumn + 1) * TileSize);
        var isEvenOdd = fillRule == FillRule.EvenOdd;
        for (var row = (nuint)(box.Top & ~3); row <= (nuint)box.LastRow; row += 4)
        {
            var area = Vector128.Create((float)winding);
            if (isEvenOdd)
            {
                for (var i = first; i < end; i += TileSize)
                {
                    area += Vector128.LoadUnsafe(ref difference, i + row);
                    GetInsideEvenOdd(area).StoreUnsafe(ref result, i + row);
                }
            }
            else
            {
                for (var i = first; i < end; i += TileSize)
                {
                    area += Vector128.LoadUnsafe(ref difference, i + row);
                    GetInsideNonZero(area).StoreUnsafe(ref result, i + row);
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddUpAreas(ref float difference, int winding, TileBox box)
    {
        nuint first = (nuint)(box.Left * TileSize), end = (nuint)((box.LastColumn + 1) * TileSize);
        for (var row = (nuint)(box.Top & ~3); row <= (nuint)box.LastRow; row += 4)
        {
            var area = Vector128.Create((float)winding);
            for (var i = first; i < end; i += TileSize)
            {
                area += Vector128.LoadUnsafe(ref difference, i + row);
                area.StoreUnsafe(ref difference, i + row);
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ApplyRule(ref float area, FillRule fillRule, TileBox box, Span<float> coverage)
    {
        ref var result = ref MemoryMarshal.GetReference(coverage);
        nuint first = (nuint)(box.Left * TileSize), end = (nuint)((box.LastColumn + 1) * TileSize);
        var isEvenOdd = fillRule == FillRule.EvenOdd;
        for (var i = first; i < end; i += 4)
        {
            var value = Vector128.LoadUnsafe(ref area, i);
            (isEvenOdd ? GetInsideEvenOdd(value) : GetInsideNonZero(value)).StoreUnsafe(ref result, i);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetInsideNonZero(Vector128<float> area) => Vector128.MinNative(Vector128.Abs(area), Vector128<float>.One);

    // The distance to the nearest even number.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetInsideEvenOdd(Vector128<float> area)
        => Vector128.Abs(area - Vector128.Round(area * 0.5f) * 2);

    // The pixels of a row in which contours may overlap: their samples decide, if there are more than two winding numbers.
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ApplySamples(in PathTile tile, ReadOnlySpan<TileEdge> edges, int row, uint pixels, FillRule fillRule, ref float area, Span<float> coverage)
    {
        if (Math.Abs((int)tile.Winding) + edges.Length > MaxWindingOfSamples)
        {
            ApplyManySamples(tile, edges, row, pixels, fillRule, ref area, coverage);
            return;
        }

        // A byte for each sample, and the samples of a pixel together.
        const int sampleCount = TileCoverage.SampleCount;
        Span<sbyte> differences = stackalloc sbyte[(TileSize + 1) * sampleCount];
        differences.Clear();
        foreach (ref readonly var edge in edges)
        {
            AddSamples(edge, row, ref MemoryMarshal.GetReference(differences));
        }

        var windings = Vector128.Create((sbyte)tile.Winding);
        var mask = Vector128.Create(fillRule == FillRule.EvenOdd ? (sbyte)1 : (sbyte)-1);
        ref var difference = ref MemoryMarshal.GetReference(differences);
        var last = 31 - BitOperations.LeadingZeroCount(pixels);
        for (var x = 0; x <= last; x++)
        {
            windings += Vector128.LoadUnsafe(ref difference, (nuint)(x * sampleCount));
            if ((pixels >> x & 1) != 0)
            {
                var index = x * TileSize + row;
                var (min, max) = GetRange(windings);
                if (TileCoverage.NeedsSamples(Unsafe.Add(ref area, index), min, max) && MayOverlap(edges, x, row))
                {
                    var outside = Vector128.Equals(windings & mask, Vector128<sbyte>.Zero).ExtractMostSignificantBits();
                    coverage[index] = (sampleCount - BitOperations.PopCount(outside)) * (1f / sampleCount);
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (int Min, int Max) GetRange(Vector128<sbyte> values)
    {
        var (min, max) = (values, values);
        var swapped = Vector128.Shuffle(values.AsUInt64(), Vector128.Create(1UL, 0)).AsSByte();
        (min, max) = (Vector128.Min(min, swapped), Vector128.Max(max, swapped));
        (min, max) = (Vector128.Min(min, (min.AsUInt64() >>> 32).AsSByte()), Vector128.Max(max, (max.AsUInt64() >>> 32).AsSByte()));
        (min, max) = (Vector128.Min(min, (min.AsUInt32() >>> 16).AsSByte()), Vector128.Max(max, (max.AsUInt32() >>> 16).AsSByte()));
        (min, max) = (Vector128.Min(min, (min.AsUInt16() >>> 8).AsSByte()), Vector128.Max(max, (max.AsUInt16() >>> 8).AsSByte()));
        return (min[0], max[0]);
    }

    // Everything as in TileCoverage, so that both decide the same for a sample that is on an edge.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddSamples(in TileEdge edge, int row, ref sbyte difference)
    {
        if (TryGetSamples(edge, row, out var line, out var first, out var end, out var sign))
        {
            for (var i = first; i < end; i++)
            {
                Unsafe.Add(ref difference, GetColumnOfSample(line, i) * TileCoverage.SampleCount + (i & (TileCoverage.SampleCount - 1))) += (sbyte)sign;
            }
        }
    }

    // The same with numbers of any size. It is only for paths that go around the same place more than a hundred times.
    private static void ApplyManySamples(in PathTile tile, ReadOnlySpan<TileEdge> edges, int row, uint pixels, FillRule fillRule, ref float area, Span<float> coverage)
    {
        Span<int> differences = stackalloc int[(TileSize + 1) * TileCoverage.SampleCount];
        differences.Clear();
        foreach (ref readonly var edge in edges)
        {
            if (TryGetSamples(edge, row, out var line, out var first, out var end, out var sign))
            {
                for (var i = first; i < end; i++)
                {
                    differences[GetColumnOfSample(line, i) * TileCoverage.SampleCount + (i & (TileCoverage.SampleCount - 1))] += sign;
                }
            }
        }

        Span<int> windings = stackalloc int[TileCoverage.SampleCount];
        windings.Fill(tile.Winding);
        for (var x = 0; x < TileSize; x++)
        {
            var (min, max, count) = (int.MaxValue, int.MinValue, 0);
            for (var i = 0; i < windings.Length; i++)
            {
                var winding = windings[i] += differences[x * TileCoverage.SampleCount + i];
                (min, max) = (Math.Min(min, winding), Math.Max(max, winding));
                count += (fillRule == FillRule.EvenOdd ? winding & 1 : winding) != 0 ? 1 : 0;
            }
            var index = x * TileSize + row;
            if ((pixels >> x & 1) != 0 && TileCoverage.NeedsSamples(Unsafe.Add(ref area, index), min, max) && MayOverlap(edges, x, row))
            {
                coverage[index] = count * (1f / TileCoverage.SampleCount);
            }
        }
    }

    // Whether more than one edge goes through the inside of a pixel, or more than two that follow each other. The search for these pixels finds
    // some more, where the GPU takes the area. This is the exact answer, with the numbers of TileCoverage, for the few where it matters.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool MayOverlap(ReadOnlySpan<TileEdge> edges, int column, int row)
    {
        var count = 0;
        var last = default(TileEdge);
        foreach (var edge in edges)
        {
            if (IsInPixel(edge, column, row))
            {
                if (count > 1 || (count == 1 && (edge.X0 != last.X1 || edge.Y0 != last.Y1)))
                {
                    return true;
                }
                count++;
                last = edge;
            }
        }
        return false;
    }

    private static bool IsInPixel(in TileEdge edge, int column, int row)
    {
        float x0 = edge.X0 * PixelsPerUnit, y0 = edge.Y0 * PixelsPerUnit, x1 = edge.X1 * PixelsPerUnit, y1 = edge.Y1 * PixelsPerUnit;
        if (y0 == y1)
        {
            return y0 > row && y0 < row + 1 && column >= (int)Math.Min(x0, x1) && column < Math.Max(x0, x1);
        }
        if (y0 > y1)
        {
            (x0, y0, x1, y1) = (x1, y1, x0, y0);
        }
        if (y0 >= row + 1 || y1 <= row)
        {
            return false;
        }
        var slope = (x1 - x0) / (y1 - y0);
        float xTop = y0 >= row ? x0 : x0 + (row - y0) * slope, xBottom = y1 <= row + 1 ? x1 : x0 + (row + 1 - y0) * slope;
        float left = Math.Clamp(Math.Min(xTop, xBottom), 0, TileSize), right = Math.Clamp(Math.Max(xTop, xBottom), 0, TileSize);
        return column >= (int)left && (column < right || (left == right && left > column && left < column + 1));
    }

    private const int SampleUnits = TileBuilder.UnitsPerPixel / TileCoverage.SampleCount;

    // The rows of samples between the ends of an edge, as far as they are in a row of pixels. An edge has its upper end, and not its lower one.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryGetSamples(in TileEdge edge, int row, out SampledLine line, out int first, out int end, out int sign)
    {
        const int half = SampleUnits / 2;
        int x0 = edge.X0, y0 = edge.Y0, x1 = edge.X1, y1 = edge.Y1;
        sign = 1;
        if (y0 > y1)
        {
            (x0, y0, x1, y1, sign) = (x1, y1, x0, y0, -1);
        }
        first = Math.Max((y0 - half + SampleUnits - 1) / SampleUnits, row * TileCoverage.SampleCount);
        end = Math.Min((y1 - half + SampleUnits - 1) / SampleUnits, (row + 1) * TileCoverage.SampleCount);
        line = default;
        if (first >= end)
        {
            return false;
        }
        line = new(x0, y0, (float)(x1 - x0) / (y1 - y0));
        return true;
    }

    // The first pixel in a row whose sample is at the right of an edge.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetColumnOfSample(in SampledLine line, int row) => (int)MathF.Ceiling(Math.Clamp(GetDistanceOfSample(line, row), 0, TileSize));

    // How far an edge is at the right of the sample that the first pixel has in a row of samples.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static float GetDistanceOfSample(in SampledLine line, int row)
    {
        const int half = SampleUnits / 2;
        var x = line.X + (row * SampleUnits + half - line.Y) * line.Slope;
        var sampleX = Unsafe.Add(ref MemoryMarshal.GetReference(TileCoverage.SampleColumns), row & (TileCoverage.SampleCount - 1)) * SampleUnits + half;
        return (x - sampleX) * PixelsPerUnit;
    }

    internal readonly struct SampledLine(int x, int y, float slope)
    {
        public readonly int X = x;
        public readonly int Y = y;
        public readonly float Slope = slope;
    }

    [InlineArray(DifferenceCount)]
    private struct Differences
    {
        private float _first;
    }

    /// <summary>
    /// Finds the pixels in which contours may overlap, and a few more. One edge divides a pixel into two parts, and so do two that follow each
    /// other. All others can overlap.
    /// </summary>
    private struct Overlaps
    {
        private Rows _rows;

        /// <summary>Gets a bit for each pixel of a row that needs its samples.</summary>
        public readonly uint GetPixels(int row) => _rows[row].Overlapping;

        /// <summary>Adds an edge.</summary>
        /// <returns>A bit for each row in which something may overlap.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint Add(in TileEdge edge)
        {
            int x0 = edge.X0, y0 = edge.Y0, x1 = edge.X1, y1 = edge.Y1;
            var (top, bottom) = (Math.Min(y0, y1), Math.Max(y0, y1));
            uint start = (uint)x0 | ((uint)y0 << 16), end = (uint)x1 | ((uint)y1 << 16);
            int row = top >> UnitShift, lastRow = Math.Max((bottom - 1) >> UnitShift, row);
            var (left, right) = (Math.Min(x0, x1), Math.Max(x0, x1));
            if (row >= TileSize || (top == bottom && (top & (TileBuilder.UnitsPerPixel - 1)) == 0))
            {
                return 0; // Along the side of a pixel
            }
            if (row == lastRow || left == right)
            {
                var pixels = GetPixels(left, right);
                var result = 0u;
                for (; pixels != 0 && row <= lastRow; row++)
                {
                    result |= _rows[row].Add(pixels, start, end) << row;
                }
                return result;
            }

            // The places where it goes from one row to the next, rounded away from it: a pixel too much only takes longer.
            var isToRight = (x1 > x0) == (y1 > y0);
            var slope = (float)(right - left) / (bottom - top);
            var last = isToRight ? left : right;
            var overlapping = 0u;
            for (; row <= lastRow; row++)
            {
                var next = isToRight ? right : left;
                if (row != lastRow)
                {
                    var move = (((row + 1) << UnitShift) - top) * slope;
                    next = isToRight ? left + (int)move : right - (int)move;
                }
                overlapping |= _rows[row].Add(GetPixels(Math.Min(last, next) - 1, Math.Max(last, next) + 1), start, end) << row;
                last = next;
            }
            return overlapping;
        }

        // A bit for each pixel that has something between two places. A line along the side of a pixel is in none.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint GetPixels(int left, int right)
        {
            left = Math.Max(left, 0);
            var first = left >> UnitShift;
            var last = left == right && (left & (TileBuilder.UnitsPerPixel - 1)) != 0 ? first : (right - 1) >> UnitShift;
            return last < first ? 0 : ((2u << last) - (1u << first)) & 0xFFFF;
        }

        [InlineArray(TileSize)]
        private struct Rows
        {
            private Row _first;
        }

        private struct Row
        {
            // The pixels with one edge, with two, and with the last edge, which ended at this point.
            private ushort _once;
            private ushort _twice;
            private ushort _last;
            private uint _end;

            public ushort Overlapping;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public uint Add(uint pixels, uint start, uint end)
            {
                var followed = _end == start ? (uint)_last : 0;
                Overlapping |= (ushort)(pixels & (_twice | (_once & ~followed)));
                _twice |= (ushort)(pixels & _once);
                _once |= (ushort)pixels;
                (_last, _end) = ((ushort)pixels, end);
                return Overlapping != 0 ? 1u : 0;
            }
        }
    }
}
