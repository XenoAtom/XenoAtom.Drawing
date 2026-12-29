// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Layout;

/// <summary>A <see cref="TextRun"/> before all lines have their places.</summary>
internal struct LayoutRun
{
    /// <summary>The text of the run. It is empty for an ellipsis or a hyphen, which is not in the text.</summary>
    public int Start;

    /// <inheritdoc cref="Start"/>
    public int End;

    public TextItemKind Kind;

    public bool IsRightToLeft;

    /// <summary>The left side, first in the line and then in the layout.</summary>
    public double X;

    public double Width;

    public ResolvedStyle Style;

    /// <summary>The font of the glyphs, or the one of the style if there are none.</summary>
    public Font Font;

    /// <summary>The glyphs in the lists of the composer, from left to right. The spaces at the end of a line have none.</summary>
    public int GlyphStart;

    /// <inheritdoc cref="GlyphStart"/>
    public int GlyphCount;

    /// <summary>Gets whether the run is an ellipsis or a hyphen that is not in the text.</summary>
    public readonly bool IsAdded => Start == End;

    /// <summary>Gets the run of a layout.</summary>
    public readonly TextRun ToTextRun(GlyphRun? glyphs) => new()
    {
        Range = new TextRange(Start, End),
        Glyphs = glyphs,
        Style = Style.Style,
        Font = Font,
        Left = X,
        Width = Width,
        IsRightToLeft = IsRightToLeft,
    };
}
