// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>Gives all pixels of its <see cref="LayerFilter.Region"/> one color, as <c>feFlood</c> of SVG.</summary>
/// <remarks>Without a region, it fills all that can be seen: the clips around the layer end it, and what the layer has drawn does not.</remarks>
/// <param name="color">The color. An alpha above 1 counts as 1.</param>
[DebuggerDisplay("Flood {Color}")]
public sealed class FloodFilter(Color color) : LayerFilter
{
    /// <summary>Gets the color.</summary>
    public Color Color { get; } = color;

    internal override FilterNodeKind Kind => FilterNodeKind.Flood;

    internal override int InputCount => 0;

    internal override int NumberCount => 4;

    internal override void CopyNumbers(Span<double> numbers) => CopyNumbers(Color, numbers);

    /// <summary>Writes the numbers of a color.</summary>
    internal static void CopyNumbers(Color color, Span<double> numbers)
    {
        var light = color.ToLinear();
        (numbers[0], numbers[1], numbers[2], numbers[3]) = (light.X, light.Y, light.Z, light.W);
    }
}
