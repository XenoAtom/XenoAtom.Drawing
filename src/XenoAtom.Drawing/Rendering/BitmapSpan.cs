// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Pixels that belong to somebody else, such as shared memory or a buffer of the system, as the target of a <see cref="BitmapRenderer"/>.</summary>
/// <remarks>It has no pixels of its own, and does not know who else reads or writes them.</remarks>
public readonly ref struct BitmapSpan
{
    /// <summary>Creates a view on pixels that follow each other without a gap.</summary>
    /// <param name="size">The width and the height, at least one pixel.</param>
    /// <param name="format">How the pixels are stored.</param>
    /// <param name="alpha">
    /// What their alpha means. A format without an alpha is <see cref="BitmapAlpha.Opaque"/>. With it, the alpha of the pixels is not read, so it can be
    /// anything, and each pixel that is drawn gets the full one. A window with transparency has <see cref="BitmapAlpha.PremultipliedEncoded"/>, on Windows,
    /// macOS and Linux.
    /// </param>
    /// <param name="pixels">The bytes of all rows, the top one first.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The size is not positive, or the format or the kind of alpha does not exist.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The format has no alpha, but <paramref name="alpha"/> says it has. Or there are fewer bytes than the rows need, or more than one bitmap can
    /// have.
    /// </exception>
    public BitmapSpan(Size32 size, BitmapFormat format, BitmapAlpha alpha, Span<byte> pixels)
    {
        var stride = BitmapMemory.GetStride(size, format, alpha);
        BitmapMemory.CheckSource<byte>(pixels, stride, size, stride, nameof(pixels));
        Pixels = pixels;
        Size = size;
        Stride = stride;
        Format = format;
        Alpha = alpha;
    }

    /// <summary>Creates a view on pixels that can have a gap after each row.</summary>
    /// <param name="size">The width and the height, at least one pixel.</param>
    /// <param name="format">How the pixels are stored.</param>
    /// <param name="alpha">
    /// What their alpha means. A format without an alpha is <see cref="BitmapAlpha.Opaque"/>. With it, the alpha of the pixels is not read, so it can be
    /// anything, and each pixel that is drawn gets the full one. A window with transparency has <see cref="BitmapAlpha.PremultipliedEncoded"/>, on Windows,
    /// macOS and Linux.
    /// </param>
    /// <param name="pixels">The bytes of all rows, the top one first. The last row does not need a gap after it.</param>
    /// <param name="stride">The number of bytes from the start of a row to the start of the next one. What is between two rows is not touched.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The size is not positive, the stride is shorter than a row, or the format or the kind of alpha does not exist.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The format has no alpha, but <paramref name="alpha"/> says it has. Or there are fewer bytes than the rows need, or more than one bitmap can
    /// have.
    /// </exception>
    public BitmapSpan(Size32 size, BitmapFormat format, BitmapAlpha alpha, Span<byte> pixels, int stride)
    {
        BitmapMemory.CheckSource<byte>(pixels, stride, size, BitmapMemory.GetStride(size, format, alpha), nameof(pixels));
        Pixels = pixels;
        Size = size;
        Stride = stride;
        Format = format;
        Alpha = alpha;
    }

    /// <summary>Gets the bytes of all rows, the top one first. The buffer may end immediately after the active bytes of the last row, or include trailing bytes.</summary>
    public Span<byte> Pixels { get; }

    /// <summary>Gets the width and the height in pixels.</summary>
    public Size32 Size { get; }

    /// <summary>Gets the number of bytes from the start of a row to the start of the next one.</summary>
    public int Stride { get; }

    /// <summary>Gets how the pixels are stored.</summary>
    public BitmapFormat Format { get; }

    /// <summary>Gets what the alpha of the pixels means.</summary>
    public BitmapAlpha Alpha { get; }

    /// <summary>Gets the active bytes of a row, without any padding after it.</summary>
    /// <param name="y">The number of the row. The top one is 0.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such row.</exception>
    public Span<byte> GetRow(int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Size.Height);
        var rowLength = Size.Width * Format.BytesPerPixel;
        return Pixels.Slice(checked((int)((long)y * Stride)), rowLength);
    }
}
