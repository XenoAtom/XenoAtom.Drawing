// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;

namespace XenoAtom.Drawing.Tests.Colors;

/// <summary>
/// Independent exact reference for <see cref="OutputColor"/> in <see cref="double"/>, derived directly from CIE 1931 chromaticities
/// and standard transfer functions (IEC 61966-2-1, SMPTE ST 2084, ITU-R BT.2100 / CSS Color HDR).
/// </summary>
internal static class OutputColorReference
{
    private const double HlgPeak = 3.7743;
    private const double HlgA = 0.17883277;
    private const double HlgB = 0.28466892;
    private const double HlgC = 0.55991073;

    private static readonly double[,] s_srgbToXyz = FromPrimaries((0.3127, 0.3290), (0.64, 0.33), (0.30, 0.60), (0.15, 0.06));
    private static readonly double[,] s_xyzToSrgb = Invert3x3(s_srgbToXyz);
    private static readonly double[,] s_p3ToXyz = FromPrimaries((0.3127, 0.3290), (0.680, 0.320), (0.265, 0.690), (0.150, 0.060));
    private static readonly double[,] s_rec2020ToXyz = FromPrimaries((0.3127, 0.3290), (0.708, 0.292), (0.170, 0.797), (0.131, 0.046));

    public static readonly double[,] SrgbToDisplayP3 = Multiply3x3(Invert3x3(s_p3ToXyz), s_srgbToXyz);
    public static readonly double[,] DisplayP3ToSrgb = Multiply3x3(s_xyzToSrgb, s_p3ToXyz);
    public static readonly double[,] SrgbToRec2020 = Multiply3x3(Invert3x3(s_rec2020ToXyz), s_srgbToXyz);
    public static readonly double[,] Rec2020ToSrgb = Multiply3x3(s_xyzToSrgb, s_rec2020ToXyz);

    public static double EncodeMirrored(double value)
    {
        var abs = Math.Abs(value);
        var encoded = abs <= 0.0031308 ? abs * 12.92 : 1.055 * Math.Pow(abs, 1.0 / 2.4) - 0.055;
        return Math.CopySign(encoded, value);
    }

    public static double DecodeMirrored(double value)
    {
        var abs = Math.Abs(value);
        var linear = abs <= 0.04045 ? abs / 12.92 : Math.Pow((abs + 0.055) / 1.055, 2.4);
        return Math.CopySign(linear, value);
    }

    public static (double R, double G, double B) CompositeOverBlack(Color c, BlendSpace blendSpace, bool isClipped)
    {
        if (blendSpace == BlendSpace.EncodedDisplayP3)
        {
            var (pr, pg, pb) = ApplyMatrix(SrgbToDisplayP3, c.R, c.G, c.B);
            double er = EncodeMirrored(pr), eg = EncodeMirrored(pg), eb = EncodeMirrored(pb);
            if (isClipped)
            {
                (er, eg, eb) = (Math.Clamp(er, 0, 1), Math.Clamp(eg, 0, 1), Math.Clamp(eb, 0, 1));
            }
            return ApplyMatrix(DisplayP3ToSrgb, DecodeMirrored(er * c.A), DecodeMirrored(eg * c.A), DecodeMirrored(eb * c.A));
        }
        if (blendSpace == BlendSpace.EncodedSrgb)
        {
            double r = isClipped ? Math.Clamp(c.R, 0, 1) : c.R;
            double g = isClipped ? Math.Clamp(c.G, 0, 1) : c.G;
            double b = isClipped ? Math.Clamp(c.B, 0, 1) : c.B;
            return (DecodeMirrored(EncodeMirrored(r) * c.A), DecodeMirrored(EncodeMirrored(g) * c.A), DecodeMirrored(EncodeMirrored(b) * c.A));
        }
        return (
            (isClipped ? Math.Clamp(c.R, 0, 1) : c.R) * c.A,
            (isClipped ? Math.Clamp(c.G, 0, 1) : c.G) * c.A,
            (isClipped ? Math.Clamp(c.B, 0, 1) : c.B) * c.A);
    }

    public static (double R, double G, double B) ApplyMatrix(double[,] m, double r, double g, double b) => (
        m[0, 0] * r + m[0, 1] * g + m[0, 2] * b,
        m[1, 0] * r + m[1, 1] * g + m[1, 2] * b,
        m[2, 0] * r + m[2, 1] * g + m[2, 2] * b);

    public static double EncodeSrgb(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x <= 0.0031308 ? x * 12.92 : 1.055 * Math.Pow(x, 1 / 2.4) - 0.055;
    }

    public static double EncodePq(double light, double whiteLevel)
    {
        const double m1 = 2610.0 / 16384.0;
        const double m2 = 2523.0 / 4096.0 * 128.0;
        const double c1 = 3424.0 / 4096.0;
        const double c2 = 2413.0 / 4096.0 * 32.0;
        const double c3 = 2392.0 / 4096.0 * 32.0;
        var y = Math.Clamp(light * whiteLevel / 10000.0, 0, 1);
        if (y == 0)
        {
            return 0;
        }
        var ym1 = Math.Pow(y, m1);
        return Math.Pow((c1 + c2 * ym1) / (1.0 + c3 * ym1), m2);
    }

    public static double EncodeHlg(double light)
    {
        var e = Math.Clamp(light / HlgPeak, 0, 1);
        return e <= 1.0 / 12.0 ? Math.Sqrt(3.0 * e) : HlgA * Math.Log(12.0 * e - HlgB) + HlgC;
    }

    /// <summary>Decodes PQ [0, 1] to normalized display light [0, 1] (where 1 is 10,000 cd/m²).</summary>
    public static double DecodePq(double code)
    {
        const double m1 = 2610.0 / 16384.0;
        const double m2 = 2523.0 / 4096.0 * 128.0;
        const double c1 = 3424.0 / 4096.0;
        const double c2 = 2413.0 / 4096.0 * 32.0;
        const double c3 = 2392.0 / 4096.0 * 32.0;
        var v = Math.Clamp(code, 0, 1);
        if (v <= 0)
        {
            return 0;
        }
        var p = Math.Pow(v, 1.0 / m2);
        var num = Math.Max(p - c1, 0);
        return Math.Pow(num / (c2 - c3 * p), 1.0 / m1);
    }

    /// <summary>Decodes HLG [0, 1] to normalized signal light [0, 1].</summary>
    public static double DecodeHlg(double code)
    {
        var v = Math.Clamp(code, 0, 1);
        return v <= 0.5 ? v * v / 3.0 : (Math.Exp((v - HlgC) / HlgA) + HlgB) / 12.0;
    }

    /// <summary>Converts a straight linear sRGB color to the encoded output numbers for a target.</summary>
    public static (double R, double G, double B, double A) Convert(
        double r, double g, double b, double a,
        ColorPrimaries primaries, OutputCurve curve, double whiteLevel, double? headroom,
        bool isPremultiplied, bool isOpaque, bool isHardwareSrgb = false, bool isUnsignedFloat = false)
    {
        r = double.IsNaN(r) ? 0 : r;
        g = double.IsNaN(g) ? 0 : g;
        b = double.IsNaN(b) ? 0 : b;
        a = isOpaque ? 1 : double.IsNaN(a) ? 0 : Math.Clamp(a, 0, 1);

        if (primaries == ColorPrimaries.DisplayP3)
        {
            (r, g, b) = ApplyMatrix(SrgbToDisplayP3, r, g, b);
        }
        else if (primaries == ColorPrimaries.Rec2020)
        {
            (r, g, b) = ApplyMatrix(SrgbToRec2020, r, g, b);
        }

        switch (curve)
        {
            case OutputCurve.Srgb:
                if (isHardwareSrgb)
                {
                    if (isPremultiplied)
                    {
                        (r, g, b) = (r * a, g * a, b * a);
                    }
                    (r, g, b) = (Math.Clamp(r, 0, 1), Math.Clamp(g, 0, 1), Math.Clamp(b, 0, 1));
                    (r, g, b) = (EncodeSrgb(r), EncodeSrgb(g), EncodeSrgb(b));
                    return (r, g, b, a);
                }
                else if (isPremultiplied)
                {
                    // Premultiplied in linear target primaries, then sRGB-encoded.
                    (r, g, b) = (EncodeSrgb(r * a), EncodeSrgb(g * a), EncodeSrgb(b * a));
                    return (r, g, b, a);
                }
                else
                {
                    (r, g, b) = (EncodeSrgb(r), EncodeSrgb(g), EncodeSrgb(b));
                    return (r, g, b, a);
                }

            case OutputCurve.Linear:
                if (primaries == ColorPrimaries.Srgb && !isUnsignedFloat)
                {
                    if (headroom is { } h)
                    {
                        (r, g, b) = BoundInRec2020(r, g, b, h);
                    }
                }
                else
                {
                    var max = headroom ?? double.PositiveInfinity;
                    (r, g, b) = (Math.Clamp(r, 0, max), Math.Clamp(g, 0, max), Math.Clamp(b, 0, max));
                }
                break;

            case OutputCurve.ScRgb:
                if (headroom is { } scrgbH)
                {
                    (r, g, b) = BoundInRec2020(r, g, b, scrgbH);
                }
                var scale = whiteLevel / 80.0;
                (r, g, b) = (r * scale, g * scale, b * scale);
                break;

            case OutputCurve.Pq:
                var pqMax = headroom ?? double.PositiveInfinity;
                (r, g, b) = (
                    EncodePq(Math.Clamp(r, 0, pqMax), whiteLevel),
                    EncodePq(Math.Clamp(g, 0, pqMax), whiteLevel),
                    EncodePq(Math.Clamp(b, 0, pqMax), whiteLevel));
                break;

            case OutputCurve.Hlg:
                var hlgMax = Math.Min(headroom ?? HlgPeak, HlgPeak);
                (r, g, b) = (
                    EncodeHlg(Math.Clamp(r, 0, hlgMax)),
                    EncodeHlg(Math.Clamp(g, 0, hlgMax)),
                    EncodeHlg(Math.Clamp(b, 0, hlgMax)));
                break;
        }

        if (isPremultiplied)
        {
            (r, g, b) = (r * a, g * a, b * a);
        }
        return (r, g, b, a);
    }

    public static (double R, double G, double B) BoundInRec2020(double r, double g, double b, double headroom)
    {
        var (r2020, g2020, b2020) = ApplyMatrix(SrgbToRec2020, r, g, b);
        (r2020, g2020, b2020) = (Math.Clamp(r2020, 0, headroom), Math.Clamp(g2020, 0, headroom), Math.Clamp(b2020, 0, headroom));
        return ApplyMatrix(Rec2020ToSrgb, r2020, g2020, b2020);
    }

    /// <summary>Reads the raw encoded channel values from a bitmap pixel as normalized numbers (or float values for RgbaF16Linear).</summary>
    public static (double R, double G, double B, double A) ReadRaw(Bitmap bitmap, int x, int y)
    {
        var pixel = bitmap.GetRow(y).Slice(x * bitmap.Format.BytesPerPixel, bitmap.Format.BytesPerPixel);
        return bitmap.Format switch
        {
            BitmapFormat.Rgba8Srgb or BitmapFormat.Rgba8DisplayP3 => (pixel[0] / 255.0, pixel[1] / 255.0, pixel[2] / 255.0, pixel[3] / 255.0),
            BitmapFormat.Bgra8Srgb => (pixel[2] / 255.0, pixel[1] / 255.0, pixel[0] / 255.0, pixel[3] / 255.0),
            BitmapFormat.Gray8Srgb => (pixel[0] / 255.0, pixel[0] / 255.0, pixel[0] / 255.0, 1.0),
            BitmapFormat.Rgb10Srgb => ReadRgb10(BinaryPrimitives.ReadUInt32LittleEndian(pixel)),
            BitmapFormat.RgbaF16Linear => (
                (double)BinaryPrimitives.ReadHalfLittleEndian(pixel),
                (double)BinaryPrimitives.ReadHalfLittleEndian(pixel[2..]),
                (double)BinaryPrimitives.ReadHalfLittleEndian(pixel[4..]),
                (double)BinaryPrimitives.ReadHalfLittleEndian(pixel[6..])),
            _ => throw new ArgumentOutOfRangeException(nameof(bitmap)),
        };

        static (double, double, double, double) ReadRgb10(uint bits) => ((bits & 1023) / 1023.0, (bits >> 10 & 1023) / 1023.0, (bits >> 20 & 1023) / 1023.0, 1.0);
    }

    private static double[,] FromPrimaries((double X, double Y) white, (double X, double Y) red, (double X, double Y) green, (double X, double Y) blue)
    {
        double[,] m =
        {
            { red.X / red.Y, green.X / green.Y, blue.X / blue.Y },
            { 1, 1, 1 },
            { (1 - red.X - red.Y) / red.Y, (1 - green.X - green.Y) / green.Y, (1 - blue.X - blue.Y) / blue.Y },
        };
        var inv = Invert3x3(m);
        var (wx, wy, wz) = (white.X / white.Y, 1.0, (1 - white.X - white.Y) / white.Y);
        var (sr, sg, sb) = ApplyMatrix(inv, wx, wy, wz);
        return new[,]
        {
            { m[0, 0] * sr, m[0, 1] * sg, m[0, 2] * sb },
            { m[1, 0] * sr, m[1, 1] * sg, m[1, 2] * sb },
            { m[2, 0] * sr, m[2, 1] * sg, m[2, 2] * sb },
        };
    }

    private static double[,] Invert3x3(double[,] m)
    {
        var c00 = m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1];
        var c01 = m[1, 2] * m[2, 0] - m[1, 0] * m[2, 2];
        var c02 = m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0];
        var det = m[0, 0] * c00 + m[0, 1] * c01 + m[0, 2] * c02;
        return new[,]
        {
            { c00 / det, (m[0, 2] * m[2, 1] - m[0, 1] * m[2, 2]) / det, (m[0, 1] * m[1, 2] - m[0, 2] * m[1, 1]) / det },
            { c01 / det, (m[0, 0] * m[2, 2] - m[0, 2] * m[2, 0]) / det, (m[0, 2] * m[1, 0] - m[0, 0] * m[1, 2]) / det },
            { c02 / det, (m[0, 1] * m[2, 0] - m[0, 0] * m[2, 1]) / det, (m[0, 0] * m[1, 1] - m[0, 1] * m[1, 0]) / det },
        };
    }

    private static double[,] Multiply3x3(double[,] a, double[,] b)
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
}
