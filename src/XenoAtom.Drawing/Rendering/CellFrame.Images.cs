// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

// The images of a frame. Each one is among the paints, as for the shaders.
internal sealed partial class CellFrame
{
    private UnsafeList<ImagePyramid> _images = new();
    private Rect32 _validPixels;

    /// <summary>Gets the images that the paints show. <see cref="GpuImage.Texture"/> is the index of one.</summary>
    public ReadOnlySpan<ImagePyramid> Images => _images.AsSpan();

    // Draws a command with a slot, and leaves out a picture image without pixels. Returns false for all others, which the loop draws.
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryAddSlot(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, int clip)
    {
        if (FrameSlots.GetImage(content, command) is not { IsSlot: true } slot)
        {
            return FrameSlots.GetImage(content, command) is PictureImage picture && !HasPixels(picture, content, command, matrix, clip);
        }
        var shown = _shared.Images.Slots.Get(slot);
        if (shown.IsCyclic && !RectF64.Intersect(content.GetBoundsInPixels(command, matrix), GetView(clip)).IsEmpty)
        {
            AddLimit(RenderLimitKinds.Nesting);
        }
        if (command.Kind != PictureCommandKind.Image)
        {
            return !shown.IsWhole || (shown.Image is PictureImage inPattern && !HasPixels(inPattern, content, command, matrix, clip));
        }
        Span<double> numbers = stackalloc double[SlotContent.MaxNumbers];
        var drawable = shown.Image?.FallbackBitmap ?? shown.Image;
        if (!shown.TryCreateCommand(content, command, slot.Size, drawable, numbers, out var part))
        {
            return true;
        }
        object image = drawable;
        var transform = command.Transform == 0 ? matrix : content.GetTransform(command.Transform) * matrix;
        var innerContent = content with { Numbers = numbers, Objects = new(in image) };
        if (shown.Image is PictureImage inner && !HasPixels(inner, innerContent, part, transform, clip))
        {
            return true;
        }
        if (shown.IsWhole)
        {
            AddImageShape(innerContent, part, transform, clip);
            return true;
        }
        var (levels, size, _) = GetLevels(shown.Image!, skipGainMap: command.HasTint, maxHeadroom: content.GetMaxHeadroom(command));
        var valid = ImageLevels.GetPixelsOfCopy(shown.ValidArea, shown.Image!.Size, size, size);
        if (levels.Reduction > 0)
        {
            // A whole pair elsewhere in the slot cannot stand in for the requested pixels.
            var source = ImageLevels.GetPixels(size, innerContent.GetImageRects(part.Shape).Source);
            valid = ImageLevels.GetHalvedPixels(Rect32.Intersect(valid, source), size, levels.Reduction);
        }
        if (!valid.IsEmpty)
        {
            _validPixels = valid;
            AddImageShape(innerContent, part, transform, clip);
            _validPixels = default;
        }
        else if (levels.Size != levels.ImageSize)
        {
            AddLimit(RenderLimitKinds.ImageSize); // No pixel of the smaller copy only covers valid ones
        }
        return true;
    }

    // Whether a picture image can be drawn here. If something is missing in it, the frame says so too.
    private bool HasPixels(PictureImage image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, int clip)
    {
        if (RectF64.Intersect(content.GetBoundsInPixels(command, matrix), GetView(clip)).IsEmpty)
        {
            return false; // Then it may have no pixels
        }
        if (_shared.Images.Slots.GetInfo(image).IsCyclic)
        {
            AddLimit(RenderLimitKinds.Nesting);
            return false;
        }
        if (_shared.Images.GetState(image) is not { } state)
        {
            return false;
        }
        AddLimits(state.Result);
        return state.HasPixels;
    }

    // An image is a rectangle with a paint.
    private void AddImageShape(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (_isSharp)
        {
            AddSharp(content, command, transform, clip);
        }
        else if (transform.IsAxisAligned)
        {
            AddRect(transform.TransformBounds(content.GetRect(command.Shape)), content, command, transform, clip);
        }
        else if (!IsFull)
        {
            AddShapeOrPath(content, command, transform, clip);
        }
        else
        {
            AddLimitOf(content, command, transform, clip);
        }
    }

    // Returns the index of the first paint of a command that has a source.
    private int AddPaint(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        if (command.IsImage)
        {
            return AddImage(content, command, transform);
        }
        var source = content.GetSource(command);
        if (source is not ImagePattern pattern)
        {
            return _paints.Add(source, transform);
        }
        var patternImage = ImagePaints.GetImage(pattern, transform);
        var image = GetPlace(patternImage, out var index, isPattern: true, maxHeadroom: pattern.MaxHeadroom);
        return AddImagePaints([ImagePaints.Create(pattern, patternImage, transform, image, _paints.Target)], index);
    }

    [SkipLocalsInit]
    private int AddImage(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        var tint = -1;
        if (command.HasTint && !_paints.TryAddTint(GetValues(content.GetTint(command)), out tint))
        {
            return -1;
        }
        var image = GetPlace(content.GetImage(command), out var index, skipGainMap: tint >= 0, maxHeadroom: content.GetMaxHeadroom(command));
        Span<GpuPaint> paints = stackalloc GpuPaint[command.Kind == PictureCommandKind.Image ? 1 : PaintTable.PaintsOfParts];
        if (paints.Length == 1)
        {
            paints[0] = ImagePaints.Create(content, command, transform, image, _paints.Target);
            if (!_validPixels.IsEmpty)
            {
                // A narrow valid part can need a larger level. Choose it before making the pixels.
                ImagePaints.Cut(paints, content, command, image, _validPixels);
            }
        }
        else
        {
            ImagePaints.CreateParts(content, command, transform, image, _paints.Target, _paints.Paints.Length, paints);
        }
        if (tint >= 0)
        {
            ImagePaints.SetTint(paints, tint);
        }
        return AddImagePaints(paints, index);
    }

    private int AddImagePaints(Span<GpuPaint> paints, int image)
    {
        var first = _paints.Paints.Length;
        foreach (ref var paint in paints)
        {
            // An image in nine parts also has a paint that says where they are, and maybe some without pixels.
            if ((GpuPaintKind)(paint.Flags & 0xFF) == GpuPaintKind.Image)
            {
                ref var part = ref Unsafe.As<GpuPaint, GpuImage>(ref paint);
                part.Texture = (uint)image;
                var levels = _images[image];
                levels.Prepare(part.FirstLevel, part.NextShare > 0, _shared.Reducer, _shared.GainMaps);
                if (levels.Size != levels.ImageSize && part.EnlargesCopy(levels.Size, levels.ImageSize))
                {
                    _reducedBy |= RenderLimitKinds.ImageSize;
                }
            }
            _paints.Add(paint);
        }
        return first;
    }

    // Finds the pixels of an image, and puts it into the list of the frame.
    private ImagePlace GetPlace(ImageSource source, out int index, bool isPattern = false, bool skipGainMap = false, double? maxHeadroom = null)
    {
        var (levels, _, colors) = GetLevels(source.IsSlot ? _shared.Images.Slots.Get(source).Image! : source, skipGainMap, maxHeadroom);
        index = _images.Count - 1;
        if (index < 0 || _images[index] != levels)
        {
            index++;
            _images.Add(levels);
        }
        // A pattern stretches even a partial last column or row to keep its period.
        return new(Point32.Zero, levels.Size, levels.LevelCount, colors, isPattern ? 0 : levels.Reduction, isPattern ? levels.Size : levels.ImageSize, levels.PartialLevels);
    }

    // The pixels of an image, and the size of what they come from. The largest level of a very large image is smaller.
    private (ImagePyramid Levels, Size32 Size, ImageColors Colors) GetLevels(ImageSource source, bool skipGainMap = false, double? maxHeadroom = null) => source switch
    {
        Bitmap { Format: not BitmapFormat.RgbaF16Linear } bitmap => (bitmap.Levels, bitmap.Size, bitmap.Colors),
        Bitmap bitmap => GetBitmapLevels(bitmap, skipGainMap, maxHeadroom),
        WritableBitmap bitmap => (_shared.Images.Get(bitmap), bitmap.Size, bitmap.Colors),
        SurfacePixels { Image: WritableBitmap bitmap } => (_shared.Images.Get(bitmap), bitmap.Size, bitmap.Colors),
        PictureImage image => (_shared.Images.Get(image), image.PixelSize, image.Colors),
        GainMapImage gainMap => skipGainMap ? (gainMap.Base.Levels, gainMap.Base.Size, gainMap.Base.Colors) : GetGainMapLevels(gainMap, maxHeadroom),
        { FallbackBitmap: { } bitmap } => GetBitmapLevels(bitmap, skipGainMap, maxHeadroom),
        _ => throw new NotSupportedException($"The renderer does not know {source.GetType()}."),
    };

    private (ImagePyramid Levels, Size32 Size, ImageColors Colors) GetBitmapLevels(Bitmap bitmap, bool skipGainMap, double? maxHeadroom)
    {
        if (!skipGainMap && bitmap.Format == BitmapFormat.RgbaF16Linear
            && GainMapFormula.TryGetRollOffHeadroom(_options.Headroom, maxHeadroom, bitmap.PeakLuminance, out var headroom))
        {
            return (_shared.Images.GetRollOff(bitmap, headroom), bitmap.Size, bitmap.Colors);
        }
        return (bitmap.Levels, bitmap.Size, bitmap.Colors);
    }

    private (ImagePyramid Levels, Size32 Size, ImageColors Colors) GetGainMapLevels(GainMapImage gainMap, double? maxHeadroom)
    {
        if (_options.Headroom is not null || maxHeadroom is not null)
        {
            var headroom = GainMapFormula.GetEffectiveGainMapHeadroom(_options.Headroom, maxHeadroom);
            var weight = GainMapFormula.GetWeight(headroom, gainMap.Metadata.BaseHeadroom, gainMap.Metadata.AlternateHeadroom);
            if (weight != 0.0)
            {
                return (_shared.Images.Get(gainMap, weight), gainMap.Base.Size, ImageColors.Extended);
            }
        }
        return (gainMap.Base.Levels, gainMap.Base.Size, gainMap.Base.Colors);
    }
}
