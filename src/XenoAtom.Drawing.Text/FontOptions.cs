// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Text;

/// <summary>What a <see cref="Font"/> chooses from its face: places on the axes, features and a palette. <c>default</c> takes the face as it is.</summary>
/// <remarks>Two values with the same meaning are equal: the order of the axes and of the features does not count.</remarks>
/// <example>
/// <code>
/// var font = new Font(face, 16, new FontOptions { Variations = [new("wght", 650)], Features = [new("tnum")] });
/// </code>
/// </example>
[DebuggerDisplay("{ToString(),nq}")]
public readonly struct FontOptions : IEquatable<FontOptions>
{
    private readonly FontVariation[]? _variations;
    private readonly FontFeature[]? _features;

    /// <summary>Gets the places on the axes of a variable face, in the order of their tags. If an axis is given twice, the last place counts.</summary>
    /// <remarks>
    /// An axis that is not here has its default value. Only the axis <c>opsz</c>, for forms that are made for a size, follows the size of the font
    /// then. An axis that the face does not have is ignored. The options keep a copy.
    /// </remarks>
    public ReadOnlySpan<FontVariation> Variations
    {
        get => _variations;
        init => _variations = Normalize(value, static variation => variation.Tag);
    }

    /// <summary>
    /// Gets the features to turn on or off, in the order of their tags. If a feature is given twice, the last value counts. The options keep a copy.
    /// </summary>
    public ReadOnlySpan<FontFeature> Features
    {
        get => _features;
        init => _features = Normalize(value, static feature => feature.Tag);
    }

    /// <summary>
    /// Gets the number of the palette in <see cref="FontFace.Palettes"/>, for the glyphs that have colors. It is 0 for a face without palettes.
    /// </summary>
    public int Palette { get; init; }

    /// <summary>Gets <see cref="Features"/>. Nobody changes the array.</summary>
    internal FontFeature[] FeatureArray => _features ?? [];

    /// <inheritdoc />
    public bool Equals(FontOptions other)
        => Palette == other.Palette && Variations.SequenceEqual(other.Variations) && Features.SequenceEqual(other.Features);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is FontOptions other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Palette);
        foreach (var variation in Variations)
        {
            hash.Add(variation);
        }
        foreach (var feature in Features)
        {
            hash.Add(feature);
        }
        return hash.ToHashCode();
    }

    /// <summary>Compares two values.</summary>
    public static bool operator ==(in FontOptions left, in FontOptions right) => left.Equals(right);

    /// <summary>Compares two values.</summary>
    public static bool operator !=(in FontOptions left, in FontOptions right) => !left.Equals(right);

    /// <summary>Returns a text such as <c>wght=650, tnum=1, palette 2</c>. It is empty for <c>default</c>.</summary>
    public override string ToString()
    {
        var parts = new UnsafeList<string>();
        foreach (var variation in Variations)
        {
            parts.Add(variation.ToString());
        }
        foreach (var feature in Features)
        {
            parts.Add(feature.ToString());
        }
        if (Palette != 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"palette {Palette}"));
        }
        return string.Join(", ", parts.AsSpan());
    }

    /// <summary>Sorts by the tag and keeps the last value of each one, so that two lists that mean the same are equal.</summary>
    private static T[]? Normalize<T>(ReadOnlySpan<T> values, Func<T, OpenTypeTag> getTag)
    {
        if (values.IsEmpty)
        {
            return null;
        }

        var sorted = new UnsafeList<T>(values.Length);
        foreach (var value in values)
        {
            var tag = getTag(value).Value;
            var place = sorted.Count;
            while (place > 0 && getTag(sorted[place - 1]).Value > tag)
            {
                place--;
            }

            if (place > 0 && getTag(sorted[place - 1]).Value == tag)
            {
                sorted[place - 1] = value;
            }
            else
            {
                sorted.Insert(place, value);
            }
        }
        return sorted.ToArray();
    }
}
