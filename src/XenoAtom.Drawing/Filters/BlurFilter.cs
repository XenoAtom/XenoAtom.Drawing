// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>A blur, as <c>blur()</c> of CSS and <c>feGaussianBlur</c> of SVG.</summary>
/// <remarks>
/// The lengths are twice the standard deviation, as <see cref="LayerOptions.Blur"/>, so <c>blur(8px)</c> is 16. With 0 or less, nothing changes in this
/// direction. They are in the space of the layer, so a matrix that stretches it stretches the blur too.
/// </remarks>
/// <param name="blur">How soft the picture becomes from left to right, and from top to bottom.</param>
[DebuggerDisplay("Blur {Blur}")]
public sealed class BlurFilter(SizeF64 blur) : LayerFilter
{
    /// <summary>Creates a blur that is the same in all directions.</summary>
    /// <param name="blur">How soft the picture becomes.</param>
    public BlurFilter(double blur) : this(new SizeF64(blur, blur))
    {
    }

    /// <summary>Gets how soft the picture becomes from left to right, and from top to bottom.</summary>
    public SizeF64 Blur { get; } = blur;

    /// <summary>Gets what is blurred. The default is <see cref="LayerFilter.Source"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps.</exception>
    public LayerFilter Input
    {
        get => InputOrSource;
        init => InputOrSource = value;
    }

    internal override FilterNodeKind Kind => FilterNodeKind.Blur;

    internal override int NumberCount => 2;

    internal override void CopyNumbers(Span<double> numbers) => (numbers[0], numbers[1]) = (Blur.Width, Blur.Height);
}
