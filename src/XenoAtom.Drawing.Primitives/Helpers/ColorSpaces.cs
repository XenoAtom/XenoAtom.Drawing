// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Helpers;

/// <summary>
/// Conversions between linear light with the primaries of sRGB and other color spaces, as CSS Color 4 defines them. They are computed with
/// <see cref="double"/>, so that a color with <see cref="float"/> is rounded only once.
/// </summary>
/// <remarks>
/// The matrices are exact products of those of the specification: the tests derive them again. No value is clipped, and negative ones
/// follow the curves mirrored at zero.
/// </remarks>
internal static class ColorSpaces
{
    // A smaller saturation or chroma has no hue: the one it has is only made of rounding errors. The limits of CSS Color 4, for numbers from 0 to 1 in Hsl and Hwb.
    private const double MinSaturation = 0.00001, MinLchChroma = 0.0015, MinOklchChroma = 0.000004;

    // The parts of the curve of CIE Lab: 6^3 / 29^3 and 29^3 / 3^3
    private const double LabEpsilon = 216 / 24389.0, LabKappa = 24389 / 27.0;

    public static bool IsDefined(ColorSpace space) => (uint)space <= (uint)ColorSpace.Rec2020;

    /// <summary>Gets which of the three numbers is a hue, or -1.</summary>
    public static int GetHueIndex(ColorSpace space) => space switch
    {
        ColorSpace.Hsl or ColorSpace.Hwb => 0,
        ColorSpace.Oklch or ColorSpace.Lch => 2,
        _ => -1,
    };

    /// <summary>
    /// Makes a real gray of a color whose hue has no power, because its saturation or chroma is only an error of rounding. Another space can have a hue for
    /// such a rest of a color.
    /// </summary>
    public static (double First, double Second, double Third) RemoveRest(ColorSpace space, double first, double second, double third) => space switch
    {
        ColorSpace.Hsl when Math.Abs(second) <= MinSaturation => (first, 0, third),
        ColorSpace.Hwb when second + third >= 1 - MinSaturation => (first, second / (second + third), third / (second + third)),
        ColorSpace.Oklch when Math.Abs(second) <= MinOklchChroma => (first, 0, third),
        ColorSpace.Lch when Math.Abs(second) <= MinLchChroma => (first, 0, third),
        _ => (first, second, third),
    };

    /// <summary>Converts the numbers of a space to linear light.</summary>
    public static (double R, double G, double B) ToLinear(ColorSpace space, double first, double second, double third) => space switch
    {
        ColorSpace.Linear => (first, second, third),
        ColorSpace.EncodedSrgb => FromSrgb(first, second, third),
        ColorSpace.Oklab => FromOklab(first, second, third),
        ColorSpace.Oklch => FromOklch(first, second, third),
        ColorSpace.Lab => FromLab(first, second, third),
        ColorSpace.Lch => FromLch(first, second, third),
        ColorSpace.Hsl => FromHsl(first, second, third),
        ColorSpace.Hwb => FromHwb(first, second, third),
        ColorSpace.DisplayP3 => FromDisplayP3(first, second, third),
        ColorSpace.A98Rgb => FromA98Rgb(first, second, third),
        ColorSpace.ProPhotoRgb => FromProPhotoRgb(first, second, third),
        _ => FromRec2020(first, second, third),
    };

    /// <summary>Converts linear light to the numbers of a space.</summary>
    /// <returns>The numbers. The hue is from 0 up to 360, or <c>NaN</c> if there is none.</returns>
    public static (double First, double Second, double Third) FromLinear(ColorSpace space, double r, double g, double b)
    {
        switch (space)
        {
            case ColorSpace.Linear:
                return (r, g, b);
            case ColorSpace.EncodedSrgb:
                return ToSrgb(r, g, b);
            case ColorSpace.Oklab:
                return ToOklab(r, g, b);
            case ColorSpace.Oklch:
                return ToPolar(ToOklab(r, g, b), MinOklchChroma);
            case ColorSpace.Lab:
                return ToLab(r, g, b);
            case ColorSpace.Lch:
                return ToPolar(ToLab(r, g, b), MinLchChroma);
            case ColorSpace.Hsl:
                return ToHsl(r, g, b);
            case ColorSpace.Hwb:
                return ToHwb(r, g, b);
            case ColorSpace.DisplayP3:
                (r, g, b) = ToLightOf(space, r, g, b);
                return ToSrgb(r, g, b);
            case ColorSpace.A98Rgb:
                (r, g, b) = ToLightOf(space, r, g, b);
                return (Power(r, 256 / 563.0), Power(g, 256 / 563.0), Power(b, 256 / 563.0));
            case ColorSpace.ProPhotoRgb:
                (r, g, b) = ToLightOf(space, r, g, b);
                return (EncodeProPhoto(r), EncodeProPhoto(g), EncodeProPhoto(b));
            default:
                (r, g, b) = ToLightOf(space, r, g, b);
                return (Power(r, 1 / 2.4), Power(g, 1 / 2.4), Power(b, 1 / 2.4));
        }

        static double EncodeProPhoto(double value) => Math.Abs(value) >= 1 / 512.0 ? Power(value, 1 / 1.8) : value * 16;
    }

    /// <summary>Converts linear light to the one of the red, green and blue of another space. Those of all other spaces are the ones of sRGB.</summary>
    public static (double R, double G, double B) ToLightOf(ColorSpace space, double r, double g, double b) => space switch
    {
        ColorSpace.DisplayP3 => (
            0.8224619687143623 * r + 0.17753803128563775 * g,
            0.03319419885096162 * r + 0.9668058011490384 * g,
            0.017082630721120033 * r + 0.07239744066396347 * g + 0.9105199286149165 * b),
        ColorSpace.A98Rgb => (
            0.7151256068556247 * r + 0.2848743931443754 * g,
            g,
            0.04116194845011847 * g + 0.9588380515498816 * b),
        ColorSpace.ProPhotoRgb => (
            0.5292769776226117 * r + 0.330154501978493 * g + 0.14056852039889559 * b,
            0.09836585954044923 * r + 0.8734707129069617 * g + 0.02816342755258901 * b,
            0.01687534092138685 * r + 0.11765941425612084 * g + 0.8654652448224924 * b),
        ColorSpace.Rec2020 => (
            0.627403895934699 * r + 0.3292830383778837 * g + 0.043313065687417225 * b,
            0.06909728935823208 * r + 0.9195403950754587 * g + 0.011362315566309178 * b,
            0.01639143887515028 * r + 0.08801330787722575 * g + 0.895595253247624 * b),
        _ => (r, g, b),
    };

    /// <summary>Converts the light of the red, green and blue of another space to the one of sRGB: the way back of <see cref="ToLightOf"/>.</summary>
    public static (double R, double G, double B) FromLightOf(ColorSpace space, double r, double g, double b) => space switch
    {
        ColorSpace.DisplayP3 => (
            1.2249401762805598 * r - 0.22494017628055996 * g,
            -0.04205695470968816 * r + 1.042056954709688 * g,
            -0.019637554590334432 * r - 0.07863604555063189 * g + 1.0982736001409663 * b),
        ColorSpace.A98Rgb => (
            1.3983557439607783 * r - 0.3983557439607783 * g,
            g,
            -0.042928989294473266 * g + 1.0429289892944733 * b),
        ColorSpace.ProPhotoRgb => (
            2.0343808495169955 * r - 0.7276357899341348 * g - 0.3067450595828617 * b,
            -0.22882573163305026 * r + 1.231742541190105 * g - 0.0029168095570545243 * b,
            -0.008558828783917418 * r - 0.1532667021380372 * g + 1.1618255309219545 * b),
        ColorSpace.Rec2020 => (
            1.6604910021084345 * r - 0.5876411387885495 * g - 0.07284986331988488 * b,
            -0.12455047452159074 * r + 1.1328998971259603 * g - 0.008349422604369477 * b,
            -0.018150763354905303 * r - 0.10057889800800739 * g + 1.1187296613629127 * b),
        _ => (r, g, b),
    };

    // A power that is mirrored at 0
    private static double Power(double value, double exponent) => Math.CopySign(Math.Pow(Math.Abs(value), exponent), value);

    public static double DecodeSrgb(double value)
    {
        var size = Math.Abs(value);
        return size <= 0.04045 ? value / 12.92 : Math.CopySign(Math.Pow((size + 0.055) / 1.055, 2.4), value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double EncodeSrgb(double value)
    {
        var size = Math.Abs(value);
        return size <= 0.0031308 ? value * 12.92 : Math.CopySign(1.055 * Math.Pow(size, 1 / 2.4) - 0.055, value);
    }

    public static (double R, double G, double B) FromSrgb(double r, double g, double b) => (DecodeSrgb(r), DecodeSrgb(g), DecodeSrgb(b));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (double R, double G, double B) ToSrgb(double r, double g, double b) => (EncodeSrgb(r), EncodeSrgb(g), EncodeSrgb(b));

    public static (double R, double G, double B) FromDisplayP3(double r, double g, double b)
    {
        // The curve is the one of sRGB.
        (r, g, b) = FromSrgb(r, g, b);
        return FromLightOf(ColorSpace.DisplayP3, r, g, b);
    }

    public static (double R, double G, double B) FromA98Rgb(double r, double g, double b)
        => FromLightOf(ColorSpace.A98Rgb, Power(r, 563 / 256.0), Power(g, 563 / 256.0), Power(b, 563 / 256.0));

    public static (double R, double G, double B) FromProPhotoRgb(double r, double g, double b)
    {
        return FromLightOf(ColorSpace.ProPhotoRgb, Decode(r), Decode(g), Decode(b));

        static double Decode(double value) => Math.Abs(value) <= 16 / 512.0 ? value / 16 : Power(value, 1.8);
    }

    // The curve of the reference display, BT.1886, and not the one of the camera: CSS Color 4, the draft of 22 December 2026.
    public static (double R, double G, double B) FromRec2020(double r, double g, double b)
        => FromLightOf(ColorSpace.Rec2020, Power(r, 2.4), Power(g, 2.4), Power(b, 2.4));

    public static (double R, double G, double B) FromHsl(double hue, double saturation, double lightness)
    {
        var (r, g, b) = HslToSrgb(hue, saturation, lightness);
        return FromSrgb(r, g, b);
    }

    public static (double R, double G, double B) FromHwb(double hue, double white, double black)
    {
        var sum = white + black;
        if (sum >= 1)
        {
            var gray = DecodeSrgb(white / sum);
            return (gray, gray, gray);
        }
        var (r, g, b) = HslToSrgb(hue, 1, 0.5);
        return FromSrgb(r * (1 - sum) + white, g * (1 - sum) + white, b * (1 - sum) + white);
    }

    private static (double R, double G, double B) HslToSrgb(double hue, double saturation, double lightness)
    {
        // Beside a huge hue, the offsets of the channels would be lost.
        hue %= 360;
        var amplitude = saturation * Math.Min(lightness, 1 - lightness);
        return (Channel(0), Channel(8), Channel(4));

        double Channel(int offset)
        {
            var k = (offset + hue / 30) % 12;
            if (k < 0)
            {
                k += 12;
            }
            return lightness - amplitude * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1));
        }
    }

    private static (double Hue, double Saturation, double Lightness) ToHsl(double r, double g, double b)
    {
        (r, g, b) = ToSrgb(r, g, b);
        var (hue, min, max) = GetHue(r, g, b);
        var lightness = (min + max) / 2;
        var distance = Math.Min(lightness, 1 - lightness);
        var saturation = Math.Abs(distance) <= MinSaturation ? 0 : (max - lightness) / distance;
        if (saturation < 0)
        {
            // Far outside of sRGB. The opposite hue has a positive one.
            (hue, saturation) = (hue >= 180 ? hue - 180 : hue + 180, -saturation);
        }
        return saturation <= MinSaturation ? (double.NaN, 0, lightness) : (hue, saturation, lightness);
    }

    private static (double Hue, double White, double Black) ToHwb(double r, double g, double b)
    {
        (r, g, b) = ToSrgb(r, g, b);
        var (hue, min, max) = GetHue(r, g, b);
        return max - min <= MinSaturation ? (double.NaN, min, 1 - min) : (hue, min, 1 - max);
    }

    private static (double Hue, double Min, double Max) GetHue(double r, double g, double b)
    {
        var (min, max) = (Math.Min(Math.Min(r, g), b), Math.Max(Math.Max(r, g), b));
        var size = max - min;
        var sixth = max == r ? (g - b) / size : max == g ? (b - r) / size + 2 : (r - g) / size + 4;
        return (ToHue(sixth * 60), min, max);
    }

    // An angle from 0 up to, but not including 360
    public static double ToHue(double degrees)
    {
        degrees %= 360;
        if (degrees < 0)
        {
            degrees += 360;
        }
        return degrees == 360 ? 0 : degrees; // A tiny negative one is rounded to 360
    }

    public static (double R, double G, double B) FromOklch(double lightness, double chroma, double hue)
    {
        var (sin, cos) = Math.SinCos(double.DegreesToRadians(hue % 360));
        return FromOklab(lightness, chroma * cos, chroma * sin);
    }

    private static (double R, double G, double B) FromLch(double lightness, double chroma, double hue)
    {
        var (sin, cos) = Math.SinCos(double.DegreesToRadians(hue % 360));
        return FromLab(lightness, chroma * cos, chroma * sin);
    }

    private static (double Lightness, double Chroma, double Hue) ToPolar((double Lightness, double A, double B) color, double minChroma)
    {
        var chroma = Math.Sqrt(color.A * color.A + color.B * color.B);
        return chroma <= minChroma ? (color.Lightness, 0, double.NaN) : (color.Lightness, chroma, ToHue(double.RadiansToDegrees(Math.Atan2(color.B, color.A))));
    }

    // CIE Lab is relative to the white of D50. The numbers of the matrices are divided by this white.
    private static (double R, double G, double B) FromLab(double lightness, double a, double b)
    {
        var middle = (lightness + 16) / 116;
        var x = Decode(middle + a / 500);
        var y = Decode(middle);
        var z = Decode(middle - b / 200);
        return (
            3.0222336522944784 * x - 1.6173859980180427 * y - 0.4048476542764369 * z,
            -0.9438482461515547 * x + 1.9162543773959886 * y + 0.027593868755566336 * z,
            0.06938627393942093 * x - 0.22897675981518203 * y + 1.159590485875761 * z);

        static double Decode(double value) => value * value * value is var cube && cube > LabEpsilon ? cube : (116 * value - 16) / LabKappa;
    }

    private static (double Lightness, double A, double B) ToLab(double r, double g, double b)
    {
        var x = Encode(0.45221165824248083 * r + 0.399412253942934 * g + 0.14837608781458556 * b);
        var y = Encode(0.22249317711056527 * r + 0.7168870130944824 * g + 0.060619809794952365 * b);
        var z = Encode(0.01687534092138685 * r + 0.11765941425612085 * g + 0.8654652448224924 * b);
        return (116 * y - 16, 500 * (x - y), 200 * (y - z));

        static double Encode(double value) => value > LabEpsilon ? Math.Cbrt(value) : (LabKappa * value + 16) / 116;
    }

    public static (double R, double G, double B) FromOklab(double lightness, double a, double b)
    {
        var l = Cube(lightness + 0.396337777376175 * a + 0.2158037573099136 * b);
        var m = Cube(lightness - 0.10556134581565856 * a - 0.06385417282581334 * b);
        var s = Cube(lightness - 0.08948417752981182 * a - 1.2914855480194094 * b);
        return (
            4.076741636075958 * l - 3.3077115392580625 * m + 0.23096990318210447 * s,
            -1.268437973285032 * l + 2.609757349287689 * m - 0.3413193760026573 * s,
            -0.00419607613867548 * l - 0.7034186179359363 * m + 1.7076146940746117 * s);

        static double Cube(double value) => value * value * value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (double Lightness, double A, double B) ToOklab(double r, double g, double b)
    {
        var l = Math.Cbrt(0.412221469470763 * r + 0.5363325372617348 * g + 0.0514459932675022 * b);
        var m = Math.Cbrt(0.21190349581782522 * r + 0.6806995506452344 * g + 0.10739695353694055 * b);
        var s = Math.Cbrt(0.08830245919005643 * r + 0.2817188391361215 * g + 0.6299787016738221 * b);
        return (
            0.210454268309314 * l + 0.7936177747023054 * m - 0.0040720430116193 * s,
            1.9779985324311684 * l - 2.42859224204858 * m + 0.450593709617411 * s,
            0.0259040424655478 * l + 0.7827717124575296 * m - 0.8086757549230774 * s);
    }
}
