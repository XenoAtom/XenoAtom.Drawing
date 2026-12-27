// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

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
    public const int SampleCount = 16;

    private const int TileSize = TileBuilder.TileSize;
    private const int Stride = TileSize + 1;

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
    /// <param name="cancellation">How to stop work on a tile with many edges.</param>
    public static void Replace(TileList tiles, int firstEdge, int winding, FillRule fillRule, TileFlags flags, FrameCancellation? cancellation = null)
    {
        Span<byte> coverage = stackalloc byte[TileSize * TileSize];
        Compute(tiles.Edges.AsSpan()[firstEdge..], winding, fillRule, flags, coverage, cancellation);
        tiles.Edges.UnsafeSetCount(firstEdge + EdgesPerTile);
        coverage.CopyTo(MemoryMarshal.AsBytes(tiles.Edges.AsSpan()[firstEdge..]));
    }

    /// <summary>Computes the coverage of a tile.</summary>
    /// <param name="edges">The edges.</param>
    /// <param name="winding">The winding number in the upper left corner.</param>
    /// <param name="fillRule">What is inside.</param>
    /// <param name="flags">Whether something overlaps.</param>
    /// <param name="coverage">Gets the coverage of the 256 pixels, row by row.</param>
    /// <param name="cancellation">How to stop work on a tile with many edges.</param>
    [SkipLocalsInit]
    public static void Compute(ReadOnlySpan<TileEdge> edges, int winding, FillRule fillRule, TileFlags flags, Span<byte> coverage, FrameCancellation? cancellation = null)
    {
        // For each pixel, the area that it has more than its left neighbor. The last column takes what begins behind the tile.
        Span<float> areas = stackalloc float[TileSize * Stride];
        Span<PixelEdges> inside = stackalloc PixelEdges[TileSize * Stride];
        areas.Clear();
        inside.Clear();
        var remaining = edges;
        do
        {
            var count = Math.Min(remaining.Length, FrameCancellation.Interval);
            foreach (var edge in remaining[..count])
            {
                AddArea(edge, areas, inside);
            }
            remaining = remaining[count..];
            if (!remaining.IsEmpty)
            {
                cancellation?.Check();
            }
        } while (!remaining.IsEmpty);

        // The same for the winding number at each sample.
        var hasSamples = (flags & TileFlags.MayOverlap) != 0;
        Span<int> samples = hasSamples ? stackalloc int[TileSize * SampledEdge.RowLength] : [];
        ref var firstSample = ref MemoryMarshal.GetReference(samples);
        if (hasSamples)
        {
            samples.Clear();
            do
            {
                var count = Math.Min(edges.Length, FrameCancellation.Interval);
                foreach (ref readonly var edge in edges[..count])
                {
                    SampledEdge.AddTo(ref firstSample, edge, 0, TileSize);
                }
                edges = edges[count..];
                if (!edges.IsEmpty)
                {
                    cancellation?.Check();
                }
            } while (!edges.IsEmpty);
        }

        var bits = Vector128.Create(fillRule == FillRule.EvenOdd ? 1 : -1);
        for (var y = 0; y < TileSize; y++)
        {
            var area = (float)winding;
            Vector128<int> windings0 = Vector128.Create(winding), windings1 = windings0, windings2 = windings0, windings3 = windings0;
            for (var x = 0; x < TileSize; x++)
            {
                area += areas[y * Stride + x];
                var value = GetInside(area, fillRule);
                if (hasSamples)
                {
                    ref var changes = ref Unsafe.Add(ref firstSample, (y * Stride + x) * SampleCount);
                    windings0 += Vector128.LoadUnsafe(ref changes);
                    windings1 += Vector128.LoadUnsafe(ref changes, 4);
                    windings2 += Vector128.LoadUnsafe(ref changes, 8);
                    windings3 += Vector128.LoadUnsafe(ref changes, 12);
                    if (inside[y * Stride + x].MayOverlap)
                    {
                        var smallest = Vector128.Min(Vector128.Min(windings0, windings1), Vector128.Min(windings2, windings3));
                        var largest = Vector128.Max(Vector128.Max(windings0, windings1), Vector128.Max(windings2, windings3));
                        int min = Math.Min(Math.Min(smallest[0], smallest[1]), Math.Min(smallest[2], smallest[3])), max = Math.Max(Math.Max(largest[0], largest[1]), Math.Max(largest[2], largest[3]));
                        if (NeedsSamples(area, min, max))
                        {
                            value = BitOperations.PopCount(GetMask(windings0 & bits, windings1 & bits, windings2 & bits, windings3 & bits)) * (1f / SampleCount);
                        }
                    }
                }
                coverage[y * TileSize + x] = (byte)(value * 255 + 0.5f);
            }
        }
    }

    /// <summary>Finds the samples that are inside of a tile. One that lies on an edge belongs to the shape at one side of it.</summary>
    /// <param name="edges">The edges.</param>
    /// <param name="winding">The winding number in the upper left corner.</param>
    /// <param name="fillRule">What is inside.</param>
    /// <param name="masks">Gets a bit for each of the 16 samples of the 256 pixels, row by row.</param>
    [SkipLocalsInit]
    public static void GetMasks(ReadOnlySpan<TileEdge> edges, int winding, FillRule fillRule, Span<ushort> masks)
    {
        Span<int> samples = stackalloc int[TileSize * SampledEdge.RowLength];
        samples.Clear();
        ref var firstSample = ref MemoryMarshal.GetReference(samples);
        foreach (ref readonly var edge in edges)
        {
            SampledEdge.AddTo(ref firstSample, edge, 0, TileSize);
        }

        var bits = Vector128.Create(fillRule == FillRule.EvenOdd ? 1 : -1);
        for (var y = 0; y < TileSize; y++)
        {
            Vector128<int> windings0 = Vector128.Create(winding), windings1 = windings0, windings2 = windings0, windings3 = windings0;
            for (var x = 0; x < TileSize; x++)
            {
                ref var changes = ref Unsafe.Add(ref firstSample, (y * Stride + x) * SampleCount);
                windings0 += Vector128.LoadUnsafe(ref changes);
                windings1 += Vector128.LoadUnsafe(ref changes, 4);
                windings2 += Vector128.LoadUnsafe(ref changes, 8);
                windings3 += Vector128.LoadUnsafe(ref changes, 12);
                masks[y * TileSize + x] = (ushort)GetMask(windings0 & bits, windings1 & bits, windings2 & bits, windings3 & bits);
            }
        }
    }

    // A bit for each of 16 numbers that is not 0.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint GetMask(Vector128<int> first, Vector128<int> second, Vector128<int> third, Vector128<int> fourth)
        => ~Vector128.Narrow(
            Vector128.Narrow(Vector128.Equals(first, Vector128<int>.Zero), Vector128.Equals(second, Vector128<int>.Zero)),
            Vector128.Narrow(Vector128.Equals(third, Vector128<int>.Zero), Vector128.Equals(fourth, Vector128<int>.Zero))).ExtractMostSignificantBits() & ushort.MaxValue;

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
