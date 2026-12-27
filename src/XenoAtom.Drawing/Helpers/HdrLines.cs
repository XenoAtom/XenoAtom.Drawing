// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace XenoAtom.Drawing.Helpers;

/// <summary>
/// Piecewise linear tables for PQ (SMPTE ST 2084) and HLG (ITU-R BT.2100) encoding on <see cref="Vector128{T}"/>.
/// Each table is created on first use and stays within 0.05 of a 10-bit step of the exact curve across [0, 1], including near 0.
/// </summary>
internal static class HdrLines
{
    // 32 equal-width linear segments per power of 2.
    private const int PieceShift = 18;
    private const int PieceOfOne = 0x3F800000 >> PieceShift;

    // PQ: at 2^-48 (~3.55e-15), PQ is 1.88e-5 (~0.019 of a 10-bit step), so the lowest bin [0, 2^-48] stays below 0.02 of a 10-bit step.
    private const int PqLowestPiece = (0x27800000 >> PieceShift) - 1;

    // HLG: at 2^-28 (~3.73e-9), HLG is 1.06e-4, so the lowest bin [0, 2^-28] stays below 0.03 of a 10-bit step.
    private const int HlgLowestPiece = (0x31800000 >> PieceShift) - 1;

    private static float[]? s_pqLines;
    private static float[]? s_hlgLines;

    /// <summary>Gets the lazily built PQ table for <see cref="EncodePq"/>.</summary>
    public static ref float PqReference => ref MemoryMarshal.GetArrayDataReference(s_pqLines ??= CreateLines(PqLowestPiece, ToneCurve.EncodePq));

    /// <summary>Gets the lazily built HLG table for <see cref="EncodeHlg"/>.</summary>
    public static ref float HlgReference => ref MemoryMarshal.GetArrayDataReference(s_hlgLines ??= CreateLines(HlgLowestPiece, ToneCurve.EncodeHlg));

    /// <summary>Encodes normalized PQ light in [0, 1] (where 1 is 10,000 cd/m²). Values outside [0, 1] are clipped and NaN becomes 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> EncodePq(Vector128<float> light, ref float lines)
        => Evaluate(Vector128.MinNative(Vector128Helper.ClipNegative(light), Vector128<float>.One), ref lines, PqLowestPiece);

    /// <summary>Encodes normalized HLG signal light in [0, 1] (where 1 is peak signal white). Values outside [0, 1] are clipped and NaN becomes 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> EncodeHlg(Vector128<float> light, ref float lines)
        => Evaluate(Vector128.MinNative(Vector128Helper.ClipNegative(light), Vector128<float>.One), ref lines, HlgLowestPiece);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Evaluate(Vector128<float> light, ref float lines, int lowestPiece)
    {
        var lowest = Vector128.Create(lowestPiece);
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

    private static float[] CreateLines(int lowestPiece, Func<double, double> encode)
    {
        var count = PieceOfOne - lowestPiece + 1;
        var lines = new float[count * 2];

        // Bin 0 covers [0, start(1)] with intercept 0 so 0 maps to exact 0.
        var firstEnd = BitConverter.Int32BitsToSingle((lowestPiece + 1) << PieceShift);
        lines[0] = 0;
        lines[1] = (float)(encode(firstEnd) / firstEnd);

        for (var i = 1; i < count - 1; i++)
        {
            double from = BitConverter.Int32BitsToSingle((lowestPiece + i) << PieceShift);
            double to = BitConverter.Int32BitsToSingle((lowestPiece + i + 1) << PieceShift);
            double yFrom = encode(from), yTo = encode(to);
            var slope = (yTo - yFrom) / (to - from);
            // Both PQ and HLG are concave on each segment; shift the secant up by half the midpoint sag to halve max error.
            var mid = 0.5 * (from + to);
            var yMid = encode(mid);
            var sag = yMid - (yFrom + slope * (mid - from));
            var intercept = yFrom - slope * from + 0.5 * sag;
            lines[i * 2] = (float)intercept;
            lines[i * 2 + 1] = (float)slope;
        }

        // Last bin handles x == 1.0 exactly.
        lines[(count - 1) * 2] = 1f;
        lines[(count - 1) * 2 + 1] = 0f;
        return lines;
    }
}
