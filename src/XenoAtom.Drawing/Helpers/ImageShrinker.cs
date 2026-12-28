// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>The pixels of an image in memory. The rows follow each other without a gap.</summary>
/// <param name="Bytes">The rows. It can be longer.</param>
/// <param name="Size">The width and the height.</param>
/// <param name="Format">The format of the pixels.</param>
/// <param name="Alpha">What their alpha means.</param>
/// <param name="IsEncodedFloat">Whether half-float pixels store encoded products of an encoded float surface.</param>
internal readonly record struct ImagePixels(byte[] Bytes, Size32 Size, BitmapFormat Format, BitmapAlpha Alpha, bool IsEncodedFloat = false)
{
    /// <summary>Gets the number of bytes of a pixel.</summary>
    public int BytesPerPixel { get; } = Format.BytesPerPixel;

    /// <summary>Gets the number of bytes of a row.</summary>
    public int Stride => Size.Width * BytesPerPixel;

    /// <summary>Gets the bytes of a row.</summary>
    public ReadOnlySpan<byte> GetRow(int y) => Bytes.AsSpan(y * Stride, Stride);
}

/// <summary>Makes smaller images for a renderer without a GPU. The levels of a <c>LargeImage</c> come from <see cref="ImageReducer"/>.</summary>
internal static class ImageShrinker
{
    // The number of new pixels of a row that are made at once. Their colors stay in the cache of the processor.
    private const int PartLength = 512;

    /// <summary>Halves the width and the height of an image, rounded down, but not below 1. Each pixel is the mean of what it covers, in linear light.</summary>
    /// <param name="pixels">All rows of the image.</param>
    /// <param name="size">Its size.</param>
    /// <param name="format">The format of the pixels.</param>
    /// <param name="alpha">What their alpha means.</param>
    /// <param name="memory">Gets the result if it is long enough. Otherwise, the result has a new array.</param>
    /// <param name="isFloat">Whether to write half floats even for an 8-bit source format.</param>
    /// <param name="isEncodedFloat">Whether half-float pixels store encoded products of an encoded float surface.</param>
    /// <param name="cancellation">How to stop the reduction of a large image.</param>
    /// <returns>The smaller image. Its colors are multiplied by their alpha if it has one.</returns>
    public static ImagePixels Halve(ReadOnlySpan<byte> pixels, Size32 size, BitmapFormat format, BitmapAlpha alpha, byte[]? memory = null, bool isFloat = false, bool isEncodedFloat = false, FrameCancellation? cancellation = null)
    {
        var next = new Size32(Math.Max(1, size.Width / 2), Math.Max(1, size.Height / 2));
        // Half of a long gray line can still have more pixels than an array of four bytes per pixel can hold.
        var nextFormat = isFloat ? BitmapFormat.RgbaF16Linear
            : format == BitmapFormat.Gray8Srgb && Math.Max(next.Width, next.Height) > ushort.MaxValue ? format
            : ImageReducer.GetFormat(format);
        var nextAlpha = alpha == BitmapAlpha.Opaque ? BitmapAlpha.Opaque : BitmapAlpha.PremultipliedLinear;
        var (pixelSize, nextPixelSize) = (format.BytesPerPixel, nextFormat.BytesPerPixel);
        var (stride, nextStride) = (size.Width * pixelSize, next.Width * nextPixelSize);
        var length = checked(next.Height * nextStride);
        var result = memory is not null && memory.Length >= length ? memory : GC.AllocateUninitializedArray<byte>(length);

        // A new pixel can have a share of three old ones, so a part needs one more than two for each.
        var maxCount = Math.Min(size.Width, 2 * PartLength + 1);
        using var colorBuffer = new PooledBuffer<Vector4>(maxCount);
        using var sumBuffer = new PooledBuffer<Vector128<float>>(maxCount);
        for (var y = 0; y < next.Height; y++)
        {
            for (var start = 0; start < next.Width; start += PartLength)
            {
                if ((y & 15) == 0 || (start > 0 && (start & 16383) == 0))
                {
                    cancellation?.Check();
                }
                var count = Math.Min(maxCount, size.Width - 2 * start);
                var colors = colorBuffer.Span[..count];
                var sums = sumBuffer.Span[..count];
                sums.Clear();
                for (var i = 0; i < 3; i++)
                {
                    var share = GetShare(y, i, size.Height);
                    if (share > 0)
                    {
                        ReadRow(pixels.Slice((2 * y + i) * stride + 2 * start * pixelSize, count * pixelSize), format, alpha, colors, isEncodedFloat);
                        for (var x = 0; x < colors.Length; x++)
                        {
                            sums[x] += colors[x].AsVector128() * share;
                        }
                    }
                }

                // The row above is not needed any more.
                var nextColors = colors[..Math.Min(PartLength, next.Width - start)];
                AddColumns(sums, start, size.Width, nextColors);
                ColorKernels.Write(MemoryMarshal.Cast<Vector4, Color>(nextColors), nextFormat.WithSrgbPrimaries, BitmapAlpha.Straight, result.AsSpan(y * nextStride + start * nextPixelSize, nextColors.Length * nextPixelSize));
            }
        }
        return new(result, next, nextFormat, nextAlpha);
    }

    /// <summary>Reads pixels as a texture of the GPU has them: in linear light, multiplied by their alpha, with the primaries of their format, and all numbers finite.</summary>
    /// <param name="row">The bytes of the pixels.</param>
    /// <param name="format">Their format.</param>
    /// <param name="alpha">What their alpha means.</param>
    /// <param name="colors">Gets the colors, one for each pixel.</param>
    /// <param name="isEncodedFloat">Whether half-float pixels store encoded products of an encoded float surface.</param>
    public static void ReadRow(ReadOnlySpan<byte> row, BitmapFormat format, BitmapAlpha alpha, Span<Vector4> colors, bool isEncodedFloat = false)
    {
        if (alpha == BitmapAlpha.Opaque && format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb or BitmapFormat.Rgba8DisplayP3)
        {
            // Photos nearly always are like this.
            SrgbKernels.DecodeOpaque(MemoryMarshal.Cast<byte, uint>(row), format == BitmapFormat.Bgra8Srgb, colors);
            return;
        }

        // Light that is multiplied stays as it is.
        var isEncodedProduct = alpha == BitmapAlpha.PremultipliedEncoded && !format.IsLinear;
        ColorKernels.Read(row, format.WithSrgbPrimaries, isEncodedProduct ? alpha : BitmapAlpha.Straight, MemoryMarshal.Cast<Vector4, Color>(colors));
        if (format == BitmapFormat.RgbaF16Linear)
        {
            if (isEncodedFloat)
            {
                foreach (ref var color in colors)
                {
                    var clean = Clean(color.AsVector128(), alpha);
                    var opacity = clean.GetElement(3);
                    color = opacity > 0
                        ? (VectorMath.DecodeSrgb(clean / opacity) * opacity).WithElement(3, opacity).AsVector4()
                        : default;
                }
                return;
            }
            foreach (ref var color in colors)
            {
                color = Clean(color.AsVector128(), alpha).AsVector4();
            }
        }
        else if (alpha == BitmapAlpha.Straight || isEncodedProduct)
        {
            foreach (ref var color in colors)
            {
                var opacity = color.W;
                color = (color.AsVector128() * opacity).WithElement(3, opacity).AsVector4();
            }
        }
        else if (alpha == BitmapAlpha.Opaque && format.HasAlpha)
        {
            foreach (ref var color in colors)
            {
                color.W = 1;
            }
        }
    }

    // Makes a part of a new row, which begins at a new pixel, from the sums of the old rows. It is a method of its own so that its values stay in registers.
    private static void AddColumns(ReadOnlySpan<Vector128<float>> sums, int start, int width, Span<Vector4> colors)
    {
        for (var x = 0; x < colors.Length; x++)
        {
            var sum = Vector128<float>.Zero;
            for (var i = 0; i < 3; i++)
            {
                var share = GetShare(start + x, i, width);
                sum += share > 0 ? sums[2 * x + i] * share : default;
            }
            colors[x] = sum.AsVector4();
        }
    }

    // As in ImageReduce.glsl.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetShare(int index, int part, int size)
    {
        if (size == 1)
        {
            return part == 0 ? 1 : 0;
        }
        if ((size & 1) == 0)
        {
            return part < 2 ? 0.5f : 0;
        }
        var count = size / 2;
        return (part == 0 ? count - index : part == 1 ? count : index + 1) / (float)size;
    }

    // As in ImageRead.glsl: numbers that are not finite would spread to other pixels.
    private static Vector128<float> Clean(Vector128<float> color, BitmapAlpha alpha)
    {
        const float max = 65504;
        color = Vector128.ConditionalSelect(Vector128.Equals(color, color), color, Vector128<float>.Zero);
        color = VectorHelper.Min(VectorHelper.Max(color, Vector128.Create(-max)), Vector128.Create(max));
        var opacity = alpha == BitmapAlpha.Opaque ? 1 : Math.Clamp(color.GetElement(3), 0, 1);
        return (alpha == BitmapAlpha.Straight ? color * opacity : color).WithElement(3, opacity);
    }
}
