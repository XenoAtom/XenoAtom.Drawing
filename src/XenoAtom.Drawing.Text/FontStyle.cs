// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace XenoAtom.Drawing.Text;

/// <summary>The look of a font inside of its family: weight, slant and width. The default value is the regular font.</summary>
[DebuggerDisplay("{ToString(),nq}")]
public readonly struct FontStyle : IEquatable<FontStyle>
{
    private const int DefaultWeight = (int)FontWeight.Regular;
    private const double DefaultWidth = 100;

    // 0 stands for the regular font, so that the default value is that font.
    private readonly int _weight;
    private readonly double _width;

    /// <summary>Creates a style of normal width that is upright.</summary>
    /// <param name="weight">The weight, from 1 to 1000.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="weight"/> is not from 1 to 1000.</exception>
    public FontStyle(FontWeight weight)
        : this(weight, FontSlant.Upright, DefaultWidth)
    {
    }

    /// <summary>Creates a style of normal width.</summary>
    /// <param name="weight">The weight, from 1 to 1000.</param>
    /// <param name="slant">Whether the letters lean.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="weight"/> is not from 1 to 1000, or <paramref name="slant"/> is not a value of its type.</exception>
    public FontStyle(FontWeight weight, FontSlant slant)
        : this(weight, slant, DefaultWidth)
    {
    }

    /// <summary>Creates a style.</summary>
    /// <param name="weight">The weight, from 1 to 1000.</param>
    /// <param name="slant">Whether the letters lean.</param>
    /// <param name="width">The width of the letters in percent of the normal one: 75 is condensed, 125 is expanded.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="weight"/> is not from 1 to 1000, <paramref name="slant"/> is not a value of its type, or <paramref name="width"/> is
    /// not a finite number above 0.
    /// </exception>
    public FontStyle(FontWeight weight, FontSlant slant, double width)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan((int)weight, 1, nameof(weight));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)weight, 1000, nameof(weight));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)slant, (uint)FontSlant.Oblique, nameof(slant));
        if (!(width > 0 && double.IsFinite(width)))
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "The width must be a finite number above 0.");
        }

        _weight = (int)weight - DefaultWeight;
        Slant = slant;
        _width = width == DefaultWidth ? 0 : width;
    }

    /// <summary>Gets the weight, from 1 to 1000.</summary>
    public FontWeight Weight => (FontWeight)(_weight + DefaultWeight);

    /// <summary>Gets whether the letters lean.</summary>
    public FontSlant Slant { get; }

    /// <summary>Gets the width of the letters in percent of the normal one.</summary>
    public double Width => _width == 0 ? DefaultWidth : _width;

    /// <inheritdoc />
    public bool Equals(FontStyle other) => _weight == other._weight && Slant == other.Slant && _width.Equals(other._width);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is FontStyle other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(_weight, Slant, _width);

    /// <summary>Compares two styles.</summary>
    public static bool operator ==(FontStyle left, FontStyle right) => left.Equals(right);

    /// <summary>Compares two styles.</summary>
    public static bool operator !=(FontStyle left, FontStyle right) => !left.Equals(right);

    /// <summary>Returns a text such as <c>700 Italic 100%</c>.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{(int)Weight} {Slant} {Width}%");
}
