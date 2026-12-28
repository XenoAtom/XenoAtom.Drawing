// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

public sealed partial class DrawingSurface
{
    /// <summary>Replaces pixels without blending. The first row is at the top and the rows follow one another without gaps.</summary>
    /// <remarks>
    /// For <see cref="BitmapFormat.RgbaF16Linear"/>, <see cref="Half.NaN"/> becomes 0, infinite colors are clamped to ±65,504 with their sign, and alpha is
    /// clamped to 0 to 1 (with <see cref="Half.NaN"/> becoming 0, or 1 on an opaque surface).
    /// </remarks>
    /// <param name="area">A nonempty rectangle inside the surface.</param>
    /// <param name="format">
    /// The pixel format: <see cref="BitmapFormat.Rgba8Srgb"/>, <see cref="BitmapFormat.Bgra8Srgb"/>, <see cref="BitmapFormat.Rgba8DisplayP3"/> or
    /// <see cref="BitmapFormat.RgbaF16Linear"/>.
    /// </param>
    /// <param name="alpha">
    /// How to read the alpha: <see cref="BitmapAlpha.Straight"/>, <see cref="BitmapAlpha.Opaque"/>, <see cref="BitmapAlpha.PremultipliedEncoded"/>, or
    /// <see cref="BitmapAlpha.PremultipliedLinear"/> with <see cref="BitmapFormat.RgbaF16Linear"/>.
    /// </param>
    /// <param name="pixels">The new pixels. An opaque surface ignores the alpha of straight colors.</param>
    /// <exception cref="ArgumentException">There are too few bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The rectangle is empty, outside the surface or too large for one byte array, or a value does not exist.</exception>
    /// <exception cref="NotSupportedException">The format or alpha is not supported for surface transfers.</exception>
    /// <exception cref="ObjectDisposedException">The surface or its renderer is disposed.</exception>
    public void Write(Rect32 area, BitmapFormat format, BitmapAlpha alpha, ReadOnlySpan<byte> pixels)
        => _view.Write(area, pixels, null, format, alpha);

    /// <summary>Replaces pixels without blending, with a given distance between rows.</summary>
    /// <param name="area">A nonempty rectangle inside the surface.</param>
    /// <param name="format">
    /// The pixel format: <see cref="BitmapFormat.Rgba8Srgb"/>, <see cref="BitmapFormat.Bgra8Srgb"/>, <see cref="BitmapFormat.Rgba8DisplayP3"/> or
    /// <see cref="BitmapFormat.RgbaF16Linear"/>.
    /// </param>
    /// <param name="alpha">
    /// How to read the alpha: <see cref="BitmapAlpha.Straight"/>, <see cref="BitmapAlpha.Opaque"/>, <see cref="BitmapAlpha.PremultipliedEncoded"/>, or
    /// <see cref="BitmapAlpha.PremultipliedLinear"/> with <see cref="BitmapFormat.RgbaF16Linear"/>.
    /// </param>
    /// <param name="pixels">The new pixels. An opaque surface ignores the alpha of straight colors.</param>
    /// <param name="stride">The distance in bytes from the start of one row to the start of the next.</param>
    /// <inheritdoc cref="Write(Rect32, BitmapFormat, BitmapAlpha, ReadOnlySpan{byte})" path="/remarks"/>
    /// <inheritdoc cref="Write(Rect32, BitmapFormat, BitmapAlpha, ReadOnlySpan{byte})" path="/exception"/>
    /// <exception cref="ArgumentOutOfRangeException">The stride is shorter than one row.</exception>
    public void Write(Rect32 area, BitmapFormat format, BitmapAlpha alpha, ReadOnlySpan<byte> pixels, int stride)
        => _view.Write(area, pixels, stride, format, alpha);

    /// <summary>Starts a copy of the current pixels of a rectangle. On a GPU it returns without waiting for the copy.</summary>
    /// <remarks>
    /// To produce float16 HTML <c>ImageData</c> in sRGB or Display P3, read <see cref="BitmapFormat.RgbaF16Linear"/> with <see cref="BitmapAlpha.Straight"/>
    /// and apply the Display P3 matrix (if needed) and mirrored sRGB curve in <see cref="float"/>. Across [0, 1] this shifts by at most 0.000031 in sRGB
    /// and 0.00034 in Display P3 (smaller than the 0.00049 half-float error of a browser's premultiplied float16 store), while encoded values above 106.9
    /// saturate at 65,504 when linearized.
    /// </remarks>
    /// <param name="area">A nonempty rectangle inside the surface.</param>
    /// <param name="format">
    /// The pixel format: <see cref="BitmapFormat.Rgba8Srgb"/>, <see cref="BitmapFormat.Bgra8Srgb"/>, <see cref="BitmapFormat.Rgba8DisplayP3"/> or
    /// <see cref="BitmapFormat.RgbaF16Linear"/>.
    /// </param>
    /// <param name="alpha">
    /// The alpha to return: <see cref="BitmapAlpha.Straight"/>, <see cref="BitmapAlpha.Opaque"/>, <see cref="BitmapAlpha.PremultipliedEncoded"/>, or
    /// <see cref="BitmapAlpha.PremultipliedLinear"/> with <see cref="BitmapFormat.RgbaF16Linear"/>.
    /// </param>
    /// <returns>The read. Dispose it when the pixels are no longer needed.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The rectangle is empty, outside the surface or too large for one byte array, or a value does not exist.</exception>
    /// <exception cref="NotSupportedException">The format or alpha is not supported for surface transfers.</exception>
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
        var transfer = SurfaceTransfer.Create(Size, area, format, alpha, Options, Storage);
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
        var transfer = SurfaceTransfer.Create(Size, area, format, alpha, Options, Storage);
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
internal readonly record struct SurfaceTransfer(Size32 Size, BitmapFormat Format, BitmapAlpha Alpha, BlendSpace SurfaceSpace, bool IsFloat16, BitmapAlpha Storage)
{
    public int RowLength => Size.Width * Format.BytesPerPixel;
    public int StorageRowLength => Size.Width * (IsFloat16 ? 8 : 4);

    private BitmapFormat StorageFormat => IsFloat16 ? BitmapFormat.RgbaF16Linear
        : SurfaceSpace.IsDisplayP3() ? BitmapFormat.Rgba8DisplayP3 : BitmapFormat.Rgba8Srgb;

    public static SurfaceTransfer Create(Size32 size, Rect32 area, BitmapFormat format, BitmapAlpha alpha, SurfaceOptions options, BitmapAlpha storage)
    {
        var maxBytes = options.IsFloat16 || format == BitmapFormat.RgbaF16Linear ? 8 : 4;
        if (!new Rect32(Point32.Zero, size).Contains(area) || (long)area.Width * area.Height > Array.MaxLength / maxBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(area), area, "The rectangle must have pixels inside the surface and fit in one byte array.");
        }
        if (format is not (BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb or BitmapFormat.Rgba8DisplayP3 or BitmapFormat.RgbaF16Linear))
        {
            if (!Enum.IsDefined(format))
            {
                throw new ArgumentOutOfRangeException(nameof(format));
            }
            throw new NotSupportedException($"The surface cannot transfer {format}.");
        }
        var validAlpha = alpha is BitmapAlpha.Straight or BitmapAlpha.Opaque or BitmapAlpha.PremultipliedEncoded
            || (format == BitmapFormat.RgbaF16Linear && alpha == BitmapAlpha.PremultipliedLinear);
        if (!validAlpha)
        {
            if (!Enum.IsDefined(alpha))
            {
                throw new ArgumentOutOfRangeException(nameof(alpha));
            }
            throw new NotSupportedException($"The surface cannot transfer {alpha}.");
        }
        return new(area.Size, format, alpha, options.BlendSpace, options.IsFloat16, storage);
    }

    public void Read(ReadOnlySpan<byte> source, int stride, Span<byte> pixels, int step)
        => Copy(source, stride, StorageFormat, Storage, isSourceEncodedFloat: IsFloat16 && SurfaceSpace.IsEncoded(), pixels, step, Format, Alpha, isTargetEncodedFloat: false, isWrite: false);

    public void Write(ReadOnlySpan<byte> pixels, int step, Span<byte> target, int stride)
        => Copy(pixels, step, Format, Alpha, isSourceEncodedFloat: false, target, stride, StorageFormat, Storage, isTargetEncodedFloat: IsFloat16 && SurfaceSpace.IsEncoded(), isWrite: true);

    private void Copy(
        ReadOnlySpan<byte> source, int stride, BitmapFormat from, BitmapAlpha input, bool isSourceEncodedFloat,
        Span<byte> target, int step, BitmapFormat to, BitmapAlpha output, bool isTargetEncodedFloat, bool isWrite)
    {
        var fromBpp = from.BytesPerPixel;
        var toBpp = to.BytesPerPixel;
        var srcRowLen = Size.Width * fromBpp;
        var dstRowLen = Size.Width * toBpp;

        // Direct 8-bit fast path when both sides have the same 8-bit primaries (sRGB/BGRA or Display P3).
        var isSameBytePrimaries = !isSourceEncodedFloat && !isTargetEncodedFloat && fromBpp == 4 && toBpp == 4
            && (from == BitmapFormat.Rgba8DisplayP3) == (to == BitmapFormat.Rgba8DisplayP3);
        var isSameEncodedSpace = (isSourceEncodedFloat || isTargetEncodedFloat) && SurfaceSpace.IsEncoded()
            && ((SurfaceSpace.IsDisplayP3() && (from == BitmapFormat.Rgba8DisplayP3 || to == BitmapFormat.Rgba8DisplayP3))
                || (!SurfaceSpace.IsDisplayP3() && (from is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb || to is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb)));

        Span<Color> colors = stackalloc Color[128];
        for (var y = 0; y < Size.Height; y++)
        {
            var row = source.Slice(y * stride, srcRowLen);
            var result = target.Slice(y * step, dstRowLen);
            if (isSameBytePrimaries)
            {
                if (input == BitmapAlpha.Opaque || (input == BitmapAlpha.Straight && output == BitmapAlpha.Opaque))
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
            }
            if (from == BitmapFormat.RgbaF16Linear && to == BitmapFormat.RgbaF16Linear && !isSourceEncodedFloat && !isTargetEncodedFloat)
            {
                if ((input == BitmapAlpha.Opaque && output == BitmapAlpha.Opaque)
                    || (input is BitmapAlpha.PremultipliedLinear or BitmapAlpha.PremultipliedEncoded && output is BitmapAlpha.PremultipliedLinear or BitmapAlpha.PremultipliedEncoded))
                {
                    if (isWrite)
                    {
                        SanitizeHalfRow(row, result, output == BitmapAlpha.Opaque);
                    }
                    else
                    {
                        row.CopyTo(result);
                        if (output == BitmapAlpha.Opaque)
                        {
                            PixelKernels.FillAlpha(result, to);
                        }
                    }
                    continue;
                }
            }

            for (var x = 0; x < Size.Width; x += colors.Length)
            {
                var count = Math.Min(colors.Length, Size.Width - x);
                var part = colors[..count];
                var srcChunk = row.Slice(x * fromBpp, count * fromBpp);
                var dstChunk = result.Slice(x * toBpp, count * toBpp);
                if (isSameEncodedSpace)
                {
                    ColorKernels.ReadEncoded(srcChunk, from, input, part, SurfaceSpace, isSourceEncodedFloat);
                    if (input == BitmapAlpha.Opaque)
                    {
                        FillAlphaOne(part);
                    }
                    ColorKernels.WriteEncoded(part, to, output, dstChunk, SurfaceSpace, isTargetEncodedFloat);
                    continue;
                }
                if (isSourceEncodedFloat)
                {
                    ColorKernels.ReadEncoded(srcChunk, from, input, part, SurfaceSpace, isEncodedFloat: true);
                    var vectors = MemoryMarshal.Cast<Color, Vector128<float>>(part);
                    foreach (ref var color in vectors)
                    {
                        color = ColorKernels.Decode(color).WithElement(3, input == BitmapAlpha.Opaque ? 1f : Math.Clamp(color[3], 0f, 1f));
                    }
                    if (SurfaceSpace.IsDisplayP3())
                    {
                        ColorKernels.FromDisplayP3(vectors);
                    }
                }
                else
                {
                    ColorKernels.Read(srcChunk, from, input, part);
                    if (from == BitmapFormat.RgbaF16Linear)
                    {
                        SanitizeFloatColors(part, input);
                    }
                    else if (input == BitmapAlpha.Opaque)
                    {
                        FillAlphaOne(part);
                    }
                }

                if (isTargetEncodedFloat)
                {
                    var vectors = MemoryMarshal.Cast<Color, Vector128<float>>(part);
                    if (SurfaceSpace.IsDisplayP3())
                    {
                        ColorKernels.ToDisplayP3(vectors);
                    }
                    foreach (ref var color in vectors)
                    {
                        color = ColorKernels.EncodeSrgb(color).WithElement(3, color[3]);
                    }
                    ColorKernels.WriteEncoded(part, to, output, dstChunk, SurfaceSpace, isEncodedFloat: true);
                }
                else
                {
                    ColorKernels.Write(part, to, output, dstChunk);
                }
            }
        }
    }

    private static void FillAlphaOne(Span<Color> colors)
    {
        foreach (ref var color in MemoryMarshal.Cast<Color, Vector128<float>>(colors))
        {
            color = color.WithElement(3, 1f);
        }
    }

    internal static void SanitizeHalfRow(ReadOnlySpan<byte> source, Span<byte> target, bool isOpaque)
    {
        var src = MemoryMarshal.Cast<byte, ushort>(source);
        var dst = MemoryMarshal.Cast<byte, ushort>(target);
        var i = 0;
        if (Vector128.IsHardwareAccelerated && src.Length >= 8)
        {
            var signMask = Vector128.Create((ushort)0x8000);
            var magMask = Vector128.Create((ushort)0x7FFF);
            var maxFinite = Vector128.Create((ushort)0x7BFF);
            var infBits = Vector128.Create((ushort)0x7C00);
            var oneBits = Vector128.Create((ushort)0x3C00);
            var alphaMask = Vector128.Create((ushort)0, 0, 0, 0xFFFF, 0, 0, 0, 0xFFFF);
            ref var srcRef = ref MemoryMarshal.GetReference(src);
            ref var dstRef = ref MemoryMarshal.GetReference(dst);
            var end = src.Length & ~7;
            for (; i < end; i += 8)
            {
                var v = Vector128.LoadUnsafe(ref srcRef, (nuint)i);
                var magnitude = v & magMask;
                var sign = v & signMask;
                var isNotNan = Vector128.LessThanOrEqual(magnitude, infBits);
                var color = (Vector128.Min(magnitude, maxFinite) | sign) & isNotNan;
                var alpha = isOpaque
                    ? oneBits
                    : Vector128.Min(magnitude, oneBits) & Vector128.Equals(sign, Vector128<ushort>.Zero) & isNotNan;
                Vector128.ConditionalSelect(alphaMask, alpha, color).StoreUnsafe(ref dstRef, (nuint)i);
            }
        }
        if (i < src.Length)
        {
            SanitizeHalfRowScalar(source[(i * 2)..], target[(i * 2)..], isOpaque);
        }
    }

    internal static void SanitizeHalfRowScalar(ReadOnlySpan<byte> source, Span<byte> target, bool isOpaque)
    {
        var src = MemoryMarshal.Cast<byte, ushort>(source);
        var dst = MemoryMarshal.Cast<byte, ushort>(target);
        for (var i = 0; i < src.Length; i += 4)
        {
            dst[i] = SanitizeHalfColor(src[i]);
            dst[i + 1] = SanitizeHalfColor(src[i + 1]);
            dst[i + 2] = SanitizeHalfColor(src[i + 2]);
            dst[i + 3] = isOpaque ? (ushort)0x3C00 : SanitizeHalfAlpha(src[i + 3]);
        }

        static ushort SanitizeHalfColor(ushort v)
        {
            var magnitude = (ushort)(v & 0x7FFF);
            return magnitude > 0x7C00 ? (ushort)0 : (ushort)(Math.Min(magnitude, (ushort)0x7BFF) | (v & 0x8000));
        }

        static ushort SanitizeHalfAlpha(ushort v)
        {
            var magnitude = (ushort)(v & 0x7FFF);
            return (v & 0x8000) != 0 || magnitude > 0x7C00 ? (ushort)0 : Math.Min(magnitude, (ushort)0x3C00);
        }
    }

    private static void SanitizeFloatColors(Span<Color> colors, BitmapAlpha alpha)
    {
        var isOpaque = alpha == BitmapAlpha.Opaque;
        var minBound = Vector128.Create(-65504f, -65504f, -65504f, isOpaque ? 1f : 0f);
        var maxBound = Vector128.Create(65504f, 65504f, 65504f, 1f);
        var nanFallback = Vector128.Create(0f, 0f, 0f, isOpaque ? 1f : 0f);
        foreach (ref var color in MemoryMarshal.Cast<Color, Vector128<float>>(colors))
        {
            var isNumber = Vector128.Equals(color, color);
            var clamped = VectorHelper.Min(VectorHelper.Max(color, minBound), maxBound);
            color = Vector128.ConditionalSelect(isNumber, clamped, nanFallback);
        }
    }
}
