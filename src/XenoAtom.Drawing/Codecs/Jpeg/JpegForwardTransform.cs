// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>Turns samples into coefficients, and divides them by the factors of a table.</summary>
/// <remarks>The arithmetic is the one of libjpeg, as in <see cref="JpegInverseTransform"/>.</remarks>
internal sealed class JpegForwardTransform
{
    private const int ConstantBits = 13;
    private const int Pass1Bits = 2;

    // For each coefficient three numbers of 16 bits, which make an exact division of two multiplications (Agner Fog, Optimizing subroutines in
    // assembly language, on the division of unsigned integers by a constant).
    private readonly ushort[] _offsets = new ushort[64];
    private readonly ushort[] _reciprocals = new ushort[64];
    private readonly ushort[] _scales = new ushort[64];

    /// <summary>Prepares the divisions.</summary>
    /// <param name="factors">The factors in zigzag order, from 1 to 255.</param>
    public JpegForwardTransform(ReadOnlySpan<byte> factors)
    {
        for (var i = 0; i < 64; i++)
        {
            // The transform gives 8 times the coefficients.
            var divisor = factors[i] * 8;
            var bits = 16 + int.Log2(divisor);
            var (reciprocal, rest) = Math.DivRem(1 << bits, divisor);
            var offset = divisor / 2;
            if (rest == 0)
            {
                reciprocal /= 2;
                bits--;
            }
            else if (rest <= divisor / 2)
            {
                offset++;
            }
            else
            {
                reciprocal++;
            }

            var index = JpegReader.NaturalOrder[i];
            _offsets[index] = (ushort)offset;
            _reciprocals[index] = (ushort)reciprocal;
            _scales[index] = (ushort)(1 << (32 - bits));
        }
    }

    /// <summary>Makes the coefficients of a block.</summary>
    /// <param name="samples">The first row of the block. It has to reach to the end of the last one.</param>
    /// <param name="stride">The distance to the next row.</param>
    /// <param name="coefficients">64 numbers in the order of rows.</param>
    public void Transform(ReadOnlySpan<byte> samples, int stride, Span<short> coefficients)
    {
        ref var sample = ref MemoryMarshal.GetReference(samples[..(7 * stride + 8)]);
        ref var coefficient = ref MemoryMarshal.GetReference(coefficients[..64]);
        var step = (nuint)stride;
        if (Avx2.IsSupported)
        {
            JpegTransforms256.Forward(ref sample, step, ref MemoryMarshal.GetArrayDataReference(_offsets), ref MemoryMarshal.GetArrayDataReference(_reciprocals),
                ref MemoryMarshal.GetArrayDataReference(_scales), ref coefficient);
            return;
        }

        var r0 = Load(ref sample);
        var r1 = Load(ref Unsafe.Add(ref sample, step));
        var r2 = Load(ref Unsafe.Add(ref sample, 2 * step));
        var r3 = Load(ref Unsafe.Add(ref sample, 3 * step));
        var r4 = Load(ref Unsafe.Add(ref sample, 4 * step));
        var r5 = Load(ref Unsafe.Add(ref sample, 5 * step));
        var r6 = Load(ref Unsafe.Add(ref sample, 6 * step));
        var r7 = Load(ref Unsafe.Add(ref sample, 7 * step));

        // First the rows, with some more bits for the columns.
        Vector128Helper.Transpose(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
        Pass(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7, ConstantBits - Pass1Bits);
        r0 <<= Pass1Bits;
        r4 <<= Pass1Bits;
        Vector128Helper.Transpose(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
        Pass(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7, ConstantBits + Pass1Bits);
        var half = Vector128.Create((short)(1 << (Pass1Bits - 1)));
        r0 = (r0 + half) >> Pass1Bits;
        r4 = (r4 + half) >> Pass1Bits;

        Divide(r0, 0).StoreUnsafe(ref coefficient);
        Divide(r1, 8).StoreUnsafe(ref coefficient, 8);
        Divide(r2, 16).StoreUnsafe(ref coefficient, 16);
        Divide(r3, 24).StoreUnsafe(ref coefficient, 24);
        Divide(r4, 32).StoreUnsafe(ref coefficient, 32);
        Divide(r5, 40).StoreUnsafe(ref coefficient, 40);
        Divide(r6, 48).StoreUnsafe(ref coefficient, 48);
        Divide(r7, 56).StoreUnsafe(ref coefficient, 56);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<short> Load(ref byte row) => Vector128.WidenLower(Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<ulong>(ref row)).AsByte()).AsInt16() - Vector128.Create((short)128);
    }

    /// <summary>Divides by 8 times the factors, with rounding to the nearest number, and away from 0 in the middle.</summary>
    /// <param name="value">Eight numbers.</param>
    /// <param name="index">The index of the first one in the order of rows.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Vector128<short> Divide(Vector128<short> value, int index)
    {
        var sign = value >> 15;
        var absolute = ((value ^ sign) - sign).AsUInt16() + Load(_offsets, index);
        var result = Vector128Helper.MultiplyHigh(Vector128Helper.MultiplyHigh(absolute, Load(_reciprocals, index)), Load(_scales, index));
        return (result.AsInt16() ^ sign) - sign;

        // Without spans: the JIT has a limit for what it puts into one method, and beyond it, they would be calls.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<ushort> Load(ushort[] numbers, int index)
        {
            Debug.Assert(numbers.Length == 64 && index is >= 0 and <= 56);
            return Vector128.LoadUnsafe(ref MemoryMarshal.GetArrayDataReference(numbers), (nuint)index);
        }
    }

    // The transform of eight columns at once. The rows 0 and 4 are only sums, whose scale is up to the caller. The factors are those of the inverse.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Pass(ref Vector128<short> r0, ref Vector128<short> r1, ref Vector128<short> r2, ref Vector128<short> r3,
        ref Vector128<short> r4, ref Vector128<short> r5, ref Vector128<short> r6, ref Vector128<short> r7, [ConstantExpected] int shift)
    {
        var (sum0, sum1, sum2, sum3) = (r0 + r7, r1 + r6, r2 + r5, r3 + r4);
        var (t7, t6, t5, t4) = (r0 - r7, r1 - r6, r2 - r5, r3 - r4);
        var (even0, even1, even2, even3) = (sum0 + sum3, sum1 + sum2, sum1 - sum2, sum0 - sum3);
        r0 = even0 + even1;
        r4 = even0 - even1;
        r2 = Sum(even3, even2, 10703, 4433, shift);
        r6 = Sum(even3, even2, 4433, -10704, shift);
        r7 = Sum4(t4, t5, t6, t7, -11363, 9633, -6436, 2260, shift);
        r5 = Sum4(t4, t5, t6, t7, 9633, 2261, -11362, 6437, shift);
        r3 = Sum4(t4, t5, t6, t7, -6436, -11362, -2259, 9633, shift);
        r1 = Sum4(t4, t5, t6, t7, 2260, 6437, 9633, 11363, shift);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<short> Sum(Vector128<short> a, Vector128<short> b, [ConstantExpected] short factorA, [ConstantExpected] short factorB, [ConstantExpected] int shift)
        {
            var (lower, upper) = Vector128Helper.MultiplyAdd(a, b, factorA, factorB);
            return Round(lower, upper, shift);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<short> Sum4(Vector128<short> a, Vector128<short> b, Vector128<short> c, Vector128<short> d,
            [ConstantExpected] short factorA, [ConstantExpected] short factorB, [ConstantExpected] short factorC, [ConstantExpected] short factorD, [ConstantExpected] int shift)
        {
            var (lower, upper) = Vector128Helper.MultiplyAdd(a, b, factorA, factorB);
            var (lower2, upper2) = Vector128Helper.MultiplyAdd(c, d, factorC, factorD);
            return Round(lower + lower2, upper + upper2, shift);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<short> Round(Vector128<int> lower, Vector128<int> upper, [ConstantExpected] int shift)
        {
            var half = Vector128.Create(1 << (shift - 1));
            return Vector128Helper.NarrowFitting((lower + half) >> shift, (upper + half) >> shift);
        }
    }
}
