// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>Changes red, green, blue and alpha with a curve for each of them, as <c>feComponentTransfer</c> of SVG.</summary>
/// <remarks>
/// <para>The curves see the colors without their alpha, cut to the range from 0 to 1.</para>
/// <para>
/// The curves of a step cannot move: other ones need another step, which is a new graph. For a line whose slope and start move, use a
/// <see cref="ColorMatrixFilter"/>, which a <see cref="FilterChange"/> can change.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var dark = new ColorCurveFilter { Red = ColorCurve.CreateTable(0, 0.2, 1), Alpha = ColorCurve.CreateLine(slope: 0.5, start: 0) };
/// </code>
/// </example>
public sealed class ColorCurveFilter : LayerFilter
{
    /// <summary>Gets the picture whose colors change. The default is <see cref="LayerFilter.Source"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public LayerFilter Input
    {
        get => InputOrSource;
        init => InputOrSource = value;
    }

    /// <summary>Gets the curve of red. The default changes nothing.</summary>
    public ColorCurve Red { get; init; }

    /// <summary>Gets the curve of green. The default changes nothing.</summary>
    public ColorCurve Green { get; init; }

    /// <summary>Gets the curve of blue. The default changes nothing.</summary>
    public ColorCurve Blue { get; init; }

    /// <summary>Gets the curve of the alpha. The default changes nothing. With one that is above 0 at its start, also empty pixels get a color.</summary>
    public ColorCurve Alpha { get; init; }

    internal override FilterNodeKind Kind => FilterNodeKind.Curves;

    internal override int NumberCount => 0;

    internal override bool IsFinite => Red.IsFinite && Green.IsFinite && Blue.IsFinite && Alpha.IsFinite;

    internal override void CopyNumbers(Span<double> numbers)
    {
    }
}
