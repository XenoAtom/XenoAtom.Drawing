// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>An image that fills a shape or a stroke, again and again or once, such as a photo in a circle.</summary>
/// <remarks>
/// <para>
/// A pixel of the image is one unit of the shape, and the image begins at the origin. <see cref="Transform"/> changes both. To draw an image
/// into a rectangle, <see cref="PictureRecorder.DrawImage(ImageSource, RectF64)"/> is simpler.
/// </para>
/// <para>The pattern never changes, but the pixels of a <see cref="WritableBitmap"/> can. They are the ones when a renderer draws the picture.</para>
/// </remarks>
/// <example>
/// <code>
/// // Paper that repeats
/// recorder.FillRect(new RectF64(0, 0, 800, 600), new ImagePattern(paper) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat });
///
/// // A photo of 400 × 400 pixels in a circle of 100 units
/// recorder.FillEllipse(new RectF64(20, 20, 120, 120), new ImagePattern(photo)
/// {
///     Transform = Matrix3x2F64.CreateFromRects(new RectF64(0, 0, 400, 400), new RectF64(20, 20, 120, 120)),
/// });
/// </code>
/// </example>
[DebuggerDisplay("{Image}, {TileX}, {TileY}, {Filter}")]
public sealed class ImagePattern : PaintSource
{
    /// <summary>Creates a pattern with the pixels of an image.</summary>
    /// <param name="image">The image, such as a <see cref="Bitmap"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is null.</exception>
    public ImagePattern(ImageSource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        Image = image;
    }

    /// <summary>Gets the image.</summary>
    public ImageSource Image { get; }

    /// <summary>Gets the matrix from the pixels of the image to the space of the shape. By default, both are the same.</summary>
    public Matrix3x2F64 Transform { get; init; } = Matrix3x2F64.Identity;

    /// <summary>
    /// Gets what is at the left and at the right of the image. The default is <see cref="ImageTile.Clamp"/>, also for a value that does not
    /// exist.
    /// </summary>
    public ImageTile TileX
    {
        get;
        init => field = Check(value);
    }

    /// <summary>
    /// Gets what is above and below the image. The default is <see cref="ImageTile.Clamp"/>, also for a value that does not exist.
    /// </summary>
    public ImageTile TileY
    {
        get;
        init => field = Check(value);
    }

    /// <summary>Gets how the pixels are mixed. The default is <see cref="ImageFilter.LinearMipmap"/>, also for a value that does not exist.</summary>
    public ImageFilter Filter
    {
        get;
        init => field = value is > ImageFilter.LinearMipmap and <= ImageFilter.Cubic ? value : ImageFilter.LinearMipmap;
    }

    /// <inheritdoc />
    internal override bool IsVisible => Transform.IsFinite;

    /// <inheritdoc />
    internal override bool IsOpaque => Image.IsOpaque && TileX != ImageTile.None && TileY != ImageTile.None;

    private static ImageTile Check(ImageTile value) => value is > ImageTile.Clamp and <= ImageTile.None ? value : ImageTile.Clamp;
}
