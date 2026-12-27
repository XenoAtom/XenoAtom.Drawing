// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>Moves each pixel of a picture as far as the colors of another one say, as <c>feDisplacementMap</c> of SVG.</summary>
/// <remarks>
/// <para>
/// A pixel gets the color of another place: the one that is <c>scale * (x - 0.5)</c> to the right and <c>scale * (y - 0.5)</c> down, where <c>x</c> and
/// <c>y</c> are numbers of the map at this pixel, from 0 to 1 and not multiplied by their alpha. So a number of 0.5 moves nothing, and an empty map moves all of the
/// picture. A color of the map with an alpha below 1/255 counts in proportion to it. A place between pixels has a mix of them.
/// </para>
/// <para><see cref="LayerFilter.BlendSpace"/> is the one of the map only. The colors of the picture stay as they are.</para>
/// </remarks>
/// <example>
/// Waves that come from a noise:
/// <code>
/// var noise = new NoiseFilter(new SizeF64(0.02, 0.05)) { OctaveCount = 2 };
/// var waves = new DisplacementFilter(noise, 15) { ChannelX = ColorChannel.Red, ChannelY = ColorChannel.Green };
/// </code>
/// </example>
[DebuggerDisplay("Displacement {Scale}")]
public sealed class DisplacementFilter : LayerFilter
{
    /// <summary>Creates a step that moves pixels.</summary>
    /// <param name="map">The picture whose colors say how far: <c>in2</c> of SVG.</param>
    /// <param name="scale">What they are multiplied by, in the space of the layer. It can be below 0, and 0 changes nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="map"/> is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public DisplacementFilter(LayerFilter map, double scale)
    {
        ArgumentNullException.ThrowIfNull(map);
        (Map, Scale) = (map, scale);
        CountSteps(nameof(map));
    }

    /// <summary>Gets the picture whose colors say how far the pixels move: <c>in2</c> of SVG.</summary>
    public LayerFilter Map { get; }

    /// <summary>Gets what these colors are multiplied by, in the space of the layer.</summary>
    public double Scale { get; }

    /// <summary>Gets the number of a color that moves a pixel to the left or to the right. The default is <see cref="ColorChannel.Alpha"/>.</summary>
    public ColorChannel ChannelX { get; init; } = ColorChannel.Alpha;

    /// <summary>Gets the number of a color that moves a pixel up or down. The default is <see cref="ColorChannel.Alpha"/>.</summary>
    public ColorChannel ChannelY { get; init; } = ColorChannel.Alpha;

    /// <summary>Gets the picture whose pixels move: <c>in</c> of SVG. The default is <see cref="LayerFilter.Source"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public LayerFilter Input
    {
        get => InputOrSource;
        init => InputOrSource = value;
    }

    internal override FilterNodeKind Kind => FilterNodeKind.Displacement;

    internal override int InputCount => 2;

    internal override int NumberCount => 1;

    internal override LayerFilter GetInput(int index) => index == 0 ? Map : InputOrSource;

    internal override void CopyNumbers(Span<double> numbers) => numbers[0] = Scale;
}
