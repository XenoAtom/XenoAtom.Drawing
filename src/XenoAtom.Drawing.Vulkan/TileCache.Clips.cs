// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>What a clip shows of a tile. The shader has the same numbers.</summary>
internal enum ClipCell : byte
{
    /// <summary>Nothing.</summary>
    Hidden = 0,

    /// <summary>Everything.</summary>
    Inside = 1,

    /// <summary>A part, which the edges of the tile say.</summary>
    Edges = 2,

    /// <summary>A part, for which the tile has the coverage of its pixels.</summary>
    Coverage = 3,
}

// The tiles of clips. A pixel must find the tile of its clip, so they have a grid with a cell for each tile. For the shader, the grid follows the
// edges in their buffer: first its size, then the cells. So it goes to the GPU once, moves with the edges, and counts like them.
internal sealed partial class TileCache
{
    // As many as 128 clips over a whole target in 4K, or 32 MB in the buffer.
    private const int MaxNewCells = 1 << 22;

    private UnsafeList<ClipCell> _cells = new();
    private int _newCells;

    /// <summary>Gets the tiles of a path that is a clip.</summary>
    /// <param name="path">The path.</param>
    /// <param name="fillRule">What is inside.</param>
    /// <param name="placement">Where it is.</param>
    /// <returns>The index of the tiles, until <see cref="Compact"/> or <see cref="Clear"/>.</returns>
    [SkipLocalsInit]
    public int GetClipTiles(in PicturePath path, FillRule fillRule, in TilePlacement placement)
    {
        var isNew = true;
        var index = path.Object is { } key
            ? Find(ref _paths, new(key, fillRule, null, placement, isClip: true), placement, out isNew)
            : AddEntry(placement.GetRegion(isKept: false), isTemporary: true);
        if (isNew)
        {
            ref var tiles = ref this[index];
            tiles.Job = _batch.Add(path, fillRule, null, placement.Matrix, tiles.Region);
            tiles.IsEvenOdd = fillRule == FillRule.EvenOdd;
            tiles.IsClip = true;
        }
        return index;
    }

    /// <summary>Gets the tiles of a clip with several paths, which only this frame has.</summary>
    /// <param name="content">The picture.</param>
    /// <param name="clip">The clip.</param>
    /// <param name="placement">Where the picture is.</param>
    /// <param name="isSharp">Whether it has sharp edges.</param>
    /// <returns>The index of the tiles, until <see cref="Compact"/> or <see cref="Clear"/>.</returns>
    [SkipLocalsInit]
    public int GetClipTiles(in PictureContent content, in PictureClip clip, in TilePlacement placement, bool isSharp)
    {
        var index = AddEntry(placement.GetRegion(isKept: false), isTemporary: true);
        ref var tiles = ref this[index];
        tiles.Job = _batch.Add(content, clip, placement.Matrix, tiles.Region);
        if (isSharp)
        {
            _batch.MakeSharp(tiles.Job);
        }
        tiles.IsEvenOdd = clip.FillRule == FillRule.EvenOdd;
        tiles.IsClip = true;
        return index;
    }

    /// <summary>Gets the tiles of a rounded rectangle that is a clip.</summary>
    /// <param name="content">The picture.</param>
    /// <param name="command">A command that would fill it.</param>
    /// <param name="placement">Where it is.</param>
    /// <returns>The index of the tiles, until <see cref="Compact"/> or <see cref="Clear"/>.</returns>
    [SkipLocalsInit]
    public int GetClipTiles(in PictureContent content, in PictureCommand command, in TilePlacement placement)
    {
        var index = Find(ref _shapes, new(content, command, new(null, FillRule.NonZero, null, placement, isClip: true)), placement, out var isNew);
        if (isNew)
        {
            ref var tiles = ref this[index];
            tiles.Job = _batch.Add(content, command, placement.Matrix, tiles.Region);
            tiles.IsClip = true;
        }
        return index;
    }

    /// <summary>Gets the grid of a clip, row by row.</summary>
    public ReadOnlySpan<ClipCell> GetCells(in CachedTiles tiles) => _cells.AsSpan().Slice(tiles.FirstCell, tiles.GridSize.Width * tiles.GridSize.Height);

    // Finds the size of the grid, and returns how many edges would need as much place. If there are too many cells, no place is enough.
    private long MeasureGrid(ref CachedTiles tiles, in TileBatchResult result)
    {
        int columns = 0, rows = 0;
        foreach (ref readonly var span in result.Spans)
        {
            (columns, rows) = (Math.Max(columns, span.Column + span.Width), Math.Max(rows, span.Row + 1));
        }
        foreach (ref readonly var tile in result.Tiles)
        {
            (columns, rows) = (Math.Max(columns, tile.Column + 1), Math.Max(rows, tile.Row + 1));
        }
        var count = (long)columns * rows;
        if (count > MaxNewCells - _newCells)
        {
            return int.MaxValue;
        }
        tiles.GridSize = new(columns, rows);
        return count + 1;
    }

    private void AddGrid(ref CachedTiles tiles)
    {
        const int size = TileBuilder.TileSize;
        var (columns, count) = (tiles.GridSize.Width, tiles.GridSize.Width * tiles.GridSize.Height);
        tiles.FirstCell = _cells.Count;
        _newCells += count;
        _cells.UnsafeSetCount(tiles.FirstCell + count);
        var cells = _cells.AsSpan()[tiles.FirstCell..];
        cells.Clear();

        // The edges of a tile are found by the distance from the grid back to them, which stays the same when both move.
        var (edgeCount, first) = (tiles.EdgeCount, _newEdges.Count);
        _newEdges.UnsafeSetCount(first + 1 + count);
        var grid = MemoryMarshal.Cast<TileEdge, GridCell>(_newEdges.AsSpan()[first..]);
        grid[0] = new((uint)columns, (uint)tiles.GridSize.Height);
        grid = grid[1..];
        grid.Clear();
        tiles.EdgeCount += 1 + count;

        foreach (ref readonly var solid in GetSolids(tiles))
        {
            var (place, width) = (GetPlace(solid), (int)(solid.Data & 0xFFFF) / size);
            cells.Slice(place, width).Fill(ClipCell.Inside);
            grid.Slice(place, width).Fill(new(0, (uint)ClipCell.Inside));
        }
        foreach (ref readonly var tile in _instances.AsSpan().Slice(tiles.FirstInstance + tiles.SolidCount, tiles.TileCount))
        {
            var place = GetPlace(tile);
            cells[place] = tile.Draw >> 24 == (uint)GpuInstanceKind.Coverage ? ClipCell.Coverage : ClipCell.Edges;
            grid[place] = new(tile.Data, ((uint)edgeCount - tile.First) << 2 | (uint)cells[place]);
        }

        int GetPlace(in GpuInstance instance) => (int)(instance.Place >> 16) / size * columns + (int)(instance.Place & 0xFFFF) / size;
    }

    // The data of a tile, then its kind (2 bits) and the distance to its first edge (30 bits).
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct GridCell(uint data, uint place)
    {
        public readonly uint Data = data;
        public readonly uint Place = place;
    }
}
