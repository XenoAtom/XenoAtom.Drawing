// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

// A frame that only draws an area of the target. Everything in it is built as in a complete frame, or a pixel could get another color: the same
// tiles, formulas and layers in the same order. But what touches no rectangle of the area is left out, and the clips on the GPU end at the area.
internal sealed partial class FrameBuilder : IVisibleImageVisitor
{
    // The rectangles of the area, in the pixels that _way moves to the ones of a page. In a layer that needs more than the area, there is another one
    // from _firstOfArea on: all pixels that its page has.
    private UnsafeList<RectF64> _area = new();
    private int _firstOfArea;
    private bool _isPartial;

    // The pixels around the area, in what is drawn now: the target, or the page of a layer. There, only this place belongs to the layer.
    private Rect32 _cut;

    // One of these is a constant for the compiler. So a complete frame does not pay for what only the other one does.
    private readonly struct CompleteFrame;

    private readonly struct PartialFrame;

    private void BeginArea(in PixelArea area, Rect32 view)
    {
        var visible = area.Intersect(view);
        (_isPartial, _firstOfArea, _cut) = (visible.Count != 1 || visible[0] != view, 0, default);
        _area.Clear();
        for (var i = 0; i < visible.Count; i++)
        {
            _area.Add(visible[i]);
            _cut = Rect32.Union(_cut, visible[i]);
        }
    }

    private ReadOnlySpan<RectF64> Area => _area.AsSpan()[_firstOfArea..];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Add(in PictureContent content, in Matrix3x2F64 matrix, int outerClip, bool skipsFirst = false)
    {
        if (_isPartial)
        {
            Add<PartialFrame>(content, matrix, outerClip, skipsFirst);
        }
        else
        {
            Add<CompleteFrame>(content, matrix, outerClip, skipsFirst);
        }
    }

    // Whether a command can change a pixel of the area.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TouchesArea(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, int clip)
    {
        var bounds = RectF64.Intersect(content.GetBoundsInPixels(command, matrix), _clips[clip].Rect).Offset(new(-_way.Width, -_way.Height));
        foreach (ref readonly var part in Area)
        {
            if (part.IntersectsWith(bounds))
            {
                return true;
            }
        }
        // Most programs never need to count windows. An image outside the area is known from the earlier frame,
        // unless this is the first draw, the cache was cleared, or the image had no memory.
        if (_images.HasLargeImages && !bounds.IsEmpty && content.HasImages)
        {
            if (command.Kind == PictureCommandKind.Image)
            {
                CountWindow(content, command, matrix, _clips[clip].Rect);
            }
            else if (command.Kind is PictureCommandKind.Picture or PictureCommandKind.Layer or PictureCommandKind.Plane)
            {
                _outsideClip = _clips[clip].Rect;
                var inner = command.Kind == PictureCommandKind.Picture
                    ? ((Picture)content.Objects[command.Shape]).Content
                    : command.Kind == PictureCommandKind.Layer
                        ? content.GetContent(content.GetLayer(command))
                        : content with { Commands = new(in command) };
                var innerMatrix = command.Kind == PictureCommandKind.Plane ? matrix : content.GetTransform(command.Transform) * matrix;
                var fullView = new RectF64(0, 0, _view.Width, _view.Height);
                if (!VisibleImageFinder.TryFind(inner, innerMatrix, _outsideClip, fullView, this, findsAll: true, ref _commandsLeft))
                {
                    _commandsLeft = 0;
                    AddLimit(RenderLimitKinds.Shapes);
                }
            }
        }
        return false;
    }

    // An inner picture or layer outside the area can still use windows of a large image.
    private RectF64 _outsideClip;

    void IVisibleImageVisitor.Visit(ImageSource image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix)
    {
        if (command.Kind == PictureCommandKind.Image)
        {
            CountWindow(content, command, matrix, content.GetVisible(command, matrix, _outsideClip));
        }
    }

    // Count the window without giving it a texture or uploading its pixels.
    private void CountWindow(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, RectF64 clip)
    {
        var source = content.GetImage(command);
        var shown = source.IsSlot ? Slots.Get(source) : default;
        var drawn = source.IsSlot ? shown.Image : source;
        if (drawn is null || (drawn is not (Bitmap or WritableBitmap) && drawn.FallbackBitmap is null))
        {
            return;
        }
        var bitmap = GetDrawable(drawn);
        var isFloat = bitmap is Bitmap fixedImage ? fixedImage.Format.NeedsFloat : bitmap is WritableBitmap live && live.Format.NeedsFloat;
        if (bitmap is not (Bitmap or WritableBitmap) || !_images.IsLarge(bitmap.Size, isFloat, bitmap is WritableBitmap))
        {
            return;
        }
        var image = _images[GetImage(bitmap)].Large!;
        var transform = GetMatrixInTarget(content.GetTransform(command.Transform) * matrix);
        var visible = clip.Offset(new(-_way.Width, -_way.Height));
        if (!source.IsSlot)
        {
            if (TryGetDraw(image, content, command, transform, default, visible, out var draw))
            {
                _images.CountWindow(image, draw);
            }
            return;
        }
        Span<double> numbers = stackalloc double[8];
        if (!shown.TryCreateCommand(content, command, source.Size, numbers, out var inner))
        {
            return;
        }
        object original = drawn;
        var innerContent = content with { Numbers = numbers, Objects = new(in original) };
        var valid = ImageLevels.GetPixelsOfCopy(shown.ValidArea, drawn.Size, image.Size, image.Size);
        if (!valid.IsEmpty && TryGetDraw(image, innerContent, inner, transform, shown.IsWhole ? default : valid, visible, out var part))
        {
            _images.CountWindow(image, part);
        }
    }

    // A rectangle around the pixels of the area that are in another one.
    private Rect32 GetVisible(Rect32 pixels)
    {
        var result = default(Rect32);
        foreach (ref readonly var part in Area)
        {
            result = Rect32.Union(result, Rect32.Intersect(part.RoundOut().Offset(_way), pixels));
        }
        return result;
    }

    // Replaces what is in the area by a color. The clear of a render pass cannot do it, because it would change all pixels of the target.
    private void AddBackground(Vector4 color)
    {
        if (_cut.IsEmpty)
        {
            return;
        }
        if (color.W < 1)
        {
            // An opaque shape that is removed leaves nothing.
            var firstDraw = Draws.Count;
            Add(new(0, 0, 0, 1), isOpaque: false);
            EndBlending(BlendMode.DestinationOut, _cut, Layers.AddGroup(), firstDraw);
        }
        if (color != Vector4.Zero)
        {
            Add(color, isOpaque: color.W >= 1);
        }

        void Add(Vector4 values, bool isOpaque)
        {
            _commandsLeft--;
            AddSolid(new(0, 0, _cut.Width, _cut.Height), _cut.TopLeft, AddDraw(values, _cut.TopLeft, 0), isOpaque, 0);
        }
    }

    // From the space of a picture to the target, or to the smaller copy of it that a filter reads. A paint does not know where its layer has a place in a
    // page: the digits that this can change are rounded.
    private Matrix3x2F64 GetMatrixInTarget(in Matrix3x2F64 matrix)
    {
        const double unitsPerPixel = 1 << 20;
        return new(matrix.M11, matrix.M12, matrix.M21, matrix.M22,
            Math.Round((matrix.M31 - _way.Width) * unitsPerPixel) / unitsPerPixel, Math.Round((matrix.M32 - _way.Height) * unitsPerPixel) / unitsPerPixel);
    }
}
