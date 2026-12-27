// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Which levels of an image a draw reads, and which pixels of them.</summary>
/// <remarks>
/// <para>
/// Each level has half the size of the one before. A draw mixes the two levels around the one whose pixels are 1.4 times as fine as those of the target. The
/// level with the size of the target would be too soft, because the filter between its pixels makes it soft once more. So an image is read alone down to 0.71
/// of its size.
/// </para>
/// <para>
/// A pixel of a smaller level is a mean of several pixels of the image. If one of these is outside of the source rectangle, the pixel is not
/// read. So a part of an image never shows its neighbors. When a level has no pixel left, the draw stays at the one before.
/// </para>
/// </remarks>
internal readonly struct ImageLevels
{
    /// <summary>The largest width and height of an image that shares a texture with others.</summary>
    public const int MaxSharedSize = 256;

    /// <summary>How far the level to read is before the one with the size of the target: half a level is a factor of 1.4.</summary>
    public const double Bias = 0.5;

    /// <summary>The larger of the two levels.</summary>
    public readonly int Level;

    /// <summary>The share of the next level, from 0 to 1. If it is 0, the next level is not read.</summary>
    public readonly float NextShare;

    /// <summary>The pixels of the larger level that can be read. There is at least one.</summary>
    public readonly Rect32 Pixels;

    /// <summary>The ones of the next level, or the same if it is not read.</summary>
    public readonly Rect32 NextPixels;

    /// <summary>Finds the pixels of the levels to read.</summary>
    /// <param name="size">The size of the image in its largest level.</param>
    /// <param name="source">The part of the image to show, in pixels of the largest level. It is not empty.</param>
    /// <param name="wanted">The level, with the share of the next one behind the point, see <see cref="GetLevel(Size32, int, RectF64, double, bool, double)"/>.</param>
    /// <param name="partialLevels">How often a level is halved with a last pixel that can have fewer rows or columns.</param>
    public ImageLevels(Size32 size, RectF64 source, double wanted, int partialLevels = 0)
    {
        NextPixels = Pixels = GetPixels(size, source);
        while (wanted > Level) // Not for an image at its own size, the most frequent one
        {
            var hasPartialPixels = Level < partialLevels;
            var nextSize = hasPartialPixels ? new((int)(((long)size.Width + 1) / 2), (int)(((long)size.Height + 1) / 2)) : GetNextSize(size);
            var next = hasPartialPixels ? GetHalvedPixels(Pixels, size, 1) : GetNextPixels(Pixels, size, nextSize);
            if (next.IsEmpty)
            {
                return;
            }
            NextPixels = next;
            if (wanted < Level + 1)
            {
                NextShare = (float)(wanted - Level);
                return;
            }
            (Pixels, size) = (next, nextSize);
            Level++;
        }
    }

    /// <summary>Finds the level for a scale, with the share of the next one behind the point.</summary>
    /// <param name="size">The size of the image in its largest level.</param>
    /// <param name="levels">The number of levels.</param>
    /// <param name="source">The part of the image to show, in pixels of the largest level. It is not empty.</param>
    /// <param name="scale">How many pixels of the image are in one pixel of the target.</param>
    /// <param name="isAligned">Whether the scale is 1, 2, 4 and so on, and the pixels of the target cover squares of the image that begin at a multiple of it.</param>
    /// <param name="bias">See <see cref="Bias"/>. It is less if the memory for a level is limited.</param>
    public static double GetLevel(Size32 size, int levels, RectF64 source, double scale, bool isAligned, double bias = Bias)
    {
        // NaN and what is not smaller than the image take the largest level.
        if (!(scale > 1))
        {
            return 0;
        }
        var level = Math.Log2(scale);
        if (isAligned && level < levels)
        {
            // The mix would give the mean of the pixels in each square. The pixels of this level are the same means, if the image and the part consist of
            // whole squares. So this reads one level instead of two.
            var pixels = GetPixels(size, source);
            if (((size.Width | size.Height | pixels.Left | pixels.Top | pixels.Right | pixels.Bottom) & ((1 << (int)level) - 1)) == 0)
            {
                return level;
            }
        }
        return Math.Clamp(level - bias, 0, levels - 1);
    }

    /// <summary>Finds the mipmap level for a minification scale using <see cref="Bias"/>, clamped to <c>[0, maxLevel]</c>.</summary>
    /// <param name="scale">How many pixels of the source are in one pixel of the target.</param>
    /// <param name="maxLevel">The highest available level.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double GetLevel(double scale, int maxLevel)
        => scale > 1 && maxLevel > 0 ? Math.Clamp(Math.Log2(scale) - Bias, 0, maxLevel) : 0;

    /// <summary>Finds the mipmap level for a minification scale using <see cref="Bias"/>, clamped to <c>[0, maxLevel]</c>.</summary>
    /// <param name="scale">How many pixels of the source are in one pixel of the target.</param>
    /// <param name="maxLevel">The highest available level.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float GetLevel(float scale, int maxLevel)
        => scale > 1f && maxLevel > 0 ? Math.Clamp(MathF.Log2(scale) - (float)Bias, 0f, maxLevel) : 0f;

    /// <summary>The budget for images on a GPU. Without a GPU the same size decides which levels are made directly.</summary>
    public const long DefaultMaxBytes = 256L << 20;

    /// <summary>Gets the level of the small copy of a large bitmap, or zero for an ordinary bitmap.</summary>
    public static int GetSmallLevel(Size32 size, bool isFloat, bool isLive, int maxSide = 16384, long budget = DefaultMaxBytes)
    {
        if (IsShared(size, isLive))
        {
            return 0;
        }
        // A small copy leaves most of the budget to the windows.
        var copy = size;
        var level = 0;
        while (Math.Max(copy.Width, copy.Height) > 1 && (Math.Max(copy.Width, copy.Height) > maxSide
            || GetBytes(copy, GetCount(copy, isShared: false), isFloat) > (level == 0 ? budget : budget / 4)))
        {
            copy = ImageReducer.GetPixels(new(Point32.Zero, size), ++level).Size;
        }
        return level;
    }

    /// <summary>Gets how many bytes a texture has.</summary>
    public static long GetBytes(Size32 size, int levels, bool isFloat)
    {
        var area = 0L;
        for (var i = 0; i < levels; i++)
        {
            area += (long)Math.Max(1, size.Width >> i) * Math.Max(1, size.Height >> i);
        }
        return area * (isFloat ? 8 : 4);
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

    /// <summary>How many levels of the image have the same edges as a tile, including the first.</summary>
    public static int GetTileLevels(Size32 size, Rect32 tile)
    {
        var columns = tile.Width == size.Width ? 0 : tile.Left | tile.Right | size.Width;
        var rows = tile.Height == size.Height ? 0 : tile.Top | tile.Bottom | size.Height;
        return 1 + BitOperations.TrailingZeroCount((uint)(columns | rows));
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
    /// <returns>The pixels. Even if there are no rows, the columns still count, and the other way around.</returns>
    public static Rect32 GetPixelsOfCopy(Rect32 pixels, Size32 size, Size32 drawn, Size32 copy)
    {
        pixels = GetNextPixels(pixels, size, drawn);
        while (drawn.Width > copy.Width || drawn.Height > copy.Height)
        {
            var next = GetNextSize(drawn);
            pixels = GetNextPixels(pixels, drawn, next);
            drawn = next;
        }
        return pixels;
    }

    /// <summary>Finds the pixels of a level that only cover some pixels of an image, if a pixel of the level n always has 2^n × 2^n of the image.</summary>
    /// <param name="pixels">The pixels of the image.</param>
    /// <param name="size">The size of the image.</param>
    /// <param name="level">The level.</param>
    /// <returns>The pixels. Even if there are no rows, the columns still count, and the other way around.</returns>
    public static Rect32 GetHalvedPixels(Rect32 pixels, Size32 size, int level)
    {
        var last = (1L << level) - 1;
        var (left, top) = ((int)((pixels.Left + last) >> level), (int)((pixels.Top + last) >> level));
        var (right, bottom) = (GetEnd(pixels.Right, size.Width), GetEnd(pixels.Bottom, size.Height));
        return new(left, top, right, bottom);

        // The last pixel can have less of the image.
        int GetEnd(int end, int length) => (int)((end + (end == length ? last : 0)) >> level);
    }

    /// <summary>Finds the pixels of an image that a part of it touches. Outside of the image, these are the ones of its border.</summary>
    /// <param name="size">The size of the image.</param>
    /// <param name="source">The part. It is not empty.</param>
    /// <returns>The pixels. There is at least one.</returns>
    public static Rect32 GetPixels(Size32 size, RectF64 source)
    {
        if (source == new RectF64(PointF64.Zero, size))
        {
            return new(0, 0, size.Width, size.Height);
        }
        // RoundOut stops at a billion. An image with one byte per pixel can have twice as many columns or rows.
        if ((size.Width | size.Height) >= 1 << 30)
        {
            var part = ImagePaints.Cut(source, new(Point32.Zero, size));
            return new((int)part.Left, (int)part.Top, (int)part.Right, (int)part.Bottom);
        }
        var outer = source.RoundOut();
        var (left, top) = (Math.Clamp(outer.Left, 0, size.Width - 1), Math.Clamp(outer.Top, 0, size.Height - 1));
        return new(left, top, Math.Clamp(outer.Right, left + 1, size.Width), Math.Clamp(outer.Bottom, top + 1, size.Height));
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
