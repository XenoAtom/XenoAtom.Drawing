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
        if (Vector128.IsHardwareAccelerated)
        {
            for (; x + 16 <= width; x += 16)
            {
                var before = Vector128.LoadUnsafe(ref from, (nuint)x);
                var near = Vector128.LoadUnsafe(ref from, (nuint)x + 1);
                var after = Vector128.LoadUnsafe(ref from, (nuint)x + 2);
                var lower = Triple(Vector128.WidenLower(near)) + Vector128<ushort>.One;
                var upper = Triple(Vector128.WidenUpper(near)) + Vector128<ushort>.One;
                var left = Vector128.Narrow((lower + Vector128.WidenLower(before)) >>> 2, (upper + Vector128.WidenUpper(before)) >>> 2);
                var right = Vector128.Narrow((lower + Vector128.WidenLower(after) + Vector128<ushort>.One) >>> 2, (upper + Vector128.WidenUpper(after) + Vector128<ushort>.One) >>> 2);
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
        if (Vector128.IsHardwareAccelerated)
        {
            var rounds = Vector128.Create((ushort)round);
            for (; x + 16 <= width; x += 16)
            {
                var a = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(near), (nuint)x + 1);
                var b = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(far), (nuint)x + 1);
                var lower = Triple(Vector128.WidenLower(a)) + Vector128.WidenLower(b) + rounds;
                var upper = Triple(Vector128.WidenUpper(a)) + Vector128.WidenUpper(b) + rounds;
                Vector128.Narrow(lower >>> 2, upper >>> 2).StoreUnsafe(ref MemoryMarshal.GetReference(target), (nuint)x);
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
            var seven = Vector128.Create((ushort)7);

            // The sums of the two rows, for the samples from x - 1 on.
            for (; x + 16 <= width; x += 16)
            {
                var (before0, before1) = Sum(ref from, ref fromFar, x);
                var (near0, near1) = Sum(ref from, ref fromFar, x + 1);
                var (after0, after1) = Sum(ref from, ref fromFar, x + 2);
                near0 = Triple(near0) + seven;
                near1 = Triple(near1) + seven;
                var left = Vector128.Narrow((near0 + before0 + Vector128<ushort>.One) >>> 4, (near1 + before1 + Vector128<ushort>.One) >>> 4);
                var right = Vector128.Narrow((near0 + after0) >>> 4, (near1 + after1) >>> 4);
                Vector128Helper.ZipLower(left, right).StoreUnsafe(ref to, (nuint)(2 * x));
                Vector128Helper.ZipUpper(left, right).StoreUnsafe(ref to, (nuint)(2 * x + 16));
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
        {
            var a = Vector128.LoadUnsafe(ref near, (nuint)index);
            var b = Vector128.LoadUnsafe(ref far, (nuint)index);
            return (Triple(Vector128.WidenLower(a)) + Vector128.WidenLower(b), Triple(Vector128.WidenUpper(a)) + Vector128.WidenUpper(b));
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
        target = target[..(4 * width)];
        var x = 0;
        if (AdvSimd.Arm64.IsSupported || Sse2.IsSupported)
        {
            ref var fromY = ref MemoryMarshal.GetReference(y);
            ref var fromCb = ref MemoryMarshal.GetReference(cb);
            ref var fromCr = ref MemoryMarshal.GetReference(cr);
            ref var to = ref MemoryMarshal.GetReference(target);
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
            var half = Vector128.Create(32768);
            var (greenL, greenU) = Vector128Helper.MultiplyAdd(cb, cr, -22554, 18734);
            var green = Vector128.Narrow((greenL + half) >> 16, (greenU + half) >> 16);
            return (y + cr + MultiplyFraction(cr, 26345), y - cr + green, y + cb + cb + MultiplyFraction(cb, -14942));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<byte> ToBytes(Vector128<short> lower, Vector128<short> upper)
            => AdvSimd.IsSupported ? AdvSimd.ExtractNarrowingSaturateUnsignedUpper(AdvSimd.ExtractNarrowingSaturateUnsignedLower(lower), upper) : Sse2.PackUnsignedSaturate(lower, upper);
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
            for (; x + 16 <= width; x += 16)
            {
                var (y0, cb0, cr0) = Convert(Vector128.LoadUnsafe(ref from, (nuint)x), Vector128.LoadUnsafe(ref from, (nuint)x + 4), isRedFirst);
                var (y1, cb1, cr1) = Convert(Vector128.LoadUnsafe(ref from, (nuint)x + 8), Vector128.LoadUnsafe(ref from, (nuint)x + 12), isRedFirst);
                Vector128.Narrow(y0, y1).StoreUnsafe(ref MemoryMarshal.GetReference(y), (nuint)x);
                Vector128.Narrow(cb0, cb1).StoreUnsafe(ref MemoryMarshal.GetReference(cb), (nuint)x);
                Vector128.Narrow(cr0, cr1).StoreUnsafe(ref MemoryMarshal.GetReference(cr), (nuint)x);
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
            var first = Vector128.Narrow(lower & mask, upper & mask).AsInt16();
            var green = Vector128.Narrow(lower >>> 8 & mask, upper >>> 8 & mask).AsInt16();
            var third = Vector128.Narrow(lower >>> 16 & mask, upper >>> 16 & mask).AsInt16();
            var (red, blue) = isRedFirst ? (first, third) : (third, first);

            var (a0, a1) = Vector128Helper.MultiplyAdd(red, green, 19595, 22086);
            var (b0, b1) = Vector128Helper.MultiplyAdd(blue, green, 7471, 16384);
            var half = Vector128.Create(32768);
            var y = Vector128.Narrow((a0 + b0 + half).AsUInt32() >>> 16, (a1 + b1 + half).AsUInt32() >>> 16);

            var offset = Vector128.Create(DifferenceOffset);
            (a0, a1) = Vector128Helper.MultiplyAdd(red, green, -11059, -21709);
            var cb = Vector128.Narrow((a0 + (Vector128.WidenLower(blue) << 15) + offset).AsUInt32() >>> 16, (a1 + (Vector128.WidenUpper(blue) << 15) + offset).AsUInt32() >>> 16);
            (a0, a1) = Vector128Helper.MultiplyAdd(blue, green, -5329, -27439);
            var cr = Vector128.Narrow((a0 + (Vector128.WidenLower(red) << 15) + offset).AsUInt32() >>> 16, (a1 + (Vector128.WidenUpper(red) << 15) + offset).AsUInt32() >>> 16);
            return (y, cb, cr);
        }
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
                Vector128.Narrow((sum0 + round) >>> 1, (sum1 + round) >>> 1).StoreUnsafe(ref MemoryMarshal.GetReference(target), (nuint)x);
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
                Vector128.Narrow((sum0 + sum2 + round) >>> 2, (sum1 + sum3 + round) >>> 2).StoreUnsafe(ref MemoryMarshal.GetReference(target), (nuint)x);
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
        target = target[..(4 * width)];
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
}
