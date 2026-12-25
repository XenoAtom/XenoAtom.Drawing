// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>The tiles of one or more shapes, one after the other.</summary>
internal sealed class TileList
{
    public UnsafeList<PathTile> Tiles = new();
    public UnsafeList<TileSpan> Spans = new();
    public UnsafeList<TileEdge> Edges = new();

    public void Clear()
    {
        Tiles.Clear();
        Spans.Clear();
        Edges.Clear();
    }
}
