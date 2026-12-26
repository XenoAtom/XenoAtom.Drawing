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
/// <item><term><see cref="EncodedSrgb"/></term><description>Red, green and blue, from 0 to 1: <see cref="Color.FromSrgbF32(float, float, float)"/></description></item>
/// <item>
/// <term><see cref="Oklab"/></term>
/// <description>Lightness, from 0 to 1, then a and b, from about -0.4 to 0.4: <see cref="Color.FromOklab(double, double, double)"/></description>
/// </item>
/// </list>
/// </remarks>
public enum ColorSpace
{
    /// <summary>Linear light: the mix of two lights, and what blending does. The dark colors take little of the way.</summary>
    Linear = 0,

    /// <summary>The encoded values of sRGB: what CSS does with <c>#rrggbb</c> colors. The middle of two strong colors can be dull.</summary>
    EncodedSrgb = 1,

    /// <summary>Oklab: made so that equal steps look equal.</summary>
    Oklab = 2,
}
