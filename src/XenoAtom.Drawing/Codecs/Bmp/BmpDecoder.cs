// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Bmp;

/// <summary>Decodes the pixels of a BMP file, or of an image in an icon file.</summary>
internal static class BmpDecoder
{
    /// <summary>Decodes a file that was read completely.</summary>
    /// <param name="data">The file.</param>
    /// <param name="header">Its header.</param>
    /// <param name="options">What the caller wants.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="BitmapDecodeException">The pixels are damaged, or the image is over a limit.</exception>
    public static Bitmap Decode(ReadOnlySpan<byte> data, BmpHeader header, BitmapDecodeOptions options, CancellationToken cancellationToken)
    {
        CheckLimits(header, options);

        // Refuse a file that promises more pixels than it has, before memory is allocated for them. Only runs can leave out some.
        if (!options.AllowIncomplete && header.Compression == BmpCompression.None && data.Length < header.DataStart + header.Stride * (header.Size.Height - 1))
        {
            throw BmpHeader.Damaged("Some of its pixels are missing.");
        }
        using var source = CreateSource(header, options);
        return source.ReadBitmap(data, GetOrientation(header), options.Format, cancellationToken);
    }

    /// <summary>Refuses an image that is too large for the options.</summary>
    /// <exception cref="BitmapDecodeException">The image is over a limit.</exception>
    public static void CheckLimits(BmpHeader header, BitmapDecodeOptions options) => options.ThrowIfTooLarge(header.Size, header.Size, 0);

    /// <summary>Gets how the rows of the file have to be turned. Usually, they start with the last one of the image.</summary>
    public static BitmapOrientation GetOrientation(BmpHeader header) => header.IsBottomUp ? BitmapOrientation.MirrorVertical : BitmapOrientation.Normal;

    /// <summary>Creates the source of the rows, in the order of the file.</summary>
    /// <exception cref="BitmapDecodeException">The profile of the image is not supported.</exception>
    public static RowSource CreateSource(BmpHeader header, BitmapDecodeOptions options)
    {
        var profile = options.GetProfile(header.Profile, ColorModel.Rgb);
        return header.Compression == BmpCompression.Runs ? new BmpRunSource(header, profile, options.AllowIncomplete) : new BmpRowSource(header, profile, options.AllowIncomplete);
    }
}
