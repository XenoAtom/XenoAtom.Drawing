// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;

namespace XenoAtom.Drawing;

/// <summary>What to make of a file, and how much it may cost. The same options can serve many threads.</summary>
public sealed class BitmapDecodeOptions
{
    /// <summary>Gets the options of the methods that take none.</summary>
    public static BitmapDecodeOptions Default { get; } = new();

    /// <summary>Gets the format of the bitmap. It does not depend on the file, unless you choose it for each one.</summary>
    /// <value>The default is <see cref="BitmapFormat.Rgba8Srgb"/>.</value>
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

    /// <summary>
    /// Gets the size that is enough. A codec that can decode a smaller image in less time then does so. The result is never smaller than this,
    /// in neither direction, unless the image itself is.
    /// </summary>
    /// <value>The default is 0, 0: decode the whole size. A single 0 leaves the choice to the other direction.</value>
    /// <remarks>JPEG can decode at 1/2, 1/4 and 1/8 of its size. PNG cannot, and gives all pixels. The size is that of the upright image.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The width or the height is negative.</exception>
    public Size32 MinimumSize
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
    /// <value>The default is 32,768.</value>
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
    /// Gets the largest number of bytes for one image: its pixels, and what the codec has to keep while it decodes. A file cannot be longer than
    /// this either.
    /// </summary>
    /// <value>The default is 512 MiB, enough for a photo of 100 megapixels.</value>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive.</exception>
    public long MaxMemory
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 512L << 20;

    /// <summary>Refuses an image that is too large. A codec calls it before it allocates memory.</summary>
    /// <param name="storedSize">The size of the image in the file.</param>
    /// <param name="memory">The number of bytes that decoding needs.</param>
    /// <exception cref="BitmapDecodeException">The size or the memory is over a limit.</exception>
    public void ThrowIfTooLarge(Size32 storedSize, long memory)
    {
        if (storedSize.Width > MaxWidth || storedSize.Height > MaxHeight)
        {
            throw new BitmapDecodeException(BitmapDecodeError.LimitExceeded, $"The image has {storedSize.Width} × {storedSize.Height} pixels. {nameof(BitmapDecodeOptions)} allows {MaxWidth} × {MaxHeight}.");
        }

        if (memory > MaxMemory)
        {
            throw new BitmapDecodeException(BitmapDecodeError.LimitExceeded, string.Create(CultureInfo.InvariantCulture, $"The image needs {memory:N0} bytes. {nameof(BitmapDecodeOptions)}.{nameof(MaxMemory)} allows {MaxMemory:N0}."));
        }
    }
}
