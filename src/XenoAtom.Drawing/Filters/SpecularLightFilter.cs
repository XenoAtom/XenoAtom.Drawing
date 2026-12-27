// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>Makes the highlights of a picture as if its alpha was the height of a shiny surface, as <c>feSpecularLighting</c> of SVG.</summary>
/// <remarks>
/// The result only has the highlights, which are put over what the layer has drawn. Their alpha is the largest of their numbers. Without a
/// <see cref="LayerFilter.Region"/>, they can be everywhere: the clips around the layer end them.
/// </remarks>
/// <example>
/// A lamp that shines on what the layer has drawn:
/// <code>
/// var lamp = LightSource.CreatePoint(new PointF64(20, 10), height: 60);
/// var shine = new SpecularLightFilter(lamp) { Input = new BlurFilter(6), SurfaceScale = 5, Exponent = 20 };
/// var inside = new BlendFilter(BlendMode.SourceAtop, LayerFilter.Source) { Input = shine };
/// </code>
/// </example>
/// <param name="light">Where the light comes from.</param>
[DebuggerDisplay("Specular light")]
public sealed class SpecularLightFilter(LightSource light) : LayerFilter
{
    /// <summary>Gets where the light comes from.</summary>
    public LightSource Light { get; } = light;

    /// <summary>Gets the color of the light: <c>lighting-color</c> of SVG. Its alpha does not count. The default is white.</summary>
    public Color Color { get; init; } = Colors.White;

    /// <summary>Gets how high an opaque pixel is above a transparent one, in the space of the layer. The default is 1.</summary>
    public double SurfaceScale { get; init; } = 1;

    /// <summary>Gets what the light is multiplied by: <c>specularConstant</c> of SVG. The default is 1.</summary>
    public double Strength { get; init; } = 1;

    /// <summary>
    /// Gets how small the highlights are: <c>specularExponent</c> of SVG, which has numbers from 1 to 128. The default is 1. One below 0 counts as 0.
    /// </summary>
    public double Exponent { get; init; } = 1;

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

    internal override bool IsFinite => double.IsFinite(SurfaceScale) && double.IsFinite(Strength) && double.IsFinite(Exponent) && Color.IsFinite;

    internal override void CopyNumbers(Span<double> numbers) => Light.CopyTo(numbers);
}
