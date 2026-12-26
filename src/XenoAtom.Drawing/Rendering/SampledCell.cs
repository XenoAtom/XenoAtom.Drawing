// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing;

/// <summary>The samples of a cell in a seamless layer.</summary>
/// <remarks>
/// Most pixels have one color, and this one is in the cell itself. A pixel gets a color for each of its 16 samples when a shape covers only some of
/// them.
/// </remarks>
internal sealed class SampledCell
{
    private const int TileSize = TileBuilder.TileSize;
    private const int SampleCount = TileCoverage.SampleCount;
    private const int ColumnLength = 4 * TileSize;

    // For each pixel, 16 red, 16 green, 16 blue, 16 alpha. The pixels follow each other column by column.
    private const int PixelLength = 4 * SampleCount;
    private readonly float[] _samples = new float[TileSize * TileSize * PixelLength];

    // For each column, a bit for each row in which the pixel has samples.
    private readonly ushort[] _pixels = new ushort[TileSize];

    // How much of each pixel that has no samples an item covers.
    private readonly float[] _coverage = new float[TileSize * TileSize];

    /// <summary>Gets whether a pixel has samples. The others have the color of the cell.</summary>
    public bool HasSamples { get; private set; }

    /// <summary>Forgets all samples.</summary>
    public void Clear()
    {
        if (HasSamples)
        {
            _pixels.AsSpan().Clear();
            HasSamples = false;
        }
    }

    /// <summary>Draws over some of the samples.</summary>
    /// <param name="cell">The colors of the pixels that have no samples.</param>
    /// <param name="masks">For each pixel, the samples that are covered, column by column.</param>
    /// <param name="share">What the color of each pixel is multiplied by, or nothing for 1.</param>
    /// <param name="color">The color, multiplied by its alpha.</param>
    /// <param name="colors">A color for each pixel, multiplied by its alpha, with the layout of a cell. If it is empty, all have the same.</param>
    /// <param name="box">The pixels that can be covered. The masks, the shares and the colors of the others are not read.</param>
    /// <param name="isOpaque">Whether all pixels of the cell are opaque. Then they stay so.</param>
    public void Blend(Span<float> cell, ReadOnlySpan<ushort> masks, ReadOnlySpan<float> share, Vector4 color, ReadOnlySpan<float> colors, TileBox box, bool isOpaque)
    {
        var hasWholePixels = false;
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            var coverage = _coverage.AsSpan(column * TileSize, TileSize);
            coverage.Clear(); // Vectors also draw the rows beside the box
            uint sampled = _pixels[column], added = 0;
            for (var row = box.Top; row <= box.LastRow; row++)
            {
                var index = column * TileSize + row;
                uint mask = masks[index], bit = 1u << row;
                var factor = share.IsEmpty ? 1 : share[index];
                if (mask == 0 || factor <= 0)
                {
                    continue;
                }
                if (mask == CellSamples.All && (sampled & bit) == 0)
                {
                    coverage[row] = factor;
                    hasWholePixels = true;
                    continue;
                }

                ref var samples = ref _samples[index * PixelLength];
                var first = column * ColumnLength + row;
                if ((sampled & bit) == 0)
                {
                    Fill(ref samples, new(cell[first], cell[first + TileSize], cell[first + 2 * TileSize], cell[first + 3 * TileSize]));
                    added |= bit;
                }
                var source = colors.IsEmpty ? color : new(colors[first], colors[first + TileSize], colors[first + 2 * TileSize], colors[first + 3 * TileSize]);
                Blend(ref samples, mask, source * factor);
            }
            if (added != 0)
            {
                _pixels[column] = (ushort)(sampled | added);
                HasSamples = true;
            }
        }
        if (!hasWholePixels)
        {
            return;
        }
        if (colors.IsEmpty)
        {
            TileBlendKernels.Blend(cell, _coverage, color, box, isOpaque);
        }
        else
        {
            TileBlendKernels.Blend(cell, _coverage, colors, box, isOpaque);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Fill(ref float samples, Vector4 color)
    {
        for (var i = 0; i < 4; i++)
        {
            var value = Vector128.Create(color[i]);
            for (nuint j = 0; j < SampleCount; j += 4)
            {
                value.StoreUnsafe(ref samples, (nuint)(i * SampleCount) + j);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Blend(ref float samples, uint mask, Vector4 color)
    {
        var values = color.AsVector128();
        Vector128<float> red = Vector128.Create(values[0]), green = Vector128.Create(values[1]), blue = Vector128.Create(values[2]), alpha = Vector128.Create(values[3]);
        var rest = Vector128<float>.One - alpha;
        var bits = Vector128.Create(1u, 2, 4, 8);
        for (nuint i = 0; i < SampleCount; i += 4, mask >>= 4)
        {
            var isCovered = Vector128.Equals(Vector128.Create(mask) & bits, bits).AsSingle();
            BlendVector(ref samples, i, isCovered, red, rest);
            BlendVector(ref samples, i + SampleCount, isCovered, green, rest);
            BlendVector(ref samples, i + 2 * SampleCount, isCovered, blue, rest);
            BlendVector(ref samples, i + 3 * SampleCount, isCovered, alpha, rest);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void BlendVector(ref float samples, nuint index, Vector128<float> isCovered, Vector128<float> color, Vector128<float> rest)
    {
        var below = Vector128.LoadUnsafe(ref samples, index);
        Vector128.ConditionalSelect(isCovered, color + below * rest, below).StoreUnsafe(ref samples, index);
    }

    /// <summary>Gives each pixel with samples their mean color, and forgets the samples.</summary>
    /// <param name="cell">The colors of all pixels.</param>
    public void Resolve(Span<float> cell)
    {
        for (var column = 0; column < TileSize; column++)
        {
            for (uint pixels = _pixels[column]; pixels != 0; pixels &= pixels - 1)
            {
                var row = BitOperations.TrailingZeroCount(pixels);
                ref var samples = ref _samples[(column * TileSize + row) * PixelLength];
                for (var i = 0; i < 4; i++)
                {
                    cell[column * ColumnLength + i * TileSize + row] = GetMean(ref Unsafe.Add(ref samples, i * SampleCount));
                }
            }
        }
        Clear();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetMean(ref float samples)
    {
        // The order of the additions is the same on every CPU.
        var sum = Vector128.LoadUnsafe(ref samples) + Vector128.LoadUnsafe(ref samples, 4) + (Vector128.LoadUnsafe(ref samples, 8) + Vector128.LoadUnsafe(ref samples, 12));
        return (sum[0] + sum[1] + (sum[2] + sum[3])) * (1f / SampleCount);
    }
}
