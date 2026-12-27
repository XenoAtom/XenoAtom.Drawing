// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>Makes a picture thinner or thicker, as <c>feMorphology</c> of SVG.</summary>
/// <remarks>
/// <para>
/// Each number of a pixel becomes the smallest or the largest one in a rectangle around it. The colors are multiplied by their alpha here. For this, they stay
/// as they are, also outside of sRGB.
/// </para>
/// <para>
/// The rectangle has whole pixels: a radius counts as many as fit into it. If the layer is turned, all steps are drawn straight, and turned at the end. What lies
/// below a layer is not straight in it. There, and in the filter of a layer that also has a <see cref="LayerOptions.BackdropFilter"/>, the rectangle is not turned.
/// </para>
/// </remarks>
/// <example>
/// The outline of what a layer has drawn, two units wide:
/// <code>
/// var thick = new MorphologyFilter(new SizeF64(2, 2)) { IsDilation = true };
/// var outline = new BlendFilter(BlendMode.DestinationOut, below: thick);
/// </code>
/// </example>
/// <param name="radius">
/// How far the rectangle goes to the left and to the right of a pixel, and up and down, in the space of the layer. A number that is not above 0 changes nothing in
/// its direction.
/// </param>
[DebuggerDisplay("Morphology {Radius}")]
public sealed class MorphologyFilter(SizeF64 radius) : LayerFilter
{
    /// <summary>Gets how far the rectangle goes to the left and to the right of a pixel, and up and down, in the space of the layer.</summary>
    public SizeF64 Radius { get; } = radius;

    /// <summary>
    /// Gets whether the picture becomes thicker: <c>operator="dilate"</c> of SVG. The default is <see langword="false"/>, which makes it thinner: <c>erode</c>.
    /// </summary>
    public bool IsDilation { get; init; }

    /// <summary>Gets what it changes. The default is <see cref="LayerFilter.Source"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public LayerFilter Input
    {
        get => InputOrSource;
        init => InputOrSource = value;
    }

    internal override FilterNodeKind Kind => FilterNodeKind.Morphology;

    internal override int NumberCount => 2;

    internal override void CopyNumbers(Span<double> numbers) => (numbers[0], numbers[1]) = (Radius.Width, Radius.Height);
}
