// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;

namespace XenoAtom.Drawing;

/// <summary>Reads the changes that a layer made to the numbers and regions of its filters.</summary>
/// <remarks>Each changed value occurs once, even if a step is in both filters. A default reader is empty.</remarks>
public ref struct FilterChangeReader
{
    private readonly FilterGraph? _first;
    private readonly FilterGraph? _second;
    private readonly ReadOnlySpan<double> _firstNumbers;
    private readonly ReadOnlySpan<double> _secondNumbers;
    private bool _inSecond;
    private int _part;
    private FilterChange _current;

    internal FilterChangeReader(PictureContent content, PictureLayerFilter filter, PictureLayerFilter backdrop)
    {
        if (filter.HasGraph)
        {
            _first = content.GetFilterGraph(filter, out _firstNumbers);
        }
        if (backdrop.HasGraph)
        {
            _second = content.GetFilterGraph(backdrop, out _secondNumbers);
        }
    }

    /// <summary>Returns this reader so it can be used with <c>foreach</c>.</summary>
    public readonly FilterChangeReader GetEnumerator() => this;

    /// <summary>Gets the change at the current position.</summary>
    /// <exception cref="InvalidOperationException">The reader is before the first change or after the last.</exception>
    public readonly FilterChange Current => _current.Step is not null ? _current : throw new InvalidOperationException("There is no current filter change.");

    /// <summary>Moves to the next change, in order of the steps, first in the layer filter and then in its backdrop.</summary>
    /// <returns>Whether there is another change.</returns>
    public bool MoveNext()
    {
        if (!_inSecond)
        {
            if (_first is not null && Read(_first, _firstNumbers, null))
            {
                return true;
            }
            _inSecond = true;
            _part = 0;
        }
        if (_second is not null && Read(_second, _secondNumbers, _first))
        {
            return true;
        }
        _current = default;
        return false;
    }

    private bool Read(FilterGraph graph, ReadOnlySpan<double> numbers, FilterGraph? seen)
    {
        // A step has two parts that can change independently, its parameters and its region.
        while (_part < graph.Nodes.Length * 2)
        {
            ref readonly var node = ref graph.Nodes[_part / 2];
            var region = (_part++ & 1) != 0;
            var count = region ? (node.HasRegion ? 4 : 0) : node.Step.NumberCount;
            if (count == 0)
            {
                continue;
            }
            var start = region ? node.RegionNumber : node.FirstNumber;
            var values = numbers.Slice(start, count);
            if (!MemoryMarshal.AsBytes(values).SequenceEqual(MemoryMarshal.AsBytes(graph.Numbers.Slice(start, count)))
                && (seen is null || !seen.Contains(node.Step)))
            {
                _current = new FilterChange(node.Step, region, values);
                return true;
            }
        }
        return false;
    }
}
