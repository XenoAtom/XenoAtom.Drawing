// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

// The graphs of the layers. A picture has the graph among its objects, and a copy of its numbers with the changes of the layer. So the steps never change, and
// a layer without a graph is not larger because of them.
public sealed partial class PictureRecorder
{
    /// <summary>Starts a layer whose filters get other numbers.</summary>
    /// <remarks>
    /// The recorder copies the changes. So the same graph can move in each frame, and nothing is allocated. If several changes are for the same step, the last
    /// one counts. A step that is in the <see cref="LayerOptions.Filter"/> and in the <see cref="LayerOptions.BackdropFilter"/> changes in both.
    /// </remarks>
    /// <param name="options">How it is drawn.</param>
    /// <param name="changes">The new numbers of some steps. The others keep their own ones.</param>
    /// <returns>What ends the layer when it is disposed.</returns>
    /// <exception cref="ArgumentException">
    /// A change is for a step that no filter of the layer has, or the options have a <see cref="LayerOptions.Filter"/> and a short form of one, or a
    /// <see cref="LayerOptions.BackdropFilter"/> without a <see cref="LayerOptions.BackdropArea"/>.
    /// </exception>
    public RecordingScope Layer(in LayerOptions options, ReadOnlySpan<FilterChange> changes) => Layer(options, Matrix3x2F64.Identity, changes);

    // Writes the graphs of a layer and their numbers. Returns false if one is not finite: then nothing of the layer is drawn.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryAddGraphs(in LayerOptions options, ReadOnlySpan<FilterChange> changes, out PictureLayerFilter filter, out PictureLayerFilter filterBelow)
    {
        if (options.Filter is not null && (options.Blur != 0 || options.ColorMatrix is not null || options.TintColor is not null))
        {
            throw new ArgumentException($"A layer has a {nameof(LayerOptions.Filter)}, or its short form with {nameof(LayerOptions.Blur)}, {nameof(LayerOptions.ColorMatrix)} and {nameof(LayerOptions.TintColor)}, but not both.", nameof(options));
        }
        if (options.BackdropFilter is not null && options.BackdropArea is null)
        {
            throw new ArgumentException($"A {nameof(LayerOptions.BackdropFilter)} needs a {nameof(LayerOptions.BackdropArea)}.", nameof(options));
        }
        var (numbers, objects) = (_numbers.Count, _objects.Count);
        var isVisible = TryAddShortFilter(options, out filter);
        filter = options.Filter is null ? filter : new(0, AddGraph(options.Filter), null) { IsLuminanceMask = options.IsLuminanceMask };
        filterBelow = new(0, AddGraph(options.BackdropFilter), null);
        foreach (ref readonly var change in changes)
        {
            if (!(TryApply(filter, change) | TryApply(filterBelow, change))) // The same step can be in both
            {
                _numbers.UnsafeSetCount(numbers);
                _objects.AsSpan()[objects..].Clear();
                _objects.UnsafeSetCount(objects);
                throw new ArgumentException("A change is for a step that no filter of the layer has.", nameof(changes));
            }
        }
        return isVisible && IsFinite(filter) && IsFinite(filterBelow) && TryAddPictures(filter) && TryAddPictures(filterBelow);
    }

    // Returns what stands for it in a PictureLayerFilter: 0 if it changes nothing.
    private int AddGraph(LayerFilter? last)
    {
        if (last is null or { Kind: FilterNodeKind.Source })
        {
            return 0;
        }
        var first = _numbers.Count;
        AddNumbers([AddObject(last.Graph), 0, 0, 0, 0]);
        AddNumbers(last.Graph.Numbers);
        return ~first;
    }

    // The steps can draw pictures. Returns false if one of them is too deep.
    private bool TryAddPictures(in PictureLayerFilter filter)
    {
        if (!filter.HasGraph)
        {
            return true;
        }
        GetNumbersOfGraph(filter, out var graph);
        var isInLimits = graph.DepthOfPictures < Picture.MaxDepth;
        _effects |= isInLimits ? graph.EffectsOfPictures & PictureEffects.LacksPicture : PictureEffects.LacksPicture;
        if (isInLimits && graph.DepthOfPictures > 0)
        {
            _depth = Math.Max(_depth, graph.DepthOfPictures + 1);
            _hasImages |= graph.HasImages;
            _hasLiveImages |= graph.HasLiveImages;
        }
        return isInLimits;
    }

    private bool TryApply(in PictureLayerFilter filter, in FilterChange change)
    {
        if (!filter.HasGraph)
        {
            return false;
        }
        var numbers = GetNumbersOfGraph(filter, out var graph);
        return graph.TryApply(change, numbers);
    }

    private bool IsFinite(in PictureLayerFilter filter)
    {
        if (filter.HasGraph)
        {
            var numbers = GetNumbersOfGraph(filter, out var graph);
            foreach (var number in numbers)
            {
                if (!double.IsFinite(number))
                {
                    return false;
                }
            }
            return graph.IsFinite;
        }
        return true;
    }

    // Where the steps give a color to pixels that have none. This is empty for most filters.
    private RectF64 GetFilledBounds(in PictureLayerFilter filter, RectF64 everything)
    {
        var numbers = GetNumbersOfGraph(filter, out var graph);
        return graph.GetBounds(default, everything, numbers);
    }

    // A step can also repeat what the layer has drawn, or count pixels whose size nobody knows here. As for a step that gives a color to all pixels, the content then
    // covers all that can be seen.
    private void AddTransparentAround(in OpenLayer layer)
    {
        var everywhere = new RectF64(double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity);
        var numbers = GetNumbersOfGraph(layer.Style.Filter, out var graph);
        if (graph.CanBeEndless && !_bounds.IsEmpty && graph.GetBounds(OuterBounds, everywhere, numbers) is { IsFinite: false } bounds)
        {
            _clip = 0;
            AddTransparent(RectF64.Intersect(bounds, layer.Everything));
        }
    }

    private Span<double> GetNumbersOfGraph(in PictureLayerFilter filter, out FilterGraph graph)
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
