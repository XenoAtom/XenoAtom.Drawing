// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Layout;

/// <summary>
/// A part of a line with one font, style and direction. Its glyphs are a piece of the arrays of the layout, so that a renderer can read them
/// without a copy.
/// </summary>
internal struct LayoutRun
{
    /// <summary>The text of the run. It is empty for an ellipsis or a hyphen, which is not in the text.</summary>
    public int Start;

    /// <inheritdoc cref="Start"/>
    public int End;

    public TextItemKind Kind;

    public bool IsRightToLeft;

    /// <summary>The left side in the layout.</summary>
    public double X;

    public double Width;

    public ResolvedStyle Style;

    /// <summary>The font of the glyphs. Only a text has it.</summary>
    public Font? Font;

    /// <summary>The glyphs, from left to right. The spaces at the end of a line have none.</summary>
    public int GlyphStart;

    /// <inheritdoc cref="GlyphStart"/>
    public int GlyphCount;

    /// <summary>Gets whether the run is an ellipsis or a hyphen that is not in the text.</summary>
    public readonly bool IsAdded => Start == End;
}
