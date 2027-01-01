// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Gpu;

// The images of a frame. Each one is among the paints, and has a place in the array of textures.
internal sealed partial class FrameBuilder
{
    private readonly GraphicsDevice? _device = device;

    /// <summary>The images of the draws. The renderer completes them when the textures are there.</summary>
    public readonly ImageBatches Images = new(maxTextures);

    /// <summary>What the slots show in this frame. The renderer sets it.</summary>
    public FrameSlots Slots = new();

    private int _clipOfImage;
    private double? _headroom;

    // A partly valid slot can be missing altogether. Choose its window or its valid pixels before adding the shape.
    private LargeImageDraw _slotWindow;
    private Rect32 _validCopyPixels;

    /// <summary>Gets whether an image of the frame is a video.</summary>
    public bool HasVideos { get; private set; }

    /// <summary>Finds the batches of each pass, and puts the place of each texture into the paints. The passes must be there.</summary>
    public void CompleteImages()
    {
        foreach (ref var pass in Layers.Passes)
        {
            (pass.FirstBatch, pass.BatchCount) = Images.AddPass(Layers.GetRanges(pass));
            if (pass.IsSeamless && pass.BatchCount > 1)
            {
                // A batch resolves its samples. Only a break within one layer can leave a seam.
                foreach (ref readonly var batch in Images.Batches.Slice(pass.FirstBatch + 1, pass.BatchCount - 1))
                {
                    if (Layers.SplitsLayer(batch.FirstDraw))
                    {
                        _reducedBy |= RenderLimitKinds.SeamlessLayers;
                        break;
                    }
                }
            }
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
                page.NeedLevels(image.FirstLevel + (image.NextShare > 0 ? 2 : 1));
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
            if (source is PictureImage picture && !HasPixels(picture, content, command, matrix, clip))
            {
                return true;
            }
            if (!_images.HasFailedImages)
            {
                return false;
            }
            double? patternMaxHeadroom = null;
            // A repeating part can have its own upload. On a retry check the same bitmap as AddPattern.
            if (!command.IsImage && content.GetSource(command) is ImagePattern pattern)
            {
                var toPixels = command.Transform == 0 ? matrix : content.GetTransform(command.Transform) * matrix;
                source = ImagePaints.GetImage(pattern, GetMatrixOfPaint(toPixels), _images.WindowLimits.MaxTextureSize);
                patternMaxHeadroom = pattern.MaxHeadroom;
            }
            return LacksMemory(source, command, command.IsImage ? content.GetMaxHeadroom(command) : patternMaxHeadroom);
        }
        var slot = source;
        var shown = Slots.Get(slot);
        if (shown.IsCyclic && !IsOutside(content.GetBoundsInPixels(command, matrix), clip))
        {
            AddLimit(RenderLimitKinds.Nesting);
        }
        var commandMaxHeadroom = command.IsImage ? content.GetMaxHeadroom(command) : (content.GetSource(command) as ImagePattern)?.MaxHeadroom;
        if (command.Kind != PictureCommandKind.Image)
        {
            return !shown.IsWhole || (shown.Image is PictureImage inPattern && !HasPixels(inPattern, content, command, matrix, clip)) || LacksMemory(slot, command, commandMaxHeadroom);
        }
        Span<double> numbers = stackalloc double[SlotContent.MaxNumbers];
        var drawable = shown.Image?.FallbackBitmap is null ? shown.Image : GetDrawable(shown.Image);
        if (!shown.TryCreateCommand(content, command, slot.Size, drawable, numbers, out var inner))
        {
            return true;
        }
        object image = drawable;
        var innerContent = content with { Numbers = numbers, Objects = new(in image) };
        var transform = command.Transform == 0 ? matrix : content.GetTransform(command.Transform) * matrix;
        if (IsOutside(transform.TransformBounds(innerContent.GetRect(inner.Shape)), clip)
            || (shown.Image is PictureImage inPicture && !HasPixels(inPicture, innerContent, inner, transform, clip)) || LacksMemory(slot, command, commandMaxHeadroom))
        {
            return true;
        }
        if (shown.IsWhole)
        {
            AddImageShape(innerContent, inner, transform, clip);
            return true;
        }
        var index = GetImage(drawable, skipGainMap: command.HasTint, maxHeadroom: commandMaxHeadroom);
        if (_images[index].Large is { } large)
        {
            var available = ImageLevels.GetPixelsOfCopy(shown.ValidArea, shown.Image!.Size, large.Size, large.Size);
            if (available.IsEmpty)
            {
                AddLimit(RenderLimitKinds.ImageSize);
                return true;
            }
            // Even a transparent paint would hide what is below the rectangle in the opaque pass.
            if (!TryGetDraw(large, innerContent, inner, GetMatrixOfPaint(transform), clip, available, out _slotWindow))
            {
                _validCopyPixels = ImageLevels.GetHalvedPixels(available, large.Size, large.SmallLevel);
                if (_validCopyPixels.IsEmpty)
                {
                    AddLimit(RenderLimitKinds.ImageSize);
                    return true;
                }
            }
            try
            {
                AddImageShape(innerContent, inner, transform, clip);
            }
            finally
            {
                FieldHelper.Clear(ref _slotWindow);
                FieldHelper.Clear(ref _validCopyPixels);
            }
            return true;
        }
        var place = GetPlace(index);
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
            AddLimit(_images.PicturesOmittedBy);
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
    private bool LacksMemory(ImageSource source, in PictureCommand command, double? maxHeadroom)
    {
        if (!_images.HasFailedImages)
        {
            return false;
        }
        var image = GetDrawable(source);
        var isWhole = command.Kind != PictureCommandKind.Image;
        if (image is GainMapImage gainMap)
        {
            var weight = command.HasTint ? 0.0 : GetGainMapWeight(gainMap, maxHeadroom);
            if (weight != 0.0)
            {
                if (_images.IsGainMapPrepared(gainMap, weight, isWhole))
                {
                    return false;
                }
                AddLimit(RenderLimitKinds.Memory);
                return true;
            }
            // Zero weight draws gainMap.Base directly without HDR roll-off (matching GetGainMap).
            if (_images.IsPrepared(gainMap.Base, isWhole))
            {
                return false;
            }
            AddLimit(RenderLimitKinds.Memory);
            return true;
        }
        if (image is Bitmap hdrBitmap && !command.HasTint && TryGetBitmapRollOffHeadroom(hdrBitmap, maxHeadroom, out var bmpHeadroom))
        {
            if (_images.IsGainMapPrepared(hdrBitmap, bmpHeadroom, isWhole))
            {
                return false;
            }
            AddLimit(RenderLimitKinds.Memory);
            return true;
        }
        if (image is VideoFrame videoFrame && !command.HasTint
            && GainMapFormula.TryGetRollOffHeadroom(_headroom, maxHeadroom, videoFrame.Video.Format.EffectivePeakLuminance, out var vidHeadroom))
        {
            if (_images.IsGainMapPrepared(videoFrame.Video, vidHeadroom, isWhole: false))
            {
                return false;
            }
            AddLimit(RenderLimitKinds.Memory);
            return true;
        }
        if (_images.IsPrepared(image is VideoFrame frame ? frame.Video : image, isWhole))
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
        // A draw without its tint could still hide what is below it in the depth pass.
        if (command.Kind == PictureCommandKind.ImageInParts && !Paints.HasPlaceForParts || command.HasTint && !Paints.HasPlaceForTint)
        {
            AddLimit(RenderLimitKinds.Shapes);
            _commandsLeft = 0;
        }
        else if (_isSharp)
        {
            AddSharpShape(content, command, transform, clip);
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
        var source = ImagePaints.GetImage(pattern, transform, _images.WindowLimits.MaxTextureSize);
        var image = GetWholeImage(source, maxHeadroom: pattern.MaxHeadroom);
        var paint = ImagePaints.Create(pattern, source, transform, GetPlace(image), Paints.Target);
        CheckCopy(image, ref paint);
        return Add(image, paint);
    }

    private int AddImage(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        if (!command.HasTint)
        {
            return AddUntintedImage(content, command, transform);
        }
        if (!Paints.TryAddTint(GetValues(content.GetTint(command)), out var tint))
        {
            return -1;
        }
        var index = AddUntintedImage(content, command, transform);
        ImagePaints.SetTint(Paints.Paints[index..], tint);
        return index;
    }

    private int AddUntintedImage(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        if (command.Kind != PictureCommandKind.Image)
        {
            return AddParts(content, command, transform);
        }
        var source = content.GetImage(command);
        var image = source is Bitmap { Format: not BitmapFormat.RgbaF16Linear } bitmap
            ? _images.GetImage(bitmap, bitmap.Format.NeedsFloat, isLive: false)
            : GetImage(source, skipGainMap: command.HasTint, maxHeadroom: command.HasMaxHeadroom ? content.GetMaxHeadroom(command) : null);
        if (_images[image].Large is { } large)
        {
            return AddLargeImage(large, content, command, transform);
        }
        return Add(image, ImagePaints.Create(content, command, transform, GetPlace(image), Paints.Target));
    }

    // Large images and nine parts are rare, so the code for all other images stays short.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int AddLargeImage(LargeImage large, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        if (!_slotWindow.Area.IsEmpty)
        {
            return AddWindow(large, _slotWindow);
        }
        if (_validCopyPixels.IsEmpty && TryGetDraw(large, content, command, transform, _clipOfImage, default, out var draw))
        {
            return AddWindow(large, draw);
        }
        var copy = _images.GetSmallCopy(large);
        var place = GetPlace(copy, canBeReduced: true);
        var paint = ImagePaints.Create(content, command, transform, place, Paints.Target);
        if (!_validCopyPixels.IsEmpty)
        {
            ImagePaints.Cut(new Span<GpuPaint>(ref paint), content, command, place, _validCopyPixels);
        }
        if (large.MinLevel == 0) // Lack of memory has its own limit
        {
            CheckCopy(copy, ref paint);
        }
        return Add(copy, paint);
    }

    private int AddWindow(LargeImage large, in LargeImageDraw draw)
    {
        var page = _images.GetWindow(large, draw);
        _reducedBy |= draw.IsReduced ? RenderLimitKinds.ImageSize : RenderLimitKinds.None;
        Images.Add(Draws.Count, page, Paints.Add(draw.GetPaint(page.Window!)), 1);
        return Paints.Paints.Length - 1;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private int AddParts(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        var source = content.GetImage(command);
        var image = GetWholeImage(source, skipGainMap: command.HasTint, maxHeadroom: content.GetMaxHeadroom(command));
        Span<GpuPaint> paints = stackalloc GpuPaint[PaintTable.PaintsOfParts];
        ImagePaints.CreateParts(content, command, transform, GetPlace(image, canBeReduced: true), Paints.Target, Paints.Paints.Length, paints);
        var index = Paints.Add(paints[0]); // The paint before the parts has no texture.
        var needsLevels = false;
        foreach (ref var paint in paints[1..])
        {
            CheckCopy(image, ref paint);
            needsLevels |= AsImage(ref paint).HasNextLevels;
            Paints.Add(paint);
        }
        if (needsLevels)
        {
            _images.UseLevels(image);
        }
        Images.Add(Draws.Count, _images[image].Page!, index + 1, paints.Length - 1);
        return index;
    }

    private void CheckCopy(int index, ref GpuPaint paint)
    {
        if (_images[index].Page is { Window: { IsSmallCopy: true } copy } page && AsImage(ref paint).EnlargesCopy(page.Size, copy.Image.Size))
        {
            _reducedBy |= RenderLimitKinds.ImageSize;
        }
    }

    // Choose a window without reserving a texture. The shape can still be clipped out.
    private bool TryGetDraw(LargeImage image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip, Rect32 valid, out LargeImageDraw draw)
    {
        var visible = _clips[clip].Rect.Offset(new(-_wayOfPaints.Width, -_wayOfPaints.Height));
        _images.Use(image);
        var (part, matrix) = ImagePaints.GetPart(content, command, transform);
        var original = content.GetImage(command).Size;
        if (original != image.Size)
        {
            part = ImagePlace.MapPart(part, original, image.Size);
            matrix *= Matrix3x2F64.CreateScale((double)image.Size.Width / original.Width, (double)image.Size.Height / original.Height);
        }
        if (!valid.IsEmpty)
        {
            part = ImagePaints.Cut(part, valid);
        }
        return LargeImageDraw.TryCreate(image, _images.GetWindowLimits(image), part, matrix, command.Filter, visible, _view.Size, Paints.Target, out draw);
    }

    // Adds an image to the draw that comes next.
    private int Add(int image, in GpuPaint paint)
    {
        var index = Paints.Add(paint);
        if (AsImage(ref Paints.Paints[index]).HasNextLevels)
        {
            _images.UseLevels(image);
        }
        Images.Add(Draws.Count, _images[image].Page!, index, 1);
        return index;
    }

    // If something has failed, the frame is built again after all levels are made.
    private ImagePlace GetPlace(int image, bool canBeReduced = false)
    {
        ref var entry = ref _images[image];
        var levels = entry.HasLevels || !_images.HasFailedImages && !_images.HasFailedLevels ? entry.Levels : 1;
        // Only a large image or nine parts can use the grid of the small copy. A pattern stretches it to the whole period.
        return canBeReduced && entry.Page?.Window is { IsSmallCopy: true } copy
            ? new(entry.Place, entry.Size, levels, entry.Colors, copy.Level, copy.Image.Size)
            : new(entry.Place, entry.Size, levels, entry.Colors);
    }

    // The index of an image for a draw that can read all of it, and not only the visible part. A large image then has a smaller copy, or a texture of its own.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int GetWholeImage(ImageSource source, bool skipGainMap = false, double? maxHeadroom = null)
    {
        var index = GetImage(source, skipGainMap, maxHeadroom);
        if (_images[index].Large is not { } large)
        {
            return index;
        }
        _images.Use(large);
        return _images.GetWholeImage(large);
    }

    // The index of an image in the cache.
    private int GetImage(ImageSource source, bool skipGainMap = false, double? maxHeadroom = null) => GetDrawable(source) switch
    {
        Bitmap { Format: not BitmapFormat.RgbaF16Linear } bitmap => _images.GetImage(bitmap, bitmap.Format.NeedsFloat, isLive: false),
        Bitmap bitmap => GetBitmap(bitmap, skipGainMap, maxHeadroom),
        WritableBitmap bitmap => _images.GetImage(bitmap, bitmap.Format.NeedsFloat, isLive: true),
        TextureImage texture => _images.GetTexture(texture),
        PictureImage picture => _images.GetPicture(picture),
        VideoFrame frame => GetVideo(frame.Video, skipGainMap, maxHeadroom),
        GainMapImage gainMap => skipGainMap ? GetBitmap(gainMap.Base, skipGainMap: true, maxHeadroom: null) : GetGainMap(gainMap, maxHeadroom),
        _ => throw new NotSupportedException($"The renderer does not know {source.GetType()}."),
    };

    private int GetBitmap(Bitmap bitmap, bool skipGainMap, double? maxHeadroom)
        => !skipGainMap && TryGetBitmapRollOffHeadroom(bitmap, maxHeadroom, out var headroom)
            ? _images.GetRollOffBitmap(bitmap, headroom)
            : _images.GetImage(bitmap, bitmap.Format.NeedsFloat, isLive: false);

    private bool TryGetBitmapRollOffHeadroom(Bitmap bitmap, double? maxHeadroom, out double headroom)
    {
        if (bitmap.Format == BitmapFormat.RgbaF16Linear
            && GainMapFormula.TryGetRollOffHeadroom(_headroom, maxHeadroom, bitmap.PeakLuminance, out headroom))
        {
            return true;
        }
        headroom = 0.0;
        return false;
    }

    private int GetGainMap(GainMapImage source, double? maxHeadroom)
    {
        var weight = GetGainMapWeight(source, maxHeadroom);
        return weight == 0.0 ? _images.GetImage(source.Base, source.Base.Format.NeedsFloat, isLive: false) : _images.GetGainMap(source, weight);
    }

    private double GetGainMapWeight(GainMapImage source, double? maxHeadroom)
        => GainMapFormula.GetWeight(_headroom, maxHeadroom, source.Metadata);

    private int GetVideo(VideoImage video, bool skipGainMap, double? maxHeadroom)
    {
        HasVideos = true;
        if (!skipGainMap && GainMapFormula.TryGetRollOffHeadroom(_headroom, maxHeadroom, video.Format.EffectivePeakLuminance, out var headroom))
        {
            return _images.GetVideoRollOff(video, headroom);
        }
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
        if (source is GpuRenderer.SurfaceTexture texture)
        {
            source = texture.Image;
        }
        return source switch
        {
            TextureImage image when image.IsDisposed || !GpuBackend.CanRead(_device, image.DeviceTexture) => GetFallback(image, nameof(TextureImage), image.IsDisposed),
            VideoFrame { Textures: { Y: { } plane } textures } when textures.IsDisposed || !GpuBackend.CanRead(_device, plane.Target) => GetFallback(source, nameof(VideoImage), textures.IsDisposed),
            TextureImage or VideoFrame => source,
            { FallbackBitmap: { } fallback } => fallback, // It belongs to the renderer of another package, for Vulkan or for Metal
            _ => source,
        };

        static Bitmap GetFallback(ImageSource source, string name, bool isDisposed) => source.FallbackBitmap ?? throw (isDisposed
            ? new ObjectDisposedException(name, $"The texture of an image is disposed, and there is no {nameof(TextureImage.Fallback)}.")
            : new NotSupportedException($"The texture of an image belongs to another device, and there is no {nameof(TextureImage.Fallback)}."));
    }

    private static ref GpuImage AsImage(ref GpuPaint paint) => ref Unsafe.As<GpuPaint, GpuImage>(ref paint);
}
