// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>The measures of a <see cref="Font"/> that a line of text needs, in the unit of its size.</summary>
/// <remarks>
/// <para>They come from the font, or from its <see cref="FontOptions"/>. Where it has none, they are guessed. Each property says in which direction it is positive, or is a length.</para>
/// <para>
/// They are numbers to place lines of text, and not a box around what is drawn: accents, long letters and signs can reach out of it, and in most lines
/// there is space left. <see cref="GlyphRun.Bounds"/> has that box.
/// </para>
/// </remarks>
public readonly record struct FontMetrics
{
    /// <summary>Gets the space that a line needs above the baseline.</summary>
    public double Ascent { get; internal init; }

    /// <summary>Gets the space that a line needs below the baseline.</summary>
    public double Descent { get; internal init; }

    /// <summary>Gets the space that the font wants between two lines. It is 0 for most fonts.</summary>
    public double LineGap { get; internal init; }

    /// <summary>Gets the distance from one baseline to the next one: <see cref="Ascent"/>, <see cref="Descent"/> and <see cref="LineGap"/> together.</summary>
    public double LineHeight => Ascent + Descent + LineGap;

    /// <summary>Gets the height of a small letter without an ascender, such as x.</summary>
    public double XHeight { get; internal init; }

    /// <summary>Gets the height of a capital letter, such as H.</summary>
    public double CapHeight { get; internal init; }

    /// <summary>Gets the distance from the baseline down to the top of an underline.</summary>
    public double UnderlinePosition { get; internal init; }

    /// <summary>Gets the thickness of an underline.</summary>
    public double UnderlineThickness { get; internal init; }

    /// <summary>Gets the distance from the baseline up to the top of a line that strikes the text out.</summary>
    public double StrikeoutPosition { get; internal init; }

    /// <summary>Gets the thickness of a line that strikes the text out.</summary>
    public double StrikeoutThickness { get; internal init; }

    /// <summary>Gets the size of a font for a subscript, for <see cref="Font.WithSize"/>.</summary>
    public double SubscriptSize { get; internal init; }

    /// <summary>Gets the distance from the baseline down to the one of a subscript.</summary>
    public double SubscriptPosition { get; internal init; }

    /// <summary>Gets the size of a font for a superscript, for <see cref="Font.WithSize"/>.</summary>
    public double SuperscriptSize { get; internal init; }

    /// <summary>Gets the distance from the baseline up to the one of a superscript.</summary>
    public double SuperscriptPosition { get; internal init; }

    internal FontMetrics Scale(double factor) => new()
    {
        Ascent = Ascent * factor,
        Descent = Descent * factor,
        LineGap = LineGap * factor,
        XHeight = XHeight * factor,
        CapHeight = CapHeight * factor,
        UnderlinePosition = UnderlinePosition * factor,
        UnderlineThickness = UnderlineThickness * factor,
        StrikeoutPosition = StrikeoutPosition * factor,
        StrikeoutThickness = StrikeoutThickness * factor,
        SubscriptSize = SubscriptSize * factor,
        SubscriptPosition = SubscriptPosition * factor,
        SuperscriptSize = SuperscriptSize * factor,
        SuperscriptPosition = SuperscriptPosition * factor,
    };
}
