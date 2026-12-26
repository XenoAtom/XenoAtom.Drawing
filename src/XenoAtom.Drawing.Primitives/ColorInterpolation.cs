// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>The space in which <see cref="Color.Lerp(Color, Color, double, ColorInterpolation)"/> goes from one color to another.</summary>
public enum ColorInterpolation
{
    /// <summary>Linear light: the mix of two lights, and what blending does. The dark colors take little of the way.</summary>
    Linear = 0,

    /// <summary>The encoded values of sRGB: what CSS does with <c>#rrggbb</c> colors. The middle of two strong colors can be dull.</summary>
    EncodedSrgb = 1,

    /// <summary>Oklab: made so that equal steps look equal.</summary>
    Oklab = 2,
}
