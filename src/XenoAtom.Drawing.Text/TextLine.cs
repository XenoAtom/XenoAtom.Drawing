// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>A line of a <see cref="TextLayout"/>.</summary>
public readonly record struct TextLine
{
    /// <summary>Gets the text of the line, with the spaces and the line break at its end. The lines of a layout have the whole text, also what is not shown.</summary>
    public TextRange Range { get; internal init; }

    /// <summary>
    /// Gets the end of the text that is shown, without the spaces and the line break after it. Invisible characters there, such as U+200F and U+2069, count
    /// as spaces.
    /// </summary>
    public int ContentEnd { get; internal init; }

    /// <summary>Gets the left side of the text. In a line from right to left, spaces at the end of the line are further to the left.</summary>
    public double Left { get; internal init; }

    /// <summary>Gets the top of the line.</summary>
    public double Top { get; internal init; }

    /// <summary>Gets the width of the text, without the spaces at the end of the line.</summary>
    public double Width { get; internal init; }

    /// <summary>Gets the distance to the top of the next line.</summary>
    public double Height { get; internal init; }

    /// <summary>Gets the place of the baseline, from the top of the layout.</summary>
    public double Baseline { get; internal init; }

    /// <summary>Gets whether the paragraph of the line goes from right to left.</summary>
    public bool IsRightToLeft { get; internal init; }

    /// <summary>Gets whether the line ends with the ellipsis, because it does not show all of its text.</summary>
    public bool HasEllipsis { get; internal init; }

    /// <summary>Gets the place of the line, without the spaces at its end.</summary>
    public RectF64 Bounds => RectF64.FromSize(Left, Top, Width, Height);

    /// <summary>Gets the index in <see cref="TextLayout.Runs"/> of the first run of the line.</summary>
    public int FirstRun { get; internal init; }

    /// <summary>Gets the number of runs in the line. An empty line has none.</summary>
    public int RunCount { get; internal init; }

    /// <summary>Gets the end of the text that has a place: with the spaces at the end, without the line break and what is hidden.</summary>
    public int ShownEnd { get; internal init; }
}
