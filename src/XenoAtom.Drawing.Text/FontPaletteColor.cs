// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;

namespace XenoAtom.Drawing.Text;

/// <summary>A color that takes the place of one of a <see cref="FontPalette"/>, for <see cref="FontOptions.PaletteColors"/>.</summary>
[DebuggerDisplay("{ToString(),nq}")]
public readonly record struct FontPaletteColor
{
    /// <summary>Creates a color for a palette.</summary>
    /// <param name="index">The place in <see cref="FontPalette.Colors"/>, from 0. A place that the palette does not have is ignored.</param>
    /// <param name="color">The color.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative.</exception>
    public FontPaletteColor(int index, Color color)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        Index = index;
        Color = color;
    }

    /// <summary>Gets the place in <see cref="FontPalette.Colors"/>.</summary>
    public int Index { get; }

    /// <summary>Gets the color.</summary>
    public Color Color { get; }

    /// <summary>Returns the place and the color.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Index}: {Color}");
}
