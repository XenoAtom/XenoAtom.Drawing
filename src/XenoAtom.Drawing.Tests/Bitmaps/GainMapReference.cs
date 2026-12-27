// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;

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
        var g = ch.Min + (ch.Max - ch.Min) * (v == 0.0 ? 0.0 : Math.Pow(v, 1.0 / ch.Gamma));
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
