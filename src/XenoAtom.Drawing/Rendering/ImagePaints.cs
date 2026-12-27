// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>Makes the paints of the commands that draw images. They still need the place of their texture.</summary>
internal static class ImagePaints
{
    // A matrix that cannot be inverted belongs to a shape without an inside. Whatever is in it, it gets one color.
    private static readonly Matrix3x2F64 s_noMatrix = new(double.NaN, 0, 0, double.NaN, 0, 0);

    /// <summary>Gets the image to read for a pattern: the one that it has, or a copy of the part that repeats.</summary>
    /// <remarks>
    /// A pixel of a smaller level is the mean of several pixels. On an edge of the part, it also has some from beside the part, so nobody can read it, and the
    /// others would be stretched over its place. A part with such an edge gets smaller levels of its own.
    /// </remarks>
    /// <param name="pattern">The pattern.</param>
    /// <param name="transform">The matrix from the space of the shape to the pixels.</param>
    /// <param name="maxSide">The longest side the renderer can use without reducing the whole image.</param>
    public static ImageSource GetImage(ImagePattern pattern, in Matrix3x2F64 transform, int maxSide = ImagePyramid.MaxSide)
        => pattern.Source is not null && pattern.Image is Bitmap bitmap ? GetPart(pattern, bitmap, transform, maxSide) : pattern.Image;

    private static Bitmap GetPart(ImagePattern pattern, Bitmap bitmap, in Matrix3x2F64 transform, int maxSide)
    {
        var (size, tile) = (bitmap.Size, GpuImage.GetTile(pattern.Part, bitmap.Size));
        if (tile.Size == size)
        {
            return bitmap;
        }
        // Even Nearest can read a neighbor if the renderer has to halve the image before it fits.
        if (Math.Max(size.Width, size.Height) > maxSide)
        {
            return pattern.GetPart(tile);
        }
        if (pattern.Filter is ImageFilter.Nearest or ImageFilter.Linear || !(pattern.Transform * transform).TryInvert(out var toImage))
        {
            return bitmap;
        }
        var scale = GpuImage.GetScale(toImage * Matrix3x2F64.CreateFromRects(pattern.Part, tile), pattern.Filter);
        if (scale < 1.4)
        {
            return bitmap; // Only the largest level is read
        }
        var last = (int)Math.Min(Math.Ceiling(Math.Log2(scale)), 30);
        return last < ImageLevels.GetTileLevels(size, tile) && last < ImageLevels.GetCount(tile.Size, ImageLevels.IsShared(tile.Size, isLive: false))
            ? bitmap : pattern.GetPart(tile);
    }

    /// <summary>Creates the paint of a pattern.</summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="source">What <see cref="GetImage"/> gives for it.</param>
    /// <param name="transform">The matrix from the space of the shape to the pixels.</param>
    /// <param name="image">What the renderer has of the image.</param>
    /// <param name="target">What the target gets.</param>
    public static GpuPaint Create(ImagePattern pattern, ImageSource source, in Matrix3x2F64 transform, in ImagePlace image, GpuPaintTarget target)
    {
        var (part, matrix) = (pattern.Part, (pattern.Transform * transform).TryInvert(out var toImage) ? toImage : s_noMatrix);
        // Take out whole periods before subtracting the origin of the part. Far away, that subtraction can lose the origin.
        if (pattern.Source is not null)
        {
            matrix = new(matrix.M11, matrix.M12, matrix.M21, matrix.M22,
                Reduce(matrix.M31, part.Width, pattern.TileX), Reduce(matrix.M32, part.Height, pattern.TileY));
        }
        if (!ReferenceEquals(source, pattern.Image))
        {
            var all = new RectF64(PointF64.Zero, source.Size);
            (part, matrix) = (all, matrix * Matrix3x2F64.CreateFromRects(part, all));
        }
        return AsPaint(GpuImage.Create(image, source, part, matrix, pattern.Filter, pattern, target));

        static double Reduce(double offset, double size, ImageTile tile)
            => tile is ImageTile.Repeat or ImageTile.Mirror ? offset % (2 * size) : offset;
    }

    /// <summary>Creates the paint of a command that draws an image as a whole.</summary>
    /// <param name="content">The picture.</param>
    /// <param name="command">The command.</param>
    /// <param name="transform">The matrix from the space of the command to the pixels.</param>
    /// <param name="image">What the renderer has of the image.</param>
    /// <param name="target">What the target gets.</param>
    public static GpuPaint Create(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, in ImagePlace image, GpuPaintTarget target)
    {
        var (pixels, destination) = content.GetImageRects(command.Shape);
        var matrix = transform.TryInvert(out var toShape) ? toShape : s_noMatrix;
        if (pixels == destination && !command.ReadsBesideSource)
        {
            return AsPaint(GpuImage.Create(image, content.GetImage(command), pixels, matrix, command.Filter, null, target));
        }
        return Create(content, command, pixels, pixels, destination, matrix, image, target);
    }

    /// <summary>Gets what a command shows that draws an image as a whole.</summary>
    /// <param name="content">The picture.</param>
    /// <param name="command">The command.</param>
    /// <param name="transform">The matrix from the space of the command to the pixels.</param>
    /// <returns>The pixels of the image, and the matrix from the pixels of the target to them.</returns>
    public static (RectF64 Pixels, Matrix3x2F64 Matrix) GetPart(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        var (pixels, destination) = content.GetImageRects(command.Shape);
        var read = GetReadPixels(command, pixels, pixels, content.GetImage(command).Size);
        return (read, GetMatrix(pixels, destination, transform.TryInvert(out var toShape) ? toShape : s_noMatrix));
    }

    /// <summary>Lets the finished paints of a command that draws an image as a whole read only some of its pixels. The border of these then goes on.</summary>
    /// <param name="paints">What was added to the paints for the command.</param>
    /// <param name="content">The picture.</param>
    /// <param name="command">The command.</param>
    /// <param name="image">What the renderer has of the image.</param>
    /// <param name="valid">The pixels of <see cref="ImagePlace.Size"/> that can be read. There is at least one.</param>
    public static void Cut(Span<GpuPaint> paints, in PictureContent content, in PictureCommand command, in ImagePlace image, Rect32 valid)
    {
        var size = content.GetImage(command).Size;
        var (pixels, _) = content.GetImageRects(command.Shape);
        var part = Cut(image.GetPart(GetReadPixels(command, pixels, pixels, size), size), valid);
        foreach (ref var paint in paints)
        {
            if ((GpuPaintKind)(paint.Flags & 0xFF) == GpuPaintKind.Image)
            {
                Unsafe.As<GpuPaint, GpuImage>(ref paint).SetPart(image, part);
            }
        }
    }

    /// <summary>Gets the pixels that a part of an image touches, but only some of them: always at least one, however narrow the part is.</summary>
    /// <param name="part">The part, in pixels of the image.</param>
    /// <param name="valid">The pixels that can be read. There is at least one.</param>
    public static RectF64 Cut(RectF64 part, Rect32 valid)
    {
        var (left, right) = GetPixels(part.Left, part.Right, valid.Left, valid.Right);
        var (top, bottom) = GetPixels(part.Top, part.Bottom, valid.Top, valid.Bottom);
        return new(left, top, right, bottom);

        static (int Start, int End) GetPixels(double start, double end, int first, int last)
        {
            var newStart = (int)Math.Clamp(Math.Floor(start), first, last - 1);
            return (newStart, (int)Math.Clamp(Math.Ceiling(end), newStart + 1, last));
        }
    }

    /// <summary>
    /// Creates the paints of a command that draws an image in nine parts. The first one says where the parts are, and the renderer takes the one of the
    /// pixel. So they have no edges that could be seen.
    /// </summary>
    /// <param name="content">The picture.</param>
    /// <param name="command">The command.</param>
    /// <param name="transform">The matrix from the space of the command to the pixels.</param>
    /// <param name="image">What the renderer has of the image.</param>
    /// <param name="target">What the target gets.</param>
    /// <param name="index">The place of the first paint among all paints.</param>
    /// <param name="paints">Gets the <see cref="PaintTable.PaintsOfParts"/> paints.</param>
    public static void CreateParts(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, in ImagePlace image, GpuPaintTarget target, int index, Span<GpuPaint> paints)
    {
        var matrix = transform.TryInvert(out var toShape) ? toShape : s_noMatrix;
        var (parts, source) = (content.GetImageParts(command.Shape), content.GetImageRects(command.Shape).Source);
        for (var i = 0; i < 9; i++)
        {
            var (pixels, destination) = parts.GetPart(i % 3, i / 3);
            paints[i + 1] = pixels.IsEmpty ? default : Create(content, command, source, pixels, destination, matrix, image, target);
        }
        var (outside, middle) = (content.GetRect(command.Shape), parts.Middle);
        var (left, right) = GetEdges(middle.Left - outside.Left, middle.Right - outside.Left, !parts.GetPart(0, 1).Source.IsEmpty, !parts.GetPart(2, 1).Source.IsEmpty);
        var (top, bottom) = GetEdges(middle.Top - outside.Top, middle.Bottom - outside.Top, !parts.GetPart(1, 0).Source.IsEmpty, !parts.GetPart(1, 2).Source.IsEmpty);
        paints[0] = GpuImage.CreateParts(matrix * Matrix3x2F64.CreateTranslation(-outside.Left, -outside.Top), index + 1, new(left, top, right, bottom));

        // The middle of a pixel at the border can be outside of the destination. It must not get a part that is not there.
        static (double First, double Second) GetEdges(double first, double second, bool hasFirst, bool hasLast)
        {
            var hasMiddle = first < second;
            return (!hasFirst ? double.NegativeInfinity : hasMiddle || hasLast ? first : double.PositiveInfinity,
                !hasLast ? double.PositiveInfinity : hasMiddle || hasFirst ? second : double.NegativeInfinity);
        }
    }

    /// <summary>Gives the finished paints of a command the one color that all of its pixels get.</summary>
    /// <param name="paints">All paints of the command.</param>
    /// <param name="stop">Where the color is: <see cref="PaintTable.TryAddTint"/>.</param>
    public static void SetTint(Span<GpuPaint> paints, int stop)
    {
        foreach (ref var paint in paints)
        {
            if ((GpuPaintKind)(paint.Flags & 0xFF) == GpuPaintKind.Image)
            {
                Unsafe.As<GpuPaint, GpuImage>(ref paint).SetTint(stop);
            }
        }
    }

    // The pixels go to the destination. They are the source of the command, or one of its nine parts.
    private static GpuPaint Create(in PictureContent content, in PictureCommand command, RectF64 source, RectF64 pixels, RectF64 destination, in Matrix3x2F64 matrix, in ImagePlace place, GpuPaintTarget target)
    {
        var image = content.GetImage(command);
        var toImage = GetMatrix(pixels, destination, matrix);
        return AsPaint(GpuImage.Create(place, image, GetReadPixels(command, source, pixels, image.Size), toImage, command.Filter, null, target));
    }

    private static Matrix3x2F64 GetMatrix(RectF64 pixels, RectF64 destination, in Matrix3x2F64 matrix)
    {
        var (x, y) = (pixels.Width / destination.Width, pixels.Height / destination.Height);
        return matrix * new Matrix3x2F64(x, 0, 0, y, pixels.Left - destination.Left * x, pixels.Top - destination.Top * y);
    }

    // The pixels that the filter can read. Beside its source, it only finds more at the outer edges, so one of nine parts never shows the next one.
    private static RectF64 GetReadPixels(in PictureCommand command, RectF64 source, RectF64 pixels, Size32 size) => !command.ReadsBesideSource ? pixels
        : new(pixels.Left > source.Left ? pixels.Left : Math.Min(pixels.Left, 0), pixels.Top > source.Top ? pixels.Top : Math.Min(pixels.Top, 0),
            pixels.Right < source.Right ? pixels.Right : Math.Max(pixels.Right, size.Width), pixels.Bottom < source.Bottom ? pixels.Bottom : Math.Max(pixels.Bottom, size.Height));

    /// <summary>Gets the paint for the table, which has the same size.</summary>
    public static GpuPaint AsPaint(in GpuImage image) => Unsafe.BitCast<GpuImage, GpuPaint>(image);
}
