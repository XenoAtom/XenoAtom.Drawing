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
    private const double DefaultObliqueDegrees = 14; // As in CSS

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
    /// <param name="slant">Whether the letters lean. <see cref="FontSlant.Oblique"/> stands for 14 degrees. For another angle, call <see cref="CreateOblique(FontWeight, double)"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="weight"/> is not from 1 to 1000, or <paramref name="slant"/> is not a value of its type.</exception>
    public FontStyle(FontWeight weight, FontSlant slant)
        : this(weight, slant, DefaultWidth)
    {
    }

    /// <summary>Creates a style.</summary>
    /// <param name="weight">The weight, from 1 to 1000.</param>
    /// <param name="slant">Whether the letters lean. <see cref="FontSlant.Oblique"/> stands for 14 degrees. For another angle, call <see cref="CreateOblique(FontWeight, double, double)"/>.</param>
    /// <param name="widthPercent">The width of the letters in percent of the normal one: 75 is condensed, 125 is expanded.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="weight"/> is not from 1 to 1000, <paramref name="slant"/> is not a value of its type, or <paramref name="widthPercent"/> is
    /// not a finite number above 0.
    /// </exception>
    public FontStyle(FontWeight weight, FontSlant slant, double widthPercent)
        : this(weight, slant, widthPercent, slant == FontSlant.Oblique ? DefaultObliqueDegrees : 0)
    {
    }

    private FontStyle(FontWeight weight, FontSlant slant, double widthPercent, double obliqueDegrees)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan((int)weight, 1, nameof(weight));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)weight, 1000, nameof(weight));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)slant, (uint)FontSlant.Oblique, nameof(slant));
        if (!(widthPercent > 0 && double.IsFinite(widthPercent)))
        {
            throw new ArgumentOutOfRangeException(nameof(widthPercent), widthPercent, "The width must be a finite number above 0.");
        }

        _weight = (int)weight - DefaultWeight;
        Slant = slant;
        _width = widthPercent == DefaultWidth ? 0 : widthPercent;
        ObliqueDegrees = obliqueDegrees;
    }

    /// <summary>Creates a style of normal width whose letters lean by an angle.</summary>
    /// <param name="weight">The weight, from 1 to 1000.</param>
    /// <param name="degrees">The angle in degrees, from -90 to 90. Above 0, the letters lean to the right, as nearly all do.</param>
    /// <returns>A style with <see cref="FontSlant.Oblique"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="weight"/> is not from 1 to 1000, or <paramref name="degrees"/> is not from -90 to 90.
    /// </exception>
    public static FontStyle CreateOblique(FontWeight weight, double degrees) => CreateOblique(weight, degrees, DefaultWidth);

    /// <summary>Creates a style whose letters lean by an angle.</summary>
    /// <param name="weight">The weight, from 1 to 1000.</param>
    /// <param name="degrees">The angle in degrees, from -90 to 90. Above 0, the letters lean to the right, as nearly all do.</param>
    /// <param name="widthPercent">The width of the letters in percent of the normal one: 75 is condensed, 125 is expanded.</param>
    /// <returns>A style with <see cref="FontSlant.Oblique"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="weight"/> is not from 1 to 1000, <paramref name="degrees"/> is not from -90 to 90, or <paramref name="widthPercent"/> is not a
    /// finite number above 0.
    /// </exception>
    public static FontStyle CreateOblique(FontWeight weight, double degrees, double widthPercent)
    {
        if (!(degrees is >= -90 and <= 90))
        {
            throw new ArgumentOutOfRangeException(nameof(degrees), degrees, "The angle must be from -90 to 90 degrees.");
        }
        return new(weight, FontSlant.Oblique, widthPercent, degrees);
    }

    /// <summary>Gets the weight, from 1 to 1000.</summary>
    public FontWeight Weight => (FontWeight)(_weight + DefaultWeight);

    /// <summary>Gets whether the letters lean.</summary>
    public FontSlant Slant { get; }

    /// <summary>
    /// Gets the angle of <see cref="FontSlant.Oblique"/> letters in degrees, from -90 to 90. Above 0, they lean to the right, as nearly all do. It
    /// is 14 if nobody chose it, and 0 for the other values of <see cref="Slant"/>.
    /// </summary>
    /// <remarks>This is the angle of <c>font-style</c> in CSS. The axis <c>slnt</c> of a variable font has the opposite sign.</remarks>
    public double ObliqueDegrees { get; }

    /// <summary>Gets the width of the letters in percent of the normal one.</summary>
    public double WidthPercent => _width == 0 ? DefaultWidth : _width;

    /// <inheritdoc />
    public bool Equals(FontStyle other) => _weight == other._weight && Slant == other.Slant && _width.Equals(other._width) && ObliqueDegrees.Equals(other.ObliqueDegrees);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is FontStyle other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(_weight, Slant, _width, ObliqueDegrees);

    /// <summary>Compares two styles.</summary>
    public static bool operator ==(FontStyle left, FontStyle right) => left.Equals(right);

    /// <summary>Compares two styles.</summary>
    public static bool operator !=(FontStyle left, FontStyle right) => !left.Equals(right);

    /// <summary>Returns a text such as <c>700 Italic 100%</c> or <c>400 Oblique 14° 100%</c>.</summary>
    public override string ToString() => Slant == FontSlant.Oblique
        ? string.Create(CultureInfo.InvariantCulture, $"{(int)Weight} {Slant} {ObliqueDegrees}° {WidthPercent}%")
        : string.Create(CultureInfo.InvariantCulture, $"{(int)Weight} {Slant} {WidthPercent}%");
}
