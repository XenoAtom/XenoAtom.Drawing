// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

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
        if (Vector128.IsHardwareAccelerated)
        {
            var color = Vector128.Create(0x00FFFFFFu).AsByte();
            if (!BitConverter.IsLittleEndian)
            {
                color = Vector128.Create(0xFFFFFF00u).AsByte();
            }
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

    /// <summary>Exchanges the first and the third of four bytes. Both spans can be the same.</summary>
    public static void SwapRedBlue(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination[..source.Length]);
        nuint i = 0, length = (nuint)source.Length;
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

    /// <summary>
    /// Divides the first three of four bytes by the alpha in the last one, for colors that are multiplied after encoding. One that is larger than its
    /// alpha becomes 255, and all are 0 without an alpha.
    /// </summary>
    /// <remarks>This is for the small bitmaps of glyphs, each of them once. So it has no vectors.</remarks>
    public static void DivideByAlpha8(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        destination = destination[..source.Length];
        for (var i = 0; i + 4 <= source.Length; i += 4)
        {
            int alpha = source[i + 3];
            for (var j = i; j < i + 3; j++)
            {
                destination[j] = alpha == 0 ? (byte)0 : (byte)Math.Min((source[j] * 255 + alpha / 2) / alpha, 255);
            }
            destination[i + 3] = (byte)alpha;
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
        if (Vector128.IsHardwareAccelerated)
        {
            // Four pixels are 12 bytes, but 16 are read.
            var alpha = Vector128.Create(0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255);
            for (; i * 3 + 16 <= length * 3; i += 4)
            {
                var pixels = Vector128.LoadUnsafe(ref from, i * 3);
                (Vector128.Shuffle(pixels, Vector128.Create((byte)0, 1, 2, 255, 3, 4, 5, 255, 6, 7, 8, 255, 9, 10, 11, 255)) | alpha).StoreUnsafe(ref to, i * 4);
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
