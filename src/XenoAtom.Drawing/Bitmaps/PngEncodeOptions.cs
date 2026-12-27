// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How to write a PNG file. The options never change a pixel.</summary>
/// <remarks>
/// <para>
/// A bitmap that is <see cref="BitmapAlpha.Opaque"/> gets no alpha in the file. <see cref="BitmapFormat.Gray8Srgb"/> becomes gray with 8 bits,
/// and <see cref="BitmapFormat.Rgb10Srgb"/> colors with 16 bits. All these pixels stay exactly as they are.
/// </para>
/// <para>
/// <see cref="BitmapFormat.RgbaF16Linear"/> becomes sRGB with 16 bits, so colors that sRGB does not have are clipped. Colors that are multiplied by their
/// alpha, in linear light or after encoding, are divided by it, because a file does not have them multiplied.
/// </para>
/// </remarks>
public sealed class PngEncodeOptions : BitmapEncodeOptions
{
    /// <summary>Gets the options that are used when there are none.</summary>
    public static PngEncodeOptions Default { get; } = new();

    /// <summary>Gets how much work to spend on a small file: 0 does not compress, 1 is the fastest, 9 the smallest.</summary>
    /// <value>The default is 6.</value>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 0 to 9.</exception>
    public int CompressionLevel
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 9);
            field = value;
        }
    } = 6;

    /// <summary>Gets how the rows are prepared, so that they compress better.</summary>
    /// <value>The default is <see cref="PngFilter.Adaptive"/>.</value>
    /// <exception cref="ArgumentOutOfRangeException">The filter does not exist.</exception>
    public PngFilter Filter
    {
        get;
        init
        {
            if (value is < PngFilter.Adaptive or > PngFilter.Paeth)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "This filter does not exist.");
            }
            field = value;
        }
    }

    /// <inheritdoc />
    public override IBitmapCodec Codec => BitmapCodecs.Png;
}
