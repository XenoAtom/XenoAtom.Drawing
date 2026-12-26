// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>What a step of a filter does.</summary>
internal enum FilterNodeKind : byte
{
    /// <summary><see cref="LayerFilter.Source"/>. It has no numbers.</summary>
    Source,

    /// <summary>A <see cref="BlurFilter"/>: its two lengths.</summary>
    Blur,

    /// <summary>A <see cref="ColorMatrixFilter"/>: the numbers of its matrix.</summary>
    ColorMatrix,

    /// <summary>A <see cref="DropShadowFilter"/>: its offset, its two lengths and its color.</summary>
    DropShadow,
}

/// <summary>A step of a <see cref="FilterGraph"/>.</summary>
/// <param name="Kind">What it does.</param>
/// <param name="Space">The numbers that it mixes, or null for the ones of the frame.</param>
/// <param name="Input">The index of the step that it reads, which is less than its own one.</param>
/// <param name="FirstNumber">Where its numbers begin, among the ones of the graph.</param>
/// <param name="Edges">What it reads beside the area of its input.</param>
internal readonly record struct FilterNode(FilterNodeKind Kind, BlendSpace? Space, int Input, int FirstNumber, ImageTile Edges);

/// <summary>The steps of a <see cref="LayerFilter"/> in the order in which they are drawn. It never changes, and has no numbers of a frame.</summary>
internal sealed class FilterGraph
{
    private readonly FilterNode[] _nodes;
    private readonly double[] _numbers;

    // The index of each step. Many changes for one layer then need no walk over all steps for each of them.
    private UnsafeDictionary<StepKey, int> _indices = new();

    /// <summary>Creates a graph.</summary>
    /// <param name="last">Its last step.</param>
    public FilterGraph(LayerFilter last)
    {
        var steps = new UnsafeList<LayerFilter>();
        for (var step = last; step.Kind != FilterNodeKind.Source; step = step.InputOrSource)
        {
            steps.Add(step);
        }
        steps.Add(LayerFilter.Source);
        steps.AsSpan().Reverse();
        (_nodes, var count, var hasPicture) = (new FilterNode[steps.Count], 0, false);
        for (var i = 0; i < _nodes.Length; i++)
        {
            var step = steps[i];
            var edges = step.EdgesOfInput is >= ImageTile.Clamp and <= ImageTile.Mirror and var tile ? tile : ImageTile.None;
            _nodes[i] = new(step.Kind, step.Space is { } space ? space == BlendSpace.EncodedSrgb ? space : BlendSpace.Linear : null, Math.Max(i - 1, 0), count, edges);
            _indices.Add(new(step), i);
            count += step.NumberCount;
            Blurs |= step.Kind is FilterNodeKind.Blur or FilterNodeKind.DropShadow;
            (HasEdges, Repeats) = (HasEdges || edges != ImageTile.None, Repeats || edges == ImageTile.Repeat);

            // Each step before it that only changes colors has at most two operations.
            RepeatsPicture |= edges == ImageTile.Repeat && (hasPicture || i > FilterPlan.MaxOperations / 2);
            hasPicture |= step.Kind is FilterNodeKind.Blur or FilterNodeKind.DropShadow;
        }
        _numbers = new double[count];
        for (var i = 0; i < _nodes.Length; i++)
        {
            steps[i].CopyNumbers(_numbers.AsSpan(_nodes[i].FirstNumber, steps[i].NumberCount));
        }
    }

    /// <summary>Gets the steps. Each one comes after what it reads, and the last one gives the result.</summary>
    public ReadOnlySpan<FilterNode> Nodes => _nodes;

    /// <summary>Gets the numbers of the steps, for a layer without a <see cref="FilterChange"/>.</summary>
    public ReadOnlySpan<double> Numbers => _numbers;

    /// <summary>Gets whether it has a step that makes a slow change of a hard edge.</summary>
    public bool Blurs { get; }

    /// <summary>Gets whether a step reads more than nothing beside the area of a backdrop.</summary>
    public bool HasEdges { get; }

    /// <summary>Gets whether a step can read the last pixels of such an area for the first ones.</summary>
    public bool Repeats { get; }

    /// <summary>Gets whether such a step can read the picture of another step, and not only what is below the layer.</summary>
    public bool RepeatsPicture { get; }

    /// <summary>Replaces some numbers.</summary>
    /// <param name="change">The change.</param>
    /// <param name="numbers">The numbers of the graph.</param>
    /// <returns>Whether the graph has its step.</returns>
    public bool TryApply(in FilterChange change, Span<double> numbers)
    {
        if (change.Step is not { } step || !_indices.TryGetValue(new(step), out var index))
        {
            return false;
        }
        change.Numbers.CopyTo(numbers[_nodes[index].FirstNumber..]);
        return true;
    }

    /// <summary>Gets the numbers of a step.</summary>
    /// <param name="node">The step.</param>
    /// <param name="numbers">The numbers of the graph.</param>
    public static ReadOnlySpan<double> GetNumbers(in FilterNode node, ReadOnlySpan<double> numbers) => numbers[node.FirstNumber..];

    /// <summary>Gets the standard deviations of a blur or of a shadow, in the space of the layer.</summary>
    /// <param name="node">The step.</param>
    /// <param name="numbers">The numbers of the graph.</param>
    public static SizeF64 GetDeviations(in FilterNode node, ReadOnlySpan<double> numbers)
    {
        numbers = numbers[(node.FirstNumber + (node.Kind == FilterNodeKind.DropShadow ? 2 : 0))..];
        return new(Math.Max(numbers[0], 0) * 0.5, Math.Max(numbers[1], 0) * 0.5);
    }

    /// <summary>Gets where something can be seen after the last step, in the space of the layer.</summary>
    /// <param name="source">Where the layer has something. It can be empty.</param>
    /// <param name="everything">The bounds of all that can be seen there, for a step that also gives a color to pixels without one.</param>
    /// <param name="numbers">The numbers of the graph.</param>
    public RectF64 GetBounds(RectF64 source, RectF64 everything, ReadOnlySpan<double> numbers)
    {
        var bounds = source;
        foreach (ref readonly var node in Nodes)
        {
            switch (node.Kind)
            {
                case FilterNodeKind.Blur:
                    bounds = Blur(bounds, GetDeviations(node, numbers));
                    break;
                case FilterNodeKind.ColorMatrix when new ColorMatrix(GetNumbers(node, numbers)[..ColorMatrix.Length]).FillsEmpty:
                    bounds = RectF64.Union(bounds, everything);
                    break;
                case FilterNodeKind.DropShadow:
                    var offset = new SizeF64(numbers[node.FirstNumber], numbers[node.FirstNumber + 1]);
                    bounds = bounds.IsEmpty ? bounds : RectF64.Union(bounds, Blur(bounds, GetDeviations(node, numbers)).Offset(offset));
                    break;
            }
        }
        return bounds;

        static RectF64 Blur(RectF64 bounds, SizeF64 deviations)
            => bounds.IsEmpty ? bounds : bounds.Inflate(new InsetsF64(deviations.Width * PictureLayerFilter.ReachOfBlur, deviations.Height * PictureLayerFilter.ReachOfBlur));
    }

    // Each step is only equal to itself.
    private readonly record struct StepKey(LayerFilter Step);
}
