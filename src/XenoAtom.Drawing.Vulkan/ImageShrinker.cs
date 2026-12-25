// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Makes images smaller that are too large for a texture. The processor does it, because the GPU cannot have them.</summary>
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
        var bitmap = Halve(pixels, size, format, alpha);
        while (bitmap.Size != newSize)
        {
            bitmap = Halve(bitmap.Pixels, bitmap.Size, bitmap.Format, bitmap.Alpha);
        }
        return bitmap;
    }

    private static Bitmap Halve(ReadOnlySpan<byte> pixels, Size32 size, BitmapFormat format, BitmapAlpha alpha)
    {
        var next = new Size32(Math.Max(1, size.Width / 2), Math.Max(1, size.Height / 2));
        var nextFormat = ImageTexture.NeedsFloat(format) ? BitmapFormat.RgbaF16Linear : BitmapFormat.Rgba8Srgb;
        var nextAlpha = alpha == BitmapAlpha.Opaque ? BitmapAlpha.Opaque : BitmapAlpha.Premultiplied;
        var result = GC.AllocateUninitializedArray<byte>(checked(next.Width * next.Height * nextFormat.BytesPerPixel));
        var (stride, nextStride) = (size.Width * format.BytesPerPixel, next.Width * nextFormat.BytesPerPixel);
        var (colors, sums, nextColors) = (new Color[size.Width], new Vector128<float>[size.Width], new Color[next.Width]);
        for (var y = 0; y < next.Height; y++)
        {
            sums.AsSpan().Clear();
            for (var i = 0; i < 3; i++)
            {
                var share = GetShare(y, i, size.Height);
                if (share > 0)
                {
                    // Keep premultiplied values as they are. Clean and multiply straight colors just as ImageRead.glsl does.
                    ColorKernels.Read(pixels.Slice((2 * y + i) * stride, stride), format, BitmapAlpha.Straight, colors);
                    for (var x = 0; x < colors.Length; x++)
                    {
                        sums[x] += Clean(colors[x].ToLinear().AsVector128(), alpha) * share;
                    }
                }
            }
            for (var x = 0; x < nextColors.Length; x++)
            {
                var sum = Vector128<float>.Zero;
                for (var i = 0; i < 3; i++)
                {
                    var share = GetShare(x, i, size.Width);
                    sum += share > 0 ? sums[2 * x + i] * share : default;
                }
                nextColors[x] = Color.FromLinear(sum.AsVector4());
            }
            ColorKernels.Write(nextColors, nextFormat, BitmapAlpha.Straight, result.AsSpan(y * nextStride, nextStride));
        }
        return Bitmap.FromArray(result, next, nextFormat, nextAlpha);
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
