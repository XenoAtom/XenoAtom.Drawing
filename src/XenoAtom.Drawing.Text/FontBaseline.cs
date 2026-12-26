// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>A line on which the letters of a script stand, or from which they hang.</summary>
/// <seealso cref="Font.GetBaseline"/>
public enum FontBaseline
{
    /// <summary>The one on which Latin, Greek and Cyrillic letters stand. The positions of all glyphs start from it.</summary>
    Alphabetic,

    /// <summary>The line at the top of Devanagari and similar scripts, from which their letters hang.</summary>
    Hanging,

    /// <summary>The middle of mathematical signs, such as the minus.</summary>
    Mathematical,

    /// <summary>The lower edge of the square of a Chinese character.</summary>
    IdeographicBottom,

    /// <summary>The middle between <see cref="IdeographicBottom"/> and <see cref="IdeographicTop"/>. CSS calls it <c>central</c>.</summary>
    IdeographicCenter,

    /// <summary>The upper edge of the square of a Chinese character.</summary>
    IdeographicTop,

    /// <summary>The lower edge of what most Chinese characters draw in their square.</summary>
    IdeographicInkBottom,

    /// <summary>The upper edge of what most Chinese characters draw in their square.</summary>
    IdeographicInkTop,
}
