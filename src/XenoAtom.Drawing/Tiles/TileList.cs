// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>The tiles of one or more shapes, one after the other.</summary>
internal sealed class TileList
{
    public UnsafeList<PathTile> Tiles = new();
    public UnsafeList<TileSpan> Spans = new();
    public UnsafeList<TileEdge> Edges = new();

    /// <summary>Gets how many bytes are in the lists.</summary>
    public long ListSize => (long)Unsafe.SizeOf<PathTile>() * Tiles.Count + (long)Unsafe.SizeOf<TileSpan>() * Spans.Count + (long)Unsafe.SizeOf<TileEdge>() * Edges.Count;

    public void Clear()
    {
        Tiles.Clear();
        Spans.Clear();
        Edges.Clear();
    }
}
