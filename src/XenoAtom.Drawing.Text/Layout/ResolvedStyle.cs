// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Text.Matching;

namespace XenoAtom.Drawing.Text.Layout;

/// <summary>A style with what a layout needs to know about it.</summary>
internal sealed class ResolvedStyle
{
    private static readonly FontFeature[] s_noLigatures = [new("liga", 0), new("clig", 0)];

    private readonly FontRequest _fallbackRequest;

    public ResolvedStyle(TextStyle style)
    {
        Style = style;
        var font = style.Font;

        // Letters with a space between them cannot be one glyph. What the user chose comes last, so it counts.
        ShapingFont = style.LetterSpacing == 0 ? font : font.WithFeaturesBefore(s_noLigatures);
        _fallbackRequest = new FontRequest(ShapingFont);
        LineMetrics = font.LineMetrics;
    }

    public TextStyle Style { get; }

    /// <summary>Gets the font with the features that the style asks for.</summary>
    public Font ShapingFont { get; }

    /// <summary>Gets what a font must be like that has what <see cref="ShapingFont"/> does not have.</summary>
    public ref readonly FontRequest FallbackRequest => ref _fallbackRequest;

    /// <summary>Gets the space that the font wants in a line.</summary>
    public (double Ascent, double Descent, double LineGap) LineMetrics { get; }

    /// <summary>Tests whether text of both styles can be shaped together. It may have different colors, spaces and measures of its line.</summary>
    public bool ShapesLike(ResolvedStyle other) =>
        ReferenceEquals(this, other) || (Style.Language == other.Style.Language && ShapingFont.ShapesLike(other.ShapingFont));
}
