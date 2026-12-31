// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>Turns the coefficients of a block into samples.</summary>
/// <remarks>
/// <para>
/// The standard allows small differences between decoders. These are the integer transforms of libjpeg with the same rounding (the method of
/// Loeffler, Ligtenberg and Moschytz, with 13 bits behind the point), so the samples are the same as those of libjpeg and libjpeg-turbo.
/// Their products are collected to one sum for each result, which changes no bit.
/// </para>
/// <para>
/// A block can also be decoded to 4 × 4, 2 × 2 samples or a single one, from its lower frequencies. This is how an image gets smaller.
/// </para>
/// </remarks>
internal static class JpegInverseTransform
{
    private const int ConstantBits = 13;
    private const int Pass1Bits = 2;

    /// <summary>Decodes a block to 8 × 8, 4 × 4, 2 × 2 samples or a single one.</summary>
    /// <param name="coefficients">64 numbers in the order of rows.</param>
    /// <param name="factors">The factor of each one.</param>
    /// <param name="last">0 for DC only, 1 to 9 for the upper left 4 × 4, or 10 and above for any block. The last nonzero zigzag index suffices.</param>
    /// <param name="size">The width and the height of the result: 8, 4, 2 or 1.</param>
    /// <param name="samples">The first row of the result. It has to reach to the end of the last one.</param>
    /// <param name="stride">The distance to the next row.</param>
    public static void Transform(ReadOnlySpan<short> coefficients, ReadOnlySpan<short> factors, int last, int size, Span<byte> samples, int stride)
    {
        Debug.Assert(coefficients.Length == 64 && factors.Length == 64);
        switch (size)
        {
            case 8:
                BitmapMemory.CheckSource<byte>(samples, stride, new(8, 8), 8, nameof(samples));
                Transform8(coefficients, factors, last, samples, stride);
                break;
            case 4:
                Transform4(coefficients, factors, samples, stride);
                break;
            case 2:
                Transform2(coefficients, factors, samples, stride);
                break;
            default:
                samples[0] = GetFlat(coefficients, factors);
                break;
        }
    }

    // The value of all samples of a block with only its first coefficient, which is 8 times their average.
    private static byte GetFlat(ReadOnlySpan<short> coefficients, ReadOnlySpan<short> factors) => ToSample(((short)(coefficients[0] * factors[0]) + 4) >> 3);

    private static byte ToSample(int value) => (byte)Math.Clamp(value + 128, 0, 255);

    /// <summary>Decodes two horizontally adjacent 8 × 8 blocks at once when AVX-512 BW is available.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void TransformTwo(ReadOnlySpan<short> first, ReadOnlySpan<short> second, ReadOnlySpan<short> factors, int lastFirst, int lastSecond, Span<byte> samples, int stride)
    {
        Debug.Assert(first.Length == 64 && second.Length == 64 && factors.Length == 64);
        BitmapMemory.CheckSource<byte>(samples, stride, new(16, 8), 16, nameof(samples));
        if (Avx512BW.IsSupported && lastFirst != 0 && lastSecond != 0)
        {
            ref var sample = ref MemoryMarshal.GetReference(samples);
            JpegTransforms512.InverseTwo(ref MemoryMarshal.GetReference(first[..64]), ref MemoryMarshal.GetReference(second[..64]), ref MemoryMarshal.GetReference(factors[..64]), ref sample, (nuint)stride);
            return;
        }
        Transform8(first, factors, lastFirst, samples, stride);
        Transform8(second, factors, lastSecond, samples[8..], stride);
    }

    private static void Transform8(ReadOnlySpan<short> coefficients, ReadOnlySpan<short> factors, int last, Span<byte> samples, int stride)
    {
        if (last == 0)
        {
            var value = GetFlat(coefficients, factors);
            for (var y = 0; y < 8; y++)
            {
                samples.Slice(y * stride, 8).Fill(value);
            }
        }
        else if (Avx2.IsSupported)
        {
            ref var sample = ref MemoryMarshal.GetReference(samples);
            JpegTransforms256.Inverse(ref MemoryMarshal.GetReference(coefficients[..64]), ref MemoryMarshal.GetReference(factors[..64]), ref sample, (nuint)stride);
        }
        else if (AdvSimd.Arm64.IsSupported)
        {
            if (last < 10)
            {
                Transform8Arm64Low(coefficients, factors, samples, stride);
            }
            else
            {
                Transform8Arm64(coefficients, factors, samples, stride);
            }
        }
        else if (Sse2.IsSupported)
        {
            if (last < 10)
            {
                Transform8Sse2Low(coefficients, factors, samples, stride);
            }
            else
            {
                Transform8Sse2(coefficients, factors, samples, stride);
            }
        }
        else if (last < 10)
        {
            // The first ten coefficients are all in the upper left quarter.
            Transform8<LowFrequencies>(coefficients, factors, samples, stride);
        }
        else
        {
            Transform8<AllFrequencies>(coefficients, factors, samples, stride);
        }
    }

    // Keeps all 8 rows and both constant vectors in ARM64's 32 NEON registers across Pass 1, Transpose, Pass 2, Transpose, and Store.
    private static void Transform8Arm64(ReadOnlySpan<short> coefficients, ReadOnlySpan<short> factors, Span<byte> samples, int stride)
    {
        ref var coefficient = ref MemoryMarshal.GetReference(coefficients[..64]);
        ref var factor = ref MemoryMarshal.GetReference(factors[..64]);
        var r0 = Vector128.LoadUnsafe(ref coefficient) * Vector128.LoadUnsafe(ref factor);
        var r1 = Vector128.LoadUnsafe(ref coefficient, 8) * Vector128.LoadUnsafe(ref factor, 8);
        var r2 = Vector128.LoadUnsafe(ref coefficient, 16) * Vector128.LoadUnsafe(ref factor, 16);
        var r3 = Vector128.LoadUnsafe(ref coefficient, 24) * Vector128.LoadUnsafe(ref factor, 24);
        var r4 = Vector128.LoadUnsafe(ref coefficient, 32) * Vector128.LoadUnsafe(ref factor, 32);
        var r5 = Vector128.LoadUnsafe(ref coefficient, 40) * Vector128.LoadUnsafe(ref factor, 40);
        var r6 = Vector128.LoadUnsafe(ref coefficient, 48) * Vector128.LoadUnsafe(ref factor, 48);
        var r7 = Vector128.LoadUnsafe(ref coefficient, 56) * Vector128.LoadUnsafe(ref factor, 56);

        // All 12 distinct cosine constants fit in two registers (v0..v15 for indexed smull/smlal).
        var c0 = Vector128.Create((short)4433, -10704, 10703, 2260, 6437, 9633, 11363, -6436);
        var c1 = Vector64.Create((short)-11362, -2259, 2261, -11363);

        // Pass 1 (columns): use sshll + add/sub instead of AdvSimd.AddWideningLower to avoid a .NET 11 ARM64 Tier-0 saddw miscompilation.
        {
            var r0sL = AdvSimd.ShiftLeftLogicalWideningLower(r0.GetLower(), ConstantBits);
            var r0sU = AdvSimd.ShiftLeftLogicalWideningUpper(r0, ConstantBits);
            var r4sL = AdvSimd.ShiftLeftLogicalWideningLower(r4.GetLower(), ConstantBits);
            var r4sU = AdvSimd.ShiftLeftLogicalWideningUpper(r4, ConstantBits);
            var (sumL, sumU) = (r0sL + r4sL, r0sU + r4sU);
            var (diffL, diffU) = (r0sL - r4sL, r0sU - r4sU);
            var a2L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r2.GetLower(), c0, 0), r6.GetLower(), c0, 1);
            var a2U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r2, c0, 0), r6, c0, 1);
            var a3L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r2.GetLower(), c0, 2), r6.GetLower(), c0, 0);
            var a3U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r2, c0, 2), r6, c0, 0);
            var (e0L, e0U) = (sumL + a3L, sumU + a3U);
            var (e3L, e3U) = (sumL - a3L, sumU - a3U);
            var (e1L, e1U) = (diffL + a2L, diffU + a2U);
            var (e2L, e2U) = (diffL - a2L, diffU - a2U);

            var (r1L, r3L, r5L, r7L) = (r1.GetLower(), r3.GetLower(), r5.GetLower(), r7.GetLower());

            var o3L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c0, 5), r1L, c0, 6);
            var o3U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r3, c0, 5), r1, c0, 6);
            o3L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(o3L, r7L, c0, 3), r5L, c0, 4);
            o3U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(o3U, r7, c0, 3), r5, c0, 4);
            var out0 = FirstPass.Narrow(e0L + o3L, e0U + o3U);
            var out7 = FirstPass.Narrow(e0L - o3L, e0U - o3U);

            var o2L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c1, 1), r1L, c0, 5);
            var o2U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r3, c1, 1), r1, c0, 5);
            o2L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(o2L, r7L, c0, 7), r5L, c1, 0);
            o2U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(o2U, r7, c0, 7), r5, c1, 0);
            var out1 = FirstPass.Narrow(e1L + o2L, e1U + o2U);
            var out6 = FirstPass.Narrow(e1L - o2L, e1U - o2U);

            var o1L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c1, 0), r1L, c0, 4);
            var o1U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r3, c1, 0), r1, c0, 4);
            o1L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(o1L, r7L, c0, 5), r5L, c1, 2);
            o1U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(o1U, r7, c0, 5), r5, c1, 2);
            var out2 = FirstPass.Narrow(e2L + o1L, e2U + o1U);
            var out5 = FirstPass.Narrow(e2L - o1L, e2U - o1U);

            var o0L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c0, 7), r1L, c0, 3);
            var o0U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r3, c0, 7), r1, c0, 3);
            o0L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(o0L, r7L, c1, 3), r5L, c0, 5);
            o0U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(o0U, r7, c1, 3), r5, c0, 5);
            var out3 = FirstPass.Narrow(e3L + o0L, e3U + o0U);
            var out4 = FirstPass.Narrow(e3L - o0L, e3U - o0U);

            Vector128Helper.Transpose(ref out0, ref out1, ref out2, ref out3, ref out4, ref out5, ref out6, ref out7);
            (r0, r1, r2, r3, r4, r5, r6, r7) = (out0, out1, out2, out3, out4, out5, out6, out7);
        }

        // Pass 2 (rows)
        {
            var r0sL = AdvSimd.ShiftLeftLogicalWideningLower(r0.GetLower(), ConstantBits);
            var r0sU = AdvSimd.ShiftLeftLogicalWideningUpper(r0, ConstantBits);
            var r4sL = AdvSimd.ShiftLeftLogicalWideningLower(r4.GetLower(), ConstantBits);
            var r4sU = AdvSimd.ShiftLeftLogicalWideningUpper(r4, ConstantBits);
            var (sumL, sumU) = (r0sL + r4sL, r0sU + r4sU);
            var (diffL, diffU) = (r0sL - r4sL, r0sU - r4sU);
            var a2L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r2.GetLower(), c0, 0), r6.GetLower(), c0, 1);
            var a2U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r2, c0, 0), r6, c0, 1);
            var a3L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r2.GetLower(), c0, 2), r6.GetLower(), c0, 0);
            var a3U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r2, c0, 2), r6, c0, 0);
            var (e0L, e0U) = (sumL + a3L, sumU + a3U);
            var (e3L, e3U) = (sumL - a3L, sumU - a3U);
            var (e1L, e1U) = (diffL + a2L, diffU + a2U);
            var (e2L, e2U) = (diffL - a2L, diffU - a2U);

            var (r1L, r3L, r5L, r7L) = (r1.GetLower(), r3.GetLower(), r5.GetLower(), r7.GetLower());

            var o3L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c0, 5), r1L, c0, 6);
            var o3U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r3, c0, 5), r1, c0, 6);
            o3L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(o3L, r7L, c0, 3), r5L, c0, 4);
            o3U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(o3U, r7, c0, 3), r5, c0, 4);
            var out0 = SecondPass.Narrow(e0L + o3L, e0U + o3U);
            var out7 = SecondPass.Narrow(e0L - o3L, e0U - o3U);

            var o2L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c1, 1), r1L, c0, 5);
            var o2U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r3, c1, 1), r1, c0, 5);
            o2L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(o2L, r7L, c0, 7), r5L, c1, 0);
            o2U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(o2U, r7, c0, 7), r5, c1, 0);
            var out1 = SecondPass.Narrow(e1L + o2L, e1U + o2U);
            var out6 = SecondPass.Narrow(e1L - o2L, e1U - o2U);

            var o1L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c1, 0), r1L, c0, 4);
            var o1U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r3, c1, 0), r1, c0, 4);
            o1L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(o1L, r7L, c0, 5), r5L, c1, 2);
            o1U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(o1U, r7, c0, 5), r5, c1, 2);
            var out2 = SecondPass.Narrow(e2L + o1L, e2U + o1U);
            var out5 = SecondPass.Narrow(e2L - o1L, e2U - o1U);

            var o0L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c0, 7), r1L, c0, 3);
            var o0U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r3, c0, 7), r1, c0, 3);
            o0L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(o0L, r7L, c1, 3), r5L, c0, 5);
            o0U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(o0U, r7, c1, 3), r5, c0, 5);
            var out3 = SecondPass.Narrow(e3L + o0L, e3U + o0U);
            var out4 = SecondPass.Narrow(e3L - o0L, e3U - o0U);

            Vector128Helper.Transpose(ref out0, ref out1, ref out2, ref out3, ref out4, ref out5, ref out6, ref out7);
            StoreRows(out0, out1, out2, out3, out4, out5, out6, out7, samples, stride);
        }
    }

    private static void Transform8Arm64Low(ReadOnlySpan<short> coefficients, ReadOnlySpan<short> factors, Span<byte> samples, int stride)
    {
        ref var coefficient = ref MemoryMarshal.GetReference(coefficients[..64]);
        ref var factor = ref MemoryMarshal.GetReference(factors[..64]);
        var r0 = Vector128.LoadUnsafe(ref coefficient) * Vector128.LoadUnsafe(ref factor);
        var r1 = Vector128.LoadUnsafe(ref coefficient, 8) * Vector128.LoadUnsafe(ref factor, 8);
        var r2 = Vector128.LoadUnsafe(ref coefficient, 16) * Vector128.LoadUnsafe(ref factor, 16);
        var r3 = Vector128.LoadUnsafe(ref coefficient, 24) * Vector128.LoadUnsafe(ref factor, 24);

        var c0 = Vector128.Create((short)4433, -10704, 10703, 2260, 6437, 9633, 11363, -6436);
        var c1 = Vector64.Create((short)-11362, -2259, 2261, -11363);

        // Pass 1: only columns 0..3 of rows 0..3 are non-zero.
        {
            var r0L = r0.GetLower();
            var r1L = r1.GetLower();
            var r2L = r2.GetLower();
            var r3L = r3.GetLower();
            var sumL = AdvSimd.ShiftLeftLogicalWideningLower(r0L, ConstantBits);
            var a2L = AdvSimd.MultiplyBySelectedScalarWideningLower(r2L, c0, 0);
            var a3L = AdvSimd.MultiplyBySelectedScalarWideningLower(r2L, c0, 2);
            var (e0L, e3L) = (sumL + a3L, sumL - a3L);
            var (e1L, e2L) = (sumL + a2L, sumL - a2L);

            var o3L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c0, 5), r1L, c0, 6);
            var o2L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c1, 1), r1L, c0, 5);
            var o1L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c1, 0), r1L, c0, 4);
            var o0L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c0, 7), r1L, c0, 3);

            const byte shift1 = ConstantBits - Pass1Bits;
            var c04 = AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateUpper(AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateLower(e0L + o3L, shift1), e3L - o0L, shift1);
            var c15 = AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateUpper(AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateLower(e1L + o2L, shift1), e2L - o1L, shift1);
            var c26 = AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateUpper(AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateLower(e2L + o1L, shift1), e1L - o2L, shift1);
            var c37 = AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateUpper(AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateLower(e3L + o0L, shift1), e0L - o3L, shift1);

            var u0 = AdvSimd.Arm64.ZipLow(c04, c15);
            var u1 = AdvSimd.Arm64.ZipHigh(c04, c15);
            var u2 = AdvSimd.Arm64.ZipLow(c26, c37);
            var u3 = AdvSimd.Arm64.ZipHigh(c26, c37);
            var v0 = AdvSimd.Arm64.ZipLow(u0.AsInt32(), u2.AsInt32()).AsInt64();
            var v1 = AdvSimd.Arm64.ZipHigh(u0.AsInt32(), u2.AsInt32()).AsInt64();
            var v2 = AdvSimd.Arm64.ZipLow(u1.AsInt32(), u3.AsInt32()).AsInt64();
            var v3 = AdvSimd.Arm64.ZipHigh(u1.AsInt32(), u3.AsInt32()).AsInt64();
            r0 = AdvSimd.Arm64.ZipLow(v0, v2).AsInt16();
            r1 = AdvSimd.Arm64.ZipHigh(v0, v2).AsInt16();
            r2 = AdvSimd.Arm64.ZipLow(v1, v3).AsInt16();
            r3 = AdvSimd.Arm64.ZipHigh(v1, v3).AsInt16();
        }

        // Pass 2: rows 4..7 are 0.
        {
            var sumL = AdvSimd.ShiftLeftLogicalWideningLower(r0.GetLower(), ConstantBits);
            var sumU = AdvSimd.ShiftLeftLogicalWideningUpper(r0, ConstantBits);
            var a2L = AdvSimd.MultiplyBySelectedScalarWideningLower(r2.GetLower(), c0, 0);
            var a2U = AdvSimd.MultiplyBySelectedScalarWideningUpper(r2, c0, 0);
            var a3L = AdvSimd.MultiplyBySelectedScalarWideningLower(r2.GetLower(), c0, 2);
            var a3U = AdvSimd.MultiplyBySelectedScalarWideningUpper(r2, c0, 2);
            var (e0L, e0U) = (sumL + a3L, sumU + a3U);
            var (e3L, e3U) = (sumL - a3L, sumU - a3U);
            var (e1L, e1U) = (sumL + a2L, sumU + a2U);
            var (e2L, e2U) = (sumL - a2L, sumU - a2U);

            var (r1L, r3L) = (r1.GetLower(), r3.GetLower());

            var o3L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c0, 5), r1L, c0, 6);
            var o3U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r3, c0, 5), r1, c0, 6);
            var out0 = SecondPass.Narrow(e0L + o3L, e0U + o3U);
            var out7 = SecondPass.Narrow(e0L - o3L, e0U - o3U);

            var o2L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c1, 1), r1L, c0, 5);
            var o2U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r3, c1, 1), r1, c0, 5);
            var out1 = SecondPass.Narrow(e1L + o2L, e1U + o2U);
            var out6 = SecondPass.Narrow(e1L - o2L, e1U - o2U);

            var o1L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c1, 0), r1L, c0, 4);
            var o1U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r3, c1, 0), r1, c0, 4);
            var out2 = SecondPass.Narrow(e2L + o1L, e2U + o1U);
            var out5 = SecondPass.Narrow(e2L - o1L, e2U - o1U);

            var o0L = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(r3L, c0, 7), r1L, c0, 3);
            var o0U = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(r3, c0, 7), r1, c0, 3);
            var out3 = SecondPass.Narrow(e3L + o0L, e3U + o0U);
            var out4 = SecondPass.Narrow(e3L - o0L, e3U - o0U);

            Vector128Helper.Transpose(ref out0, ref out1, ref out2, ref out3, ref out4, ref out5, ref out6, ref out7);
            StoreRows(out0, out1, out2, out3, out4, out5, out6, out7, samples, stride);
        }
    }

    [SkipLocalsInit]
    private static void Transform8Sse2(ReadOnlySpan<short> coefficients, ReadOnlySpan<short> factors, Span<byte> samples, int stride)
    {
        ref var coefficient = ref MemoryMarshal.GetReference(coefficients[..64]);
        ref var factor = ref MemoryMarshal.GetReference(factors[..64]);
        Unsafe.SkipInit(out InlineArray8<Vector128<short>> rows);
        rows[0] = Sse2.MultiplyLow(Vector128.LoadUnsafe(ref coefficient), Vector128.LoadUnsafe(ref factor));
        rows[1] = Sse2.MultiplyLow(Vector128.LoadUnsafe(ref coefficient, 8), Vector128.LoadUnsafe(ref factor, 8));
        rows[2] = Sse2.MultiplyLow(Vector128.LoadUnsafe(ref coefficient, 16), Vector128.LoadUnsafe(ref factor, 16));
        rows[3] = Sse2.MultiplyLow(Vector128.LoadUnsafe(ref coefficient, 24), Vector128.LoadUnsafe(ref factor, 24));
        rows[4] = Sse2.MultiplyLow(Vector128.LoadUnsafe(ref coefficient, 32), Vector128.LoadUnsafe(ref factor, 32));
        rows[5] = Sse2.MultiplyLow(Vector128.LoadUnsafe(ref coefficient, 40), Vector128.LoadUnsafe(ref factor, 40));
        rows[6] = Sse2.MultiplyLow(Vector128.LoadUnsafe(ref coefficient, 48), Vector128.LoadUnsafe(ref factor, 48));
        rows[7] = Sse2.MultiplyLow(Vector128.LoadUnsafe(ref coefficient, 56), Vector128.LoadUnsafe(ref factor, 56));

        PassSse2<FirstPass>(ref rows);
        PassSse2<SecondPass>(ref rows);
        StoreRows(rows[0], rows[1], rows[2], rows[3], rows[4], rows[5], rows[6], rows[7], samples, stride);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PassSse2<TPass>(ref InlineArray8<Vector128<short>> rows) where TPass : struct, IPass
    {
        // Pre-interleave each row pair once instead of repeating punpck for every multiply-add.
        var r0 = rows[0];
        var r4 = rows[4];
        var r04L = Sse2.UnpackLow(r0, r4);
        var r04U = Sse2.UnpackHigh(r0, r4);
        var sumL = MultiplyAddSse2(r04L, 1 << ConstantBits, 1 << ConstantBits);
        var sumU = MultiplyAddSse2(r04U, 1 << ConstantBits, 1 << ConstantBits);
        var diffL = MultiplyAddSse2(r04L, 1 << ConstantBits, -(1 << ConstantBits));
        var diffU = MultiplyAddSse2(r04U, 1 << ConstantBits, -(1 << ConstantBits));

        var r2 = rows[2];
        var r6 = rows[6];
        var r26L = Sse2.UnpackLow(r2, r6);
        var r26U = Sse2.UnpackHigh(r2, r6);
        var a2L = MultiplyAddSse2(r26L, 4433, -10704);
        var a2U = MultiplyAddSse2(r26U, 4433, -10704);
        var a3L = MultiplyAddSse2(r26L, 10703, 4433);
        var a3U = MultiplyAddSse2(r26U, 10703, 4433);

        var (e0L, e0U) = (Sse2.Add(sumL, a3L), Sse2.Add(sumU, a3U));
        var (e3L, e3U) = (Sse2.Subtract(sumL, a3L), Sse2.Subtract(sumU, a3U));
        var (e1L, e1U) = (Sse2.Add(diffL, a2L), Sse2.Add(diffU, a2U));
        var (e2L, e2U) = (Sse2.Subtract(diffL, a2L), Sse2.Subtract(diffU, a2U));

        var r3 = rows[3];
        var r1 = rows[1];
        var r31L = Sse2.UnpackLow(r3, r1);
        var r31U = Sse2.UnpackHigh(r3, r1);
        var r7 = rows[7];
        var r5 = rows[5];
        var r75L = Sse2.UnpackLow(r7, r5);
        var r75U = Sse2.UnpackHigh(r7, r5);

        // Compute one odd pair at a time and narrow immediately to minimize XMM spills.
        var o3L = Sse2.Add(MultiplyAddSse2(r31L, 9633, 11363), MultiplyAddSse2(r75L, 2260, 6437));
        var o3U = Sse2.Add(MultiplyAddSse2(r31U, 9633, 11363), MultiplyAddSse2(r75U, 2260, 6437));
        r0 = TPass.Narrow(Sse2.Add(e0L, o3L), Sse2.Add(e0U, o3U));
        r7 = TPass.Narrow(Sse2.Subtract(e0L, o3L), Sse2.Subtract(e0U, o3U));

        var o2L = Sse2.Add(MultiplyAddSse2(r31L, -2259, 9633), MultiplyAddSse2(r75L, -6436, -11362));
        var o2U = Sse2.Add(MultiplyAddSse2(r31U, -2259, 9633), MultiplyAddSse2(r75U, -6436, -11362));
        r1 = TPass.Narrow(Sse2.Add(e1L, o2L), Sse2.Add(e1U, o2U));
        r6 = TPass.Narrow(Sse2.Subtract(e1L, o2L), Sse2.Subtract(e1U, o2U));

        var o1L = Sse2.Add(MultiplyAddSse2(r31L, -11362, 6437), MultiplyAddSse2(r75L, 9633, 2261));
        var o1U = Sse2.Add(MultiplyAddSse2(r31U, -11362, 6437), MultiplyAddSse2(r75U, 9633, 2261));
        r2 = TPass.Narrow(Sse2.Add(e2L, o1L), Sse2.Add(e2U, o1U));
        r5 = TPass.Narrow(Sse2.Subtract(e2L, o1L), Sse2.Subtract(e2U, o1U));

        var o0L = Sse2.Add(MultiplyAddSse2(r31L, -6436, 2260), MultiplyAddSse2(r75L, -11363, 9633));
        var o0U = Sse2.Add(MultiplyAddSse2(r31U, -6436, 2260), MultiplyAddSse2(r75U, -11363, 9633));
        r3 = TPass.Narrow(Sse2.Add(e3L, o0L), Sse2.Add(e3U, o0U));
        r4 = TPass.Narrow(Sse2.Subtract(e3L, o0L), Sse2.Subtract(e3U, o0U));

        Vector128Helper.Transpose(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
        (rows[0], rows[1], rows[2], rows[3]) = (r0, r1, r2, r3);
        (rows[4], rows[5], rows[6], rows[7]) = (r4, r5, r6, r7);
    }

    private static void Transform8Sse2Low(ReadOnlySpan<short> coefficients, ReadOnlySpan<short> factors, Span<byte> samples, int stride)
    {
        ref var coefficient = ref MemoryMarshal.GetReference(coefficients[..64]);
        ref var factor = ref MemoryMarshal.GetReference(factors[..64]);
        var r0 = Sse2.MultiplyLow(Vector128.LoadUnsafe(ref coefficient), Vector128.LoadUnsafe(ref factor));
        var r1 = Sse2.MultiplyLow(Vector128.LoadUnsafe(ref coefficient, 8), Vector128.LoadUnsafe(ref factor, 8));
        var r2 = Sse2.MultiplyLow(Vector128.LoadUnsafe(ref coefficient, 16), Vector128.LoadUnsafe(ref factor, 16));
        var r3 = Sse2.MultiplyLow(Vector128.LoadUnsafe(ref coefficient, 24), Vector128.LoadUnsafe(ref factor, 24));

        // Pass 1: only columns 0..3 of rows 0..3 are non-zero.
        const byte shift1 = ConstantBits - Pass1Bits;
        var half1 = Vector128.Create(1 << (shift1 - 1));
        var r02 = Sse2.UnpackLow(r0, r2);
        var e0 = Sse2.Add(MultiplyAddSse2(r02, 1 << ConstantBits, 10703), half1);
        var e3 = Sse2.Add(MultiplyAddSse2(r02, 1 << ConstantBits, -10703), half1);
        var e1 = Sse2.Add(MultiplyAddSse2(r02, 1 << ConstantBits, 4433), half1);
        var e2 = Sse2.Add(MultiplyAddSse2(r02, 1 << ConstantBits, -4433), half1);

        var r31 = Sse2.UnpackLow(r3, r1);
        var o0 = MultiplyAddSse2(r31, -6436, 2260);
        var o1 = MultiplyAddSse2(r31, -11362, 6437);
        var o2 = MultiplyAddSse2(r31, -2259, 9633);
        var o3 = MultiplyAddSse2(r31, 9633, 11363);

        var c04 = Sse2.PackSignedSaturate(Sse2.ShiftRightArithmetic(Sse2.Add(e0, o3), shift1), Sse2.ShiftRightArithmetic(Sse2.Subtract(e3, o0), shift1));
        var c15 = Sse2.PackSignedSaturate(Sse2.ShiftRightArithmetic(Sse2.Add(e1, o2), shift1), Sse2.ShiftRightArithmetic(Sse2.Subtract(e2, o1), shift1));
        var c26 = Sse2.PackSignedSaturate(Sse2.ShiftRightArithmetic(Sse2.Add(e2, o1), shift1), Sse2.ShiftRightArithmetic(Sse2.Subtract(e1, o2), shift1));
        var c37 = Sse2.PackSignedSaturate(Sse2.ShiftRightArithmetic(Sse2.Add(e3, o0), shift1), Sse2.ShiftRightArithmetic(Sse2.Subtract(e0, o3), shift1));

        var u0 = Sse2.UnpackLow(c04, c15);
        var u1 = Sse2.UnpackHigh(c04, c15);
        var u2 = Sse2.UnpackLow(c26, c37);
        var u3 = Sse2.UnpackHigh(c26, c37);
        var v0 = Sse2.UnpackLow(u0.AsInt32(), u2.AsInt32()).AsInt64();
        var v1 = Sse2.UnpackHigh(u0.AsInt32(), u2.AsInt32()).AsInt64();
        var v2 = Sse2.UnpackLow(u1.AsInt32(), u3.AsInt32()).AsInt64();
        var v3 = Sse2.UnpackHigh(u1.AsInt32(), u3.AsInt32()).AsInt64();
        r0 = Sse2.UnpackLow(v0, v2).AsInt16();
        r1 = Sse2.UnpackHigh(v0, v2).AsInt16();
        r2 = Sse2.UnpackLow(v1, v3).AsInt16();
        r3 = Sse2.UnpackHigh(v1, v3).AsInt16();

        // Pass 2: rows 4..7 are 0, so pack (r0, r2) and (r3, r1) once.
        var r02L = Sse2.UnpackLow(r0, r2);
        var r02U = Sse2.UnpackHigh(r0, r2);
        var e0L = MultiplyAddSse2(r02L, 1 << ConstantBits, 10703);
        var e0U = MultiplyAddSse2(r02U, 1 << ConstantBits, 10703);
        var e3L = MultiplyAddSse2(r02L, 1 << ConstantBits, -10703);
        var e3U = MultiplyAddSse2(r02U, 1 << ConstantBits, -10703);
        var e1L = MultiplyAddSse2(r02L, 1 << ConstantBits, 4433);
        var e1U = MultiplyAddSse2(r02U, 1 << ConstantBits, 4433);
        var e2L = MultiplyAddSse2(r02L, 1 << ConstantBits, -4433);
        var e2U = MultiplyAddSse2(r02U, 1 << ConstantBits, -4433);

        var r31L = Sse2.UnpackLow(r3, r1);
        var r31U = Sse2.UnpackHigh(r3, r1);

        var o3L = MultiplyAddSse2(r31L, 9633, 11363);
        var o3U = MultiplyAddSse2(r31U, 9633, 11363);
        r0 = SecondPass.Narrow(Sse2.Add(e0L, o3L), Sse2.Add(e0U, o3U));
        var r7 = SecondPass.Narrow(Sse2.Subtract(e0L, o3L), Sse2.Subtract(e0U, o3U));

        var o2L = MultiplyAddSse2(r31L, -2259, 9633);
        var o2U = MultiplyAddSse2(r31U, -2259, 9633);
        r1 = SecondPass.Narrow(Sse2.Add(e1L, o2L), Sse2.Add(e1U, o2U));
        var r6 = SecondPass.Narrow(Sse2.Subtract(e1L, o2L), Sse2.Subtract(e1U, o2U));

        var o1L = MultiplyAddSse2(r31L, -11362, 6437);
        var o1U = MultiplyAddSse2(r31U, -11362, 6437);
        r2 = SecondPass.Narrow(Sse2.Add(e2L, o1L), Sse2.Add(e2U, o1U));
        var r5 = SecondPass.Narrow(Sse2.Subtract(e2L, o1L), Sse2.Subtract(e2U, o1U));

        var o0L = MultiplyAddSse2(r31L, -6436, 2260);
        var o0U = MultiplyAddSse2(r31U, -6436, 2260);
        r3 = SecondPass.Narrow(Sse2.Add(e3L, o0L), Sse2.Add(e3U, o0U));
        var r4 = SecondPass.Narrow(Sse2.Subtract(e3L, o0L), Sse2.Subtract(e3U, o0U));

        Vector128Helper.Transpose(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
        StoreRows(r0, r1, r2, r3, r4, r5, r6, r7, samples, stride);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> MultiplyAddSse2(Vector128<short> pairs, [ConstantExpected] short factorA, [ConstantExpected] short factorB)
        => Sse2.MultiplyAddAdjacent(pairs, Vector128.Create((factorB << 16) | (ushort)factorA).AsInt16());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StoreRows(
        Vector128<short> r0, Vector128<short> r1, Vector128<short> r2, Vector128<short> r3,
        Vector128<short> r4, Vector128<short> r5, Vector128<short> r6, Vector128<short> r7,
        Span<byte> samples, int stride)
    {
        // From -128 to 127, and then to 0 to 255.
        var offset = Vector128.Create((byte)128);
        var rows01 = ToSignedBytes(r0, r1) ^ offset;
        var rows23 = ToSignedBytes(r2, r3) ^ offset;
        var rows45 = ToSignedBytes(r4, r5) ^ offset;
        var rows67 = ToSignedBytes(r6, r7) ^ offset;

        ref var sample = ref MemoryMarshal.GetReference(samples);
        var step = (nuint)stride;
        Vector128Helper.StoreLower(rows01, ref sample);
        Vector128Helper.StoreUpper(rows01, ref Unsafe.Add(ref sample, step));
        Vector128Helper.StoreLower(rows23, ref Unsafe.Add(ref sample, 2 * step));
        Vector128Helper.StoreUpper(rows23, ref Unsafe.Add(ref sample, 3 * step));
        Vector128Helper.StoreLower(rows45, ref Unsafe.Add(ref sample, 4 * step));
        Vector128Helper.StoreUpper(rows45, ref Unsafe.Add(ref sample, 5 * step));
        Vector128Helper.StoreLower(rows67, ref Unsafe.Add(ref sample, 6 * step));
        Vector128Helper.StoreUpper(rows67, ref Unsafe.Add(ref sample, 7 * step));
    }

    /// <summary>Which coefficients can be something else than 0, as a constant for the JIT.</summary>
    private interface IFrequencies
    {
        static abstract bool HasHigh { get; }
    }

    private readonly struct AllFrequencies : IFrequencies
    {
        public static bool HasHigh => true;
    }

    private readonly struct LowFrequencies : IFrequencies
    {
        public static bool HasHigh => false;
    }

    [SkipLocalsInit]
    private static void Transform8<TFrequencies>(ReadOnlySpan<short> coefficients, ReadOnlySpan<short> factors, Span<byte> samples, int stride) where TFrequencies : struct, IFrequencies
    {
        ref var coefficient = ref MemoryMarshal.GetReference(coefficients[..64]);
        ref var factor = ref MemoryMarshal.GetReference(factors[..64]);
        Unsafe.SkipInit(out InlineArray8<Vector128<short>> rows);
        rows[0] = Vector128.LoadUnsafe(ref coefficient) * Vector128.LoadUnsafe(ref factor);
        rows[1] = Vector128.LoadUnsafe(ref coefficient, 8) * Vector128.LoadUnsafe(ref factor, 8);
        rows[2] = Vector128.LoadUnsafe(ref coefficient, 16) * Vector128.LoadUnsafe(ref factor, 16);
        rows[3] = Vector128.LoadUnsafe(ref coefficient, 24) * Vector128.LoadUnsafe(ref factor, 24);
        if (TFrequencies.HasHigh)
        {
            rows[4] = Vector128.LoadUnsafe(ref coefficient, 32) * Vector128.LoadUnsafe(ref factor, 32);
            rows[5] = Vector128.LoadUnsafe(ref coefficient, 40) * Vector128.LoadUnsafe(ref factor, 40);
            rows[6] = Vector128.LoadUnsafe(ref coefficient, 48) * Vector128.LoadUnsafe(ref factor, 48);
            rows[7] = Vector128.LoadUnsafe(ref coefficient, 56) * Vector128.LoadUnsafe(ref factor, 56);
        }

        // First all columns, with some more bits for the rows. Without high frequencies, the last four rows are not read, and then the last four
        // columns are 0, which are the rows of the second pass.
        Pass<TFrequencies, FirstPass>(ref rows);
        Pass<TFrequencies, SecondPass>(ref rows);
        StoreRows(rows[0], rows[1], rows[2], rows[3], rows[4], rows[5], rows[6], rows[7], samples, stride);
    }

    /// <summary>How a pass gets back to 16 bits. No sum of a pass, even in a damaged file, needs more than 32 bits, also with the rounding.</summary>
    private interface IPass
    {
        static abstract Vector128<short> Narrow(Vector128<int> lower, Vector128<int> upper);
    }

    private readonly struct FirstPass : IPass
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector128<short> Narrow(Vector128<int> lower, Vector128<int> upper)
            => AdvSimd.IsSupported
                ? AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateUpper(AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateLower(lower, ConstantBits - Pass1Bits), upper, ConstantBits - Pass1Bits)
                : Round(lower, upper, ConstantBits - Pass1Bits);
    }

    /// <summary>Takes the upper 16 bits. <see cref="ToSignedBytes"/> drops the rest of the bits with rounding, which gives the same as one step.</summary>
    private readonly struct SecondPass : IPass
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector128<short> Narrow(Vector128<int> lower, Vector128<int> upper)
            => AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.UnzipOdd(lower.AsInt16(), upper.AsInt16()) : Vector128.NarrowWithSaturation(lower >> 16, upper >> 16);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> ToSignedBytes(Vector128<short> lower, Vector128<short> upper)
    {
        const int shift = ConstantBits + Pass1Bits + 3 - 16;
        if (AdvSimd.IsSupported)
        {
            return AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateUpper(AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateLower(lower, shift), upper, shift).AsByte();
        }
        var half = Vector128.Create((short)(1 << (shift - 1)));
        return Vector128.NarrowWithSaturation((lower + half) >> shift, (upper + half) >> shift).AsByte();
    }

    // The transform of eight columns at once, which then become the rows. The factors are cosines, and sums of them.
    // This is not inlined: the JIT has a limit for the variables of a method, and beyond it, all vectors would stay in memory.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Pass<TFrequencies, TPass>(ref InlineArray8<Vector128<short>> rows) where TFrequencies : struct, IFrequencies where TPass : struct, IPass
    {
        var (r0, r1, r2, r3) = (rows[0], rows[1], rows[2], rows[3]);
        Vector128<short> r4 = default, r5 = default, r6 = default, r7 = default;
        if (TFrequencies.HasHigh)
        {
            (r4, r5, r6, r7) = (rows[4], rows[5], rows[6], rows[7]);
        }

        // The even rows. The sum of two rows needs 17 bits, so it is made after the multiplication by 1.
        var (sumL, sumU) = Vector128Helper.MultiplyAdd(r0, r4, 1 << ConstantBits, 1 << ConstantBits);
        var (differenceL, differenceU) = TFrequencies.HasHigh ? Vector128Helper.MultiplyAdd(r0, r4, 1 << ConstantBits, -(1 << ConstantBits)) : (sumL, sumU);
        var (a2L, a2U) = Vector128Helper.MultiplyAdd(r2, r6, 4433, -10704);
        var (a3L, a3U) = Vector128Helper.MultiplyAdd(r2, r6, 10703, 4433);
        var (e0L, e0U) = (sumL + a3L, sumU + a3U);
        var (e3L, e3U) = (sumL - a3L, sumU - a3U);
        var (e1L, e1U) = (differenceL + a2L, differenceU + a2U);
        var (e2L, e2U) = (differenceL - a2L, differenceU - a2U);

        // The odd rows.
        var (o0L, o0U) = Vector128Helper.MultiplyAdd(r3, r1, -6436, 2260);
        var (o1L, o1U) = Vector128Helper.MultiplyAdd(r3, r1, -11362, 6437);
        var (o2L, o2U) = Vector128Helper.MultiplyAdd(r3, r1, -2259, 9633);
        var (o3L, o3U) = Vector128Helper.MultiplyAdd(r3, r1, 9633, 11363);
        if (TFrequencies.HasHigh)
        {
            var (p0L, p0U) = Vector128Helper.MultiplyAdd(r7, r5, -11363, 9633);
            var (p1L, p1U) = Vector128Helper.MultiplyAdd(r7, r5, 9633, 2261);
            var (p2L, p2U) = Vector128Helper.MultiplyAdd(r7, r5, -6436, -11362);
            var (p3L, p3U) = Vector128Helper.MultiplyAdd(r7, r5, 2260, 6437);
            (o0L, o0U) = (o0L + p0L, o0U + p0U);
            (o1L, o1U) = (o1L + p1L, o1U + p1U);
            (o2L, o2U) = (o2L + p2L, o2U + p2U);
            (o3L, o3U) = (o3L + p3L, o3U + p3U);
        }

        r0 = TPass.Narrow(e0L + o3L, e0U + o3U);
        r7 = TPass.Narrow(e0L - o3L, e0U - o3U);
        r1 = TPass.Narrow(e1L + o2L, e1U + o2U);
        r6 = TPass.Narrow(e1L - o2L, e1U - o2U);
        r2 = TPass.Narrow(e2L + o1L, e2U + o1U);
        r5 = TPass.Narrow(e2L - o1L, e2U - o1U);
        r3 = TPass.Narrow(e3L + o0L, e3U + o0U);
        r4 = TPass.Narrow(e3L - o0L, e3U - o0U);

        Vector128Helper.Transpose(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
        (rows[0], rows[1], rows[2], rows[3]) = (r0, r1, r2, r3);
        (rows[4], rows[5], rows[6], rows[7]) = (r4, r5, r6, r7);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Round(Vector128<int> lower, Vector128<int> upper, [ConstantExpected] int shift)
    {
        var half = Vector128.Create(1 << (shift - 1));
        return Vector128.NarrowWithSaturation((lower + half) >> shift, (upper + half) >> shift);
    }

    private static void Transform4(ReadOnlySpan<short> coefficients, ReadOnlySpan<short> factors, Span<byte> samples, int stride)
    {
        // The row and the column with the index 4 are not used.
        ref var coefficient = ref MemoryMarshal.GetReference(coefficients[..64]);
        ref var factor = ref MemoryMarshal.GetReference(factors[..64]);
        var r0 = Vector128.LoadUnsafe(ref coefficient) * Vector128.LoadUnsafe(ref factor);
        var r1 = Vector128.LoadUnsafe(ref coefficient, 8) * Vector128.LoadUnsafe(ref factor, 8);
        var r2 = Vector128.LoadUnsafe(ref coefficient, 16) * Vector128.LoadUnsafe(ref factor, 16);
        var r3 = Vector128.LoadUnsafe(ref coefficient, 24) * Vector128.LoadUnsafe(ref factor, 24);
        var r5 = Vector128.LoadUnsafe(ref coefficient, 40) * Vector128.LoadUnsafe(ref factor, 40);
        var r6 = Vector128.LoadUnsafe(ref coefficient, 48) * Vector128.LoadUnsafe(ref factor, 48);
        var r7 = Vector128.LoadUnsafe(ref coefficient, 56) * Vector128.LoadUnsafe(ref factor, 56);

        // First all columns, then the four rows, which are the lower halves of the vectors after the first exchange.
        Pass4(ref r0, ref r1, ref r2, ref r3, r5, r6, r7, ConstantBits - Pass1Bits + 1);
        Vector128<short> r4 = default;
        r5 = r6 = r7 = default;
        Vector128Helper.Transpose(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
        Pass4(ref r0, ref r1, ref r2, ref r3, r5, r6, r7, ConstantBits + Pass1Bits + 3 + 1);

        // Four columns to four rows.
        var a = Vector128Helper.ZipLower(r0.AsUInt16(), r2.AsUInt16());
        var b = Vector128Helper.ZipLower(r1.AsUInt16(), r3.AsUInt16());
        var rows = (Vector128.NarrowWithSaturation(Vector128Helper.ZipLower(a, b).AsInt16(), Vector128Helper.ZipUpper(a, b).AsInt16()).AsByte() ^ Vector128.Create((byte)128)).AsUInt32();
        for (var y = 0; y < 4; y++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(samples[(y * stride)..], rows.GetElement(y));
        }
    }

    // The transform of eight columns with eight rows at once, to four rows.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Pass4(ref Vector128<short> r0, ref Vector128<short> r1, ref Vector128<short> r2, ref Vector128<short> r3,
        Vector128<short> r5, Vector128<short> r6, Vector128<short> r7, [ConstantExpected] int shift)
    {
        var evenL = Vector128.WidenLower(r0) << (ConstantBits + 1);
        var evenU = Vector128.WidenUpper(r0) << (ConstantBits + 1);
        var (aL, aU) = Vector128Helper.MultiplyAdd(r2, r6, 15137, -6270);
        var (o0L, o0U) = Vector128Helper.MultiplyAdd(r3, r1, -17799, 8697);
        var (o2L, o2U) = Vector128Helper.MultiplyAdd(r3, r1, 7373, 20995);
        var (p0L, p0U) = Vector128Helper.MultiplyAdd(r7, r5, -1730, 11893);
        var (p2L, p2U) = Vector128Helper.MultiplyAdd(r7, r5, -4176, -4926);
        (o0L, o0U) = (o0L + p0L, o0U + p0U);
        (o2L, o2U) = (o2L + p2L, o2U + p2U);
        r0 = Round(evenL + aL + o2L, evenU + aU + o2U, shift);
        r3 = Round(evenL + aL - o2L, evenU + aU - o2U, shift);
        r1 = Round(evenL - aL + o0L, evenU - aU + o0U, shift);
        r2 = Round(evenL - aL - o0L, evenU - aU - o0U, shift);
    }

    private static void Transform2(ReadOnlySpan<short> coefficients, ReadOnlySpan<short> factors, Span<byte> samples, int stride)
    {
        // The rows and the columns with the indices 2, 4 and 6 are not used.
        ref var coefficient = ref MemoryMarshal.GetReference(coefficients[..64]);
        ref var factor = ref MemoryMarshal.GetReference(factors[..64]);
        var r0 = Vector128.LoadUnsafe(ref coefficient) * Vector128.LoadUnsafe(ref factor);
        var r1 = Vector128.LoadUnsafe(ref coefficient, 8) * Vector128.LoadUnsafe(ref factor, 8);
        var r3 = Vector128.LoadUnsafe(ref coefficient, 24) * Vector128.LoadUnsafe(ref factor, 24);
        var r5 = Vector128.LoadUnsafe(ref coefficient, 40) * Vector128.LoadUnsafe(ref factor, 40);
        var r7 = Vector128.LoadUnsafe(ref coefficient, 56) * Vector128.LoadUnsafe(ref factor, 56);

        // First all columns, then the two rows.
        const int shift = ConstantBits - Pass1Bits + 2;
        var evenL = Vector128.WidenLower(r0) << (ConstantBits + 2);
        var evenU = Vector128.WidenUpper(r0) << (ConstantBits + 2);
        var (oddL, oddU) = Vector128Helper.MultiplyAdd(r3, r1, -10426, 29692);
        var (restL, restU) = Vector128Helper.MultiplyAdd(r7, r5, -5906, 6967);
        (oddL, oddU) = (oddL + restL, oddU + restU);
        var row0 = Round(evenL + oddL, evenU + oddU, shift);
        var row1 = Round(evenL - oddL, evenU - oddU, shift);
        if (Ssse3.IsSupported)
        {
            // Each sum has the other sign, because 1 << 15 is only there as a negative number.
            var plus = Vector128.Create(short.MinValue, -29692, 0, 10426, 0, -6967, 0, 5906);
            var minus = Vector128.Create(short.MinValue, 29692, 0, -10426, 0, 6967, 0, -5906);
            var sums = Ssse3.HorizontalAdd(
                Ssse3.HorizontalAdd(Sse2.MultiplyAddAdjacent(row0, plus), Sse2.MultiplyAddAdjacent(row0, minus)),
                Ssse3.HorizontalAdd(Sse2.MultiplyAddAdjacent(row1, plus), Sse2.MultiplyAddAdjacent(row1, minus)));
            const int lastShift = ConstantBits + Pass1Bits + 3 + 2;
            var values = Round(-sums, default, lastShift);
            var bytes = (Vector128.NarrowWithSaturation(values, values).AsByte() ^ Vector128.Create((byte)128)).AsUInt32().ToScalar();
            BinaryPrimitives.WriteUInt16LittleEndian(samples, (ushort)bytes);
            BinaryPrimitives.WriteUInt16LittleEndian(samples[stride..], (ushort)(bytes >> 16));
            return;
        }
        WriteRow(row0, samples);
        WriteRow(row1, samples[stride..]);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void WriteRow(Vector128<short> row, Span<byte> result)
        {
            const int shift = ConstantBits + Pass1Bits + 3 + 2;
            var even = (row[0] << (ConstantBits + 2)) + (1 << (shift - 1));
            var odd = row[1] * 29692 - row[3] * 10426 + row[5] * 6967 - row[7] * 5906;
            result[1] = ToSample((even - odd) >> shift);
            result[0] = ToSample((even + odd) >> shift);
        }
    }
}
