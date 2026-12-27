// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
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

    // For a large image, of which a draw only gets the visible part: the clip, and the pixels that it has if these are not all.
    private int _clipOfImage;
    private Rect32 _validPixels;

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
            return source is PictureImage picture && !HasPixels(picture, content, command, matrix, clip) || LacksMemory(source, command);
        }
        var slot = source;
        var shown = Slots.Get(slot);
        if (shown.IsCyclic && !IsOutside(content.GetBoundsInPixels(command, matrix), clip))
        {
            AddLimit(RenderLimitKinds.Nesting);
        }
        if (command.Kind != PictureCommandKind.Image)
        {
            return !shown.IsWhole || (shown.Image is PictureImage inPattern && !HasPixels(inPattern, content, command, matrix, clip)) || LacksMemory(slot, command);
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
            || (shown.Image is PictureImage inPicture && !HasPixels(inPicture, innerContent, inner, transform, clip)) || LacksMemory(slot, command))
        {
            return true;
        }
        if (shown.IsWhole)
        {
            AddImageShape(innerContent, inner, transform, clip);
            return true;
        }
        var index = GetImage(slot);
        if (_images[index].Large is { } large)
        {
            _validPixels = ImageLevels.GetPixelsOfCopy(shown.ValidArea, shown.Image!.Size, large.Size, large.Size);
            if (!_validPixels.IsEmpty)
            {
                try
                {
                    AddImageShape(innerContent, inner, transform, clip);
                }
                finally
                {
                    _validPixels = default;
                }
            }
            return true;
        }
        var place = GetPlace(index);
        var drawable = GetDrawable(slot);
        var size = drawable is PictureImage { PixelSize: var pixelSize } ? pixelSize : drawable.Size;
        var valid = ImageLevels.GetPixelsOfCopy(shown.ValidArea, shown.Image!.Size, size, place.Size);
        if (!valid.IsEmpty)
        {
            var first = Paints.Paints.Length;
            AddImageShape(innerContent, inner, transform, clip);
            ImagePaints.Cut(Paints.Paints[first..], innerContent, inner, place, valid);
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
    private bool LacksMemory(ImageSource source, in PictureCommand command)
    {
        if (!_images.HasFailedImages)
        {
            return false;
        }
        var image = GetDrawable(source);
        if (_images.IsPrepared(image is VideoFrame frame ? frame.Video : image, isWhole: command.Kind != PictureCommandKind.Image))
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
        _clipOfImage = clip;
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
        var image = GetWholeImage(pattern.Image);
        var paint = ImagePaints.Create(pattern, transform, GetPlace(image, isStretched: true), Paints.Target);
        CheckCopy(image, ref paint);
        return Add(image, [paint]);
    }

    private int AddImage(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        if (command.Kind != PictureCommandKind.Image)
        {
            return AddParts(content, command, transform);
        }
        var image = GetImage(content.GetImage(command));
        return _images[image].Large is { } large ? AddLargeImage(large, content, command, transform) : AddImage(image, content, command, transform);
    }

    private int AddImage(int image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
        => Add(image, [ImagePaints.Create(content, command, transform, GetPlace(image), Paints.Target)]);

    // Large images and nine parts are rare, so the code for all other images stays short.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int AddLargeImage(LargeImage large, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        if (!TryAddWindow(large, content, command, transform, out var page, out var draw))
        {
            var valid = _validPixels.IsEmpty ? default : ImageLevels.GetHalvedPixels(_validPixels, large.Size, large.SmallLevel);
            if (!_validPixels.IsEmpty && valid.IsEmpty)
            {
                AddLimit(RenderLimitKinds.ImageSize); // No pixel of the copy covers only valid pixels
                return -1;
            }
            var copy = _images.GetSmallCopy(large);
            var place = GetPlace(copy, isStretched: content.GetImage(command).Size != large.Size);
            var paint = ImagePaints.Create(content, command, transform, place, Paints.Target);
            if (!valid.IsEmpty)
            {
                ImagePaints.Cut(new Span<GpuPaint>(ref paint), content, command, place, valid);
            }
            if (large.MinLevel == 0) // Lack of memory has its own limit
            {
                CheckCopy(copy, ref paint);
            }
            return Add(copy, [paint]);
        }
        _reducedBy |= draw.IsReduced ? RenderLimitKinds.ImageSize : RenderLimitKinds.None;
        Images.Add(Draws.Count, page, Paints.Add(draw.GetPaint(page.Window!)), 1);
        return Paints.Paints.Length - 1;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private int AddParts(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        var source = content.GetImage(command);
        var image = GetWholeImage(source);
        var stretched = _images[image].Page!.Window is { } copy && source.Size != copy.Image.Size;
        Span<GpuPaint> paints = stackalloc GpuPaint[PaintTable.PaintsOfParts];
        ImagePaints.CreateParts(content, command, transform, GetPlace(image, stretched), Paints.Target, Paints.Paints.Length, paints);
        foreach (ref var paint in paints[1..])
        {
            CheckCopy(image, ref paint);
        }
        return Add(image, paints);
    }

    private void CheckCopy(int index, ref GpuPaint paint)
    {
        if (_images[index].Page is { Window: { IsSmallCopy: true } copy } page && AsImage(ref paint).EnlargesCopy(page.Size, copy.Image.Size))
        {
            _reducedBy |= RenderLimitKinds.ImageSize;
        }
    }

    // Finds the page with the part of a large image that a command shows. The matrix moves its shape to the pixels of the target. Without a window, the draw gets
    // the small copy.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryAddWindow(
        LargeImage image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, [NotNullWhen(true)] out ImagePage? page, out LargeImageDraw draw)
    {
        var visible = _clips[_clipOfImage].Rect.Offset(new(-_way.Width, -_way.Height));
        page = null;
        if (TryGetDraw(image, content, command, transform, _validPixels, visible, out draw))
        {
            page = _images.GetWindow(image, draw);
            if (page is null)
            {
                _reducedBy |= RenderLimitKinds.ImageSize; // The frame needs too many parts, even if the small copy is not enlarged
            }
        }
        return page is not null;
    }

    // Both visible draws and those counted for a partial frame use the same coordinates.
    private bool TryGetDraw(LargeImage image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, Rect32 valid, RectF64 visible, out LargeImageDraw draw)
    {
        _images.Use(image);
        var (part, matrix) = ImagePaints.GetPart(content, command, transform);
        var original = content.GetImage(command).Size;
        if (original != image.Size)
        {
            // A fallback covers the texture, whatever its size.
            part = new ImagePlace(default, image.Size, 1, image.Colors).GetPart(part, original);
            matrix *= Matrix3x2F64.CreateScale((double)image.Size.Width / original.Width, (double)image.Size.Height / original.Height);
        }
        if (!valid.IsEmpty)
        {
            part = ImagePaints.Cut(part, valid);
        }
        return LargeImageDraw.TryCreate(image, _images.WindowLimits, part, matrix, command.Filter, visible, _view, Paints.Target, out draw);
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
    private ImagePlace GetPlace(int image, bool isStretched = false) => _images[image].GetPlace(canAddLevels: !_images.HasFailedImages && !_images.HasFailedLevels, isStretched);

    // The index of an image for a draw that can read all of it, and not only the visible part. A large image then has a smaller copy, or a texture of its own.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int GetWholeImage(ImageSource source)
    {
        var index = GetImage(source);
        if (_images[index].Large is not { } large)
        {
            return index;
        }
        _images.Use(large);
        return _images.GetWholeImage(large);
    }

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
