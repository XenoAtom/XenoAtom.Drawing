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
/// Non-sRGB raw byte reduction pyramid for a gain map bitmap (<see cref="BitmapFormat.Gray8Srgb"/> or <see cref="BitmapFormat.Rgba8Srgb"/>).
/// Each level is reduced directly from level 0 by <c>2^L × 2^L</c> squares without sRGB linearization or color profiles.
/// </summary>
internal sealed class GainMapRawPyramid
{
    private readonly Lock _lock = new();
    private readonly ImagePixels[] _levels;
    private uint _readyMask = 1u;

    public GainMapRawPyramid(Bitmap gainMap)
    {
        Debug.Assert(gainMap.Format is BitmapFormat.Gray8Srgb or BitmapFormat.Rgba8Srgb);
        var count = GainMapMapping.GetMaxPartialLevel(gainMap.Size) + 1;
        _levels = new ImagePixels[count];
        _levels[0] = new(gainMap.RawPixels, gainMap.Size, gainMap.Format, BitmapAlpha.Opaque);
    }

    public int LevelCount => _levels.Length;

    public Size32 Size => _levels[0].Size;

    public ref readonly ImagePixels GetLevel(int level) => ref _levels[level];

    /// <summary>Ensures <paramref name="level"/> (and optionally <paramref name="level"/> + 1) exists, reducing raw byte values directly from level 0.</summary>
    public void Prepare(int level, ImageReducer? reducer = null, bool withNext = false)
    {
        withNext &= level > 0 && level + 1 < _levels.Length;
        var needed = (withNext ? 3u : 1u) << level;
        if ((Volatile.Read(ref _readyMask) & needed) == needed)
        {
            return;
        }
        lock (_lock)
        {
            var ready = _readyMask;
            if ((ready & needed) == needed)
            {
                return;
            }
            ref readonly var level0 = ref _levels[0];
            var area = new Rect32(Point32.Zero, level0.Size);
            var needFirst = (ready & (1u << level)) == 0;
            var needSecond = withNext && (ready & (1u << (level + 1))) == 0;

            if (reducer is not null && needFirst && needSecond)
            {
                var size0 = ImageReducer.GetPixels(area, level).Size;
                var size1 = ImageReducer.GetPixels(area, level + 1).Size;
                var bytes0 = GC.AllocateUninitializedArray<byte>(checked(size0.Width * size0.Height * level0.Format.BytesPerPixel));
                var bytes1 = GC.AllocateUninitializedArray<byte>(checked(size1.Width * size1.Height * level0.Format.BytesPerPixel));
                reducer.ReduceRaw(level0.Bytes, level0.Size, level0.Format, area, level, count: 2, bytes0, next: bytes1);
                _levels[level] = new(bytes0, size0, level0.Format, BitmapAlpha.Opaque);
                _levels[level + 1] = new(bytes1, size1, level0.Format, BitmapAlpha.Opaque);
                Volatile.Write(ref _readyMask, ready | needed);
                return;
            }

            if (needFirst)
            {
                PrepareOne(level, area, reducer);
            }
            if (needSecond)
            {
                PrepareOne(level + 1, area, reducer);
            }
        }
    }

    private void PrepareOne(int level, Rect32 area, ImageReducer? reducer)
    {
        ref readonly var level0 = ref _levels[0];
        var levelSize = ImageReducer.GetPixels(area, level).Size;
        var bytes = GC.AllocateUninitializedArray<byte>(checked(levelSize.Width * levelSize.Height * level0.Format.BytesPerPixel));
        if (reducer is not null && level > 0)
        {
            reducer.ReduceRaw(level0.Bytes, level0.Size, level0.Format, area, level, count: 1, bytes);
        }
        else
        {
            GainMapKernels.ReduceRawRegion(level0.Bytes, level0.Size, level0.Format, level, new(Point32.Zero, levelSize), bytes);
        }
        _levels[level] = new(bytes, levelSize, level0.Format, BitmapAlpha.Opaque);
        Volatile.Write(ref _readyMask, _readyMask | (1u << level));
    }
}

/// <summary>Precomputed constants for applying a gain map level across rows.</summary>
internal readonly struct GainMapApplyContext
{
    public readonly ImagePixels BaseLevel;
    public readonly ImagePixels MapLevel;
    public readonly GainMapMapping Mapping;
    public readonly Vector128<float> B2g0;
    public readonly Vector128<float> B2g1;
    public readonly Vector128<float> B2g2;
    public readonly Vector128<float> G2s0;
    public readonly Vector128<float> G2s1;
    public readonly Vector128<float> G2s2;
    public readonly Vector128<float> GainMin;
    public readonly Vector128<float> GainMax;
    public readonly Vector128<float> InvGamma;
    public readonly Vector128<float> BaseOffset;
    public readonly Vector128<float> AltOffset;
    public readonly float Weight;
    public readonly bool HasBaseToGain;
    public readonly bool HasGainToSrgb;
    public readonly bool IsGrayMap;
    public readonly bool IsOpaque;
    public readonly bool IsUniformChannel;
    public readonly bool IsAllUnitGamma;

    private GainMapApplyContext(
        in ImagePixels baseLevel,
        in ImagePixels mapLevel,
        in GainMapMapping mapping,
        in GainMapMetadata metadata,
        BitmapFormat baseFormat,
        double weight)
    {
        BaseLevel = baseLevel;
        MapLevel = mapLevel;
        Mapping = mapping;
        IsGrayMap = mapLevel.Format == BitmapFormat.Gray8Srgb;
        IsOpaque = baseLevel.Alpha == BitmapAlpha.Opaque;

        GainMapFormula.GetMatrices(metadata.Primaries, baseFormat, out var baseToGain, out HasBaseToGain, out var gainToSrgb, out HasGainToSrgb);
        B2g0 = ToVector128(baseToGain.Column0);
        B2g1 = ToVector128(baseToGain.Column1);
        B2g2 = ToVector128(baseToGain.Column2);
        G2s0 = ToVector128(gainToSrgb.Column0);
        G2s1 = ToVector128(gainToSrgb.Column1);
        G2s2 = ToVector128(gainToSrgb.Column2);

        GainMin = Vector128.Create(ClampFloat(metadata.Red.Min), ClampFloat(metadata.Green.Min), ClampFloat(metadata.Blue.Min), 0f);
        GainMax = Vector128.Create(ClampFloat(metadata.Red.Max), ClampFloat(metadata.Green.Max), ClampFloat(metadata.Blue.Max), 0f);
        InvGamma = Vector128.Create(ClampInvGamma(metadata.Red.Gamma), ClampInvGamma(metadata.Green.Gamma), ClampInvGamma(metadata.Blue.Gamma), 1f);
        BaseOffset = Vector128.Create((float)metadata.Red.BaseOffset, (float)metadata.Green.BaseOffset, (float)metadata.Blue.BaseOffset, 0f);
        AltOffset = Vector128.Create((float)metadata.Red.AlternateOffset, (float)metadata.Green.AlternateOffset, (float)metadata.Blue.AlternateOffset, 0f);
        Weight = (float)weight;
        IsUniformChannel = IsGrayMap && metadata.Red == metadata.Green && metadata.Red == metadata.Blue;
        IsAllUnitGamma = metadata.Red.Gamma == 1.0 && metadata.Green.Gamma == 1.0 && metadata.Blue.Gamma == 1.0;

        static float ClampFloat(double value) => (float)Math.Clamp(value, -float.MaxValue, float.MaxValue);
        static float ClampInvGamma(double gamma) => (float)Math.Min(1.0 / gamma, 1e30);
        static Vector128<float> ToVector128(ColorVector v) => Vector128.Create((float)v.X, (float)v.Y, (float)v.Z, 0f);
    }

    public static GainMapApplyContext Create(
        in ImagePixels baseLevel,
        in ImagePixels mapLevel,
        in GainMapMapping mapping,
        in GainMapMetadata metadata,
        BitmapFormat baseFormat,
        double weight) => new(baseLevel, mapLevel, mapping, metadata, baseFormat, weight);
}

/// <summary>
/// Non-sRGB raw byte reduction and ISO/IEC 21496-1 gain map application kernels for CPU rendering and GPU map uploads.
/// </summary>
internal static class GainMapKernels
{
    private const float Inv255 = 1f / 255f;
    private const float MinNormalFloat = 1.1754944e-38f;
    private const float MaxHalf = (float)GainMapFormula.MaxHalfValue;
    private const float MaxExp = (float)GainMapFormula.MaxLogGainExponent;

    /// <summary>
    /// Reduces a region of a non-color gain map using exact <c>2^level × 2^level</c> integer squares from level 0,
    /// averaging raw byte values directly without sRGB decoding. When <paramref name="sourceClip"/> is non-empty,
    /// source reads are clamped to <paramref name="sourceClip"/> so narrow crops never sample neighboring rows or columns.
    /// </summary>
    public static void ReduceRawRegion(ReadOnlySpan<byte> source, Size32 size, BitmapFormat format, int level, Rect32 mapPixels, Span<byte> destination, Rect32 sourceClip = default)
    {
        var bpp = format.BytesPerPixel;
        var srcStride = size.Width * bpp;
        var dstStride = mapPixels.Width * bpp;
        var clip = sourceClip.IsEmpty ? new Rect32(Point32.Zero, size) : sourceClip;

        if (level == 0)
        {
            if (clip.Contains(mapPixels))
            {
                for (var y = 0; y < mapPixels.Height; y++)
                {
                    source.Slice((mapPixels.Top + y) * srcStride + mapPixels.Left * bpp, dstStride)
                        .CopyTo(destination.Slice(y * dstStride, dstStride));
                }
            }
            else
            {
                for (var y = 0; y < mapPixels.Height; y++)
                {
                    var sy = Math.Clamp(mapPixels.Top + y, clip.Top, clip.Bottom - 1);
                    var srcRow = source.Slice(sy * srcStride, srcStride);
                    var dstRow = destination.Slice(y * dstStride, dstStride);
                    for (var x = 0; x < mapPixels.Width; x++)
                    {
                        var sx = Math.Clamp(mapPixels.Left + x, clip.Left, clip.Right - 1);
                        if (bpp == 1)
                        {
                            dstRow[x] = srcRow[sx];
                        }
                        else
                        {
                            srcRow.Slice(sx * 4, 4).CopyTo(dstRow.Slice(x * 4, 4));
                        }
                    }
                }
            }
            return;
        }

        var side = 1L << level;
        if (bpp == 1)
        {
            for (var y = 0; y < mapPixels.Height; y++)
            {
                var sy0 = Math.Clamp((int)((mapPixels.Top + y) * side), clip.Top, clip.Bottom - 1);
                var sy1 = Math.Max(sy0 + 1, (int)Math.Min((mapPixels.Top + y) * side + side, clip.Bottom));
                var rows = sy1 - sy0;
                var dstRow = destination.Slice(y * dstStride, dstStride);
                for (var x = 0; x < mapPixels.Width; x++)
                {
                    var sx0 = Math.Clamp((int)((mapPixels.Left + x) * side), clip.Left, clip.Right - 1);
                    var sx1 = Math.Max(sx0 + 1, (int)Math.Min((mapPixels.Left + x) * side + side, clip.Right));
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
                var sy0 = Math.Clamp((int)((mapPixels.Top + y) * side), clip.Top, clip.Bottom - 1);
                var sy1 = Math.Max(sy0 + 1, (int)Math.Min((mapPixels.Top + y) * side + side, clip.Bottom));
                var rows = sy1 - sy0;
                var dstRow = destination.Slice(y * dstStride, dstStride);
                for (var x = 0; x < mapPixels.Width; x++)
                {
                    var sx0 = Math.Clamp((int)((mapPixels.Left + x) * side), clip.Left, clip.Right - 1);
                    var sx1 = Math.Max(sx0 + 1, (int)Math.Min((mapPixels.Left + x) * side + side, clip.Right));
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

    /// <summary>Precomputes horizontal bilinear map coordinates once for all rows (exact formula of <c>GainMap.comp</c>).</summary>
    public static void FillHorizontalCoords(int width, int mapWidth, float originX, float scaleX, Span<int> x0s, Span<int> x1s, Span<float> fxs)
    {
        for (var x = 0; x < width; x++)
        {
            var mx = GainMapMapping.GetCoord(x, originX, scaleX);
            var ix = (int)MathF.Floor(mx);
            fxs[x] = mx - ix;
            x0s[x] = Math.Clamp(ix, 0, mapWidth - 1);
            x1s[x] = Math.Clamp(ix + 1, 0, mapWidth - 1);
        }
    }

    /// <summary>
    /// Applies a gain map to one mip level of the base image on the calling thread, writing premultiplied extended linear sRGB half-floats
    /// (<see cref="BitmapFormat.RgbaF16Linear"/>) into <paramref name="destination"/>.
    /// </summary>
    public static void ApplyLevel(
        in ImagePixels baseLevel,
        in ImagePixels mapLevel,
        in GainMapMapping mapping,
        in GainMapMetadata metadata,
        BitmapFormat baseFormat,
        double weight,
        Span<byte> destination)
    {
        var (bw, bh) = (baseLevel.Size.Width, baseLevel.Size.Height);
        var context = GainMapApplyContext.Create(baseLevel, mapLevel, mapping, metadata, baseFormat, weight);
        using var baseRowBuffer = new PooledBuffer<Vector4>(bw);
        using var x0Buffer = new PooledBuffer<int>(bw);
        using var x1Buffer = new PooledBuffer<int>(bw);
        using var fxBuffer = new PooledBuffer<float>(bw);
        var x0s = x0Buffer.Span[..bw];
        var x1s = x1Buffer.Span[..bw];
        var fxs = fxBuffer.Span[..bw];
        FillHorizontalCoords(bw, mapLevel.Size.Width, mapping.OriginX, mapping.ScaleX, x0s, x1s, fxs);
        ApplyRows(context, x0s, x1s, fxs, baseRowBuffer.Span[..bw], 0, bh, destination);
    }

    /// <summary>Vector128 row kernel called by <see cref="GainMapRows"/> chunks and <see cref="ApplyLevel"/>.</summary>
    public static void ApplyRows(
        in GainMapApplyContext ctx,
        ReadOnlySpan<int> x0s,
        ReadOnlySpan<int> x1s,
        ReadOnlySpan<float> fxs,
        Span<Vector4> baseRow,
        int yStart,
        int yEnd,
        Span<byte> destinationRows)
    {
        var bw = ctx.BaseLevel.Size.Width;
        var mh = ctx.MapLevel.Size.Height;
        var dstStride = bw * 8;
        var mapBytes = ctx.MapLevel.Bytes;
        var mapStride = ctx.MapLevel.Stride;

        if (ctx.IsUniformChannel)
        {
            ApplyUniformRows(ctx, x0s, x1s, fxs, baseRow, mapBytes, mapStride, bw, mh, yStart, yEnd, dstStride, destinationRows);
        }
        else
        {
            ApplyPerChannelRows(ctx, x0s, x1s, fxs, baseRow, mapBytes, mapStride, bw, mh, yStart, yEnd, dstStride, destinationRows);
        }
    }

    private static void ApplyUniformRows(
        in GainMapApplyContext ctx,
        ReadOnlySpan<int> x0s,
        ReadOnlySpan<int> x1s,
        ReadOnlySpan<float> fxs,
        Span<Vector4> baseRow,
        byte[] mapBytes,
        int mapStride,
        int bw,
        int mh,
        int yStart,
        int yEnd,
        int dstStride,
        Span<byte> destinationRows)
    {
        var vZero = Vector128<float>.Zero;
        var vOne = Vector128<float>.One;
        var vInv255 = Vector128.Create(Inv255);
        var vMinNormal = Vector128.Create(MinNormalFloat);
        var vGainMin = Vector128.Create(ctx.GainMin.GetElement(0));
        var vGainMax = Vector128.Create(ctx.GainMax.GetElement(0));
        var invGamma = ctx.InvGamma.GetElement(0);
        var vW = Vector128.Create(ctx.Weight);
        var vMinExp = Vector128.Create(-MaxExp);
        var vMaxExp = Vector128.Create(MaxExp);
        var vBaseOffset = ctx.BaseOffset;
        var vAltOffset = ctx.AltOffset;
        var vMinHalfOpaque = Vector128.Create(-MaxHalf, -MaxHalf, -MaxHalf, 1f);
        var vMaxHalfOpaque = Vector128.Create(MaxHalf, MaxHalf, MaxHalf, 1f);
        var s0 = Vector128.Create(0, 0, 0, 0);
        var s1 = Vector128.Create(1, 1, 1, 1);
        var s2 = Vector128.Create(2, 2, 2, 2);
        var s3 = Vector128.Create(3, 3, 3, 3);
        var isUnitGamma = ctx.IsAllUnitGamma;
        var isFastOpaque = ctx.IsOpaque && !ctx.HasBaseToGain && !ctx.HasGainToSrgb;
        ref var fxsRef = ref MemoryMarshal.GetReference(fxs);
        ref var baseRowRef = ref MemoryMarshal.GetReference(baseRow);

        for (var y = yStart; y < yEnd; y++)
        {
            ImageShrinker.ReadRow(ctx.BaseLevel.GetRow(y), ctx.BaseLevel.Format, ctx.BaseLevel.Alpha, baseRow);

            var my = GainMapMapping.GetCoord(y, ctx.Mapping.OriginY, ctx.Mapping.ScaleY);
            var iy = (int)MathF.Floor(my);
            var vFy = Vector128.Create(my - iy);
            var y0 = Math.Clamp(iy, 0, mh - 1);
            var y1 = Math.Clamp(iy + 1, 0, mh - 1);
            var mapRow0 = mapBytes.AsSpan(y0 * mapStride, mapStride);
            var mapRow1 = mapBytes.AsSpan(y1 * mapStride, mapStride);

            var x = 0;
            for (; x + 4 <= bw; x += 4)
            {
                var x0_0 = x0s[x];
                var x0_1 = x0s[x + 1];
                var x0_2 = x0s[x + 2];
                var x0_3 = x0s[x + 3];
                var x1_0 = x1s[x];
                var x1_1 = x1s[x + 1];
                var x1_2 = x1s[x + 2];
                var x1_3 = x1s[x + 3];

                var m00 = Vector128.Create((float)mapRow0[x0_0], mapRow0[x0_1], mapRow0[x0_2], mapRow0[x0_3]);
                var m10 = Vector128.Create((float)mapRow0[x1_0], mapRow0[x1_1], mapRow0[x1_2], mapRow0[x1_3]);
                var m01 = Vector128.Create((float)mapRow1[x0_0], mapRow1[x0_1], mapRow1[x0_2], mapRow1[x0_3]);
                var m11 = Vector128.Create((float)mapRow1[x1_0], mapRow1[x1_1], mapRow1[x1_2], mapRow1[x1_3]);
                var fx = Vector128.LoadUnsafe(ref fxsRef, (nuint)x);
                var top = m00 + (m10 - m00) * fx;
                var bot = m01 + (m11 - m01) * fx;
                var mv = Vector128.MinNative(Vector128.MaxNative((top + (bot - top) * vFy) * vInv255, vZero), vOne);

                var decoded = mv;
                if (!isUnitGamma)
                {
                    var isPos = Vector128.GreaterThanOrEqual(mv, vMinNormal);
                    var safeMv = Vector128.ConditionalSelect(isPos, mv, vOne);
                    decoded = Vector128.ConditionalSelect(isPos, VectorMath.Pow(safeMv, invGamma), vZero);
                }

                var exp = Vector128.MinNative(Vector128.MaxNative((vGainMin * (vOne - decoded) + vGainMax * decoded) * vW, vMinExp), vMaxExp);
                var scales = VectorMath.Exp2(exp);

                if (isFastOpaque)
                {
                    ApplyOpaqueNoMatrix(ref Unsafe.Add(ref baseRowRef, x), Vector128.Shuffle(scales, s0), vBaseOffset, vAltOffset, vMinHalfOpaque, vMaxHalfOpaque);
                    ApplyOpaqueNoMatrix(ref Unsafe.Add(ref baseRowRef, x + 1), Vector128.Shuffle(scales, s1), vBaseOffset, vAltOffset, vMinHalfOpaque, vMaxHalfOpaque);
                    ApplyOpaqueNoMatrix(ref Unsafe.Add(ref baseRowRef, x + 2), Vector128.Shuffle(scales, s2), vBaseOffset, vAltOffset, vMinHalfOpaque, vMaxHalfOpaque);
                    ApplyOpaqueNoMatrix(ref Unsafe.Add(ref baseRowRef, x + 3), Vector128.Shuffle(scales, s3), vBaseOffset, vAltOffset, vMinHalfOpaque, vMaxHalfOpaque);
                }
                else
                {
                    ApplyPixelGeneral(ref Unsafe.Add(ref baseRowRef, x), Vector128.Shuffle(scales, s0), ctx);
                    ApplyPixelGeneral(ref Unsafe.Add(ref baseRowRef, x + 1), Vector128.Shuffle(scales, s1), ctx);
                    ApplyPixelGeneral(ref Unsafe.Add(ref baseRowRef, x + 2), Vector128.Shuffle(scales, s2), ctx);
                    ApplyPixelGeneral(ref Unsafe.Add(ref baseRowRef, x + 3), Vector128.Shuffle(scales, s3), ctx);
                }
            }

            if (x < bw)
            {
                var rem = bw - x;
                var x0_0 = x0s[x];
                var x0_1 = rem > 1 ? x0s[x + 1] : x0_0;
                var x0_2 = rem > 2 ? x0s[x + 2] : x0_0;
                var x1_0 = x1s[x];
                var x1_1 = rem > 1 ? x1s[x + 1] : x1_0;
                var x1_2 = rem > 2 ? x1s[x + 2] : x1_0;
                var fx0 = fxs[x];
                var fx1 = rem > 1 ? fxs[x + 1] : fx0;
                var fx2 = rem > 2 ? fxs[x + 2] : fx0;

                var m00 = Vector128.Create((float)mapRow0[x0_0], mapRow0[x0_1], mapRow0[x0_2], 0f);
                var m10 = Vector128.Create((float)mapRow0[x1_0], mapRow0[x1_1], mapRow0[x1_2], 0f);
                var m01 = Vector128.Create((float)mapRow1[x0_0], mapRow1[x0_1], mapRow1[x0_2], 0f);
                var m11 = Vector128.Create((float)mapRow1[x1_0], mapRow1[x1_1], mapRow1[x1_2], 0f);
                var fx = Vector128.Create(fx0, fx1, fx2, 0f);
                var top = m00 + (m10 - m00) * fx;
                var bot = m01 + (m11 - m01) * fx;
                var mv = Vector128.MinNative(Vector128.MaxNative((top + (bot - top) * vFy) * vInv255, vZero), vOne);

                var decoded = mv;
                if (!isUnitGamma)
                {
                    var isPos = Vector128.GreaterThanOrEqual(mv, vMinNormal);
                    var safeMv = Vector128.ConditionalSelect(isPos, mv, vOne);
                    decoded = Vector128.ConditionalSelect(isPos, VectorMath.Pow(safeMv, invGamma), vZero);
                }

                var exp = Vector128.MinNative(Vector128.MaxNative((vGainMin * (vOne - decoded) + vGainMax * decoded) * vW, vMinExp), vMaxExp);
                var scales = VectorMath.Exp2(exp);

                for (var k = 0; k < rem; k++)
                {
                    var s = Vector128.Create(scales.GetElement(k));
                    if (isFastOpaque)
                    {
                        ApplyOpaqueNoMatrix(ref Unsafe.Add(ref baseRowRef, x + k), s, vBaseOffset, vAltOffset, vMinHalfOpaque, vMaxHalfOpaque);
                    }
                    else
                    {
                        ApplyPixelGeneral(ref Unsafe.Add(ref baseRowRef, x + k), s, ctx);
                    }
                }
            }

            // Colors are already premultiplied linear sRGB; BitmapAlpha.Straight writes the float4 values verbatim to half4.
            ColorKernels.Write(MemoryMarshal.Cast<Vector4, Color>(baseRow), BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight, destinationRows.Slice((y - yStart) * dstStride, dstStride));
        }
    }

    private static void ApplyPerChannelRows(
        in GainMapApplyContext ctx,
        ReadOnlySpan<int> x0s,
        ReadOnlySpan<int> x1s,
        ReadOnlySpan<float> fxs,
        Span<Vector4> baseRow,
        byte[] mapBytes,
        int mapStride,
        int bw,
        int mh,
        int yStart,
        int yEnd,
        int dstStride,
        Span<byte> destinationRows)
    {
        var vZero = Vector128<float>.Zero;
        var vOne = Vector128<float>.One;
        var vInv255 = Vector128.Create(Inv255);
        var vMinNormal = Vector128.Create(MinNormalFloat);
        var vGainMin = ctx.GainMin;
        var vGainMax = ctx.GainMax;
        var vInvGamma = ctx.InvGamma;
        var vW = Vector128.Create(ctx.Weight);
        var vMinExp = Vector128.Create(-MaxExp);
        var vMaxExp = Vector128.Create(MaxExp);
        var vBaseOffset = ctx.BaseOffset;
        var vAltOffset = ctx.AltOffset;
        var vMinHalfOpaque = Vector128.Create(-MaxHalf, -MaxHalf, -MaxHalf, 1f);
        var vMaxHalfOpaque = Vector128.Create(MaxHalf, MaxHalf, MaxHalf, 1f);
        var isGrayMap = ctx.IsGrayMap;
        var isUnitGamma = ctx.IsAllUnitGamma;
        var isFastOpaque = ctx.IsOpaque && !ctx.HasBaseToGain && !ctx.HasGainToSrgb;
        ref var baseRowRef = ref MemoryMarshal.GetReference(baseRow);

        for (var y = yStart; y < yEnd; y++)
        {
            ImageShrinker.ReadRow(ctx.BaseLevel.GetRow(y), ctx.BaseLevel.Format, ctx.BaseLevel.Alpha, baseRow);

            var my = GainMapMapping.GetCoord(y, ctx.Mapping.OriginY, ctx.Mapping.ScaleY);
            var iy = (int)MathF.Floor(my);
            var vFy = Vector128.Create(my - iy);
            var y0 = Math.Clamp(iy, 0, mh - 1);
            var y1 = Math.Clamp(iy + 1, 0, mh - 1);
            var mapRow0 = mapBytes.AsSpan(y0 * mapStride, mapStride);
            var mapRow1 = mapBytes.AsSpan(y1 * mapStride, mapStride);

            for (var x = 0; x < bw; x++)
            {
                var x0 = x0s[x];
                var x1 = x1s[x];
                var vFx = Vector128.Create(fxs[x]);

                Vector128<float> m00, m10, m01, m11;
                if (isGrayMap)
                {
                    m00 = Vector128.Create((float)mapRow0[x0]);
                    m10 = Vector128.Create((float)mapRow0[x1]);
                    m01 = Vector128.Create((float)mapRow1[x0]);
                    m11 = Vector128.Create((float)mapRow1[x1]);
                }
                else
                {
                    m00 = ReadRgbVec(mapRow0, x0);
                    m10 = ReadRgbVec(mapRow0, x1);
                    m01 = ReadRgbVec(mapRow1, x0);
                    m11 = ReadRgbVec(mapRow1, x1);
                }

                var top = m00 + (m10 - m00) * vFx;
                var bot = m01 + (m11 - m01) * vFx;
                var mv = Vector128.MinNative(Vector128.MaxNative((top + (bot - top) * vFy) * vInv255, vZero), vOne);

                var decoded = mv;
                if (!isUnitGamma)
                {
                    var isPos = Vector128.GreaterThanOrEqual(mv, vMinNormal);
                    var safeMv = Vector128.ConditionalSelect(isPos, mv, vOne);
                    decoded = Vector128.ConditionalSelect(isPos, VectorMath.Pow(safeMv, vInvGamma), vZero);
                }

                var exp = Vector128.MinNative(Vector128.MaxNative((vGainMin * (vOne - decoded) + vGainMax * decoded) * vW, vMinExp), vMaxExp);
                var scale = VectorMath.Exp2(exp);

                if (isFastOpaque)
                {
                    ApplyOpaqueNoMatrix(ref Unsafe.Add(ref baseRowRef, x), scale, vBaseOffset, vAltOffset, vMinHalfOpaque, vMaxHalfOpaque);
                }
                else
                {
                    ApplyPixelGeneral(ref Unsafe.Add(ref baseRowRef, x), scale, ctx);
                }
            }

            ColorKernels.Write(MemoryMarshal.Cast<Vector4, Color>(baseRow), BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight, destinationRows.Slice((y - yStart) * dstStride, dstStride));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<float> ReadRgbVec(ReadOnlySpan<byte> row, int x)
        {
            var packed = MemoryMarshal.Read<uint>(row.Slice(x * 4, 4));
            return Vector128.ConvertToSingle(Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalar(packed).AsByte())).AsInt32());
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyOpaqueNoMatrix(
        ref Vector4 pixel,
        Vector128<float> scale,
        Vector128<float> baseOffset,
        Vector128<float> altOffset,
        Vector128<float> minHalfOpaque,
        Vector128<float> maxHalfOpaque)
    {
        var c = pixel.AsVector128();
        var res = Vector128.MinNative(Vector128.MaxNative((c + baseOffset) * scale - altOffset, minHalfOpaque), maxHalfOpaque);
        pixel = res.AsVector4();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyPixelGeneral(ref Vector4 pixel, Vector128<float> scale, in GainMapApplyContext ctx)
    {
        var vMinHalf = Vector128.Create(-MaxHalf);
        var vMaxHalf = Vector128.Create(MaxHalf);
        var baseColor = pixel.AsVector128();
        var alpha = ctx.IsOpaque ? 1f : Math.Clamp(baseColor.GetElement(3), 0f, 1f);
        var rgb = ctx.IsOpaque
            ? baseColor
            : alpha > 0f
                ? baseColor / alpha
                : Vector128<float>.Zero;

        if (ctx.HasBaseToGain)
        {
            rgb = Transform3x3(ctx.B2g0, ctx.B2g1, ctx.B2g2, rgb);
        }

        Vector128<float> result;
        if (!ctx.IsOpaque && alpha == 0f)
        {
            var baseInGain = ctx.HasBaseToGain ? Transform3x3(ctx.B2g0, ctx.B2g1, ctx.B2g2, baseColor) : baseColor;
            result = Vector128.MinNative(Vector128.MaxNative(baseInGain * scale, vMinHalf), vMaxHalf);
        }
        else
        {
            result = Vector128.MinNative(Vector128.MaxNative((rgb + ctx.BaseOffset) * scale - ctx.AltOffset, vMinHalf), vMaxHalf);
        }

        if (ctx.HasGainToSrgb)
        {
            result = Transform3x3(ctx.G2s0, ctx.G2s1, ctx.G2s2, result);
        }
        result = Vector128.MinNative(Vector128.MaxNative(result, vMinHalf), vMaxHalf);

        if (!ctx.IsOpaque && alpha > 0f)
        {
            result = Vector128.MinNative(Vector128.MaxNative(result * alpha, vMinHalf), vMaxHalf);
        }

        pixel = result.WithElement(3, alpha).AsVector4();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Transform3x3(Vector128<float> c0, Vector128<float> c1, Vector128<float> c2, Vector128<float> v)
        => c0 * Vector128.Shuffle(v, Vector128.Create(0, 0, 0, 0))
           + c1 * Vector128.Shuffle(v, Vector128.Create(1, 1, 1, 1))
           + c2 * Vector128.Shuffle(v, Vector128.Create(2, 2, 2, 2));

    /// <summary>Applies hue-preserving C1 rational highlight roll-off in linear Rec. 2020 to one level on the calling thread.</summary>
    public static void ApplyRollOffLevel(in ImagePixels baseLevel, double headroom, double peakLuminance, Span<byte> destination)
    {
        var (bw, bh) = (baseLevel.Size.Width, baseLevel.Size.Height);
        var p = GainMapFormula.GetRollOffParameters(headroom, peakLuminance);
        using var baseRowBuffer = new PooledBuffer<Vector4>(bw);
        ApplyRollOffRows(baseLevel, p, baseRowBuffer.Span[..bw], 0, bh, destination);
    }

    /// <summary>Applies hue-preserving C1 rational highlight roll-off in linear Rec. 2020 to a range of rows.</summary>
    public static void ApplyRollOffRows(
        in ImagePixels baseLevel,
        Vector4 rollOffParams,
        Span<Vector4> baseRow,
        int yStart,
        int yEnd,
        Span<byte> destinationRows)
    {
        var bw = baseLevel.Size.Width;
        var dstStride = bw * 8;
        var isOpaque = baseLevel.Alpha == BitmapAlpha.Opaque;
        var knee = rollOffParams.X;
        var peak = rollOffParams.Y;
        var d = rollOffParams.Z;
        var oneMinusDoverL = rollOffParams.W;
        var m = ColorSpaceMatrix.SrgbToRec2020;
        var c0 = Vector128.Create((float)m.Column0.X, (float)m.Column0.Y, (float)m.Column0.Z, 0f);
        var c1 = Vector128.Create((float)m.Column1.X, (float)m.Column1.Y, (float)m.Column1.Z, 0f);
        var c2 = Vector128.Create((float)m.Column2.X, (float)m.Column2.Y, (float)m.Column2.Z, 0f);
        var vMinHalf = Vector128.Create(-MaxHalf);
        var vMaxHalf = Vector128.Create(MaxHalf);
        ref var baseRowRef = ref MemoryMarshal.GetReference(baseRow);

        for (var y = yStart; y < yEnd; y++)
        {
            ImageShrinker.ReadRow(baseLevel.GetRow(y), baseLevel.Format, baseLevel.Alpha, baseRow);
            for (var x = 0; x < bw; x++)
            {
                ref var px = ref Unsafe.Add(ref baseRowRef, x);
                var c = px.AsVector128();
                var alpha = isOpaque ? 1f : Math.Clamp(c.GetElement(3), 0f, 1f);
                var rec2020 = Transform3x3(c0, c1, c2, c);
                var maxC = MathF.Max(rec2020.GetElement(0), MathF.Max(rec2020.GetElement(1), rec2020.GetElement(2)));
                var straightMax = !isOpaque && alpha > 0f ? maxC / alpha : maxC;
                if (straightMax > knee)
                {
                    var u = MathF.Min(straightMax, peak) - knee;
                    var mapped = knee + (d * u) / (d + u * oneMinusDoverL);
                    var scale = mapped / straightMax;
                    c = Vector128.MinNative(Vector128.MaxNative(c * scale, vMinHalf), vMaxHalf);
                }
                px = c.WithElement(3, alpha).AsVector4();
            }
            ColorKernels.Write(MemoryMarshal.Cast<Vector4, Color>(baseRow), BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight, destinationRows.Slice((y - yStart) * dstStride, dstStride));
        }
    }

    /// <summary>Scalar reference kernel for comparing against the SIMD implementation in unit tests.</summary>
    internal static void ApplyLevelScalar(
        in ImagePixels baseLevel,
        in ImagePixels mapLevel,
        in GainMapMapping mapping,
        in GainMapMetadata metadata,
        BitmapFormat baseFormat,
        double weight,
        Span<byte> destination)
    {
        var (bw, bh) = (baseLevel.Size.Width, baseLevel.Size.Height);
        var (mw, mh) = (mapLevel.Size.Width, mapLevel.Size.Height);
        var isGrayMap = mapLevel.Format == BitmapFormat.Gray8Srgb;
        var isOpaque = baseLevel.Alpha == BitmapAlpha.Opaque;

        GainMapFormula.GetMatrices(metadata.Primaries, baseFormat, out var baseToGain, out var hasBaseToGain, out var gainToSrgb, out var hasGainToSrgb);
        var b2g0 = ToVector3(baseToGain.Column0);
        var b2g1 = ToVector3(baseToGain.Column1);
        var b2g2 = ToVector3(baseToGain.Column2);
        var g2s0 = ToVector3(gainToSrgb.Column0);
        var g2s1 = ToVector3(gainToSrgb.Column1);
        var g2s2 = ToVector3(gainToSrgb.Column2);

        var gainMin = new Vector3(ClampFloat(metadata.Red.Min), ClampFloat(metadata.Green.Min), ClampFloat(metadata.Blue.Min));
        var gainMax = new Vector3(ClampFloat(metadata.Red.Max), ClampFloat(metadata.Green.Max), ClampFloat(metadata.Blue.Max));
        static float ClampFloat(double value) => (float)Math.Clamp(value, -float.MaxValue, float.MaxValue);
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
        FillHorizontalCoords(bw, mw, mapping.OriginX, mapping.ScaleX, x0s, x1s, fxs);

        var minExpVec = new Vector3(-MaxExp);
        var maxExpVec = new Vector3(MaxExp);
        var minHalfVec = new Vector3(-MaxHalf);
        var maxHalfVec = new Vector3(MaxHalf);

        for (var y = 0; y < bh; y++)
        {
            ImageShrinker.ReadRow(baseLevel.GetRow(y), baseLevel.Format, baseLevel.Alpha, baseRow);

            var my = GainMapMapping.GetCoord(y, mapping.OriginY, mapping.ScaleY);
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
                    rgb = Transform3x3Scalar(b2g0, b2g1, b2g2, rgb);
                }

                var x0 = x0s[x];
                var x1 = x1s[x];
                var fx = fxs[x];
                Vector3 scale;
                if (isUniformChannel)
                {
                    var m00 = mapRow0[x0] * Inv255;
                    var m10 = mapRow0[x1] * Inv255;
                    var m01 = mapRow1[x0] * Inv255;
                    var m11 = mapRow1[x1] * Inv255;
                    var mv = Math.Clamp(Lerp(Lerp(m00, m10, fx), Lerp(m01, m11, fx), fy), 0f, 1f);
                    var decoded = mv == 0f ? 0f : MathF.Pow(mv, invGamma.X);
                    var exp = Math.Clamp((gainMin.X * (1f - decoded) + gainMax.X * decoded) * w, -MaxExp, MaxExp);
                    scale = new Vector3(MathF.Pow(2f, exp));
                }
                else
                {
                    Vector3 m00, m10, m01, m11;
                    if (isGrayMap)
                    {
                        m00 = new Vector3(mapRow0[x0] * Inv255);
                        m10 = new Vector3(mapRow0[x1] * Inv255);
                        m01 = new Vector3(mapRow1[x0] * Inv255);
                        m11 = new Vector3(mapRow1[x1] * Inv255);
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
                    var exp = Vector3.Clamp((gainMin * (Vector3.One - decoded) + gainMax * decoded) * w, minExpVec, maxExpVec);
                    scale = new Vector3(MathF.Pow(2f, exp.X), MathF.Pow(2f, exp.Y), MathF.Pow(2f, exp.Z));
                }

                Vector3 result;
                if (!isOpaque && alpha == 0f)
                {
                    var baseInGain = hasBaseToGain
                        ? Transform3x3Scalar(b2g0, b2g1, b2g2, new Vector3(baseColor.X, baseColor.Y, baseColor.Z))
                        : new Vector3(baseColor.X, baseColor.Y, baseColor.Z);
                    result = Vector3.Clamp(baseInGain * scale, minHalfVec, maxHalfVec);
                }
                else
                {
                    result = Vector3.Clamp((rgb + baseOffset) * scale - altOffset, minHalfVec, maxHalfVec);
                }

                if (hasGainToSrgb)
                {
                    result = Transform3x3Scalar(g2s0, g2s1, g2s2, result);
                }
                result = Vector3.Clamp(result, minHalfVec, maxHalfVec);

                if (!isOpaque && alpha > 0f)
                {
                    result = Vector3.Clamp(result * alpha, minHalfVec, maxHalfVec);
                }

                baseRow[x] = new Vector4(result, alpha);
            }

            ColorKernels.Write(MemoryMarshal.Cast<Vector4, Color>(baseRow), BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight, destination.Slice(y * dstStride, dstStride));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector3 ReadRgb(ReadOnlySpan<byte> row, int x)
        {
            var i = x * 4;
            return new Vector3(row[i] * Inv255, row[i + 1] * Inv255, row[i + 2] * Inv255);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Lerp(float a, float b, float t) => a + (b - a) * t;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector3 ToVector3(ColorVector v) => new((float)v.X, (float)v.Y, (float)v.Z);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector3 Transform3x3Scalar(Vector3 c0, Vector3 c1, Vector3 c2, Vector3 v) => c0 * v.X + c1 * v.Y + c2 * v.Z;
    }
}
