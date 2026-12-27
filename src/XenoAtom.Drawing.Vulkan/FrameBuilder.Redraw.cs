// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

// A frame that only draws an area of the target. Everything in it is built as in a complete frame, or a pixel could get another color: the same
// tiles, formulas and layers in the same order. But what touches no rectangle of the area is left out, and the clips on the GPU end at the area.
internal sealed partial class FrameBuilder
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

    // Of both kinds, for what is in PictureRecorder.SharpEdges.
    private readonly struct SharpFrame;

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
        if (_isSharp)
        {
            Add<SharpFrame>(content, matrix, outerClip, skipsFirst);
        }
        else if (_isPartial)
        {
            Add<PartialFrame>(content, matrix, outerClip, skipsFirst);
        }
        else
        {
            Add<CompleteFrame>(content, matrix, outerClip, skipsFirst);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddCommands(in PictureContent content, in Matrix3x2F64 matrix, int firstClip, int outerClip)
    {
        if (_isSharp)
        {
            AddCommands<SharpFrame>(content, content.Commands, matrix, firstClip, outerClip);
        }
        else if (_isPartial)
        {
            AddCommands<PartialFrame>(content, content.Commands, matrix, firstClip, outerClip);
        }
        else
        {
            AddCommands<CompleteFrame>(content, content.Commands, matrix, firstClip, outerClip);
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
        return false;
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

    // From the space of a picture to the target, or to the smaller copy of it that a filter reads.
    private Matrix3x2F64 GetMatrixInTarget(in Matrix3x2F64 matrix) => _isSharp ? GetExactMatrixInTarget(matrix) : MoveBack(matrix, _way);

    // Decide which side of a pixel center an edge lies on before rounding the move of a paint.
    private Matrix3x2F64 GetExactMatrixInTarget(in Matrix3x2F64 matrix)
        => new(matrix.M11, matrix.M12, matrix.M21, matrix.M22, matrix.M31 - _way.Width, matrix.M32 - _way.Height);

    // From the space of a picture to the pixels of its paints.
    private Matrix3x2F64 GetMatrixOfPaint(in Matrix3x2F64 matrix) => MoveBack(matrix, _wayOfPaints);

    // The way of the paints in a page: the one from the target, or from a pixel near the page if this is far away. All pixels that a whole frame needs there
    // choose it, so a part of the frame has the same one.
    private static Size32 GetWayOfPaints(Size32 way, RectF64 pixels)
    {
        return new(way.Width + GetOrigin(pixels.Left - way.Width), way.Height + GetOrigin(pixels.Top - way.Height));

        static int GetOrigin(double first)
        {
            const double farAway = 1 << 14;
            return Math.Abs(first) < farAway ? 0 : (int)(Math.Floor(first / farAway) * farAway);
        }
    }

    // A paint does not know where its layer has a place in a page: the digits that this can change are rounded.
    private static Matrix3x2F64 MoveBack(in Matrix3x2F64 matrix, Size32 way)
    {
        const double unitsPerPixel = 1 << 20;
        return new(matrix.M11, matrix.M12, matrix.M21, matrix.M22,
            Math.Round((matrix.M31 - way.Width) * unitsPerPixel) / unitsPerPixel, Math.Round((matrix.M32 - way.Height) * unitsPerPixel) / unitsPerPixel);
    }
}
