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
///
/// // The upper edge of a frame: the middle of its first 30 rows, again and again
/// recorder.FillRect(new RectF64(30, 0, 400, 30), new ImagePattern(frame) { Source = new RectF64(30, 0, 60, 30), TileX = ImageTile.Repeat });
/// </code>
/// </example>
[DebuggerDisplay("{Image}, {TileX}, {TileY}, {Filter}")]
public sealed class ImagePattern : PaintSource
{
    private Bitmap? _part;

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

    /// <summary>Gets the part of the image that fills the shape, in its pixels. By default, this is the whole image.</summary>
    /// <remarks>
    /// <para>
    /// The part stays where it is in the image, and <see cref="TileX"/> and <see cref="TileY"/> say what is around it. So the matrix that brings it to a place
    /// is <see cref="Matrix3x2F64.CreateFromRects"/> with this rectangle. The filter reads no other pixel of the image.
    /// </para>
    /// <para>
    /// The part is cut to the image. One that goes to infinity on all sides shows the whole image. An empty part or one with a <c>NaN</c> draws nothing.
    /// Tile edges go to the nearest edges between pixels. A small tile keeps at least the pixel it covers most. A tile of a <see cref="Bitmap"/> has smaller copies
    /// of its own. Other sources keep a larger copy if the next one would read across the edge.
    /// </para>
    /// </remarks>
    public RectF64? Source { get; init; }

    /// <summary>Gets the matrix from the pixels of the image to the space of the shape. By default, both are the same.</summary>
    public Matrix3x2F64 Transform { get; init; } = Matrix3x2F64.Identity;

    /// <summary>
    /// Gets what is at the left and at the right of the image, or of its <see cref="Source"/>. The default is <see cref="ImageTile.Clamp"/>, also for a value that does not
    /// exist.
    /// </summary>
    public ImageTile TileX
    {
        get;
        init => field = Check(value);
    }

    /// <summary>
    /// Gets what is above and below the image, or its <see cref="Source"/>. The default is <see cref="ImageTile.Clamp"/>, also for a value that does not exist.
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
        init => field = value is > ImageFilter.LinearMipmap and <= ImageFilter.Pixelated ? value : ImageFilter.LinearMipmap;
    }

    /// <summary>
    /// Gets the largest headroom allowed for this pattern (as CSS <c>dynamic-range-limit</c>), or <c>null</c> to apply no per-pattern cap.
    /// Starts from what is shown without it and only lowers: for a <see cref="GainMapImage"/> it uses
    /// <c>min(Headroom ?? BaseHeadroom, MaxHeadroom ?? ∞)</c>, and for PQ/HLG roll-off it uses <c>min(Headroom ?? ∞, MaxHeadroom ?? ∞)</c>.
    /// It changes nothing for an image without a gain map or a known peak luminance, and nothing inside a <see cref="PictureImage"/>, whose draws have their own.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite or less than 1.</exception>
    public double? MaxHeadroom
    {
        get;
        init
        {
            if (value is { } headroom && !(headroom >= 1 && double.IsFinite(headroom)))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The maximum headroom must be a finite number of at least 1.");
            }
            field = value;
        }
    }

    /// <inheritdoc />
    internal override bool IsVisible => Transform.IsFinite && !Part.IsEmpty;

    /// <inheritdoc />
    internal override bool IsOpaque => Image.IsOpaque && TileX != ImageTile.None && TileY != ImageTile.None;

    /// <summary>Gets the pixels of the image that it shows.</summary>
    internal RectF64 Part
    {
        get
        {
            var all = new RectF64(PointF64.Zero, Image.Size);
            return Source is { } source ? RectF64.Intersect(source, all) : all;
        }
    }

    // Keep the part while this pattern lives, even when the bitmap no longer shares it with new patterns.
    internal Bitmap GetPart(Rect32 area)
    {
        if (Volatile.Read(ref _part) is { } part)
        {
            return part;
        }
        var copy = ((Bitmap)Image).GetPart(area);
        return Interlocked.CompareExchange(ref _part, copy, null) ?? copy;
    }

    private static ImageTile Check(ImageTile value) => value is > ImageTile.Clamp and <= ImageTile.None ? value : ImageTile.Clamp;
}
