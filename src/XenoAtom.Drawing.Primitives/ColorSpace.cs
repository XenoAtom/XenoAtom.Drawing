// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What the three numbers of a color say. The way from one color to another is a straight line in one space, and a curve in the others.</summary>
/// <remarks>
/// These are the numbers with their usual ranges. The methods of <see cref="Color"/> take the same ones. A color of a wider gamut has numbers outside of them.
/// <list type="table">
/// <listheader><term>Space</term><description>First, second and third number</description></listheader>
/// <item><term><see cref="Linear"/></term><description>Red, green and blue, from 0 to 1: <see cref="Color.FromLinear(double, double, double)"/></description></item>
/// <item><term><see cref="EncodedSrgb"/></term><description>Red, green and blue, from 0 to 1: <see cref="Color.FromEncodedSrgb(double, double, double)"/></description></item>
/// <item>
/// <term><see cref="Oklab"/></term>
/// <description>Lightness, from 0 to 1, then a and b, from about -0.4 to 0.4: <see cref="Color.FromOklab(double, double, double)"/></description>
/// </item>
/// <item>
/// <term><see cref="Oklch"/></term>
/// <description>Lightness, from 0 to 1, chroma, from 0 to about 0.4, and hue in degrees: <see cref="Color.FromOklch(double, double, double)"/></description>
/// </item>
/// <item><term><see cref="Lab"/></term><description>Lightness, from 0 to 100, then a and b, from about -125 to 125</description></item>
/// <item><term><see cref="Lch"/></term><description>Lightness, from 0 to 100, chroma, from 0 to about 150, and hue in degrees</description></item>
/// <item>
/// <term><see cref="Hsl"/></term>
/// <description>Hue in degrees, saturation and lightness, both from 0 to 1: <see cref="Color.FromHsl(double, double, double)"/></description>
/// </item>
/// <item><term><see cref="Hwb"/></term><description>Hue in degrees, the shares of white and of black, both from 0 to 1</description></item>
/// <item>
/// <term><see cref="DisplayP3"/></term>
/// <description>Red, green and blue, from 0 to 1: <see cref="Color.FromDisplayP3(double, double, double)"/></description>
/// </item>
/// <item><term><see cref="A98Rgb"/>, <see cref="ProPhotoRgb"/></term><description>Red, green and blue, from 0 to 1</description></item>
/// <item>
/// <term><see cref="Rec2020"/></term>
/// <description>Red, green and blue, from 0 to 1: <see cref="Color.FromRec2020(double, double, double)"/></description>
/// </item>
/// </list>
/// Where CSS writes a percentage of a saturation, a lightness, white or black, this is the number divided by 100, except for the lightness of
/// <see cref="Lab"/> and <see cref="Lch"/>. <see cref="ColorComponents"/> has a color with the numbers of any of these spaces.
/// </remarks>
public enum ColorSpace
{
    /// <summary>Linear light: the mix of two lights, and what blending does. The dark colors take little of the way.</summary>
    Linear = 0,

    /// <summary>The encoded values of sRGB: what CSS does with <c>#rrggbb</c> colors. The middle of two strong colors can be dull.</summary>
    EncodedSrgb = 1,

    /// <summary>Oklab: made so that equal steps look equal.</summary>
    Oklab = 2,

    /// <summary>Oklab with a hue: the way goes around the circle of colors, and stays as strong as both ends.</summary>
    Oklch = 3,

    /// <summary>CIE Lab, with the white of D50, as CSS and programs for print have it.</summary>
    Lab = 4,

    /// <summary>CIE Lab with a hue.</summary>
    Lch = 5,

    /// <summary>Hue, saturation and lightness of the encoded values of sRGB.</summary>
    Hsl = 6,

    /// <summary>A hue of sRGB, mixed with white and with black.</summary>
    Hwb = 7,

    /// <summary>The encoded values of Display P3, the gamut of many screens.</summary>
    DisplayP3 = 8,

    /// <summary>The encoded values of A98 RGB, which is compatible with Adobe RGB (1998).</summary>
    A98Rgb = 9,

    /// <summary>The encoded values of ProPhoto RGB, a very wide gamut for photos. Some of its colors do not exist.</summary>
    ProPhotoRgb = 10,

    /// <summary>The encoded values of Rec. 2020, the gamut of television with a high dynamic range.</summary>
    Rec2020 = 11,
}
