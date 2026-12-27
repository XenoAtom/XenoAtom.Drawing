// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>Decodes the pixels of a PNG file.</summary>
internal static class PngDecoder
{
    // The best that Deflate can do: 258 bytes of the image from 2 bits of the file.
    private const int MaxCompression = 1032;

    public static Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
    {
        var header = PngHeader.Read(data);
        CheckLimits(header, options, isAnimated: false);

        // Refuse a file that promises more pixels than its bytes can give, before memory is allocated for them.
        if (!options.AllowIncomplete)
        {
            var position = header.DataStart;
            var compressedLength = 0L;
            PngHeader.SkipPixels(data, ref position, ref compressedLength);
            if (compressedLength * MaxCompression < GetRawLength(header))
            {
                throw PngHeader.Damaged("Some of its pixels are missing.");
            }
        }

        using var source = CreateSource(header, options);
        return source.ReadBitmap(data, options.IgnoreOrientation ? BitmapOrientation.Normal : header.Exif.Orientation, options.Format, cancellationToken, header.PeakLuminance);
    }

    /// <summary>Refuses an image that is too large for the options.</summary>
    /// <param name="header">The header of the file.</param>
    /// <param name="options">The limits.</param>
    /// <param name="isAnimated">Whether its frames are decoded, which needs more memory.</param>
    /// <exception cref="BitmapDecodeException">The image is over a limit.</exception>
    public static void CheckLimits(PngHeader header, BitmapDecodeOptions options, bool isAnimated)
    {
        options.ThrowIfTooLarge(header.Size, 0);
        var interlacedLength = header.IsInterlaced ? PngInterlacedSource.GetMemory(header) : 0;
        options.ThrowIfTooLarge(header.Size, header.Size, interlacedLength + (isAnimated ? Animation.GetMemory(header.Size) : 0));
        if (interlacedLength > Array.MaxLength)
        {
            throw new BitmapDecodeException(BitmapDecodeError.LimitExceeded, "An interlaced PNG file cannot be so large.");
        }
    }

    /// <summary>Creates the source of the rows, which begins at the first one.</summary>
    /// <exception cref="BitmapDecodeException">The profile of the image is not supported.</exception>
    public static PngSource CreateSource(PngHeader header, BitmapDecodeOptions options)
    {
        var profile = options.GetProfile(header.Profile, PngSamples.GetLayout(header).Model);
        return PngSource.Create(header, profile, options.AllowIncomplete);
    }

    // The number of bytes of all rows with the names of their filters.
    private static long GetRawLength(PngHeader header)
    {
        if (!header.IsInterlaced)
        {
            return (header.GetRowLength(header.Size.Width) + 1L) * header.Size.Height;
        }

        var length = 0L;
        foreach (var pass in PngPass.All)
        {
            var size = pass.GetSize(header.Size);
            if (!size.IsEmpty)
            {
                length += (header.GetRowLength(size.Width) + 1L) * size.Height;
            }
        }
        return length;
    }
}
