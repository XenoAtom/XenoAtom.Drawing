// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Blends colors into a cell: 16 × 16 pixels of the target, on which the CPU renderer works at a time.</summary>
/// <remarks>
/// A cell has its pixels column by column, as <see cref="CellCoverage"/> explains. Each column has 16 numbers for red, then 16 for green,
/// 16 for blue and 16 for alpha. The colors are multiplied by their alpha, and the math is the one of the GPU with a target of floats. It never
/// multiplies and adds in one step, which rounds once and not twice: a CPU without this instruction would give another last bit.
/// </remarks>
internal static class TileBlendKernels
{
    /// <summary>The number of floats in a cell.</summary>
    public const int CellLength = TileSize * ColumnLength;

    private const int TileSize = TileBuilder.TileSize;
    private const int ColumnLength = 4 * TileSize;

    /// <summary>Gives all pixels one color.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="color">The color, multiplied by its alpha.</param>
    public static void Fill(Span<float> cell, Vector4 color)
    {
        ref var pixels = ref Get(cell);
        var values = color.AsVector128();
        Vector128<float> red = Vector128.Create(values[0]), green = Vector128.Create(values[1]), blue = Vector128.Create(values[2]), alpha = Vector128.Create(values[3]);
        for (nuint i = 0; i < CellLength; i += ColumnLength)
        {
            for (nuint row = 0; row < TileSize; row += 4)
            {
                red.StoreUnsafe(ref pixels, i + row);
                green.StoreUnsafe(ref pixels, i + row + TileSize);
                blue.StoreUnsafe(ref pixels, i + row + 2 * TileSize);
                alpha.StoreUnsafe(ref pixels, i + row + 3 * TileSize);
            }
        }
    }

    /// <summary>Gives some pixels one color.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="color">The color, multiplied by its alpha.</param>
    /// <param name="box">The pixels. Up to three rows above and below them get the color too.</param>
    public static void Fill(Span<float> cell, Vector4 color, TileBox box)
    {
        ref var pixels = ref Get(cell);
        var values = color.AsVector128();
        Vector128<float> red = Vector128.Create(values[0]), green = Vector128.Create(values[1]), blue = Vector128.Create(values[2]), alpha = Vector128.Create(values[3]);
        nuint firstRow = (nuint)(box.Top & ~3), lastRow = (nuint)box.LastRow, end = (nuint)(box.LastColumn + 1) * ColumnLength;
        for (var i = (nuint)box.Left * ColumnLength; i < end; i += ColumnLength)
        {
            for (var row = firstRow; row <= lastRow; row += 4)
            {
                red.StoreUnsafe(ref pixels, i + row);
                green.StoreUnsafe(ref pixels, i + row + TileSize);
                blue.StoreUnsafe(ref pixels, i + row + 2 * TileSize);
                alpha.StoreUnsafe(ref pixels, i + row + 3 * TileSize);
            }
        }
    }

    /// <summary>Draws one color over all pixels.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="color">The color, multiplied by its alpha.</param>
    /// <param name="isOpaque">Whether all pixels of the cell are opaque. Then they stay so, and their alpha is not touched.</param>
    public static void Blend(Span<float> cell, Vector4 color, bool isOpaque)
    {
        ref var pixels = ref Get(cell);
        var values = color.AsVector128();
        Vector128<float> red = Vector128.Create(values[0]), green = Vector128.Create(values[1]), blue = Vector128.Create(values[2]), alpha = Vector128.Create(values[3]);
        var rest = Vector128<float>.One - alpha;
        for (nuint i = 0; i < CellLength; i += ColumnLength)
        {
            for (nuint row = 0; row < TileSize; row += 4)
            {
                BlendVector(ref pixels, i + row, red, rest);
                BlendVector(ref pixels, i + row + TileSize, green, rest);
                BlendVector(ref pixels, i + row + 2 * TileSize, blue, rest);
                if (!isOpaque)
                {
                    BlendVector(ref pixels, i + row + 3 * TileSize, alpha, rest);
                }
            }
        }
    }

    /// <summary>Draws colors over all pixels.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="colors">A color for each pixel, multiplied by its alpha, with the layout of a cell.</param>
    /// <param name="isOpaque">Whether all pixels of the cell are opaque. Then they stay so, and their alpha is not touched.</param>
    public static void Blend(Span<float> cell, ReadOnlySpan<float> colors, bool isOpaque)
    {
        ref var pixels = ref Get(cell);
        ref var source = ref MemoryMarshal.GetReference(colors[..CellLength]);
        for (nuint i = 0; i < CellLength; i += ColumnLength)
        {
            for (var row = i; row < i + TileSize; row += 4)
            {
                var alpha = Vector128.LoadUnsafe(ref source, row + 3 * TileSize);
                var rest = Vector128<float>.One - alpha;
                BlendVector(ref pixels, row, Vector128.LoadUnsafe(ref source, row), rest);
                BlendVector(ref pixels, row + TileSize, Vector128.LoadUnsafe(ref source, row + TileSize), rest);
                BlendVector(ref pixels, row + 2 * TileSize, Vector128.LoadUnsafe(ref source, row + 2 * TileSize), rest);
                if (!isOpaque)
                {
                    BlendVector(ref pixels, row + 3 * TileSize, alpha, rest);
                }
            }
        }
    }

    /// <summary>Draws colors over the pixels that are covered.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="coverage">How much of each pixel is covered, column by column.</param>
    /// <param name="colors">A color for each pixel, multiplied by its alpha, with the layout of a cell.</param>
    /// <param name="box">
    /// The pixels that can be covered. The coverage and the colors of the others are not read, except up to three rows above and below them.
    /// </param>
    /// <param name="isOpaque">Whether all pixels of the cell are opaque. Then they stay so, and their alpha is not touched.</param>
    public static void Blend(Span<float> cell, ReadOnlySpan<float> coverage, ReadOnlySpan<float> colors, TileBox box, bool isOpaque)
    {
        ref var pixels = ref Get(cell);
        ref var shares = ref MemoryMarshal.GetReference(coverage);
        ref var source = ref MemoryMarshal.GetReference(colors[..CellLength]);
        nuint firstRow = (nuint)(box.Top & ~3), lastRow = (nuint)box.LastRow;
        for (var column = (nuint)box.Left; column <= (nuint)box.LastColumn; column++)
        {
            for (var row = firstRow; row <= lastRow; row += 4)
            {
                var i = column * ColumnLength + row;
                var share = Vector128.LoadUnsafe(ref shares, column * TileSize + row);
                var alpha = Vector128.LoadUnsafe(ref source, i + 3 * TileSize) * share;
                var rest = Vector128<float>.One - alpha;
                BlendVector(ref pixels, i, Vector128.LoadUnsafe(ref source, i) * share, rest);
                BlendVector(ref pixels, i + TileSize, Vector128.LoadUnsafe(ref source, i + TileSize) * share, rest);
                BlendVector(ref pixels, i + 2 * TileSize, Vector128.LoadUnsafe(ref source, i + 2 * TileSize) * share, rest);
                if (!isOpaque)
                {
                    BlendVector(ref pixels, i + 3 * TileSize, alpha, rest);
                }
            }
        }
    }

    /// <summary>Draws one color over the pixels that are covered.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="coverage">How much of each pixel is covered, column by column.</param>
    /// <param name="color">The color, multiplied by its alpha.</param>
    /// <param name="box">The pixels that can be covered. The coverage of the others is not read, except up to three rows above and below them.</param>
    /// <param name="isOpaque">Whether all pixels of the cell are opaque. Then they stay so, and their alpha is not touched.</param>
    public static void Blend(Span<float> cell, ReadOnlySpan<float> coverage, Vector4 color, TileBox box, bool isOpaque)
    {
        ref var pixels = ref Get(cell);
        ref var shares = ref MemoryMarshal.GetReference(coverage);
        var values = color.AsVector128();
        Vector128<float> red = Vector128.Create(values[0]), green = Vector128.Create(values[1]), blue = Vector128.Create(values[2]), alpha = Vector128.Create(values[3]);
        nuint firstRow = (nuint)(box.Top & ~3), lastRow = (nuint)box.LastRow;
        for (var column = (nuint)box.Left; column <= (nuint)box.LastColumn; column++)
        {
            for (var row = firstRow; row <= lastRow; row += 4)
            {
                var share = Vector128.LoadUnsafe(ref shares, column * TileSize + row);
                var rest = Vector128<float>.One - alpha * share;
                var i = column * ColumnLength + row;
                BlendVector(ref pixels, i, red * share, rest);
                BlendVector(ref pixels, i + TileSize, green * share, rest);
                BlendVector(ref pixels, i + 2 * TileSize, blue * share, rest);
                if (!isOpaque)
                {
                    BlendVector(ref pixels, i + 3 * TileSize, alpha * share, rest);
                }
            }
        }
    }

    /// <summary>Multiplies the coverage of pixels by another one.</summary>
    /// <param name="coverage">The coverage, column by column, which gets the product.</param>
    /// <param name="visible">The other one.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them change too.</param>
    public static void Multiply(Span<float> coverage, ReadOnlySpan<float> visible, TileBox box)
    {
        ref var values = ref MemoryMarshal.GetReference(coverage[..(TileSize * TileSize)]);
        ref var factors = ref MemoryMarshal.GetReference(visible[..(TileSize * TileSize)]);
        nuint firstRow = (nuint)(box.Top & ~3), lastRow = (nuint)box.LastRow;
        for (var column = (nuint)box.Left; column <= (nuint)box.LastColumn; column++)
        {
            for (var i = column * TileSize + firstRow; i <= column * TileSize + lastRow; i += 4)
            {
                (Vector128.LoadUnsafe(ref values, i) * Vector128.LoadUnsafe(ref factors, i)).StoreUnsafe(ref values, i);
            }
        }
    }

    /// <summary>Multiplies the coverage of pixels by another one, and finds the pixels that both cover only partly.</summary>
    /// <param name="coverage">The coverage, column by column, which gets the product.</param>
    /// <param name="visible">The other one.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them change too.</param>
    /// <param name="bothParts">For each column, gets a bit for each row in which both cover a part, beside the bits that it already has.</param>
    public static void Multiply(Span<float> coverage, ReadOnlySpan<float> visible, TileBox box, Span<ushort> bothParts)
    {
        // As PixelCoverage.IsPart
        Vector128<float> half = Vector128.Create(0.5f), limit = Vector128.Create(0.499f);
        ref var values = ref MemoryMarshal.GetReference(coverage[..(TileSize * TileSize)]);
        ref var factors = ref MemoryMarshal.GetReference(visible[..(TileSize * TileSize)]);
        int firstRow = box.Top & ~3, lastRow = box.LastRow;
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            var bits = 0u;
            for (var row = firstRow; row <= lastRow; row += 4)
            {
                var i = (nuint)(column * TileSize + row);
                Vector128<float> value = Vector128.LoadUnsafe(ref values, i), factor = Vector128.LoadUnsafe(ref factors, i);
                var areParts = Vector128.LessThan(Vector128.Abs(value - half), limit) & Vector128.LessThan(Vector128.Abs(factor - half), limit);
                bits |= areParts.ExtractMostSignificantBits() << row;
                (value * factor).StoreUnsafe(ref values, i);
            }
            bothParts[column] |= (ushort)bits;
        }
    }

    /// <summary>Gets the part of each pixel that is not covered.</summary>
    /// <param name="coverage">The coverage of the 256 pixels of a cell, which gets the rest.</param>
    public static void Invert(Span<float> coverage)
    {
        ref var values = ref MemoryMarshal.GetReference(coverage[..(TileSize * TileSize)]);
        for (nuint i = 0; i < TileSize * TileSize; i += 4)
        {
            (Vector128<float>.One - Vector128.LoadUnsafe(ref values, i)).StoreUnsafe(ref values, i);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void BlendVector(ref float pixels, nuint index, Vector128<float> color, Vector128<float> rest)
        => (Vector128.LoadUnsafe(ref pixels, index) * rest + color).StoreUnsafe(ref pixels, index);

    /// <summary>Writes pixels into a cell, each of which has its four numbers together.</summary>
    /// <param name="colors">The 256 colors, column by column.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them are written too.</param>
    /// <param name="cell">Gets the colors.</param>
    [MethodImpl(MethodImplOptions.NoInlining)] // The large method of a blur has no registers left for this loop.
    public static void WriteColumns(ReadOnlySpan<Vector4> colors, TileBox box, Span<float> cell) => WriteColors(colors, TileSize, 1, box, cell);

    /// <summary>The same with colors that are row by row.</summary>
    /// <param name="colors">The 256 colors.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them are written too.</param>
    /// <param name="cell">Gets the colors.</param>
    public static void WriteRows(ReadOnlySpan<Vector4> colors, TileBox box, Span<float> cell) => WriteColors(colors, 1, TileSize, box, cell);

    // The next column and the next row of the colors are so many colors further.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteColors(ReadOnlySpan<Vector4> colors, nuint toNextColumn, nuint toNextRow, TileBox box, Span<float> cell)
    {
        ref var pixels = ref MemoryMarshal.GetReference(cell[..CellLength]);
        ref var source = ref Unsafe.As<Vector4, uint>(ref MemoryMarshal.GetReference(colors[..(TileSize * TileSize)]));
        nuint firstRow = (nuint)(box.Top & ~3), lastRow = (nuint)box.LastRow;
        for (var column = (nuint)box.Left; column <= (nuint)box.LastColumn; column++)
        {
            for (var row = firstRow; row <= lastRow; row += 4)
            {
                var from = (column * toNextColumn + row * toNextRow) * 4;
                Vector128<uint> first = Vector128.LoadUnsafe(ref source, from), second = Vector128.LoadUnsafe(ref source, from + toNextRow * 4);
                Vector128<uint> third = Vector128.LoadUnsafe(ref source, from + toNextRow * 8), fourth = Vector128.LoadUnsafe(ref source, from + toNextRow * 12);
                Vector128<uint> odd = Vector128Helper.ZipLower(first, third), even = Vector128Helper.ZipLower(second, fourth);
                var i = column * ColumnLength + row;
                Vector128Helper.ZipLower(odd, even).AsSingle().StoreUnsafe(ref pixels, i);
                Vector128Helper.ZipUpper(odd, even).AsSingle().StoreUnsafe(ref pixels, i + TileSize);
                (odd, even) = (Vector128Helper.ZipUpper(first, third), Vector128Helper.ZipUpper(second, fourth));
                Vector128Helper.ZipLower(odd, even).AsSingle().StoreUnsafe(ref pixels, i + 2 * TileSize);
                Vector128Helper.ZipUpper(odd, even).AsSingle().StoreUnsafe(ref pixels, i + 3 * TileSize);
            }
        }
    }

    /// <summary>Gets a row of pixels, each with its four numbers together.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="firstRow">The first of four rows, a multiple of 4.</param>
    /// <param name="colors">Gets the pixels of the four rows, 64 colors.</param>
    public static void ReadRows(ReadOnlySpan<float> cell, int firstRow, Span<Vector4> colors)
    {
        ref var pixels = ref MemoryMarshal.GetReference(cell);
        ref var result = ref Unsafe.As<Vector4, float>(ref MemoryMarshal.GetReference(colors));
        for (nuint column = 0; column < TileSize; column++)
        {
            ReadColumn(ref pixels, column * ColumnLength + (nuint)firstRow, ref result, column * 4, ColumnLength);
        }
    }

    /// <summary>Gets the pixels of a cell in blocks of 4 × 4, without their alpha. A block with one color gives it only once.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="colors">
    /// Gets the colors, with anything as alpha. First come the four blocks at the top, from left to right. A block has its rows one after the
    /// other. There must be space for all 256.
    /// </param>
    /// <param name="flatBlocks">Gets a bit for each block with one color, the lowest one for the first block.</param>
    /// <returns>The number of colors.</returns>
    public static int ReadBlocks(ReadOnlySpan<float> cell, Span<Vector4> colors, out uint flatBlocks)
    {
        ref var pixels = ref MemoryMarshal.GetReference(cell[..CellLength]);
        ref var result = ref Unsafe.As<Vector4, float>(ref MemoryMarshal.GetReference(colors[..(TileSize * TileSize)]));
        nuint count = 0;
        flatBlocks = 0;
        for (nuint block = 0; block < 16; block++)
        {
            var first = (block & 3) * 4 * ColumnLength + (block & ~(nuint)3);
            Vector128<float> red = Vector128.LoadUnsafe(ref pixels, first), green = Vector128.LoadUnsafe(ref pixels, first + TileSize), blue = Vector128.LoadUnsafe(ref pixels, first + 2 * TileSize);
            Vector128<float> firstRed = Vector128.Create(red.ToScalar()), firstGreen = Vector128.Create(green.ToScalar()), firstBlue = Vector128.Create(blue.ToScalar());
            var isFlat = Vector128.Equals(red, firstRed) & Vector128.Equals(green, firstGreen) & Vector128.Equals(blue, firstBlue);
            for (nuint column = 1; column < 4; column++)
            {
                var i = first + column * ColumnLength;
                isFlat &= Vector128.Equals(Vector128.LoadUnsafe(ref pixels, i), firstRed) & Vector128.Equals(Vector128.LoadUnsafe(ref pixels, i + TileSize), firstGreen)
                    & Vector128.Equals(Vector128.LoadUnsafe(ref pixels, i + 2 * TileSize), firstBlue);
            }
            if (isFlat.AsUInt32() == Vector128<uint>.AllBitsSet)
            {
                flatBlocks |= 1u << (int)block;
                Vector128.Create(firstRed.ToScalar(), firstGreen.ToScalar(), firstBlue.ToScalar(), 1).StoreUnsafe(ref result, count * 4);
                count++;
                continue;
            }
            for (nuint column = 0; column < 4; column++)
            {
                var i = first + column * ColumnLength;
                ReadColumn(ref pixels, i, ref result, (count + column) * 4, 4 * 4);
            }
            count += 16;
        }
        return (int)count;
    }

    // Reads four pixels that are below each other.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ReadColumn(ref float pixels, nuint index, ref float result, nuint first, nuint stride)
    {
        var red = Vector128.LoadUnsafe(ref pixels, index).AsUInt32();
        var green = Vector128.LoadUnsafe(ref pixels, index + TileSize).AsUInt32();
        var blue = Vector128.LoadUnsafe(ref pixels, index + 2 * TileSize).AsUInt32();
        var alpha = Vector128.LoadUnsafe(ref pixels, index + 3 * TileSize).AsUInt32();
        Vector128<uint> redBlue = Vector128Helper.ZipLower(red, blue), greenAlpha = Vector128Helper.ZipLower(green, alpha);
        Vector128Helper.ZipLower(redBlue, greenAlpha).AsSingle().StoreUnsafe(ref result, first);
        Vector128Helper.ZipUpper(redBlue, greenAlpha).AsSingle().StoreUnsafe(ref result, first + stride);
        (redBlue, greenAlpha) = (Vector128Helper.ZipUpper(red, blue), Vector128Helper.ZipUpper(green, alpha));
        Vector128Helper.ZipLower(redBlue, greenAlpha).AsSingle().StoreUnsafe(ref result, first + 2 * stride);
        Vector128Helper.ZipUpper(redBlue, greenAlpha).AsSingle().StoreUnsafe(ref result, first + 3 * stride);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ref float Get(Span<float> cell) => ref MemoryMarshal.GetReference(cell);
}
