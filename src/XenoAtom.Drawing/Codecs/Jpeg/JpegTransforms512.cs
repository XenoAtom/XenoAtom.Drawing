// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>The inverse transform of two horizontally adjacent blocks of 8 × 8 with AVX-512 BW.</summary>
/// <remarks>
/// <para>
/// It performs the exact same arithmetic as <see cref="JpegTransforms256.Inverse"/> on two blocks at once: the lower 256-bit lane holds the
/// first block and the upper 256-bit lane holds the second block. Every instruction operates within its 256-bit (or 128-bit) lane, so both
/// blocks produce bit-identical samples to two calls of <see cref="JpegTransforms256.Inverse"/>.
/// </para>
/// </remarks>
internal static class JpegTransforms512
{
    private const int ConstantBits = 13;
    private const int Pass1Bits = 2;

    /// <summary>Makes the samples of two horizontally adjacent 8 × 8 blocks.</summary>
    /// <param name="first">64 coefficients of the left block, in the order of rows.</param>
    /// <param name="second">64 coefficients of the right block, in the order of rows.</param>
    /// <param name="factors">The 64 quantization factors shared by both blocks.</param>
    /// <param name="samples">The first row of the left block. Each row writes 16 contiguous bytes.</param>
    /// <param name="stride">The distance to the next row.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void InverseTwo(ref short first, ref short second, ref short factors, ref byte samples, nuint stride)
    {
        var r04 = Interleave(LoadRows(ref first, ref second, ref factors, 0));
        var r15 = Interleave(LoadRows(ref first, ref second, ref factors, 8));
        var r26 = Interleave(LoadRows(ref first, ref second, ref factors, 16));
        var r37 = Interleave(LoadRows(ref first, ref second, ref factors, 24));
        InversePass(ref r04, ref r15, ref r26, ref r37, ConstantBits - Pass1Bits);

        r04 = Interleave(r04);
        r15 = Interleave(r15);
        r26 = Interleave(r26);
        r37 = Interleave(r37);
        var a0 = Avx512F.UnpackLow(r04.AsInt32(), r15.AsInt32()).AsInt64();
        var a1 = Avx512F.UnpackHigh(r04.AsInt32(), r15.AsInt32()).AsInt64();
        var a2 = Avx512F.UnpackLow(r26.AsInt32(), r37.AsInt32()).AsInt64();
        var a3 = Avx512F.UnpackHigh(r26.AsInt32(), r37.AsInt32()).AsInt64();
        r04 = Avx512F.UnpackLow(a0, a2).AsInt16();
        r15 = Avx512F.UnpackHigh(a0, a2).AsInt16();
        r26 = Avx512F.UnpackLow(a1, a3).AsInt16();
        r37 = Avx512F.UnpackHigh(a1, a3).AsInt16();
        InversePass(ref r04, ref r15, ref r26, ref r37, ConstantBits + Pass1Bits + 3);
        Transpose(ref r04, ref r15, ref r26, ref r37);

        // From -128 to 127, and then to 0 to 255. Each 256-bit half holds four rows of one block; interleave 64-bit rows from both blocks
        // to store 16 contiguous bytes per row.
        var offset = Vector512.Create((byte)128);
        var r0145 = Avx512BW.PackSignedSaturate(r04, r15).AsByte() ^ offset;
        var r2367 = Avx512BW.PackSignedSaturate(r26, r37).AsByte() ^ offset;

        var left0145 = r0145.GetLower().AsUInt64();
        var right0145 = r0145.GetUpper().AsUInt64();
        var rows04 = Avx2.UnpackLow(left0145, right0145).AsByte();
        var rows15 = Avx2.UnpackHigh(left0145, right0145).AsByte();
        rows04.GetLower().StoreUnsafe(ref samples);
        rows15.GetLower().StoreUnsafe(ref Unsafe.Add(ref samples, stride));
        rows04.GetUpper().StoreUnsafe(ref Unsafe.Add(ref samples, 4 * stride));
        rows15.GetUpper().StoreUnsafe(ref Unsafe.Add(ref samples, 5 * stride));

        var left2367 = r2367.GetLower().AsUInt64();
        var right2367 = r2367.GetUpper().AsUInt64();
        var rows26 = Avx2.UnpackLow(left2367, right2367).AsByte();
        var rows37 = Avx2.UnpackHigh(left2367, right2367).AsByte();
        rows26.GetLower().StoreUnsafe(ref Unsafe.Add(ref samples, 2 * stride));
        rows37.GetLower().StoreUnsafe(ref Unsafe.Add(ref samples, 3 * stride));
        rows26.GetUpper().StoreUnsafe(ref Unsafe.Add(ref samples, 6 * stride));
        rows37.GetUpper().StoreUnsafe(ref Unsafe.Add(ref samples, 7 * stride));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector512<short> LoadRows(ref short first, ref short second, ref short factors, nuint index)
        {
            var a = Vector256.Create(Vector128.LoadUnsafe(ref first, index), Vector128.LoadUnsafe(ref first, index + 32));
            var b = Vector256.Create(Vector128.LoadUnsafe(ref second, index), Vector128.LoadUnsafe(ref second, index + 32));
            var f = Vector256.Create(Vector128.LoadUnsafe(ref factors, index), Vector128.LoadUnsafe(ref factors, index + 32));
            return Avx512BW.MultiplyLow(Vector512.Create(a, b), Vector512.Create(f, f));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void InversePass(ref Vector512<short> r04, ref Vector512<short> r15, ref Vector512<short> r26, ref Vector512<short> r37, [ConstantExpected] byte shift)
    {
        var half = Vector512.Create(1 << (shift - 1));
        var sum = Avx512F.Add(MultiplyAdd(r04, 1 << ConstantBits, 1 << ConstantBits), half);
        var difference = Avx512F.Add(MultiplyAdd(r04, 1 << ConstantBits, -(1 << ConstantBits)), half);
        var a2 = MultiplyAdd(r26, 4433, -10704);
        var a3 = MultiplyAdd(r26, 10703, 4433);
        var (e0, e3) = (Avx512F.Add(sum, a3), Avx512F.Subtract(sum, a3));
        var (e1, e2) = (Avx512F.Add(difference, a2), Avx512F.Subtract(difference, a2));

        var o0 = Avx512F.Add(MultiplyAdd(r15, 2260, 9633), MultiplyAdd(r37, -6436, -11363));
        var o1 = Avx512F.Add(MultiplyAdd(r15, 6437, 2261), MultiplyAdd(r37, -11362, 9633));
        var o2 = Avx512F.Add(MultiplyAdd(r15, 9633, -11362), MultiplyAdd(r37, -2259, -6436));
        var o3 = Avx512F.Add(MultiplyAdd(r15, 11363, 6437), MultiplyAdd(r37, 9633, 2260));

        r04 = Narrow(Avx512F.Add(e0, o3), Avx512F.Subtract(e3, o0), shift);
        r15 = Narrow(Avx512F.Add(e1, o2), Avx512F.Subtract(e2, o1), shift);
        r26 = Narrow(Avx512F.Add(e2, o1), Avx512F.Subtract(e1, o2), shift);
        r37 = Narrow(Avx512F.Add(e3, o0), Avx512F.Subtract(e0, o3), shift);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<short> Interleave(Vector512<short> rows)
    {
        var order = Vector128.Create((byte)0, 1, 8, 9, 2, 3, 10, 11, 4, 5, 12, 13, 6, 7, 14, 15);
        var order256 = Vector256.Create(order, order);
        return Avx512BW.Shuffle(JoinHalves(rows).AsByte(), Vector512.Create(order256, order256)).AsInt16();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<short> JoinHalves(Vector512<short> value) => Avx512F.Permute4x64(value.AsInt64(), 0b11_01_10_00).AsInt16();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Transpose(ref Vector512<short> r04, ref Vector512<short> r15, ref Vector512<short> r26, ref Vector512<short> r37)
    {
        var a0 = Avx512BW.UnpackLow(r04, r15).AsInt32();
        var a1 = Avx512BW.UnpackHigh(r04, r15).AsInt32();
        var a2 = Avx512BW.UnpackLow(r26, r37).AsInt32();
        var a3 = Avx512BW.UnpackHigh(r26, r37).AsInt32();
        var b0 = Avx512F.UnpackLow(a0, a2).AsInt64();
        var b1 = Avx512F.UnpackHigh(a0, a2).AsInt64();
        var b2 = Avx512F.UnpackLow(a1, a3).AsInt64();
        var b3 = Avx512F.UnpackHigh(a1, a3).AsInt64();
        r04 = Avx512F.UnpackLow(b0, b2).AsInt16();
        r15 = Avx512F.UnpackHigh(b0, b2).AsInt16();
        r26 = Avx512F.UnpackLow(b1, b3).AsInt16();
        r37 = Avx512F.UnpackHigh(b1, b3).AsInt16();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<int> MultiplyAdd(Vector512<short> pairs, [ConstantExpected] short factorA, [ConstantExpected] short factorB)
        => Avx512BW.MultiplyAddAdjacent(pairs, Vector512.Create((factorB << 16) | (ushort)factorA).AsInt16());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector512<short> Narrow(Vector512<int> a, Vector512<int> b, [ConstantExpected] byte shift)
        => Avx512BW.PackSignedSaturate(Avx512F.ShiftRightArithmetic(a, shift), Avx512F.ShiftRightArithmetic(b, shift));
}
