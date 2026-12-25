// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>A color in a painting of a glyph: one of its own, or the one of the text.</summary>
public readonly struct GlyphColor
{
    private readonly Color _color;

    /// <summary>Creates a color that is the same for every text.</summary>
    /// <param name="color">The color.</param>
    public GlyphColor(Color color) => _color = color;

    private GlyphColor(float alpha)
    {
        _color = Colors.Black.WithAlpha(alpha);
        IsTextColor = true;
    }

    /// <summary>Creates the color of the text.</summary>
    /// <param name="alpha">What to multiply its alpha with, from 0 to 1.</param>
    public static GlyphColor FromText(float alpha) => new(alpha);

    /// <summary>
    /// Gets whether this is the color of the text. It is always one color: if a gradient paints the text, the one of its first stop, and if an
    /// image paints it, black. Then, its alpha is the opacity of the paint.
    /// </summary>
    public bool IsTextColor { get; }

    /// <summary>Gets the alpha. If <see cref="IsTextColor"/>, multiply the one of the text with it.</summary>
    public float Alpha => _color.A;

    /// <summary>Returns the color to draw.</summary>
    /// <param name="textColor">The color of the text.</param>
    public Color Resolve(Color textColor) => IsTextColor ? textColor.WithAlpha(textColor.A * Alpha) : _color;
}
