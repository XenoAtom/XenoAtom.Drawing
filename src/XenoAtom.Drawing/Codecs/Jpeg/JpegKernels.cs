// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>Brings rows of samples to the width of the image and makes colors of them, and the other way round.</summary>
/// <remarks>
/// All results are those of libjpeg, bit by bit. Rows that get wider or higher have one more sample at each end: the sample i is at i + 1. At the
/// ends of the image, these are copies of the first and the last one.
/// </remarks>
internal static class JpegKernels
{
    /// <summary>Doubles the width. Each new sample is made of 3/4 of the nearest one, and 1/4 of the next one.</summary>
    public static void DoubleWidth(ReadOnlySpan<byte> source, Span<byte> target)
    {
        var width = source.Length - 2;
        target = target[..(2 * width)];
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(target);
        var x = 0;
        if (Avx512BW.IsSupported && BitConverter.IsLittleEndian && width >= 32)
        {
            var one = Vector512<ushort>.One;
            var two = Vector512.Create((ushort)2);
            for (; x + 32 <= width; x += 32)
            {
                var before = Avx512BW.ConvertToVector512UInt16(Vector256.LoadUnsafe(ref from, (nuint)x));
                var near = Avx512BW.ConvertToVector512UInt16(Vector256.LoadUnsafe(ref from, (nuint)x + 1));
                var after = Avx512BW.ConvertToVector512UInt16(Vector256.LoadUnsafe(ref from, (nuint)x + 2));
                var triple = near + (near << 1);
                var left = (triple + before + one) >>> 2;
                var right = (triple + after + two) >>> 2;
                (left | (right << 8)).AsByte().StoreUnsafe(ref to, (nuint)(2 * x));
            }
        }
        if (Avx2.IsSupported && BitConverter.IsLittleEndian && width - x >= 16)
        {
            var one = Vector256<ushort>.One;
            var two = Vector256.Create((ushort)2);
            for (; x + 16 <= width; x += 16)
            {
                var before = Avx2.ConvertToVector256Int16(Vector128.LoadUnsafe(ref from, (nuint)x)).AsUInt16();
                var near = Avx2.ConvertToVector256Int16(Vector128.LoadUnsafe(ref from, (nuint)x + 1)).AsUInt16();
                var after = Avx2.ConvertToVector256Int16(Vector128.LoadUnsafe(ref from, (nuint)x + 2)).AsUInt16();
                var triple = Avx2.Add(near, Avx2.ShiftLeftLogical(near, 1));
                var left = Avx2.ShiftRightLogical(Avx2.Add(Avx2.Add(triple, before), one), 2);
                var right = Avx2.ShiftRightLogical(Avx2.Add(Avx2.Add(triple, after), two), 2);
                Avx2.Or(left, Avx2.ShiftLeftLogical(right, 8)).AsByte().StoreUnsafe(ref to, (nuint)(2 * x));
            }
        }
        if (Vector128.IsHardwareAccelerated)
        {
            for (; x + 16 <= width; x += 16)
            {
                var before = Vector128.LoadUnsafe(ref from, (nuint)x);
                var near = Vector128.LoadUnsafe(ref from, (nuint)x + 1);
                var after = Vector128.LoadUnsafe(ref from, (nuint)x + 2);
                var (left0, left1) = TripleAndAdd(near, before);
                var (right0, right1) = TripleAndAdd(near, after);
                var two = Vector128.Create((ushort)2);
                var left = Vector128Helper.NarrowFitting((left0 + Vector128<ushort>.One) >>> 2, (left1 + Vector128<ushort>.One) >>> 2);
                var right = Vector128Helper.NarrowFitting((right0 + two) >>> 2, (right1 + two) >>> 2);
                Vector128Helper.ZipLower(left, right).StoreUnsafe(ref to, (nuint)(2 * x));
                Vector128Helper.ZipUpper(left, right).StoreUnsafe(ref to, (nuint)(2 * x + 16));
            }
        }
        for (; x < width; x++)
        {
            var near = 3 * source[x + 1];
            target[2 * x] = (byte)((near + source[x] + 1) >> 2);
            target[2 * x + 1] = (byte)((near + source[x + 2] + 2) >> 2);
        }
    }

    /// <summary>Makes one of the two rows between which a row of samples is, when only the height doubles.</summary>
    /// <param name="near">The nearest row.</param>
    /// <param name="far">The row after it, or the one before it.</param>
    /// <param name="isUpper">Whether the row before it is the far one.</param>
    /// <param name="target">The new row.</param>
    public static void DoubleHeight(ReadOnlySpan<byte> near, ReadOnlySpan<byte> far, bool isUpper, Span<byte> target)
    {
        var width = near.Length - 2;
        far = far[..near.Length];
        target = target[..width];
        var round = isUpper ? 1 : 2;
        var x = 0;
        if (Avx512BW.IsSupported && width >= 32)
        {
            ref var fromNear = ref MemoryMarshal.GetReference(near);
            ref var fromFar = ref MemoryMarshal.GetReference(far);
            ref var to = ref MemoryMarshal.GetReference(target);
            var rounds = Vector512.Create((ushort)round);
            for (; x <= width - 32; x += 32)
            {
                var a = Avx512BW.ConvertToVector512UInt16(Vector256.LoadUnsafe(ref fromNear, (nuint)x + 1));
                var b = Avx512BW.ConvertToVector512UInt16(Vector256.LoadUnsafe(ref fromFar, (nuint)x + 1));
                var sum = (a + (a << 1) + b + rounds) >>> 2;
                Avx512BW.ConvertToVector256Byte(sum).StoreUnsafe(ref to, (nuint)x);
            }
        }
        if (Avx2.IsSupported && width - x >= 32)
        {
            ref var fromNear = ref MemoryMarshal.GetReference(near);
            ref var fromFar = ref MemoryMarshal.GetReference(far);
            ref var to = ref MemoryMarshal.GetReference(target);
            var rounds = Vector256.Create((ushort)round);
            for (; x <= width - 32; x += 32)
            {
                var a0 = Avx2.ConvertToVector256Int16(Vector128.LoadUnsafe(ref fromNear, (nuint)x + 1)).AsUInt16();
                var b0 = Avx2.ConvertToVector256Int16(Vector128.LoadUnsafe(ref fromFar, (nuint)x + 1)).AsUInt16();
                var a1 = Avx2.ConvertToVector256Int16(Vector128.LoadUnsafe(ref fromNear, (nuint)x + 17)).AsUInt16();
                var b1 = Avx2.ConvertToVector256Int16(Vector128.LoadUnsafe(ref fromFar, (nuint)x + 17)).AsUInt16();
                var r0 = Avx2.ShiftRightLogical(Avx2.Add(Avx2.Add(Avx2.Add(a0, Avx2.ShiftLeftLogical(a0, 1)), b0), rounds), 2).AsInt16();
                var r1 = Avx2.ShiftRightLogical(Avx2.Add(Avx2.Add(Avx2.Add(a1, Avx2.ShiftLeftLogical(a1, 1)), b1), rounds), 2).AsInt16();
                Avx2.Permute4x64(Avx2.PackUnsignedSaturate(r0, r1).AsUInt64(), 0b11_01_10_00).AsByte().StoreUnsafe(ref to, (nuint)x);
            }
        }
        if (Vector128.IsHardwareAccelerated)
        {
            var rounds = Vector128.Create((ushort)round);
            for (; x <= width - 16; x += 16)
            {
                var a = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(near), (nuint)x + 1);
                var b = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(far), (nuint)x + 1);
                var (lower, upper) = TripleAndAdd(a, b);
                Vector128Helper.NarrowFitting((lower + rounds) >>> 2, (upper + rounds) >>> 2).StoreUnsafe(ref MemoryMarshal.GetReference(target), (nuint)x);
            }
        }
        for (; x < width; x++)
        {
            target[x] = (byte)((3 * near[x + 1] + far[x + 1] + round) >> 2);
        }
    }

    /// <summary>Doubles the width, and makes one of the two rows between which a row of samples is.</summary>
    /// <param name="near">The nearest row.</param>
    /// <param name="far">The row after it, or the one before it.</param>
    /// <param name="target">The new row.</param>
    public static void DoubleBoth(ReadOnlySpan<byte> near, ReadOnlySpan<byte> far, Span<byte> target)
    {
        var width = near.Length - 2;
        far = far[..near.Length];
        target = target[..(2 * width)];
        var x = 0;
        if (Vector128.IsHardwareAccelerated && width >= 16)
        {
            ref var from = ref MemoryMarshal.GetReference(near);
            ref var fromFar = ref MemoryMarshal.GetReference(far);
            ref var to = ref MemoryMarshal.GetReference(target);

            // Compute S[j] = 3 * near[j] + far[j] ONCE per chroma sample, shifting neighbors across chunk boundaries.
            if (Avx512BW.IsSupported && BitConverter.IsLittleEndian && width >= 32)
            {
                x = DoubleBoth512(ref from, ref fromFar, ref to, width);
            }
            else if (Avx2.IsSupported)
            {
                for (; x + 32 <= width; x += 32)
                {
                    DoubleBoth32(ref Unsafe.Add(ref from, x), ref Unsafe.Add(ref fromFar, x), ref Unsafe.Add(ref to, 2 * x));
                }
            }
            if ((Ssse3.IsSupported || AdvSimd.IsSupported) && BitConverter.IsLittleEndian && width - x >= 16)
            {
                x = DoubleBoth128(ref from, ref fromFar, ref to, x, width);
            }
            else if (width - x >= 16)
            {
                var seven = Vector128.Create((ushort)7);
                for (; x + 16 <= width; x += 16)
                {
                    var (before0, before1) = Sum(ref from, ref fromFar, x);
                    var (near0, near1) = Sum(ref from, ref fromFar, x + 1);
                    var (after0, after1) = Sum(ref from, ref fromFar, x + 2);
                    near0 = Triple(near0) + seven;
                    near1 = Triple(near1) + seven;
                    var left = Vector128Helper.NarrowFitting((near0 + before0 + Vector128<ushort>.One) >>> 4, (near1 + before1 + Vector128<ushort>.One) >>> 4);
                    var right = Vector128Helper.NarrowFitting((near0 + after0) >>> 4, (near1 + after1) >>> 4);
                    Vector128Helper.ZipLower(left, right).StoreUnsafe(ref to, (nuint)(2 * x));
                    Vector128Helper.ZipUpper(left, right).StoreUnsafe(ref to, (nuint)(2 * x + 16));
                }
            }
        }

        for (; x < width; x++)
        {
            var sum = 3 * (3 * near[x + 1] + far[x + 1]);
            target[2 * x] = (byte)((sum + 3 * near[x] + far[x] + 8) >> 4);
            target[2 * x + 1] = (byte)((sum + 3 * near[x + 2] + far[x + 2] + 7) >> 4);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static (Vector128<ushort> Lower, Vector128<ushort> Upper) Sum(ref byte near, ref byte far, int index)
            => TripleAndAdd(Vector128.LoadUnsafe(ref near, (nuint)index), Vector128.LoadUnsafe(ref far, (nuint)index));
    }

    // 32 chroma samples -> 64 luma bytes per iteration in linear order: S = 3*near + far is computed once per sample,
    // neighbors come from vpermt2w, and (left | (right << 8)) writes interleaved pairs with zero packing or lane permutes.
    private static int DoubleBoth512(ref byte near, ref byte far, ref byte target, int width)
    {
        var idxBefore = Vector512.Create(
            (ushort)31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46,
            47, 48, 49, 50, 51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62);
        var idxAfter = Vector512.Create(
            (ushort)1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
            17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32);
        var seven = Vector512.Create((ushort)7);
        var eight = Vector512.Create((ushort)8);

        var prev = Vector512.Create((ushort)(3 * near + far));
        var cur = Sum32(ref near, ref far, 1);
        var x = 0;
        // Look ahead one chunk so next[0] is available; stop while x + 64 <= width so tailNext at x + 33 stays within width + 2.
        for (; x + 64 <= width; x += 32)
        {
            var next = Sum32(ref near, ref far, (nuint)(x + 33));
            var before = Avx512BW.PermuteVar32x16x2(prev, idxBefore, cur);
            var after = Avx512BW.PermuteVar32x16x2(cur, idxAfter, next);
            var triple = cur + (cur << 1);
            var left = (triple + before + eight) >>> 4;
            var right = (triple + after + seven) >>> 4;
            (left | (right << 8)).AsByte().StoreUnsafe(ref target, (nuint)(2 * x));
            prev = cur;
            cur = next;
        }
        // Finish the already-computed chunk cur using the single sample at x + 33 (<= width + 1).
        var tailNext = Vector512.Create((ushort)(3 * Unsafe.Add(ref near, x + 33) + Unsafe.Add(ref far, x + 33)));
        var lastBefore = Avx512BW.PermuteVar32x16x2(prev, idxBefore, cur);
        var lastAfter = Avx512BW.PermuteVar32x16x2(cur, idxAfter, tailNext);
        var lastTriple = cur + (cur << 1);
        (((lastTriple + lastBefore + eight) >>> 4) | (((lastTriple + lastAfter + seven) >>> 4) << 8)).AsByte().StoreUnsafe(ref target, (nuint)(2 * x));
        return x + 32;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector512<ushort> Sum32(ref byte near, ref byte far, nuint index)
        {
            var a = Avx512BW.ConvertToVector512UInt16(Vector256.LoadUnsafe(ref near, index));
            var b = Avx512BW.ConvertToVector512UInt16(Vector256.LoadUnsafe(ref far, index));
            return a + (a << 1) + b;
        }
    }

    // 32 chroma samples -> 64 luma bytes per iteration with AVX2.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void DoubleBoth32(ref byte near, ref byte far, ref byte target)
    {
        var (before0, before1) = Sum(ref near, ref far, 0);
        var (near0, near1) = Sum(ref near, ref far, 1);
        var (after0, after1) = Sum(ref near, ref far, 2);
        var seven = Vector256.Create((short)7);
        near0 = Avx2.Add(Avx2.Add(near0, Avx2.Add(near0, near0)), seven);
        near1 = Avx2.Add(Avx2.Add(near1, Avx2.Add(near1, near1)), seven);
        var one = Vector256<short>.One;
        var left = Avx2.PackUnsignedSaturate(Avx2.ShiftRightLogical(Avx2.Add(Avx2.Add(near0, before0), one), 4), Avx2.ShiftRightLogical(Avx2.Add(Avx2.Add(near1, before1), one), 4));
        var right = Avx2.PackUnsignedSaturate(Avx2.ShiftRightLogical(Avx2.Add(near0, after0), 4), Avx2.ShiftRightLogical(Avx2.Add(near1, after1), 4));
        var lower = Avx2.UnpackLow(left, right);
        var upper = Avx2.UnpackHigh(left, right);
        Avx2.Permute2x128(lower, upper, 0x20).StoreUnsafe(ref target);
        Avx2.Permute2x128(lower, upper, 0x31).StoreUnsafe(ref target, 32);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static (Vector256<short> Lower, Vector256<short> Upper) Sum(ref byte near, ref byte far, nuint index)
        {
            var a = Vector256.LoadUnsafe(ref near, index);
            var b = Vector256.LoadUnsafe(ref far, index);
            var factors = Vector256.Create((short)0x0103).AsSByte();
            return (Avx2.MultiplyAddAdjacent(Avx2.UnpackLow(a, b), factors), Avx2.MultiplyAddAdjacent(Avx2.UnpackHigh(a, b), factors));
        }
    }

    // 16 chroma samples -> 32 luma bytes per iteration for SSSE3 and ARM64 NEON: S = 3*near + far is computed once per sample.
    private static int DoubleBoth128(ref byte near, ref byte far, ref byte target, int x, int width)
    {
        var seven = Vector128.Create((ushort)7);
        var eight = Vector128.Create((ushort)8);
        var prev1 = Vector128.Create((ushort)(3 * Unsafe.Add(ref near, x) + Unsafe.Add(ref far, x)));
        var (cur0, cur1) = TripleAndAdd(Vector128.LoadUnsafe(ref near, (nuint)(x + 1)), Vector128.LoadUnsafe(ref far, (nuint)(x + 1)));
        for (; x + 32 <= width; x += 16)
        {
            var (next0, next1) = TripleAndAdd(Vector128.LoadUnsafe(ref near, (nuint)(x + 17)), Vector128.LoadUnsafe(ref far, (nuint)(x + 17)));
            Emit16(prev1, cur0, cur1, next0, seven, eight, ref Unsafe.Add(ref target, 2 * x));
            prev1 = cur1;
            cur0 = next0;
            cur1 = next1;
        }
        var tailNext = Vector128.Create((ushort)(3 * Unsafe.Add(ref near, x + 17) + Unsafe.Add(ref far, x + 17)));
        Emit16(prev1, cur0, cur1, tailNext, seven, eight, ref Unsafe.Add(ref target, 2 * x));
        return x + 16;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Emit16(Vector128<ushort> prev1, Vector128<ushort> cur0, Vector128<ushort> cur1, Vector128<ushort> next0, Vector128<ushort> seven, Vector128<ushort> eight, ref byte dst)
        {
            Vector128<ushort> before0, before1, after0, after1;
            if (Ssse3.IsSupported)
            {
                before0 = Ssse3.AlignRight(cur0.AsByte(), prev1.AsByte(), 14).AsUInt16();
                before1 = Ssse3.AlignRight(cur1.AsByte(), cur0.AsByte(), 14).AsUInt16();
                after0 = Ssse3.AlignRight(cur1.AsByte(), cur0.AsByte(), 2).AsUInt16();
                after1 = Ssse3.AlignRight(next0.AsByte(), cur1.AsByte(), 2).AsUInt16();
            }
            else
            {
                before0 = AdvSimd.ExtractVector128(prev1.AsByte(), cur0.AsByte(), 14).AsUInt16();
                before1 = AdvSimd.ExtractVector128(cur0.AsByte(), cur1.AsByte(), 14).AsUInt16();
                after0 = AdvSimd.ExtractVector128(cur0.AsByte(), cur1.AsByte(), 2).AsUInt16();
                after1 = AdvSimd.ExtractVector128(cur1.AsByte(), next0.AsByte(), 2).AsUInt16();
            }
            var t0 = Triple(cur0);
            var t1 = Triple(cur1);
            (((t0 + before0 + eight) >>> 4) | (((t0 + after0 + seven) >>> 4) << 8)).AsByte().StoreUnsafe(ref dst);
            (((t1 + before1 + eight) >>> 4) | (((t1 + after1 + seven) >>> 4) << 8)).AsByte().StoreUnsafe(ref dst, 16);
        }
    }

    /// <summary>Writes each sample several times.</summary>
    /// <param name="source">The samples, with one more at each end.</param>
    /// <param name="factor">How many times.</param>
    /// <param name="target">The new row.</param>
    public static void Repeat(ReadOnlySpan<byte> source, int factor, Span<byte> target)
    {
        source = source[1..^1];
        for (var x = 0; x < source.Length; x++)
        {
            target.Slice(x * factor, factor).Fill(source[x]);
        }
    }

    /// <summary>Computes <c>3 * a + b</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector128<ushort> Lower, Vector128<ushort> Upper) TripleAndAdd(Vector128<byte> a, Vector128<byte> b)
    {
        if (AdvSimd.IsSupported)
        {
            var three = Vector64.Create((byte)3);
            return (AdvSimd.MultiplyWideningLowerAndAdd(Vector128.WidenLower(b), a.GetLower(), three),
                AdvSimd.MultiplyWideningUpperAndAdd(Vector128.WidenUpper(b), a, Vector128.Create((byte)3)));
        }
        if (Ssse3.IsSupported)
        {
            var factors = Vector128.Create((short)0x0103).AsSByte();
            return (Ssse3.MultiplyAddAdjacent(Sse2.UnpackLow(a, b), factors).AsUInt16(), Ssse3.MultiplyAddAdjacent(Sse2.UnpackHigh(a, b), factors).AsUInt16());
        }
        return (Triple(Vector128.WidenLower(a)) + Vector128.WidenLower(b), Triple(Vector128.WidenUpper(a)) + Vector128.WidenUpper(b));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> Triple(Vector128<ushort> value) => value + (value << 1);

    /// <summary>Makes red, green, blue and 255 of brightness and two differences of colors, as JFIF defines them.</summary>
    /// <param name="y">The brightness. Its length is the number of pixels.</param>
    /// <param name="cb">The difference to blue, plus 128.</param>
    /// <param name="cr">The difference to red, plus 128.</param>
    /// <param name="target">Four bytes for each pixel.</param>
    public static void YCbCrToRgbx(ReadOnlySpan<byte> y, ReadOnlySpan<byte> cb, ReadOnlySpan<byte> cr, Span<byte> target)
    {
        var width = y.Length;
        cb = cb[..width];
        cr = cr[..width];
        target = target[..checked(4 * width)];
        var x = 0;
        if (AdvSimd.Arm64.IsSupported || Sse2.IsSupported)
        {
            ref var fromY = ref MemoryMarshal.GetReference(y);
            ref var fromCb = ref MemoryMarshal.GetReference(cb);
            ref var fromCr = ref MemoryMarshal.GetReference(cr);
            ref var to = ref MemoryMarshal.GetReference(target);
            if (Avx512BW.IsSupported)
            {
                for (; x + 64 <= width; x += 64)
                {
                    YCbCrToRgbx64(ref Unsafe.Add(ref fromY, x), ref Unsafe.Add(ref fromCb, x), ref Unsafe.Add(ref fromCr, x), ref Unsafe.Add(ref to, 4 * x));
                }
            }
            if (Avx2.IsSupported)
            {
                for (; x + 32 <= width; x += 32)
                {
                    YCbCrToRgbx32(ref Unsafe.Add(ref fromY, x), ref Unsafe.Add(ref fromCb, x), ref Unsafe.Add(ref fromCr, x), ref Unsafe.Add(ref to, 4 * x));
                }
            }
            for (; x + 16 <= width; x += 16)
            {
                YCbCrToRgbx16(ref Unsafe.Add(ref fromY, x), ref Unsafe.Add(ref fromCb, x), ref Unsafe.Add(ref fromCr, x), ref Unsafe.Add(ref to, 4 * x));
            }
        }
        for (; x < width; x++)
        {
            var (blue, red) = (cb[x] - 128, cr[x] - 128);
            target[4 * x] = ToByte(y[x] + ((91881 * red + 32768) >> 16));
            target[4 * x + 1] = ToByte(y[x] + ((-22554 * blue - 46802 * red + 32768) >> 16));
            target[4 * x + 2] = ToByte(y[x] + ((116130 * blue + 32768) >> 16));
            target[4 * x + 3] = 255;
        }

        static byte ToByte(int value) => (byte)Math.Clamp(value, 0, 255);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void YCbCrToRgbx16(ref byte fromY, ref byte fromCb, ref byte fromCr, ref byte target)
    {
        var y = Vector128.LoadUnsafe(ref fromY);
        var offset = Vector128.Create((byte)128);
        var cb = (Vector128.LoadUnsafe(ref fromCb) ^ offset).AsSByte();
        var cr = (Vector128.LoadUnsafe(ref fromCr) ^ offset).AsSByte();
        var (r0, g0, b0) = Convert(Vector128.WidenLower(y).AsInt16(), Vector128.WidenLower(cb), Vector128.WidenLower(cr));
        var (r1, g1, b1) = Convert(Vector128.WidenUpper(y).AsInt16(), Vector128.WidenUpper(cb), Vector128.WidenUpper(cr));
        StoreRgbx(ToBytes(r0, r1), ToBytes(g0, g1), ToBytes(b0, b1), ref target);

        // The factors above 1 are split: 1.402 is 1 + 26345 / 65536, 1.772 is 2 - 14942 / 65536, -0.71414 is -1 + 18734 / 65536.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static (Vector128<short> R, Vector128<short> G, Vector128<short> B) Convert(Vector128<short> y, Vector128<short> cb, Vector128<short> cr)
        {
            Vector128<short> green;
            if (AdvSimd.IsSupported)
            {
                var k = Vector64.Create((short)-22554, 18734, 26345, -14942);
                var greenL = AdvSimd.MultiplyBySelectedScalarWideningLowerAndAdd(AdvSimd.MultiplyBySelectedScalarWideningLower(cb.GetLower(), k, 0), cr.GetLower(), k, 1);
                var greenU = AdvSimd.MultiplyBySelectedScalarWideningUpperAndAdd(AdvSimd.MultiplyBySelectedScalarWideningUpper(cb, k, 0), cr, k, 1);
                green = AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateUpper(AdvSimd.ShiftRightArithmeticRoundedNarrowingSaturateLower(greenL, 16), greenU, 16);
                var rFrac = AdvSimd.ShiftRightArithmeticRounded(AdvSimd.MultiplyDoublingBySelectedScalarSaturateHigh(cr, k, 2), 1);
                var bFrac = AdvSimd.ShiftRightArithmeticRounded(AdvSimd.MultiplyDoublingBySelectedScalarSaturateHigh(cb, k, 3), 1);
                return (y + cr + rFrac, y - cr + green, y + cb + cb + bFrac);
            }
            var half = Vector128.Create(32768);
            var (gL, gU) = Vector128Helper.MultiplyAdd(cb, cr, -22554, 18734);
            green = Vector128Helper.NarrowFitting((gL + half) >> 16, (gU + half) >> 16);
            return (y + cr + MultiplyFraction(cr, 26345), y - cr + green, y + cb + cb + MultiplyFraction(cb, -14942));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<byte> ToBytes(Vector128<short> lower, Vector128<short> upper)
            => AdvSimd.IsSupported ? AdvSimd.ExtractNarrowingSaturateUnsignedUpper(AdvSimd.ExtractNarrowingSaturateUnsignedLower(lower), upper) : Sse2.PackUnsignedSaturate(lower, upper);
    }

    // 64 pixels (256 bytes) per iteration with AVX-512 BW: vpmovzxbw/vpmovsxbw keep 32 pixels linear per vector,
    // and vpermt2q restores the four 64-byte output stores in order.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void YCbCrToRgbx64(ref byte fromY, ref byte fromCb, ref byte fromCr, ref byte target)
    {
        var offset = Vector256.Create((byte)128);
        var (r0, g0, b0) = Convert(
            Avx512BW.ConvertToVector512Int16(Vector256.LoadUnsafe(ref fromY)),
            Avx512BW.ConvertToVector512Int16(Avx2.Xor(Vector256.LoadUnsafe(ref fromCb), offset).AsSByte()),
            Avx512BW.ConvertToVector512Int16(Avx2.Xor(Vector256.LoadUnsafe(ref fromCr), offset).AsSByte()));
        var (r1, g1, b1) = Convert(
            Avx512BW.ConvertToVector512Int16(Vector256.LoadUnsafe(ref fromY, 32)),
            Avx512BW.ConvertToVector512Int16(Avx2.Xor(Vector256.LoadUnsafe(ref fromCb, 32), offset).AsSByte()),
            Avx512BW.ConvertToVector512Int16(Avx2.Xor(Vector256.LoadUnsafe(ref fromCr, 32), offset).AsSByte()));
        var red = Avx512BW.PackUnsignedSaturate(r0, r1);
        var green = Avx512BW.PackUnsignedSaturate(g0, g1);
        var blue = Avx512BW.PackUnsignedSaturate(b0, b1);

        var opaque = Vector512.Create(byte.MaxValue);
        var rg0 = Avx512BW.UnpackLow(red, green).AsUInt16();
        var rg1 = Avx512BW.UnpackHigh(red, green).AsUInt16();
        var bx0 = Avx512BW.UnpackLow(blue, opaque).AsUInt16();
        var bx1 = Avx512BW.UnpackHigh(blue, opaque).AsUInt16();
        var p0 = Avx512BW.UnpackLow(rg0, bx0).AsUInt64();
        var p1 = Avx512BW.UnpackHigh(rg0, bx0).AsUInt64();
        var p2 = Avx512BW.UnpackLow(rg1, bx1).AsUInt64();
        var p3 = Avx512BW.UnpackHigh(rg1, bx1).AsUInt64();

        var idxLo = Vector512.Create(0ul, 1, 8, 9, 2, 3, 10, 11);
        var idxHi = Vector512.Create(4ul, 5, 12, 13, 6, 7, 14, 15);
        Avx512F.PermuteVar8x64x2(p0, idxLo, p1).AsByte().StoreUnsafe(ref target);
        Avx512F.PermuteVar8x64x2(p0, idxHi, p1).AsByte().StoreUnsafe(ref target, 64);
        Avx512F.PermuteVar8x64x2(p2, idxLo, p3).AsByte().StoreUnsafe(ref target, 128);
        Avx512F.PermuteVar8x64x2(p2, idxHi, p3).AsByte().StoreUnsafe(ref target, 192);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static (Vector512<short> R, Vector512<short> G, Vector512<short> B) Convert(Vector512<short> y, Vector512<short> cb, Vector512<short> cr)
        {
            var half = Vector512.Create(32768);
            var factors = Vector512.Create((18734 << 16) | unchecked((ushort)-22554)).AsInt16();
            var greenL = Avx512BW.MultiplyAddAdjacent(Avx512BW.UnpackLow(cb, cr), factors);
            var greenU = Avx512BW.MultiplyAddAdjacent(Avx512BW.UnpackHigh(cb, cr), factors);
            var green = Avx512BW.PackSignedSaturate((greenL + half) >> 16, (greenU + half) >> 16);
            return (y + cr + MultiplyFraction(cr, 26345), y - cr + green, y + cb + cb + MultiplyFraction(cb, -14942));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector512<short> MultiplyFraction(Vector512<short> value, short factor)
            => (Avx512BW.MultiplyHigh(value + value, Vector512.Create(factor)) + Vector512<short>.One) >> 1;
    }

    // 32 pixels (128 bytes) per iteration with AVX2: vpmovzxbw/vpmovsxbw avoid shift-right sign extension.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void YCbCrToRgbx32(ref byte fromY, ref byte fromCb, ref byte fromCr, ref byte target)
    {
        var offset = Vector128.Create((byte)128);
        var (r0, g0, b0) = Convert(
            Avx2.ConvertToVector256Int16(Vector128.LoadUnsafe(ref fromY)),
            Avx2.ConvertToVector256Int16((Vector128.LoadUnsafe(ref fromCb) ^ offset).AsSByte()),
            Avx2.ConvertToVector256Int16((Vector128.LoadUnsafe(ref fromCr) ^ offset).AsSByte()));
        var (r1, g1, b1) = Convert(
            Avx2.ConvertToVector256Int16(Vector128.LoadUnsafe(ref fromY, 16)),
            Avx2.ConvertToVector256Int16((Vector128.LoadUnsafe(ref fromCb, 16) ^ offset).AsSByte()),
            Avx2.ConvertToVector256Int16((Vector128.LoadUnsafe(ref fromCr, 16) ^ offset).AsSByte()));
        var (red, green, blue) = (Avx2.PackUnsignedSaturate(r0, r1), Avx2.PackUnsignedSaturate(g0, g1), Avx2.PackUnsignedSaturate(b0, b1));

        var opaque = Vector256.Create(byte.MaxValue);
        var rg0 = Avx2.UnpackLow(red, green).AsUInt16();
        var rg1 = Avx2.UnpackHigh(red, green).AsUInt16();
        var bx0 = Avx2.UnpackLow(blue, opaque).AsUInt16();
        var bx1 = Avx2.UnpackHigh(blue, opaque).AsUInt16();
        var pixels0 = Avx2.UnpackLow(rg0, bx0).AsByte();
        var pixels1 = Avx2.UnpackHigh(rg0, bx0).AsByte();
        var pixels2 = Avx2.UnpackLow(rg1, bx1).AsByte();
        var pixels3 = Avx2.UnpackHigh(rg1, bx1).AsByte();
        Avx2.Permute2x128(pixels0, pixels1, 0x20).StoreUnsafe(ref target);
        Avx2.Permute2x128(pixels0, pixels1, 0x31).StoreUnsafe(ref target, 32);
        Avx2.Permute2x128(pixels2, pixels3, 0x20).StoreUnsafe(ref target, 64);
        Avx2.Permute2x128(pixels2, pixels3, 0x31).StoreUnsafe(ref target, 96);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static (Vector256<short> R, Vector256<short> G, Vector256<short> B) Convert(Vector256<short> y, Vector256<short> cb, Vector256<short> cr)
        {
            var half = Vector256.Create(32768);
            var factors = Vector256.Create((18734 << 16) | unchecked((ushort)-22554)).AsInt16();
            var greenL = Avx2.MultiplyAddAdjacent(Avx2.UnpackLow(cb, cr), factors);
            var greenU = Avx2.MultiplyAddAdjacent(Avx2.UnpackHigh(cb, cr), factors);
            var green = Avx2.PackSignedSaturate(Avx2.ShiftRightArithmetic(Avx2.Add(greenL, half), 16), Avx2.ShiftRightArithmetic(Avx2.Add(greenU, half), 16));
            return (Avx2.Add(Avx2.Add(y, cr), MultiplyFraction(cr, 26345)), Avx2.Add(Avx2.Subtract(y, cr), green), Avx2.Add(Avx2.Add(y, Avx2.Add(cb, cb)), MultiplyFraction(cb, -14942)));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector256<short> MultiplyFraction(Vector256<short> value, short factor)
            => Avx2.ShiftRightArithmetic(Avx2.Add(Avx2.MultiplyHigh(Avx2.Add(value, value), Vector256.Create(factor)), Vector256.Create((short)1)), 1);
    }

    /// <summary>Computes <c>(value * factor + 32768) >> 16</c>. The first step gives twice the product without its last bits, so nothing is rounded twice.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> MultiplyFraction(Vector128<short> value, short factor)
        => AdvSimd.IsSupported ? AdvSimd.ShiftRightArithmeticRounded(AdvSimd.MultiplyDoublingSaturateHigh(value, Vector128.Create(factor)), 1)
            : (Sse2.MultiplyHigh(value + value, Vector128.Create(factor)) + Vector128<short>.One) >> 1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StoreRgbx(Vector128<byte> red, Vector128<byte> green, Vector128<byte> blue, ref byte target)
    {
        var opaque = Vector128<byte>.AllBitsSet;
        var rg0 = Vector128Helper.ZipLower(red, green).AsUInt16();
        var rg1 = Vector128Helper.ZipUpper(red, green).AsUInt16();
        var bx0 = Vector128Helper.ZipLower(blue, opaque).AsUInt16();
        var bx1 = Vector128Helper.ZipUpper(blue, opaque).AsUInt16();
        Vector128Helper.ZipLower(rg0, bx0).AsByte().StoreUnsafe(ref target);
        Vector128Helper.ZipUpper(rg0, bx0).AsByte().StoreUnsafe(ref target, 16);
        Vector128Helper.ZipLower(rg1, bx1).AsByte().StoreUnsafe(ref target, 32);
        Vector128Helper.ZipUpper(rg1, bx1).AsByte().StoreUnsafe(ref target, 48);
    }

    /// <summary>Makes the brightness and the two differences of colors, as JFIF defines them.</summary>
    /// <param name="source">Four bytes for each pixel. The last one does not matter.</param>
    /// <param name="isRedFirst">Whether red is the first byte, and not blue.</param>
    /// <param name="y">The brightness.</param>
    /// <param name="cb">The difference to blue, plus 128.</param>
    /// <param name="cr">The difference to red, plus 128.</param>
    public static void RgbxToYCbCr(ReadOnlySpan<byte> source, bool isRedFirst, Span<byte> y, Span<byte> cb, Span<byte> cr)
    {
        var width = source.Length / 4;
        y = y[..width];
        cb = cb[..width];
        cr = cr[..width];
        var x = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            ref var from = ref Unsafe.As<byte, uint>(ref MemoryMarshal.GetReference(source));
            if (Avx2.IsSupported)
            {
                // The instructions work on the two halves of the vectors. So all vectors have their parts of four pixels in the same wrong order.
                var order = Vector256.Create(0, 4, 1, 5, 2, 6, 3, 7);
                for (; x + 32 <= width; x += 32)
                {
                    var (y0, cb0, cr0) = Convert256(Vector256.LoadUnsafe(ref from, (nuint)x), Vector256.LoadUnsafe(ref from, (nuint)x + 8), isRedFirst);
                    var (y1, cb1, cr1) = Convert256(Vector256.LoadUnsafe(ref from, (nuint)x + 16), Vector256.LoadUnsafe(ref from, (nuint)x + 24), isRedFirst);
                    Avx2.PermuteVar8x32(Avx2.PackUnsignedSaturate(y0, y1).AsInt32(), order).AsByte().StoreUnsafe(ref MemoryMarshal.GetReference(y), (nuint)x);
                    Avx2.PermuteVar8x32(Avx2.PackUnsignedSaturate(cb0, cb1).AsInt32(), order).AsByte().StoreUnsafe(ref MemoryMarshal.GetReference(cb), (nuint)x);
                    Avx2.PermuteVar8x32(Avx2.PackUnsignedSaturate(cr0, cr1).AsInt32(), order).AsByte().StoreUnsafe(ref MemoryMarshal.GetReference(cr), (nuint)x);
                }
            }
            for (; x + 16 <= width; x += 16)
            {
                var (y0, cb0, cr0) = Convert(Vector128.LoadUnsafe(ref from, (nuint)x), Vector128.LoadUnsafe(ref from, (nuint)x + 4), isRedFirst);
                var (y1, cb1, cr1) = Convert(Vector128.LoadUnsafe(ref from, (nuint)x + 8), Vector128.LoadUnsafe(ref from, (nuint)x + 12), isRedFirst);
                Vector128Helper.NarrowFitting(y0, y1).StoreUnsafe(ref MemoryMarshal.GetReference(y), (nuint)x);
                Vector128Helper.NarrowFitting(cb0, cb1).StoreUnsafe(ref MemoryMarshal.GetReference(cb), (nuint)x);
                Vector128Helper.NarrowFitting(cr0, cr1).StoreUnsafe(ref MemoryMarshal.GetReference(cr), (nuint)x);
            }
        }
        for (; x < width; x++)
        {
            var pixel = source.Slice(4 * x, 4);
            var (red, green, blue) = isRedFirst ? (pixel[0], pixel[1], pixel[2]) : (pixel[2], pixel[1], pixel[0]);
            y[x] = (byte)((19595 * red + 38470 * green + 7471 * blue + 32768) >> 16);
            cb[x] = (byte)((-11059 * red - 21709 * green + 32768 * blue + DifferenceOffset) >> 16);
            cr[x] = (byte)((32768 * red - 27439 * green - 5329 * blue + DifferenceOffset) >> 16);
        }

        // Eight pixels. The factor of green in the brightness is too large for 16 bits with a sign, so it is split.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static (Vector128<ushort> Y, Vector128<ushort> Cb, Vector128<ushort> Cr) Convert(Vector128<uint> lower, Vector128<uint> upper, bool isRedFirst)
        {
            var mask = Vector128.Create(0xFFu);
            var first = Vector128Helper.NarrowFitting(lower & mask, upper & mask).AsInt16();
            var green = Vector128Helper.NarrowFitting(lower >>> 8 & mask, upper >>> 8 & mask).AsInt16();
            var third = Vector128Helper.NarrowFitting(lower >>> 16 & mask, upper >>> 16 & mask).AsInt16();
            var (red, blue) = isRedFirst ? (first, third) : (third, first);

            var (a0, a1) = Vector128Helper.MultiplyAdd(red, green, 19595, 22086);
            var (b0, b1) = Vector128Helper.MultiplyAdd(blue, green, 7471, 16384);
            var half = Vector128.Create(32768);
            var y = Vector128Helper.NarrowFitting((a0 + b0 + half).AsUInt32() >>> 16, (a1 + b1 + half).AsUInt32() >>> 16);

            var offset = Vector128.Create(DifferenceOffset);
            (a0, a1) = Vector128Helper.MultiplyAdd(red, green, -11059, -21709);
            var cb = Vector128Helper.NarrowFitting((a0 + (Vector128.WidenLower(blue) << 15) + offset).AsUInt32() >>> 16, (a1 + (Vector128.WidenUpper(blue) << 15) + offset).AsUInt32() >>> 16);
            (a0, a1) = Vector128Helper.MultiplyAdd(blue, green, -5329, -27439);
            var cr = Vector128Helper.NarrowFitting((a0 + (Vector128.WidenLower(red) << 15) + offset).AsUInt32() >>> 16, (a1 + (Vector128.WidenUpper(red) << 15) + offset).AsUInt32() >>> 16);
            return (y, cb, cr);
        }

        // The same for 16 pixels.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static (Vector256<short> Y, Vector256<short> Cb, Vector256<short> Cr) Convert256(Vector256<uint> lower, Vector256<uint> upper, bool isRedFirst)
        {
            var mask = Vector256.Create(0xFFu);
            var first = Pack(Avx2.And(lower, mask), Avx2.And(upper, mask));
            var green = Pack(Avx2.And(Avx2.ShiftRightLogical(lower, 8), mask), Avx2.And(Avx2.ShiftRightLogical(upper, 8), mask));
            var third = Pack(Avx2.And(Avx2.ShiftRightLogical(lower, 16), mask), Avx2.And(Avx2.ShiftRightLogical(upper, 16), mask));
            var (red, blue) = isRedFirst ? (first, third) : (third, first);
            var (redL, redU) = (Avx2.UnpackLow(red, green), Avx2.UnpackHigh(red, green));
            var (blueL, blueU) = (Avx2.UnpackLow(blue, green), Avx2.UnpackHigh(blue, green));

            var (redFactors, blueFactors, half) = (CreateFactors(19595, 22086), CreateFactors(7471, 16384), Vector256.Create(32768));
            var y = Pack(ShiftRight16(Avx2.Add(Avx2.Add(Avx2.MultiplyAddAdjacent(redL, redFactors), Avx2.MultiplyAddAdjacent(blueL, blueFactors)), half)),
                ShiftRight16(Avx2.Add(Avx2.Add(Avx2.MultiplyAddAdjacent(redU, redFactors), Avx2.MultiplyAddAdjacent(blueU, blueFactors)), half)));
            var cb = GetDifference(redL, redU, blue, CreateFactors(-11059, -21709));
            var cr = GetDifference(blueL, blueU, red, CreateFactors(-5329, -27439));
            return (y, cb, cr);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector256<short> GetDifference(Vector256<short> othersL, Vector256<short> othersU, Vector256<short> color, Vector256<short> factors)
        {
            // Half of the color, times 65536.
            var offset = Vector256.Create(DifferenceOffset);
            var lower = Avx2.ShiftRightLogical(Avx2.UnpackLow(Vector256<short>.Zero, color).AsInt32(), 1);
            var upper = Avx2.ShiftRightLogical(Avx2.UnpackHigh(Vector256<short>.Zero, color).AsInt32(), 1);
            return Pack(ShiftRight16(Avx2.Add(Avx2.Add(Avx2.MultiplyAddAdjacent(othersL, factors), lower), offset)),
                ShiftRight16(Avx2.Add(Avx2.Add(Avx2.MultiplyAddAdjacent(othersU, factors), upper), offset)));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector256<uint> ShiftRight16(Vector256<int> value) => Avx2.ShiftRightLogical(value, 16).AsUInt32();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector256<short> Pack(Vector256<uint> lower, Vector256<uint> upper) => Avx2.PackUnsignedSaturate(lower.AsInt32(), upper.AsInt32()).AsInt16();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector256<short> CreateFactors(short first, short second) => Vector256.Create((second << 16) | (ushort)first).AsInt16();
    }

    // 128, and a little less than a half for rounding, so that the largest difference is 255 and not 256.
    private const int DifferenceOffset = (128 << 16) + 32767;

    /// <summary>Halves the width. The averages are rounded down and up in turn, so that the whole gets neither darker nor brighter.</summary>
    public static void HalveWidth(ReadOnlySpan<byte> source, Span<byte> target)
    {
        var width = source.Length / 2;
        target = target[..width];
        var x = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var round = Vector128.Create(0x0001_0000u).AsUInt16();
            for (; x + 16 <= width; x += 16)
            {
                var (sum0, sum1) = AddPairs(source, x);
                Vector128Helper.NarrowFitting((sum0 + round) >>> 1, (sum1 + round) >>> 1).StoreUnsafe(ref MemoryMarshal.GetReference(target), (nuint)x);
            }
        }
        for (; x < width; x++)
        {
            target[x] = (byte)((source[2 * x] + source[2 * x + 1] + (x & 1)) >> 1);
        }
    }

    /// <summary>Makes one row with half the width of two rows, with the averages of four samples.</summary>
    public static void HalveBoth(ReadOnlySpan<byte> source, ReadOnlySpan<byte> below, Span<byte> target)
    {
        var width = source.Length / 2;
        below = below[..source.Length];
        target = target[..width];
        var x = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var round = Vector128.Create(0x0002_0001u).AsUInt16();
            for (; x + 16 <= width; x += 16)
            {
                var (sum0, sum1) = AddPairs(source, x);
                var (sum2, sum3) = AddPairs(below, x);
                Vector128Helper.NarrowFitting((sum0 + sum2 + round) >>> 2, (sum1 + sum3 + round) >>> 2).StoreUnsafe(ref MemoryMarshal.GetReference(target), (nuint)x);
            }
        }
        for (; x < width; x++)
        {
            target[x] = (byte)((source[2 * x] + source[2 * x + 1] + below[2 * x] + below[2 * x + 1] + 1 + (x & 1)) >> 2);
        }
    }

    // The sums of 16 pairs, from the pair x on.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector128<ushort>, Vector128<ushort>) AddPairs(ReadOnlySpan<byte> source, int x)
    {
        ref var from = ref MemoryMarshal.GetReference(source);
        var a = Vector128.LoadUnsafe(ref from, (nuint)(2 * x)).AsUInt16();
        var b = Vector128.LoadUnsafe(ref from, (nuint)(2 * x + 16)).AsUInt16();
        var mask = Vector128.Create((ushort)0xFF);
        return ((a & mask) + (a >>> 8), (b & mask) + (b >>> 8));
    }

    /// <summary>Puts red, green and blue together, and 255 as the fourth byte.</summary>
    public static void RgbToRgbx(ReadOnlySpan<byte> red, ReadOnlySpan<byte> green, ReadOnlySpan<byte> blue, Span<byte> target)
    {
        var width = red.Length;
        green = green[..width];
        blue = blue[..width];
        target = target[..checked(4 * width)];
        var x = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; x + 16 <= width; x += 16)
            {
                StoreRgbx(Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(red), (nuint)x), Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(green), (nuint)x),
                    Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(blue), (nuint)x), ref Unsafe.Add(ref MemoryMarshal.GetReference(target), 4 * x));
            }
        }
        for (; x < width; x++)
        {
            target[4 * x] = red[x];
            target[4 * x + 1] = green[x];
            target[4 * x + 2] = blue[x];
            target[4 * x + 3] = 255;
        }
    }

    /// <summary>Multiplies the colors by the light that the black ink leaves. All inks are stored as the light that they leave, as Adobe does.</summary>
    /// <param name="black">One byte for each pixel.</param>
    /// <param name="areInksInverted">Whether the colors are the inks themselves, and not the light.</param>
    /// <param name="pixels">Four bytes for each pixel. The last one stays.</param>
    public static void MultiplyByBlack(ReadOnlySpan<byte> black, bool areInksInverted, Span<byte> pixels)
    {
        Debug.Assert(pixels.Length == 4 * black.Length);
        var invert = areInksInverted ? 255 : 0;
        for (var x = 0; x < black.Length; x++)
        {
            var pixel = pixels.Slice(4 * x, 4);
            for (var i = 0; i < 3; i++)
            {
                // Divides by 255 with rounding.
                var product = (pixel[i] ^ invert) * black[x] + 128;
                pixel[i] = (byte)((product + (product >> 8)) >> 8);
            }
        }
    }

    /// <summary>Puts the black ink behind the three others, and makes all four inks what Adobe stores: the light that they leave.</summary>
    /// <param name="black">One byte for each pixel, stored like that.</param>
    /// <param name="areInksInverted">Whether the three other inks are the inks themselves, and not the light.</param>
    /// <param name="pixels">Four bytes for each pixel. The last one is written.</param>
    public static void AddBlack(ReadOnlySpan<byte> black, bool areInksInverted, Span<byte> pixels)
    {
        Debug.Assert(pixels.Length == 4 * black.Length);
        var invert = areInksInverted ? (byte)255 : (byte)0;
        for (var x = 0; x < black.Length; x++)
        {
            var pixel = pixels.Slice(4 * x, 4);
            pixel[0] ^= invert;
            pixel[1] ^= invert;
            pixel[2] ^= invert;
            pixel[3] = black[x];
        }
    }
}
