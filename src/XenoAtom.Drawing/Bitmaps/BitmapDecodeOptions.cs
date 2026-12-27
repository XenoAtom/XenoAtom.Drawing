// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Codecs;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>What to make of a file, and how much it may cost. The same options can serve many threads.</summary>
public sealed class BitmapDecodeOptions
{
    /// <summary>Gets the options of the methods that take none.</summary>
    public static BitmapDecodeOptions Default { get; } = new();

    /// <summary>Gets the format of the bitmap. It does not depend on the file, unless you choose it for each one.</summary>
    /// <value>
    /// The default is <see cref="BitmapFormat.Rgba8Srgb"/>, which clips colors that sRGB does not have. <see cref="BitmapFormat.Rgba8DisplayP3"/> keeps the
    /// ones of a photo in Display P3, and <see cref="BitmapFormat.RgbaF16Linear"/> those of all files.
    /// </value>
    /// <exception cref="ArgumentOutOfRangeException">The format does not exist.</exception>
    public BitmapFormat Format
    {
        get;
        init
        {
            _ = value.BytesPerPixel;
            field = value;
        }
    }

    /// <summary>Gets whether to leave the pixels as they are stored, even if the file says that they are not upright.</summary>
    /// <value>The default is <c>false</c>: the image is turned.</value>
    public bool IgnoreOrientation { get; init; }

    /// <summary>Gets whether to take the numbers of an image for sRGB if its <see cref="BitmapInfo.Profile"/> cannot be converted.</summary>
    /// <value>
    /// The default is <c>false</c>: such an image is refused, because its colors would be wrong and nobody would know. With <c>true</c>, the
    /// colors are usually close enough to recognize the image. Later versions can convert more profiles.
    /// </value>
    public bool IgnoreUnsupportedProfile { get; init; }

    /// <summary>Gets whether to keep what is there of a file that is damaged or ends too early.</summary>
    /// <value>
    /// The default is <c>false</c>: such a file is refused, so a bitmap is never only a part of its image. With <c>true</c>, the missing part is
    /// transparent, or black in a format without an alpha. A file is still refused if its header is damaged, or if it has not one row of pixels.
    /// </value>
    /// <remarks>
    /// The bitmap has the size that the header promises, also if the rest of the file is nearly empty. So choose limits for files from strangers.
    /// </remarks>
    public bool AllowIncomplete { get; init; }

    /// <summary>
    /// Gets the size that is enough. A codec that can decode a smaller image in less time then does so. The result is never smaller than this,
    /// in neither direction, unless the image itself is.
    /// </summary>
    /// <value>The default is 0, 0: decode the whole size. A single 0 leaves the choice to the other direction.</value>
    /// <remarks>
    /// JPEG can decode at 1/2, 1/4 and 1/8 of its size. An icon file has images of several sizes, of which this chooses one. The other formats give all
    /// pixels. The size is that of the upright image.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The width or the height is negative.</exception>
    public Size32 MinSize
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value.Width);
            ArgumentOutOfRangeException.ThrowIfNegative(value.Height);
            field = value;
        }
    }

    /// <summary>Gets the largest width of an image. A wider one is refused before memory is allocated for it.</summary>
    /// <value>The default is 32,768. An image with more than 33,554,432 pixels in a row is refused in any case.</value>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive.</exception>
    public int MaxWidth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 32_768;

    /// <summary>Gets the largest height of an image. A higher one is refused before memory is allocated for it.</summary>
    /// <value>The default is 32,768.</value>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive.</exception>
    public int MaxHeight
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 32_768;

    /// <summary>
    /// Gets the largest number of bytes for one image: its pixels, and what the codec has to keep while it decodes. A file or stream that is loaded
    /// cannot be longer than this either.
    /// </summary>
    /// <value>The default is 512 MiB, enough for a photo of 100 megapixels.</value>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive.</exception>
    public long MaxBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 512L << 20;

    /// <summary>
    /// Gets the largest number of pixels that all frames of an animation have together. A frame that is only a part of the image counts with this part.
    /// </summary>
    /// <value>The default is 17,179,869,184, or 2 to the power of 34. These are more than 8,000 whole frames in full HD.</value>
    /// <remarks>
    /// This bounds the time, because a frame can need all frames before it. A file is refused when the first frame above the limit is found, before
    /// its pixels are decoded.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive.</exception>
    public long MaxAnimationPixels
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 1L << 34;

    /// <summary>
    /// Makes the bitmap that these options want of pixels with 8 bits for each color: turns it upright, and converts its colors. A codec can use
    /// it as its last step.
    /// </summary>
    /// <param name="info">What the file says about the image. Its orientation, its profile and whether it is gray matter here.</param>
    /// <param name="size">
    /// The size of the decoded image before it is turned. This is <see cref="BitmapInfo.StoredSize"/>, unless the codec has decoded a smaller
    /// one.
    /// </param>
    /// <param name="pixels">
    /// Red, green, blue and alpha, as the file has them: the colors are not multiplied by the alpha, and not converted. The top row is the first.
    /// </param>
    /// <param name="stride">The number of bytes from the start of a row to the start of the next one.</param>
    /// <returns>The bitmap. It is <see cref="BitmapAlpha.Opaque"/> if all pixels are.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is not positive, or the stride is shorter than a row.</exception>
    /// <exception cref="ArgumentException">There are too few pixels.</exception>
    /// <exception cref="BitmapDecodeException">
    /// The image is over a limit, or its profile cannot be converted and <see cref="IgnoreUnsupportedProfile"/> is <c>false</c>.
    /// </exception>
    public Bitmap CreateBitmap(BitmapInfo info, Size32 size, ReadOnlySpan<byte> pixels, int stride) => CreateBitmap(info, size, RowLayout.Rgba8, pixels, stride, nameof(stride));

    /// <summary>
    /// Makes the bitmap that these options want of pixels with 16 bits for each color. Numbers with 10 or 12 bits have to be scaled to the whole
    /// range before.
    /// </summary>
    /// <param name="info">What the file says about the image. Its orientation, its profile and whether it is gray matter here.</param>
    /// <param name="size">The size of the decoded image before it is turned.</param>
    /// <param name="pixels">Red, green, blue and alpha, as the file has them. The top row is the first.</param>
    /// <param name="strideInElements">The number of elements from the start of a row to the start of the next one. It does not count bytes.</param>
    /// <returns>The bitmap. It is <see cref="BitmapAlpha.Opaque"/> if all pixels are.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is not positive, or the stride is shorter than a row.</exception>
    /// <exception cref="ArgumentException">There are too few pixels.</exception>
    /// <exception cref="BitmapDecodeException">
    /// The image is over a limit, or its profile cannot be converted and <see cref="IgnoreUnsupportedProfile"/> is <c>false</c>.
    /// </exception>
    public Bitmap CreateBitmap(BitmapInfo info, Size32 size, ReadOnlySpan<ushort> pixels, int strideInElements)
        => CreateBitmap(info, size, RowLayout.Rgba16, pixels, strideInElements, nameof(strideInElements));

    private Bitmap CreateBitmap<T>(BitmapInfo info, Size32 size, RowLayout layout, ReadOnlySpan<T> pixels, int stride, string strideName) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ThrowIfTooLarge(size, RowWriter.GetMemory(size, Format));
        var rowLength = size.Width * layout.Channels;
        BitmapMemory.CheckSource(pixels, stride, size, rowLength, nameof(pixels), strideName);

        var profile = GetProfile(info.Profile, info.IsGray ? ColorModel.Gray : ColorModel.Rgb);
        using var writer = new RowWriter(size, layout, IgnoreOrientation ? BitmapOrientation.Normal : info.Orientation, Format, profile);
        for (var y = 0; y < size.Height; y++)
        {
            MemoryMarshal.AsBytes(pixels.Slice(y * stride, rowLength)).CopyTo(writer.GetRow());
            writer.EndRow();
        }
        return writer.ToBitmap(info.PeakLuminance);
    }

    /// <summary>Gets the same options for another format, and for all pixels of the image.</summary>
    internal BitmapDecodeOptions ForWholeSize(BitmapFormat format) => new()
    {
        Format = format,
        AllowIncomplete = AllowIncomplete,
        IgnoreOrientation = IgnoreOrientation,
        IgnoreUnsupportedProfile = IgnoreUnsupportedProfile,
        MaxWidth = MaxWidth,
        MaxHeight = MaxHeight,
        MaxBytes = MaxBytes,
        MaxAnimationPixels = MaxAnimationPixels,
    };

    /// <summary>Gets the profile with which to convert an image: its own, or sRGB if that one is not supported and this does not matter.</summary>
    /// <exception cref="BitmapDecodeException">The profile is not supported, and this matters.</exception>
    internal ColorProfile GetProfile(ColorProfile profile, ColorModel image)
    {
        profile = profile.ForImage(image);
        if (profile.IsSupported)
        {
            return profile;
        }
        return IgnoreUnsupportedProfile ? ColorProfile.Srgb : throw new BitmapDecodeException(BitmapDecodeError.Unsupported,
            $"The colors of the image cannot be converted. Its profile is \"{profile.Name}\". Set {nameof(BitmapDecodeOptions)}.{nameof(IgnoreUnsupportedProfile)} to take its numbers for sRGB.");
    }

    /// <summary>Refuses an image that is too large, including its final bitmap, row buffers, and working memory. A codec calls it before allocating.</summary>
    /// <param name="storedSize">The size of the image in the file.</param>
    /// <param name="decodedSize">The size of the decoded bitmap.</param>
    /// <param name="workingBytes">The number of bytes that the codec keeps while it decodes, beside the bitmap and the rows in work.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="storedSize"/> or <paramref name="decodedSize"/> has a negative side, or <paramref name="workingBytes"/> is negative.</exception>
    /// <exception cref="BitmapDecodeException">The size or the memory is over a limit, or one bitmap cannot have so many pixels.</exception>
    public void ThrowIfTooLarge(Size32 storedSize, Size32 decodedSize, long workingBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(storedSize.Width, nameof(storedSize));
        ArgumentOutOfRangeException.ThrowIfNegative(storedSize.Height, nameof(storedSize));
        ArgumentOutOfRangeException.ThrowIfNegative(decodedSize.Width, nameof(decodedSize));
        ArgumentOutOfRangeException.ThrowIfNegative(decodedSize.Height, nameof(decodedSize));
        ArgumentOutOfRangeException.ThrowIfNegative(workingBytes, nameof(workingBytes));
        var bitmapBytes = RowWriter.GetMemory(decodedSize, Format);
        if (workingBytes > MaxBytes || bitmapBytes > MaxBytes - workingBytes)
        {
            ThrowIfTooLarge(storedSize, 0);
            var needed = workingBytes > long.MaxValue - bitmapBytes ? (decimal)bitmapBytes + workingBytes : bitmapBytes + workingBytes;
            throw new BitmapDecodeException(BitmapDecodeError.LimitExceeded, string.Create(CultureInfo.InvariantCulture, $"The image needs {needed:N0} bytes. {nameof(BitmapDecodeOptions)}.{nameof(MaxBytes)} allows {MaxBytes:N0}."));
        }
        ThrowIfTooLarge(storedSize, bitmapBytes + workingBytes);
        if (decodedSize.Width > 0 && decodedSize.Height > 0)
        {
            UprightBitmapBuilder.CheckSize(decodedSize, Format);
        }
    }

    /// <summary>Refuses an image that is too large. A codec calls it before it allocates memory.</summary>
    /// <param name="storedSize">The size of the image in the file.</param>
    /// <param name="totalBytes">The total number of bytes that decoding needs.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="storedSize"/> has a negative side, or <paramref name="totalBytes"/> is negative.</exception>
    /// <exception cref="BitmapDecodeException">The size or the memory is over a limit.</exception>
    public void ThrowIfTooLarge(Size32 storedSize, long totalBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(storedSize.Width, nameof(storedSize));
        ArgumentOutOfRangeException.ThrowIfNegative(storedSize.Height, nameof(storedSize));
        ArgumentOutOfRangeException.ThrowIfNegative(totalBytes, nameof(totalBytes));
        var maxWidth = Math.Min(MaxWidth, RowWriter.MaxWidth);
        if (storedSize.Width > maxWidth || storedSize.Height > MaxHeight)
        {
            throw new BitmapDecodeException(BitmapDecodeError.LimitExceeded, $"The image has {storedSize.Width} × {storedSize.Height} pixels. {nameof(BitmapDecodeOptions)} allows {maxWidth} × {MaxHeight}.");
        }

        if (totalBytes > MaxBytes)
        {
            throw new BitmapDecodeException(BitmapDecodeError.LimitExceeded, string.Create(CultureInfo.InvariantCulture, $"The image needs {totalBytes:N0} bytes. {nameof(BitmapDecodeOptions)}.{nameof(MaxBytes)} allows {MaxBytes:N0}."));
        }
    }
}
