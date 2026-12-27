// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>Changes each color with a matrix, as <c>feColorMatrix</c> of SVG and the functions of CSS from <c>brightness()</c> to <c>sepia()</c>.</summary>
/// <remarks>
/// The new colors are cut to the range from 0 to 1, which <see cref="LayerOptions.ColorMatrix"/> does not do: <c>brightness(2)</c> and then
/// <c>brightness(0.5)</c> do not give the picture back. Where the picture is nearly transparent, with less than one step of 8 bits, its color counts in
/// proportion.
/// </remarks>
/// <param name="matrix">What makes the new colors.</param>
[DebuggerDisplay("ColorMatrix {Matrix}")]
public sealed class ColorMatrixFilter(in ColorMatrix matrix) : LayerFilter
{
    /// <summary>Gets what makes the new colors.</summary>
    public ColorMatrix Matrix { get; } = matrix;

    /// <summary>Gets the picture whose colors change. The default is <see cref="LayerFilter.Source"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public LayerFilter Input
    {
        get => InputOrSource;
        init => InputOrSource = value;
    }

    internal override FilterNodeKind Kind => FilterNodeKind.ColorMatrix;

    internal override int NumberCount => ColorMatrix.Length;

    internal override void CopyNumbers(Span<double> numbers) => Matrix.CopyTo(numbers);
}
