// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>What a draw reads of an image that is too large for one texture: a level, maybe the next one, and the pixels of them that are visible.</summary>
/// <remarks>
/// <para>
/// Each pixel of the level n has 2^n × 2^n of the image. Only where the image ends, it can have fewer.
/// </para>
/// <para>
/// The draw alone decides all of this, and not the windows that the cache has. So the same draw always gives the same bits: the matrix counts from a pixel of the
/// level that is near the corner of the target. Only then, whole pixels lead into the texture of the window.
/// </para>
/// </remarks>
internal readonly struct LargeImageDraw
{
    /// <summary>What the levels of a window need, for one byte of the first of its three levels.</summary>
    public const double BytesOfLevels = 1 + 1 / 4.0 + 1 / 16.0;

    /// <summary>What a window has at least on each side of the visible part, as a share of its size.</summary>
    public const double MinMargin = 1 / 16.0;

    // The most pixels of the level for each pixel of the target in one direction. There are fewer if the view would need too much memory, but not below the second.
    private const double MostPixels = 2 * 1.4142135623730951;
    private const double FewestPixels = 2;

    // The shader clamps places to a billion before converting them to integers. Leave room for the rest of the window.
    private const double MaxDistance = 1e9 - ushort.MaxValue;

    private readonly GpuImage _image;
    private readonly Point32 _corner;
    private readonly Rect32 _pixels;
    private readonly Rect32 _nextPixels;

    private LargeImageDraw(in GpuImage image, Point32 corner, Rect32 pixels, Rect32 nextPixels, Rect32 area, bool isReduced)
    {
        (_image, _corner, _pixels, _nextPixels) = (image, corner, pixels, nextPixels);
        (Area, IsReduced) = (area, isReduced);
    }

    /// <summary>Gets the larger of the two levels.</summary>
    public int Level => (int)_image.Level;

    /// <summary>Gets the number of levels that it reads: 1 or 2.</summary>
    public int LevelCount => _image.NextShare > 0 ? 2 : 1;

    /// <summary>Gets the longer side of the source before clipping, so a small view of a photo still has room to scroll.</summary>
    public double SourceSide { get; private init; }

    /// <summary>Gets the pixels of the image that it needs. They are whole squares of the levels, or they end with the image.</summary>
    public Rect32 Area { get; }

    /// <summary>Gets whether the image is less sharp than it could be, because its visible part would need a larger texture.</summary>
    public bool IsReduced { get; }

    /// <summary>Gets how many bytes a window can have for a view: 3/4 of the budget, or what is needed to give each pixel two of the image in each direction.</summary>
    /// <param name="view">The size of the target.</param>
    /// <param name="bytesPerPixel">The bytes of a pixel.</param>
    /// <param name="budget">What all images can have.</param>
    public static double GetMaxBytes(Size32 view, int bytesPerPixel, long budget)
        => Math.Max(budget * 0.75, FewestPixels * FewestPixels * view.Width * view.Height * GetBytesPerPixel(bytesPerPixel));

    /// <summary>Finds out what a draw reads.</summary>
    /// <param name="image">The image.</param>
    /// <param name="limits">What a window can have.</param>
    /// <param name="part">The pixels to show. It is not empty.</param>
    /// <param name="matrix">Moves a pixel of the target to the pixels of the image.</param>
    /// <param name="filter">The filter.</param>
    /// <param name="visible">What the clip shows, in pixels of the target.</param>
    /// <param name="view">The size of the target.</param>
    /// <param name="target">What the target gets.</param>
    /// <param name="draw">What it reads.</param>
    /// <returns>False if the smallest copy, which has all of the image, is enough or has to be enough.</returns>
    public static bool TryCreate(
        LargeImage image, in ImageWindowLimits limits, RectF64 part, in Matrix3x2F64 matrix, ImageFilter filter, RectF64 visible, Size32 view, GpuPaintTarget target, out LargeImageDraw draw)
    {
        draw = default;
        var toImage = matrix;
        var scale = GpuImage.GetScale(toImage, filter);
        if (!GpuImage.IsUsable(toImage, scale))
        {
            return false;
        }

        // As for each other image, until the level is known.
        var isAligned = GpuImage.TryAlign(ref toImage, scale, out var step);
        var isSmaller = GpuImage.IsSmaller(scale);
        var multiple = GpuImage.GetMultiple(toImage, filter);
        var hasLevels = GpuImage.UsesLevels(filter, isSmaller, multiple);
        var maxBytes = GetMaxBytes(view, image.BytesPerPixel, limits.Budget);
        var wanted = hasLevels ? ImageLevels.GetLevel(image.Size, 31, part, isAligned ? step : scale, isAligned, GetBias(toImage, scale, view, image.BytesPerPixel, maxBytes)) : 0;
        // A clip may touch only the edge of a pixel. The shader still reads its center.
        var bounds = toImage.TransformBounds(visible.RoundOut());
        for (var minLevel = image.MinLevel; minLevel < image.SmallLevel; minLevel++)
        {
            var levels = new ImageLevels(image.Size, part, Math.Max(wanted, minLevel), partialLevels: image.SmallLevel);
            if (levels.Level >= image.SmallLevel)
            {
                return false;
            }
            if (levels.Level < image.MinLevel)
            {
                continue; // The part has no whole pixel of a smaller level, and there was no memory for this one
            }
            var pixels = GetVisible(levels.Pixels, bounds, levels.Level, levels.Level);
            var nextPixels = levels.NextShare > 0 ? GetVisible(levels.NextPixels, bounds, levels.Level + 1, levels.Level) : pixels;
            var area = GetArea(pixels, levels.Level, image.Size);
            if (levels.NextShare > 0)
            {
                area = Rect32.Union(area, GetArea(nextPixels, levels.Level + 1, image.Size));
            }
            var size = ImageWindow.GetTextureSize(ImageWindow.Align(area, levels.Level, image.Size), levels.Level);
            if (Math.Max(size.Width, size.Height) > limits.MaxTextureSize || (!hasLevels && (double)size.Width * size.Height * image.BytesPerPixel > maxBytes))
            {
                continue;
            }

            var share = 1.0 / (1L << levels.Level);
            var toLevel = toImage * Matrix3x2F64.CreateScale(share, share);
            if (!(Math.Max(Math.Abs(toLevel.M31), Math.Abs(toLevel.M32)) < 1L << 31)
                || Math.Max(Math.Abs(toLevel.M31 - pixels.Left), Math.Abs(toLevel.M32 - pixels.Top)) > MaxDistance)
            {
                return false;
            }

            // Even numbers, so that it is a whole pixel of the next level too
            var corner = new Point32((int)Math.Floor(toLevel.M31 * 0.5) * 2, (int)Math.Floor(toLevel.M32 * 0.5) * 2);
            // Only a forced reduction can change the repeat count. When filtering between levels, NextFirst holds the next corner.
            var repeat = hasLevels || levels.Level == 0 ? multiple : GpuImage.GetMultiple(toLevel, filter);
            var paint = new GpuImage
            {
                Matrix = new((float)toLevel.M11, (float)toLevel.M12, (float)toLevel.M21, (float)toLevel.M22),
                Offset = new((float)(toLevel.M31 - corner.X), (float)(toLevel.M32 - corner.Y)),
                Flags = GpuImage.CreateFlags(GpuImage.GetFilter(filter, isSmaller, isCopy: isAligned && step == 1 && levels.Level == 0, repeat), image.Colors, target) | GpuImage.WindowFlag,
                Level = (uint)levels.Level,
                NextFirst = (uint)repeat.Width,
                NextEnd = (uint)repeat.Height,
                NextShare = levels.NextShare,
            };
            var reduced = ImageReducer.GetPixels(new(Point32.Zero, image.Size), levels.Level).Size;
            draw = new(paint, corner, pixels, nextPixels, area, isReduced: minLevel > Math.Max(wanted, image.MinLevel) && paint.Enlarges(reduced, image.Size))
            {
                SourceSide = Math.Max(part.Width, part.Height),
            };
            return true;
        }
        // No level that fits has a whole pixel of the part. Halve the part alone, not the rows or columns beside it.
        var source = ImageLevels.GetPixels(image.Size, part);
        if (!ImageLevels.GetHalvedPixels(source, image.Size, image.SmallLevel).IsEmpty || image.MinLevel > image.SmallLevel)
        {
            return false;
        }
        var cropped = ImageReducer.GetPixels(new(Point32.Zero, source.Size), image.SmallLevel);
        var toCopy = toImage * Matrix3x2F64.CreateTranslation(-source.Left, -source.Top) * Matrix3x2F64.CreateScale(1.0 / (1L << image.SmallLevel));
        var copyMultiple = GpuImage.GetMultiple(toCopy, filter);
        var copy = new GpuImage
        {
            Matrix = new((float)toCopy.M11, (float)toCopy.M12, (float)toCopy.M21, (float)toCopy.M22),
            Offset = new((float)toCopy.M31, (float)toCopy.M32),
            Flags = GpuImage.CreateFlags(GpuImage.GetFilter(filter, isSmaller, isCopy: false, copyMultiple), image.Colors, target) | GpuImage.WindowFlag,
            Level = (uint)image.SmallLevel,
            NextFirst = (uint)copyMultiple.Width,
            NextEnd = (uint)copyMultiple.Height,
        };
        draw = new(copy, default, cropped, cropped, source, image.MinLevel == 0 && copy.Enlarges(cropped.Size, source.Size));
        return true;
    }

    /// <summary>Gets the paint, without its texture.</summary>
    /// <param name="window">A window that has all that the draw reads.</param>
    public GpuPaint GetPaint(ImageWindow window)
    {
        // The window begins at a multiple of four pixels of its own level.
        var (level, area) = ((int)_image.Level, window.IsCrop ? default : window.Area);
        var (left, top) = (area.Left >> level, area.Top >> level);
        var (nextLeft, nextTop) = (area.Left >> (level + 1), area.Top >> (level + 1));
        var result = _image;
        result.Level = (uint)(level - window.Level);
        result.First = GpuImage.Pack(_pixels.Left - left, _pixels.Top - top);
        result.End = GpuImage.Pack(_pixels.Right - left, _pixels.Bottom - top);
        if (result.NextShare > 0)
        {
            result.NextFirst = GpuImage.Pack(_nextPixels.Left - nextLeft, _nextPixels.Top - nextTop);
            result.NextEnd = GpuImage.Pack(_nextPixels.Right - nextLeft, _nextPixels.Bottom - nextTop);
        }
        result.Place = (uint)(_corner.X - left);
        result.Size = (uint)(_corner.Y - top);
        return ImagePaints.AsPaint(result);
    }

    // With all levels, and the least margin on each side.
    private static double GetBytesPerPixel(int bytesPerPixel) => bytesPerPixel * BytesOfLevels * (1 + 2 * MinMargin) * (1 + 2 * MinMargin);

    // How much later a smaller level is taken than the one with the size of the target, so that a view that is full of the image does not need more bytes.
    private static double GetBias(in Matrix3x2F64 toImage, double scale, Size32 view, int bytesPerPixel, double maxBytes)
    {
        var width = Math.Abs(toImage.M11) * view.Width + Math.Abs(toImage.M21) * view.Height;
        var height = Math.Abs(toImage.M12) * view.Width + Math.Abs(toImage.M22) * view.Height;
        var pixels = scale * Math.Sqrt(maxBytes / (width * height * GetBytesPerPixel(bytesPerPixel)));
        return pixels < MostPixels ? Math.Log2(Math.Max(pixels, FewestPixels)) - 1 : ImageLevels.Bias; // Not a number if a side is 0
    }

    // The pixels of a level that can be read for what is visible, and always at least one. The filters read up to two pixels around a place, and what is
    // visible can end within a pixel of the target. So there is a margin of eight pixels of the larger level.
    private static Rect32 GetVisible(Rect32 pixels, RectF64 bounds, int level, int largerLevel)
    {
        var margin = 8.0 * (1L << largerLevel);
        var share = 1.0 / (1L << level);
        var (left, right) = GetRange(bounds.Left, bounds.Right, pixels.Left, pixels.Right);
        var (top, bottom) = GetRange(bounds.Top, bounds.Bottom, pixels.Top, pixels.Bottom);
        return new(left, top, right, bottom);

        (int First, int End) GetRange(double start, double end, int first, int last)
        {
            var newFirst = (int)Math.Clamp(Math.Floor((start - margin) * share), first, last - 1);
            return (newFirst, (int)Math.Clamp(Math.Ceiling((end + margin) * share), newFirst + 1, last));
        }
    }

    // The pixels of the image that are in some of a level.
    private static Rect32 GetArea(Rect32 pixels, int level, Size32 size) => new(pixels.Left << level, pixels.Top << level,
        (int)Math.Min((long)pixels.Right << level, size.Width), (int)Math.Min((long)pixels.Bottom << level, size.Height));
}
