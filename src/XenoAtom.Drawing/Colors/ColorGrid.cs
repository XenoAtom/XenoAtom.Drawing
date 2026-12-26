// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing;

/// <summary>The colors of a profile with tables at the points of a grid. All other colors are interpolated between them.</summary>
/// <remarks>
/// The points have the numbers of sRGB, and not linear light. The eye sees steps between them as equal, and most profiles have such steps too, so
/// straight lines between the points are close to what a profile describes. Colors outside of sRGB have numbers below 0 or above 1.
/// </remarks>
internal sealed class ColorGrid
{
    // How many points a channel has. If a profile has fewer, new ones are added between its own. If it has more, they are replaced by fewer.
    // The largest grids have 4.5 MB, and the usual ones 0.6 MB for three channels and 1.3 MB for four.
    private static readonly (int Min, int Max) s_countsOf3 = (33, 65);
    private static readonly (int Min, int Max) s_countsOf4 = (17, 23);

    private readonly IccTables _tables;
    private readonly int[] _counts;
    private readonly Vector128<float>[] _points;

    // For each channel, where its values are in the grid, for values with 8 and with 16 bits
    private float[][]? _positions8;
    private float[][]? _positions16;

    /// <summary>Computes the colors of all points.</summary>
    public ColorGrid(IccTables tables)
    {
        _tables = tables;
        _counts = new int[tables.ChannelCount];
        for (var i = 0; i < _counts.Length; i++)
        {
            _counts[i] = GetCount(tables.GetPointCount(i), _counts.Length == 3 ? s_countsOf3 : s_countsOf4);
        }
        _points = tables.CreateColors(_counts);
    }

    /// <summary>Converts pixels to the numbers of sRGB, which can be outside of 0 to 1.</summary>
    /// <param name="samples">The channels of each pixel, and maybe more behind them. For an ink, the largest number is none of it.</param>
    /// <param name="stride">How many samples a pixel has.</param>
    /// <param name="colors">The colors, one for each pixel. Their alpha is 1.</param>
    /// <typeparam name="T">The type of the samples, which have 8 or 16 bits.</typeparam>
    public void Convert<T>(ReadOnlySpan<T> samples, int stride, Span<Vector128<float>> colors) where T : unmanaged, IBinaryInteger<T>
    {
        var positions = Unsafe.SizeOf<T>() == 1 ? _positions8 ??= CreatePositions(256) : _positions16 ??= CreatePositions(65536);
        if (_counts.Length == 3)
        {
            Convert3(samples, stride, positions, colors);
        }
        else
        {
            Convert4(samples, stride, positions, colors);
        }
    }

    // The smallest number that keeps all points of the profile, or the nearest one that is allowed.
    private static int GetCount(int count, (int Min, int Max) range)
    {
        var parts = (range.Min + count - 3) / (count - 1);
        var result = parts * (count - 1) + 1;
        return result <= range.Max ? result : Math.Min(count, range.Max);
    }

    private float[][] CreatePositions(int valueCount)
    {
        var positions = new float[_counts.Length][];
        for (var channel = 0; channel < positions.Length; channel++)
        {
            var last = _counts[channel] - 1;
            var table = new float[valueCount];
            for (var i = 0; i < valueCount; i++)
            {
                var value = (_tables.Model == ColorModel.Cmyk ? valueCount - 1 - i : i) / (valueCount - 1.0);

                // Never the last point itself, because a cell needs a point behind it. And never -0, whose bits would be a large distance.
                table[i] = Math.Min((float)(_tables.GetPosition(channel, value) * last), MathF.BitDecrement(last)) + 0f;
            }
            positions[channel] = table;
        }
        return positions;
    }

    // Each cell of the grid is cut into pieces that have one corner more than there are channels. A color is the mix of the corners of its piece.
    // The first corner is the one of the cell. The way to the next ones goes along the channels, where the largest distance comes first.
    private void Convert3<T>(ReadOnlySpan<T> samples, int stride, float[][] positions, Span<Vector128<float>> colors) where T : unmanaged, IBinaryInteger<T>
    {
        ReadOnlySpan<Vector128<float>> points = _points;
        ReadOnlySpan<float> positions0 = positions[0], positions1 = positions[1], positions2 = positions[2];
        var step1 = _counts[2];
        var step0 = _counts[1] * step1;
        for (var i = 0; i < colors.Length; i++)
        {
            var pixel = samples.Slice(i * stride, 3);
            var index = 0;
            var a = GetWay(positions0[int.CreateTruncating(pixel[0])], step0, ref index);
            var b = GetWay(positions1[int.CreateTruncating(pixel[1])], step1, ref index);
            var c = GetWay(positions2[int.CreateTruncating(pixel[2])], 1, ref index);

            (a, b) = (Math.Max(a, b), Math.Min(a, b));
            (b, c) = (Math.Max(b, c), Math.Min(b, c));
            (a, b) = (Math.Max(a, b), Math.Min(a, b));

            float distance0 = GetDistance(a), distance1 = GetDistance(b), distance2 = GetDistance(c);
            var color = points[index] * (1 - distance0);
            color += points[index += (int)a] * (distance0 - distance1);
            color += points[index += (int)b] * (distance1 - distance2);
            colors[i] = (color + points[index + (int)c] * distance2).WithElement(3, 1f); // The sum of the parts is not always exactly 1
        }
    }

    private void Convert4<T>(ReadOnlySpan<T> samples, int stride, float[][] positions, Span<Vector128<float>> colors) where T : unmanaged, IBinaryInteger<T>
    {
        ReadOnlySpan<Vector128<float>> points = _points;
        ReadOnlySpan<float> positions0 = positions[0], positions1 = positions[1], positions2 = positions[2], positions3 = positions[3];
        var step2 = _counts[3];
        var step1 = _counts[2] * step2;
        var step0 = _counts[1] * step1;
        for (var i = 0; i < colors.Length; i++)
        {
            var pixel = samples.Slice(i * stride, 4);
            var index = 0;
            var a = GetWay(positions0[int.CreateTruncating(pixel[0])], step0, ref index);
            var b = GetWay(positions1[int.CreateTruncating(pixel[1])], step1, ref index);
            var c = GetWay(positions2[int.CreateTruncating(pixel[2])], step2, ref index);
            var d = GetWay(positions3[int.CreateTruncating(pixel[3])], 1, ref index);

            (a, b) = (Math.Max(a, b), Math.Min(a, b));
            (c, d) = (Math.Max(c, d), Math.Min(c, d));
            (a, c) = (Math.Max(a, c), Math.Min(a, c));
            (b, d) = (Math.Max(b, d), Math.Min(b, d));
            (b, c) = (Math.Max(b, c), Math.Min(b, c));

            float distance0 = GetDistance(a), distance1 = GetDistance(b), distance2 = GetDistance(c), distance3 = GetDistance(d);
            var color = points[index] * (1 - distance0);
            color += points[index += (int)a] * (distance0 - distance1);
            color += points[index += (int)b] * (distance1 - distance2);
            color += points[index += (int)c] * (distance2 - distance3);
            colors[i] = (color + points[index + (int)d] * distance3).WithElement(3, 1f);
        }
    }

    // The distance from the last point in the upper half, and the step to the next point in the lower one. So the order of these numbers is the one
    // of the distances, because floats that are not negative have the order of their bits.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong GetWay(float position, int step, ref int index)
    {
        var whole = (int)position;
        index += whole * step;
        return (ulong)BitConverter.SingleToUInt32Bits(position - whole) << 32 | (uint)step;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetDistance(ulong way) => BitConverter.UInt32BitsToSingle((uint)(way >> 32));
}
