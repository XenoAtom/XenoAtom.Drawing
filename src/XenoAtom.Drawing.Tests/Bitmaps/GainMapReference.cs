// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Tests.Bitmaps;

/// <summary>
/// Independent exact <see cref="double"/> reference for ISO/IEC 21496-1 gain map application and rational knee HDR roll-off.
/// </summary>
internal static class GainMapReference
{
    private const double DefaultWhiteLevel = 203.0;

    // Exact D65 matrices from chromaticities (matching ITU-R BT.709, Display P3, ITU-R BT.2020).
    private static readonly double[,] s_srgbToP3 = Invert(BuildToSrgb(0.680, 0.320, 0.265, 0.690, 0.150, 0.060));
    private static readonly double[,] s_p3ToSrgb = BuildToSrgb(0.680, 0.320, 0.265, 0.690, 0.150, 0.060);
    private static readonly double[,] s_srgbToRec2020 = Invert(BuildToSrgb(0.708, 0.292, 0.170, 0.797, 0.131, 0.046));
    private static readonly double[,] s_rec2020ToSrgb = BuildToSrgb(0.708, 0.292, 0.170, 0.797, 0.131, 0.046);

    public static double GetWeight(double headroom, double baseHeadroom, double alternateHeadroom)
    {
        if (baseHeadroom == alternateHeadroom)
        {
            return 0.0;
        }
        var h = Math.Max(headroom, 1.0);
        if (alternateHeadroom > baseHeadroom)
        {
            if (h <= baseHeadroom) return 0.0;
            if (h >= alternateHeadroom) return 1.0;
        }
        else
        {
            if (h >= baseHeadroom) return 0.0;
            if (h <= alternateHeadroom) return -1.0;
        }

        var logBase = Math.Log2(baseHeadroom);
        var logAlt = Math.Log2(alternateHeadroom);
        if (logAlt == logBase)
        {
            return 0.0;
        }
        var w = Math.Clamp((Math.Log2(h) - logBase) / (logAlt - logBase), 0.0, 1.0);
        return alternateHeadroom < baseHeadroom ? -w : w;
    }

    public static (double R, double G, double B, double A) ApplyPixel(
        (double R, double G, double B, double A) baseLinearSrgb,
        (double R, double G, double B) mapRaw,
        in GainMapMetadata metadata,
        BitmapFormat baseFormat,
        double headroom)
    {
        var weight = GetWeight(headroom, metadata.BaseHeadroom, metadata.AlternateHeadroom);
        if (weight == 0.0)
        {
            return baseLinearSrgb;
        }

        var primaries = metadata.Primaries == ColorPrimaries.Automatic
            ? (baseFormat == BitmapFormat.Rgba8DisplayP3 ? ColorPrimaries.DisplayP3 : ColorPrimaries.Srgb)
            : metadata.Primaries;

        var (r, g, b) = primaries switch
        {
            ColorPrimaries.DisplayP3 => Multiply(s_srgbToP3, baseLinearSrgb.R, baseLinearSrgb.G, baseLinearSrgb.B),
            ColorPrimaries.Rec2020 => Multiply(s_srgbToRec2020, baseLinearSrgb.R, baseLinearSrgb.G, baseLinearSrgb.B),
            _ => (baseLinearSrgb.R, baseLinearSrgb.G, baseLinearSrgb.B),
        };

        r = ApplyChannel(r, mapRaw.R, metadata.Red, weight);
        g = ApplyChannel(g, mapRaw.G, metadata.Green, weight);
        b = ApplyChannel(b, mapRaw.B, metadata.Blue, weight);

        (r, g, b) = primaries switch
        {
            ColorPrimaries.DisplayP3 => Multiply(s_p3ToSrgb, r, g, b),
            ColorPrimaries.Rec2020 => Multiply(s_rec2020ToSrgb, r, g, b),
            _ => (r, g, b),
        };

        return (ClampHalf(r), ClampHalf(g), ClampHalf(b), baseLinearSrgb.A);
    }

    /// <summary>
    /// Evaluates a full <see cref="GainMapImage"/> in <see cref="double"/> precision into extended linear sRGB,
    /// using exact bilinear sampling of <see cref="GainMapImage.GainMap"/> at pixel centers (never sRGB-decoding map bytes).
    /// </summary>
    public static (double R, double G, double B, double A)[] ApplyImage(GainMapImage image, double headroom)
    {
        var baseBmp = image.Base;
        var mapBmp = image.GainMap;
        var result = new (double R, double G, double B, double A)[baseBmp.Width * baseBmp.Height];

        for (var y = 0; y < baseBmp.Height; y++)
        {
            for (var x = 0; x < baseBmp.Width; x++)
            {
                var baseColor = ReadBaseLinearSrgb(baseBmp, x, y);
                var mapSample = SampleGainMapBilinear(mapBmp, x, y, baseBmp.Width, baseBmp.Height);
                result[y * baseBmp.Width + x] = ApplyPixel(baseColor, mapSample, image.Metadata, baseBmp.Format, headroom);
            }
        }
        return result;
    }

    public static (double R, double G, double B) SampleGainMapBilinear(Bitmap map, int x, int y, int baseWidth, int baseHeight)
    {
        var fx = (x + 0.5) * map.Width / baseWidth - 0.5;
        var fy = (y + 0.5) * map.Height / baseHeight - 0.5;
        var x0 = Math.Clamp((int)Math.Floor(fx), 0, map.Width - 1);
        var y0 = Math.Clamp((int)Math.Floor(fy), 0, map.Height - 1);
        var x1 = Math.Min(x0 + 1, map.Width - 1);
        var y1 = Math.Min(y0 + 1, map.Height - 1);
        var tx = Math.Clamp(fx - Math.Floor(fx), 0.0, 1.0);
        var ty = Math.Clamp(fy - Math.Floor(fy), 0.0, 1.0);
        if (fx <= 0) tx = 0;
        if (fx >= map.Width - 1) tx = 0;
        if (fy <= 0) ty = 0;
        if (fy >= map.Height - 1) ty = 0;

        var c00 = ReadMapRaw(map, x0, y0);
        var c10 = ReadMapRaw(map, x1, y0);
        var c01 = ReadMapRaw(map, x0, y1);
        var c11 = ReadMapRaw(map, x1, y1);

        var r = Lerp(Lerp(c00.R, c10.R, tx), Lerp(c01.R, c11.R, tx), ty);
        var g = Lerp(Lerp(c00.G, c10.G, tx), Lerp(c01.G, c11.G, tx), ty);
        var b = Lerp(Lerp(c00.B, c10.B, tx), Lerp(c01.B, c11.B, tx), ty);
        return (r, g, b);
    }

    public static (double R, double G, double B) ApplyRollOffRec2020(double r, double g, double b, double headroom, double peakLuminance)
    {
        var peak = peakLuminance / DefaultWhiteLevel;
        if (!double.IsFinite(headroom) || peak <= headroom)
        {
            return (r, g, b);
        }

        var knee = Math.Min(1.0, 0.75 + 0.25 * (headroom - 1.0));
        var m = Math.Max(r, Math.Max(g, b));
        if (m <= knee)
        {
            return (r, g, b);
        }

        var u = Math.Min(m, peak) - knee;
        var l = peak - knee;
        var d = headroom - knee;
        var mapped = knee + d * u / (d + u * (1.0 - d / l));
        var s = mapped / m;
        return (r * s, g * s, b * s);
    }

    private static double ApplyChannel(double baseValue, double mapValue, in GainMapChannel ch, double weight)
    {
        var v = Math.Clamp(mapValue, 0.0, 1.0);
        var g = ch.MinStops + (ch.MaxStops - ch.MinStops) * (v == 0.0 ? 0.0 : Math.Pow(v, 1.0 / ch.Gamma));
        var exponent = double.IsNaN(g) ? 0.0 : Math.Clamp(weight * g, -64.0, 64.0);
        return ClampHalf((baseValue + ch.BaseOffset) * Math.Pow(2.0, exponent) - ch.AlternateOffset);
    }

    private static double ClampHalf(double value) => double.IsNaN(value) ? 0.0 : Math.Clamp(value, -65504.0, 65504.0);

    private static (double R, double G, double B) ReadMapRaw(Bitmap map, int x, int y)
    {
        var row = map.GetRow(y);
        if (map.Format == BitmapFormat.Gray8Srgb)
        {
            var v = row[x] / 255.0;
            return (v, v, v);
        }
        var o = x * 4;
        return (row[o] / 255.0, row[o + 1] / 255.0, row[o + 2] / 255.0);
    }

    private static (double R, double G, double B, double A) ReadBaseLinearSrgb(Bitmap bitmap, int x, int y)
    {
        var row = bitmap.GetRow(y);
        switch (bitmap.Format)
        {
            case BitmapFormat.Rgba8Srgb:
            {
                var o = x * 4;
                return (DecodeSrgb(row[o] / 255.0), DecodeSrgb(row[o + 1] / 255.0), DecodeSrgb(row[o + 2] / 255.0), row[o + 3] / 255.0);
            }
            case BitmapFormat.Rgba8DisplayP3:
            {
                var o = x * 4;
                var (r, g, b) = Multiply(s_p3ToSrgb, DecodeSrgb(row[o] / 255.0), DecodeSrgb(row[o + 1] / 255.0), DecodeSrgb(row[o + 2] / 255.0));
                return (r, g, b, row[o + 3] / 255.0);
            }
            case BitmapFormat.Gray8Srgb:
            {
                var v = DecodeSrgb(row[x] / 255.0);
                return (v, v, v, 1.0);
            }
            case BitmapFormat.RgbaF16Linear:
            {
                var halves = MemoryMarshal.Cast<byte, Half>(row);
                var o = x * 4;
                return ((double)halves[o], (double)halves[o + 1], (double)halves[o + 2], (double)halves[o + 3]);
            }
            default:
                throw new NotSupportedException($"Format {bitmap.Format} not handled in reference.");
        }
    }

    private static double DecodeSrgb(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static (double, double, double) Multiply(double[,] m, double x, double y, double z) => (
        m[0, 0] * x + m[0, 1] * y + m[0, 2] * z,
        m[1, 0] * x + m[1, 1] * y + m[1, 2] * z,
        m[2, 0] * x + m[2, 1] * y + m[2, 2] * z);

    private static double[,] BuildToSrgb(double rx, double ry, double gx, double gy, double bx, double by)
    {
        var toXyz = FromPrimaries(0.3127, 0.3290, rx, ry, gx, gy, bx, by);
        var xyzToSrgb = Invert(FromPrimaries(0.3127, 0.3290, 0.64, 0.33, 0.30, 0.60, 0.15, 0.06));
        return MultiplyMatrix(xyzToSrgb, toXyz);
    }

    private static double[,] FromPrimaries(double wx, double wy, double rx, double ry, double gx, double gy, double bx, double by)
    {
        double[,] c =
        {
            { rx / ry, gx / gy, bx / by },
            { 1.0, 1.0, 1.0 },
            { (1 - rx - ry) / ry, (1 - gx - gy) / gy, (1 - bx - by) / by },
        };
        var inv = Invert(c);
        var (sr, sg, sb) = Multiply(inv, wx / wy, 1.0, (1 - wx - wy) / wy);
        return new[,]
        {
            { c[0, 0] * sr, c[0, 1] * sg, c[0, 2] * sb },
            { c[1, 0] * sr, c[1, 1] * sg, c[1, 2] * sb },
            { c[2, 0] * sr, c[2, 1] * sg, c[2, 2] * sb },
        };
    }

    private static double[,] MultiplyMatrix(double[,] a, double[,] b)
    {
        var r = new double[3, 3];
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                r[i, j] = a[i, 0] * b[0, j] + a[i, 1] * b[1, j] + a[i, 2] * b[2, j];
            }
        }
        return r;
    }

    /// <summary>Scalar reference kernel for comparing against the SIMD <see cref="GainMapRows"/> implementation in unit tests.</summary>
    public static void ApplyLevelScalar(
        in ImagePixels baseLevel,
        in ImagePixels mapLevel,
        in GainMapMapping mapping,
        in GainMapMetadata metadata,
        BitmapFormat baseFormat,
        double weight,
        Span<byte> destination)
    {
        const float inv255 = 1f / 255f;
        const float maxHalf = (float)GainMapFormula.MaxHalfValue;
        const float maxExp = (float)GainMapFormula.MaxLogGainExponent;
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

        var gainMin = new Vector3(ClampFloat(metadata.Red.MinStops), ClampFloat(metadata.Green.MinStops), ClampFloat(metadata.Blue.MinStops));
        var gainMax = new Vector3(ClampFloat(metadata.Red.MaxStops), ClampFloat(metadata.Green.MaxStops), ClampFloat(metadata.Blue.MaxStops));
        static float ClampFloat(double value) => (float)Math.Clamp(value, -float.MaxValue, float.MaxValue);
        static float ClampInvGamma(double gamma) => (float)Math.Min(1.0 / gamma, 1e30);
        var invGamma = new Vector3(ClampInvGamma(metadata.Red.Gamma), ClampInvGamma(metadata.Green.Gamma), ClampInvGamma(metadata.Blue.Gamma));
        var baseOffset = new Vector3((float)metadata.Red.BaseOffset, (float)metadata.Green.BaseOffset, (float)metadata.Blue.BaseOffset);
        var altOffset = new Vector3((float)metadata.Red.AlternateOffset, (float)metadata.Green.AlternateOffset, (float)metadata.Blue.AlternateOffset);
        var w = (float)weight;
        var isUniformChannel = isGrayMap && metadata.Red == metadata.Green && metadata.Red == metadata.Blue;

        var dstStride = bw * 8;
        var mapBytes = mapLevel.Bytes;
        var mapStride = mapLevel.Stride;

        var baseRow = new Vector4[bw];
        var x0s = new int[bw];
        var x1s = new int[bw];
        var fxs = new float[bw];
        GainMapKernels.FillHorizontalCoords(bw, mw, mapping.OriginX, mapping.ScaleX, x0s, x1s, fxs);

        var minExpVec = new Vector3(-maxExp);
        var maxExpVec = new Vector3(maxExp);
        var minHalfVec = new Vector3(-maxHalf);
        var maxHalfVec = new Vector3(maxHalf);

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
                    var m00 = mapRow0[x0] * inv255;
                    var m10 = mapRow0[x1] * inv255;
                    var m01 = mapRow1[x0] * inv255;
                    var m11 = mapRow1[x1] * inv255;
                    var mv = Math.Clamp(LerpF(LerpF(m00, m10, fx), LerpF(m01, m11, fx), fy), 0f, 1f);
                    var decoded = mv == 0f ? 0f : MathF.Pow(mv, invGamma.X);
                    var exp = Math.Clamp((gainMin.X * (1f - decoded) + gainMax.X * decoded) * w, -maxExp, maxExp);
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
            return new Vector3(row[i] * inv255, row[i + 1] * inv255, row[i + 2] * inv255);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float LerpF(float a, float b, float t) => a + (b - a) * t;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector3 ToVector3(ColorVector v) => new((float)v.X, (float)v.Y, (float)v.Z);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector3 Transform3x3Scalar(Vector3 c0, Vector3 c1, Vector3 c2, Vector3 v) => c0 * v.X + c1 * v.Y + c2 * v.Z;
    }

    private static double[,] Invert(double[,] m)
    {
        var det = m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1])
                - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0])
                + m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]);
        return new[,]
        {
            { (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1]) / det, (m[0, 2] * m[2, 1] - m[0, 1] * m[2, 2]) / det, (m[0, 1] * m[1, 2] - m[0, 2] * m[1, 1]) / det },
            { (m[1, 2] * m[2, 0] - m[1, 0] * m[2, 2]) / det, (m[0, 0] * m[2, 2] - m[0, 2] * m[2, 0]) / det, (m[0, 2] * m[1, 0] - m[0, 0] * m[1, 2]) / det },
            { (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]) / det, (m[0, 1] * m[2, 0] - m[0, 0] * m[2, 1]) / det, (m[0, 0] * m[1, 1] - m[0, 1] * m[1, 0]) / det },
        };
    }
}
