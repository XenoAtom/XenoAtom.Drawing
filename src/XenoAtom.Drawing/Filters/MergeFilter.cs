// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>Draws several pictures on top of each other, as <c>feMerge</c> of SVG.</summary>
/// <example>
/// The outline of what a layer has drawn, below it:
/// <code>
/// var gold = new BlendFilter(BlendMode.SourceIn, below: new BlurFilter(6)) { Input = new FloodFilter(Colors.Gold) };
/// var filter = new MergeFilter(gold, LayerFilter.Source);
/// </code>
/// </example>
[DebuggerDisplay("Merge {Inputs.Length}")]
public sealed class MergeFilter : LayerFilter
{
    private readonly LayerFilter[] _inputs;

    /// <summary>Creates a step that draws pictures on top of each other.</summary>
    /// <param name="inputs">The pictures. The first one is the lowest. Without one, the result is empty.</param>
    /// <exception cref="ArgumentNullException">One of them is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public MergeFilter(params ReadOnlySpan<LayerFilter> inputs)
    {
        foreach (var input in inputs)
        {
            ArgumentNullException.ThrowIfNull(input, nameof(inputs));
        }
        CheckInputCount(inputs.Length, nameof(inputs));
        _inputs = inputs.ToArray();
        CountSteps(nameof(inputs));
    }

    /// <summary>Gets the pictures. The first one is the lowest.</summary>
    public ReadOnlySpan<LayerFilter> Inputs => _inputs;

    internal override FilterNodeKind Kind => FilterNodeKind.Merge;

    internal override int InputCount => _inputs.Length;

    internal override int NumberCount => 0;

    internal override LayerFilter GetInput(int index) => _inputs[index];

    internal override void CopyNumbers(Span<double> numbers)
    {
    }
}
