// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using XenoAtom.Collections;
using XenoAtom.Drawing.Text.Shaping;

namespace XenoAtom.Drawing.Text;

/// <summary>A <see cref="FontFace"/> with a size, places on its axes, features and a palette: all that text needs to be written with it.</summary>
/// <remarks>
/// A font does not change, and several threads can use it. Two fonts with the same values are equal.
/// </remarks>
[DebuggerDisplay("{ToString(),nq}")]
public sealed class Font : IEquatable<Font>
{
    private readonly FontVariation[] _variations;
    private readonly FontFeature[] _features;

    /// <summary>Creates a font.</summary>
    /// <param name="face">The face.</param>
    /// <param name="size">The size, usually in logical pixels: the length of <see cref="FontFace.UnitsPerEm"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a finite number above 0.</exception>
    public Font(FontFace face, double size)
        : this(face, size, [], [])
    {
    }

    /// <summary>Creates a font with places on the axes of a variable face, and with features.</summary>
    /// <param name="face">The face.</param>
    /// <param name="size">The size, usually in logical pixels: the length of <see cref="FontFace.UnitsPerEm"/>.</param>
    /// <param name="variations">
    /// The places on the axes. An axis that is not here has its default value. Only the axis <c>opsz</c>, for forms that are made for a size,
    /// follows <paramref name="size"/> then. An axis that the face does not have is ignored.
    /// </param>
    /// <param name="features">The features to turn on or off.</param>
    /// <remarks>When an axis or a feature is there twice, the last one counts.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a finite number above 0.</exception>
    public Font(FontFace face, double size, ReadOnlySpan<FontVariation> variations, ReadOnlySpan<FontFeature> features)
        : this(face, size, Normalize(variations, static variation => variation.Tag), Normalize(features, static feature => feature.Tag), 0)
    {
    }

    private Font(FontFace face, double size, FontVariation[] variations, FontFeature[] features, int palette)
    {
        ArgumentNullException.ThrowIfNull(face);
        ThrowIfNotASize(size);

        Face = face;
        Size = size;
        _variations = variations;
        _features = features;
        Instance = face.GetInstance(variations, size, palette);
    }

    /// <summary>Gets the face.</summary>
    public FontFace Face { get; }

    /// <summary>Gets the size.</summary>
    public double Size { get; }

    /// <summary>Gets the places on the axes that were chosen, in the order of their tags.</summary>
    public ReadOnlySpan<FontVariation> Variations => _variations;

    /// <summary>Gets the features that were turned on or off, in the order of their tags.</summary>
    public ReadOnlySpan<FontFeature> Features => _features;

    /// <summary>Gets the number of the palette in <see cref="FontFace.Palettes"/>. It is 0 for a font without palettes.</summary>
    public int Palette => Instance.Key.Palette;

    /// <summary>Gets the measures for a line of text, in the unit of <see cref="Size"/>.</summary>
    public FontMetrics Metrics => Instance.UnitMetrics.Scale(Size);

    /// <summary>
    /// Gets the weight, the slant and the width that the glyphs have. In a variable font they come from the places on the axes, so they can be others
    /// than those of the <see cref="Face"/>.
    /// </summary>
    public FontStyle Style => Instance.ReadStyle();

    /// <summary>Gets the face at the places of its axes.</summary>
    internal FontInstance Instance { get; }

    /// <summary>Gets <see cref="Features"/>. Nobody changes the array.</summary>
    internal FontFeature[] FeatureArray => _features;

    /// <summary>Returns this font with another size.</summary>
    /// <param name="size">The size, usually in logical pixels.</param>
    /// <returns>A font with the same face, places on the axes, features and palette.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not a finite number above 0.</exception>
    public Font WithSize(double size) => size.Equals(Size) ? this : new Font(Face, size, _variations, _features, Palette);

    /// <summary>Returns this font with another palette, for the glyphs that have colors.</summary>
    /// <param name="palette">The number of the palette in <see cref="FontFace.Palettes"/>, from 0. A face without palettes takes 0 too.</param>
    /// <returns>A font with the same face, size, places on the axes and features.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The face does not have the palette.</exception>
    public Font WithPalette(int palette)
    {
        if (palette < 0 || palette >= Math.Max(1, Face.Palettes.Length))
        {
            throw new ArgumentOutOfRangeException(nameof(palette), palette, $"The face has only this number of palettes: {Face.Palettes.Length}.");
        }
        return palette == Palette ? this : new Font(Face, Size, _variations, _features, palette);
    }

    /// <summary>Returns this font with these features before its own ones, which win.</summary>
    internal Font WithFeaturesBefore(ReadOnlySpan<FontFeature> features)
        => new(Face, Size, _variations, Normalize<FontFeature>([.. features, .. _features], static feature => feature.Tag), Palette);

    /// <inheritdoc />
    public bool Equals([NotNullWhen(true)] Font? other) =>
        ReferenceEquals(this, other)
        || other is not null
        && Instance == other.Instance
        && Size.Equals(other.Size)
        && _variations.AsSpan().SequenceEqual(other._variations)
        && _features.AsSpan().SequenceEqual(other._features);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => Equals(obj as Font);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Instance);
        hash.Add(Size);
        foreach (var feature in _features)
        {
            hash.Add(feature);
        }
        return hash.ToHashCode();
    }

    /// <summary>Compares two fonts.</summary>
    public static bool operator ==(Font? left, Font? right) => left is null ? right is null : left.Equals(right);

    /// <summary>Compares two fonts.</summary>
    public static bool operator !=(Font? left, Font? right) => !(left == right);

    /// <summary>Returns a text such as <c>Noto Sans Regular, 14, wght=650, tnum=1</c>.</summary>
    public override string ToString()
    {
        var text = string.Create(CultureInfo.InvariantCulture, $"{Face.FullName}, {Size}");
        foreach (var variation in _variations)
        {
            text += $", {variation}";
        }
        foreach (var feature in _features)
        {
            text += $", {feature}";
        }
        if (Palette != 0)
        {
            text += string.Create(CultureInfo.InvariantCulture, $", palette {Palette}");
        }
        return text;
    }

    internal static void ThrowIfNotASize(double size)
    {
        if (!(size > 0 && double.IsFinite(size)))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size of a font must be a finite number above 0.");
        }
    }

    /// <summary>Sorts by the tag and keeps the last value of each one, so that two lists that mean the same are equal.</summary>
    private static T[] Normalize<T>(ReadOnlySpan<T> values, Func<T, OpenTypeTag> getTag)
    {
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
