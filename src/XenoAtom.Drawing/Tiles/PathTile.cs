// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;

namespace XenoAtom.Drawing;

/// <summary>A line in a tile, from one point to another, in units of 1/2048 of a pixel from the upper left corner of the tile.</summary>
/// <remarks>
/// The numbers go from 0 to 32768, both included, so a point can be on each side of the tile. The memory is what a shader reads: two numbers
/// with 32 bits, each with x in its lower half.
/// </remarks>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal readonly struct TileEdge(ushort x0, ushort y0, ushort x1, ushort y1)
{
    public readonly ushort X0 = x0;
    public readonly ushort Y0 = y0;
    public readonly ushort X1 = x1;
    public readonly ushort Y1 = y1;
}

/// <summary>What a shader needs to know about a tile beside its place and its edges.</summary>
[Flags]
internal enum TileFlags : ushort
{
    None = 0,

    /// <summary>
    /// Contours may overlap in this tile. A pixel with several edges needs a look at its samples: the area alone could count a place twice.
    /// </summary>
    MayOverlap = 1,

    /// <summary>In place of its edges, the tile has the coverage of its pixels: 256 bytes, row by row.</summary>
    HasCoverage = 2,
}

/// <summary>A tile of 16 × 16 pixels that an outline touches.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal readonly struct PathTile(int column, int row, int winding, TileFlags flags, int firstEdge, int edgeCount, TileBox box)
{
    /// <summary>The place, counted in tiles from the origin of the shape.</summary>
    public readonly ushort Column = (ushort)column;

    /// <inheritdoc cref="Column"/>
    public readonly ushort Row = (ushort)row;

    /// <summary>The winding number in the upper left corner.</summary>
    public readonly short Winding = (short)winding;

    public readonly TileFlags Flags = flags;

    /// <summary>The index of the first edge. With <see cref="TileFlags.HasCoverage"/>, the bytes are in the place of 32 edges.</summary>
    public readonly int FirstEdge = firstEdge;

    public readonly ushort EdgeCount = (ushort)edgeCount;

    /// <summary>Nothing outside of these pixels is inside of the shape.</summary>
    public readonly TileBox Box = box;
}

/// <summary>Some rows and columns of the pixels of a tile, in 16 bits: the first column, the first row, the last column and the last row.</summary>
internal readonly struct TileBox(int left, int top, int lastColumn, int lastRow)
{
    /// <summary>Four bits for each number, from the lowest one.</summary>
    public readonly ushort Value = (ushort)(left | (top << 4) | (lastColumn << 8) | (lastRow << 12));

    /// <summary>Gets all pixels of a tile.</summary>
    public static TileBox All => new(0, 0, TileBuilder.TileSize - 1, TileBuilder.TileSize - 1);

    public int Left => Value & 15;

    public int Top => (Value >> 4) & 15;

    public int LastColumn => (Value >> 8) & 15;

    public int LastRow => Value >> 12;
}

/// <summary>Tiles beside each other that are completely inside of the shape.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal readonly struct TileSpan(int column, int row, int width)
{
    /// <summary>The place of the first tile, counted in tiles from the origin of the shape.</summary>
    public readonly ushort Column = (ushort)column;

    /// <inheritdoc cref="Column"/>
    public readonly ushort Row = (ushort)row;

    /// <summary>The number of tiles.</summary>
    public readonly int Width = width;
}
