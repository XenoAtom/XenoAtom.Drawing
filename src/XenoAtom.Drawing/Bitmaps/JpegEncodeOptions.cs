// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How to write a JPEG file. It is small, but its pixels are not exactly those of the bitmap.</summary>
/// <remarks>
/// JPEG has no transparency, so the bitmap has to be <see cref="BitmapAlpha.Opaque"/>. <see cref="BitmapFormat.Gray8Srgb"/> becomes a file
/// with gray only. The colors have 8 bits, also those of <see cref="BitmapFormat.Rgb10Srgb"/> and <see cref="BitmapFormat.RgbaF16Linear"/>.
/// </remarks>
public sealed class JpegEncodeOptions : BitmapEncodeOptions
{
    /// <summary>Gets the options that are used when there are none.</summary>
    public static JpegEncodeOptions Default { get; } = new();

    /// <summary>Gets how close the pixels stay to those of the bitmap: from 1 for the smallest file to 100 for the best one.</summary>
    /// <value>The default is 90. The numbers mean the same as in most other programs, which follow libjpeg.</value>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 1 to 100.</exception>
    public int Quality
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 100);
            field = value;
        }
    } = 90;

    /// <summary>Gets how many samples the colors get.</summary>
    /// <value>
    /// The default is <see cref="ChromaSubsampling.Chroma420"/>. Use <see cref="ChromaSubsampling.Chroma444"/> for screenshots and drawings, so colored lines
    /// and text stay sharp.
    /// </value>
    /// <exception cref="ArgumentOutOfRangeException">The value does not exist.</exception>
    public ChromaSubsampling Subsampling
    {
        get;
        init
        {
            if (value > ChromaSubsampling.Chroma444)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "This subsampling does not exist.");
            }
            field = value;
        }
    }

    /// <inheritdoc />
    public override IBitmapCodec Codec => BitmapCodecs.Jpeg;
}
