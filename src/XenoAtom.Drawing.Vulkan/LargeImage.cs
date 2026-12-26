// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>What the windows of large images can have.</summary>
/// <param name="MaxTextureSize">The largest width and height of a texture.</param>
/// <param name="Budget">How many bytes the textures of all images can have, if a frame does not need more.</param>
internal readonly record struct ImageWindowLimits(int MaxTextureSize, long Budget);

/// <summary>An image that is too large for one texture. It has windows, and a small copy of all of it. An <see cref="ImageCache"/> has them as pages.</summary>
/// <param name="source">The image.</param>
/// <param name="colors">Which numbers its pixels can have.</param>
/// <param name="isFloat">Whether they need 16 bits for each number.</param>
/// <param name="smallLevel">The level of the small copy.</param>
internal sealed class LargeImage(ImageSource source, ImageColors colors, bool isFloat, int smallLevel)
{
    /// <summary>How many windows a frame can need. All other draws of the image get the small copy.</summary>
    public const int MaxWindows = 16;

    // The least size of a window, in pixels of its level: small parts that are near each other share one.
    private const int MinSize = 1024;

    // The windows that the frame would need if there were none yet. They decide whether it has too many, so this does not depend on the frames before.
    private UnsafeList<(int Level, int LevelCount, Rect32 Area)> _planned = new();
    private long _build;

    /// <summary>Gets the image. This does not keep it alive.</summary>
    public WeakReference<ImageSource> Source { get; } = new(source);

    /// <summary>Gets its size.</summary>
    public Size32 Size { get; } = source.Size;

    /// <summary>Gets whether its pixels can change.</summary>
    public bool IsLive { get; } = source is WritableBitmap;

    /// <summary>Gets which numbers its pixels can have.</summary>
    public ImageColors Colors { get; } = colors;

    /// <summary>Gets whether they need 16 bits for each number.</summary>
    public bool IsFloat { get; } = isFloat;

    /// <summary>Gets how many bytes a pixel has in a texture.</summary>
    public int BytesPerPixel => IsFloat ? 8 : 4;

    /// <summary>Gets the level of the small copy.</summary>
    public int SmallLevel { get; } = smallLevel;

    /// <summary>Gets the first level that this frame can use. There was no memory for a window with a larger one.</summary>
    public int MinLevel { get; private set; }

    /// <summary>Gets the pages with its windows, and the one with its small copy.</summary>
    public List<ImagePage> Pages { get; } = [];

    /// <summary>The whole image for a pattern or nine parts in this frame, if its pixels can change.</summary>
    public int WholeIndex = -1;

    /// <summary>The last frame that drew it.</summary>
    public long LastFrame;

    /// <summary>Starts a frame. It tries again to get memory for all levels.</summary>
    /// <param name="frame">The number of the frame.</param>
    public void BeginFrame(long frame) => (LastFrame, MinLevel, WholeIndex) = (frame, 0, -1);

    /// <summary>Says that there is no memory for a window of a level.</summary>
    public void Fail(int level) => MinLevel = Math.Max(MinLevel, level + 1);

    /// <summary>Finds a window that has all that a draw reads.</summary>
    /// <param name="draw">What it reads.</param>
    /// <param name="limits">What a window can have.</param>
    /// <param name="build">The number of the build. A frame can be built several times.</param>
    /// <param name="page">The page of the window, or null if it needs a new one.</param>
    /// <param name="next">The window for this page.</param>
    /// <returns>False if the frame needs too many windows of this image.</returns>
    public bool TryGetWindow(in LargeImageDraw draw, in ImageWindowLimits limits, long build, out ImagePage? page, out (int Level, int LevelCount, Rect32 Area) next)
    {
        (page, next) = (null, default);
        if (_build != build)
        {
            _planned.Clear();
            _build = build;
        }
        foreach (ref readonly var planned in _planned.AsSpan())
        {
            if (HasAll(planned.Level, planned.LevelCount, planned.Area, draw))
            {
                next = planned;
                break;
            }
        }
        if (next.LevelCount == 0)
        {
            if (_planned.Count == MaxWindows)
            {
                return false;
            }
            next = (draw.Level, draw.LevelCount > 1 ? 3 : 1, GetArea(draw, limits));
            _planned.Add(next);
        }

        // The last one has more room around a view that moves, and the others can leave.
        for (var i = Pages.Count - 1; i >= 0; i--)
        {
            if (Pages[i].Window is { IsSmallCopy: false } window && HasAll(window.Level, Pages[i].Levels, window.Area, draw))
            {
                page = Pages[i];
                break;
            }
        }
        return true;
    }

    private bool HasAll(int level, int levelCount, Rect32 area, in LargeImageDraw draw)
        => draw.Level == SmallLevel ? level == SmallLevel && area == draw.Area
            : draw.Level >= level && draw.Level + draw.LevelCount <= level + levelCount && area.Contains(draw.Area);

    // What a new window has room for: a quarter more on each side, so that a view can move.
    private Rect32 GetArea(in LargeImageDraw draw, in ImageWindowLimits limits)
    {
        if (draw.Level == SmallLevel)
        {
            return draw.Area; // A copy of the part alone
        }
        var (level, needed) = (draw.Level, ImageWindow.Align(draw.Area, draw.Level, Size));
        var bytes = (double)needed.Width * needed.Height / (1L << (2 * level)) * BytesPerPixel * LargeImageDraw.BytesOfLevels;
        var share = Math.Clamp(Math.Sqrt(limits.Budget * 0.25 / bytes), 1 + 2 * LargeImageDraw.MinMargin, 1.5);
        var (left, right) = GetRange(needed.Left, needed.Right, Size.Width, limits.MaxTextureSize);
        var (top, bottom) = GetRange(needed.Top, needed.Bottom, Size.Height, limits.MaxTextureSize);
        return new(left, top, right, bottom);

        // Where the image ends, the other side gets the room.
        (int Start, int End) GetRange(int start, int end, int size, int maxLength)
        {
            var side = 4L << level;
            var (neededLength, wholeLength) = (Align(end) - start, Align(size));
            var length = Math.Max((long)(neededLength * share), (long)MinSize << level);
            length = Math.Min(Math.Min(Align(length), (long)(maxLength & ~3) << level), wholeLength);
            var newStart = Math.Clamp((start - (length - neededLength) / 2) & -side, 0, wholeLength - length);
            return ((int)newStart, (int)Math.Min(newStart + length, size));

            long Align(long value) => (value + side - 1) & -side;
        }
    }
}

/// <summary>A part of a large image, or a small copy of all of it, for which a page has room. The pixels come when a draw needs them.</summary>
/// <param name="image">The image.</param>
/// <param name="level">How often it was halved for the largest level of the page.</param>
/// <param name="area">The pixels of the image. They begin at a multiple of four pixels of this level, and also end at one, or with the image.</param>
/// <param name="isSmallCopy">Whether it has all of the image. Then the GPU makes the other levels from this one, as for each other image.</param>
internal sealed class ImageWindow(LargeImage image, int level, Rect32 area, bool isSmallCopy)
{
    // What is written around the visible part before somebody needs it, in pixels of the image. This takes a few milliseconds.
    private const double MaxMarginPixels = 1 << 24;

    /// <summary>Gets the image.</summary>
    public LargeImage Image => image;

    /// <summary>Gets how often the image was halved for the largest level of the page.</summary>
    public int Level => level;

    /// <summary>Gets the pixels of the image for which the page has room.</summary>
    public Rect32 Area => area;

    /// <summary>Gets whether it has all of the image.</summary>
    public bool IsSmallCopy => isSmallCopy;

    /// <summary>Whether this is a copy of just one narrow part, with no pixels beside it.</summary>
    public bool IsCrop => !isSmallCopy && level == image.SmallLevel;

    /// <summary>Gets the pixels of the image that the frame reads.</summary>
    public Rect32 NeededArea { get; private set; }

    /// <summary>Says that a frame reads some pixels of the image.</summary>
    /// <param name="needed">The pixels.</param>
    /// <param name="isFirst">Whether it is the first draw of the frame that uses this window.</param>
    public void Need(Rect32 needed, bool isFirst) => NeededArea = isFirst ? needed : Rect32.Union(NeededArea, needed);

    /// <summary>Gets the pixels of the image that a texture has after the next frame is prepared.</summary>
    /// <param name="written">The ones that it has already.</param>
    public Rect32 GetAreaToWrite(Rect32 written)
    {
        if (isSmallCopy || IsCrop)
        {
            return area;
        }
        if (written.Contains(NeededArea))
        {
            return written;
        }
        double width = NeededArea.Width, height = NeededArea.Height;
        var margin = (Math.Sqrt((width + height) * (width + height) + 4 * MaxMarginPixels) - (width + height)) * 0.25;
        var result = Rect32.Union(new((int)Math.Max(NeededArea.Left - margin, area.Left), (int)Math.Max(NeededArea.Top - margin, area.Top),
            (int)Math.Min(NeededArea.Right + margin, area.Right), (int)Math.Min(NeededArea.Bottom + margin, area.Bottom)), written);
        return Align(result, level, image.Size);
    }

    /// <summary>Makes a part of the image larger until its edges are at pixels of the largest level.</summary>
    /// <param name="part">The pixels of the image.</param>
    public Rect32 AlignPixels(Rect32 part) => Align(part, 1L << level, image.Size);

    /// <summary>Makes a part of an image larger until its edges are at multiples of four pixels of a level, or where the image ends.</summary>
    /// <param name="area">The pixels of the image.</param>
    /// <param name="level">The level.</param>
    /// <param name="size">The size of the image.</param>
    public static Rect32 Align(Rect32 area, int level, Size32 size) => Align(area, 4L << level, size);

    private static Rect32 Align(Rect32 area, long side, Size32 size)
    {
        var last = side - 1;
        return new((int)(area.Left & ~last), (int)(area.Top & ~last), (int)Math.Min((area.Right + last) & ~last, size.Width), (int)Math.Min((area.Bottom + last) & ~last, size.Height));
    }

    /// <summary>Gets the size of the texture for a part of an image. The sides are multiples of four, so that two more levels have whole pixels.</summary>
    /// <param name="area">The part, see <see cref="Align(Rect32, int, Size32)"/>.</param>
    /// <param name="level">The level.</param>
    public static Size32 GetTextureSize(Rect32 area, int level)
    {
        var pixels = ImageReducer.GetPixels(area, level);
        return new((pixels.Width + 3) & ~3, (pixels.Height + 3) & ~3);
    }
}
