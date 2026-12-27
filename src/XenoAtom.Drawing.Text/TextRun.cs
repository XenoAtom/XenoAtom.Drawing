// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>A part of a line with one style, one font and one direction.</summary>
public readonly record struct TextRun
{
    /// <summary>Gets the text of the run. It is empty for a hyphen or an ellipsis that is not in the text.</summary>
    public TextRange Range { get; internal init; }

    /// <summary>
    /// Gets the glyphs, at their places in the layout. It is <see langword="null"/> when there is nothing to draw: for a tab, an inline box, and
    /// the spaces at the end of a line.
    /// </summary>
    /// <remarks>Runs with the same font share the memory of their glyphs.</remarks>
    public GlyphRun? Glyphs { get; internal init; }

    /// <summary>Gets the style, which has the color.</summary>
    public TextStyle Style { get; internal init; }

    /// <summary>Gets the font of the glyphs. It is another one than that of the style where that one does not have the characters.</summary>
    public Font Font { get; internal init; }

    /// <summary>Gets the left side.</summary>
    public double Left { get; internal init; }

    /// <summary>Gets the width.</summary>
    public double Width { get; internal init; }

    /// <summary>Gets whether the text of the run goes from right to left.</summary>
    public bool IsRightToLeft { get; internal init; }

    /// <summary>Gets whether the run is a hyphen or an ellipsis that is not in the text.</summary>
    internal bool IsAdded => Range.Length == 0;
}
