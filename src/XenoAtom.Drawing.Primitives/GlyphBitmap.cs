// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>A bitmap in a painting of a glyph, and where it goes.</summary>
public readonly ref struct GlyphBitmap
{
    private GlyphBitmap(ReadOnlySpan<byte> data, GlyphBitmapFormat format, Size32 size, RectF64 bounds)
    {
        Data = data;
        Format = format;
        Size = size;
        Bounds = bounds;
    }

    /// <summary>Creates a bitmap from the bytes of an image file.</summary>
    /// <param name="file">The whole file.</param>
    /// <param name="bounds">Where the bitmap goes, in the current space of the painter. Its first row is at the top.</param>
    public static GlyphBitmap FromFile(ReadOnlySpan<byte> file, RectF64 bounds) => new(file, GlyphBitmapFormat.File, default, bounds);

    /// <summary>Creates a bitmap from pixels.</summary>
    /// <param name="pixels">The pixels as <see cref="GlyphBitmapFormat.Bgra8PremultipliedEncoded"/>, row by row from the top, without gaps.</param>
    /// <param name="size">The number of pixels in a row, and of rows.</param>
    /// <param name="bounds">Where the bitmap goes, in the current space of the painter. Its first row is at the top.</param>
    /// <exception cref="ArgumentException"><paramref name="pixels"/> does not have four bytes for each pixel.</exception>
    public static GlyphBitmap FromBgra8PremultipliedEncoded(ReadOnlySpan<byte> pixels, Size32 size, RectF64 bounds)
    {
        if (size.Width <= 0 || size.Height <= 0 || (long)size.Width * size.Height * 4 != pixels.Length)
        {
            throw new ArgumentException($"{pixels.Length} bytes are not {size.Width} x {size.Height} pixels with 4 bytes each.", nameof(pixels));
        }
        return new(pixels, GlyphBitmapFormat.Bgra8PremultipliedEncoded, size, bounds);
    }

    /// <summary>Gets the file or the pixels. They are only valid during the call of the painter.</summary>
    public ReadOnlySpan<byte> Data { get; }

    /// <summary>Gets what is in <see cref="Data"/>.</summary>
    public GlyphBitmapFormat Format { get; }

    /// <summary>Gets the size in pixels. It is zero for a <see cref="GlyphBitmapFormat.File"/>, which has it inside.</summary>
    public Size32 Size { get; }

    /// <summary>Gets where the bitmap goes, in the current space of the painter. Its first row is at the top.</summary>
    public RectF64 Bounds { get; }
}

/// <summary>What the bytes of a <see cref="GlyphBitmap"/> are.</summary>
public enum GlyphBitmapFormat
{
    /// <summary>An image file. Nearly all fonts have PNG. The first bytes say what it is.</summary>
    File,

    /// <summary>
    /// Blue, green, red and alpha, one byte each. The colors are encoded as sRGB, and <b>then</b> multiplied by the alpha, as fonts have them: half
    /// transparent white is 128 four times. A color that is larger than its alpha counts as the largest one.
    /// </summary>
    Bgra8PremultipliedEncoded,
}
