// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Sizes and copies of the memory of bitmaps.</summary>
internal static class BitmapMemory
{
    /// <summary>Checks what a bitmap is made of, and gets the number of bytes of a row.</summary>
    public static int GetStride(Size32 size, BitmapFormat format, BitmapAlpha alpha)
    {
        var length = GetLength(size, format, alpha);
        return (int)(length / size.Height);
    }

    /// <summary>Checks what a bitmap is made of, and gets its number of bytes, which an array can have.</summary>
    public static int GetLength(Size32 size, BitmapFormat format, BitmapAlpha alpha)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        if (alpha is < BitmapAlpha.Opaque or > BitmapAlpha.PremultipliedEncoded)
        {
            throw new ArgumentOutOfRangeException(nameof(alpha), alpha, "This kind of alpha does not exist.");
        }

        var bytesPerPixel = format.BytesPerPixel;
        if (alpha != BitmapAlpha.Opaque && !format.HasAlpha)
        {
            throw new ArgumentException($"{format} has no alpha, so the bitmap is {nameof(BitmapAlpha.Opaque)}, not {alpha}.", nameof(alpha));
        }

        // A width times a height has 62 bits at most, so the division comes before the last factor.
        var pixelCount = (long)size.Width * size.Height;
        if (pixelCount > Array.MaxLength / bytesPerPixel)
        {
            ThrowTooManyPixels(size, format);
        }
        return (int)pixelCount * bytesPerPixel;
    }

    /// <summary>Allocates pixels that contain anything. The caller has to write all of them.</summary>
    public static byte[] Allocate(Size32 size, BitmapFormat format, BitmapAlpha alpha) => GC.AllocateUninitializedArray<byte>(GetLength(size, format, alpha));

    /// <summary>Checks that a span has all rows of an area. The last one does not need a gap after it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void CheckSource<T>(ReadOnlySpan<T> pixels, int stride, Size32 size, int rowLength, string name, string strideName = "stride")
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, rowLength, strideName);
        var length = (long)stride * (size.Height - 1) + rowLength;
        if (pixels.Length < length)
        {
            ThrowSourceTooSmall(size, stride, length, pixels.Length, name);
        }
    }

    /// <summary>Copies rows from one place to another one.</summary>
    public static void CopyRows(ReadOnlySpan<byte> source, int sourceStride, Span<byte> destination, int destinationStride, int rowLength, int rowCount)
    {
        if (sourceStride == rowLength && destinationStride == rowLength)
        {
            source[..(rowLength * rowCount)].CopyTo(destination);
            return;
        }

        for (var y = 0; y < rowCount; y++)
        {
            source.Slice(y * sourceStride, rowLength).CopyTo(destination[(y * destinationStride)..]);
        }
    }

    [DoesNotReturn]
    private static void ThrowTooManyPixels(Size32 size, BitmapFormat format)
        => throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{size.Width} × {size.Height} pixels in {format} need more than {Array.MaxLength} bytes, the most that one bitmap can have."), nameof(size));

    [DoesNotReturn]
    private static void ThrowSourceTooSmall(Size32 size, int stride, long length, int actualLength, string name)
        => throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{size.Width} × {size.Height} pixels with a stride of {stride} need {length} elements, not {actualLength}."), name);
}
