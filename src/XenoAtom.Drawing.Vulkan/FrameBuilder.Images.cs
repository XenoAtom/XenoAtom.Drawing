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

    /// <summary>What the slots show in this frame. The renderer sets it.</summary>
    public FrameSlots Slots = new();

    /// <summary>Gets whether an image of the frame is a video.</summary>
    public bool HasVideos { get; private set; }

    /// <summary>Finds the batches of each pass, and puts the place of each texture into the paints. The passes must be there.</summary>
    public void CompleteImages()
    {
        foreach (ref var pass in Layers.Passes)
        {
            (pass.FirstBatch, pass.BatchCount) = Images.AddPass(Layers.GetRanges(pass));
        }
        foreach (ref readonly var use in Images.Uses)
        {
            for (var i = 0; i < use.PaintCount; i++)
            {
                AsImage(ref Paints.Paints[use.Paint + i]).Texture = (uint)use.Slot;
            }
        }
    }

    // Says how many levels of each video the frame reads, because no others are made.
    private void CompleteVideos()
    {
        foreach (ref readonly var use in Images.Uses)
        {
            if (use.Page is not ImagePage { IsVideo: true } page)
            {
                continue;
            }
            for (var i = 0; i < use.PaintCount; i++)
            {
                ref readonly var image = ref AsImage(ref Paints.Paints[use.Paint + i]);
                page.NeedLevels((int)image.Level + (image.NextShare > 0 ? 2 : 1));
            }
        }
    }

    // Draws a command with a slot, and leaves out one whose image has no memory. Returns false for all others, which the loop draws.
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryAddSlot(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, int clip)
    {
        if (FrameSlots.GetImage(content, command) is not { } source)
        {
            return false;
        }
        if (!source.IsSlot)
        {
            return source is PictureImage picture && !HasPixels(picture, content, command, matrix, clip) || LacksMemory(source);
        }
        var slot = source;
        var shown = Slots.Get(slot);
        if (shown.IsCyclic && !IsOutside(content.GetBoundsInPixels(command, matrix), clip))
        {
            AddLimit(RenderLimitKinds.Nesting);
        }
        if (command.Kind != PictureCommandKind.Image)
        {
            return !shown.IsWhole || (shown.Image is PictureImage inPattern && !HasPixels(inPattern, content, command, matrix, clip)) || LacksMemory(slot);
        }
        Span<double> numbers = stackalloc double[8];
        if (!shown.TryCreateCommand(content, command, slot.Size, numbers, out var inner))
        {
            return true;
        }
        object image = shown.Image!;
        var innerContent = content with { Numbers = numbers, Objects = new(in image) };
        var transform = command.Transform == 0 ? matrix : content.GetTransform(command.Transform) * matrix;
        if (IsOutside(transform.TransformBounds(innerContent.GetRect(inner.Shape)), clip)
            || (shown.Image is PictureImage inPicture && !HasPixels(inPicture, innerContent, inner, transform, clip)) || LacksMemory(slot))
        {
            return true;
        }
        if (shown.IsWhole)
        {
            AddImageShape(innerContent, inner, transform, clip);
            return true;
        }
        var place = GetPlace(GetImage(slot));
        var drawable = GetDrawable(slot);
        var size = drawable is PictureImage { PixelSize: var pixelSize } ? pixelSize : drawable.Size;
        var valid = ImageLevels.GetPixelsOfCopy(shown.ValidArea, shown.Image!.Size, size, place.Size);
        if (!valid.IsEmpty)
        {
            var first = Paints.Paints.Length;
            AddImageShape(innerContent, inner, transform, clip);
            ImagePaints.Cut(Paints.Paints[first..], innerContent, inner, place, valid);
        }
        else if (place.Size != drawable.Size)
        {
            // The image is larger than a texture, and no pixel of its smaller copy only covers valid ones.
            _reducedBy |= RenderLimitKinds.ImageSize;
        }
        return true;
    }

    // Whether a picture image can be drawn here. If something is missing in it, the frame says so too.
    private bool HasPixels(PictureImage image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, int clip)
    {
        if (IsOutside(content.GetBoundsInPixels(command, matrix), clip))
        {
            return false; // Then it may have no pixels
        }
        if (Slots.GetInfo(image).IsCyclic)
        {
            AddLimit(RenderLimitKinds.Nesting);
            return false;
        }
        if (GetState(image) is not { } state)
        {
            return false;
        }
        (_omittedBy, _reducedBy) = (_omittedBy | state.Result.OmittedBy, _reducedBy | state.Result.ReducedBy);
        return state.HasPixels;
    }

    // What is known of the pixels of a picture image, or null if this frame does not need it.
    private PictureImageState? GetState(PictureImage image) => _images.FindPicture(image) is >= 0 and var index ? _images[index].State : null;

    // Whether an image has no pixels in some places: a slot without a content, or with a part of one, or a picture that is not drawn.
    private bool HasHoles(ImageSource image)
    {
        if (image.IsSlot)
        {
            var shown = Slots.Get(image);
            return !shown.IsWhole || HasHoles(shown.Image!);
        }
        return image is PictureImage picture && GetState(picture) is not { HasPixels: true };
    }

    // When rebuilding after an upload failure, only use images that were prepared in this frame.
    private bool LacksMemory(ImageSource source)
    {
        if (!_images.HasFailedImages)
        {
            return false;
        }
        var image = GetDrawable(source);
        if (_images.IsPrepared(image is VideoFrame frame ? frame.Video : image))
        {
            return false;
        }
        AddLimit(RenderLimitKinds.Memory);
        return true;
    }

    // An image is a rectangle with a paint.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddImageShape(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (command.Kind == PictureCommandKind.ImageInParts && !Paints.HasPlaceForParts)
        {
            AddLimit(RenderLimitKinds.Shapes);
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
        var image = GetImage(pattern.Image);
        return Add(image, [ImagePaints.Create(pattern, transform, GetPlace(image), Paints.Target)]);
    }

    private int AddImage(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        var image = GetImage(content.GetImage(command));
        if (command.Kind == PictureCommandKind.Image)
        {
            return Add(image, [ImagePaints.Create(content, command, transform, GetPlace(image), Paints.Target)]);
        }
        Span<GpuPaint> paints = stackalloc GpuPaint[PaintTable.PaintsOfParts];
        ImagePaints.CreateParts(content, command, transform, GetPlace(image), Paints.Target, Paints.Paints.Length, paints);
        return Add(image, paints);
    }

    // Adds an image to the draw that comes next.
    private int Add(int image, ReadOnlySpan<GpuPaint> paints)
    {
        var firstImage = paints.Length == PaintTable.PaintsOfParts ? 1 : 0; // The one before the parts has no texture
        var index = Paints.Paints.Length;
        foreach (ref readonly var paint in paints)
        {
            Paints.Add(paint);
        }
        foreach (ref var paint in Paints.Paints[(index + firstImage)..])
        {
            if (AsImage(ref paint).HasNextLevels)
            {
                _images.UseLevels(image);
                break;
            }
        }
        Images.Add(Draws.Count, _images[image].Page!, index + firstImage, paints.Length - firstImage);
        return index;
    }

    // If something has failed, the frame is built again after all levels are made.
    private ImagePlace GetPlace(int image) => _images[image].GetPlace(canAddLevels: !_images.HasFailedImages && !_images.HasFailedLevels);

    // The index of an image in the cache.
    private int GetImage(ImageSource source) => GetDrawable(source) switch
    {
        Bitmap bitmap => _images.GetImage(bitmap, bitmap.Format.NeedsFloat, isLive: false),
        WritableBitmap bitmap => _images.GetImage(bitmap, bitmap.Format.NeedsFloat, isLive: true),
        TextureImage texture => _images.GetTexture(texture),
        PictureImage picture => _images.GetPicture(picture),
        VideoFrame frame => GetVideo(frame.Video),
        _ => throw new NotSupportedException($"The renderer does not know {source.GetType()}."),
    };

    private int GetVideo(VideoImage video)
    {
        HasVideos = true;
        return _images.GetVideo(video);
    }

    // What a slot shows, and what stands for an image that this device cannot read.
    private ImageSource GetDrawable(ImageSource source)
    {
        if (source is Bitmap)
        {
            return source; // Most images
        }
        if (source.IsSlot)
        {
            source = Slots.Get(source).Image!;
        }
        if (source is VulkanRenderer.SurfaceTexture texture)
        {
            source = texture.Image;
        }
        return source switch
        {
            TextureImage image when image.IsDisposed || image.Texture.Device != _device => GetFallback(image, nameof(TextureImage), image.IsDisposed),
            VideoFrame { Textures: { Y: { } plane } textures } when textures.IsDisposed || plane.Target.Device != _device => GetFallback(source, nameof(VideoImage), textures.IsDisposed),
            _ => source,
        };

        static Bitmap GetFallback(ImageSource source, string name, bool isDisposed) => source.FallbackBitmap ?? throw (isDisposed
            ? new ObjectDisposedException(name, $"The texture of an image is disposed, and there is no {nameof(TextureImage.Fallback)}.")
            : new NotSupportedException($"The texture of an image belongs to another device, and there is no {nameof(TextureImage.Fallback)}."));
    }

    private static ref GpuImage AsImage(ref GpuPaint paint) => ref Unsafe.As<GpuPaint, GpuImage>(ref paint);
}
