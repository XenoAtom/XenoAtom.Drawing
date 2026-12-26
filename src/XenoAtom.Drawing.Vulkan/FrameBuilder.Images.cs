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
        return Add(image, [ImagePaints.Create(pattern, transform, image.GetPlace(), Paints.Target)]);
    }

    private int AddImage(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        ref readonly var image = ref GetImage(content.GetImage(command));
        if (command.Kind == PictureCommandKind.Image)
        {
            return Add(image, [ImagePaints.Create(content, command, transform, image.GetPlace(), Paints.Target)]);
        }
        Span<GpuPaint> paints = stackalloc GpuPaint[PaintTable.PaintsOfParts];
        ImagePaints.CreateParts(content, command, transform, image.GetPlace(), Paints.Target, Paints.Paints.Count, paints);
        return Add(image, paints);
    }

    // Adds an image to the draw that comes next.
    private int Add(in CachedImage image, ReadOnlySpan<GpuPaint> paints)
    {
        var firstImage = paints.Length == PaintTable.PaintsOfParts ? 1 : 0; // The one before the parts has no texture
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

    private static ref GpuImage AsImage(ref GpuPaint paint) => ref Unsafe.As<GpuPaint, GpuImage>(ref paint);
}
