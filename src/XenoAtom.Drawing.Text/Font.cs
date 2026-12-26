// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using XenoAtom.Drawing.Text.Shaping;

namespace XenoAtom.Drawing.Text;

/// <summary>A <see cref="FontFace"/> with a size and <see cref="FontOptions"/>: all that text needs to be written with it.</summary>
/// <remarks>
/// A font does not change, and several threads can use it. Two fonts with the same values are equal.
/// </remarks>
[DebuggerDisplay("{ToString(),nq}")]
public sealed class Font : IEquatable<Font>
{
    private readonly FontOptions _options;

    /// <summary>Creates a font.</summary>
    /// <param name="face">The face.</param>
    /// <param name="size">
    /// The size, usually in logical pixels: the length of <see cref="FontFace.UnitsPerEm"/>. With 0, nothing is drawn and the letters have no width. What a
    /// text adds between them stays, such as <see cref="TextStyle.LetterSpacing"/>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative or not finite.</exception>
    public Font(FontFace face, double size)
        : this(face, size, default)
    {
    }

    /// <summary>Creates a font with places on the axes of a variable face, with features or with a palette.</summary>
    /// <param name="face">The face.</param>
    /// <param name="size">
    /// The size, usually in logical pixels: the length of <see cref="FontFace.UnitsPerEm"/>. With 0, nothing is drawn and the letters have no width. What a
    /// text adds between them stays, such as <see cref="TextStyle.LetterSpacing"/>.
    /// </param>
    /// <param name="options">What the font chooses from its face.</param>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="size"/> is negative or not finite, or the face does not have the palette of <paramref name="options"/>.
    /// </exception>
    public Font(FontFace face, double size, in FontOptions options)
    {
        ArgumentNullException.ThrowIfNull(face);
        ThrowIfNotASize(size);
        ThrowIfNotAPalette(face, options.Palette, nameof(options));

        Face = face;
        Size = Math.Abs(size); // Not -0.0
        _options = options;
        Instance = face.GetInstance(options.Variations, size, options.Palette);
    }

    /// <summary>Gets the face.</summary>
    public FontFace Face { get; }

    /// <summary>Gets the size.</summary>
    public double Size { get; }

    /// <summary>Gets what the font chooses from its face.</summary>
    public FontOptions Options => _options;

    /// <summary>Gets the measures for a line of text, in the unit of <see cref="Size"/>.</summary>
    public FontMetrics Metrics => Instance.UnitMetrics.Scale(Size);

    /// <summary>
    /// Gets the weight, the slant and the width that the glyphs have. In a variable font they come from the places on the axes, so they can be others
    /// than those of the <see cref="Face"/>.
    /// </summary>
    public FontStyle Style => Instance.Style;

    /// <summary>
    /// Gets where the glyphs come from, for a <see cref="GlyphRun"/> of glyphs that something else than this library chose. Fonts that differ only in their
    /// size or their features have the same one.
    /// </summary>
    public GlyphSource GlyphSource => Instance;

    /// <summary>Gets the face at the places of its axes.</summary>
    internal FontInstance Instance { get; }

    /// <summary>Gets the features. Nobody changes the array.</summary>
    internal FontFeature[] FeatureArray => _options.FeatureArray;

    /// <summary>Returns this font with another size.</summary>
    /// <param name="size">The size, usually in logical pixels.</param>
    /// <returns>A font with the same face and options.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative or not finite.</exception>
    public Font WithSize(double size) => size.Equals(Size) ? this : new Font(Face, size, _options);

    /// <summary>Returns this font with another palette, for the glyphs that have colors.</summary>
    /// <param name="palette">The number of the palette in <see cref="FontFace.Palettes"/>, from 0. A face without palettes takes 0 too.</param>
    /// <returns>A font with the same face, size and other options.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The face does not have the palette.</exception>
    public Font WithPalette(int palette)
    {
        ThrowIfNotAPalette(Face, palette, nameof(palette));
        return palette == _options.Palette ? this : new Font(Face, Size, _options with { Palette = palette });
    }

    /// <summary>Returns this font with these features before its own ones, which win.</summary>
    internal Font WithFeaturesBefore(ReadOnlySpan<FontFeature> features)
        => new(Face, Size, _options with { Features = [.. features, .. _options.Features] });

    /// <inheritdoc />
    public bool Equals([NotNullWhen(true)] Font? other) =>
        ReferenceEquals(this, other)
        || other is not null
        && Instance == other.Instance
        && Size.Equals(other.Size)
        && _options.Equals(other._options);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => Equals(obj as Font);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Instance, Size, _options);

    /// <summary>Compares two fonts.</summary>
    public static bool operator ==(Font? left, Font? right) => left is null ? right is null : left.Equals(right);

    /// <summary>Compares two fonts.</summary>
    public static bool operator !=(Font? left, Font? right) => !(left == right);

    /// <summary>Returns a text such as <c>Noto Sans Regular, 14, wght=650, tnum=1</c>.</summary>
    public override string ToString()
    {
        var options = _options.ToString();
        return string.Create(CultureInfo.InvariantCulture, $"{Face.FullName}, {Size}{(options.Length > 0 ? ", " : "")}{options}");
    }

    internal static void ThrowIfNotASize(double size)
    {
        if (!(size >= 0 && double.IsFinite(size)))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size of a font must be finite and not negative.");
        }
    }

    private static void ThrowIfNotAPalette(FontFace face, int palette, string name)
    {
        if (palette < 0 || palette >= Math.Max(1, face.Palettes.Length))
        {
            throw new ArgumentOutOfRangeException(name, palette, $"The face has only this number of palettes: {face.Palettes.Length}.");
        }
    }
}
