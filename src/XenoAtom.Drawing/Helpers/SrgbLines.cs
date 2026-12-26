// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace XenoAtom.Drawing.Helpers;

/// <summary>The curve from linear light to the numbers of sRGB, as many short lines. It takes a third of the time of <see cref="VectorMath.EncodeSrgb"/>.</summary>
/// <remarks>
/// It is for light from 0 to 1. A result is at most 0.001 of 255 steps beside the exact curve, with the same bits on every CPU, and exact for 0 and 1.
/// </remarks>
internal static class SrgbLines
{
    // For dark light, the curve is a line itself.
    private const double EndOfDark = 0.0031308;
    private const float SlopeOfDark = 12.92f;

    // The upper bits of a float choose its line: 64 for each power of 2. The lowest one is for dark light, which ends in the piece after it.
    private const int PieceShift = 17;
    private const int LowestPiece = (0x3B4D2E1C >> PieceShift) - 1;
    private const int LastPiece = 0x3F800000 >> PieceShift; // Only for 1

    // For each line what to add, and the slope.
    private static readonly float[] s_lines = CreateLines();

    /// <summary>Gets the lines for <see cref="Encode"/>.</summary>
    public static ref float Reference => ref MemoryMarshal.GetArrayDataReference(s_lines);

    /// <summary>Gets the numbers of sRGB for linear light. What is outside of 0 to 1 is clipped, and NaN is 0.</summary>
    /// <param name="light">The light.</param>
    /// <param name="lines"><see cref="Reference"/>, which a loop only needs once.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> Encode(Vector128<float> light, ref float lines)
    {
        light = Vector128.MinNative(Vector128Helper.ClipNegative(light), Vector128<float>.One);

        // From 0 to 1, so each index is one of the table.
        var lowest = Vector128.Create(LowestPiece);
        var indices = (Vector128.Max(light.AsInt32() >> PieceShift, lowest) - lowest).AsUInt64();
        ulong lower = indices.ToScalar(), upper = indices.GetElement(1);
        ref var pairs = ref Unsafe.As<float, double>(ref lines);
        var first = Vector128.Create(Unsafe.Add(ref pairs, (nuint)(uint)lower), Unsafe.Add(ref pairs, (nuint)(lower >> 32))).AsSingle();
        var second = Vector128.Create(Unsafe.Add(ref pairs, (nuint)(uint)upper), Unsafe.Add(ref pairs, (nuint)(upper >> 32))).AsSingle();
        Vector128<float> start, slope;
        if (AdvSimd.Arm64.IsSupported)
        {
            (start, slope) = (AdvSimd.Arm64.UnzipEven(first, second), AdvSimd.Arm64.UnzipOdd(first, second));
        }
        else if (Sse.IsSupported)
        {
            (start, slope) = (Sse.Shuffle(first, second, 0b10_00_10_00), Sse.Shuffle(first, second, 0b11_01_11_01));
        }
        else
        {
            (start, slope) = (Vector128.Create(first[0], first[2], second[0], second[2]), Vector128.Create(first[1], first[3], second[1], second[3]));
        }
        return light * slope + start;
    }

    /// <summary>Gives the light below 0 and above 1 its numbers from <see cref="VectorMath.EncodeSrgb"/>, which has no table that ends.</summary>
    /// <param name="light">The light.</param>
    /// <param name="numbers">What <see cref="Encode"/> gives for it. A number stays if its light is from 0 to 1, so it does not depend on its neighbors.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Vector128<float> EncodeOutside(Vector128<float> light, Vector128<float> numbers)
    {
        var isOutside = Vector128.LessThan(light, Vector128<float>.Zero) | Vector128.GreaterThan(light, Vector128<float>.One);
        return Vector128.ConditionalSelect(isOutside, VectorMath.EncodeSrgb(light), numbers);
    }

    // The curve bends down, so the line with the smallest error is the one through both ends of its piece, moved up by half of the largest distance.
    private static float[] CreateLines()
    {
        var lines = new float[(LastPiece - LowestPiece + 1) * 2];
        lines[1] = SlopeOfDark;
        for (var i = 1; i < LastPiece - LowestPiece; i++)
        {
            double from = GetStart(i), to = GetStart(i + 1);
            var slope = (GetNumber(to) - GetNumber(from)) / (to - from);
            var farthest = Math.Max(Math.Pow(slope / (1.055 / 2.4), -2.4 / 1.4), EndOfDark); // Where the curve has this slope
            (lines[i * 2], lines[i * 2 + 1]) = ((float)((GetNumber(from) - slope * from + GetNumber(farthest) - slope * farthest) / 2), (float)slope);
        }
        lines[^1] = 1;
        return lines;

        static double GetStart(int line) => BitConverter.Int32BitsToSingle((LowestPiece + line) << PieceShift);

        static double GetNumber(double light) => light <= EndOfDark ? light * 12.92 : 1.055 * Math.Pow(light, 1 / 2.4) - 0.055;
    }
}
