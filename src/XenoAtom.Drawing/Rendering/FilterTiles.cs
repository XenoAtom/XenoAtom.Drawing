// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>Finds the pixel of an area that stands for one beside it, in one direction. FilterProgram.glsl has the same formulas.</summary>
internal static class FilterTiles
{
    /// <summary>Gets the pixel of the area.</summary>
    /// <param name="pixel">A pixel, in the area or beside it.</param>
    /// <param name="first">The first pixel of the area.</param>
    /// <param name="end">The end of the area, which has at least one pixel.</param>
    /// <param name="tile">What is beside the area: not <see cref="ImageTile.None"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetPixel(int pixel, int first, int end, ImageTile tile)
    {
        if (tile == ImageTile.Clamp)
        {
            return Math.Clamp(pixel, first, end - 1);
        }
        var (size, place) = ((long)end - first, (long)pixel - first);
        var period = tile == ImageTile.Mirror ? 2 * size : size;
        place -= FloorDivide(place, period) * period;
        return (int)(first + (place < size ? place : period - 1 - place));
    }

    /// <summary>Gets a rectangle around the pixels of the area that stand for some others.</summary>
    /// <param name="pixels">The others. There is at least one.</param>
    /// <param name="area">The area, which has at least one pixel.</param>
    /// <param name="tile">What is beside the area: not <see cref="ImageTile.None"/>.</param>
    public static Rect32 GetPixels(Rect32 pixels, Rect32 area, ImageTile tile)
    {
        var (left, right) = GetPixels(pixels.Left, pixels.Right, area.Left, area.Right, tile);
        var (top, bottom) = GetPixels(pixels.Top, pixels.Bottom, area.Top, area.Bottom, tile);
        return new(left, top, right, bottom);
    }

    /// <summary>
    /// Gets a smaller area that gives the same for some pixels. An area can end far away from all that can be seen, and a shader has no exact numbers for that.
    /// </summary>
    /// <param name="pixels">The pixels. There is at least one.</param>
    /// <param name="area">The area, which has at least one pixel.</param>
    /// <param name="tile">What is beside the area: not <see cref="ImageTile.None"/>.</param>
    public static Rect32 GetNearArea(Rect32 pixels, Rect32 area, ImageTile tile)
    {
        var (left, right) = Get(pixels.Left, pixels.Right, area.Left, area.Right, tile);
        var (top, bottom) = Get(pixels.Top, pixels.Bottom, area.Top, area.Bottom, tile);
        return new(left, top, right, bottom);

        // A side that none of the pixels is beyond can be anywhere behind the ones that are read. In a repeated area, the ones beyond the other side read there.
        static (int First, int End) Get(int from, int to, int first, int end, ImageTile tile)
        {
            var (isInFirst, isInEnd) = (from >= first, to <= end);
            if (tile == ImageTile.Repeat && !(isInFirst && isInEnd))
            {
                return (first, end);
            }
            return (isInFirst ? (int)Math.Max(first, Math.Min(from, 2L * end - to)) : first, isInEnd ? (int)Math.Min(end, Math.Max(to, 2L * first - from)) : end);
        }
    }

    /// <summary>
    /// Gets how far the area can be moved to be beside some pixels, so that these still get the same colors. An area far away has small numbers for a shader then.
    /// </summary>
    /// <param name="pixels">The pixels. There is at least one.</param>
    /// <param name="area">The area, which has at least one pixel.</param>
    /// <param name="tile">What is beside the area: not <see cref="ImageTile.None"/>.</param>
    public static Size32 GetWayTo(Rect32 pixels, Rect32 area, ImageTile tile)
    {
        return new(Get(pixels.Left, pixels.Right, area.Left, area.Right, tile), Get(pixels.Top, pixels.Bottom, area.Top, area.Bottom, tile));

        static int Get(int from, int to, int first, int end, ImageTile tile)
        {
            if (from < end && to > first)
            {
                return 0;
            }
            if (tile == ImageTile.Clamp)
            {
                return to <= first ? to - first : from - end;
            }
            var period = ((long)end - first) * (tile == ImageTile.Mirror ? 2 : 1);
            return (int)(FloorDivide((long)from - first, period) * period);
        }
    }

    /// <summary>Gets the end of the copy of the area that has a pixel. A copy only has pixels of the area that are beside each other.</summary>
    /// <param name="pixel">The pixel, in the area or beside it.</param>
    /// <param name="first">The first pixel of the area.</param>
    /// <param name="end">The end of the area, which has at least one pixel.</param>
    public static long GetEndOfCopy(int pixel, int first, int end)
    {
        var size = (long)end - first;
        return first + (FloorDivide((long)pixel - first, size) + 1) * size;
    }

    // In one direction, with the first pixel and the end of both.
    internal static (int First, int End) GetPixels(int from, int to, int first, int end, ImageTile tile)
    {
        var (one, other) = (GetPixel(from, first, end, tile), GetPixel(to - 1, first, end, tile));
        var (low, high) = (Math.Min(one, other), Math.Max(one, other) + 1);
        if (tile == ImageTile.Clamp)
        {
            return (low, high);
        }

        // Each copy of the area beside it has a number, and the area itself has 0.
        var size = (long)end - first;
        long copy = FloorDivide((long)from - first, size), last = FloorDivide(to - 1L - first, size);
        if (copy == last)
        {
            return (low, high);
        }
        if (tile == ImageTile.Mirror && copy + 1 == last)
        {
            return (last & 1) == 0 ? (first, high) : (low, end); // Both meet at one of the edges
        }
        return (first, end);
    }

    private static long FloorDivide(long value, long divisor) => value >= 0 ? value / divisor : -((divisor - 1 - value) / divisor);
}
