// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

public sealed partial class DrawingSurface
{
    /// <summary>Replaces pixels without blending. The first row is at the top and the rows follow one another without gaps.</summary>
    /// <param name="area">A nonempty rectangle inside the surface.</param>
    /// <param name="pixels">The new pixels. An opaque surface ignores the alpha of straight colors.</param>
    /// <param name="format">The order of the bytes, <see cref="BitmapFormat.Rgba8Srgb"/> or <see cref="BitmapFormat.Bgra8Srgb"/>.</param>
    /// <param name="alpha">How to read the alpha, <see cref="BitmapAlpha.Straight"/>, <see cref="BitmapAlpha.Opaque"/> or <see cref="BitmapAlpha.PremultipliedEncoded"/>.</param>
    /// <exception cref="ArgumentException">There are too few bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The rectangle is empty, outside the surface or too large for one byte array, or a value does not exist.</exception>
    /// <exception cref="NotSupportedException">The format is not RGBA or BGRA in sRGB bytes, or the alpha is not straight, opaque or <see cref="BitmapAlpha.PremultipliedEncoded"/>.</exception>
    /// <exception cref="ObjectDisposedException">The surface or its renderer is disposed.</exception>
    public void Write(Rect32 area, ReadOnlySpan<byte> pixels, BitmapFormat format, BitmapAlpha alpha)
        => _view.Write(area, pixels, null, format, alpha);

    /// <summary>Replaces pixels without blending, with a given distance between rows.</summary>
    /// <param name="area">A nonempty rectangle inside the surface.</param>
    /// <param name="pixels">The new pixels. An opaque surface ignores the alpha of straight colors.</param>
    /// <param name="format">The order of the bytes, <see cref="BitmapFormat.Rgba8Srgb"/> or <see cref="BitmapFormat.Bgra8Srgb"/>.</param>
    /// <param name="alpha">How to read the alpha, <see cref="BitmapAlpha.Straight"/>, <see cref="BitmapAlpha.Opaque"/> or <see cref="BitmapAlpha.PremultipliedEncoded"/>.</param>
    /// <param name="stride">The distance in bytes from the start of one row to the start of the next.</param>
    /// <inheritdoc cref="Write(Rect32, ReadOnlySpan{byte}, BitmapFormat, BitmapAlpha)" path="/exception"/>
    /// <exception cref="ArgumentOutOfRangeException">The stride is shorter than one row.</exception>
    public void Write(Rect32 area, ReadOnlySpan<byte> pixels, int stride, BitmapFormat format, BitmapAlpha alpha)
        => _view.Write(area, pixels, stride, format, alpha);

    /// <summary>Starts a copy of the current pixels of a rectangle. On a GPU it returns without waiting for the copy.</summary>
    /// <param name="area">A nonempty rectangle inside the surface.</param>
    /// <param name="format">The order of the bytes, <see cref="BitmapFormat.Rgba8Srgb"/> or <see cref="BitmapFormat.Bgra8Srgb"/>.</param>
    /// <param name="alpha">The alpha to return, <see cref="BitmapAlpha.Straight"/>, <see cref="BitmapAlpha.Opaque"/> or <see cref="BitmapAlpha.PremultipliedEncoded"/>.</param>
    /// <returns>The read. Dispose it when the pixels are no longer needed.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The rectangle is empty, outside the surface or too large for one byte array, or a value does not exist.</exception>
    /// <exception cref="NotSupportedException">The format is not RGBA or BGRA in sRGB bytes, or the alpha is not straight, opaque or <see cref="BitmapAlpha.PremultipliedEncoded"/>.</exception>
    /// <exception cref="ObjectDisposedException">The surface or its renderer is disposed.</exception>
    public SurfaceRead BeginRead(Rect32 area, BitmapFormat format, BitmapAlpha alpha) => _view.BeginRead(area, format, alpha);
}

internal abstract partial class SurfaceView
{
    private UnsafeList<SurfaceReadBuffer> _reads = new();

    protected abstract SurfaceReadBuffer CreateRead();
    protected abstract void Write(SurfacePixels previous, SurfacePixels target, Rect32 area, ReadOnlySpan<byte> pixels, int stride, in SurfaceTransfer transfer);

    public void Write(Rect32 area, ReadOnlySpan<byte> pixels, int? stride, BitmapFormat format, BitmapAlpha alpha)
    {
        var previous = Current;
        var transfer = SurfaceTransfer.Create(Size, area, format, alpha, Storage);
        var step = stride ?? transfer.RowLength;
        BitmapMemory.CheckSource(pixels, step, area.Size, transfer.RowLength, nameof(pixels));
        var target = previous.CanWrite ? previous : GetSpare();
        try
        {
            Write(previous, target, area, pixels, step, transfer);
            Publish(previous, target, area);
        }
        catch
        {
            if (previous != target && !_spares.AsSpan().Contains(target))
            {
                target.EndRead();
            }
            throw;
        }
    }

    public SurfaceRead BeginRead(Rect32 area, BitmapFormat format, BitmapAlpha alpha)
    {
        var current = Current;
        var transfer = SurfaceTransfer.Create(Size, area, format, alpha, Storage);
        foreach (var buffer in _reads.AsSpan())
        {
            if (buffer.TryBegin(current, area, transfer, out var read))
            {
                return read;
            }
        }
        // Keep room for several frames. Older reads keep their own memory until their caller is done.
        if (_reads.Count == 3)
        {
            _reads[0].Close();
            _reads.RemoveAt(0);
        }
        var next = CreateRead();
        _reads.Add(next);
        next.TryBegin(current, area, transfer, out var result);
        return result;
    }
}

/// <summary>The rows of a read or a write. Stored colors in linear light are multiplied before encoding.</summary>
internal readonly record struct SurfaceTransfer(Size32 Size, BitmapFormat Format, BitmapAlpha Alpha, BitmapAlpha Storage)
{
    public int RowLength => Size.Width * 4;

    public static SurfaceTransfer Create(Size32 size, Rect32 area, BitmapFormat format, BitmapAlpha alpha, BitmapAlpha storage)
    {
        if (!new Rect32(Point32.Zero, size).Contains(area) || (long)area.Width * area.Height > Array.MaxLength / 4)
        {
            throw new ArgumentOutOfRangeException(nameof(area), area, "The rectangle must have pixels inside the surface and fit in one byte array.");
        }
        if (format is not (BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb))
        {
            if (!Enum.IsDefined(format))
            {
                throw new ArgumentOutOfRangeException(nameof(format));
            }
            throw new NotSupportedException($"The surface cannot transfer {format}.");
        }
        if (alpha is not (BitmapAlpha.Straight or BitmapAlpha.Opaque or BitmapAlpha.PremultipliedEncoded))
        {
            if (!Enum.IsDefined(alpha))
            {
                throw new ArgumentOutOfRangeException(nameof(alpha));
            }
            throw new NotSupportedException($"The surface cannot transfer {alpha}.");
        }
        return new(area.Size, format, alpha, storage);
    }

    public void Read(ReadOnlySpan<byte> source, int stride, Span<byte> pixels, int step)
        => Copy(source, stride, BitmapFormat.Rgba8Srgb, Storage, pixels, step, Format, Alpha);

    public void Write(ReadOnlySpan<byte> pixels, int step, Span<byte> target, int stride)
        => Copy(pixels, step, Format, Alpha, target, stride, BitmapFormat.Rgba8Srgb, Storage);

    private void Copy(ReadOnlySpan<byte> source, int stride, BitmapFormat from, BitmapAlpha input, Span<byte> target, int step, BitmapFormat to, BitmapAlpha output)
    {
        Span<Color> colors = stackalloc Color[128];
        for (var y = 0; y < Size.Height; y++)
        {
            var row = source.Slice(y * stride, RowLength);
            var result = target.Slice(y * step, RowLength);
            if (input == BitmapAlpha.Opaque || input == BitmapAlpha.Straight && output == BitmapAlpha.Opaque)
            {
                if (from == to)
                {
                    row.CopyTo(result);
                }
                else
                {
                    PixelKernels.SwapRedBlue(row, result);
                }
                PixelKernels.FillAlpha(result, to);
                continue;
            }
            if (input != BitmapAlpha.PremultipliedLinear && output != BitmapAlpha.PremultipliedLinear)
            {
                PixelKernels.ConvertProducts(row, result, input, output);
                if (from != to)
                {
                    PixelKernels.SwapRedBlue(result, result);
                }
                if (output == BitmapAlpha.Opaque)
                {
                    PixelKernels.FillAlpha(result, to);
                }
                continue;
            }
            for (var x = 0; x < Size.Width; x += colors.Length)
            {
                var part = colors[..Math.Min(colors.Length, Size.Width - x)];
                ColorKernels.Read(row.Slice(x * 4, part.Length * 4), from, input, part);
                ColorKernels.Write(part, to, output, result.Slice(x * 4, part.Length * 4));
            }
        }
    }
}
