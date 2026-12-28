// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>What only text has in the cells of the CPU renderer: a weight, and a coverage for each color of a pixel.</summary>
/// <remarks>
/// <para>
/// Where linear light is mixed, dark text gets thinner than people know it, and bright text bolder. The weight gives the coverage with which it looks as
/// if the numbers of sRGB were mixed. <c>TextWeight.glsl</c> has the same formula, and says where it comes from.
/// </para>
/// <para>
/// As in <see cref="TileBlendKernels"/>, nothing multiplies and adds in one step. A coverage for each color is in three arrays one after the other, for
/// red, green and blue, each with the 256 pixels of a cell.
/// </para>
/// </remarks>
internal static class TextKernels
{
    private const int TileSize = TileBuilder.TileSize;
    private const int PixelCount = TileSize * TileSize;
    private const int ColumnLength = 4 * TileSize;

    /// <summary>Gets the light of a text, from 0 to 1, for its weight.</summary>
    /// <param name="color">The color, multiplied by its alpha.</param>
    public static float GetLight(Vector4 color)
        => GetLight(Vector128.CreateScalar(color.X), Vector128.CreateScalar(color.Y), Vector128.CreateScalar(color.Z), Vector128.CreateScalar(color.W)).ToScalar();

    /// <summary>Gets the light of a text at a pixel of a cell.</summary>
    /// <param name="colors">The colors of the cell, multiplied by their alpha.</param>
    /// <param name="pixel">The pixel, column by column.</param>
    public static float GetLight(ReadOnlySpan<float> colors, int pixel)
    {
        var i = (pixel / TileSize) * ColumnLength + (pixel & (TileSize - 1));
        return GetLight(new Vector4(colors[i], colors[i + TileSize], colors[i + 2 * TileSize], colors[i + 3 * TileSize]));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetLight(Vector128<float> red, Vector128<float> green, Vector128<float> blue, Vector128<float> alpha)
        => GetPart(red * 0.2126f + green * 0.7152f + blue * 0.0722f, alpha);

    // What a number is without the alpha. The smallest alpha is the one of the shader.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> GetPart(Vector128<float> number, Vector128<float> alpha)
        => VectorHelper.Min(VectorHelper.Max(number / VectorHelper.Max(alpha, Vector128.Create(Paint.MinAlpha)), Vector128<float>.Zero), Vector128<float>.One);

    /// <summary>Gives the coverage of one pixel its weight.</summary>
    /// <param name="coverage">The coverage.</param>
    /// <param name="light">The light of the text.</param>
    /// <param name="strength">How much it is corrected, from 0 to 1.</param>
    public static float GetWeighted(float coverage, float light, float strength)
        => new Weight(Vector128.CreateScalar(light), strength).Apply(Vector128.CreateScalar(coverage)).ToScalar();

    /// <summary>Gives the coverage of a text with one color its weight.</summary>
    /// <param name="coverage">The coverage, column by column.</param>
    /// <param name="light">The light of the text.</param>
    /// <param name="strength">How much it is corrected, from 0 to 1.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them change too.</param>
    public static void ApplyWeight(Span<float> coverage, float light, float strength, TileBox box)
    {
        ref var shares = ref MemoryMarshal.GetReference(coverage[..PixelCount]);
        var weight = new Weight(Vector128.Create(light), strength);
        nuint firstRow = (nuint)(box.Top & ~3), lastRow = (nuint)box.LastRow;
        for (var column = (nuint)box.Left; column <= (nuint)box.LastColumn; column++)
        {
            for (var i = column * TileSize + firstRow; i <= column * TileSize + lastRow; i += 4)
            {
                weight.Apply(Vector128.LoadUnsafe(ref shares, i)).StoreUnsafe(ref shares, i);
            }
        }
    }

    /// <summary>Gives the coverage of a text its weight, if each pixel has a color of its own.</summary>
    /// <param name="coverage">The coverage, column by column.</param>
    /// <param name="colors">The colors, multiplied by their alpha, with the layout of a cell.</param>
    /// <param name="strength">How much it is corrected, from 0 to 1.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them change too.</param>
    public static void ApplyWeight(Span<float> coverage, ReadOnlySpan<float> colors, float strength, TileBox box)
    {
        ref var shares = ref MemoryMarshal.GetReference(coverage[..PixelCount]);
        ref var source = ref MemoryMarshal.GetReference(colors[..TileBlendKernels.CellLength]);
        nuint firstRow = (nuint)(box.Top & ~3), lastRow = (nuint)box.LastRow;
        for (var column = (nuint)box.Left; column <= (nuint)box.LastColumn; column++)
        {
            for (var row = firstRow; row <= lastRow; row += 4)
            {
                var from = column * ColumnLength + row;
                var light = GetLight(Vector128.LoadUnsafe(ref source, from), Vector128.LoadUnsafe(ref source, from + TileSize),
                    Vector128.LoadUnsafe(ref source, from + 2 * TileSize), Vector128.LoadUnsafe(ref source, from + 3 * TileSize));
                var i = column * TileSize + row;
                new Weight(light, strength).Apply(Vector128.LoadUnsafe(ref shares, i)).StoreUnsafe(ref shares, i);
            }
        }
    }

    /// <summary>Draws a text with a coverage for each color, which gets a weight of its own.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="coverages">The three coverages.</param>
    /// <param name="colors">A color for each pixel, multiplied by its alpha, with the layout of a cell.</param>
    /// <param name="strength">How much the weight is corrected, from 0 to 1.</param>
    /// <param name="box">The pixels that can be covered. The others are not read, except up to three rows above and below them.</param>
    /// <param name="isOpaque">Whether all pixels of the cell are opaque. Then they stay so, and their alpha is not touched.</param>
    public static void BlendSubpixels(Span<float> cell, ReadOnlySpan<float> coverages, ReadOnlySpan<float> colors, float strength, TileBox box, bool isOpaque)
    {
        ref var pixels = ref MemoryMarshal.GetReference(cell[..TileBlendKernels.CellLength]);
        ref var shares = ref MemoryMarshal.GetReference(coverages[..(3 * PixelCount)]);
        ref var source = ref MemoryMarshal.GetReference(colors[..TileBlendKernels.CellLength]);
        nuint firstRow = (nuint)(box.Top & ~3), lastRow = (nuint)box.LastRow;
        for (var column = (nuint)box.Left; column <= (nuint)box.LastColumn; column++)
        {
            for (var row = firstRow; row <= lastRow; row += 4)
            {
                var to = column * ColumnLength + row;
                var alpha = Vector128.LoadUnsafe(ref source, to + 3 * TileSize);
                var largest = Vector128<float>.Zero;
                for (nuint part = 0; part < 3; part++)
                {
                    var color = Vector128.LoadUnsafe(ref source, to + part * TileSize);
                    var share = Vector128.LoadUnsafe(ref shares, part * PixelCount + column * TileSize + row);
                    share = new Weight(GetPart(color, alpha), strength).Apply(share);
                    largest = VectorHelper.Max(largest, share);
                    Blend(ref pixels, to + part * TileSize, color * share, alpha * share);
                }
                if (!isOpaque)
                {
                    Blend(ref pixels, to + 3 * TileSize, alpha * largest, alpha * largest);
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Blend(ref float pixels, nuint index, Vector128<float> color, Vector128<float> alpha)
        => (Vector128.LoadUnsafe(ref pixels, index) * (Vector128<float>.One - alpha) + color).StoreUnsafe(ref pixels, index);

    // The formula of TextWeight.glsl. What only depends on the light is computed once.
    private readonly struct Weight
    {
        private readonly Vector128<float> _text;
        private readonly Vector128<float> _ground;
        private readonly Vector128<float> _scale;
        private readonly Vector128<float> _rest;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Weight(Vector128<float> light, float strength)
        {
            // As values of sRGB. What is below the text is taken as its opposite.
            _text = Vector128.Sqrt(light) * 1.15f - light * 0.15f;
            _ground = Vector128<float>.One - _text;
            _scale = Vector128.Create(strength) / (Vector128<float>.One - _text * _ground * 0.305306011f);
            _rest = Vector128.Create(1 - strength);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector128<float> Apply(Vector128<float> coverage)
        {
            var pixel = _ground * (Vector128<float>.One - coverage) + _text * coverage;
            var sum = pixel + _ground;
            var slope = Vector128.Create(0.012522878f) + sum * 0.682171111f + (sum * sum - pixel * _ground) * 0.305306011f;
            return coverage * (_rest + slope * _scale);
        }
    }
}
