// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Makes tiles of an outline whose edges are sharp: the middle of a pixel decides whether all of the pixel is inside.</summary>
/// <remarks>
/// <para>
/// A middle on an edge belongs to the shape at the left of the edge or above it. So a pixel is in exactly one of two shapes with a common edge.
/// </para>
/// <para>
/// The points are in pixels of the target and not of the tiles, and each line is computed from its upper to its lower end. So both shapes compute the same
/// place, wherever their tiles begin and in whichever direction their outlines go.
/// </para>
/// </remarks>
/// <seealso cref="SharpEdges"/>
internal sealed class SharpTileBuilder : ILineSink
{
    /// <summary>The largest number of rows that all lines cross together.</summary>
    public const int MaxCrossings = 1 << 22;

    private const int TileSize = TileBuilder.TileSize;

    // Where a line crosses the middle of a row, from the highest bits: the row (32), the first column at the right of it (31), and whether it goes down.
    private UnsafeList<ulong> _crossings = new();

    // The pixels of one row of tiles that are inside: 16 bits for each row of each tile.
    private UnsafeList<ushort> _masks = new();
    private int _firstTile;
    private int _lastTile;

    // The pixels that can be inside, and how many of them are at the left of these and above them in the first tile.
    private Rect32 _pixels;
    private Size32 _margin;
    private PointF64 _start;
    private PointF64 _last;
    private bool _isTooLarge;
    private long _listSize;

    /// <summary>Starts a shape.</summary>
    /// <param name="origin">The pixel in the upper left corner of the first tile.</param>
    /// <param name="columns">How many columns of tiles there are.</param>
    /// <param name="pixels">The pixels that can be inside. All of them are in the tiles.</param>
    public void Begin(Point32 origin, int columns, Rect32 pixels)
    {
        (_pixels, _margin) = (pixels, new(pixels.Left - origin.X, pixels.Top - origin.Y));
        _crossings.Clear();
        _isTooLarge = false;
        _masks.Clear();
        _masks.UnsafeSetCount(columns * TileSize);
        _masks.AsSpan().Clear();
        (_firstTile, _lastTile) = (columns, -1);
    }

    /// <inheritdoc />
    public void BeginContour(PointF64 start) => (_start, _last) = (start, start);

    /// <inheritdoc />
    public void AddLines(scoped ReadOnlySpan<PointF64> points)
    {
        foreach (var point in points)
        {
            AddLine(_last, point);
            _last = point;
        }
    }

    /// <inheritdoc />
    public void EndContour(bool isClosed) => AddLine(_last, _start);

    private void AddLine(PointF64 from, PointF64 to)
    {
        var goesDown = from.Y < to.Y;
        var (top, bottom) = goesDown ? (from, to) : (to, from);
        var firstRow = Math.Max(SharpEdges.RoundY(top.Y), _pixels.Top);
        var endRow = Math.Min(SharpEdges.RoundY(bottom.Y), _pixels.Bottom);
        if (!(firstRow < endRow) || _isTooLarge)
        {
            return;
        }
        if (_crossings.Count + (endRow - firstRow) > MaxCrossings)
        {
            _isTooLarge = true;
            return;
        }

        var (width, height) = (bottom.X - top.X, bottom.Y - top.Y);
        if (!double.IsFinite(width) || !double.IsFinite(height))
        {
            width = bottom.X * 0.5 - top.X * 0.5;
            height = bottom.Y * 0.5 - top.Y * 0.5;
        }
        var slope = width / height;
        for (var row = (int)firstRow; row < (int)endRow; row++)
        {
            // RoundY already chose the rows. Moving the crossing up as well can change its column on a shallow line.
            var middle = row + 0.5;
            var column = SharpEdges.RoundX(middle >= bottom.Y ? bottom.X : top.X + (middle - top.Y) * slope);
            if (column < _pixels.Right)
            {
                var index = (int)Math.Max(column, _pixels.Left) - _pixels.Left + _margin.Width; // What is at the left of all pixels still counts for them
                _crossings.Add((ulong)(row - _pixels.Top + _margin.Height) << 32 | (uint)index << 1 | (goesDown ? 1u : 0));
            }
        }
    }

    /// <summary>Ends the shape and gives its tiles, row by row.</summary>
    /// <param name="fillRule">What is inside.</param>
    /// <param name="result">What gets the tiles, after the ones that it already has.</param>
    /// <param name="cancellation">How to stop a long sort.</param>
    /// <returns><c>false</c> if the lines cross too many rows. There are no tiles then.</returns>
    public bool End(FillRule fillRule, TileList result, FrameCancellation? cancellation = null)
    {
        _listSize = Math.Max(_listSize, sizeof(ulong) * (long)_crossings.Count + sizeof(ushort) * (long)_masks.Count);
        if (_isTooLarge)
        {
            return false;
        }

        var insideMask = fillRule == FillRule.EvenOdd ? 1 : -1;
        var crossings = _crossings.AsSpan();
        crossings.SortNumbers(cancellation);
        var tileRow = 0;
        for (var i = 0; i < crossings.Length;)
        {
            var row = (int)(crossings[i] >> 32);
            if (row / TileSize != tileRow)
            {
                // A single pair of crossings can fill the whole width.
                cancellation?.Check();
                AddTiles(tileRow, result);
                tileRow = row / TileSize;
            }

            var (winding, start) = (0, 0);
            for (; i < crossings.Length && (int)(crossings[i] >> 32) == row; i++)
            {
                if ((i & (FrameCancellation.Interval - 1)) == FrameCancellation.Interval - 1)
                {
                    cancellation?.Check();
                }
                var column = (int)((uint)crossings[i] >> 1);
                var wasInside = (winding & insideMask) != 0;
                winding += (crossings[i] & 1) != 0 ? 1 : -1;
                if (wasInside)
                {
                    AddPixels(row % TileSize, start, column);
                }
                start = column;
            }
            if ((winding & insideMask) != 0)
            {
                AddPixels(row % TileSize, start, _pixels.Width + _margin.Width); // The other side is at the right of all pixels
            }
        }
        AddTiles(tileRow, result);
        return true;
    }

    private void AddPixels(int row, int start, int end)
    {
        if (start >= end)
        {
            return;
        }
        var (first, last) = (start / TileSize, (end - 1) / TileSize);
        var masks = _masks.AsSpan();
        for (var tile = first; tile <= last; tile++)
        {
            var mask = 0xFFFF;
            if (tile == first)
            {
                mask &= 0xFFFF << (start % TileSize);
            }
            if (tile == last)
            {
                mask &= 0xFFFF >> (TileSize - 1 - (end - 1) % TileSize);
            }
            masks[tile * TileSize + row] |= (ushort)mask;
        }
        (_firstTile, _lastTile) = (Math.Min(_firstTile, first), Math.Max(_lastTile, last));
    }

    // Gives one row of tiles, and starts the next one.
    private void AddTiles(int row, TileList result)
    {
        if (_lastTile < _firstTile)
        {
            return;
        }
        var masks = _masks.AsSpan().Slice(_firstTile * TileSize, (_lastTile - _firstTile + 1) * TileSize);
        var spanStart = -1;
        for (var i = 0; i < masks.Length; i += TileSize)
        {
            var column = _firstTile + i / TileSize;
            var rows = Vector256.Create<ushort>(masks.Slice(i, TileSize));
            var isFull = rows == Vector256<ushort>.AllBitsSet;
            if (isFull && spanStart < 0)
            {
                spanStart = column;
            }
            else if (!isFull && spanStart >= 0)
            {
                result.Spans.Add(new(spanStart, row, column - spanStart));
                spanStart = -1;
            }
            if (!isFull && rows != Vector256<ushort>.Zero)
            {
                var firstEdge = result.Edges.Count;
                result.Edges.UnsafeSetCount(firstEdge + TileCoverage.EdgesPerTile);
                WriteCoverage(masks.Slice(i, TileSize), MemoryMarshal.AsBytes(result.Edges.AsSpan()[firstEdge..]));
                result.Tiles.Add(new(column, row, 0, TileFlags.HasCoverage, firstEdge, 0, TileBox.All));
            }
        }
        if (spanStart >= 0)
        {
            result.Spans.Add(new(spanStart, row, _lastTile + 1 - spanStart));
        }
        masks.Clear();
        (_firstTile, _lastTile) = (_masks.Count / TileSize, -1);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteCoverage(ReadOnlySpan<ushort> masks, Span<byte> coverage)
    {
        var bits = Vector128.Create(0x8040201008040201UL).AsByte();
        for (var row = 0; row < TileSize; row++)
        {
            var mask = masks[row];
            var pixels = Vector128.Create(Vector64.Create((byte)mask), Vector64.Create((byte)(mask >> 8)));
            Vector128.Equals(pixels & bits, bits).CopyTo(coverage[(row * TileSize)..]);
        }
    }

    /// <inheritdoc cref="TileBuilder.TakeListSize" />
    public long TakeListSize()
    {
        var size = _listSize;
        _listSize = 0;
        return size;
    }
}
