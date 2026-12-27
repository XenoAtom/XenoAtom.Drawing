// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Makes one shape of several, whose tiles lie on the same grid. It covers what one of them covers.</summary>
/// <remarks>
/// <para>
/// A tile that belongs to a single shape keeps its edges if its fill rule matches the clip. A shape that covers the whole tile
/// adds it to a <see cref="TileSpan"/>. The other tiles store pixel coverage. Where edges meet, samples estimate the overlap.
/// </para>
/// <para>Shapes with a common edge have no sample in common. A narrow strip can fall between samples.</para>
/// </remarks>
internal sealed class TileJoiner
{
    private const int PixelCount = TileBuilder.TileSize * TileBuilder.TileSize;

    private readonly TileList _parts = new();

    // For each tile and each span of the parts, from the highest bits: its row (16), its column (16) and its index (32). The lowest bit of a tile says
    // whether its rule is FillRule.EvenOdd.
    private UnsafeList<ulong> _tiles = new();
    private UnsafeList<ulong> _spans = new();
    private long _listSize;

    /// <summary>Gets what the tiles of the next shape are added to. <see cref="TryEndShape"/> follows.</summary>
    public TileList Parts => _parts;

    /// <summary>Starts with no shape.</summary>
    public void Begin()
    {
        _listSize = Math.Max(_listSize, _parts.ListSize + sizeof(ulong) * ((long)_tiles.Count + _spans.Count));
        _parts.Clear();
        _tiles.Clear();
        _spans.Clear();
    }

    /// <summary>Ends a shape whose tiles were added to the <see cref="Parts"/>.</summary>
    /// <param name="fillRule">What is inside of it.</param>
    /// <returns><c>false</c> if all shapes together have more edges than a <see cref="TileBuilder"/> gives to one.</returns>
    public bool TryEndShape(FillRule fillRule)
    {
        if (Math.Max(_parts.Edges.Count, Math.Max(_parts.Tiles.Count, _parts.Spans.Count)) > TileBuilder.MaxEdges)
        {
            return false;
        }
        for (var i = _tiles.Count; i < _parts.Tiles.Count; i++)
        {
            ref readonly var tile = ref _parts.Tiles.UnsafeGetRefAt(i);
            _tiles.Add((ulong)GetCell(tile.Row, tile.Column) << 32 | (uint)i << 1 | (fillRule == FillRule.EvenOdd ? 1u : 0));
        }
        for (var i = _spans.Count; i < _parts.Spans.Count; i++)
        {
            ref readonly var span = ref _parts.Spans.UnsafeGetRefAt(i);
            _spans.Add((ulong)GetCell(span.Row, span.Column) << 32 | (uint)i);
        }
        return true;
    }

    // Grows from left to right, and then from row to row.
    private static uint GetCell(int row, int column) => (uint)row << 16 | (uint)column;

    /// <summary>Adds the tiles of all shapes together to a list, row by row.</summary>
    /// <param name="fillRule">The rule of all tiles that have edges.</param>
    /// <param name="result">The list.</param>
    /// <param name="cancellation">How to stop joining a large clip.</param>
    public void Join(FillRule fillRule, TileList result, FrameCancellation? cancellation = null)
    {
        var first = result.Spans.Count;
        _spans.AsSpan().SortNumbers(cancellation);
        var count = 0;
        foreach (var key in _spans.AsSpan())
        {
            if ((++count & (FrameCancellation.Interval - 1)) == 0)
            {
                cancellation?.Check();
            }
            var span = _parts.Spans[(int)(uint)key];
            if (result.Spans.Count > first)
            {
                ref var last = ref result.Spans.UnsafeGetRefAt(result.Spans.Count - 1);
                if (last.Row == span.Row && span.Column <= last.Column + last.Width)
                {
                    last = new(last.Column, last.Row, Math.Max(last.Width, span.Column + span.Width - last.Column));
                    continue;
                }
            }
            result.Spans.Add(span);
        }

        var spans = result.Spans.AsSpan()[first..];
        var tiles = _tiles.AsSpan();
        tiles.SortNumbers(cancellation);
        int end;
        for (var i = 0; i < tiles.Length; i = end)
        {
            if ((++count & 255) == 0)
            {
                cancellation?.Check();
            }
            var cell = (uint)(tiles[i] >> 32);
            end = i + 1;
            while (end < tiles.Length && (uint)(tiles[end] >> 32) == cell)
            {
                end++;
            }
            while (!spans.IsEmpty && GetCell(spans[0].Row, spans[0].Column + spans[0].Width - 1) < cell)
            {
                spans = spans[1..];
            }
            if (spans.IsEmpty || GetCell(spans[0].Row, spans[0].Column) > cell)
            {
                AddTile(tiles[i..end], fillRule, result, cancellation);
            }
        }
    }

    // Adds the tile that the shapes have in a cell.
    private void AddTile(ReadOnlySpan<ulong> keys, FillRule fillRule, TileList result, FrameCancellation? cancellation)
    {
        ref readonly var tile = ref GetTile(keys[0], out var tileRule);
        var firstEdge = result.Edges.Count;
        var hasCoverage = (tile.Flags & TileFlags.HasCoverage) != 0;
        if (keys.Length == 1 && (hasCoverage || tileRule == fillRule))
        {
            var edges = _parts.Edges.AsSpan().Slice(tile.FirstEdge, hasCoverage ? TileCoverage.EdgesPerTile : tile.EdgeCount);
            result.Edges.UnsafeSetCount(firstEdge + edges.Length);
            edges.CopyTo(result.Edges.AsSpan()[firstEdge..]);
            result.Tiles.Add(new(tile.Column, tile.Row, tile.Winding, tile.Flags, firstEdge, tile.EdgeCount, tile.Box));
            return;
        }
        result.Edges.UnsafeSetCount(firstEdge + TileCoverage.EdgesPerTile);
        JoinPixels(keys, MemoryMarshal.AsBytes(result.Edges.AsSpan()[firstEdge..]), cancellation);
        result.Tiles.Add(new(tile.Column, tile.Row, 0, TileFlags.HasCoverage, firstEdge, 0, TileBox.All));
    }

    private ref readonly PathTile GetTile(ulong key, out FillRule fillRule)
    {
        fillRule = (key & 1) != 0 ? FillRule.EvenOdd : FillRule.NonZero;
        return ref _parts.Tiles.UnsafeGetRefAt((int)((uint)key >> 1));
    }

    [SkipLocalsInit]
    private void JoinPixels(ReadOnlySpan<ulong> keys, Span<byte> coverage, FrameCancellation? cancellation)
    {
        Span<ushort> masks = stackalloc ushort[PixelCount], nextMasks = stackalloc ushort[PixelCount];
        Span<byte> next = stackalloc byte[PixelCount];
        // Join the sampled shapes first, so that a dense shape elsewhere in the tile cannot open a seam between them.
        var (hasSamples, hasCoverage) = (false, false);
        var count = 0;
        foreach (var key in keys)
        {
            if ((++count & 255) == 0)
            {
                cancellation?.Check();
            }
            ref readonly var tile = ref GetTile(key, out var fillRule);
            if ((tile.Flags & TileFlags.HasCoverage) != 0)
            {
                hasCoverage = true;
                continue;
            }
            var edges = _parts.Edges.AsSpan().Slice(tile.FirstEdge, tile.EdgeCount);
            TileCoverage.Compute(edges, tile.Winding, fillRule, tile.Flags, hasSamples ? next : coverage);
            TileCoverage.GetMasks(edges, tile.Winding, fillRule, hasSamples ? nextMasks : masks);
            if (!hasSamples)
            {
                hasSamples = true;
                continue;
            }
            for (var i = 0; i < PixelCount; i++)
            {
                if (next[i] != 0 && coverage[i] != byte.MaxValue)
                {
                    coverage[i] = Join(coverage[i], next[i], masks[i], nextMasks[i]);
                }
                masks[i] |= nextMasks[i];
            }
        }
        if (!hasCoverage)
        {
            return;
        }
        if (!hasSamples)
        {
            coverage.Clear();
        }
        foreach (var key in keys)
        {
            if ((++count & 255) == 0)
            {
                cancellation?.Check();
            }
            ref readonly var tile = ref GetTile(key, out _);
            if ((tile.Flags & TileFlags.HasCoverage) == 0)
            {
                continue;
            }
            // Without samples, estimate the overlap by the product of the coverages.
            var pixels = MemoryMarshal.AsBytes(_parts.Edges.AsSpan().Slice(tile.FirstEdge, TileCoverage.EdgesPerTile));
            for (var i = 0; i < PixelCount; i++)
            {
                coverage[i] = (byte)(coverage[i] + pixels[i] - (coverage[i] * pixels[i] + 127) / 255);
            }
        }
    }

    // How much of a pixel two shapes cover together. If one of them has samples, but no one is in both, they are beside each other, such as at a common edge.
    private static byte Join(byte first, byte second, ushort firstMask, ushort secondMask)
    {
        if (first == 0 || second == byte.MaxValue)
        {
            return second;
        }
        const float scale = 1f / byte.MaxValue;
        var common = (firstMask & secondMask) == 0 && (firstMask | secondMask) != 0 ? 0 : PixelCoverage.GetIntersection(first * scale, second * scale, firstMask, secondMask);
        return (byte)Math.Min(first + second - common * byte.MaxValue + 0.5f, byte.MaxValue);
    }

    /// <inheritdoc cref="TileBuilder.TakeListSize"/>
    public long TakeListSize()
    {
        Begin();
        var size = _listSize;
        _listSize = 0;
        return size;
    }
}
