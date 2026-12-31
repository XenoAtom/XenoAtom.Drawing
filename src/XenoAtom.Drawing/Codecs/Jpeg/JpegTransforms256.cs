// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>The transforms of blocks of 8 × 8 with AVX2.</summary>
/// <remarks>
/// <para>
/// They give the same numbers as <see cref="JpegInverseTransform"/> and <see cref="JpegForwardTransform"/>, which say how they are made.
/// </para>
/// <para>
/// A vector has two rows, and its name says which ones: <c>r04</c> has the row 0 in its lower half, and the row 4 in its upper one. The
/// instructions of AVX2 work on the two halves apart. These orders of the rows need the fewest steps between the halves.
/// </para>
/// </remarks>
internal static class JpegTransforms256
{
    private const int ConstantBits = 13;
    private const int Pass1Bits = 2;

    /// <summary>Makes the samples of a block.</summary>
    /// <param name="coefficients">64 numbers in the order of rows.</param>
    /// <param name="factors">The factor of each one.</param>
    /// <param name="samples">The first row of the result.</param>
    /// <param name="stride">The distance to the next row.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Inverse(ref short coefficients, ref short factors, ref byte samples, nuint stride)
    {
        // First all columns, with some more bits for the rows.
        var r04 = Interleave(LoadRows(ref coefficients, ref factors, 0));
        var r15 = Interleave(LoadRows(ref coefficients, ref factors, 8));
        var r26 = Interleave(LoadRows(ref coefficients, ref factors, 16));
        var r37 = Interleave(LoadRows(ref coefficients, ref factors, 24));
        InversePass(ref r04, ref r15, ref r26, ref r37, ConstantBits - Pass1Bits);

        // Each of them has two numbers of four rows in turn. This makes the columns to rows, again with two rows in turn.
        r04 = Interleave(r04);
        r15 = Interleave(r15);
        r26 = Interleave(r26);
        r37 = Interleave(r37);
        var a0 = Avx2.UnpackLow(r04.AsInt32(), r15.AsInt32()).AsInt64();
        var a1 = Avx2.UnpackHigh(r04.AsInt32(), r15.AsInt32()).AsInt64();
        var a2 = Avx2.UnpackLow(r26.AsInt32(), r37.AsInt32()).AsInt64();
        var a3 = Avx2.UnpackHigh(r26.AsInt32(), r37.AsInt32()).AsInt64();
        r04 = Avx2.UnpackLow(a0, a2).AsInt16();
        r15 = Avx2.UnpackHigh(a0, a2).AsInt16();
        r26 = Avx2.UnpackLow(a1, a3).AsInt16();
        r37 = Avx2.UnpackHigh(a1, a3).AsInt16();
        InversePass(ref r04, ref r15, ref r26, ref r37, ConstantBits + Pass1Bits + 3);
        Transpose(ref r04, ref r15, ref r26, ref r37);

        // From -128 to 127, and then to 0 to 255.
        var offset = Vector256.Create((byte)128);
        var r0145 = Avx2.Xor(Avx2.PackSignedSaturate(r04, r15).AsByte(), offset);
        var r2367 = Avx2.Xor(Avx2.PackSignedSaturate(r26, r37).AsByte(), offset);
        StoreTwo(r0145.GetLower(), ref samples, stride);
        StoreTwo(r2367.GetLower(), ref Unsafe.Add(ref samples, 2 * stride), stride);
        StoreTwo(r0145.GetUpper(), ref Unsafe.Add(ref samples, 4 * stride), stride);
        StoreTwo(r2367.GetUpper(), ref Unsafe.Add(ref samples, 6 * stride), stride);

        // Two rows with a distance of four.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector256<short> LoadRows(ref short coefficients, ref short factors, nuint index)
        {
            var values = Vector256.Create(Vector128.LoadUnsafe(ref coefficients, index), Vector128.LoadUnsafe(ref coefficients, index + 32));
            return Avx2.MultiplyLow(values, Vector256.Create(Vector128.LoadUnsafe(ref factors, index), Vector128.LoadUnsafe(ref factors, index + 32)));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void StoreTwo(Vector128<byte> rows, ref byte target, nuint stride)
        {
            Vector128Helper.StoreLower(rows, ref target);
            Vector128Helper.StoreUpper(rows, ref Unsafe.Add(ref target, stride));
        }
    }

    // The vectors come with the numbers of their two rows in turn. They leave with the first four numbers of both rows in the lower half.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void InversePass(ref Vector256<short> r04, ref Vector256<short> r15, ref Vector256<short> r26, ref Vector256<short> r37, [ConstantExpected] byte shift)
    {
        // The even rows, already with the half for the rounding.
        var half = Vector256.Create(1 << (shift - 1));
        var sum = Avx2.Add(MultiplyAdd(r04, 1 << ConstantBits, 1 << ConstantBits), half);
        var difference = Avx2.Add(MultiplyAdd(r04, 1 << ConstantBits, -(1 << ConstantBits)), half);
        var a2 = MultiplyAdd(r26, 4433, -10704);
        var a3 = MultiplyAdd(r26, 10703, 4433);
        var (e0, e3) = (Avx2.Add(sum, a3), Avx2.Subtract(sum, a3));
        var (e1, e2) = (Avx2.Add(difference, a2), Avx2.Subtract(difference, a2));

        // The odd rows.
        var o0 = Avx2.Add(MultiplyAdd(r15, 2260, 9633), MultiplyAdd(r37, -6436, -11363));
        var o1 = Avx2.Add(MultiplyAdd(r15, 6437, 2261), MultiplyAdd(r37, -11362, 9633));
        var o2 = Avx2.Add(MultiplyAdd(r15, 9633, -11362), MultiplyAdd(r37, -2259, -6436));
        var o3 = Avx2.Add(MultiplyAdd(r15, 11363, 6437), MultiplyAdd(r37, 9633, 2260));

        r04 = Narrow(Avx2.Add(e0, o3), Avx2.Subtract(e3, o0), shift);
        r15 = Narrow(Avx2.Add(e1, o2), Avx2.Subtract(e2, o1), shift);
        r26 = Narrow(Avx2.Add(e2, o1), Avx2.Subtract(e1, o2), shift);
        r37 = Narrow(Avx2.Add(e3, o0), Avx2.Subtract(e0, o3), shift);
    }

    /// <summary>Makes the coefficients of a block, already divided.</summary>
    /// <param name="samples">The first row of the block.</param>
    /// <param name="stride">The distance to the next row.</param>
    /// <param name="offsets">The first of three numbers for each division, in the order of rows.</param>
    /// <param name="reciprocals">The second one.</param>
    /// <param name="scales">The third one.</param>
    /// <param name="coefficients">64 numbers in the order of rows.</param>
    public static void Forward(ref byte samples, nuint stride, ref ushort offsets, ref ushort reciprocals, ref ushort scales, ref short coefficients)
    {
        // The columns of the block as rows, while they are bytes.
        var a0 = Sse2.UnpackLow(Load(ref samples), Load(ref Unsafe.Add(ref samples, 4 * stride)));
        var a1 = Sse2.UnpackLow(Load(ref Unsafe.Add(ref samples, stride)), Load(ref Unsafe.Add(ref samples, 5 * stride)));
        var a2 = Sse2.UnpackLow(Load(ref Unsafe.Add(ref samples, 2 * stride)), Load(ref Unsafe.Add(ref samples, 6 * stride)));
        var a3 = Sse2.UnpackLow(Load(ref Unsafe.Add(ref samples, 3 * stride)), Load(ref Unsafe.Add(ref samples, 7 * stride)));
        var (b0, b1) = (Sse2.UnpackLow(a0, a2), Sse2.UnpackHigh(a0, a2));
        var (b2, b3) = (Sse2.UnpackLow(a1, a3), Sse2.UnpackHigh(a1, a3));
        var r01 = Avx2.ConvertToVector256Int16(Sse2.UnpackLow(b0, b2));
        var r32 = Avx2.ConvertToVector256Int16(SwapHalves(Sse2.UnpackHigh(b0, b2)));
        var r45 = Avx2.ConvertToVector256Int16(Sse2.UnpackLow(b1, b3));
        var r76 = Avx2.ConvertToVector256Int16(SwapHalves(Sse2.UnpackHigh(b1, b3)));

        // First the rows, with some more bits for the columns. The samples count from -128 on, which only the sum of all eight can see.
        ForwardPass(r01, r32, r45, r76, ConstantBits - Pass1Bits, out var r04, out var r15, out var r26, out var r37);
        r04 = Avx2.ShiftLeftLogical(Avx2.Subtract(r04, Vector256.Create(Vector128.Create((short)(8 * 128)), Vector128<short>.Zero)), Pass1Bits);
        r04 = JoinHalves(r04);
        Transpose(ref r04, ref r15, ref r26, ref r37);

        r01 = Avx2.Permute2x128(r04, r15, 0x20);
        r32 = Avx2.Permute2x128(r37, r26, 0x20);
        r45 = Avx2.Permute2x128(r04, r15, 0x31);
        r76 = Avx2.Permute2x128(r37, r26, 0x31);
        ForwardPass(r01, r32, r45, r76, ConstantBits + Pass1Bits, out r04, out r15, out r26, out r37);
        r04 = Avx2.ShiftRightArithmetic(Avx2.Add(r04, Vector256.Create((short)(1 << (Pass1Bits - 1)))), Pass1Bits);
        r15 = JoinHalves(r15);
        r26 = JoinHalves(r26);
        r37 = JoinHalves(r37);

        Divide(Avx2.Permute2x128(r04, r15, 0x20), ref offsets, ref reciprocals, ref scales, 0).StoreUnsafe(ref coefficients);
        Divide(Avx2.Permute2x128(r26, r37, 0x20), ref offsets, ref reciprocals, ref scales, 16).StoreUnsafe(ref coefficients, 16);
        Divide(Avx2.Permute2x128(r04, r15, 0x31), ref offsets, ref reciprocals, ref scales, 32).StoreUnsafe(ref coefficients, 32);
        Divide(Avx2.Permute2x128(r26, r37, 0x31), ref offsets, ref reciprocals, ref scales, 48).StoreUnsafe(ref coefficients, 48);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<byte> Load(ref byte row) => Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<ulong>(ref row)).AsByte();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<byte> SwapHalves(Vector128<byte> value) => Sse2.Shuffle(value.AsInt32(), 0b01_00_11_10).AsByte();

        // As JpegForwardTransform.Divide.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector256<short> Divide(Vector256<short> value, ref ushort offsets, ref ushort reciprocals, ref ushort scales, nuint index)
        {
            var absolute = Avx2.Add(Avx2.Abs(value), Vector256.LoadUnsafe(ref offsets, index));
            var result = Avx2.MultiplyHigh(Avx2.MultiplyHigh(absolute, Vector256.LoadUnsafe(ref reciprocals, index)), Vector256.LoadUnsafe(ref scales, index));
            return Avx2.Sign(result.AsInt16(), value);
        }
    }

    // The rows 0 and 4 are only sums, whose scale is up to the caller. The others leave with the first four numbers of both rows in the lower half.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ForwardPass(Vector256<short> r01, Vector256<short> r32, Vector256<short> r45, Vector256<short> r76, [ConstantExpected] byte shift,
        out Vector256<short> r04, out Vector256<short> r15, out Vector256<short> r26, out Vector256<short> r37)
    {
        var (sum01, sum32) = (Avx2.Add(r01, r76), Avx2.Add(r32, r45));
        var (even01, even32) = (Avx2.Add(sum01, sum32), Avx2.Subtract(sum01, sum32));
        var signs = Vector256.Create(Vector128<short>.One, Vector128<short>.AllBitsSet);
        r04 = Avx2.Add(Avx2.Permute2x128(even01, even01, 0x01), Avx2.Sign(even01, signs));

        var half = Vector256.Create(1 << (shift - 1));
        var even = Interleave(even32);
        r26 = Narrow(Avx2.Add(MultiplyAdd(even, 10703, 4433), half), Avx2.Add(MultiplyAdd(even, 4433, -10704), half), shift);

        var t45 = Interleave(Avx2.Subtract(r32, r45));
        var t76 = Interleave(Avx2.Subtract(r01, r76));
        r15 = Narrow(Sum(t45, t76, 2260, 6437, 11363, 9633, half), Sum(t45, t76, 9633, 2261, 6437, -11362, half), shift);
        r37 = Narrow(Sum(t45, t76, -6436, -11362, 9633, -2259, half), Sum(t45, t76, -11363, 9633, 2260, -6436, half), shift);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector256<int> Sum(Vector256<short> t45, Vector256<short> t76, [ConstantExpected] short factor4, [ConstantExpected] short factor5,
            [ConstantExpected] short factor7, [ConstantExpected] short factor6, Vector256<int> half)
            => Avx2.Add(Avx2.Add(MultiplyAdd(t45, factor4, factor5), MultiplyAdd(t76, factor7, factor6)), half);
    }

    /// <summary>Makes the numbers of two rows come in turn, the first four of each one in the lower half.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<short> Interleave(Vector256<short> rows)
    {
        var order = Vector128.Create((byte)0, 1, 8, 9, 2, 3, 10, 11, 4, 5, 12, 13, 6, 7, 14, 15);
        return Avx2.Shuffle(JoinHalves(rows).AsByte(), Vector256.Create(order, order)).AsInt16();
    }

    /// <summary>Exchanges the two parts of 64 bits in the middle.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<short> JoinHalves(Vector256<short> value) => Avx2.Permute4x64(value.AsInt64(), 0b11_01_10_00).AsInt16();

    /// <summary>Exchanges the rows and the columns of a block.</summary>
    /// <remarks>The vectors come with the first four numbers of both rows in the lower half. They leave with one row in each half.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Transpose(ref Vector256<short> r04, ref Vector256<short> r15, ref Vector256<short> r26, ref Vector256<short> r37)
    {
        var a0 = Avx2.UnpackLow(r04, r15).AsInt32();
        var a1 = Avx2.UnpackHigh(r04, r15).AsInt32();
        var a2 = Avx2.UnpackLow(r26, r37).AsInt32();
        var a3 = Avx2.UnpackHigh(r26, r37).AsInt32();
        var b0 = Avx2.UnpackLow(a0, a2).AsInt64();
        var b1 = Avx2.UnpackHigh(a0, a2).AsInt64();
        var b2 = Avx2.UnpackLow(a1, a3).AsInt64();
        var b3 = Avx2.UnpackHigh(a1, a3).AsInt64();
        r04 = Avx2.UnpackLow(b0, b2).AsInt16();
        r15 = Avx2.UnpackHigh(b0, b2).AsInt16();
        r26 = Avx2.UnpackLow(b1, b3).AsInt16();
        r37 = Avx2.UnpackHigh(b1, b3).AsInt16();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<int> MultiplyAdd(Vector256<short> pairs, [ConstantExpected] short factorA, [ConstantExpected] short factorB)
        => Avx2.MultiplyAddAdjacent(pairs, Vector256.Create((factorB << 16) | (ushort)factorA).AsInt16());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<short> Narrow(Vector256<int> a, Vector256<int> b, [ConstantExpected] byte shift)
        => Avx2.PackSignedSaturate(Avx2.ShiftRightArithmetic(a, shift), Avx2.ShiftRightArithmetic(b, shift));
}
