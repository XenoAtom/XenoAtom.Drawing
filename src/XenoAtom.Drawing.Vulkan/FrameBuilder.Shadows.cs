// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Vulkan;

// Shadows. Each one is a paint on a rectangle of whole pixels, so everything else sees it as a gradient.
internal sealed partial class FrameBuilder
{
    // Farther away from the shape, in standard deviations, a pixel has no shadow. The shader moves the little that is left to 0.
    private const double ReachOfShadow = 3;

    // Farther inside, the shadow is complete, also beside a corner.
    private const double DepthOfShadow = 3.5;

    // How far a corner and what is behind it are from a pixel that they do not change.
    private const double DistanceOfShadow = 4;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddShadow(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var (source, deviation) = content.GetShadow(command.Shape);
        if (!GetMatrixInTarget(transform).TryInvert(out var toPaint))
        {
            return;
        }

        // A pixel shows the average of its area. This is one more blur, with the variance of a square: 1/12 of a pixel.
        var blurX = Math.Sqrt(deviation * deviation + (toPaint.M11 * toPaint.M11 + toPaint.M21 * toPaint.M21) / 12);
        var blurY = Math.Sqrt(deviation * deviation + (toPaint.M12 * toPaint.M12 + toPaint.M22 * toPaint.M22) / 12);
        var isInner = deviation < 0;
        var rect = source.Rect;
        var bounds = isInner ? content.GetRect(command.Shape) : rect.Inflate(new InsetsF64(blurX * ReachOfShadow, blurY * ReachOfShadow));
        bounds = RectF64.Intersect(transform.TransformBounds(bounds), _clips[clip].Rect);
        if (bounds.IsEmpty)
        {
            return;
        }
        var pixels = Rect32.Intersect(bounds.RoundOut(), _clips[clip].Pixels);

        // A side that is far away can be anywhere, so let it be near. This keeps the numbers of the shader small.
        Vector4 widths = GetVector(source.TopLeftRadius.Width, source.TopRightRadius.Width, source.BottomRightRadius.Width, source.BottomLeftRadius.Width, blurX);
        Vector4 heights = GetVector(source.TopLeftRadius.Height, source.TopRightRadius.Height, source.BottomRightRadius.Height, source.BottomLeftRadius.Height, blurY);
        double radiusX = GetMax(widths) * blurX, radiusY = GetMax(heights) * blurY;
        var near = toPaint.TransformBounds((RectF64)pixels.Offset(new(-_shift.Width, -_shift.Height))).Inflate(new InsetsF64(blurX * DistanceOfShadow + 2 * radiusX, blurY * DistanceOfShadow + 2 * radiusY));
        if (!near.Size.IsFinite)
        {
            return;
        }
        rect = new(Math.Clamp(rect.Left, near.Left, near.Right), Math.Clamp(rect.Top, near.Top, near.Bottom),
            Math.Clamp(rect.Right, near.Left, near.Right), Math.Clamp(rect.Bottom, near.Top, near.Bottom));

        var (center, size) = (rect.Center, rect.Size * 0.5);
        toPaint *= new Matrix3x2F64(1 / blurX, 0, 0, 1 / blurY, -center.X / blurX, -center.Y / blurY);
        if (!PaintTable.IsSmall(toPaint))
        {
            return;
        }
        var color = GetValues(command.Color);
        var paint = Paints.AddShadow(isInner ? GpuPaintKind.InnerShadow : GpuPaintKind.Shadow, toPaint, new((float)(size.Width / blurX), (float)(size.Height / blurY)), widths, heights, color);
        if (Paints.IsFull)
        {
            _commandsLeft = 0; // Finish this one
        }
        if (paint < 0)
        {
            return;
        }

        var firstDraw = Draws.Count;
        var draw = AddDraw(new(paint, _shift.Width, _shift.Height, -1), pixels.TopLeft, clip);
        var inner = default(Rect32);
        if (transform.IsAxisAligned)
        {
            double insetX = blurX * DepthOfShadow, insetY = blurY * DepthOfShadow;
            inner = RoundIn(transform.TransformBounds(ShapeFormula.GetInner(
                center, size.Width - insetX, size.Height - insetY, Math.Max(radiusX - insetX, 0), Math.Max(radiusY - insetY, 0))));
            inner = Rect32.Intersect(inner, pixels);
        }
        if (inner.Width < MinInnerSize || inner.Height < MinInnerSize)
        {
            AddSolid(new(0, 0, pixels.Width, pixels.Height), pixels.TopLeft, draw, isOpaque: false, clip);
            AddEffect(pixels, Layers.AddGroup(), firstDraw);
            return;
        }

        // Only the edge changes from pixel to pixel. The middle is one color, or nothing.
        AddAround(inner, pixels, draw, clip);
        AddEffect(pixels, Layers.AddGroup(), firstDraw);
        if (!isInner)
        {
            var isOpaque = false;
            if (TryReserveDraws(clip))
            {
                (draw, isOpaque) = (AddDraw(color, pixels.TopLeft, clip), content.IsOpaque(command));
            }
            AddSolid(inner.Offset(new(-pixels.Left, -pixels.Top)), pixels.TopLeft, draw, isOpaque, clip);
        }

        static float GetMax(Vector4 values) => MathF.Max(MathF.Max(values.X, values.Y), MathF.Max(values.Z, values.W));

        static Vector4 GetVector(double x, double y, double z, double w, double unit) => new((float)(x / unit), (float)(y / unit), (float)(z / unit), (float)(w / unit));
    }
}
