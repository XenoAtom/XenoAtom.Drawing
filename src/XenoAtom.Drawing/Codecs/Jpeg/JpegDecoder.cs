// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>Decodes the pixels of a JPEG file. The work is done by <see cref="JpegRowSource"/> or <see cref="JpegScansSource"/>.</summary>
internal static class JpegDecoder
{
    // What can be wrong with the bits of a scan
    public const string NoPixels = "Some of its pixels are missing.";
    public const string NoCode = "Its pixels have a code that does not exist.";
    public const string NoRestart = "A part of its pixels is missing or damaged.";

    public static Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
    {
        var reader = JpegReader.TryOpen(data) ?? throw JpegReader.Damaged(NoPixels);
        var orientation = options.IgnoreOrientation ? BitmapOrientation.Normal : reader.Exif.Orientation;
        CheckLimits(reader, options, orientation);
        if (!options.AllowIncomplete && !CanHaveAllPixels(reader, data.Length))
        {
            throw JpegReader.Damaged(NoPixels);
        }
        using var source = CreateSource(reader, reader.GetProfile(data), options, orientation);
        return source.ReadBitmap(data, orientation, options.Format, cancellationToken);
    }

    /// <summary>Refuses an image that is too large for the options.</summary>
    /// <exception cref="BitmapDecodeException">The image is over a limit.</exception>
    public static void CheckLimits(JpegReader reader, BitmapDecodeOptions options, BitmapOrientation orientation)
        => options.ThrowIfTooLarge(reader.Size, GetSize(reader, GetScale(reader, options, orientation)), reader.HasSingleScan ? 0 : JpegCoefficients.GetMemory(reader));

    /// <summary>Creates the source of the rows, which begins at the first one.</summary>
    /// <param name="reader">The file, after the header of its first scan was read. If it has several scans, the source reads on with it.</param>
    /// <param name="profile">What the file says about its colors.</param>
    /// <param name="options">What the caller wants.</param>
    /// <param name="orientation">How the image is turned afterwards.</param>
    /// <exception cref="BitmapDecodeException">The profile of the image is not supported.</exception>
    public static RowSource CreateSource(JpegReader reader, ColorProfile profile, BitmapDecodeOptions options, BitmapOrientation orientation)
    {
        profile = options.GetProfile(profile, reader.Colors.Model);
        var scale = GetScale(reader, options, orientation);
        return CreateSource(reader, profile, scale, options.AllowIncomplete);
    }

    /// <summary>Creates the source of the rows with an already-resolved profile and scale.</summary>
    internal static RowSource CreateSource(JpegReader reader, ColorProfile profile, int scale, bool allowIncomplete)
        => reader.HasSingleScan ? new JpegRowSource(reader, scale, profile, allowIncomplete) : new JpegScansSource(reader, scale, profile, allowIncomplete);

    /// <summary>Finds out whether the bytes of a file are enough for its blocks. Each one has a bit at least.</summary>
    public static bool CanHaveAllPixels(JpegReader reader, int length)
    {
        long blockCount = 0;
        foreach (var component in reader.Components)
        {
            blockCount += (long)component.Blocks.Width * component.Blocks.Height;
        }
        return length * 8L >= blockCount;
    }

    /// <summary>Gets the size of the decoded image before it is turned.</summary>
    /// <param name="reader">The file.</param>
    /// <param name="scale">The size of a block, where 8 is the whole size.</param>
    public static Size32 GetSize(JpegReader reader, int scale)
        => new(JpegComponent.DivideUp((long)reader.Size.Width * scale, 8), JpegComponent.DivideUp((long)reader.Size.Height * scale, 8));

    /// <summary>Gets the smallest of 1, 2, 4 and 8 eighths that still gives enough pixels for the options.</summary>
    public static int GetScale(JpegReader reader, BitmapDecodeOptions options, BitmapOrientation orientation)
    {
        if (options.MinSize == default)
        {
            return 8;
        }

        // Turning exchanges width and height, in both directions.
        var minimumSize = orientation.Turn(options.MinSize);
        var scale = 1;
        while (scale < 8 && GetSize(reader, scale) is var size && (size.Width < minimumSize.Width || size.Height < minimumSize.Height))
        {
            scale *= 2;
        }
        return scale;
    }
}
