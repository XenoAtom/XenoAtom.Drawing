// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

// The images of a frame. Each one is among the paints, and has a place in the array of textures.
internal sealed partial class FrameBuilder
{
    // A matrix that cannot be inverted belongs to a shape without an inside. Whatever is in it, it gets one color.
    private static readonly Matrix3x2F64 s_noMatrix = new(double.NaN, 0, 0, double.NaN, 0, 0);

    private readonly GraphicsDevice? _device = device;

    /// <summary>The images of the draws. The renderer completes them when the textures are there.</summary>
    public readonly ImageBatches Images = new(maxTextures);

    /// <summary>Finds the batches of each pass, and puts the place of each texture into the paints. The passes must be there.</summary>
    public void CompleteImages()
    {
        foreach (ref var pass in Layers.Passes)
        {
            (pass.FirstBatch, pass.BatchCount) = Images.AddPass(Layers.GetRanges(pass));
        }
        if (Images.Batches.Length > 1)
        {
            // The ones of tiles that were not ready came last.
            Solids.AsSpan().Sort(static (left, right) => left.Draw.CompareTo(right.Draw));
        }
        foreach (ref readonly var use in Images.Uses)
        {
            for (var i = 0; i < use.PaintCount; i++)
            {
                AsImage(ref Paints.Paints.UnsafeGetRefAt(use.Paint + i)).Texture = (uint)use.Slot;
            }
        }
    }

    // When rebuilding after an upload failure, only use images that were prepared in this frame.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool HasFailed(in PictureContent content, in PictureCommand command)
        => (command.IsImage ? content.GetImage(command) : (content.GetSource(command) as ImagePattern)?.Image) is { } image && !_images.IsPrepared(GetDrawable(image));

    // An image is a rectangle with a paint.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddImageShape(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (command.Kind == PictureCommandKind.ImageInParts && !Paints.HasPlaceForParts)
        {
            _commandsLeft = 0;
        }
        else if (transform.IsAxisAligned)
        {
            AddRect(transform.TransformBounds(content.GetRect(command.Shape)), content, command, transform, clip);
        }
        else
        {
            AddShape(content, command, transform, clip);
        }
    }

    private int AddPattern(ImagePattern pattern, in Matrix3x2F64 transform)
    {
        ref readonly var image = ref GetImage(pattern.Image);
        var matrix = (pattern.Transform * transform).TryInvert(out var toImage) ? toImage : s_noMatrix;
        return Add(image, [AsPaint(GpuImage.Create(image, pattern.Image, new(PointF64.Zero, pattern.Image.Size), matrix, pattern.Filter, pattern.TileX, pattern.TileY, Paints.Target))], 0);
    }

    private int AddImage(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        var source = content.GetImage(command);
        ref readonly var image = ref GetImage(source);
        var filter = command.Filter;
        var matrix = transform.TryInvert(out var toShape) ? toShape : s_noMatrix;
        if (command.Kind == PictureCommandKind.Image)
        {
            var (pixels, destination) = content.GetImageRects(command.Shape);
            return Add(image, [Create(image, pixels, destination)], 0);
        }

        // The first paint says where the parts are, and the shader takes the one of the pixel. So they have no edges that could be seen.
        var parts = content.GetImageParts(command.Shape);
        Span<GpuPaint> paints = stackalloc GpuPaint[PaintTable.PaintsOfParts];
        var first = paints[1..];
        for (var i = 0; i < 9; i++)
        {
            var (pixels, destination) = parts.GetPart(i % 3, i / 3);
            first[i] = pixels.IsEmpty ? default : Create(image, pixels, destination);
        }
        var (outside, middle) = (content.GetRect(command.Shape), parts.Middle);
        var (left, right) = GetEdges(middle.Left - outside.Left, middle.Right - outside.Left, !parts.GetPart(0, 1).Source.IsEmpty, !parts.GetPart(2, 1).Source.IsEmpty);
        var (top, bottom) = GetEdges(middle.Top - outside.Top, middle.Bottom - outside.Top, !parts.GetPart(1, 0).Source.IsEmpty, !parts.GetPart(1, 2).Source.IsEmpty);
        paints[0] = GpuImage.CreateParts(matrix * Matrix3x2F64.CreateTranslation(-outside.Left, -outside.Top), Paints.Paints.Count + 1, new(left, top, right, bottom));
        return Add(image, paints, 1);

        // The middle of a pixel at the border can be outside of the destination. It must not get a part that is not there.
        static (double First, double Second) GetEdges(double first, double second, bool hasFirst, bool hasLast)
        {
            var hasMiddle = first < second;
            return (!hasFirst ? double.NegativeInfinity : hasMiddle || hasLast ? first : double.PositiveInfinity,
                !hasLast ? double.PositiveInfinity : hasMiddle || hasFirst ? second : double.NegativeInfinity);
        }

        GpuPaint Create(in CachedImage image, RectF64 pixels, RectF64 destination)
        {
            var (x, y) = (pixels.Width / destination.Width, pixels.Height / destination.Height);
            var toImage = matrix * new Matrix3x2F64(x, 0, 0, y, pixels.Left - destination.Left * x, pixels.Top - destination.Top * y);
            return AsPaint(GpuImage.Create(image, source, pixels, toImage, filter, ImageTile.Clamp, ImageTile.Clamp, Paints.Target));
        }
    }

    // Adds an image to the draw that comes next.
    private int Add(in CachedImage image, ReadOnlySpan<GpuPaint> paints, int firstImage)
    {
        var index = Paints.Paints.Count;
        foreach (ref readonly var paint in paints)
        {
            Paints.Paints.AddByRef(paint);
        }
        Images.Add(Draws.Count, image.Page!, index + firstImage, paints.Length - firstImage);
        return index;
    }

    private ref CachedImage GetImage(ImageSource source) => ref _images[GetDrawable(source) switch
    {
        Bitmap bitmap => _images.GetImage(bitmap, ImageTexture.NeedsFloat(bitmap.Format), isLive: false),
        WritableBitmap bitmap => _images.GetImage(bitmap, ImageTexture.NeedsFloat(bitmap.Format), isLive: true),
        TextureImage texture => _images.GetTexture(texture),
        _ => throw new NotSupportedException($"The renderer does not know {source.GetType()}."),
    }];

    // What stands for an image that this device cannot read.
    private ImageSource GetDrawable(ImageSource source)
    {
        if (source is TextureImage texture && (texture.IsDisposed || texture.Texture.Device != _device))
        {
            return source.FallbackBitmap ?? throw (texture.IsDisposed
                ? new ObjectDisposedException(nameof(TextureImage), $"The texture of an image is disposed, and there is no {nameof(TextureImage.Fallback)}.")
                : new NotSupportedException($"The texture of an image belongs to another device, and there is no {nameof(TextureImage.Fallback)}."));
        }
        return source;
    }

    private static GpuPaint AsPaint(in GpuImage image) => Unsafe.BitCast<GpuImage, GpuPaint>(image);

    private static ref GpuImage AsImage(ref GpuPaint paint) => ref Unsafe.As<GpuPaint, GpuImage>(ref paint);
}
