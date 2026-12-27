// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace XenoAtom.Drawing.Text;

/// <summary>A place on an axis of a variable font, such as 650 on the axis <c>wght</c>.</summary>
/// <remarks>
/// The value is in the units of OpenType. For the axis <c>slnt</c>, it is in degrees with the opposite sign from CSS and
/// <see cref="FontStyle.ObliqueDegrees"/>: negative numbers lean to the right.
/// </remarks>
[DebuggerDisplay("{ToString(),nq}")]
public readonly struct FontVariation : IEquatable<FontVariation>
{
    /// <summary>Creates a place on an axis.</summary>
    /// <param name="tag">The tag of the axis, such as <c>wght</c>.</param>
    /// <param name="value">
    /// The place in the units of OpenType. A font moves it to the nearest one that its axis has. For <c>slnt</c>, it is in degrees with the opposite sign
    /// from CSS: negative numbers lean to the right.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="tag"/> is not a tag of OpenType.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite.</exception>
    public FontVariation(string tag, double value)
        : this(new OpenTypeTag(tag), value)
    {
    }

    /// <summary>Creates a place on an axis.</summary>
    /// <param name="tag">The tag of the axis, such as <c>wght</c>.</param>
    /// <param name="value">
    /// The place in the units of OpenType. A font moves it to the nearest one that its axis has. For <c>slnt</c>, it is in degrees with the opposite sign
    /// from CSS: negative numbers lean to the right.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is NaN or infinite.</exception>
    public FontVariation(OpenTypeTag tag, double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The place on an axis must be a finite number.");
        }

        Tag = tag;
        Value = value;
    }

    /// <summary>Gets the tag of the axis.</summary>
    public OpenTypeTag Tag { get; }

    /// <summary>Gets the place on the axis.</summary>
    public double Value { get; }

    /// <inheritdoc />
    public bool Equals(FontVariation other) => Tag == other.Tag && Value.Equals(other.Value);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is FontVariation other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Tag, Value);

    /// <summary>Compares two values.</summary>
    public static bool operator ==(FontVariation left, FontVariation right) => left.Equals(right);

    /// <summary>Compares two values.</summary>
    public static bool operator !=(FontVariation left, FontVariation right) => !left.Equals(right);

    /// <summary>Returns a text such as <c>wght=650</c>.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Tag}={Value}");
}
