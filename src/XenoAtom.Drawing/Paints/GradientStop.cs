// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>A color at a place of a <see cref="Gradient"/>.</summary>
/// <param name="Offset">Where the color is: 0 is the start of the gradient, 1 its end. It can also be before or after them.</param>
/// <param name="Color">The color.</param>
/// <example>
/// <code>
/// // linear-gradient(red 10%, 20%, blue 50%)
/// GradientStop[] stops = [new(0.1, Colors.Red) { MiddleOffset = 0.2 }, new(0.5, Colors.Blue)];
/// </code>
/// </example>
public readonly record struct GradientStop(double Offset, Color Color)
{
    /// <summary>Creates a color from the numbers of a space, of which some can be missing.</summary>
    /// <param name="offset">Where the color is: 0 is the start of the gradient, 1 its end. It can also be before or after them.</param>
    /// <param name="components">
    /// The color as it was written. The gradient converts it to its <see cref="Gradient.Interpolation"/>, as <see cref="ColorComponents.ConvertTo"/> does.
    /// </param>
    public GradientStop(double offset, in ColorComponents components) : this(offset, components.ToColor()) => Components = components;

    /// <summary>
    /// Gets the color. With <see cref="Components"/>, it is their <see cref="ColorComponents.ToColor"/>, where a number that is missing is 0. Setting it
    /// removes them.
    /// </summary>
    public Color Color
    {
        get;
        init
        {
            field = value;
            Components = null;
        }
    } = Color;

    /// <summary>
    /// Gets the numbers from which the stop was created, or null if it only has a <see cref="Color"/>. The gradient mixes them, and not the color: a gray keeps
    /// the hue that was written, and a number that is missing is the one of the other color, to each side.
    /// </summary>
    public ColorComponents? Components { get; private init; }

    /// <summary>
    /// Gets the offset at which the way to the next color is half done, as the color hint of CSS, or null for the middle. One before this color counts as at it:
    /// the next color begins at once. One after the next color moves that one there: it begins with a hard change. The one of the last color does not count.
    /// </summary>
    /// <remarks>
    /// The other places follow a curve, <c>pow(share, log(0.5) / log(middle))</c>. Close to one of the colors, it is so steep that the first 1/4096 of the way
    /// beside this color has a straight line instead.
    /// </remarks>
    public double? MiddleOffset { get; init; }
}
