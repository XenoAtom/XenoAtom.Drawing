// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>Lights a picture as if its alpha was the height of a dull surface, as <c>feDiffuseLighting</c> of SVG.</summary>
/// <remarks>
/// The result is opaque: the color of the light, darker where the surface points to another side. It is usually multiplied with what the layer has drawn. Without a
/// <see cref="LayerFilter.Region"/>, it fills all that can be seen: the clips around the layer end it.
/// </remarks>
/// <example>
/// A button that looks as if it was a little higher than the page:
/// <code>
/// var light = new DiffuseLightFilter(LightSource.CreateDistant(225, 55)) { Input = new BlurFilter(4), SurfaceScale = 3 };
/// var lit = new BlendFilter(BlendMode.Multiply, LayerFilter.Source) { Input = light };
/// var button = new BlendFilter(BlendMode.DestinationIn, below: lit);
/// </code>
/// </example>
/// <param name="light">Where the light comes from.</param>
[DebuggerDisplay("Diffuse light")]
public sealed class DiffuseLightFilter(LightSource light) : LayerFilter
{
    /// <summary>Gets where the light comes from.</summary>
    public LightSource Light { get; } = light;

    /// <summary>Gets the color of the light: <c>lighting-color</c> of SVG. Its alpha does not count. The default is white.</summary>
    public Color Color { get; init; } = Colors.White;

    /// <summary>Gets how high an opaque pixel is above a transparent one, in the space of the layer. The default is 1.</summary>
    public double SurfaceScale { get; init; } = 1;

    /// <summary>Gets what the light is multiplied by: <c>diffuseConstant</c> of SVG. The default is 1.</summary>
    public double Strength { get; init; } = 1;

    /// <summary>Gets the picture whose alpha is the height of the surface. The default is <see cref="LayerFilter.Source"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public LayerFilter Input
    {
        get => InputOrSource;
        init => InputOrSource = value;
    }

    internal override FilterNodeKind Kind => FilterNodeKind.Light;

    internal override int NumberCount => LightSource.NumberCount;

    internal override bool IsFinite => double.IsFinite(SurfaceScale) && double.IsFinite(Strength) && Color.IsFinite;

    internal override void CopyNumbers(Span<double> numbers) => Light.CopyTo(numbers);
}
