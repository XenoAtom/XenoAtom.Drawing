// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace XenoAtom.Drawing.Text;

/// <summary>A feature of an OpenType font, turned on or off: other digits, small capitals, ligatures.</summary>
/// <remarks>
/// Ligatures (<c>liga</c>), kerning (<c>kern</c>) and forms that depend on the letters around (<c>calt</c>) are on, until a value of 0 turns
/// them off. So is what a script needs, such as the forms of letters that join (<c>init</c>, <c>medi</c>, <c>fina</c>): without them, the text
/// is wrong.
/// </remarks>
[DebuggerDisplay("{ToString(),nq}")]
public readonly struct FontFeature : IEquatable<FontFeature>
{
    /// <summary>Turns a feature on.</summary>
    /// <param name="tag">The tag of the feature, such as <c>tnum</c> for digits of the same width.</param>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="tag"/> is not a tag of OpenType.</exception>
    public FontFeature(string tag)
        : this(tag, 1)
    {
    }

    /// <summary>Creates the value of a feature.</summary>
    /// <param name="tag">The tag of the feature, such as <c>liga</c>.</param>
    /// <param name="value">0 for off, 1 for on. A feature with a choice of forms, such as <c>salt</c>, takes the number of the form.</param>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="tag"/> is not a tag of OpenType.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative.</exception>
    public FontFeature(string tag, int value)
        : this(new OpenTypeTag(tag), value)
    {
    }

    /// <summary>Creates the value of a feature.</summary>
    /// <param name="tag">The tag of the feature, such as <c>liga</c>.</param>
    /// <param name="value">0 for off, 1 for on. A feature with a choice of forms, such as <c>salt</c>, takes the number of the form.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative.</exception>
    public FontFeature(OpenTypeTag tag, int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        Tag = tag;
        Value = value;
    }

    /// <summary>Gets the tag of the feature.</summary>
    public OpenTypeTag Tag { get; }

    /// <summary>Gets the value: 0 for off, 1 for on, or the number of a form.</summary>
    public int Value { get; }

    /// <inheritdoc />
    public bool Equals(FontFeature other) => Tag == other.Tag && Value == other.Value;

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is FontFeature other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Tag, Value);

    /// <summary>Compares two values.</summary>
    public static bool operator ==(FontFeature left, FontFeature right) => left.Equals(right);

    /// <summary>Compares two values.</summary>
    public static bool operator !=(FontFeature left, FontFeature right) => !left.Equals(right);

    /// <summary>Returns a text such as <c>liga=0</c>.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Tag}={Value}");
}
