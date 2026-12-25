// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing.Text;

/// <summary>A palette of a color font: other colors for the same glyphs.</summary>
/// <seealso cref="FontFace.Palettes"/>
/// <seealso cref="Font.WithPalette"/>
[DebuggerDisplay("{ToString(),nq}")]
public sealed class FontPalette
{
    internal FontPalette(string name, bool isForLightBackground, bool isForDarkBackground)
    {
        Name = name;
        IsForLightBackground = isForLightBackground;
        IsForDarkBackground = isForDarkBackground;
    }

    /// <summary>Gets the name for a user, in English if the font has it. It is empty when the font has none, which is usual.</summary>
    public string Name { get; }

    /// <summary>Gets whether the font says that the palette fits a light background. Many fonts say nothing.</summary>
    public bool IsForLightBackground { get; }

    /// <summary>Gets whether the font says that the palette fits a dark background. Many fonts say nothing.</summary>
    public bool IsForDarkBackground { get; }

    /// <summary>Returns <see cref="Name"/>.</summary>
    public override string ToString() => Name;
}
