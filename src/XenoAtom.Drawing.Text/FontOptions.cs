// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Text;

/// <summary>
/// What a <see cref="Font"/> chooses from its face, such as places on the axes, features and a palette, and what it changes. <c>default</c> takes the face
/// as it is.
/// </summary>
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
    private readonly FontPaletteColor[]? _paletteColors;

    // What few fonts have, or null if none of it is set. So the options of the others stay small.
    private readonly Changes? _changes;

    /// <summary>Gets the places on the axes of a variable face, in the order of their tags. If an axis is given twice, the last place counts.</summary>
    /// <remarks>
    /// An axis that is not here has its default value. Only the axis <c>opsz</c>, for forms that are made for a size, follows the size of the font
    /// then. An axis that the face does not have is ignored. The options keep a copy.
    /// </remarks>
    public ReadOnlySpan<FontVariation> Variations
    {
        get => _variations;
        init => _variations = Normalize(value, static variation => variation.Tag.Value);
    }

    /// <summary>
    /// Gets the features to turn on or off, in the order of their tags. If a feature is given twice, the last value counts. The options keep a copy.
    /// </summary>
    public ReadOnlySpan<FontFeature> Features
    {
        get => _features;
        init => _features = Normalize(value, static feature => feature.Tag.Value);
    }

    /// <summary>
    /// Gets the number of the palette in <see cref="FontFace.Palettes"/>, for the glyphs that have colors. It is 0 for a face without palettes.
    /// </summary>
    public int Palette { get; init; }

    /// <summary>
    /// Gets the colors that take the place of those of the <see cref="Palette"/>, in the order of their places. If a place is given twice, the last color
    /// counts, and a place that the palette does not have is ignored. The options keep a copy.
    /// </summary>
    /// <remarks>Fonts with other colors have other <see cref="Font.GlyphSource"/>s, so a renderer makes the images of their glyphs again.</remarks>
    public ReadOnlySpan<FontPaletteColor> PaletteColors
    {
        get => _paletteColors;
        init => _paletteColors = Normalize(value, static color => (uint)color.Index);
    }

    /// <summary>
    /// Gets how much thicker the strokes become, as a part of the size: for a bold text whose family has no bold font. <see cref="FontStyleRange.GetSynthesis"/>
    /// says when a browser does this, and with which value.
    /// </summary>
    /// <remarks>
    /// The advances stay the same, as in CSS, so the letters come closer to each other. Letters grow up from the baseline and to both sides. Glyphs with colors
    /// of their own stay as they are. A bold font is always better.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not between 0 and 1.</exception>
    public double SyntheticBoldEm
    {
        get => _changes?.Bold ?? 0;
        init
        {
            ThrowIfNotBetween(value, 0, 1);
            _changes = Changes.Create((_changes ?? Changes.None) with { Bold = Math.Abs(value) }); // Not -0.0
        }
    }

    /// <summary>
    /// Gets the angle by which the letters are slanted, in degrees, to the right if it is above 0: for a text in italics whose family has only upright fonts.
    /// <see cref="FontStyleRange.GetSynthesis"/> says when a browser does this, and with which angle.
    /// </summary>
    /// <remarks>
    /// The advances stay the same. An angle beyond 80 degrees counts as 80. For an upright text in a vertical line, do not set this: CSS slants it up and down,
    /// which a matrix for the whole line does.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not between -90 and 90.</exception>
    public double SyntheticSlantDegrees
    {
        get => _changes?.Slant ?? 0;
        init
        {
            ThrowIfNotBetween(value, -90, 90);
            _changes = Changes.Create((_changes ?? Changes.None) with { Slant = value });
        }
    }

    /// <summary>
    /// Gets what <see cref="FontMetrics.Ascent"/> is instead of the number of the font, as a part of the size, or <see langword="null"/>. A page uses this for a
    /// font that stands in for another one, so that the lines stay where they are when the other one is there.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not finite.</exception>
    public double? AscentOverrideEm
    {
        get => _changes?.Ascent;
        init => _changes = Changes.Create((_changes ?? Changes.None) with { Ascent = CheckMetric(value) });
    }

    /// <summary>Gets what <see cref="FontMetrics.Descent"/> is instead of the number of the font, as a part of the size, or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not finite.</exception>
    public double? DescentOverrideEm
    {
        get => _changes?.Descent;
        init => _changes = Changes.Create((_changes ?? Changes.None) with { Descent = CheckMetric(value) });
    }

    /// <summary>Gets what <see cref="FontMetrics.LineGap"/> is instead of the number of the font, as a part of the size, or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not finite.</exception>
    public double? LineGapOverrideEm
    {
        get => _changes?.LineGap;
        init => _changes = Changes.Create((_changes ?? Changes.None) with { LineGap = CheckMetric(value) });
    }

    /// <summary>Gets <see cref="Features"/>. Nobody changes the array.</summary>
    internal FontFeature[] FeatureArray => _features ?? [];

    /// <summary>Gets <see cref="PaletteColors"/>. Nobody changes the array.</summary>
    internal FontPaletteColor[] PaletteColorArray => _paletteColors ?? [];

    /// <summary>Gets the options for another face that helps out. What belongs to the first face is left out: its axes, its palette and its metrics.</summary>
    /// <param name="face">The other face.</param>
    /// <param name="style">The style that the text should have.</param>
    internal FontOptions ForOtherFace(FontFace face, FontStyle style)
    {
        var options = new FontOptions { Variations = face.GetVariations(style), Features = Features };
        if (SyntheticBoldEm != 0 || SyntheticSlantDegrees != 0)
        {
            // Only what the other face does not have by itself.
            var (boldEm, slantDegrees) = face.StyleRange.GetSynthesis(style);
            options = options with { SyntheticBoldEm = boldEm != 0 ? SyntheticBoldEm : 0, SyntheticSlantDegrees = slantDegrees != 0 ? SyntheticSlantDegrees : 0 };
        }
        return options;
    }

    /// <summary>Tests whether some metrics may not be those of the font.</summary>
    internal bool HasMetrics => _changes is not null;

    /// <summary>Changes the metrics of a font for a size of 1.</summary>
    internal FontMetrics Change(in FontMetrics metrics) => !HasMetrics ? metrics : metrics with
    {
        Ascent = AscentOverrideEm ?? metrics.Ascent, Descent = DescentOverrideEm ?? metrics.Descent, LineGap = LineGapOverrideEm ?? metrics.LineGap,
    };

    /// <inheritdoc />
    public bool Equals(FontOptions other)
        => Palette == other.Palette && Equals(_changes, other._changes) && Variations.SequenceEqual(other.Variations) && Features.SequenceEqual(other.Features)
            && PaletteColors.SequenceEqual(other.PaletteColors);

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
        foreach (var color in PaletteColors)
        {
            hash.Add(color);
        }
        hash.Add(_changes);
        return hash.ToHashCode();
    }

    /// <summary>Compares two values.</summary>
    public static bool operator ==(in FontOptions left, in FontOptions right) => left.Equals(right);

    /// <summary>Compares two values.</summary>
    public static bool operator !=(in FontOptions left, in FontOptions right) => !left.Equals(right);

    /// <summary>Returns a text such as <c>wght=650, tnum=1, palette 2, bold 0.04</c>. It is empty for <c>default</c>.</summary>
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
            Add("palette", Palette);
        }
        foreach (var color in PaletteColors)
        {
            parts.Add($"color {color}");
        }
        if (_changes is { } changes)
        {
            Add("bold", changes.Bold == 0 ? null : changes.Bold);
            Add("slant", changes.Slant == 0 ? null : changes.Slant);
            Add("ascent", changes.Ascent);
            Add("descent", changes.Descent);
            Add("line gap", changes.LineGap);
        }
        return string.Join(", ", parts.AsSpan());

        void Add(string name, double? value)
        {
            if (value is { } number)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{name} {number}"));
            }
        }
    }

    private static void ThrowIfNotBetween(double value, double minimum, double maximum)
    {
        if (!(value >= minimum && value <= maximum))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, string.Create(CultureInfo.InvariantCulture, $"The value must be between {minimum} and {maximum}."));
        }
    }

    private static double? CheckMetric(double? value)
    {
        if (value is { } number)
        {
            ThrowIfNotBetween(number, 0, double.MaxValue);
            return Math.Abs(number); // Not -0.0
        }
        return null;
    }

    /// <summary>Sorts by the tag or the place and keeps the last value of each one, so that two lists that mean the same are equal.</summary>
    private static T[]? Normalize<T>(ReadOnlySpan<T> values, Func<T, uint> getKey)
    {
        if (values.IsEmpty)
        {
            return null;
        }

        var sorted = new UnsafeList<T>(values.Length);
        foreach (var value in values)
        {
            var key = getKey(value);
            var place = sorted.Count;
            while (place > 0 && getKey(sorted[place - 1]) > key)
            {
                place--;
            }

            if (place > 0 && getKey(sorted[place - 1]) == key)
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

    /// <summary>What changes a font, and is not a choice from its face.</summary>
    private sealed record Changes(double Bold, double Slant, double? Ascent, double? Descent, double? LineGap)
    {
        public static readonly Changes None = new(0, 0, null, null, null);

        /// <summary>Gets <see langword="null"/> for no changes, so that options that mean the same are equal.</summary>
        public static Changes? Create(Changes changes) => changes == None ? null : changes;
    }
}
