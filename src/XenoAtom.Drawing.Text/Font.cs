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
        Instance = face.GetInstance(options, size);
    }

    /// <summary>Gets the face.</summary>
    public FontFace Face { get; }

    /// <summary>Gets the size.</summary>
    public double Size { get; }

    /// <summary>Gets what the font chooses from its face.</summary>
    public FontOptions Options => _options;

    /// <summary>Gets the measures for a line of text, in the unit of <see cref="Size"/>. The <see cref="Options"/> can change some of them.</summary>
    public FontMetrics Metrics => _options.Change(Instance.UnitMetrics).Scale(Size);

    /// <summary>Gets those of the <see cref="Metrics"/> that a layout needs for each piece of a line. It would scale the others for nothing.</summary>
    internal (double Ascent, double Descent, double LineGap) LineMetrics
    {
        get
        {
            ref readonly var metrics = ref Instance.UnitMetrics;
            return _options.HasMetrics
                ? ((_options.AscentOverrideEm ?? metrics.Ascent) * Size, (_options.DescentOverrideEm ?? metrics.Descent) * Size, (_options.LineGapOverrideEm ?? metrics.LineGap) * Size)
                : (metrics.Ascent * Size, metrics.Descent * Size, metrics.LineGap * Size);
        }
    }

    /// <summary>Gets the measures for a line of text that goes down, in the unit of <see cref="Size"/>.</summary>
    public FontVerticalMetrics VerticalMetrics => Instance.VerticalMetrics.Scale(Size);

    /// <summary>
    /// Gets the weight, the slant and the width that the glyphs have. In a variable font they come from the places on the axes, so they can be others
    /// than those of the <see cref="Face"/>. A font with <see cref="FontOptions.SyntheticBoldEm"/> is bold, and one with
    /// <see cref="FontOptions.SyntheticSlantDegrees"/> is oblique.
    /// </summary>
    public FontStyle Style => Instance.Style;

    /// <summary>
    /// Gets where the glyphs come from, for a <see cref="GlyphRun"/> of glyphs that something else than this library chose. Fonts that differ only in their
    /// size or their features have the same one.
    /// </summary>
    public GlyphSource GlyphSource => Instance;

    /// <summary>Finds a font that gives the same glyph source as a recorded run.</summary>
    /// <param name="source">The source, such as <see cref="GlyphRun.Source"/>.</param>
    /// <param name="font">A font with the same face and glyphs, or <see langword="null"/> for a source from outside this package.</param>
    /// <returns>Whether the source comes from a font of this package.</returns>
    /// <remarks>
    /// <para>The size of a run is <see cref="GlyphRun.Size"/>. Several sizes can share a source. The returned font has size zero
    /// unless the font needs a size for tracking. Optical size is already among its variations.</para>
    /// <para>The options contain the effective axis values, palette, replacement colors and synthetic styles. Features and line
    /// metrics do not belong to a glyph source. Creating a font from the returned face, size and options gives the same source object.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    public static bool TryGetFont(GlyphSource source, [NotNullWhen(true)] out Font? font)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source is not FontInstance instance)
        {
            font = null;
            return false;
        }

        var face = instance.Face;
        var key = instance.Key;
        var variations = new FontVariation[face.Axes.Length];
        for (var i = 0; i < variations.Length; i++)
        {
            variations[i] = new(face.Axes[i].Tag, key.Coordinates[i]);
        }
        var options = new FontOptions
        {
            Variations = variations,
            Palette = key.Palette,
            PaletteColors = key.PaletteColors,
            SyntheticBoldEm = key.Bold,
            SyntheticSlantDegrees = double.RadiansToDegrees(Math.Atan(key.Slant)),
        };
        if (options.Variations.Length != variations.Length)
        {
            options = WithRepeatedAxes(options, face.Axes, key.Coordinates, variations);
        }
        font = new Font(face, key.PointSize, options);
        GC.KeepAlive(instance); // The face holds a weak reference until the new font has found it.
        return true;
    }

    // A damaged font can have several axes with the same tag. One value must give all their coordinates
    // after clamping. If the intervals do not intersect, only the individual defaults could have produced them.
    private static FontOptions WithRepeatedAxes(in FontOptions options, ReadOnlySpan<FontAxis> axes, ReadOnlySpan<float> coordinates, Span<FontVariation> buffer)
    {
        var count = 0;
        foreach (var variation in options.Variations)
        {
            var (low, high) = (double.NegativeInfinity, double.PositiveInfinity);
            for (var i = 0; i < axes.Length; i++)
            {
                var axis = axes[i];
                if (axis.Tag == variation.Tag)
                {
                    var value = coordinates[i];
                    if (value > axis.Minimum)
                    {
                        low = Math.Max(low, value);
                    }
                    if (value < axis.Maximum)
                    {
                        high = Math.Min(high, value);
                    }
                }
            }
            if (low <= high)
            {
                buffer[count++] = new FontVariation(variation.Tag, Math.Clamp(variation.Value, low, high));
            }
        }
        return options with { Variations = buffer[..count] };
    }

    /// <summary>Gets the face at the places of its axes.</summary>
    internal FontInstance Instance { get; }

    /// <summary>Gets the features. Nobody changes the array.</summary>
    internal FontFeature[] FeatureArray => _options.FeatureArray;

    /// <summary>
    /// Gets where a baseline is, to line up texts of different fonts or scripts. If the font does not say it, the place is found as in CSS, such as from the
    /// glyph of the minus.
    /// </summary>
    /// <param name="baseline">The baseline.</param>
    /// <param name="script">The script of the text, because a font can have another place for each one. <see cref="UnicodeScript.Common"/> asks for the usual one.</param>
    /// <returns>
    /// How far the line is above the one on which Latin letters stand, in the unit of <see cref="Size"/>. It is negative for a line below. For a text in one
    /// line with others, move it down by the number here minus the one of the others.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="baseline"/> is not a valid value.</exception>
    /// <remarks>The font is asked in each call. Keep the number if you need it often.</remarks>
    public double GetBaseline(FontBaseline baseline, UnicodeScript script)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)baseline, (uint)FontBaseline.IdeographicInkTop, nameof(baseline));
        return Instance.GetBaseline(baseline, script) * Size;
    }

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

    /// <summary>Tests whether a text has the same glyphs at the same places in both fonts. Their measures for a line can be different.</summary>
    internal bool ShapesLike(Font other) =>
        ReferenceEquals(this, other) || Instance == other.Instance && Size.Equals(other.Size) && FeatureArray.AsSpan().SequenceEqual(other.FeatureArray);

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
