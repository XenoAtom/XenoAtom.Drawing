// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Vulkan;

// A frame that only draws an area of the target. Everything in it is built as in a complete frame, or a pixel could get another color: the same
// tiles, formulas and layers in the same order. But what touches no rectangle of the area is left out, and the clips on the GPU end at the area.
internal sealed partial class FrameBuilder
{
    // The rectangles of the area, in the target.
    private readonly RectF64[] _area = new RectF64[PixelArea.MaxCount];
    private int _areaCount;
    private bool _isPartial;

    // The pixels around the area, in what is drawn now: the target, or the page of a layer. There, only this place belongs to the layer.
    private Rect32 _cut;

    // From the target to what is drawn now. A paint does not know where its layer has a place, so that this does not change its last digits.
    private Size32 _shift;

    // One of these is a constant for the compiler. So a complete frame does not pay for what only the other one does.
    private readonly struct CompleteFrame;

    private readonly struct PartialFrame;

    private void BeginArea(in PixelArea area, Rect32 view)
    {
        var visible = area.Intersect(view);
        (_isPartial, _areaCount, _cut, _shift) = (visible.Count != 1 || visible[0] != view, visible.Count, default, default);
        for (var i = 0; i < visible.Count; i++)
        {
            _area[i] = visible[i];
            _cut = Rect32.Union(_cut, visible[i]);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Add(in PictureContent content, in Matrix3x2F64 matrix, int outerClip)
    {
        if (_isPartial)
        {
            Add<PartialFrame>(content, matrix, outerClip);
        }
        else
        {
            Add<CompleteFrame>(content, matrix, outerClip);
        }
    }

    // Whether a command can change a pixel of the area.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TouchesArea(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, int clip)
    {
        var bounds = RectF64.Intersect(content.GetBoundsInPixels(command, matrix), _clips[clip].Rect).Offset(new(-_shift.Width, -_shift.Height));
        foreach (ref readonly var part in _area.AsSpan(0, _areaCount))
        {
            if (part.IntersectsWith(bounds))
            {
                return true;
            }
        }
        return false;
    }

    // A rectangle around the pixels of the area that are in another one.
    private Rect32 GetVisible(Rect32 pixels)
    {
        var result = default(Rect32);
        foreach (ref readonly var part in _area.AsSpan(0, _areaCount))
        {
            result = Rect32.Union(result, Rect32.Intersect(part.RoundOut().Offset(_shift), pixels));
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
            var isOpaque = color.W >= 1;
            Add(color, isOpaque);
            if (IsLarge(_cut))
            {
                AddLargeArea(_cut, isOpaque, 0);
            }
        }

        void Add(Vector4 values, bool isOpaque)
        {
            _commandsLeft--;
            AddSolid(new(0, 0, _cut.Width, _cut.Height), _cut.TopLeft, AddDraw(values, _cut.TopLeft, 0), isOpaque, 0);
        }
    }

    // From the space of a picture to the target. The digits that the way through a page can change are rounded.
    private Matrix3x2F64 GetMatrixInTarget(in Matrix3x2F64 matrix)
    {
        const double unitsPerPixel = 1 << 20;
        return new(matrix.M11, matrix.M12, matrix.M21, matrix.M22,
            Math.Round((matrix.M31 - _shift.Width) * unitsPerPixel) / unitsPerPixel, Math.Round((matrix.M32 - _shift.Height) * unitsPerPixel) / unitsPerPixel);
    }
}
