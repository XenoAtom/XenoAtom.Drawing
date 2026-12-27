// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing;

/// <summary>Finds the samples that a shape covers in a cell of a seamless layer: a bit for each of the 16 of a pixel, column by column.</summary>
/// <remarks>
/// <para>
/// The samples are the ones of <see cref="TileCoverage"/>, and the rules those of <c>SampledShape.glsl</c>. A shape gives its color to the samples that
/// it covers, so where two shapes share an edge, nothing of what is below them is left.
/// </para>
/// <para>
/// The edges of two shapes can be rounded differently, by one step of their tiles. So what is visible of each is larger by a small part of a pixel,
/// which is two steps, and no sample is lost between them. What a clip hides is smaller.
/// </para>
/// </remarks>
internal static class CellSamples
{
    /// <summary>All samples of a pixel.</summary>
    public const ushort All = ushort.MaxValue;

    /// <summary>The number of masks of a cell.</summary>
    public const int PixelCount = TileSize * TileSize;

    private const int TileSize = TileBuilder.TileSize;
    private const int SampleCount = TileCoverage.SampleCount;
    private const float Margin = 1f / 1024;

    /// <summary>Finds the samples that are inside of a tile that has edges.</summary>
    /// <param name="tile">The tile.</param>
    /// <param name="edges">Its edges.</param>
    /// <param name="fillRule">What is inside.</param>
    /// <param name="isSmaller">Whether the shape gets smaller by the small part of a pixel, and not larger.</param>
    /// <param name="masks">Gets the samples of all pixels.</param>
    /// <param name="widen">Whether to widen (or shrink) edges by <see cref="Margin"/>; false evaluates exact canonical edges with zero margin for cut plane pieces.</param>
    [SkipLocalsInit]
    public static void GetMasks(in PathTile tile, ReadOnlySpan<TileEdge> edges, FillRule fillRule, bool isSmaller, Span<ushort> masks, bool widen = true)
    {
        // How much an edge that is moved to the left changes the winding number of each sample: as in CellCoverage, the ones at its right. An edge that is
        // moved to the right nearly always changes the same ones. Where it does not, the second list has the difference.
        Span<short> sums = stackalloc short[TileSize * RowLength], differences = stackalloc short[TileSize * RowLength];
        ref var firstSum = ref MemoryMarshal.GetReference(sums);
        ref var firstDifference = ref MemoryMarshal.GetReference(differences);
        var box = tile.Box;
        sums[(box.Top * RowLength)..((box.LastRow + 1) * RowLength)].Clear();
        var differentRows = 0u;
        if (widen)
        {
            foreach (ref readonly var edge in edges)
            {
                differentRows = AddEdge(edge, box, ref firstSum, ref firstDifference, differentRows);
            }
        }
        else
        {
            foreach (ref readonly var edge in edges)
            {
                AddExactEdge(edge, box, ref firstSum);
            }
        }

        // What is inside of one of the two is inside of the larger shape, and what is inside of both is inside of the smaller one.
        var bits = Vector128.Create(fillRule == FillRule.EvenOdd ? (short)1 : (short)-1);
        masks = masks[..PixelCount];
        masks.Clear();
        ref var firstMask = ref MemoryMarshal.GetReference(masks);
        for (var row = box.Top; row <= box.LastRow; row++)
        {
            // 16 bits are enough: a sum that is too large is never 0, and odd or even as before.
            Vector128<short> left0 = Vector128.Create(tile.Winding), left1 = left0;
            ref var sum = ref Unsafe.Add(ref firstSum, row * RowLength);
            if ((differentRows >> row & 1) == 0)
            {
                for (var column = 0; column <= box.LastColumn; column++)
                {
                    var i = (nuint)(column * SampleCount);
                    left0 += Vector128.LoadUnsafe(ref sum, i);
                    left1 += Vector128.LoadUnsafe(ref sum, i + 8);
                    if (column >= box.Left)
                    {
                        Unsafe.Add(ref firstMask, column * TileSize + row) = (ushort)GetMask(left0 & bits, left1 & bits);
                    }
                }
                continue;
            }

            Vector128<short> right0 = left0, right1 = left0;
            ref var difference = ref Unsafe.Add(ref firstDifference, row * RowLength);
            for (var column = 0; column <= box.LastColumn; column++)
            {
                var i = (nuint)(column * SampleCount);
                Vector128<short> change0 = Vector128.LoadUnsafe(ref sum, i), change1 = Vector128.LoadUnsafe(ref sum, i + 8);
                left0 += change0;
                left1 += change1;
                right0 += change0 + Vector128.LoadUnsafe(ref difference, i);
                right1 += change1 + Vector128.LoadUnsafe(ref difference, i + 8);
                if (column >= box.Left)
                {
                    uint ofLeft = GetMask(left0 & bits, left1 & bits), ofRight = GetMask(right0 & bits, right1 & bits);
                    Unsafe.Add(ref firstMask, column * TileSize + row) = (ushort)(isSmaller ? ofLeft & ofRight : ofLeft | ofRight);
                }
            }
        }
    }

    private const int RowLength = SampledEdge.RowLength;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint GetMask(Vector128<short> first, Vector128<short> second)
        => ~Vector128.NarrowWithSaturation(Vector128.Equals(first, Vector128<short>.Zero), Vector128.Equals(second, Vector128<short>.Zero)).ExtractMostSignificantBits();

    // Returns the rows in which the second list has something.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint AddEdge(in TileEdge edge, TileBox box, ref short sums, ref short differences, uint differentRows)
    {
        if (!SampledEdge.TryCreate(edge, box.Top, box.LastRow + 1, out var sampled, out var first, out var end, out var sign))
        {
            return differentRows;
        }
        var margin = Vector128.Create(Margin * (1 + Math.Abs(sampled.Slope)));
        for (var i = first & ~3; i < end; i += 4)
        {
            var distances = sampled.GetDistances(i);
            Vector128<int> left = SampledEdge.GetFirstPixels(distances - margin), right = SampledEdge.GetFirstPixels(distances + margin);
            var row = i / SampleCount;
            var place = row * RowLength + (i & (SampleCount - 1));
            if (i >= first && i + 4 <= end)
            {
                SampledEdge.AddFour(ref Unsafe.Add(ref sums, place), left, (short)sign);
            }
            else
            {
                SampledEdge.AddSome(ref Unsafe.Add(ref sums, place), left, (short)sign, first - i, end - i);
            }
            if (left == right)
            {
                continue;
            }
            if ((differentRows >> row & 1) == 0)
            {
                MemoryMarshal.CreateSpan(ref Unsafe.Add(ref differences, row * RowLength), RowLength).Clear();
                differentRows |= 1u << row;
            }
            ref var difference = ref Unsafe.Add(ref differences, place);
            SampledEdge.AddSome(ref difference, left, (short)-sign, first - i, end - i);
            SampledEdge.AddSome(ref difference, right, (short)sign, first - i, end - i);
        }
        return differentRows;
    }

    // Exact canonical y0 <= y1 integer cross-product edge evaluation with zero margin so adjacent cut plane pieces
    // partition all 16 samples cleanly and match ShapeSamples.glsl GetMaskOfExactEdges bit-for-bit on every quantized edge.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddExactEdge(in TileEdge edge, TileBox box, ref short sums)
    {
        int x0 = edge.X0, y0 = edge.Y0, x1 = edge.X1, y1 = edge.Y1;
        short sign = 1;
        if (y0 > y1)
        {
            (x0, y0, x1, y1, sign) = (x1, y1, x0, y0, -1);
        }

        const int sampleUnits = TileBuilder.UnitsPerPixel / SampleCount; // 128
        const int half = sampleUnits / 2; // 64
        var first = Math.Max((int)((uint)(y0 + half - 1) / sampleUnits), box.Top * SampleCount);
        var end = Math.Min((int)((uint)(y1 + half - 1) / sampleUnits), (box.LastRow + 1) * SampleCount);
        if (first >= end)
        {
            return;
        }

        // Exact sample X offsets within a pixel in 1/2048-pixel units, matching SampledEdge and ShapeSamples.glsl.
        ReadOnlySpan<int> places =
        [
            13 * sampleUnits + half, 4 * sampleUnits + half, 9 * sampleUnits + half, half,
            5 * sampleUnits + half, 14 * sampleUnits + half, 10 * sampleUnits + half, 3 * sampleUnits + half,
            7 * sampleUnits + half, 12 * sampleUnits + half, 1 * sampleUnits + half, 6 * sampleUnits + half,
            15 * sampleUnits + half, 11 * sampleUnits + half, 2 * sampleUnits + half, 8 * sampleUnits + half,
        ];

        long dx = x1 - x0;
        long dy = y1 - y0;
        long step = (long)TileBuilder.UnitsPerPixel * dy;
        long stepY = sampleUnits * dx;
        long baseX = (long)(first * sampleUnits + half - y0) * dx + x0 * dy;
        ref var placeRef = ref MemoryMarshal.GetReference(places);

        for (var r = first; r < end; r++)
        {
            var sample = r & (SampleCount - 1);
            var rhs = baseX - Unsafe.Add(ref placeRef, sample) * dy;
            baseX += stepY;
            var pixel = rhs <= 0 ? 0 : (int)Math.Min((long)TileSize, (rhs + step - 1) / step);
            Unsafe.Add(ref sums, (r >> 4) * RowLength + pixel * SampleCount + sample) += sign;
        }
    }

    /// <summary>Finds the samples that are inside of a rectangle whose sides are horizontal and vertical, which gets larger.</summary>
    /// <param name="rect">The rectangle, in pixels. Each side can be outside of the cell.</param>
    /// <param name="left">The first column of pixels of the cell.</param>
    /// <param name="top">Its first row.</param>
    /// <param name="masks">Gets the samples of all pixels.</param>
    [SkipLocalsInit]
    public static void GetMasks(RectF64 rect, int left, int top, Span<ushort> masks)
    {
        ReadOnlySpan<float> rowsOfSamples =
        [
            0.5f / 16, 1.5f / 16, 2.5f / 16, 3.5f / 16, 4.5f / 16, 5.5f / 16, 6.5f / 16, 7.5f / 16,
            8.5f / 16, 9.5f / 16, 10.5f / 16, 11.5f / 16, 12.5f / 16, 13.5f / 16, 14.5f / 16, 15.5f / 16,
        ];

        // Which samples are between two sides is the same in all rows, and in all columns.
        Span<ushort> rows = stackalloc ushort[TileSize];
        for (var row = 0; row < TileSize; row++)
        {
            rows[row] = GetMask(rect.Top - top - row, rect.Bottom - top - row, rowsOfSamples);
        }
        masks = masks[..PixelCount];
        for (var column = 0; column < TileSize; column++)
        {
            var mask = GetMask(rect.Left - left - column, rect.Right - left - column, PixelBox.SampleColumns);
            for (var row = 0; row < TileSize; row++)
            {
                masks[column * TileSize + row] = (ushort)(mask & rows[row]);
            }
        }

        static ushort GetMask(double start, double end, ReadOnlySpan<float> samples)
        {
            if (start <= 0 && end >= 1)
            {
                return All;
            }
            var mask = 0u;
            for (var i = 0; i < samples.Length; i++)
            {
                mask |= samples[i] >= start - Margin && samples[i] <= end + Margin ? 1u << i : 0;
            }
            return (ushort)mask;
        }
    }

    /// <summary>Finds the samples that are inside of a formula.</summary>
    /// <param name="shape">The formula, which must already be the larger one of <see cref="GetLarger"/>.</param>
    /// <param name="left">The first column of pixels of the cell.</param>
    /// <param name="top">Its first row.</param>
    /// <param name="box">The pixels that can have samples in it.</param>
    /// <param name="coverage">A place for 256 numbers.</param>
    /// <param name="masks">Gets the samples of all pixels.</param>
    public static void GetMasks(in CellShape shape, int left, int top, TileBox box, Span<float> coverage, Span<ushort> masks)
    {
        masks = masks[..PixelCount];
        masks.Clear();
        shape.Compute(left, top, box, coverage);
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top; row <= box.LastRow; row++)
            {
                var share = coverage[column * TileSize + row];
                if (share > 0)
                {
                    masks[column * TileSize + row] = share >= 1 ? All : (ushort)shape.GetMask(left, top, new PixelBox(column, row, 1, 1));
                }
            }
        }
    }

    /// <summary>Makes a formula larger by the small part of a pixel.</summary>
    /// <param name="shape">The formula.</param>
    public static GpuShape GetLarger(GpuShape shape)
    {
        var margin = new Vector2(Math.Abs(shape.Matrix.X) + Math.Abs(shape.Matrix.Z), Math.Abs(shape.Matrix.Y) + Math.Abs(shape.Matrix.W)) * Margin;
        shape.HalfSize += margin;
        shape.Inset += 2 * margin; // The inner one gets smaller
        shape.RadiusX = Vector4.ConditionalSelect(Vector4.GreaterThan(shape.RadiusX, Vector4.Zero), shape.RadiusX + new Vector4(margin.X), shape.RadiusX);
        shape.RadiusY = Vector4.ConditionalSelect(Vector4.GreaterThan(shape.RadiusY, Vector4.Zero), shape.RadiusY + new Vector4(margin.Y), shape.RadiusY);
        return shape;
    }

    /// <summary>Removes the samples that something else does not have.</summary>
    /// <param name="masks">The samples of all pixels.</param>
    /// <param name="others">The other ones.</param>
    /// <param name="isOut">Whether to remove the ones that the other has.</param>
    public static void Intersect(Span<ushort> masks, ReadOnlySpan<ushort> others, bool isOut = false)
    {
        ref var values = ref MemoryMarshal.GetReference(masks[..PixelCount]);
        ref var visible = ref MemoryMarshal.GetReference(others[..PixelCount]);
        var bits = isOut ? Vector128<ushort>.AllBitsSet : Vector128<ushort>.Zero;
        for (nuint i = 0; i < PixelCount; i += (nuint)Vector128<ushort>.Count)
        {
            (Vector128.LoadUnsafe(ref values, i) & (Vector128.LoadUnsafe(ref visible, i) ^ bits)).StoreUnsafe(ref values, i);
        }
    }
}
