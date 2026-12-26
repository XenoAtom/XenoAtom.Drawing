// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>The pixels of an image in memory. The rows follow each other without a gap.</summary>
/// <param name="Bytes">The rows. It can be longer.</param>
/// <param name="Size">The width and the height.</param>
/// <param name="Format">The format of the pixels.</param>
/// <param name="Alpha">What their alpha means.</param>
internal readonly record struct ImagePixels(byte[] Bytes, Size32 Size, BitmapFormat Format, BitmapAlpha Alpha)
{
    /// <summary>Gets the number of bytes of a pixel.</summary>
    public int BytesPerPixel { get; } = Format.BytesPerPixel;

    /// <summary>Gets the number of bytes of a row.</summary>
    public int Stride => Size.Width * BytesPerPixel;

    /// <summary>Gets the bytes of a row.</summary>
    public ReadOnlySpan<byte> GetRow(int y) => Bytes.AsSpan(y * Stride, Stride);
}

/// <summary>Makes smaller images with the processor: for a renderer without a GPU, and for what is too large for a texture.</summary>
internal static class ImageShrinker
{
    /// <summary>Halves the width and the height until an image has a size. Each pixel is the mean of what it covers, in linear light.</summary>
    /// <param name="pixels">All rows of the image.</param>
    /// <param name="size">Its size.</param>
    /// <param name="format">The format of the pixels.</param>
    /// <param name="alpha">What their alpha means.</param>
    /// <param name="newSize">The size of the result: the old one, halved and rounded down at least once.</param>
    public static Bitmap Shrink(ReadOnlySpan<byte> pixels, Size32 size, BitmapFormat format, BitmapAlpha alpha, Size32 newSize)
    {
        var result = Halve(pixels, size, format, alpha);
        while (result.Size != newSize)
        {
            result = Halve(result.Bytes, result.Size, result.Format, result.Alpha);
        }
        return Bitmap.FromArray(result.Bytes, result.Size, result.Format, result.Alpha);
    }

    /// <summary>Halves the width and the height of an image, rounded down, but not below 1.</summary>
    /// <param name="pixels">All rows of the image.</param>
    /// <param name="size">Its size.</param>
    /// <param name="format">The format of the pixels.</param>
    /// <param name="alpha">What their alpha means.</param>
    /// <param name="memory">Gets the result if it is long enough. Otherwise, the result has a new array.</param>
    /// <returns>The smaller image. Its colors are multiplied by their alpha if it has one.</returns>
    public static ImagePixels Halve(ReadOnlySpan<byte> pixels, Size32 size, BitmapFormat format, BitmapAlpha alpha, byte[]? memory = null)
    {
        var next = new Size32(Math.Max(1, size.Width / 2), Math.Max(1, size.Height / 2));
        var nextFormat = format.NeedsFloat ? BitmapFormat.RgbaF16Linear : format == BitmapFormat.Rgba8DisplayP3 ? format : BitmapFormat.Rgba8Srgb;
        var nextAlpha = alpha == BitmapAlpha.Opaque ? BitmapAlpha.Opaque : BitmapAlpha.PremultipliedLinear;
        var (stride, nextStride) = (size.Width * format.BytesPerPixel, next.Width * nextFormat.BytesPerPixel);
        var length = checked(next.Height * nextStride);
        var result = memory is not null && memory.Length >= length ? memory : GC.AllocateUninitializedArray<byte>(length);

        var pool = ArrayPool<Vector4>.Shared;
        Vector4[] colorArray = pool.Rent(size.Width), sumArray = pool.Rent(size.Width);
        var colors = colorArray.AsSpan(0, size.Width);
        var sums = MemoryMarshal.Cast<Vector4, Vector128<float>>(sumArray.AsSpan(0, size.Width));
        for (var y = 0; y < next.Height; y++)
        {
            sums.Clear();
            for (var i = 0; i < 3; i++)
            {
                var share = GetShare(y, i, size.Height);
                if (share > 0)
                {
                    ReadRow(pixels.Slice((2 * y + i) * stride, stride), format, alpha, colors);
                    for (var x = 0; x < colors.Length; x++)
                    {
                        sums[x] += colors[x].AsVector128() * share;
                    }
                }
            }

            // The row above is not needed any more.
            var nextColors = colors[..next.Width];
            for (var x = 0; x < nextColors.Length; x++)
            {
                var sum = Vector128<float>.Zero;
                for (var i = 0; i < 3; i++)
                {
                    var share = GetShare(x, i, size.Width);
                    sum += share > 0 ? sums[2 * x + i] * share : default;
                }
                nextColors[x] = sum.AsVector4();
            }
            ColorKernels.Write(MemoryMarshal.Cast<Vector4, Color>(nextColors), nextFormat.WithSrgbPrimaries, BitmapAlpha.Straight, result.AsSpan(y * nextStride, nextStride));
        }
        pool.Return(colorArray);
        pool.Return(sumArray);
        return new(result, next, nextFormat, nextAlpha);
    }

    /// <summary>Reads pixels as a texture of the GPU has them: in linear light, multiplied by their alpha, with the primaries of their format, and all numbers finite.</summary>
    /// <param name="row">The bytes of the pixels.</param>
    /// <param name="format">Their format.</param>
    /// <param name="alpha">What their alpha means.</param>
    /// <param name="colors">Gets the colors, one for each pixel.</param>
    public static void ReadRow(ReadOnlySpan<byte> row, BitmapFormat format, BitmapAlpha alpha, Span<Vector4> colors)
    {
        if (alpha == BitmapAlpha.Opaque && format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb or BitmapFormat.Rgba8DisplayP3)
        {
            // Photos nearly always are like this.
            SrgbKernels.DecodeOpaque(MemoryMarshal.Cast<byte, uint>(row), format == BitmapFormat.Bgra8Srgb, colors);
            return;
        }

        // Colors that are multiplied stay as they are.
        ColorKernels.Read(row, format.WithSrgbPrimaries, BitmapAlpha.Straight, MemoryMarshal.Cast<Vector4, Color>(colors));
        if (format == BitmapFormat.RgbaF16Linear)
        {
            foreach (ref var color in colors)
            {
                color = Clean(color.AsVector128(), alpha).AsVector4();
            }
        }
        else if (alpha == BitmapAlpha.Straight)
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

    // As in ImageReduce.glsl.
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
        color = Vector128.Min(Vector128.Max(color, Vector128.Create(-max)), Vector128.Create(max));
        var opacity = alpha == BitmapAlpha.Opaque ? 1 : Math.Clamp(color.GetElement(3), 0, 1);
        return (alpha == BitmapAlpha.Straight ? color * opacity : color).WithElement(3, opacity);
    }
}
