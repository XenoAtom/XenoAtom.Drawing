// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

// The graphs of the layers. A picture has the graph among its objects, and a copy of its numbers with the changes of the layer. So the steps never change, and
// a layer without a graph is not larger because of them.
public sealed partial class PictureRecorder
{
    /// <summary>Starts a layer whose <see cref="LayerOptions.Filter"/> gets other numbers.</summary>
    /// <remarks>
    /// The recorder copies the changes. So the same graph can move in each frame, and nothing is allocated. If several changes are for the same step, the last
    /// one counts.
    /// </remarks>
    /// <param name="options">How it is drawn.</param>
    /// <param name="changes">The new numbers of some steps. The others keep their own ones.</param>
    /// <returns>What ends the layer when it is disposed.</returns>
    /// <exception cref="ArgumentException">
    /// A change is for a step that the filter does not have, or the options have a <see cref="LayerOptions.Filter"/> and a short form of one.
    /// </exception>
    public RecordingScope Layer(in LayerOptions options, ReadOnlySpan<FilterChange> changes) => Layer(options, Matrix3x2F64.Identity, changes);

    // Writes the graph of a layer and its numbers. Returns false if one is not finite: then nothing of the layer is drawn.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryAddGraph(in LayerOptions options, ReadOnlySpan<FilterChange> changes, out PictureLayerFilter filter)
    {
        if (options.Blur != 0 || options.ColorMatrix is not null || options.TintColor is not null)
        {
            throw new ArgumentException($"A layer has a {nameof(LayerOptions.Filter)}, or its short form with {nameof(LayerOptions.Blur)}, {nameof(LayerOptions.ColorMatrix)} and {nameof(LayerOptions.TintColor)}, but not both.", nameof(options));
        }
        filter = new(0, 0, null) { IsLuminanceMask = options.IsLuminanceMask };
        if (options.Filter is null or { Kind: FilterNodeKind.Source })
        {
            return changes.IsEmpty ? true : throw CreateUnknownStep();
        }
        var graph = options.Filter.Graph;
        var (first, objects) = (_numbers.Count, _objects.Count);
        AddNumbers([AddObject(graph), 0, 0, 0, 0]);
        AddNumbers(graph.Numbers);
        var numbers = _numbers.AsSpan()[(first + PictureLayerFilter.LengthBeforeGraph)..];
        foreach (ref readonly var change in changes)
        {
            if (!graph.TryApply(change, numbers))
            {
                _numbers.UnsafeSetCount(first);
                _objects.AsSpan()[objects..].Clear();
                _objects.UnsafeSetCount(objects);
                throw CreateUnknownStep();
            }
        }
        filter = filter with { Matrix = ~first };
        foreach (var number in numbers)
        {
            if (!double.IsFinite(number))
            {
                return false;
            }
        }
        return true;

        static ArgumentException CreateUnknownStep() => new("A change is for a step that the filter of the layer does not have.", nameof(changes));
    }

    private ReadOnlySpan<double> GetNumbersOfGraph(in PictureLayerFilter filter, out FilterGraph graph)
    {
        var numbers = _numbers.AsSpan()[filter.FirstNumberOfGraph..];
        graph = (FilterGraph)_objects[(int)numbers[0]];
        return numbers.Slice(PictureLayerFilter.LengthBeforeGraph, graph.Numbers.Length);
    }

    // Where the finished layer can be seen if some bounds are the ones of its content.
    private RectF64 GetFilteredBounds(in OpenLayer layer, RectF64 bounds)
    {
        var filter = layer.Style.Filter;
        if (!filter.HasGraph)
        {
            return filter.GetBounds(bounds);
        }
        var numbers = GetNumbersOfGraph(filter, out var graph);
        return graph.GetBounds(bounds, layer.Everything, numbers);
    }

    // Remembers it for those who draw the picture.
    private void SetOuterBounds(in PictureLayerFilter filter, RectF64 bounds)
    {
        var numbers = _numbers.AsSpan()[(filter.FirstNumberOfGraph + 1)..];
        (numbers[0], numbers[1], numbers[2], numbers[3]) = (bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
    }
}
