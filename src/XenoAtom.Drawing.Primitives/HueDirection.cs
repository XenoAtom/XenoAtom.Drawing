// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>
/// The way around the circle from one hue to another. It only counts in a space with a hue: <see cref="ColorSpace.Oklch"/>, <see cref="ColorSpace.Lch"/>,
/// <see cref="ColorSpace.Hsl"/> and <see cref="ColorSpace.Hwb"/>. The names are the ones of CSS.
/// </summary>
/// <remarks>
/// If a color comes from another space, two hues that differ by less than 0.001 degrees are equal. So an error of rounding never adds a whole turn or removes it.
/// </remarks>
public enum HueDirection
{
    /// <summary>The shorter of both ways. If both have the same length, the one that needs no jump from 360 to 0.</summary>
    Shorter = 0,

    /// <summary>The longer of both ways. For two equal hues, it is the whole circle, and the hue grows.</summary>
    Longer = 1,

    /// <summary>The hue always grows: from red over yellow, green and blue to magenta.</summary>
    Increasing = 2,

    /// <summary>The hue always gets smaller: from red over magenta, blue and green to yellow.</summary>
    Decreasing = 3,
}
