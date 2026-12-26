// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

// The images of a frame. Each one is among the paints, as for the shaders.
internal sealed partial class CellFrame
{
    private readonly LiveImages _liveImages = new();
    private UnsafeList<ImagePyramid> _images = new();

    /// <summary>Gets the images that the paints show. <see cref="GpuImage.Texture"/> is the index of one.</summary>
    public ReadOnlySpan<ImagePyramid> Images => _images.AsSpan();

    /// <summary>Begins a frame, and copies the images whose pixels can change. All parts of the frame draw these copies.</summary>
    /// <param name="content">What to draw.</param>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image.</exception>
    public void Begin(in PictureContent content)
    {
        _paintings.BeginFrame();
        _liveImages.Update(content);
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
        ImagePaints.CreateParts(content, command, transform, image, _paints.Target, _paints.Paints.Count, paints);
        return AddImagePaints(paints, index);
    }

    private int AddImagePaints(Span<GpuPaint> paints, int image)
    {
        var first = _paints.Paints.Count;
        foreach (ref var paint in paints)
        {
            // An image in nine parts also has a paint that says where they are, and maybe some without pixels.
            if ((GpuPaintKind)(paint.Flags & 0xFF) == GpuPaintKind.Image)
            {
                ref var part = ref Unsafe.As<GpuPaint, GpuImage>(ref paint);
                part.Texture = (uint)image;
                _images[image].Prepare((int)part.Level + (part.NextShare > 0 ? 1 : 0));
            }
            _paints.Paints.Add(paint);
        }
        return first;
    }

    // Finds the pixels of an image, and puts it into the list of the frame.
    private ImagePlace GetPlace(ImageSource source, out int index)
    {
        var (levels, hasExtendedRange) = source switch
        {
            Bitmap bitmap => (bitmap.Levels, bitmap.HasExtendedRange),
            WritableBitmap bitmap => (_liveImages.Get(bitmap), bitmap.HasExtendedRange),
            { FallbackBitmap: { } bitmap } => (bitmap.Levels, bitmap.HasExtendedRange),
            _ => throw new NotSupportedException($"The renderer does not know {source.GetType()}."),
        };
        index = _images.Count - 1;
        if (index < 0 || _images[index] != levels)
        {
            index++;
            _images.Add(levels);
        }
        return new(Point32.Zero, levels.Size, levels.LevelCount, hasExtendedRange);
    }
}
