// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

// The pictures that a frame shows as images. Each is a small frame of its own, which is complete before the frame that shows it is built.
public sealed partial class VulkanRenderer
{
    // Small images of one level are drawn together, in one pass.
    private const int MaxPackedLength = 256;
    private const int MaxPackLength = 2048;

    private readonly LayerTargets _pictureTargets;
    private readonly CommandBuffer _pictureCommands;
    private readonly LayerPage _pack = new();
    private PictureImagePlan _picturePlan = new();
    private PictureRecorder _packRecorder = new();
    private UnsafeList<PictureImage> _packedImages = new();
    private UnsafeList<Point32> _packedPlaces = new();

    /// <summary>Gets how many frames the pictures needed that the last frame shows as images. Small ones share one.</summary>
    internal int PictureDraws { get; private set; }

    // What can be kept is drawn with commands of the renderer that are submitted at once: the ones of the caller can come later, twice or never. What shows a
    // texture of the application is drawn with those, because only then its pixels are the right ones.
    private void DrawPictures(CommandBuffer commands, Framebuffer framebuffer, in PictureContent content, in PixelArea area, in RenderOptions options)
    {
        _images.SetPictureOptions(options, _frameSlots);
        try
        {
            _picturePlan.Find(content, options.Transform, area, _frameSlots, _images);
            var steps = _picturePlan.Steps;
            var count = 0;
            while (count < steps.Length && !steps[count].HasTexture)
            {
                count++;
            }
            if (count > 0)
            {
                try
                {
                    _pictureCommands.Begin(CommandBufferBeginFlags.OneTime);
                    DrawSteps(_pictureCommands, framebuffer, steps[..count], options);
                    _pictureCommands.End();
                    _device.Submit(_pictureCommands);
                }
                finally
                {
                    _pictureCommands.Reset();
                }
            }
            DrawSteps(commands, framebuffer, steps[count..], options);
        }
        finally
        {
            _picturePlan.Clear();
            _images.SetPictureOptions(default, null);
            ClearPack();
        }
    }

    private void DrawSteps(CommandBuffer commands, Framebuffer framebuffer, ReadOnlySpan<PictureImageStep> steps, in RenderOptions options)
    {
        var maxLength = Math.Min(MaxPackLength, _images.MaxPictureSize);
        for (var i = 0; i < steps.Length; i++)
        {
            var image = steps[i].Image;
            var size = _images[_images.FindPicture(image)].Size;
            if (Math.Max(size.Width, size.Height) > MaxPackedLength || image.Picture.Depth >= Picture.MaxDepth || (image.Picture.Content.Effects & PictureEffects.Blends) != 0)
            {
                DrawPicture(commands, framebuffer, image, options); // A mode would see the images beside it
            }
            else
            {
                if (_packedImages.Count > 0 && _packedImages[0].BlendSpace != image.BlendSpace)
                {
                    DrawPack(commands, framebuffer, options); // One pass mixes in one way
                }
                if (!_pack.TryAdd(size, new(maxLength, maxLength), out var place))
                {
                    DrawPack(commands, framebuffer, options);
                    _pack.TryAdd(size, new(maxLength, maxLength), out place);
                }
                _packedImages.Add(image);
                _packedPlaces.Add(place);
            }
            if (i + 1 == steps.Length || steps[i + 1].Level != steps[i].Level)
            {
                DrawPack(commands, framebuffer, options); // The next ones can show these
            }
        }
    }

    // Draws the images that are in the pack, and begins another one.
    private void DrawPack(CommandBuffer commands, Framebuffer framebuffer, in RenderOptions options)
    {
        var images = _packedImages.AsSpan();
        if (images.Length > 1)
        {
            _packRecorder.Clear();
            for (var i = 0; i < images.Length; i++)
            {
                var (size, place) = (_images[_images.FindPicture(images[i])].Size, _packedPlaces[i]);
                using (_packRecorder.Clip(RectF64.FromSize(place.X, place.Y, size.Width, size.Height)))
                {
                    _packRecorder.Draw(images[i].Picture, images[i].GetMatrix(size) * Matrix3x2F64.CreateTranslation(place.X, place.Y));
                }
            }
        }
        if (images.Length <= 1 || !TryDraw(commands, framebuffer, _packRecorder.Content, Matrix3x2F64.Identity, _pack.Size, images, _packedPlaces.AsSpan(), isPack: true, options))
        {
            // Something is missing, and nobody knows in which one.
            foreach (var image in images)
            {
                DrawPicture(commands, framebuffer, image, options);
            }
        }
        ClearPack();
    }

    private void ClearPack()
    {
        _pack.Clear(null, 0);
        _packedImages.Clear();
        _packedPlaces.Clear();
        _packRecorder.Clear();
    }

    private void DrawPicture(CommandBuffer commands, Framebuffer framebuffer, PictureImage image, in RenderOptions options)
    {
        var size = _images[_images.FindPicture(image)].Size;
        if (!TryDraw(commands, framebuffer, image.Picture.Content, image.GetMatrix(size), size, new(in image), [default], isPack: false, options))
        {
            _images[_images.FindPicture(image)].State!.LeaveOut(RenderLimitKinds.Memory);
        }
    }

    // Draws images into a target, and copies them to their pages. Returns false if there is no memory for the target, or if something is missing in a pack.
    private bool TryDraw(CommandBuffer commands, Framebuffer framebuffer, in PictureContent content, in Matrix3x2F64 matrix, Size32 size, ReadOnlySpan<PictureImage> images, ReadOnlySpan<Point32> places, bool isPack, in RenderOptions options)
    {
        var frameOptions = PictureImageState.GetOptions(images[0], options, matrix);
        TargetPlan.TryCreate(PixelFormat.R16_G16_B16_A16_Float, frameOptions, out var plan);
        plan = (content.Effects & PictureEffects.Blends) != 0 ? plan.WithWorkingTarget() : plan;
        var hasWorkingTarget = plan.WorkingFormat is not null;
        var target = _pictureTargets.TryTake(size, hasDepth: !hasWorkingTarget);
        var workingTarget = hasWorkingTarget && target is not null ? _pictureTargets.TryTake(size, hasDepth: true) : null;
        try
        {
            if (target is null || (hasWorkingTarget && workingTarget is null))
            {
                return false;
            }
            PixelArea view = new Rect32(Point32.Zero, size);
            var planePixelsUsed = 0L;
            if ((content.Effects & PictureEffects.HasPlanes) != 0)
            {
                var maxPixels = LayerPlan.GetMaxPixels(size);
                var pixelsLeft = maxPixels;
                PreparePlanes(commands, framebuffer, content, view[0], frameOptions, ref pixelsLeft);
                planePixelsUsed = maxPixels - pixelsLeft;
            }
            var savedPlanes = _frame.PreparedPlanes;
            var savedUsed = _frame.PlanePixelsUsed;
            _frame.PreparedPlanes = _preparedPlanes.Items.Count > 0 ? _preparedPlanes : null;
            _frame.PlanePixelsUsed = planePixelsUsed;
            RenderResult result;
            try
            {
                result = DrawFrame(commands, new(target.Framebuffer, workingTarget, view[0], plan, FrameExtent.Small, framebuffer), content, frameOptions, view, view);
            }
            finally
            {
                _frame.PreparedPlanes = savedPlanes;
                _frame.PlanePixelsUsed = savedUsed;
            }
            PictureDraws++;
            if (isPack && result != default)
            {
                return false;
            }
            Copy(commands, target.Texture, images, places, result);
            return true;
        }
        finally
        {
            if (target is not null)
            {
                _pictureTargets.Return(target);
            }
            if (workingTarget is not null)
            {
                _pictureTargets.Return(workingTarget);
            }
        }
    }

    private void Copy(CommandBuffer commands, Texture source, ReadOnlySpan<PictureImage> images, ReadOnlySpan<Point32> places, RenderResult result)
    {
        for (var i = 0; i < images.Length; i++)
        {
            ref var image = ref _images[_images.FindPicture(images[i])];
            if (image.Page is not { } page || _imageStore.GetTarget(page) is not { } texture)
            {
                image.State!.LeaveOut(RenderLimitKinds.Memory);
                continue;
            }
            commands.CopyTexture(source, (uint)places[i].X, (uint)places[i].Y, 0, 0, 0, texture.Texture, (uint)image.Place.X, (uint)image.Place.Y, 0, 0, 0, (uint)image.Size.Width, (uint)image.Size.Height, 1, 1);
            if (!page.IsShared && !page.IsDrawnByFrames)
            {
                texture.Readers.Add(commands.CurrentRecording); // It writes the texture, but for another recording this is the same
            }
            page.Texture = texture;
            image.IsDrawn = true;
            image.HasLevels = false; // The frame that needs them makes them
            image.State!.SetDrawn(result, isReduced: image.Size != images[i].Size);
        }
    }

    private void TrimPictures()
    {
        _pictureTargets.Clear();
        (_picturePlan, _packRecorder) = (new(), new());
        (_packedImages, _packedPlaces) = (new(), new());
    }
}
