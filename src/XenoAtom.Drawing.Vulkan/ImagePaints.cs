// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Makes the paints of the commands that draw images. They still need the place of their texture.</summary>
internal static class ImagePaints
{
    // A matrix that cannot be inverted belongs to a shape without an inside. Whatever is in it, it gets one color.
    private static readonly Matrix3x2F64 s_noMatrix = new(double.NaN, 0, 0, double.NaN, 0, 0);

    /// <summary>Creates the paint of a pattern.</summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="transform">The matrix from the space of the shape to the pixels.</param>
    /// <param name="image">What the renderer has of its image.</param>
    /// <param name="target">What the target gets.</param>
    public static GpuPaint Create(ImagePattern pattern, in Matrix3x2F64 transform, in ImagePlace image, GpuPaintTarget target)
    {
        var matrix = (pattern.Transform * transform).TryInvert(out var toImage) ? toImage : s_noMatrix;
        return AsPaint(GpuImage.Create(image, pattern.Image, new(PointF64.Zero, pattern.Image.Size), matrix, pattern.Filter, pattern.TileX, pattern.TileY, target));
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
        return Create(content.GetImage(command), pixels, destination, command.Filter, transform.TryInvert(out var toShape) ? toShape : s_noMatrix, image, target);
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
        var parts = content.GetImageParts(command.Shape);
        for (var i = 0; i < 9; i++)
        {
            var (pixels, destination) = parts.GetPart(i % 3, i / 3);
            paints[i + 1] = pixels.IsEmpty ? default : Create(content.GetImage(command), pixels, destination, command.Filter, matrix, image, target);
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

    private static GpuPaint Create(ImageSource source, RectF64 pixels, RectF64 destination, ImageFilter filter, in Matrix3x2F64 matrix, in ImagePlace image, GpuPaintTarget target)
    {
        var (x, y) = (pixels.Width / destination.Width, pixels.Height / destination.Height);
        var toImage = matrix * new Matrix3x2F64(x, 0, 0, y, pixels.Left - destination.Left * x, pixels.Top - destination.Top * y);
        return AsPaint(GpuImage.Create(image, source, pixels, toImage, filter, ImageTile.Clamp, ImageTile.Clamp, target));
    }

    /// <summary>Gets the paint for the table, which has the same size.</summary>
    public static GpuPaint AsPaint(in GpuImage image) => Unsafe.BitCast<GpuImage, GpuPaint>(image);
}
