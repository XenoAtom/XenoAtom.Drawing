// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Layout;

/// <summary>A style with what a layout needs to know about it.</summary>
internal sealed class ResolvedStyle
{
    private static readonly FontFeature[] s_noLigatures = [new("liga", 0), new("clig", 0)];

    private readonly FontMetrics _metrics;

    public ResolvedStyle(TextStyle style)
    {
        Style = style;
        var font = style.Font;

        // Letters with a space between them cannot be one glyph. What the user chose comes last, so it counts.
        ShapingFont = style.LetterSpacing == 0 ? font : new Font(font.Face, font.Size, font.Variations, [.. s_noLigatures, .. font.Features]);
        _metrics = font.Metrics;
    }

    public TextStyle Style { get; }

    /// <summary>Gets the font with the features that the style asks for.</summary>
    public Font ShapingFont { get; }

    public ref readonly FontMetrics Metrics => ref _metrics;

    /// <summary>Tests whether text of both styles can be shaped together. It may have different colors and spaces.</summary>
    public bool ShapesLike(ResolvedStyle other) =>
        ReferenceEquals(this, other) || (Style.Language == other.Style.Language && ShapingFont.Equals(other.ShapingFont));
}
