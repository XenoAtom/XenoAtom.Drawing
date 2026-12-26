// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>The measures of a <see cref="Font"/> for a line that goes down, in the unit of its size.</summary>
/// <remarks>They count from the middle of the line, where a vertical <see cref="ShapedText"/> puts upright glyphs. A font without them has half of its size on each side.</remarks>
public readonly record struct FontVerticalMetrics
{
    /// <summary>Gets the space that a line needs to the right of its middle.</summary>
    public double Ascent { get; internal init; }

    /// <summary>Gets the space that a line needs to the left of its middle.</summary>
    public double Descent { get; internal init; }

    /// <summary>Gets the space that the font wants between two lines. It is 0 for most fonts.</summary>
    public double LineGap { get; internal init; }

    /// <summary>Gets the distance from the middle of one line to that of the next one: <see cref="Ascent"/>, <see cref="Descent"/> and <see cref="LineGap"/> together.</summary>
    public double LineHeight => Ascent + Descent + LineGap;

    internal FontVerticalMetrics Scale(double factor) => new() { Ascent = Ascent * factor, Descent = Descent * factor, LineGap = LineGap * factor };
}
