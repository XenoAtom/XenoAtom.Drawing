// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>The inner loop of <see cref="TileBuilder"/>.</summary>
internal static class TileKernels
{
    /// <summary>Adds the lines of an outline as long as it stays in a tile. Each one is only its last point and the next one.</summary>
    /// <param name="point">The next point, before <paramref name="end"/>.</param>
    /// <param name="end">The end of the points.</param>
    /// <param name="left">The left side of the tile, in units.</param>
    /// <param name="top">The upper side of the tile, in units.</param>
    /// <param name="edge">Gets the edges. There is place for as many as there are points.</param>
    /// <param name="last">The last point of the outline from the corner of the tile, before and after the call.</param>
    /// <param name="directions">Gets the directions of the lines, in addition to the ones that it has.</param>
    /// <param name="count">The number of edges. A line along the border of a pixel gives none.</param>
    /// <returns>The first point outside of the tile, or <paramref name="end"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref PointF64 AddLinesInTile(ref PointF64 point, ref PointF64 end, int left, int top, ref ulong edge, ref uint last, ref uint directions, out int count)
    {
        ref var next = ref edge;
        var from = last;
        var all = directions;
        do
        {
            var (x, y) = TileBuilder.Round(in point);
            x -= left;
            y -= top;
            if ((uint)(x | y) >= TileBuilder.TileUnits)
            {
                break;
            }

            // Always written, but only kept if it is an edge: no branch that the processor has to guess.
            var to = (uint)x | ((uint)y << 16);
            next = from | ((ulong)to << 32);
            next = ref Unsafe.Add(ref next, TileBuilder.IsEdge(from, to) ? 1 : 0);
            all |= TileBuilder.GetDirection(x - (int)(from & 0xFFFF), y - (int)(from >> 16));
            from = to;
            point = ref Unsafe.Add(ref point, 1);
        }
        while (Unsafe.IsAddressLessThan(ref point, ref end));

        last = from;
        directions = all;
        count = (int)((nuint)Unsafe.ByteOffset(ref edge, ref next) / sizeof(ulong));
        return ref point;
    }
}
