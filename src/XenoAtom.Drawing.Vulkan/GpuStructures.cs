// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>What an instance draws. The shaders have the same numbers.</summary>
internal enum GpuInstanceKind : uint
{
    /// <summary>A rectangle of whole pixels that is completely inside of its shape.</summary>
    Solid = 0,

    /// <summary>A tile with its edges.</summary>
    Edges = 1,

    /// <summary>A tile with the coverage of its pixels.</summary>
    Coverage = 2,
}

/// <summary>A quad: a rectangle, a tile or a shape.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GpuInstance
{
    /// <summary>The largest number of draws in a frame.</summary>
    public const int MaxDraws = 1 << 24;

    /// <summary>The upper left corner in pixels from the origin of the draw: x, and y in the upper 16 bits.</summary>
    public readonly uint Place;

    /// <summary>The size of a rectangle, or of a tile the winding number (16 bits), the number of edges (8) and the flags (8).</summary>
    public readonly uint Data;

    /// <summary>The first edge.</summary>
    public readonly uint First;

    /// <summary>The draw (24 bits) and the kind (8).</summary>
    public readonly uint Draw;

    private GpuInstance(uint place, uint data, uint first, uint draw)
    {
        Place = place;
        Data = data;
        First = first;
        Draw = draw;
    }

    public static GpuInstance CreateSolid(int x, int y, int width, int height, int draw)
        => new((uint)x | ((uint)y << 16), (uint)width | ((uint)height << 16), 0, (uint)draw);

    public static GpuInstance CreateTile(in PathTile tile, FillRule fillRule, int firstEdge, int draw)
    {
        const int size = TileBuilder.TileSize;
        var hasCoverage = (tile.Flags & TileFlags.HasCoverage) != 0;
        var flags = (uint)(tile.Flags & TileFlags.MayOverlap) | (fillRule == FillRule.EvenOdd ? 2u : 0);
        var kind = hasCoverage ? GpuInstanceKind.Coverage : GpuInstanceKind.Edges;
        return new(
            (uint)tile.Column * size | ((uint)tile.Row * size << 16),
            (ushort)tile.Winding | ((uint)tile.EdgeCount << 16) | (flags << 24),
            (uint)(firstEdge + tile.FirstEdge),
            (uint)draw | ((uint)kind << 24));
    }
}

/// <summary>What all instances of a shape have in common.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GpuDraw(Vector4 color, Point32 origin, int clip)
{
    /// <summary>The color, multiplied by its alpha.</summary>
    public readonly Vector4 Color = color;

    public readonly int X = origin.X;
    public readonly int Y = origin.Y;
    public readonly uint Clip = (uint)clip;
    public readonly uint Reserved;
}

/// <summary>A clip in pixels.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GpuClip(RectF64 rect)
{
    public readonly float Left = (float)rect.Left;
    public readonly float Top = (float)rect.Top;
    public readonly float Right = (float)rect.Right;
    public readonly float Bottom = (float)rect.Bottom;
}
