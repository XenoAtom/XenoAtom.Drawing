// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing;

/// <summary>
/// The part of a pixel that is inside of the rectangle of a clip, from the corner of its cell. What computes a coverage takes it for a whole pixel: that
/// moves and scales the positions, and changes no share of an area.
/// </summary>
internal readonly struct PixelBox(float left, float top, float width, float height)
{
    public readonly float Left = left;
    public readonly float Top = top;
    public readonly float Width = width;
    public readonly float Height = height;

    /// <summary>The columns of the 16 samples, from 0 to 1. They are the ones of <see cref="TileCoverage.SampleColumns"/>, in the middle of each.</summary>
    internal static ReadOnlySpan<float> SampleColumns =>
    [
        13.5f / 16, 4.5f / 16, 9.5f / 16, 0.5f / 16, 5.5f / 16, 14.5f / 16, 10.5f / 16, 3.5f / 16,
        7.5f / 16, 12.5f / 16, 1.5f / 16, 6.5f / 16, 15.5f / 16, 11.5f / 16, 2.5f / 16, 8.5f / 16,
    ];

    /// <summary>Gets the columns of four samples.</summary>
    /// <param name="first">The first one.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> GetSampleColumns(int first) => Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(SampleColumns), (nuint)first);

    /// <summary>Gets the rows of four samples, which follow each other.</summary>
    /// <param name="first">The first one.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> GetSampleRows(int first) => (Vector128.Create(0.5f, 1.5f, 2.5f, 3.5f) + Vector128.Create((float)first)) * (1f / TileCoverage.SampleCount);
}

/// <summary>Computes the coverage of single pixels as the shader does, for the few where the edge of a shape and that of a clip meet.</summary>
/// <remarks>
/// The names are the ones of <c>TileCoverage.glsl</c> and <c>ClipCoverage.glsl</c>, where the reasons are. <see cref="CellCoverage"/> has the faster code
/// for whole tiles, but it knows neither the samples of a pixel that needs no samples itself, nor a part of a pixel.
/// </remarks>
internal static class PixelCoverage
{
    /// <summary>All samples of a pixel.</summary>
    public const uint AllSamples = (1u << TileCoverage.SampleCount) - 1;

    private const float PixelsPerUnit = 1f / TileBuilder.UnitsPerPixel;

    /// <summary>Gets whether something covers a pixel neither completely nor not at all, up to rounding errors.</summary>
    public static bool IsPart(float coverage) => Math.Abs(coverage - 0.5f) < 0.499f;

    /// <summary>Computes how much of a part of a pixel is inside of a tile that has edges.</summary>
    /// <param name="tile">The tile.</param>
    /// <param name="edges">Its edges.</param>
    /// <param name="fillRule">What is inside.</param>
    /// <param name="box">The part of the pixel.</param>
    public static float GetCoverage(in PathTile tile, ReadOnlySpan<TileEdge> edges, FillRule fillRule, in PixelBox box)
    {
        float area = tile.Winding, bottom = box.Top + box.Height;
        var (inside, last, mayOverlap) = (0, default(TileEdge), false);
        foreach (ref readonly var edge in edges)
        {
            float startY = edge.Y0 * PixelsPerUnit, endY = edge.Y1 * PixelsPerUnit;
            if (Math.Min(startY, endY) >= bottom || Math.Max(startY, endY) <= box.Top)
            {
                continue;
            }
            area += GetArea(ToBox(edge, box), out var isInside);
            if (isInside)
            {
                mayOverlap = inside > 1 || (inside == 1 && (edge.X0 != last.X1 || edge.Y0 != last.Y1));
                last = edge;
                inside++;
            }
        }
        return mayOverlap && (tile.Flags & TileFlags.MayOverlap) != 0 ? GetInsideOfSamples(area, tile, edges, fillRule, box) : TileCoverage.GetInside(area, fillRule);
    }

    /// <summary>Finds the samples of a part of a pixel that are inside of a tile that has edges.</summary>
    /// <returns>A bit for each of the 16 samples.</returns>
    /// <inheritdoc cref="GetCoverage" path="/param"/>
    [SkipLocalsInit]
    public static uint GetMask(in PathTile tile, ReadOnlySpan<TileEdge> edges, FillRule fillRule, in PixelBox box)
    {
        Span<int> windings = stackalloc int[TileCoverage.SampleCount];
        GetWindings(tile, edges, box, windings);
        return GetMask(windings, fillRule);
    }

    /// <summary>Finds the samples of a part of a pixel that are inside of a rectangle whose sides are horizontal and vertical.</summary>
    /// <param name="rect">The rectangle, from the corner of the cell.</param>
    /// <param name="box">The part of the pixel.</param>
    /// <returns>A bit for each of the 16 samples.</returns>
    public static uint GetMask(RectF64 rect, in PixelBox box)
    {
        var mask = 0u;
        for (var i = 0; i < TileCoverage.SampleCount; i++)
        {
            double x = box.Left + box.Width * PixelBox.SampleColumns[i], y = box.Top + box.Height * ((i + 0.5f) / TileCoverage.SampleCount);
            mask |= x >= rect.Left && x <= rect.Right && y >= rect.Top && y <= rect.Bottom ? 1u << i : 0;
        }
        return mask;
    }

    /// <summary>
    /// Gets how much of a pixel is in two shapes that both cover a part of it. Their areas are exact, and of the samples only the shares count: which part
    /// of the one shape is in the other too. So the result is exact for the same edge, and does not jump when the second shape gets to 0 or 1.
    /// </summary>
    /// <param name="first">How much of the pixel the first shape covers.</param>
    /// <param name="second">How much the second one covers.</param>
    /// <param name="firstMask">The samples in the first shape.</param>
    /// <param name="secondMask">The samples in the second one.</param>
    public static float GetIntersection(float first, float second, uint firstMask, uint secondMask)
    {
        float firstCount = BitOperations.PopCount(firstMask), secondCount = BitOperations.PopCount(secondMask), count = BitOperations.PopCount(firstMask & secondMask);
        if (Math.Min(firstCount, secondCount) == 0)
        {
            // Thinner than the distance of the samples. If that is so for both, it is mostly the same corner or line.
            return firstCount == secondCount ? Math.Min(first, second) : first * second;
        }
        var area = ((1 - first) * first * count / firstCount + (1 - second) * second * count / secondCount) / (2 - first - second);
        return Math.Clamp(area, Math.Max(first + second - 1, 0), Math.Min(first, second));
    }

    private static Vector4 ToBox(in TileEdge edge, in PixelBox box)
    {
        var points = new Vector4(edge.X0, edge.Y0, edge.X1, edge.Y1) * PixelsPerUnit;
        return (points - new Vector4(box.Left, box.Top, box.Left, box.Top)) / new Vector4(box.Width, box.Height, box.Width, box.Height);
    }

    // The area at the right of an edge, with the sign of its direction, and whether the edge goes through the inside of the pixel.
    private static float GetArea(Vector4 edge, out bool isInside)
    {
        float start = Math.Clamp(edge.Y, 0, 1), end = Math.Clamp(edge.W, 0, 1);
        if (start == end)
        {
            isInside = start > 0 && start < 1 && Math.Min(edge.X, edge.Z) < 1 && Math.Max(edge.X, edge.Z) > 0; // Horizontal
            return 0;
        }

        // How much is at the right of the line, between the heights where it enters and leaves the pixel.
        var slope = (edge.Z - edge.X) / (edge.W - edge.Y);
        float startX = start == edge.Y ? edge.X : edge.X + (start - edge.Y) * slope, endX = end == edge.W ? edge.Z : edge.X + (end - edge.Y) * slope;
        float left = Math.Min(startX, endX), right = Math.Max(startX, endX), width = right - left;
        isInside = left < 1 && right > 0;
        float first = Math.Clamp(left, 0, 1), last = Math.Clamp(right, 0, 1);
        var share = width < 1e-4f
            ? Math.Clamp(1 - 0.5f * (left + right), 0, 1)
            : (Math.Min(right, 0) - Math.Min(left, 0) + (last - first) * (1 - 0.5f * (first + last))) / width;
        return (end - start) * share;
    }

    private static void GetWindings(in PathTile tile, ReadOnlySpan<TileEdge> edges, in PixelBox box, Span<int> windings)
    {
        windings.Fill(tile.Winding);
        ref var result = ref MemoryMarshal.GetReference(windings);
        foreach (ref readonly var tileEdge in edges)
        {
            var edge = ToBox(tileEdge, box);
            if (Math.Max(edge.Y, edge.W) <= 0 || Math.Min(edge.Y, edge.W) >= 1 || edge.Y == edge.W)
            {
                continue;
            }
            var slope = (edge.Z - edge.X) / (edge.W - edge.Y);
            Vector128<float> start = Vector128.Create(edge.Y), end = Vector128.Create(edge.W);
            var sign = Vector128.Create(edge.Y < edge.W ? 1 : -1);
            for (nuint i = 0; i < TileCoverage.SampleCount; i += (nuint)Vector128<float>.Count)
            {
                // An edge has its upper end, and not its lower one.
                var rows = PixelBox.GetSampleRows((int)i);
                var isAcross = Vector128.LessThanOrEqual(start, rows) ^ Vector128.LessThanOrEqual(end, rows);
                var isRight = Vector128.LessThanOrEqual(Vector128.Create(edge.X) + (rows - start) * slope, PixelBox.GetSampleColumns((int)i));
                (Vector128.LoadUnsafe(ref result, i) + ((isAcross & isRight).AsInt32() & sign)).StoreUnsafe(ref result, i);
            }
        }
    }

    private static uint GetMask(ReadOnlySpan<int> windings, FillRule fillRule)
    {
        var mask = 0u;
        for (var i = 0; i < windings.Length; i++)
        {
            mask |= (fillRule == FillRule.EvenOdd ? windings[i] & 1 : windings[i]) != 0 ? 1u << i : 0;
        }
        return mask;
    }

    // Where the winding numbers differ by more than one, the share of the samples that are inside is the result.
    [SkipLocalsInit]
    private static float GetInsideOfSamples(float area, in PathTile tile, ReadOnlySpan<TileEdge> edges, FillRule fillRule, in PixelBox box)
    {
        Span<int> windings = stackalloc int[TileCoverage.SampleCount];
        GetWindings(tile, edges, box, windings);
        var (min, max) = (int.MaxValue, int.MinValue);
        foreach (var winding in windings)
        {
            (min, max) = (Math.Min(min, winding), Math.Max(max, winding));
        }
        return TileCoverage.NeedsSamples(area, min, max) ? BitOperations.PopCount(GetMask(windings, fillRule)) * (1f / TileCoverage.SampleCount) : TileCoverage.GetInside(area, fillRule);
    }
}
