// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>Finds the images that a picture shows in a part of a target, and how large they are there, before a renderer draws it.</summary>
/// <remarks>
/// <para>
/// A program can then load and decode only the images that are needed, with the size that is needed: see <see cref="BitmapDecodeOptions.MinSize"/>. It draws an
/// <see cref="ImageSlot"/> for an image that is not there yet. For images that come into view soon, ask for more pixels than the target has.
/// </para>
/// <para>
/// <b>What counts as visible:</b> an image that can reach the pixels by its bounds, the bounds of its clips and those of its layers. The blur of a layer or of a
/// <see cref="Backdrop"/> can bring an image into the pixels that is beside them. So the list can have an image of which nobody sees anything, but it never lacks
/// one. An image that lies behind another shape counts too. One with an opacity of 0 does not.
/// </para>
/// <para>
/// <b>What is listed:</b> each image that a picture draws, also in an <see cref="ImagePattern"/>, once. If a <see cref="PictureImage"/> is among them, also what
/// its picture draws, all of it and with sizes in the pixels of the picture image. What the program has put into a slot is not listed, but if this is a picture
/// image, the images in its picture are.
/// </para>
/// <para>
/// One thread at a time can use it. It allocates nothing once it has seen a similar picture. It keeps the images alive until the next <c>Update</c> or
/// <see cref="Clear"/>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // The window, and 500 pixels below it, which come into view soon
/// var images = new VisibleImages();
/// images.Update(recorder, new Rect32(0, 0, size.Width, size.Height + 500), options.Transform);
/// foreach (VisibleImage visible in images.Items)
/// {
///     if (visible.Image is ImageSlot slot &amp;&amp; slot.GetContent(out _) is null)
///     {
///         Console.WriteLine($"The slot with {slot.Size} covers {visible.Size} pixels.");
///     }
/// }
/// </code>
/// </example>
public sealed class VisibleImages : IVisibleImageVisitor
{
    // A PixelArea has nothing left of 0 or above it. So the search moves the picture, because pixels beside the target count too, also for a backdrop.
    private const int Offset = 1 << 29;

    private readonly FrameSlots _slots = new();
    private UnsafeDictionary<long, int> _indices = new();
    private UnsafeList<VisibleImage> _items = new();
    private UnsafeHashSet<long> _pictureIds = new();
    private UnsafeList<PictureImage> _pictures = new(); // To look into, each once

    /// <summary>Gets the images of the last <c>Update</c>, in the order in which they are drawn first. Those in picture images come last.</summary>
    /// <value>It is valid until the next call of <c>Update</c> or <see cref="Clear"/>.</value>
    public ReadOnlySpan<VisibleImage> Items => _items.AsSpan();

    /// <summary>Gets whether the last <c>Update</c> has looked at the whole picture.</summary>
    /// <value>
    /// It is <c>false</c> if the pictures and layers in each other have more than four million commands together, or if they are too deep for the thread. Then
    /// <see cref="Items"/> can lack an image.
    /// </value>
    public bool IsComplete { get; private set; } = true;

    /// <summary>Finds the images of a picture.</summary>
    /// <param name="picture">What the frame shows.</param>
    /// <param name="viewport">The pixels of the target that count. They can also be outside of it. If this is empty, no image is found.</param>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    public void Update(Picture picture, Rect32 viewport) => Update(picture, viewport, Matrix3x2F64.Identity);

    /// <summary>Finds the images of a picture.</summary>
    /// <param name="picture">What the frame shows.</param>
    /// <param name="viewport">The pixels of the target that count. They can also be outside of it. If this is empty, no image is found.</param>
    /// <param name="transform">The matrix from the picture to the target pixels, as <see cref="RenderOptions.Transform"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    public void Update(Picture picture, Rect32 viewport, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(picture);
        Find(picture.Content, transform, viewport);
    }

    /// <summary>Finds the images of what is in a recorder.</summary>
    /// <param name="recorder">What the frame shows. The recorder can be cleared and used again after this call.</param>
    /// <param name="viewport">The pixels of the target that count. They can also be outside of it. If this is empty, no image is found.</param>
    /// <exception cref="ArgumentNullException"><paramref name="recorder"/> is null.</exception>
    public void Update(PictureRecorder recorder, Rect32 viewport) => Update(recorder, viewport, Matrix3x2F64.Identity);

    /// <summary>Finds the images of what is in a recorder.</summary>
    /// <param name="recorder">What the frame shows. The recorder can be cleared and used again after this call.</param>
    /// <param name="viewport">The pixels of the target that count. They can also be outside of it. If this is empty, no image is found.</param>
    /// <param name="transform">The matrix from the picture to the target pixels, as <see cref="RenderOptions.Transform"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="recorder"/> is null.</exception>
    public void Update(PictureRecorder recorder, Rect32 viewport, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        Find(recorder.Content, transform, viewport);
    }

    /// <summary>Forgets all images, so that they can be collected. The memory for the list stays.</summary>
    public void Clear()
    {
        _indices.Clear();
        _items.Clear();
        IsComplete = true;
    }

    private void Find(in PictureContent content, in Matrix3x2F64 matrix, Rect32 pixels)
    {
        Clear();
        if (!content.HasImages || !matrix.IsFinite)
        {
            return;
        }
        IsComplete = false; // If something fails
        try
        {
            var (isComplete, visitsLeft) = (true, VisibleImageFinder.MaxVisits);
            var moved = matrix * Matrix3x2F64.CreateTranslation(Offset, Offset);
            pixels = Rect32.Intersect(pixels, new(-Offset, -Offset, Offset, Offset));
            var area = BackdropArea.GetAreaToDraw(content, moved, pixels.Offset(new(Offset, Offset)), new(0, 0, 2 * Offset, 2 * Offset), blurQuality: null);
            for (var i = 0; i < area.Count; i++)
            {
                isComplete &= VisibleImageFinder.TryFind(content, moved, area[i], this, findsAll: true, ref visitsLeft);
            }
            for (var i = 0; i < _pictures.Count; i++)
            {
                // More of them can come while this one is searched.
                var image = _pictures[i];
                RectF64 all = new(0, 0, image.PixelSize.Width, image.PixelSize.Height);
                isComplete &= VisibleImageFinder.TryFind(image.Picture.Content, image.GetMatrix(image.PixelSize), all, this, findsAll: true, ref visitsLeft);
            }
            IsComplete = isComplete;
        }
        finally
        {
            _pictures.Clear();
            _pictureIds.Clear();
            _slots.Clear();
        }
    }

    void IVisibleImageVisitor.Visit(ImageSource image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix)
    {
        var size = GetSize(image.Size, content, command, matrix);
        ref var index = ref _indices.GetValueRefOrAddDefault(image.Id, out var exists);
        if (exists)
        {
            ref var item = ref _items.UnsafeGetRefAt(index);
            item = new(image, SizeF64.Max(item.Size, size));
            return;
        }
        index = _items.Count;
        _items.Add(new(image, size));
        if ((image.IsSlot ? _slots.Get(image).Image : image) is PictureImage picture && _pictureIds.Add(picture.Id))
        {
            _pictures.Add(picture);
        }
    }

    // The two sides of the whole image, after all matrices.
    private static SizeF64 GetSize(Size32 image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix)
    {
        var transform = content.GetTransform(command.Transform) * matrix;
        var (x, y) = (1.0, 1.0);
        switch (command.Kind)
        {
            case PictureCommandKind.Image:
                var (source, destination) = content.GetImageRects(command.Shape);
                (x, y) = (destination.Width / source.Width, destination.Height / source.Height);
                break;
            case PictureCommandKind.ImageInParts:
                // The part that grows most needs the most pixels.
                var parts = content.GetImageParts(command.Shape);
                (x, y) = (0, 0);
                for (var i = 0; i < 3; i++)
                {
                    (source, destination) = parts.GetPart(i, i);
                    x = source.Width > 0 ? Math.Max(x, destination.Width / source.Width) : x;
                    y = source.Height > 0 ? Math.Max(y, destination.Height / source.Height) : y;
                }
                break;
            default:
                transform = ((ImagePattern)content.GetSource(command)).Transform * transform;
                break;
        }
        return new(GetLength(image.Width * x, transform.M11, transform.M12), GetLength(image.Height * y, transform.M21, transform.M22));

        // Infinity times 0 is not a number: a matrix leaves nothing of the side.
        static double GetLength(double length, double x, double y) => length * double.Hypot(x, y) is var result && double.IsNaN(result) ? 0 : result;
    }
}
