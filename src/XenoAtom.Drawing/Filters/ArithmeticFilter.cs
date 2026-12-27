// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>Mixes two pictures with a formula, as <c>feComposite</c> of SVG with the operator <c>arithmetic</c>.</summary>
/// <remarks>
/// Each number of a pixel becomes <c>k1 * input * below + k2 * input + k3 * below + k4</c>. The colors are multiplied by their alpha here. The new alpha is cut
/// to the range from 0 to 1, and red, green and blue to the one from 0 to this alpha.
/// </remarks>
[DebuggerDisplay("Arithmetic {K1}, {K2}, {K3}, {K4}")]
public sealed class ArithmeticFilter : LayerFilter
{
    /// <summary>Creates a step that mixes two pictures.</summary>
    /// <param name="k1">The factor of the product of both.</param>
    /// <param name="k2">The factor of <see cref="Input"/>.</param>
    /// <param name="k3">The factor of <paramref name="below"/>.</param>
    /// <param name="k4">What is added to all pixels.</param>
    /// <param name="below">The second picture: <c>in2</c> of SVG.</param>
    /// <exception cref="ArgumentNullException"><paramref name="below"/> is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public ArithmeticFilter(double k1, double k2, double k3, double k4, LayerFilter below)
    {
        ArgumentNullException.ThrowIfNull(below);
        (K1, K2, K3, K4, Below) = (k1, k2, k3, k4, below);
        CountSteps(nameof(below));
    }

    /// <summary>Gets the factor of the product of both pictures.</summary>
    public double K1 { get; }

    /// <summary>Gets the factor of <see cref="Input"/>.</summary>
    public double K2 { get; }

    /// <summary>Gets the factor of <see cref="Below"/>.</summary>
    public double K3 { get; }

    /// <summary>Gets what is added to all pixels, also to the ones where both pictures are empty.</summary>
    public double K4 { get; }

    /// <summary>Gets the second picture: <c>in2</c> of SVG.</summary>
    public LayerFilter Below { get; }

    /// <summary>Gets the first picture: <c>in</c> of SVG. The default is <see cref="LayerFilter.Source"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public LayerFilter Input
    {
        get => InputOrSource;
        init => InputOrSource = value;
    }

    internal override FilterNodeKind Kind => FilterNodeKind.Arithmetic;

    internal override int InputCount => 2;

    internal override int NumberCount => 4;

    internal override LayerFilter GetInput(int index) => index == 0 ? Below : InputOrSource;

    internal override void CopyNumbers(Span<double> numbers) => (numbers[0], numbers[1], numbers[2], numbers[3]) = (K1, K2, K3, K4);
}
