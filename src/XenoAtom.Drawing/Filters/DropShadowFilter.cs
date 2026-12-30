// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>Draws a blurred shadow of the picture below it, as <c>drop-shadow()</c> of CSS and <c>feDropShadow</c> of SVG.</summary>
/// <remarks>
/// The shadow has the shape of all that is not transparent. What is above it is drawn once, also with several shadows after each other, and keeps its colors.
/// For a rectangle, <see cref="PictureRecorder.DrawShadow(in RoundedRectF64, in Shadow)"/> is faster.
/// </remarks>
/// <param name="offset">How far the shadow is from the picture, in the space of the layer.</param>
/// <param name="blur">How soft the shadow is from left to right, and from top to bottom. This is twice the standard deviation, as <see cref="Shadow.Blur"/>.</param>
/// <param name="color">The color of the shadow. An alpha above 1 counts as 1.</param>
[DebuggerDisplay("DropShadow {Offset}, {Blur}, {Color}")]
public sealed class DropShadowFilter(SizeF64 offset, SizeF64 blur, Color color) : LayerFilter
{
    /// <summary>The numbers: the offset, the blur, and the color in linear light.</summary>
    internal const int Length = 8;

    /// <summary>Creates a shadow whose blur is the same in all directions.</summary>
    /// <param name="offset">How far the shadow is from the picture, in the space of the layer.</param>
    /// <param name="blur">How soft the shadow is. This is twice the standard deviation, as <see cref="Shadow.Blur"/>.</param>
    /// <param name="color">The color of the shadow. An alpha above 1 counts as 1.</param>
    public DropShadowFilter(SizeF64 offset, double blur, Color color) : this(offset, new SizeF64(blur, blur), color)
    {
    }

    /// <summary>Gets how far the shadow is from the picture, in the space of the layer.</summary>
    public SizeF64 Offset { get; } = offset;

    /// <summary>Gets how soft the shadow is from left to right, and from top to bottom.</summary>
    public SizeF64 Blur { get; } = blur;

    /// <summary>Gets the color of the shadow.</summary>
    public Color Color { get; } = color;

    /// <summary>Gets the picture that gets a shadow. The default is <see cref="LayerFilter.Source"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public LayerFilter Input
    {
        get => InputOrSource;
        init => InputOrSource = value;
    }

    /// <summary>
    /// Gets how the blur of the shadow balances speed against exactness, or <see langword="null"/> to use <see cref="RenderOptions.BlurQuality"/>, which is the default.
    /// A value that does not exist counts as <see cref="Drawing.BlurQuality.Exact"/>.
    /// </summary>
    public BlurQuality? Quality
    {
        get;
        init => field = value?.Normalize();
    }

    internal override FilterNodeKind Kind => FilterNodeKind.DropShadow;

    internal override BlurQuality? BlurQuality => Quality;

    internal override int NumberCount => Length;

    internal override void CopyNumbers(Span<double> numbers) => CopyNumbers(Offset, Blur, Color, numbers);

    /// <summary>Writes the numbers of a shadow.</summary>
    internal static void CopyNumbers(SizeF64 offset, SizeF64 blur, Color color, Span<double> numbers)
    {
        var light = color.ToLinear();
        (numbers[0], numbers[1], numbers[2], numbers[3]) = (offset.Width, offset.Height, blur.Width, blur.Height);
        (numbers[4], numbers[5], numbers[6], numbers[7]) = (light.X, light.Y, light.Z, light.W);
    }
}
