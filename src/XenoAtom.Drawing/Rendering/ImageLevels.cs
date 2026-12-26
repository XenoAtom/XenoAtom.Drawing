// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>Which levels of an image a draw reads, and which pixels of them.</summary>
/// <remarks>
/// A pixel of a smaller level is a mean of several pixels of the image. If one of these is outside of the source rectangle, the pixel is not
/// read. So a part of an image never shows its neighbors. When a level has no pixel left, the draw stays at the one before.
/// </remarks>
internal readonly struct ImageLevels
{
    /// <summary>The largest width and height of an image that shares a texture with others.</summary>
    public const int MaxSharedSize = 256;

    /// <summary>The larger of the two levels.</summary>
    public readonly int Level;

    /// <summary>The share of the next level, from 0 to 1. If it is 0, the next level is not read.</summary>
    public readonly float NextShare;

    /// <summary>The pixels of the larger level that can be read. There is at least one.</summary>
    public readonly Rect32 Pixels;

    /// <summary>The ones of the next level, or the same if it is not read.</summary>
    public readonly Rect32 NextPixels;

    /// <summary>Finds the levels.</summary>
    /// <param name="size">The size of the image in its largest level.</param>
    /// <param name="levels">The number of levels.</param>
    /// <param name="source">The part of the image to show, in pixels of the largest level. It is not empty.</param>
    /// <param name="scale">How many pixels of the image are in one pixel of the target.</param>
    public ImageLevels(Size32 size, int levels, RectF64 source, double scale)
    {
        // An edge can be within a pixel, which then belongs to the source. Outside, the border of the image goes on.
        var outer = source.RoundOut();
        var (left, top) = (Math.Clamp(outer.Left, 0, size.Width - 1), Math.Clamp(outer.Top, 0, size.Height - 1));
        Pixels = new(left, top, Math.Clamp(outer.Right, left + 1, size.Width), Math.Clamp(outer.Bottom, top + 1, size.Height));

        // NaN and what is not smaller than the image take the largest level.
        var wanted = scale > 1 ? Math.Min(Math.Log2(scale), levels - 1) : 0;
        while (true)
        {
            var nextSize = GetNextSize(size);
            NextPixels = GetNextPixels(Pixels, size, nextSize);
            if (wanted <= Level || NextPixels.IsEmpty)
            {
                NextPixels = Pixels;
                return;
            }
            if (wanted < Level + 1)
            {
                NextShare = (float)(wanted - Level);
                return;
            }
            (Pixels, size) = (NextPixels, nextSize);
            Level++;
        }
    }

    /// <summary>Gets whether an image shares a texture with others on a GPU. Then it has fewer levels, also in a renderer without one.</summary>
    /// <param name="size">The size of the image.</param>
    /// <param name="isLive">Whether its pixels can change.</param>
    public static bool IsShared(Size32 size, bool isLive) => !isLive && Math.Max(size.Width, size.Height) <= MaxSharedSize;

    /// <summary>Gets the number of levels of an image.</summary>
    /// <param name="size">The size of the largest level.</param>
    /// <param name="isShared">Whether <see cref="IsShared"/> is true. Each level then begins at a whole pixel of the texture. Down to a single pixel,
    /// the images would need much more space.</param>
    public static int GetCount(Size32 size, bool isShared)
    {
        var last = BitOperations.Log2((uint)Math.Max(size.Width, size.Height));
        return isShared ? Math.Max(1, last - 1) : last + 1;
    }

    /// <summary>Gets the size of the next level. An image that is too large is also drawn with it.</summary>
    /// <param name="size">The size of a level.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Size32 GetNextSize(Size32 size) => new(Math.Max(1, size.Width / 2), Math.Max(1, size.Height / 2));

    /// <summary>Finds the pixels of a copy of an image that only cover some pixels of it.</summary>
    /// <param name="pixels">The pixels of the image.</param>
    /// <param name="size">The size of the image.</param>
    /// <param name="drawn">The size of the image that is drawn instead, such as a fallback. It is stretched.</param>
    /// <param name="copy">The size of the copy. If it is smaller, it was made by halving the image several times.</param>
    /// <returns>The pixels, which can be empty.</returns>
    public static Rect32 GetPixelsOfCopy(Rect32 pixels, Size32 size, Size32 drawn, Size32 copy)
    {
        pixels = GetNextPixels(pixels, size, drawn);
        while ((drawn.Width > copy.Width || drawn.Height > copy.Height) && !pixels.IsEmpty)
        {
            var next = GetNextSize(drawn);
            pixels = GetNextPixels(pixels, drawn, next);
            drawn = next;
        }
        return pixels.IsEmpty ? Rect32.Empty : pixels;
    }

    // The pixels of the next level that only cover these.
    private static Rect32 GetNextPixels(Rect32 pixels, Size32 size, Size32 next)
    {
        return new(Ceiling(pixels.Left, size.Width, next.Width), Ceiling(pixels.Top, size.Height, next.Height),
            Floor(pixels.Right, size.Width, next.Width), Floor(pixels.Bottom, size.Height, next.Height));

        static int Floor(int value, int size, int next) => (int)((long)value * next / size);

        static int Ceiling(int value, int size, int next) => (int)(((long)value * next + size - 1) / size);
    }
}
