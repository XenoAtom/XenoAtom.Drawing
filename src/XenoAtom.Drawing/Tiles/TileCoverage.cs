// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing;

/// <summary>Computes how much of each pixel of a tile is covered.</summary>
/// <remarks>
/// <para>
/// The sum of the areas at the right of all edges, each with the sign of its direction, is the mean of the winding numbers in a pixel. That
/// gives the exact coverage as long as there are only two numbers in the pixel, one above the other. This is so if one edge goes through the
/// pixel, or two that follow each other. Others can overlap, and 16 samples tell. If they find more than two numbers, the share of the samples
/// that are inside is the result. The samples also decide if the mean rounds outside their range.
/// </para>
/// <para>
/// The shader of the GPU does the same, but looks at all edges for each pixel. This code looks at each edge once.
/// </para>
/// </remarks>
internal static class TileCoverage
{
    /// <summary>The number of edges whose memory has the bytes of a tile.</summary>
    public const int EdgesPerTile = TileBuilder.TileSize * TileBuilder.TileSize / 8;

    /// <summary>The number of samples in a pixel. Each one has a row and a column of its own.</summary>
    public const int SampleCount = 1 << SampleShift;

    private const int SampleShift = 4;
    private const int TileSize = TileBuilder.TileSize;
    private const int Stride = TileSize + 1;

    // The distance between two samples, in the units of an edge.
    private const int SampleUnits = TileBuilder.UnitsPerPixel / SampleCount;

    /// <summary>
    /// The column of the sample in each row of a pixel. Among the permutations of 16 numbers, a search found this one: for a straight edge at
    /// any angle, it differs from the exact area by 3 % in the mean, and by 12 % at most.
    /// </summary>
    public static ReadOnlySpan<byte> SampleColumns => [13, 4, 9, 0, 5, 14, 10, 3, 7, 12, 1, 6, 15, 11, 2, 8];

    /// <summary>Replaces the last edges of a list by the coverage of their tile.</summary>
    /// <param name="tiles">The list.</param>
    /// <param name="firstEdge">The index of the first edge of the tile.</param>
    /// <param name="winding">The winding number in the upper left corner.</param>
    /// <param name="fillRule">What is inside.</param>
    /// <param name="flags">Whether something overlaps.</param>
    public static void Replace(TileList tiles, int firstEdge, int winding, FillRule fillRule, TileFlags flags)
    {
        Span<byte> coverage = stackalloc byte[TileSize * TileSize];
        Compute(tiles.Edges.AsSpan()[firstEdge..], winding, fillRule, flags, coverage);
        tiles.Edges.UnsafeSetCount(firstEdge + EdgesPerTile);
        coverage.CopyTo(MemoryMarshal.AsBytes(tiles.Edges.AsSpan()[firstEdge..]));
    }

    /// <summary>Computes the coverage of a tile.</summary>
    /// <param name="edges">The edges.</param>
    /// <param name="winding">The winding number in the upper left corner.</param>
    /// <param name="fillRule">What is inside.</param>
    /// <param name="flags">Whether something overlaps.</param>
    /// <param name="coverage">Gets the coverage of the 256 pixels, row by row.</param>
    [SkipLocalsInit]
    public static void Compute(ReadOnlySpan<TileEdge> edges, int winding, FillRule fillRule, TileFlags flags, Span<byte> coverage)
    {
        // For each pixel, the area that it has more than its left neighbor. The last column takes what begins behind the tile.
        Span<float> areas = stackalloc float[TileSize * Stride];
        Span<PixelEdges> inside = stackalloc PixelEdges[TileSize * Stride];
        areas.Clear();
        inside.Clear();
        foreach (var edge in edges)
        {
            AddArea(edge, areas, inside);
        }

        // The same for the winding number at each sample.
        var hasSamples = (flags & TileFlags.MayOverlap) != 0;
        Span<int> samples = hasSamples ? stackalloc int[TileSize * SampleCount * Stride] : [];
        if (hasSamples)
        {
            samples.Clear();
            foreach (var edge in edges)
            {
                AddSamples(edge, samples);
            }
        }

        Span<int> windings = stackalloc int[SampleCount];
        for (var y = 0; y < TileSize; y++)
        {
            var area = (float)winding;
            windings.Fill(winding);
            for (var x = 0; x < TileSize; x++)
            {
                area += areas[y * Stride + x];
                var value = GetInside(area, fillRule);
                if (hasSamples)
                {
                    var (min, max, count) = (int.MaxValue, int.MinValue, 0);
                    for (var i = 0; i < SampleCount; i++)
                    {
                        var sample = windings[i] += samples[(y * SampleCount + i) * Stride + x];
                        min = Math.Min(min, sample);
                        max = Math.Max(max, sample);
                        count += (fillRule == FillRule.EvenOdd ? (sample & 1) != 0 : sample != 0) ? 1 : 0;
                    }
                    if (inside[y * Stride + x].MayOverlap && NeedsSamples(area, min, max))
                    {
                        value = count * (1f / SampleCount);
                    }
                }
                coverage[y * TileSize + x] = (byte)(value * 255 + 0.5f);
            }
        }
    }

    // A thin part repeated many times can miss every sample. Do not trust an area that rounds outside the sampled range.
    public static bool NeedsSamples(float area, int min, int max) => max - min > 1 || area < min - 0.5f || area > max + 0.5f;

    /// <summary>Gets how much is inside for a mean winding number, if there are at most two of them, one above the other.</summary>
    public static float GetInside(float winding, FillRule fillRule)
    {
        winding = Math.Abs(winding);
        return fillRule == FillRule.EvenOdd ? Math.Abs(winding - 2 * MathF.Round(winding * 0.5f)) : Math.Min(winding, 1);
    }

    /// <summary>
    /// Rounds the area that an edge covers in a pixel to 1/65536. The sums of these numbers are exact, so the order of the edges changes no bit of them. The
    /// outline of a stroke begins at another place if only a part of it is in the view.
    /// </summary>
    /// <param name="area">The area, from -1 to 1.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float RoundArea(float area)
    {
        const float rounder = 192; // From 128 to 256, a float has 16 bits after the point
        return area + rounder - rounder;
    }

    private static void AddArea(TileEdge edge, Span<float> areas, Span<PixelEdges> inside)
    {
        const float scale = 1f / TileBuilder.UnitsPerPixel;
        float x0 = edge.X0 * scale, y0 = edge.Y0 * scale, x1 = edge.X1 * scale, y1 = edge.Y1 * scale;
        if (y0 == y1)
        {
            if (y0 != MathF.Floor(y0))
            {
                var end = Math.Max(x0, x1);
                for (var column = (int)Math.Min(x0, x1); column < end; column++)
                {
                    inside[(int)y0 * Stride + column].Add(edge);
                }
            }
            return;
        }

        var sign = 1f;
        if (y0 > y1)
        {
            (x0, y0, x1, y1, sign) = (x1, y1, x0, y0, -1);
        }

        var slope = (x1 - x0) / (y1 - y0);
        for (var row = (int)y0; row < y1; row++)
        {
            // The part in this row of pixels.
            float top = Math.Max(y0, row), bottom = Math.Min(y1, row + 1);
            var height = (bottom - top) * sign;
            float xTop = top == y0 ? x0 : x0 + (top - y0) * slope, xBottom = bottom == y1 ? x1 : x0 + (bottom - y0) * slope;
            float left = Math.Clamp(Math.Min(xTop, xBottom), 0, TileSize), right = Math.Clamp(Math.Max(xTop, xBottom), 0, TileSize);

            // Pixels that it touches, and then all at their right, which it covers with its whole height.
            var (last, column) = (0f, (int)left);
            if (left == right && left != column)
            {
                right = column + 1; // Vertical, through a pixel
            }
            for (; column < right; column++)
            {
                var area = RoundArea(height * GetShare(Math.Min(xTop, xBottom) - column, Math.Max(xTop, xBottom) - column));
                areas[row * Stride + column] += area - last;
                inside[row * Stride + column].Add(edge);
                last = area;
            }
            areas[row * Stride + column] += height - last;
        }
    }

    // How much of a pixel is at the right of a line that crosses its whole height, between these two distances from its left side.
    private static float GetShare(float left, float right)
    {
        var width = right - left;
        if (width < 1e-4f)
        {
            return Math.Clamp(1 - 0.5f * (left + right), 0, 1);
        }
        float first = Math.Clamp(left, 0, 1), last = Math.Clamp(right, 0, 1);
        return (Math.Min(right, 0) - Math.Min(left, 0) + (last - first) * (1 - 0.5f * (first + last))) / width;
    }

    private static void AddSamples(TileEdge edge, Span<int> samples)
    {
        int x0 = edge.X0, y0 = edge.Y0, x1 = edge.X1, y1 = edge.Y1, sign = 1;
        if (y0 == y1)
        {
            return;
        }
        if (y0 > y1)
        {
            (x0, y0, x1, y1, sign) = (x1, y1, x0, y0, -1);
        }

        // An edge has its upper end, and not its lower one. The samples are in the middle of their row.
        const int half = SampleUnits / 2;
        var slope = (float)(x1 - x0) / (y1 - y0);
        var end = (y1 - half + SampleUnits - 1) / SampleUnits;
        for (var row = (y0 - half + SampleUnits - 1) / SampleUnits; row < end; row++)
        {
            var x = x0 + (row * SampleUnits + half - y0) * slope;
            var first = (x - (SampleColumns[row & (SampleCount - 1)] * SampleUnits + half)) * (1f / TileBuilder.UnitsPerPixel);
            samples[row * Stride + (int)MathF.Ceiling(Math.Clamp(first, 0, TileSize))] += sign;
        }
    }

    // The edges that go through the inside of a pixel, in their order.
    private struct PixelEdges
    {
        private int _count;
        private ushort _lastX;
        private ushort _lastY;

        public readonly bool MayOverlap => _count > 2;

        public void Add(TileEdge edge)
        {
            // Two that do not follow each other are as many as three that do.
            _count += _count == 1 && (edge.X0 != _lastX || edge.Y0 != _lastY) ? 2 : 1;
            (_lastX, _lastY) = (edge.X1, edge.Y1);
        }
    }
}
