// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>A picture as an image: a renderer draws it once into pixels, and keeps them for the next frames.</summary>
/// <remarks>
/// <para>
/// It works where a <see cref="Bitmap"/> works: in <see cref="PictureRecorder.DrawImage(ImageSource, RectF64)"/>, in an <see cref="ImagePattern"/> and in nine
/// parts. Use it for a tile that is repeated many times, for something large with many shapes that grows or turns, or for a drawing that is shown as an icon
/// in many places. If its picture is drawn once and does not move, <see cref="PictureRecorder.Draw(Picture)"/> is faster, and its text is sharper.
/// </para>
/// <para>
/// <b>Size.</b> The program chooses it, because only the program knows the scale of the screen and whether an animation runs. For sharp edges, an image has as
/// many pixels as it covers on the screen. With more than 16,777,216 pixels, or more than a texture of the device can have, the picture is drawn with fewer,
/// and <see cref="RenderResult.ReducedBy"/> has <see cref="RenderLimitKinds.ImageSize"/>.
/// </para>
/// <para>
/// <b>It is not the same as drawing the picture.</b> The picture is alone on a transparent ground, so a <see cref="BlendMode"/> or a <see cref="Backdrop"/> in it
/// sees nothing of what lies below the image. What is outside of the area is cut. Text in it has gray edges, and its small letters are fitted to the pixels of
/// the image. The options for text are those of the frame, and so is the <see cref="RenderOptions.BlendSpace"/> without a <see cref="BlendSpace"/>. When these
/// are different in two windows of one renderer, it is drawn again for each of them. Where an image has exactly the pixels of the target, and the picture has
/// none of the above, both look the same.
/// </para>
/// <para>
/// <b>Changes.</b> If there is an image in the picture whose pixels can change, such as a <see cref="WritableBitmap"/> or an <see cref="ImageSlot"/>, the
/// renderer draws it again after each change. With a texture of the application in it, it is drawn in each frame, because nobody knows when these pixels change.
/// </para>
/// <para>
/// <b>Memory.</b> Only what is visible is drawn. The pixels take 8 bytes each, and a third more if the image is drawn below 0.71 of its size and
/// needs smaller copies. They count in what a renderer keeps for its images: if this is too much, the ones that were not used for the longest time leave. The
/// next frame that needs them draws them again.
/// </para>
/// <para>
/// <b>A picture image in the picture of another one</b> is allowed. If one contains itself, also through an <see cref="ImageSlot"/>, it draws nothing, and
/// <see cref="RenderResult.OmittedBy"/> has <see cref="RenderLimitKinds.Nesting"/>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var tile = new PictureImage(picture, new RectF64(0, 0, 16, 16), new Size32(32, 32)); // For a screen with a scale of 200 %
/// recorder.FillRect(new RectF64(0, 0, 200, 100), new ImagePattern(tile) { Transform = Matrix3x2F64.CreateScale(0.5) });
/// </code>
/// </example>
public sealed class PictureImage : ImageSource
{
    /// <summary>The most pixels that it is drawn with. With floats and their smaller copies, these are 171 MB.</summary>
    internal const int MaxPixels = 1 << 24;

    // A texture cannot be larger, and neither can the numbers of GpuImage.
    private const int MaxLength = ushort.MaxValue;

    /// <summary>Creates an image of a picture.</summary>
    /// <param name="picture">What it shows.</param>
    /// <param name="area">The part of the picture that fills the image. What is outside of it is not visible.</param>
    /// <param name="size">The width and the height in pixels, at least one. The area is stretched to it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    /// <exception cref="ArgumentException">The area is empty, or has a number that is infinite or <c>NaN</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is not positive.</exception>
    public PictureImage(Picture picture, RectF64 area, Size32 size)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (!area.IsFinite || area.IsEmpty || !double.IsFinite(area.Width) || !double.IsFinite(area.Height))
        {
            throw new ArgumentException("The area must be finite and not empty.", nameof(area));
        }
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        (Picture, Area, Size, PixelSize) = (picture, area, size, size);
        while ((long)PixelSize.Width * PixelSize.Height > MaxPixels || Math.Max(PixelSize.Width, PixelSize.Height) > MaxLength)
        {
            PixelSize = ImageLevels.GetNextSize(PixelSize);
        }
    }

    /// <summary>Gets what the image shows.</summary>
    public Picture Picture { get; }

    /// <summary>Gets the part of the picture that fills the image.</summary>
    public RectF64 Area { get; }

    /// <inheritdoc />
    public override Size32 Size { get; }

    /// <summary>Gets how transparent colors are mixed in the image, or null for the way of the frame that shows it, which is the default.</summary>
    /// <remarks>
    /// A web page in a program that mixes linear light has <see cref="BlendSpace.EncodedSrgb"/>. The finished image is then drawn as the frame mixes. A picture
    /// image in this one does not take its value.
    /// </remarks>
    public BlendSpace? BlendSpace { get; init; }

    /// <summary>Gets the size with which it is drawn: <see cref="Size"/>, or less if this has too many pixels. A GPU can need even less.</summary>
    internal Size32 PixelSize { get; }

    /// <inheritdoc />
    internal override bool IsOpaque => false;

    /// <inheritdoc />
    /// <remarks>Its pixels are floats, and nobody looks into the picture for which colors it has.</remarks>
    internal override ImageColors Colors => ImageColors.Extended;

    /// <summary>Gets a matrix from the space of the picture to the pixels of the image.</summary>
    /// <param name="pixels">How many pixels it has.</param>
    internal Matrix3x2F64 GetMatrix(Size32 pixels) => Matrix3x2F64.CreateFromRects(Area, new(0, 0, pixels.Width, pixels.Height));

    /// <inheritdoc />
    public override string ToString() => $"{nameof(PictureImage)} {Size.Width} × {Size.Height}"; // Not what is in it, because that can be this one
}
