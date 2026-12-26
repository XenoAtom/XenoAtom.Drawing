// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>The shadow of a rounded rectangle, as <c>Shadow.glsl</c> computes it for each pixel.</summary>
internal struct ShadowFormula
{
    /// <summary>
    /// Farther away from the shape, in standard deviations of the blur, a pixel has no shadow. The formula moves the little that is left to 0.
    /// </summary>
    public const double Reach = 3;

    // Farther inside, the shadow is complete, also beside a corner.
    private const double Depth = 3.5;

    // How far a corner and what is behind it are from a pixel that they do not change.
    private const double Distance = 4;

    /// <summary>Whether it is an inner shadow, which is what the rectangle leaves.</summary>
    public bool IsInner;

    /// <summary>The pixels that can have a shadow and can be seen.</summary>
    public Rect32 Pixels;

    /// <summary>
    /// Pixels of <see cref="Pixels"/> that the rectangle hides completely, so that they have the color of the shadow, or none of an inner one. It is
    /// empty if there are none, and if the sides of the rectangle are not horizontal and vertical.
    /// </summary>
    public Rect32 Inner;

    /// <summary>Moves pixels of the target to standard deviations from the middle of the rectangle.</summary>
    public Matrix3x2F64 ToPaint;

    /// <summary>Half of the size of the rectangle, in standard deviations.</summary>
    public Vector2 HalfSize;

    /// <summary>The widths of the corners: top left, top right, bottom right, bottom left.</summary>
    public Vector4 RadiusX;

    /// <summary>Their heights.</summary>
    public Vector4 RadiusY;

    /// <summary>Finds the shadow in the pixels.</summary>
    /// <param name="source">What throws the shadow, or the hole into which an inner one falls.</param>
    /// <param name="deviation">The standard deviation of the blur, or less than 0 for an inner shadow.</param>
    /// <param name="bounds">
    /// What the shadow can change: all of an outer one up to <see cref="Reach"/>, or the shape in which an inner one is. Nothing is drawn outside, as everything
    /// else expects it. The formula adds the blur of a pixel, which a slanted matrix can stretch far beyond them.
    /// </param>
    /// <param name="transform">Moves both to pixels.</param>
    /// <param name="clip">What can be seen.</param>
    /// <param name="visible">The pixels of the clip. The result depends on them, so they must be the same for each part of a frame.</param>
    /// <param name="transformInTarget">Moves both to the pixels of the target. A layer can have its place there somewhere else.</param>
    /// <param name="way">How far a pixel is moved from its place in the target.</param>
    /// <returns><c>false</c> if there is nothing to see.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryInitialize(
        in RoundedRectF64 source, double deviation, RectF64 bounds, in Matrix3x2F64 transform, in RectF64 clip, Rect32 visible, in Matrix3x2F64 transformInTarget, Size32 way)
    {
        if (!transformInTarget.TryInvert(out var toPaint))
        {
            return false;
        }

        // A pixel shows the average of its area. This is one more blur, with the variance of a square: 1/12 of a pixel.
        var blurX = GetBlur(deviation, toPaint.M11, toPaint.M21);
        var blurY = GetBlur(deviation, toPaint.M12, toPaint.M22);
        IsInner = deviation < 0;
        var rect = source.Rect;
        bounds = RectF64.Intersect(transform.TransformBounds(bounds), clip);
        if (bounds.IsEmpty)
        {
            return false;
        }

        // Slanted, a shadow can still be visible where it is cut. So bounds on a whole pixel must not add one because of a rounding error.
        Pixels = Rect32.Intersect(bounds.Inflate(-1e-6).RoundOut(), visible);

        // A side that is far away can be anywhere, so let it be near. This keeps the numbers of the formula small.
        RadiusX = GetVector(source.TopLeftRadius.Width, source.TopRightRadius.Width, source.BottomRightRadius.Width, source.BottomLeftRadius.Width, blurX);
        RadiusY = GetVector(source.TopLeftRadius.Height, source.TopRightRadius.Height, source.BottomRightRadius.Height, source.BottomLeftRadius.Height, blurY);
        double radiusX = GetMax(RadiusX) * blurX, radiusY = GetMax(RadiusY) * blurY;
        var near = toPaint.TransformBounds((RectF64)Pixels.Offset(new(-way.Width, -way.Height))).Inflate(new InsetsF64(blurX * Distance + 2 * radiusX, blurY * Distance + 2 * radiusY));
        if (!near.Size.IsFinite)
        {
            return false;
        }
        rect = new(Math.Clamp(rect.Left, near.Left, near.Right), Math.Clamp(rect.Top, near.Top, near.Bottom),
            Math.Clamp(rect.Right, near.Left, near.Right), Math.Clamp(rect.Bottom, near.Top, near.Bottom));

        var (center, size) = (rect.Center, rect.Size * 0.5);
        ToPaint = toPaint * new Matrix3x2F64(1 / blurX, 0, 0, 1 / blurY, -center.X / blurX, -center.Y / blurY);
        if (!PaintTable.IsSmall(ToPaint))
        {
            return false;
        }
        HalfSize = new((float)(size.Width / blurX), (float)(size.Height / blurY));
        Inner = default;
        if (transform.IsAxisAligned)
        {
            double insetX = blurX * Depth, insetY = blurY * Depth;
            var inner = transform.TransformBounds(ShapeFormula.GetInner(
                center, size.Width - insetX, size.Height - insetY, Math.Max(radiusX - insetX, 0), Math.Max(radiusY - insetY, 0)));
            Inner = Rect32.Intersect(ShapeFormula.RoundIn(inner), Pixels);
        }
        return true;

        // Without squares, which would be 0 or infinite for a matrix with very small or large numbers.
        static double GetBlur(double deviation, double x, double y) => double.Hypot(deviation, double.Hypot(x, y) / Math.Sqrt(12));

        static float GetMax(Vector4 values) => MathF.Max(MathF.Max(values.X, values.Y), MathF.Max(values.Z, values.W));

        static Vector4 GetVector(double x, double y, double z, double w, double unit) => new((float)(x / unit), (float)(y / unit), (float)(z / unit), (float)(w / unit));
    }
}
