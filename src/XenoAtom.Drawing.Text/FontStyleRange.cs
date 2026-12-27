// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using XenoAtom.Drawing.Text.Matching;

namespace XenoAtom.Drawing.Text;

/// <summary>
/// The styles that a font can have: one, or all from a lowest to a highest for a variable font. <see cref="FindBest"/> chooses among several. The default
/// value is the regular font.
/// </summary>
/// <remarks>
/// This is for a program that has its own list of fonts, such as the rules <c>@font-face</c> of a page. The files do not have to be loaded for it. A
/// <see cref="FontCollection"/> chooses with the same rules.
/// </remarks>
[DebuggerDisplay("{ToString(),nq}")]
public readonly struct FontStyleRange : IEquatable<FontStyleRange>
{
    /// <summary>Creates a range of one style.</summary>
    /// <param name="style">The style.</param>
    public FontStyleRange(FontStyle style)
        : this(style, style)
    {
    }

    /// <summary>Creates a range between two styles.</summary>
    /// <remarks>
    /// The weight, the width and the angle are ranges of their own, and the order of the two styles does not matter. If only one of them is
    /// <see cref="FontSlant.Italic"/>, the font has both: italic letters, and those of the other style.
    /// </remarks>
    /// <param name="from">One end.</param>
    /// <param name="to">The other end.</param>
    public FontStyleRange(FontStyle from, FontStyle to)
        : this(
            from.Weight, to.Weight, from.WidthPercent, to.WidthPercent,
            from.Slant == FontSlant.Italic ? to.ObliqueDegrees : from.ObliqueDegrees,
            to.Slant == FontSlant.Italic ? from.ObliqueDegrees : to.ObliqueDegrees,
            hasAngles: from.Slant != FontSlant.Italic || to.Slant != FontSlant.Italic,
            hasItalic: from.Slant == FontSlant.Italic || to.Slant == FontSlant.Italic)
    {
    }

    internal FontStyleRange(FontWeight weight, FontWeight otherWeight, double width, double otherWidth, double angle, double otherAngle, bool hasAngles, bool hasItalic)
    {
        From = Create((FontWeight)Math.Min((int)weight, (int)otherWeight), Math.Min(width, otherWidth), Math.Min(angle, otherAngle));
        To = Create((FontWeight)Math.Max((int)weight, (int)otherWeight), Math.Max(width, otherWidth), Math.Max(angle, otherAngle));
        HasItalic = hasItalic;

        FontStyle Create(FontWeight weight, double width, double angle) =>
            !hasAngles ? new FontStyle(weight, FontSlant.Italic, width)
            : angle == 0 ? new FontStyle(weight, FontSlant.Upright, width)
            : FontStyle.CreateOblique(weight, angle, width);
    }

    /// <summary>Gets the lowest weight, width and angle. It is <see cref="FontSlant.Italic"/> only if the font has no other letters.</summary>
    public FontStyle From { get; }

    /// <summary>Gets the highest weight, width and angle. It is <see cref="FontSlant.Italic"/> only if the font has no other letters.</summary>
    public FontStyle To { get; }

    /// <summary>Gets whether the font has italic letters. A variable font can have others too.</summary>
    public bool HasItalic { get; }

    /// <summary>Gets whether the font has letters that are not italic, with the angles of <see cref="From"/> and <see cref="To"/>.</summary>
    internal bool HasAngles => From.Slant != FontSlant.Italic;

    /// <summary>
    /// Finds the font of a family that comes next to a style, with the rules of CSS Fonts 4, section 5.2: first the width counts, then the slant with its
    /// angle, then the weight.
    /// </summary>
    /// <param name="styles">What each font of the family can have.</param>
    /// <param name="wanted">The style.</param>
    /// <returns>The index of the best one, the first of several that are equal, or -1 if there is none at all.</returns>
    public static int FindBest(ReadOnlySpan<FontStyleRange> styles, FontStyle wanted) => StyleMatcher.Find(styles, static range => range, wanted);

    /// <summary>Gets what browsers change in a font of these styles, if a text needs a bold or slanted one and there is none.</summary>
    /// <remarks>
    /// <para>
    /// A text with the weight 600 or more gets thicker strokes, if the font has only weights below 600. A text that should lean gets slanted, if the font has
    /// only upright letters: by the angle of the text, or by 14 degrees for italics. Nothing else is changed: no font gets lighter, wider or upright.
    /// </para>
    /// <code>
    /// var style = new FontStyle(FontWeight.Bold, FontSlant.Italic);
    /// var (boldEm, slantDegrees) = face.StyleRange.GetSynthesis(style);
    /// var font = new Font(face, 16, new FontOptions { Variations = face.GetVariations(style), SyntheticBoldEm = boldEm, SyntheticSlantDegrees = slantDegrees });
    /// </code>
    /// <para>
    /// Browsers make the strokes thicker by 1/24 of the size in small text and by 1/32 in large text. The value here is between them. An engine that wants
    /// the same picture as one of them takes its own.
    /// </para>
    /// </remarks>
    /// <param name="wanted">The style that the text should have.</param>
    /// <returns>
    /// The values for <see cref="FontOptions.SyntheticBoldEm"/> and <see cref="FontOptions.SyntheticSlantDegrees"/>, or 0 for what the font has itself.
    /// </returns>
    public (double BoldEm, double SlantDegrees) GetSynthesis(FontStyle wanted)
    {
        var boldEm = wanted.Weight >= FontWeight.SemiBold && To.Weight < FontWeight.SemiBold ? 1.0 / 26 : 0;
        var canLean = HasItalic || From.ObliqueDegrees != 0 || To.ObliqueDegrees != 0;
        var slantDegrees = canLean ? 0 : wanted.Slant == FontSlant.Italic ? new FontStyle(FontWeight.Regular, FontSlant.Oblique).ObliqueDegrees : wanted.ObliqueDegrees;
        return (boldEm, slantDegrees);
    }

    /// <inheritdoc />
    public bool Equals(FontStyleRange other) => From == other.From && To == other.To && HasItalic == other.HasItalic;

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is FontStyleRange other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(From, To, HasItalic);

    /// <summary>Compares two ranges.</summary>
    public static bool operator ==(in FontStyleRange left, in FontStyleRange right) => left.Equals(right);

    /// <summary>Compares two ranges.</summary>
    public static bool operator !=(in FontStyleRange left, in FontStyleRange right) => !left.Equals(right);

    /// <summary>Returns a text such as <c>700 Italic 100%</c> or <c>100 Upright 75% to 900 Upright 125%</c>.</summary>
    public override string ToString() =>
        $"{From}{(From == To ? "" : $" to {To}")}{(HasItalic && HasAngles ? ", or italic" : "")}";
}
