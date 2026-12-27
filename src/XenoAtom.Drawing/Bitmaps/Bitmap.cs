// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>An image in memory that never changes.</summary>
/// <remarks>
/// <para>
/// Because it never changes, it can be used by many threads and shown many times, and a renderer needs to copy it to the GPU only once. For
/// pixels that change, there is <see cref="WritableBitmap"/>.
/// </para>
/// <para>
/// The first row is the top of the image. The rows follow each other without a gap. The memory is managed, so there is nothing to dispose.
/// </para>
/// </remarks>
[DebuggerDisplay("{Width} × {Height}, {Format}, {Alpha}")]
public sealed partial class Bitmap : ImageSource
{
    private readonly byte[] _pixels;
    private readonly Size32 _size;
    private ImagePyramid? _levels;

    // The copies of GetPart. A new array replaces it, so that many threads can read it.
    private (Rect32 Area, Bitmap Part)[] _parts = [];

    /// <summary>Creates a bitmap with a copy of pixels that follow each other without a gap.</summary>
    /// <param name="size">The width and the height, at least one pixel.</param>
    /// <param name="format">How the pixels are stored.</param>
    /// <param name="alpha">
    /// What their alpha means. A format without an alpha is <see cref="BitmapAlpha.Opaque"/>. The multiplied pixels of Skia, WPF and Cairo are
    /// <see cref="BitmapAlpha.PremultipliedEncoded"/>.
    /// </param>
    /// <param name="pixels">The rows, the top one first. With <see cref="BitmapAlpha.Opaque"/>, their alpha is ignored.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is not positive, or the format or the kind of alpha does not exist.</exception>
    /// <exception cref="ArgumentException">
    /// The format has no alpha, but <paramref name="alpha"/> says it has, there are too few pixels, or one bitmap cannot have so many.
    /// </exception>
    public Bitmap(Size32 size, BitmapFormat format, BitmapAlpha alpha, ReadOnlySpan<byte> pixels)
        : this(size, format, alpha, pixels, BitmapMemory.GetStride(size, format, alpha))
    {
    }

    /// <summary>Creates a bitmap with a copy of pixels that can have a gap after each row.</summary>
    /// <param name="size">The width and the height, at least one pixel.</param>
    /// <param name="format">How the pixels are stored.</param>
    /// <param name="alpha">
    /// What their alpha means. A format without an alpha is <see cref="BitmapAlpha.Opaque"/>. The multiplied pixels of Skia, WPF and Cairo are
    /// <see cref="BitmapAlpha.PremultipliedEncoded"/>.
    /// </param>
    /// <param name="pixels">The rows, the top one first. With <see cref="BitmapAlpha.Opaque"/>, their alpha is ignored.</param>
    /// <param name="stride">The number of bytes from the start of a row to the start of the next one.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The size is not positive, the format or the kind of alpha does not exist, or the stride is shorter than a row.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The format has no alpha, but <paramref name="alpha"/> says it has, there are too few pixels, or one bitmap cannot have so many.
    /// </exception>
    public Bitmap(Size32 size, BitmapFormat format, BitmapAlpha alpha, ReadOnlySpan<byte> pixels, int stride)
        : this(BitmapMemory.Allocate(size, format, alpha), size, format, alpha)
    {
        BitmapMemory.CheckSource(pixels, stride, size, Stride, nameof(pixels));
        BitmapMemory.CopyRows(pixels, stride, _pixels, Stride, Stride, size.Height);
        if (alpha == BitmapAlpha.Opaque)
        {
            PixelKernels.FillAlpha(_pixels, format);
        }
    }

    private Bitmap(byte[] pixels, Size32 size, BitmapFormat format, BitmapAlpha alpha, double? peakLuminance = null)
    {
        Debug.Assert(pixels.LongLength == BitmapMemory.GetLength(size, format, alpha));
        _pixels = pixels;
        _size = size;
        Format = format;
        Alpha = alpha;
        PeakLuminance = peakLuminance;
        Stride = size.Width * format.BytesPerPixel;
    }

    /// <summary>Creates a bitmap that takes an array without a copy. Nobody may change it afterwards.</summary>
    internal static Bitmap FromArray(byte[] pixels, Size32 size, BitmapFormat format, BitmapAlpha alpha, double? peakLuminance = null)
        => new(pixels, size, format, alpha, peakLuminance);

    /// <summary>Creates a bitmap and lets a method write its pixels, without a copy.</summary>
    /// <typeparam name="TState">The type of what the method needs.</typeparam>
    /// <param name="size">The width and the height, at least one pixel.</param>
    /// <param name="format">How the pixels are stored.</param>
    /// <param name="alpha">What their alpha means. A format without an alpha is <see cref="BitmapAlpha.Opaque"/>.</param>
    /// <param name="state">What the method needs to write the pixels.</param>
    /// <param name="write">
    /// Writes all rows, the top one first and without a gap. All bytes are 0 before. With <see cref="BitmapAlpha.Opaque"/>, it does not need to
    /// write an alpha.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">The size is not positive, or the format or the kind of alpha does not exist.</exception>
    /// <exception cref="ArgumentException">
    /// The format has no alpha, but <paramref name="alpha"/> says it has, or one bitmap cannot have so many pixels.
    /// </exception>
    /// <exception cref="ArgumentNullException"><paramref name="write"/> is null.</exception>
    public static Bitmap Create<TState>(Size32 size, BitmapFormat format, BitmapAlpha alpha, TState state, SpanAction<byte, TState> write) where TState : allows ref struct
    {
        ArgumentNullException.ThrowIfNull(write);
        var pixels = new byte[BitmapMemory.GetLength(size, format, alpha)];
        write(pixels, state);
        if (alpha == BitmapAlpha.Opaque)
        {
            PixelKernels.FillAlpha(pixels, format);
        }
        return new(pixels, size, format, alpha);
    }

    /// <inheritdoc />
    public override Size32 Size => _size;

    /// <summary>Gets the number of pixels in a row.</summary>
    public int Width => _size.Width;

    /// <summary>Gets the number of rows.</summary>
    public int Height => _size.Height;

    /// <summary>Gets how the pixels are stored.</summary>
    public BitmapFormat Format { get; }

    /// <summary>Gets what the alpha of the pixels means.</summary>
    public BitmapAlpha Alpha { get; }

    /// <summary>
    /// Gets the content peak luminance in candelas per square meter (such as PNG <c>cLLI</c> or <c>mDCV</c>), or <c>null</c> if unknown.
    /// Only kept for <see cref="BitmapFormat.RgbaF16Linear"/>, because the other formats end at normal white. Used by HDR highlight roll-off when
    /// rendering to a screen with lower headroom.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The peak is not finite or is not greater than zero.</exception>
    /// <exception cref="ArgumentException">A peak is given for a format other than <see cref="BitmapFormat.RgbaF16Linear"/>.</exception>
    public double? PeakLuminance
    {
        get;
        init
        {
            if (value is { } peak)
            {
                if (!(peak > 0 && double.IsFinite(peak)))
                {
                    throw new ArgumentOutOfRangeException(nameof(value), value, "The peak luminance must be a finite number greater than 0.");
                }
                if (Format != BitmapFormat.RgbaF16Linear)
                {
                    throw new ArgumentException("Only a bitmap in RgbaF16Linear can have a peak luminance.", nameof(value));
                }
            }
            field = value;
        }
    }

    /// <summary>Returns a bitmap with the same pixels and another <see cref="PeakLuminance"/>, without copying the pixels.</summary>
    /// <param name="peakLuminance">The peak luminance in candelas per square meter, or <see langword="null"/>.</param>
    /// <returns>This bitmap if the value is unchanged, otherwise a new bitmap sharing the same pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The peak is not finite or is not greater than zero.</exception>
    /// <exception cref="ArgumentException">A peak is given for a format other than <see cref="BitmapFormat.RgbaF16Linear"/>.</exception>
    public Bitmap WithPeakLuminance(double? peakLuminance)
        => PeakLuminance == peakLuminance ? this : new(_pixels, _size, Format, Alpha, peakLuminance);

    internal override bool IsOpaque => Alpha == BitmapAlpha.Opaque;

    internal override bool IsLive => PeakLuminance is not null;

    internal override bool DependsOnHeadroom => PeakLuminance is not null;

    internal override Rect32 GetChangesSince(ref long revision)
    {
        if (revision == 1)
        {
            return Rect32.Empty;
        }
        revision = 1;
        return new(Point32.Zero, Size);
    }

    /// <inheritdoc />
    internal override ImageColors Colors => Format.Colors;

    /// <summary>Gets the number of bytes of a row, which is also the distance to the next one.</summary>
    public int Stride { get; }

    /// <summary>Gets the image with its smaller levels, for renderers without a GPU.</summary>
    internal ImagePyramid Levels => _levels ?? Interlocked.CompareExchange(ref _levels, new(new(_pixels, _size, Format, Alpha), isLive: false), null) ?? _levels;

    /// <summary>The most parts that <see cref="GetPart"/> keeps.</summary>
    internal const int MaxParts = 64;

    /// <summary>Copies some pixels for a pattern. Other patterns can share recent copies up to the size of the bitmap.</summary>
    /// <param name="area">The pixels. It is not empty, and in the bitmap.</param>
    internal Bitmap GetPart(Rect32 area)
    {
        Bitmap? copy = null;
        while (true)
        {
            var parts = Volatile.Read(ref _parts);
            var first = parts.Length == MaxParts ? 1 : 0;
            var room = _pixels.LongLength;
            for (var i = 0; i < parts.Length; i++)
            {
                ref readonly var part = ref parts[i];
                if (part.Area == area)
                {
                    return part.Part;
                }
                if (i >= first)
                {
                    room -= part.Part._pixels.Length;
                }
            }
            if (copy is null)
            {
                var partPixels = BitmapMemory.Allocate(area.Size, Format, Alpha);
                var partStride = area.Width * Format.BytesPerPixel;
                BitmapMemory.CopyRows(_pixels.AsSpan(area.Top * Stride + area.Left * Format.BytesPerPixel), Stride, partPixels, partStride, partStride, area.Height);
                copy = new Bitmap(partPixels, area.Size, Format, Alpha, PeakLuminance);
            }
            if (copy._pixels.Length > room || Interlocked.CompareExchange(ref _parts, [.. parts.AsSpan(first), (area, copy)], parts) == parts)
            {
                return copy;
            }
        }
    }

    /// <summary>Gets the bytes of all rows, the top one first.</summary>
    public ReadOnlySpan<byte> Pixels => _pixels;

    /// <summary>Gets the backing byte array for internal non-copying readers (such as raw gain map pyramids).</summary>
    internal byte[] RawPixels => _pixels;

    /// <summary>Gets the bytes of a row.</summary>
    /// <param name="y">The number of the row. The top one is 0.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such row.</exception>
    public ReadOnlySpan<byte> GetRow(int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return _pixels.AsSpan(y * Stride, Stride);
    }

    /// <summary>Converts the pixels to another format. Their alpha keeps its meaning.</summary>
    /// <param name="format">The format of the result.</param>
    /// <returns>The new bitmap, or this one if it has the format already.</returns>
    /// <remarks>Colors that the format does not have are clipped, and gray is the luminance of the colors.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The format does not exist.</exception>
    /// <exception cref="ArgumentException">
    /// The format has no alpha, but this bitmap has. Say with <see cref="ConvertTo(BitmapFormat, BitmapAlpha)"/> that it can be lost. Or one
    /// bitmap cannot have so many pixels in this format.
    /// </exception>
    public Bitmap ConvertTo(BitmapFormat format) => ConvertTo(format, Alpha);

    /// <summary>Converts the pixels to another format and another kind of alpha.</summary>
    /// <param name="format">The format of the result.</param>
    /// <param name="alpha">
    /// What the alpha of the result means. <see cref="BitmapAlpha.Opaque"/> drops the alpha: each pixel shows its color as if nothing of it were
    /// transparent.
    /// </param>
    /// <returns>The new bitmap, or this one if it has the format and the alpha already.</returns>
    /// <remarks>
    /// Colors that the format does not have are clipped, and gray is the luminance of the colors. Colors that are
    /// multiplied by their alpha lose precision where it is small if the format has 8 bits, so convert to them last.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The format or the kind of alpha does not exist.</exception>
    /// <exception cref="ArgumentException">
    /// The format has no alpha, but <paramref name="alpha"/> says it has, or one bitmap cannot have so many pixels in this format.
    /// </exception>
    public Bitmap ConvertTo(BitmapFormat format, BitmapAlpha alpha)
    {
        var length = BitmapMemory.GetLength(_size, format, alpha);
        var peakLuminance = format == BitmapFormat.RgbaF16Linear ? PeakLuminance : null;
        if (format == Format && (alpha == Alpha || Alpha == BitmapAlpha.Opaque || format.IsLinear && IsMultiplied(Alpha) && IsMultiplied(alpha)))
        {
            // An opaque bitmap has full alpha. Linear halves have only one product, even at zero alpha.
            return alpha == Alpha ? this : new(_pixels, _size, format, alpha, peakLuminance);
        }

        var pixels = GC.AllocateUninitializedArray<byte>(length);
        if (!TryConvertDirectly(pixels, format, alpha))
        {
            // The rows follow each other without a gap, so a part does not have to end with one.
            var (oldSize, newSize) = (Format.BytesPerPixel, format.BytesPerPixel);
            var count = pixels.Length / newSize;
            using var buffer = new PooledBuffer<Color>(Math.Min(count, 1024));
            var colors = buffer.Span;
            for (var i = 0; i < count; i += colors.Length)
            {
                var part = colors[..Math.Min(colors.Length, count - i)];
                ColorKernels.Read(_pixels.AsSpan(i * oldSize, part.Length * oldSize), Format, Alpha, part);
                ColorKernels.Write(part, format, alpha, pixels.AsSpan(i * newSize, part.Length * newSize));
            }
        }
        return new(pixels, _size, format, alpha, peakLuminance);
    }

    // The conversions that need no linear light.
    private bool TryConvertDirectly(Span<byte> pixels, BitmapFormat format, BitmapAlpha alpha)
    {
        if (format is not (BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb) || alpha != Alpha && Alpha != BitmapAlpha.Opaque && (IsMultiplied(Alpha) || IsMultiplied(alpha)))
        {
            return false;
        }

        switch (Format)
        {
            case BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb when Format != format:
                PixelKernels.SwapRedBlue(_pixels, pixels);
                break;
            case BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb:
                _pixels.CopyTo(pixels);
                break;
            case BitmapFormat.Gray8Srgb:
                PixelKernels.Gray8ToRgba8(_pixels, pixels);
                return true;
            case BitmapFormat.Rgb10Srgb:
                PixelKernels.Rgb10ToRgba8(_pixels, pixels);
                if (format == BitmapFormat.Bgra8Srgb)
                {
                    PixelKernels.SwapRedBlue(pixels, pixels);
                }
                return true;
            default:
                return false;
        }
        if (alpha == BitmapAlpha.Opaque)
        {
            PixelKernels.FillAlpha(pixels, format);
        }
        return true;
    }

    private static bool IsMultiplied(BitmapAlpha alpha) => alpha is BitmapAlpha.PremultipliedLinear or BitmapAlpha.PremultipliedEncoded;

    /// <inheritdoc />
    public override string ToString() => $"{nameof(Bitmap)} {Width} × {Height}, {Format}, {Alpha}";
}
