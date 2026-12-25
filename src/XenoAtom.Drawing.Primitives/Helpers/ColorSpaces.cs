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
        return (
            1.2249401762805598 * r - 0.22494017628055996 * g,
            -0.04205695470968816 * r + 1.042056954709688 * g,
            -0.019637554590334432 * r - 0.07863604555063189 * g + 1.0982736001409663 * b);
    }

    public static (double R, double G, double B) FromRec2020(double r, double g, double b)
    {
        // The curve of the reference display, BT.1886, and not the one of the camera.
        (r, g, b) = (Decode(r), Decode(g), Decode(b));
        return (
            1.6604910021084345 * r - 0.5876411387885495 * g - 0.07284986331988488 * b,
            -0.12455047452159074 * r + 1.1328998971259603 * g - 0.008349422604369477 * b,
            -0.018150763354905303 * r - 0.10057889800800739 * g + 1.1187296613629127 * b);

        static double Decode(double value) => Math.CopySign(Math.Pow(Math.Abs(value), 2.4), value);
    }

    public static (double R, double G, double B) FromHsl(double hue, double saturation, double lightness)
    {
        // Beside a huge hue, the offsets of the channels would be lost.
        hue %= 360;
        var amplitude = saturation * Math.Min(lightness, 1 - lightness);
        return FromSrgb(Channel(0), Channel(8), Channel(4));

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
