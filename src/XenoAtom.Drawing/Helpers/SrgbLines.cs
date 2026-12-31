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
/// It is for light from 0 to 1, where a result is at most 0.001 of 255 steps beside the exact curve, and for all light of a float with 16 bits. The results have
/// the same bits on every CPU, and are exact for 0 and 1.
/// </remarks>
internal static class SrgbLines
{
    // For dark light, the curve is a line itself.
    private const double EndOfDark = 0.0031308;
    private const float SlopeOfDark = 12.92f;

    // The upper bits of a float choose its line: 64 for each power of 2. The lowest one is for dark light, which ends in the piece after it.
    private const int PieceShift = 17;
    private const int LowestPiece = (0x3B4D2E1C >> PieceShift) - 1;
    private const int PieceOfOne = 0x3F800000 >> PieceShift; // For light from 0 to 1, only 1 is in it
    private const int LastPiece = 0x477FFFFF >> PieceShift;

    // The largest float with 16 bits is a little smaller.
    private const float LargestLight = 65535.996f;

    // Decode (sRGB -> linear): dark linear segment ends at 0.04045; 108 covers linear light > 65536.
    private const double EndOfDarkEncoded = 0.04045;
    private const float SlopeOfDarkEncoded = (float)(1.0 / 12.92);
    private const int DecodeLowestPiece = (0x3D25AE14 >> PieceShift) - 1;
    private const int DecodeLastPiece = 0x42D80000 >> PieceShift; // 108.0f
    private const float LargestEncoded = 108.0f;

    // For each line what to add, and the slope.
    private static readonly float[] s_lines = CreateLines();
    private static readonly float[] s_decodeLines = CreateDecodeLines();

    /// <summary>Gets the lines for <see cref="Encode"/>.</summary>
    public static ref float Reference => ref MemoryMarshal.GetArrayDataReference(s_lines);

    /// <summary>Gets the lines for <see cref="DecodeSigned"/>.</summary>
    public static ref float DecodeReference => ref MemoryMarshal.GetArrayDataReference(s_decodeLines);

    /// <summary>Gets the numbers of sRGB for linear light. What is outside of 0 to 1 is clipped, and NaN is 0.</summary>
    /// <param name="light">The light.</param>
    /// <param name="lines"><see cref="Reference"/>, which a loop only needs once.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> Encode(Vector128<float> light, ref float lines)
        => GetNumbers(Vector128.MinNative(Vector128Helper.ClipNegative(light), Vector128<float>.One), ref lines, PieceShift, LowestPiece);

    /// <summary>
    /// The same for light that can be below 0 or above 1. The curve is symmetric and goes on, until 65536. The time does not depend on the light.
    /// </summary>
    /// <param name="light">The light. For NaN, the result is any number.</param>
    /// <param name="lines"><see cref="Reference"/>, which a loop only needs once.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> EncodeSigned(Vector128<float> light, ref float lines)
    {
        Vector128<float> size = Vector128.Abs(light), largest = Vector128.Create(LargestLight);
        return GetNumbers(Vector128.ConditionalSelect(Vector128.LessThan(size, largest), size, largest), ref lines, PieceShift, LowestPiece) | (light & Vector128<float>.NegativeZero);
    }

    /// <summary>
    /// Gets linear light for the numbers of sRGB, symmetric for negative values, up to 108 (beyond float16 max light). The time does not depend on the values.
    /// </summary>
    /// <param name="number">The encoded sRGB values. For NaN, the result is any number.</param>
    /// <param name="lines"><see cref="DecodeReference"/>, which a loop only needs once.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> DecodeSigned(Vector128<float> number, ref float lines)
    {
        Vector128<float> size = Vector128.Abs(number), largest = Vector128.Create(LargestEncoded);
        return GetNumbers(Vector128.ConditionalSelect(Vector128.LessThan(size, largest), size, largest), ref lines, PieceShift, DecodeLowestPiece) | (number & Vector128<float>.NegativeZero);
    }

    // The light is not negative, and not larger than the largest one, so each index is one of the table.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<float> GetNumbers(Vector128<float> light, ref float lines, int pieceShift, int lowestPiece)
    {
        var lowest = Vector128.Create(lowestPiece);
        var indices = (Vector128.Max(light.AsInt32() >> pieceShift, lowest) - lowest).AsUInt64();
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
        for (var i = 1; i <= LastPiece - LowestPiece; i++)
        {
            double from = GetStart(i), to = GetStart(i + 1);
            var slope = (GetNumber(to) - GetNumber(from)) / (to - from);
            var farthest = Math.Max(Math.Pow(slope / (1.055 / 2.4), -2.4 / 1.4), EndOfDark); // Where the curve has this slope
            (lines[i * 2], lines[i * 2 + 1]) = ((float)((GetNumber(from) - slope * from + GetNumber(farthest) - slope * farthest) / 2), (float)slope);
            if (i == PieceOfOne - LowestPiece)
            {
                // This one goes through 1, without an error of a float.
                slope = Math.Round(slope * (1 << 20)) / (1 << 20);
                (lines[i * 2], lines[i * 2 + 1]) = ((float)(1 - slope), (float)slope);
            }
        }
        return lines;

        static double GetStart(int line) => BitConverter.Int32BitsToSingle((LowestPiece + line) << PieceShift);

        static double GetNumber(double light) => light <= EndOfDark ? light * 12.92 : 1.055 * Math.Pow(light, 1 / 2.4) - 0.055;
    }

    // The decode curve bends up, so the minimax line on each piece lies halfway between the secant and the parallel tangent.
    private static float[] CreateDecodeLines()
    {
        var lines = new float[(DecodeLastPiece - DecodeLowestPiece + 1) * 2];
        lines[1] = SlopeOfDarkEncoded;
        for (var i = 1; i <= DecodeLastPiece - DecodeLowestPiece; i++)
        {
            double from = GetStart(i), to = GetStart(i + 1);
            var slope = (GetLight(to) - GetLight(from)) / (to - from);
            var farthest = Math.Max(1.055 * Math.Pow(slope * (1.055 / 2.4), 1.0 / 1.4) - 0.055, EndOfDarkEncoded);
            (lines[i * 2], lines[i * 2 + 1]) = ((float)((GetLight(from) - slope * from + GetLight(farthest) - slope * farthest) / 2), (float)slope);
            if (i == PieceOfOne - DecodeLowestPiece)
            {
                slope = Math.Round(slope * (1 << 20)) / (1 << 20);
                (lines[i * 2], lines[i * 2 + 1]) = ((float)(1 - slope), (float)slope);
            }
        }
        return lines;

        static double GetStart(int line) => BitConverter.Int32BitsToSingle((DecodeLowestPiece + line) << PieceShift);

        static double GetLight(double number) => number <= EndOfDarkEncoded ? number / 12.92 : Math.Pow((number + 0.055) / 1.055, 2.4);
    }
}
