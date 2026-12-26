// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>Turns the coefficients of VP8 into differences, and adds them to the pixels that were guessed.</summary>
/// <remarks>
/// The results are those of RFC 6386, bit by bit, as long as the numbers fit into 16 bits. This is so in all files of an encoder. In others, the
/// numbers lose their upper bits, in the same way on all computers. The rows of pixels have the distance <see cref="Vp8Predictor.Stride"/>.
/// </remarks>
internal static class Vp8Transform
{
    // √2 · cos(π / 8) − 1 and √2 · sin(π / 8), with 16 bits after the point
    private const short CosineRest = 20091;
    private const int Sine = 35468;

    /// <summary>Adds a block that has only its first coefficient.</summary>
    public static void AddConstant(int coefficient, ref byte pixels)
    {
        var difference = Vector128.Create((short)((coefficient + 4) >> 3));
        for (var y = 0; y < 4; y++)
        {
            ref var row = ref Unsafe.Add(ref pixels, y * Vp8Predictor.Stride);
            var values = Vector128.WidenLower(Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<uint>(ref row)).AsByte()).AsInt16() + difference;
            Unsafe.WriteUnaligned(ref row, Vector128Helper.NarrowToBytes(values, values).AsUInt32().ToScalar());
        }
    }

    /// <summary>Adds a block of 4 × 4 pixels.</summary>
    /// <param name="block">Its 16 coefficients in the order of rows.</param>
    /// <param name="pixels">Its first pixel.</param>
    public static void Add(ref short block, ref byte pixels)
    {
        var (r0, r1, r2, r3) = (LoadRow(ref block, 0), LoadRow(ref block, 4), LoadRow(ref block, 8), LoadRow(ref block, 12));
        Transform(ref r0, ref r1, ref r2, ref r3);
        Transpose(ref r0, ref r1, ref r2, ref r3);
        r0 += Vector128.Create((short)4);
        Transform(ref r0, ref r1, ref r2, ref r3);
        Transpose(ref r0, ref r1, ref r2, ref r3);

        ref var row1 = ref Unsafe.Add(ref pixels, Vp8Predictor.Stride);
        ref var row2 = ref Unsafe.Add(ref row1, Vp8Predictor.Stride);
        ref var row3 = ref Unsafe.Add(ref row2, Vp8Predictor.Stride);
        var upper = Vector128.WidenLower(Vector128.Create(Unsafe.ReadUnaligned<uint>(ref pixels), Unsafe.ReadUnaligned<uint>(ref row1), 0, 0).AsByte()).AsInt16();
        var lower = Vector128.WidenLower(Vector128.Create(Unsafe.ReadUnaligned<uint>(ref row2), Unsafe.ReadUnaligned<uint>(ref row3), 0, 0).AsByte()).AsInt16();
        upper += Vector128Helper.ZipLower(r0.AsUInt64(), r1.AsUInt64()).AsInt16() >> 3;
        lower += Vector128Helper.ZipLower(r2.AsUInt64(), r3.AsUInt64()).AsInt16() >> 3;
        var rows = Vector128Helper.NarrowToBytes(upper, lower).AsUInt32();
        Unsafe.WriteUnaligned(ref pixels, rows.ToScalar());
        Unsafe.WriteUnaligned(ref row1, rows.GetElement(1));
        Unsafe.WriteUnaligned(ref row2, rows.GetElement(2));
        Unsafe.WriteUnaligned(ref row3, rows.GetElement(3));

        static Vector128<short> LoadRow(ref short block, int index) => Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<ulong>(ref Unsafe.As<short, byte>(ref Unsafe.Add(ref block, index)))).AsInt16();

        // Exchanges rows and columns. Only the first four numbers of each row count.
        static void Transpose(ref Vector128<short> r0, ref Vector128<short> r1, ref Vector128<short> r2, ref Vector128<short> r3)
        {
            var a = Vector128Helper.ZipLower(r0.AsUInt16(), r1.AsUInt16()).AsUInt32();
            var b = Vector128Helper.ZipLower(r2.AsUInt16(), r3.AsUInt16()).AsUInt32();
            var (lower, upper) = (Vector128Helper.ZipLower(a, b), Vector128Helper.ZipUpper(a, b));
            r0 = lower.AsInt16();
            r1 = Vector128Helper.ZipUpper(lower.AsUInt64(), lower.AsUInt64()).AsInt16();
            r2 = upper.AsInt16();
            r3 = Vector128Helper.ZipUpper(upper.AsUInt64(), upper.AsUInt64()).AsInt16();
        }
    }

    /// <summary>Adds two blocks side by side.</summary>
    /// <param name="blocks">The 16 coefficients of the left block, and then those of the right one.</param>
    /// <param name="pixels">The first pixel of the left one.</param>
    public static void AddPair(ref short blocks, ref byte pixels)
    {
        // The rows of both blocks beside each other
        var (left0, left1) = (Vector128.LoadUnsafe(ref blocks).AsUInt64(), Vector128.LoadUnsafe(ref blocks, 8).AsUInt64());
        var (right0, right1) = (Vector128.LoadUnsafe(ref blocks, 16).AsUInt64(), Vector128.LoadUnsafe(ref blocks, 24).AsUInt64());
        var r0 = Vector128Helper.ZipLower(left0, right0).AsInt16();
        var r1 = Vector128Helper.ZipUpper(left0, right0).AsInt16();
        var r2 = Vector128Helper.ZipLower(left1, right1).AsInt16();
        var r3 = Vector128Helper.ZipUpper(left1, right1).AsInt16();
        Transform(ref r0, ref r1, ref r2, ref r3);
        Transpose(ref r0, ref r1, ref r2, ref r3);
        r0 += Vector128.Create((short)4);
        Transform(ref r0, ref r1, ref r2, ref r3);
        Transpose(ref r0, ref r1, ref r2, ref r3);
        AddRows(ref pixels, r0, r1);
        AddRows(ref Unsafe.Add(ref pixels, 2 * Vp8Predictor.Stride), r2, r3);

        // Exchanges rows and columns in both halves.
        static void Transpose(ref Vector128<short> r0, ref Vector128<short> r1, ref Vector128<short> r2, ref Vector128<short> r3)
        {
            var a0 = Vector128Helper.ZipLower(r0.AsUInt16(), r1.AsUInt16()).AsUInt32();
            var a1 = Vector128Helper.ZipUpper(r0.AsUInt16(), r1.AsUInt16()).AsUInt32();
            var b0 = Vector128Helper.ZipLower(r2.AsUInt16(), r3.AsUInt16()).AsUInt32();
            var b1 = Vector128Helper.ZipUpper(r2.AsUInt16(), r3.AsUInt16()).AsUInt32();
            var (left0, left1) = (Vector128Helper.ZipLower(a0, b0).AsUInt64(), Vector128Helper.ZipUpper(a0, b0).AsUInt64());
            var (right0, right1) = (Vector128Helper.ZipLower(a1, b1).AsUInt64(), Vector128Helper.ZipUpper(a1, b1).AsUInt64());
            r0 = Vector128Helper.ZipLower(left0, right0).AsInt16();
            r1 = Vector128Helper.ZipUpper(left0, right0).AsInt16();
            r2 = Vector128Helper.ZipLower(left1, right1).AsInt16();
            r3 = Vector128Helper.ZipUpper(left1, right1).AsInt16();
        }

        static void AddRows(ref byte pixels, Vector128<short> row0, Vector128<short> row1)
        {
            ref var next = ref Unsafe.Add(ref pixels, Vp8Predictor.Stride);
            var bytes = Vector128.Create(Unsafe.ReadUnaligned<ulong>(ref pixels), Unsafe.ReadUnaligned<ulong>(ref next)).AsByte();
            bytes = Vector128Helper.NarrowToBytes(Vector128.WidenLower(bytes).AsInt16() + (row0 >> 3), Vector128.WidenUpper(bytes).AsInt16() + (row1 >> 3));
            Vector128Helper.StoreLower(bytes, ref pixels);
            Vector128Helper.StoreUpper(bytes, ref next);
        }
    }

    // One of the two passes, for each column
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Transform(ref Vector128<short> r0, ref Vector128<short> r1, ref Vector128<short> r2, ref Vector128<short> r3)
    {
        var (a, b) = (r0 + r2, r0 - r2);
        var c = MultiplyBySine(r1) - r3 - Vector128Helper.MultiplyHigh(r3, CosineRest);
        var d = r1 + Vector128Helper.MultiplyHigh(r1, CosineRest) + MultiplyBySine(r3);
        (r0, r1, r2, r3) = (a + d, b + c, b - c, a - d);

        // The factor is too large for a signed number. One instruction doubles the product, and for the other, the rest to 1 is added.
        static Vector128<short> MultiplyBySine(Vector128<short> value)
            => AdvSimd.IsSupported ? AdvSimd.MultiplyDoublingSaturateHigh(value, Vector128.Create((short)(Sine / 2)))
                : Sse2.IsSupported ? Sse2.MultiplyHigh(value, Vector128.Create(unchecked((short)Sine))) + value
                : Vector128.Narrow(Vector128.WidenLower(value) * Sine >> 16, Vector128.WidenUpper(value) * Sine >> 16);
    }

    /// <summary>Spreads the block that has the first coefficients of the other 16 blocks of a macroblock.</summary>
    /// <param name="block">Its coefficients.</param>
    /// <param name="coefficients">The coefficients of all blocks, 16 for each. The first ones are written.</param>
    public static void SpreadFirst(ReadOnlySpan<short> block, Span<short> coefficients)
    {
        Span<int> rows = stackalloc int[16];
        for (var x = 0; x < 4; x++)
        {
            var (a, b) = (block[x] + block[12 + x], block[4 + x] + block[8 + x]);
            var (c, d) = (block[4 + x] - block[8 + x], block[x] - block[12 + x]);
            (rows[x], rows[4 + x], rows[8 + x], rows[12 + x]) = (a + b, c + d, a - b, d - c);
        }
        for (var y = 0; y < 4; y++)
        {
            var row = rows.Slice(y * 4, 4);
            var (a, b) = (row[0] + row[3] + 3, row[1] + row[2]);
            var (c, d) = (row[1] - row[2], row[0] - row[3] + 3);
            var target = coefficients.Slice(y * 64, 64);
            (target[0], target[16], target[32], target[48]) = ((short)((a + b) >> 3), (short)((c + d) >> 3), (short)((a - b) >> 3), (short)((d - c) >> 3));
        }
    }
}
