// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>
/// Non-sRGB raw byte mip pyramid for a gain map bitmap (<see cref="BitmapFormat.Gray8Srgb"/> or <see cref="BitmapFormat.Rgba8Srgb"/>).
/// Values are averaged directly in [0, 1] without sRGB linearization or color profiles.
/// </summary>
internal sealed class GainMapRawPyramid
{
    private readonly Lock _lock = new();
    private readonly ImagePixels[] _levels;
    private volatile int _count = 1;

    public GainMapRawPyramid(Bitmap gainMap)
    {
        Debug.Assert(gainMap.Format is BitmapFormat.Gray8Srgb or BitmapFormat.Rgba8Srgb);
        var count = ImageLevels.GetCount(gainMap.Size, isShared: false);
        _levels = new ImagePixels[count];
        _levels[0] = new(gainMap.RawPixels, gainMap.Size, gainMap.Format, BitmapAlpha.Opaque);
    }

    public int LevelCount => _levels.Length;

    public Size32 Size => _levels[0].Size;

    public ref readonly ImagePixels GetLevel(int level) => ref _levels[level];

    /// <summary>Ensures levels 0 through <paramref name="level"/> exist, halving raw byte values directly without sRGB decoding.</summary>
    public void Prepare(int level)
    {
        if (level < _count)
        {
            return;
        }
        lock (_lock)
        {
            for (var i = _count; i <= level; i++)
            {
                ref readonly var prev = ref _levels[i - 1];
                _levels[i] = GainMapKernels.HalveRaw(prev.Bytes, prev.Size, prev.Format);
                _count = i + 1;
            }
        }
    }
}

/// <summary>
/// Non-sRGB raw byte halving and ISO/IEC 21496-1 gain map application kernels for CPU rendering and GPU map uploads.
/// </summary>
internal static class GainMapKernels
{
    /// <summary>
    /// Halves a non-color gain map bitmap (<see cref="BitmapFormat.Gray8Srgb"/> or <see cref="BitmapFormat.Rgba8Srgb"/>)
    /// by box-averaging raw [0, 1] byte values directly without any sRGB curve.
    /// </summary>
    public static ImagePixels HalveRaw(ReadOnlySpan<byte> source, Size32 size, BitmapFormat format, byte[]? memory = null)
    {
        var next = ImageLevels.GetNextSize(size);
        var bpp = format.BytesPerPixel;
        var srcStride = size.Width * bpp;
        var dstStride = next.Width * bpp;
        var length = checked(next.Height * dstStride);
        var result = memory is not null && memory.Length >= length ? memory : GC.AllocateUninitializedArray<byte>(length);

        if (bpp == 1)
        {
            HalveGray(source, size, srcStride, next, result);
        }
        else
        {
            HalveRgba(source, size, srcStride, next, dstStride, result);
        }
        return new(result, next, format, BitmapAlpha.Opaque);
    }

    /// <summary>
    /// Reduces a region of a non-color gain map using exact <c>2^level × 2^level</c> integer squares (matching <see cref="ImageReducer"/>),
    /// averaging raw byte values directly without sRGB decoding.
    /// </summary>
    /// <param name="source">All rows of the level-0 gain map.</param>
    /// <param name="size">The size of the level-0 gain map.</param>
    /// <param name="format"><see cref="BitmapFormat.Gray8Srgb"/> or <see cref="BitmapFormat.Rgba8Srgb"/>.</param>
    /// <param name="level">The reduction level (<c>&gt;= 0</c>).</param>
    /// <param name="mapPixels">The global pixel rect at <paramref name="level"/> to produce.</param>
    /// <param name="destination">Output buffer with tight rows of size <c>mapPixels.Width * bpp</c>.</param>
    public static void ReduceRawRegion(ReadOnlySpan<byte> source, Size32 size, BitmapFormat format, int level, Rect32 mapPixels, Span<byte> destination)
    {
        var bpp = format.BytesPerPixel;
        var srcStride = size.Width * bpp;
        var dstStride = mapPixels.Width * bpp;
        if (level == 0)
        {
            for (var y = 0; y < mapPixels.Height; y++)
            {
                source.Slice((mapPixels.Top + y) * srcStride + mapPixels.Left * bpp, dstStride)
                    .CopyTo(destination.Slice(y * dstStride, dstStride));
            }
            return;
        }

        var side = 1L << level;
        if (bpp == 1)
        {
            for (var y = 0; y < mapPixels.Height; y++)
            {
                var sy0 = (int)((mapPixels.Top + y) * side);
                var sy1 = (int)Math.Min(sy0 + side, size.Height);
                var rows = sy1 - sy0;
                var dstRow = destination.Slice(y * dstStride, dstStride);
                for (var x = 0; x < mapPixels.Width; x++)
                {
                    var sx0 = (int)((mapPixels.Left + x) * side);
                    var sx1 = (int)Math.Min(sx0 + side, size.Width);
                    var cols = sx1 - sx0;
                    var sum = 0L;
                    for (var sy = sy0; sy < sy1; sy++)
                    {
                        var row = source.Slice(sy * srcStride + sx0, cols);
                        for (var i = 0; i < row.Length; i++)
                        {
                            sum += row[i];
                        }
                    }
                    var count = (long)rows * cols;
                    dstRow[x] = (byte)((sum * 2 + count) / (2 * count));
                }
            }
        }
        else
        {
            for (var y = 0; y < mapPixels.Height; y++)
            {
                var sy0 = (int)((mapPixels.Top + y) * side);
                var sy1 = (int)Math.Min(sy0 + side, size.Height);
                var rows = sy1 - sy0;
                var dstRow = destination.Slice(y * dstStride, dstStride);
                for (var x = 0; x < mapPixels.Width; x++)
                {
                    var sx0 = (int)((mapPixels.Left + x) * side);
                    var sx1 = (int)Math.Min(sx0 + side, size.Width);
                    var cols = sx1 - sx0;
                    long sumR = 0, sumG = 0, sumB = 0;
                    for (var sy = sy0; sy < sy1; sy++)
                    {
                        var row = source.Slice(sy * srcStride + sx0 * 4, cols * 4);
                        for (var i = 0; i < row.Length; i += 4)
                        {
                            sumR += row[i];
                            sumG += row[i + 1];
                            sumB += row[i + 2];
                        }
                    }
                    var count = (long)rows * cols;
                    var twoCount = 2 * count;
                    var di = x * 4;
                    dstRow[di] = (byte)((sumR * 2 + count) / twoCount);
                    dstRow[di + 1] = (byte)((sumG * 2 + count) / twoCount);
                    dstRow[di + 2] = (byte)((sumB * 2 + count) / twoCount);
                    dstRow[di + 3] = 255;
                }
            }
        }
    }

    /// <summary>
    /// Applies a gain map to one mip level of the base image, writing premultiplied extended linear sRGB half-floats
    /// (<see cref="BitmapFormat.RgbaF16Linear"/>) into <paramref name="destination"/>.
    /// Matches <c>GainMap.comp</c> coordinate and color formulas exactly.
    /// </summary>
    public static void ApplyLevel(
        in ImagePixels baseLevel,
        in ImagePixels mapLevel,
        in GainMapMetadata metadata,
        BitmapFormat baseFormat,
        double weight,
        Span<byte> destination)
    {
        var bw = baseLevel.Size.Width;
        var bh = baseLevel.Size.Height;
        var mw = mapLevel.Size.Width;
        var mh = mapLevel.Size.Height;
        var isGrayMap = mapLevel.Format == BitmapFormat.Gray8Srgb;
        var isOpaque = baseLevel.Alpha == BitmapAlpha.Opaque;

        GainMapFormula.GetMatrices(metadata.Primaries, baseFormat, out var baseToGain, out var hasBaseToGain, out var gainToSrgb, out var hasGainToSrgb);
        var b2g0 = ToVector3(baseToGain.Column0);
        var b2g1 = ToVector3(baseToGain.Column1);
        var b2g2 = ToVector3(baseToGain.Column2);
        var g2s0 = ToVector3(gainToSrgb.Column0);
        var g2s1 = ToVector3(gainToSrgb.Column1);
        var g2s2 = ToVector3(gainToSrgb.Column2);

        var gainMin = new Vector3((float)metadata.Red.Min, (float)metadata.Green.Min, (float)metadata.Blue.Min);
        var gainRange = new Vector3((float)(metadata.Red.Max - metadata.Red.Min), (float)(metadata.Green.Max - metadata.Green.Min), (float)(metadata.Blue.Max - metadata.Blue.Min));
        var invGamma = new Vector3((float)(1.0 / metadata.Red.Gamma), (float)(1.0 / metadata.Green.Gamma), (float)(1.0 / metadata.Blue.Gamma));
        var baseOffset = new Vector3((float)metadata.Red.BaseOffset, (float)metadata.Green.BaseOffset, (float)metadata.Blue.BaseOffset);
        var altOffset = new Vector3((float)metadata.Red.AlternateOffset, (float)metadata.Green.AlternateOffset, (float)metadata.Blue.AlternateOffset);
        var w = (float)weight;
        var isUniformChannel = isGrayMap && metadata.Red == metadata.Green && metadata.Red == metadata.Blue;

        var dstStride = bw * 8;
        var mapBytes = mapLevel.Bytes;
        var mapStride = mapLevel.Stride;

        using var baseRowBuffer = new PooledBuffer<Vector4>(bw);
        using var x0Buffer = new PooledBuffer<int>(bw);
        using var x1Buffer = new PooledBuffer<int>(bw);
        using var fxBuffer = new PooledBuffer<float>(bw);
        var baseRow = baseRowBuffer.Span[..bw];
        var x0s = x0Buffer.Span[..bw];
        var x1s = x1Buffer.Span[..bw];
        var fxs = fxBuffer.Span[..bw];

        // Precompute horizontal map coordinates once for all rows (exact formula of GainMap.comp).
        for (var x = 0; x < bw; x++)
        {
            var mx = ((x + 0.5f) * mw) / bw - 0.5f;
            var ix = (int)MathF.Floor(mx);
            fxs[x] = mx - ix;
            x0s[x] = Math.Clamp(ix, 0, mw - 1);
            x1s[x] = Math.Clamp(ix + 1, 0, mw - 1);
        }

        const float inv255 = 1f / 255f;
        const float maxHalf = (float)GainMapFormula.MaxHalfValue;
        const float maxExp = (float)GainMapFormula.MaxLogGainExponent;
        var minExpVec = new Vector3(-maxExp);
        var maxExpVec = new Vector3(maxExp);
        var minHalfVec = new Vector3(-maxHalf);
        var maxHalfVec = new Vector3(maxHalf);

        for (var y = 0; y < bh; y++)
        {
            ImageShrinker.ReadRow(baseLevel.GetRow(y), baseLevel.Format, baseLevel.Alpha, baseRow);

            var my = ((y + 0.5f) * mh) / bh - 0.5f;
            var iy = (int)MathF.Floor(my);
            var fy = my - iy;
            var y0 = Math.Clamp(iy, 0, mh - 1);
            var y1 = Math.Clamp(iy + 1, 0, mh - 1);
            var mapRow0 = mapBytes.AsSpan(y0 * mapStride, mapStride);
            var mapRow1 = mapBytes.AsSpan(y1 * mapStride, mapStride);

            for (var x = 0; x < bw; x++)
            {
                var baseColor = baseRow[x];
                var alpha = isOpaque ? 1f : Math.Clamp(baseColor.W, 0f, 1f);
                var rgb = isOpaque
                    ? new Vector3(baseColor.X, baseColor.Y, baseColor.Z)
                    : alpha > 0f
                        ? new Vector3(baseColor.X, baseColor.Y, baseColor.Z) / alpha
                        : Vector3.Zero;

                if (hasBaseToGain)
                {
                    rgb = Transform3x3(b2g0, b2g1, b2g2, rgb);
                }

                var x0 = x0s[x];
                var x1 = x1s[x];
                var fx = fxs[x];
                Vector3 scale;
                if (isUniformChannel)
                {
                    var m00 = mapRow0[x0] * inv255;
                    var m10 = mapRow0[x1] * inv255;
                    var m01 = mapRow1[x0] * inv255;
                    var m11 = mapRow1[x1] * inv255;
                    var mv = Math.Clamp(Lerp(Lerp(m00, m10, fx), Lerp(m01, m11, fx), fy), 0f, 1f);
                    var decoded = mv == 0f ? 0f : MathF.Pow(mv, invGamma.X);
                    var exp = Math.Clamp((gainMin.X + gainRange.X * decoded) * w, -maxExp, maxExp);
                    scale = new Vector3(MathF.Pow(2f, exp));
                }
                else
                {
                    Vector3 m00, m10, m01, m11;
                    if (isGrayMap)
                    {
                        m00 = new Vector3(mapRow0[x0] * inv255);
                        m10 = new Vector3(mapRow0[x1] * inv255);
                        m01 = new Vector3(mapRow1[x0] * inv255);
                        m11 = new Vector3(mapRow1[x1] * inv255);
                    }
                    else
                    {
                        m00 = ReadRgb(mapRow0, x0);
                        m10 = ReadRgb(mapRow0, x1);
                        m01 = ReadRgb(mapRow1, x0);
                        m11 = ReadRgb(mapRow1, x1);
                    }
                    var mv = Vector3.Clamp(Vector3.Lerp(Vector3.Lerp(m00, m10, fx), Vector3.Lerp(m01, m11, fx), fy), Vector3.Zero, Vector3.One);
                    var decoded = new Vector3(
                        mv.X == 0f ? 0f : MathF.Pow(mv.X, invGamma.X),
                        mv.Y == 0f ? 0f : MathF.Pow(mv.Y, invGamma.Y),
                        mv.Z == 0f ? 0f : MathF.Pow(mv.Z, invGamma.Z));
                    var exp = Vector3.Clamp((gainMin + gainRange * decoded) * w, minExpVec, maxExpVec);
                    scale = new Vector3(MathF.Pow(2f, exp.X), MathF.Pow(2f, exp.Y), MathF.Pow(2f, exp.Z));
                }

                Vector3 result;
                if (!isOpaque && alpha == 0f)
                {
                    var baseInGain = hasBaseToGain
                        ? Transform3x3(b2g0, b2g1, b2g2, new Vector3(baseColor.X, baseColor.Y, baseColor.Z))
                        : new Vector3(baseColor.X, baseColor.Y, baseColor.Z);
                    result = Vector3.Clamp(baseInGain * scale, minHalfVec, maxHalfVec);
                }
                else
                {
                    result = Vector3.Clamp((rgb + baseOffset) * scale - altOffset, minHalfVec, maxHalfVec);
                }

                if (hasGainToSrgb)
                {
                    result = Transform3x3(g2s0, g2s1, g2s2, result);
                }
                result = Vector3.Clamp(result, minHalfVec, maxHalfVec);

                if (!isOpaque && alpha > 0f)
                {
                    result = Vector3.Clamp(result * alpha, minHalfVec, maxHalfVec);
                }

                baseRow[x] = new Vector4(result, alpha);
            }

            // Colors are already premultiplied linear sRGB; BitmapAlpha.Straight writes the float4 values verbatim to half4.
            ColorKernels.Write(MemoryMarshal.Cast<Vector4, Color>(baseRow), BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight, destination.Slice(y * dstStride, dstStride));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector3 ReadRgb(ReadOnlySpan<byte> row, int x)
        {
            var i = x * 4;
            return new Vector3(row[i] * inv255, row[i + 1] * inv255, row[i + 2] * inv255);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Lerp(float a, float b, float t) => a + (b - a) * t;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector3 ToVector3(ColorVector v) => new((float)v.X, (float)v.Y, (float)v.Z);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector3 Transform3x3(Vector3 c0, Vector3 c1, Vector3 c2, Vector3 v) => c0 * v.X + c1 * v.Y + c2 * v.Z;
    }

    private static void HalveGray(ReadOnlySpan<byte> source, Size32 size, int srcStride, Size32 next, Span<byte> result)
    {
        for (var y = 0; y < next.Height; y++)
        {
            var sy0 = GetShare(y, 0, size.Height);
            var sy1 = GetShare(y, 1, size.Height);
            var sy2 = GetShare(y, 2, size.Height);
            var row0 = source.Slice(2 * y * srcStride, srcStride);
            var row1 = sy1 > 0f ? source.Slice((2 * y + 1) * srcStride, srcStride) : default;
            var row2 = sy2 > 0f ? source.Slice((2 * y + 2) * srcStride, srcStride) : default;
            var dstRow = result.Slice(y * next.Width, next.Width);

            for (var x = 0; x < next.Width; x++)
            {
                var sx0 = GetShare(x, 0, size.Width);
                var sx1 = GetShare(x, 1, size.Width);
                var sx2 = GetShare(x, 2, size.Width);
                var i = 2 * x;
                var sum = sy0 * (sx0 * row0[i] + (sx1 > 0f ? sx1 * row0[i + 1] : 0f) + (sx2 > 0f ? sx2 * row0[i + 2] : 0f));
                if (sy1 > 0f)
                {
                    sum += sy1 * (sx0 * row1[i] + (sx1 > 0f ? sx1 * row1[i + 1] : 0f) + (sx2 > 0f ? sx2 * row1[i + 2] : 0f));
                }
                if (sy2 > 0f)
                {
                    sum += sy2 * (sx0 * row2[i] + (sx1 > 0f ? sx1 * row2[i + 1] : 0f) + (sx2 > 0f ? sx2 * row2[i + 2] : 0f));
                }
                dstRow[x] = (byte)Math.Clamp((int)MathF.Round(sum), 0, 255);
            }
        }
    }

    private static void HalveRgba(ReadOnlySpan<byte> source, Size32 size, int srcStride, Size32 next, int dstStride, Span<byte> result)
    {
        for (var y = 0; y < next.Height; y++)
        {
            var sy0 = GetShare(y, 0, size.Height);
            var sy1 = GetShare(y, 1, size.Height);
            var sy2 = GetShare(y, 2, size.Height);
            var row0 = source.Slice(2 * y * srcStride, srcStride);
            var row1 = sy1 > 0f ? source.Slice((2 * y + 1) * srcStride, srcStride) : default;
            var row2 = sy2 > 0f ? source.Slice((2 * y + 2) * srcStride, srcStride) : default;
            var dstRow = result.Slice(y * dstStride, dstStride);

            for (var x = 0; x < next.Width; x++)
            {
                var sx0 = GetShare(x, 0, size.Width);
                var sx1 = GetShare(x, 1, size.Width);
                var sx2 = GetShare(x, 2, size.Width);
                var i = 2 * x * 4;
                var sum = SumRow(row0, i, sx0, sx1, sx2) * sy0;
                if (sy1 > 0f)
                {
                    sum += SumRow(row1, i, sx0, sx1, sx2) * sy1;
                }
                if (sy2 > 0f)
                {
                    sum += SumRow(row2, i, sx0, sx1, sx2) * sy2;
                }
                var di = x * 4;
                dstRow[di] = (byte)Math.Clamp((int)MathF.Round(sum.GetElement(0)), 0, 255);
                dstRow[di + 1] = (byte)Math.Clamp((int)MathF.Round(sum.GetElement(1)), 0, 255);
                dstRow[di + 2] = (byte)Math.Clamp((int)MathF.Round(sum.GetElement(2)), 0, 255);
                dstRow[di + 3] = 255;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<float> SumRow(ReadOnlySpan<byte> row, int i, float sx0, float sx1, float sx2)
        {
            var v = Vector128.Create((float)row[i], row[i + 1], row[i + 2], 0f) * sx0;
            if (sx1 > 0f)
            {
                v += Vector128.Create((float)row[i + 4], row[i + 5], row[i + 6], 0f) * sx1;
            }
            if (sx2 > 0f)
            {
                v += Vector128.Create((float)row[i + 8], row[i + 9], row[i + 10], 0f) * sx2;
            }
            return v;
        }
    }

    // Same weights as ImageShrinker / ImageReduce.glsl, without sRGB conversion.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetShare(int index, int part, int size)
    {
        if (size == 1)
        {
            return part == 0 ? 1f : 0f;
        }
        if ((size & 1) == 0)
        {
            return part < 2 ? 0.5f : 0f;
        }
        var count = size / 2;
        return (part == 0 ? count - index : part == 1 ? count : index + 1) / (float)size;
    }
}
