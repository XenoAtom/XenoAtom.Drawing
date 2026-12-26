// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing;

/// <summary>A color in a painting of a glyph: one of its own, or the one of the text.</summary>
public readonly struct GlyphColor : IEquatable<GlyphColor>
{
    private readonly Color _color;

    /// <summary>Creates a color that is the same for every text.</summary>
    /// <param name="color">The color.</param>
    public GlyphColor(Color color) => _color = color;

    private GlyphColor(double alpha)
    {
        _color = Colors.Black.WithAlpha(alpha);
        IsTextColor = true;
    }

    /// <summary>Creates the color of the text.</summary>
    /// <param name="alpha">What to multiply its alpha with, from 0 to 1.</param>
    public static GlyphColor FromText(double alpha) => new(alpha);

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

    /// <inheritdoc />
    public bool Equals(GlyphColor other) => IsTextColor == other.IsTextColor && _color.Equals(other._color);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is GlyphColor other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(IsTextColor, _color);

    /// <summary>Compares two colors.</summary>
    /// <param name="left">The first color.</param>
    /// <param name="right">The second color.</param>
    /// <returns><c>true</c> if they are the same color of their own, or the color of the text with the same alpha.</returns>
    public static bool operator ==(GlyphColor left, GlyphColor right) => left.Equals(right);

    /// <summary>Compares two colors.</summary>
    /// <param name="left">The first color.</param>
    /// <param name="right">The second color.</param>
    /// <returns><c>true</c> if they differ.</returns>
    public static bool operator !=(GlyphColor left, GlyphColor right) => !left.Equals(right);
}
