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

    /// <summary>Gets the images that the paints show. <see cref="GpuImage.Texture"/> is the index of one.</summary>
    public ReadOnlySpan<ImagePyramid> Images => _images.AsSpan();

    // Draws a command with a slot. Returns false if it has none, or if it is drawn as if the slot were an image.
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryAddSlot(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, int clip)
    {
        if (FrameSlots.GetImage(content, command) is not ImageSlot slot)
        {
            return false;
        }
        var shown = _shared.Images.Slots.Get(slot);
        if (shown.IsCyclic && !RectF64.Intersect(content.GetBoundsInPixels(command, matrix), GetView(clip)).IsEmpty)
        {
            AddLimit(RenderLimitKinds.Nesting);
        }
        if (command.Kind != PictureCommandKind.Image)
        {
            return !shown.IsWhole;
        }
        Span<double> numbers = stackalloc double[8];
        if (!shown.TryCreateCommand(content, command, slot.Size, numbers, out var inner))
        {
            return true;
        }
        object image = shown.Image!;
        var transform = command.Transform == 0 ? matrix : content.GetTransform(command.Transform) * matrix;
        var innerContent = content with { Numbers = numbers, Objects = new(in image) };
        if (shown.IsWhole)
        {
            AddImageShape(innerContent, inner, transform, clip);
            return true;
        }
        var (levels, size, hasExtendedRange) = GetLevels(shown.Image!);
        var valid = ImageLevels.GetPixelsOfCopy(shown.ValidArea, shown.Image!.Size, size, levels.Size);
        if (!valid.IsEmpty)
        {
            var (first, clearCount) = (_paints.Paints.Length, _clearCount);
            AddImageShape(innerContent, inner, transform, clip);
            if (clearCount != _clearCount)
            {
                first = 0; // It hides all that was there, so the list began anew
            }
            ImagePaints.Cut(_paints.Paints[first..], innerContent, inner, new(Point32.Zero, levels.Size, levels.LevelCount, hasExtendedRange), valid);
        }
        return true;
    }

    // An image is a rectangle with a paint.
    private void AddImageShape(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (transform.IsAxisAligned)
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

    /// <summary>Gets the pixels of an opaque image that is drawn at its own size on whole pixels, so that nothing has to be computed for it.</summary>
    /// <param name="item">What is drawn.</param>
    /// <param name="image">The pixels of the image.</param>
    /// <param name="part">The ones that can be read.</param>
    /// <param name="way">How far they are from the pixels of the target.</param>
    /// <returns><c>false</c> if the item shows something else.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool TryGetCopy(in CellItem item, out ImagePixels image, out Rect32 part, out Point32 way)
    {
        (image, part, way) = (default, default, default);
        if (item.Paint == 0 || !item.IsOpaque)
        {
            return false;
        }
        ref readonly var paint = ref _paints.Paints[item.Paint - 1];
        if ((GpuPaintKind)(paint.Flags & 0xFF) != GpuPaintKind.Image)
        {
            return false;
        }
        ref readonly var pixels = ref Unsafe.As<GpuPaint, GpuImage>(ref Unsafe.AsRef(in paint));
        if (!pixels.TryGetCopy(out way))
        {
            return false;
        }
        image = _images[(int)pixels.Texture].GetLevel((int)pixels.Level);
        part = GpuImage.UnpackRect(pixels.First, pixels.End);
        return true;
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
        var image = GetPlace(pattern.Image, out var index);
        return AddImagePaints([ImagePaints.Create(pattern, transform, image, _paints.Target)], index);
    }

    [SkipLocalsInit]
    private int AddImage(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        var image = GetPlace(content.GetImage(command), out var index);
        if (command.Kind == PictureCommandKind.Image)
        {
            return AddImagePaints([ImagePaints.Create(content, command, transform, image, _paints.Target)], index);
        }
        Span<GpuPaint> paints = stackalloc GpuPaint[PaintTable.PaintsOfParts];
        ImagePaints.CreateParts(content, command, transform, image, _paints.Target, _paints.Paints.Length, paints);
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
                _images[image].Prepare((int)part.Level + (part.NextShare > 0 ? 1 : 0));
            }
            _paints.Add(paint);
        }
        return first;
    }

    // Finds the pixels of an image, and puts it into the list of the frame.
    private ImagePlace GetPlace(ImageSource source, out int index)
    {
        var (levels, _, hasExtendedRange) = GetLevels(source is ImageSlot slot ? _shared.Images.Slots.Get(slot).Image! : source);
        index = _images.Count - 1;
        if (index < 0 || _images[index] != levels)
        {
            index++;
            _images.Add(levels);
        }
        return new(Point32.Zero, levels.Size, levels.LevelCount, hasExtendedRange);
    }

    // The pixels of an image, and the size of what they come from. The largest level of a very large image is smaller.
    private (ImagePyramid Levels, Size32 Size, bool HasExtendedRange) GetLevels(ImageSource source) => source switch
    {
        Bitmap bitmap => (bitmap.Levels, bitmap.Size, bitmap.HasExtendedRange),
        WritableBitmap bitmap => (_shared.Images.Get(bitmap), bitmap.Size, bitmap.HasExtendedRange),
        { FallbackBitmap: { } bitmap } => (bitmap.Levels, bitmap.Size, bitmap.HasExtendedRange),
        _ => throw new NotSupportedException($"The renderer does not know {source.GetType()}."),
    };
}
