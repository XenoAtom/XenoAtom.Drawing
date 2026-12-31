// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace XenoAtom.Drawing.Helpers;

/// <summary>
/// Loops over many pixels that change how they are stored, not their colors. Vectors and the scalar loops after them give the same bytes.
/// </summary>
/// <remarks>All methods check the length of both spans first, and only then use references without checks.</remarks>
internal static class PixelKernels
{
    private const ushort OneF16 = 0x3C00;

    /// <summary>Writes the full alpha into all pixels. A format without an alpha stays as it is, except for unused bits, which are set.</summary>
    public static void FillAlpha(Span<byte> pixels, BitmapFormat format)
    {
        switch (format)
        {
            case BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb or BitmapFormat.Rgba8DisplayP3:
                Or(MemoryMarshal.Cast<byte, uint>(pixels), BitConverter.IsLittleEndian ? 0xFF000000 : 0xFF);
                break;
            case BitmapFormat.Rgb10Srgb:
                Or(MemoryMarshal.Cast<byte, uint>(pixels), 0xC0000000);
                break;
            case BitmapFormat.RgbaF16Linear:
                var values = MemoryMarshal.Cast<byte, ushort>(pixels);
                for (var i = 3; i < values.Length; i += 4)
                {
                    values[i] = OneF16;
                }
                break;
        }
    }

    /// <summary>Gets whether each pixel has a full alpha in linear light with half floats.</summary>
    public static bool IsOpaqueF16(ReadOnlySpan<byte> pixels)
    {
        var values = MemoryMarshal.Cast<byte, ushort>(pixels);
        for (var i = 3; i < values.Length; i += 4)
        {
            if (values[i] != OneF16)
            {
                return false;
            }
        }
        return true;
    }

    private static void Or(Span<uint> values, uint bits)
    {
        ref var start = ref MemoryMarshal.GetReference(values);
        nuint i = 0, length = (nuint)values.Length;
        if (Vector512.IsHardwareAccelerated)
        {
            var mask = Vector512.Create(bits);
            for (; i + 16 <= length; i += 16)
            {
                (Vector512.LoadUnsafe(ref start, i) | mask).StoreUnsafe(ref start, i);
            }
        }
        if (Vector256.IsHardwareAccelerated)
        {
            var mask = Vector256.Create(bits);
            for (; i + 8 <= length; i += 8)
            {
                (Vector256.LoadUnsafe(ref start, i) | mask).StoreUnsafe(ref start, i);
            }
        }
        if (Vector128.IsHardwareAccelerated)
        {
            for (; i + 4 <= length; i += 4)
            {
                (Vector128.LoadUnsafe(ref start, i) | Vector128.Create(bits)).StoreUnsafe(ref start, i);
            }
        }
        for (; i < length; i++)
        {
            Unsafe.Add(ref start, i) |= bits;
        }
    }

    /// <summary>Finds out whether all pixels of four bytes have the full alpha in their last one.</summary>
    public static bool IsOpaque8(ReadOnlySpan<byte> pixels)
    {
        ref var start = ref MemoryMarshal.GetReference(pixels);
        nuint i = 0, length = (nuint)pixels.Length;
        if (Vector512.IsHardwareAccelerated)
        {
            var color = Vector512.Create(BitConverter.IsLittleEndian ? 0x00FFFFFFu : 0xFFFFFF00u).AsByte();
            for (; i + 256 <= length; i += 256)
            {
                var all = Vector512.LoadUnsafe(ref start, i) & Vector512.LoadUnsafe(ref start, i + 64)
                    & Vector512.LoadUnsafe(ref start, i + 128) & Vector512.LoadUnsafe(ref start, i + 192);
                if ((all | color) != Vector512<byte>.AllBitsSet)
                {
                    return false;
                }
            }
        }
        if (Vector256.IsHardwareAccelerated)
        {
            var color = Vector256.Create(BitConverter.IsLittleEndian ? 0x00FFFFFFu : 0xFFFFFF00u).AsByte();
            for (; i + 128 <= length; i += 128)
            {
                var all = Vector256.LoadUnsafe(ref start, i) & Vector256.LoadUnsafe(ref start, i + 32)
                    & Vector256.LoadUnsafe(ref start, i + 64) & Vector256.LoadUnsafe(ref start, i + 96);
                if ((all | color) != Vector256<byte>.AllBitsSet)
                {
                    return false;
                }
            }
        }
        if (Vector128.IsHardwareAccelerated)
        {
            var color = Vector128.Create(BitConverter.IsLittleEndian ? 0x00FFFFFFu : 0xFFFFFF00u).AsByte();
            for (; i + 64 <= length; i += 64)
            {
                var all = Vector128.LoadUnsafe(ref start, i) & Vector128.LoadUnsafe(ref start, i + 16)
                    & Vector128.LoadUnsafe(ref start, i + 32) & Vector128.LoadUnsafe(ref start, i + 48);
                if ((all | color) != Vector128<byte>.AllBitsSet)
                {
                    return false;
                }
            }
        }
        for (; i + 4 <= length; i += 4)
        {
            if (Unsafe.Add(ref start, i + 3) != 255)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Multiplies or divides the first three bytes by the fourth, or just limits the products to the alpha.</summary>
    /// <remarks>Both rows have the same order. At least one of them has encoded products.</remarks>
    public static void ConvertProducts(ReadOnlySpan<byte> source, Span<byte> destination, BitmapAlpha input, BitmapAlpha output)
    {
        Debug.Assert(input == BitmapAlpha.PremultipliedEncoded || output == BitmapAlpha.PremultipliedEncoded);
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination[..source.Length]);
        nuint i = 0, length = (nuint)source.Length;
        var multiply = input == BitmapAlpha.Straight;
        var divide = output != BitmapAlpha.PremultipliedEncoded;
        if (Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian)
        {
            for (; i + 16 <= length; i += 16)
            {
                var pixels = Vector128.LoadUnsafe(ref from, i);
                var alpha = Vector128.Shuffle(pixels, Vector128.Create((byte)3, 3, 3, 3, 7, 7, 7, 7, 11, 11, 11, 11, 15, 15, 15, 15));
                if (multiply)
                {
                    var (low, high) = Vector128.Widen(pixels | Vector128.Create(0xFF000000u).AsByte());
                    var (first, last) = Vector128.Widen(alpha);
                    pixels = Vector128.Narrow(Product(low, first), Product(high, last));
                }
                else
                {
                    pixels = Vector128.Min(pixels, alpha);
                    if (divide)
                    {
                        var values = pixels.AsInt32();
                        var a = values >>> 24;
                        var divisor = Vector128.ConvertToSingle(Vector128.Max(a, Vector128<int>.One));
                        pixels = (Straight(values, divisor) | (Straight(values >>> 8, divisor) << 8)
                            | (Straight(values >>> 16, divisor) << 16) | (a << 24)).AsByte();
                    }
                }
                pixels.StoreUnsafe(ref to, i);
            }
        }
        for (; i + 4 <= length; i += 4)
        {
            var a = Unsafe.Add(ref from, i + 3);
            for (nuint k = 0; k < 3; k++)
            {
                var c = (int)Unsafe.Add(ref from, i + k);
                var value = multiply ? (c * a + 127) / 255 : divide && a > 0 ? Math.Min(255, (255 * c + a / 2) / a) : Math.Min(c, a);
                Unsafe.Add(ref to, i + k) = (byte)value;
            }
            Unsafe.Add(ref to, i + 3) = a;
        }

        // Divide by 255, rounded to the nearest byte.
        static Vector128<ushort> Product(Vector128<ushort> colors, Vector128<ushort> alpha)
        {
            var product = colors * alpha + Vector128.Create((ushort)128);
            return (product + (product >> 8)) >> 8;
        }

        // Divide the exact numerator. A reciprocal rounded before the multiplication can lose a tie.
        static Vector128<int> Straight(Vector128<int> values, Vector128<float> alpha)
        {
            var products = Vector128.ConvertToSingle(values & Vector128.Create(255));
            return Vector128.ConvertToInt32(products * 255f / alpha + Vector128.Create(0.5f));
        }
    }

    /// <summary>Exchanges the first and the third of four bytes. Both spans can be the same.</summary>
    public static void SwapRedBlue(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination[..source.Length]);
        nuint i = 0, length = (nuint)source.Length;
        if (Avx512BW.IsSupported)
        {
            var order128 = Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);
            var order256 = Vector256.Create(order128, order128);
            var order512 = Vector512.Create(order256, order256);
            for (; i + 64 <= length; i += 64)
            {
                Avx512BW.Shuffle(Vector512.LoadUnsafe(ref from, i), order512).StoreUnsafe(ref to, i);
            }
        }
        if (Avx2.IsSupported)
        {
            var order128 = Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);
            var order256 = Vector256.Create(order128, order128);
            for (; i + 32 <= length; i += 32)
            {
                Avx2.Shuffle(Vector256.LoadUnsafe(ref from, i), order256).StoreUnsafe(ref to, i);
            }
        }
        if (Vector128.IsHardwareAccelerated)
        {
            var order = Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);
            for (; i + 16 <= length; i += 16)
            {
                Vector128.Shuffle(Vector128.LoadUnsafe(ref from, i), order).StoreUnsafe(ref to, i);
            }
        }
        for (; i + 4 <= length; i += 4)
        {
            var (red, green, blue, alpha) = (Unsafe.Add(ref from, i), Unsafe.Add(ref from, i + 1), Unsafe.Add(ref from, i + 2), Unsafe.Add(ref from, i + 3));
            Unsafe.Add(ref to, i) = blue;
            Unsafe.Add(ref to, i + 1) = green;
            Unsafe.Add(ref to, i + 2) = red;
            Unsafe.Add(ref to, i + 3) = alpha;
        }
    }

    /// <summary>Writes gray as three equal colors with the full alpha.</summary>
    public static void Gray8ToRgba8(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination[..checked(source.Length * 4)]);
        nuint i = 0, length = (nuint)source.Length;
        if (Vector128.IsHardwareAccelerated)
        {
            var alpha = Vector128.Create(0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255);
            for (; i + 16 <= length; i += 16)
            {
                var gray = Vector128.LoadUnsafe(ref from, i);
                (Vector128.Shuffle(gray, Vector128.Create((byte)0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3)) | alpha).StoreUnsafe(ref to, i * 4);
                (Vector128.Shuffle(gray, Vector128.Create((byte)4, 4, 4, 4, 5, 5, 5, 5, 6, 6, 6, 6, 7, 7, 7, 7)) | alpha).StoreUnsafe(ref to, i * 4 + 16);
                (Vector128.Shuffle(gray, Vector128.Create((byte)8, 8, 8, 8, 9, 9, 9, 9, 10, 10, 10, 10, 11, 11, 11, 11)) | alpha).StoreUnsafe(ref to, i * 4 + 32);
                (Vector128.Shuffle(gray, Vector128.Create((byte)12, 12, 12, 12, 13, 13, 13, 13, 14, 14, 14, 14, 15, 15, 15, 15)) | alpha).StoreUnsafe(ref to, i * 4 + 48);
            }
        }
        for (; i < length; i++)
        {
            WritePixel(ref Unsafe.Add(ref to, i * 4), Unsafe.Add(ref from, i), Unsafe.Add(ref from, i), Unsafe.Add(ref from, i), 255);
        }
    }

    /// <summary>Writes gray as three equal colors, with its alpha.</summary>
    public static void GrayAlpha8ToRgba8(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination[..checked(source.Length * 2)]);
        nuint i = 0, length = (nuint)source.Length;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; i + 16 <= length; i += 16)
            {
                var pixels = Vector128.LoadUnsafe(ref from, i);
                Vector128.Shuffle(pixels, Vector128.Create((byte)0, 0, 0, 1, 2, 2, 2, 3, 4, 4, 4, 5, 6, 6, 6, 7)).StoreUnsafe(ref to, i * 2);
                Vector128.Shuffle(pixels, Vector128.Create((byte)8, 8, 8, 9, 10, 10, 10, 11, 12, 12, 12, 13, 14, 14, 14, 15)).StoreUnsafe(ref to, i * 2 + 16);
            }
        }
        for (; i + 2 <= length; i += 2)
        {
            WritePixel(ref Unsafe.Add(ref to, i * 2), Unsafe.Add(ref from, i), Unsafe.Add(ref from, i), Unsafe.Add(ref from, i), Unsafe.Add(ref from, i + 1));
        }
    }

    /// <summary>Writes three colors with the full alpha.</summary>
    public static void Rgb8ToRgba8(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var count = source.Length / 3;
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination[..checked(count * 4)]);
        nuint i = 0, length = (nuint)count;
        if (Avx512Vbmi.IsSupported)
        {
            // 16 pixels are 48 bytes read (64 loaded) and 64 bytes written.
            var alpha = Vector512.Create(BitConverter.IsLittleEndian ? 0xFF000000u : 0x000000FFu).AsByte();
            var order = Vector512.Create(
                (byte)0, 1, 2, 0, 3, 4, 5, 0, 6, 7, 8, 0, 9, 10, 11, 0,
                12, 13, 14, 0, 15, 16, 17, 0, 18, 19, 20, 0, 21, 22, 23, 0,
                24, 25, 26, 0, 27, 28, 29, 0, 30, 31, 32, 0, 33, 34, 35, 0,
                36, 37, 38, 0, 39, 40, 41, 0, 42, 43, 44, 0, 45, 46, 47, 0);
            for (; i * 3 + 64 <= length * 3; i += 16)
            {
                (Avx512Vbmi.PermuteVar64x8(Vector512.LoadUnsafe(ref from, i * 3), order) | alpha).StoreUnsafe(ref to, i * 4);
            }
        }
        if (Avx2.IsSupported)
        {
            // 8 pixels are 24 bytes read (two 16-byte loads at +0 and +12, reaching +28) and 32 bytes written.
            var alpha = Vector256.Create(BitConverter.IsLittleEndian ? 0xFF000000u : 0x000000FFu).AsByte();
            var order128 = Vector128.Create((byte)0, 1, 2, 255, 3, 4, 5, 255, 6, 7, 8, 255, 9, 10, 11, 255);
            var order = Vector256.Create(order128, order128);
            for (; i * 3 + 28 <= length * 3; i += 8)
            {
                var pixels = Vector256.Create(Vector128.LoadUnsafe(ref from, i * 3), Vector128.LoadUnsafe(ref from, i * 3 + 12));
                (Avx2.Shuffle(pixels, order) | alpha).StoreUnsafe(ref to, i * 4);
            }
        }
        if (Vector128.IsHardwareAccelerated)
        {
            // Four pixels are 12 bytes, but 16 are read. Unroll 4x (16 pixels = 48 bytes -> 64 bytes) when enough bytes remain.
            var alpha = Vector128.Create(0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255);
            var order = Vector128.Create((byte)0, 1, 2, 255, 3, 4, 5, 255, 6, 7, 8, 255, 9, 10, 11, 255);
            for (; i * 3 + 52 <= length * 3; i += 16)
            {
                (Vector128.Shuffle(Vector128.LoadUnsafe(ref from, i * 3), order) | alpha).StoreUnsafe(ref to, i * 4);
                (Vector128.Shuffle(Vector128.LoadUnsafe(ref from, i * 3 + 12), order) | alpha).StoreUnsafe(ref to, i * 4 + 16);
                (Vector128.Shuffle(Vector128.LoadUnsafe(ref from, i * 3 + 24), order) | alpha).StoreUnsafe(ref to, i * 4 + 32);
                (Vector128.Shuffle(Vector128.LoadUnsafe(ref from, i * 3 + 36), order) | alpha).StoreUnsafe(ref to, i * 4 + 48);
            }
            for (; i * 3 + 16 <= length * 3; i += 4)
            {
                var pixels = Vector128.LoadUnsafe(ref from, i * 3);
                (Vector128.Shuffle(pixels, order) | alpha).StoreUnsafe(ref to, i * 4);
            }
        }
        for (; i < length; i++)
        {
            WritePixel(ref Unsafe.Add(ref to, i * 4), Unsafe.Add(ref from, i * 3), Unsafe.Add(ref from, i * 3 + 1), Unsafe.Add(ref from, i * 3 + 2), 255);
        }
    }

    /// <summary>Drops the alpha of pixels with four bytes, and writes red first.</summary>
    public static void Rgba8ToRgb8(ReadOnlySpan<byte> source, Span<byte> destination, bool isRedFirst)
    {
        var count = source.Length / 4;
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination[..(count * 3)]);
        nuint i = 0, length = (nuint)count;
        if (Vector128.IsHardwareAccelerated)
        {
            // Four pixels are 12 bytes, but 16 are written. The next pixels overwrite the last four.
            var order = isRedFirst
                ? Vector128.Create((byte)0, 1, 2, 4, 5, 6, 8, 9, 10, 12, 13, 14, 255, 255, 255, 255)
                : Vector128.Create((byte)2, 1, 0, 6, 5, 4, 10, 9, 8, 14, 13, 12, 255, 255, 255, 255);
            for (; i * 3 + 16 <= length * 3; i += 4)
            {
                Vector128.Shuffle(Vector128.LoadUnsafe(ref from, i * 4), order).StoreUnsafe(ref to, i * 3);
            }
        }
        var (red, blue) = isRedFirst ? ((nuint)0, (nuint)2) : (2, 0);
        for (; i < length; i++)
        {
            Unsafe.Add(ref to, i * 3) = Unsafe.Add(ref from, i * 4 + red);
            Unsafe.Add(ref to, i * 3 + 1) = Unsafe.Add(ref from, i * 4 + 1);
            Unsafe.Add(ref to, i * 3 + 2) = Unsafe.Add(ref from, i * 4 + blue);
        }
    }

    /// <summary>Rounds numbers from 0 to 65535 to the nearest ones from 0 to 255.</summary>
    public static void Narrow16To8(ReadOnlySpan<ushort> source, Span<byte> destination)
    {
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination[..source.Length]);
        nuint i = 0, length = (nuint)source.Length;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; i + 16 <= length; i += 16)
            {
                Vector128.Narrow(Round(Vector128.LoadUnsafe(ref from, i)), Round(Vector128.LoadUnsafe(ref from, i + 8))).StoreUnsafe(ref to, i);
            }
        }
        for (; i < length; i++)
        {
            Unsafe.Add(ref to, i) = Narrow(Unsafe.Add(ref from, i));
        }

        // v / 257, rounded, without a product of 32 bits. A sum that is too large for 16 bits gives 255 in any case.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<ushort> Round(Vector128<ushort> value)
        {
            var sum = Vector128.AddSaturate(value, Vector128.Create((ushort)128));
            return (sum - (sum >>> 8)) >>> 8;
        }
    }

    /// <summary>Rounds a number from 0 to 65535 to the nearest one from 0 to 255.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte Narrow(ushort value) => (byte)((value * 255 + 32895) >> 16);

    /// <summary>Reads or writes 16-bit numbers with the high byte first, as PNG has them. Both spans can be the same.</summary>
    public static void SwapBytes16(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var from = MemoryMarshal.Cast<byte, ushort>(source);
        var to = MemoryMarshal.Cast<byte, ushort>(destination);
        if (BitConverter.IsLittleEndian)
        {
            System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(from, to);
        }
        else
        {
            from.CopyTo(to);
        }
    }

    /// <summary>Packs colors with 8 bits into 10 bits each.</summary>
    public static void Rgba8ToRgb10(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var to = MemoryMarshal.Cast<byte, uint>(destination[..source.Length]);
        for (var i = 0; i < to.Length; i++)
        {
            var pixel = source.Slice(i * 4, 4);
            to[i] = 0xC0000000 | Widen(pixel[2]) << 20 | Widen(pixel[1]) << 10 | Widen(pixel[0]);
        }

        // v * 1023 / 255, rounded.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static uint Widen(uint value) => (value * 1023 + 127) / 255;
    }

    /// <summary>Rounds colors with 10 bits to 8 bits, with 255 as the alpha.</summary>
    public static void Rgb10ToRgba8(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var from = MemoryMarshal.Cast<byte, uint>(source);
        for (var i = 0; i < from.Length; i++)
        {
            var color = from[i];
            var pixel = destination.Slice(i * 4, 4);
            pixel[3] = 255;
            pixel[2] = Narrow(color >> 20 & 1023);
            pixel[1] = Narrow(color >> 10 & 1023);
            pixel[0] = Narrow(color & 1023);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static byte Narrow(uint value) => (byte)((value * 255 + 511) / 1023);
    }

    /// <summary>Packs colors with 16 bits into 10 bits each.</summary>
    /// <param name="source">The colors.</param>
    /// <param name="channels">3 for colors, 4 for colors and an alpha, which is ignored.</param>
    /// <param name="destination">Four bytes for each pixel.</param>
    public static void Color16ToRgb10(ReadOnlySpan<ushort> source, int channels, Span<byte> destination)
    {
        Debug.Assert(channels is 3 or 4);
        var count = source.Length / channels;
        var to = MemoryMarshal.Cast<byte, uint>(destination)[..count];
        for (var i = 0; i < to.Length; i++)
        {
            var pixel = source.Slice(i * channels, 3);
            to[i] = 0xC0000000 | Narrow(pixel[2]) << 20 | Narrow(pixel[1]) << 10 | Narrow(pixel[0]);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static uint Narrow(uint value) => (value * 1023 + 32767) / 65535;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WritePixel(ref byte to, byte red, byte green, byte blue, byte alpha)
    {
        to = red;
        Unsafe.Add(ref to, 1) = green;
        Unsafe.Add(ref to, 2) = blue;
        Unsafe.Add(ref to, 3) = alpha;
    }
}
