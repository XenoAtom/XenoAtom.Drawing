// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Which levels of an image a draw reads, and which pixels of them.</summary>
/// <remarks>
/// A pixel of a smaller level is a mean of several pixels of the image. If one of these is outside of the source rectangle, the pixel is not
/// read. So a part of an image never shows its neighbors. When a level has no pixel left, the draw stays at the one before.
/// </remarks>
internal readonly struct ImageLevels
{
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
        // An edge can be within a pixel, which then belongs to the source.
        var outer = source.RoundOut();
        Pixels = Rect32.Intersect(outer, new(Point32.Zero, size));
        if (Pixels.IsEmpty)
        {
            // Outside, the border of the image goes on.
            Pixels = Rect32.FromSize(Math.Clamp(outer.Left, 0, size.Width - 1), Math.Clamp(outer.Top, 0, size.Height - 1), 1, 1);
        }

        // NaN and what is not smaller than the image take the largest level.
        var wanted = scale > 1 ? Math.Min(Math.Log2(scale), levels - 1) : 0;
        while (true)
        {
            var nextSize = new Size32(Math.Max(1, size.Width / 2), Math.Max(1, size.Height / 2));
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

    // The pixels of the next level that only cover these.
    private static Rect32 GetNextPixels(Rect32 pixels, Size32 size, Size32 next)
    {
        return new(Ceiling(pixels.Left, size.Width, next.Width), Ceiling(pixels.Top, size.Height, next.Height),
            Floor(pixels.Right, size.Width, next.Width), Floor(pixels.Bottom, size.Height, next.Height));

        static int Floor(int value, int size, int next) => (int)((long)value * next / size);

        static int Ceiling(int value, int size, int next) => (int)(((long)value * next + size - 1) / size);
    }
}
