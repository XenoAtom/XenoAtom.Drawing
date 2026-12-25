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

    /// <summary>Draws one color over all pixels.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="color">The color, multiplied by its alpha.</param>
    public static void Blend(Span<float> cell, Vector4 color)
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
                BlendVector(ref pixels, i + row + 3 * TileSize, alpha, rest);
            }
        }
    }

    /// <summary>Draws one color over the pixels that are covered.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="coverage">How much of each pixel is covered, column by column.</param>
    /// <param name="color">The color, multiplied by its alpha.</param>
    /// <param name="box">The pixels that can be covered. The coverage of the others is not read, except up to three rows above and below them.</param>
    public static void Blend(Span<float> cell, ReadOnlySpan<float> coverage, Vector4 color, TileBox box)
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
                BlendVector(ref pixels, i + 3 * TileSize, alpha * share, rest);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void BlendVector(ref float pixels, nuint index, Vector128<float> color, Vector128<float> rest)
        => (Vector128.LoadUnsafe(ref pixels, index) * rest + color).StoreUnsafe(ref pixels, index);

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
            var i = column * ColumnLength + (nuint)firstRow;
            var red = Vector128.LoadUnsafe(ref pixels, i).AsUInt32();
            var green = Vector128.LoadUnsafe(ref pixels, i + TileSize).AsUInt32();
            var blue = Vector128.LoadUnsafe(ref pixels, i + 2 * TileSize).AsUInt32();
            var alpha = Vector128.LoadUnsafe(ref pixels, i + 3 * TileSize).AsUInt32();
            Vector128<uint> redBlue = Vector128Helper.ZipLower(red, blue), greenAlpha = Vector128Helper.ZipLower(green, alpha);
            Vector128Helper.ZipLower(redBlue, greenAlpha).AsSingle().StoreUnsafe(ref result, column * 4);
            Vector128Helper.ZipUpper(redBlue, greenAlpha).AsSingle().StoreUnsafe(ref result, column * 4 + ColumnLength);
            (redBlue, greenAlpha) = (Vector128Helper.ZipUpper(red, blue), Vector128Helper.ZipUpper(green, alpha));
            Vector128Helper.ZipLower(redBlue, greenAlpha).AsSingle().StoreUnsafe(ref result, column * 4 + 2 * ColumnLength);
            Vector128Helper.ZipUpper(redBlue, greenAlpha).AsSingle().StoreUnsafe(ref result, column * 4 + 3 * ColumnLength);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ref float Get(Span<float> cell) => ref MemoryMarshal.GetReference(cell);
}
