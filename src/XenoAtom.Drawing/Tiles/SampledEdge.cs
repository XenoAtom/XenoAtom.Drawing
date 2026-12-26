// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing;

/// <summary>An edge of a tile, for the samples of its pixels. It changes the winding number of the samples at its right.</summary>
/// <remarks>
/// A tile has 256 rows of samples, and a row has one sample in each pixel. All places are finite, because an edge that is between two rows has a height.
/// The sums of a row of pixels are pixel by pixel, 16 numbers for each, and one pixel more takes what begins behind the tile.
/// </remarks>
internal readonly struct SampledEdge
{
    /// <summary>The number of sums for a row of pixels.</summary>
    public const int RowLength = (TileSize + 1) * SampleCount;

    private const int TileSize = TileBuilder.TileSize;
    private const int SampleCount = TileCoverage.SampleCount;

    // The distance between two rows of samples, in the units of an edge.
    private const int SampleUnits = TileBuilder.UnitsPerPixel / SampleCount;
    private const int Half = SampleUnits / 2;

    private readonly float _x;
    private readonly int _y;

    private SampledEdge(int x, int y, float slope)
    {
        (_x, _y, Slope) = (x, y, slope);
    }

    /// <summary>How far the edge goes to the right for each unit down.</summary>
    public readonly float Slope;

    /// <summary>Finds the rows of samples between the ends of an edge. It has its upper end, and not its lower one.</summary>
    /// <param name="edge">The edge.</param>
    /// <param name="row">The first row of pixels.</param>
    /// <param name="endRow">The end of them.</param>
    /// <param name="sampled">Gets the edge.</param>
    /// <param name="first">Gets the first row of samples.</param>
    /// <param name="end">Gets the end of them.</param>
    /// <param name="sign">Gets how the edge changes the winding numbers: 1 or -1.</param>
    /// <returns><c>false</c> if there is no such row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryCreate(in TileEdge edge, int row, int endRow, out SampledEdge sampled, out int first, out int end, out int sign)
    {
        int x0 = edge.X0, y0 = edge.Y0, x1 = edge.X1, y1 = edge.Y1;
        sign = 1;
        if (y0 > y1)
        {
            (x0, y0, x1, y1, sign) = (x1, y1, x0, y0, -1);
        }

        // The samples are in the middle of their row.
        first = Math.Max((int)((uint)(y0 + Half - 1) / SampleUnits), row * SampleCount);
        end = Math.Min((int)((uint)(y1 + Half - 1) / SampleUnits), endRow * SampleCount);
        sampled = default;
        if (first >= end)
        {
            return false;
        }
        sampled = new(x0, y0, (float)(x1 - x0) / (y1 - y0));
        return true;
    }

    /// <summary>Gets how far the edge is at the right of the sample of the first pixel, in pixels, for four rows of samples.</summary>
    /// <param name="firstRow">The first one, a multiple of 4.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector128<float> GetDistances(int firstRow)
    {
        // The places of TileCoverage.SampleColumns, in the units of an edge
        ReadOnlySpan<float> places =
        [
            13 * SampleUnits + Half, 4 * SampleUnits + Half, 9 * SampleUnits + Half, Half,
            5 * SampleUnits + Half, 14 * SampleUnits + Half, 10 * SampleUnits + Half, 3 * SampleUnits + Half,
            7 * SampleUnits + Half, 12 * SampleUnits + Half, 1 * SampleUnits + Half, 6 * SampleUnits + Half,
            15 * SampleUnits + Half, 11 * SampleUnits + Half, 2 * SampleUnits + Half, 8 * SampleUnits + Half,
        ];
        var y = Vector128.Create(firstRow * SampleUnits + Half - _y) + Vector128<int>.Indices * SampleUnits;
        var x = Vector128.Create(_x) + Vector128.ConvertToSingle(y) * Slope;
        return (x - Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(places), (nuint)(firstRow & (SampleCount - 1)))) * (1f / TileBuilder.UnitsPerPixel);
    }

    /// <summary>Gets the first pixels whose samples are at the right of an edge, from 0 to 16.</summary>
    /// <param name="distances">How far it is at the right of the samples of the first pixel.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<int> GetFirstPixels(Vector128<float> distances)
        => Vector128.ConvertToInt32Native(Vector128.Ceiling(Vector128.MinNative(Vector128.MaxNative(distances, Vector128<float>.Zero), Vector128.Create((float)TileSize))));

    /// <summary>Adds the sign of an edge to the sums of the samples that it changes.</summary>
    /// <param name="sums">The first sum of the first row.</param>
    /// <param name="edge">The edge.</param>
    /// <param name="row">The first row of pixels.</param>
    /// <param name="endRow">The end of them.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void AddTo(ref int sums, in TileEdge edge, int row, int endRow)
    {
        if (!TryCreate(edge, row, endRow, out var sampled, out var first, out var end, out var sign))
        {
            return;
        }
        for (var i = first & ~3; i < end; i += 4)
        {
            ref var sum = ref Unsafe.Add(ref sums, (i / SampleCount - row) * RowLength + i % SampleCount);
            var pixels = GetFirstPixels(sampled.GetDistances(i));
            if (i >= first && i + 4 <= end)
            {
                AddFour(ref sum, pixels, sign);
            }
            else
            {
                AddSome(ref sum, pixels, sign, first - i, end - i);
            }
        }
    }

    /// <summary>Adds a sign to the sums of four samples that follow each other, each in its own pixel.</summary>
    /// <param name="sums">The one of the first sample, in the first pixel of the row.</param>
    /// <param name="pixels">The pixels, from 0 to 16.</param>
    /// <param name="sign">The sign.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void AddFour<T>(ref T sums, Vector128<int> pixels, T sign) where T : struct, INumber<T>
    {
        // Two moves to registers of 64 bits. An index that is not constant goes over the stack.
        pixels *= SampleCount;
        ulong low = pixels.AsUInt64().ToScalar(), high = pixels.AsUInt64().GetElement(1);
        Unsafe.Add(ref sums, (nint)(uint)low) += sign;
        Unsafe.Add(ref sums, (nint)(low >> 32) + 1) += sign;
        Unsafe.Add(ref sums, (nint)(uint)high + 2) += sign;
        Unsafe.Add(ref sums, (nint)(high >> 32) + 3) += sign;
    }

    /// <summary>The same for some of the four samples.</summary>
    /// <param name="sums">As for four.</param>
    /// <param name="pixels">The pixels, from 0 to 16.</param>
    /// <param name="sign">The sign.</param>
    /// <param name="first">The first one of the four. It can be less than 0.</param>
    /// <param name="end">The end of them. It can be more than 4.</param>
    public static void AddSome<T>(ref T sums, Vector128<int> pixels, T sign, int first, int end) where T : struct, INumber<T>
    {
        for (var i = Math.Max(first, 0); i < Math.Min(end, 4); i++)
        {
            Unsafe.Add(ref sums, pixels[i] * SampleCount + i) += sign;
        }
    }
}
