// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>The colors of a gradient in a painting of a glyph.</summary>
public readonly ref struct GlyphColorLine
{
    /// <summary>Creates the colors of a gradient.</summary>
    /// <param name="stops">The colors, in the order of their offsets.</param>
    /// <param name="spread">What is before the first and after the last one.</param>
    public GlyphColorLine(ReadOnlySpan<GlyphColorStop> stops, GradientSpread spread)
    {
        Stops = stops;
        Spread = spread;
    }

    /// <summary>
    /// Gets the colors, in the order of their offsets, at least one. Two with the same offset are a hard change: the first one ends there, the
    /// second one starts.
    /// </summary>
    public ReadOnlySpan<GlyphColorStop> Stops { get; }

    /// <summary>
    /// Gets what is before the first and after the last color. If it is not <see cref="GradientSpread.Pad"/>, they have different offsets.
    /// </summary>
    public GradientSpread Spread { get; }
}

/// <summary>A color at a place of a gradient in a painting of a glyph.</summary>
public readonly record struct GlyphColorStop
{
    /// <summary>Creates a stop.</summary>
    /// <param name="offset">Where the color is.</param>
    /// <param name="color">The color.</param>
    public GlyphColorStop(double offset, GlyphColor color)
    {
        Offset = offset;
        Color = color;
    }

    /// <summary>Gets where the color is: 0 is the start of the gradient, 1 its end. Other than in SVG, it can be below 0 and above 1.</summary>
    public double Offset { get; }

    /// <summary>Gets the color.</summary>
    public GlyphColor Color { get; }
}
