// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>A shape that a shader computes from a few numbers, without tiles: a rounded rectangle, or its outline.</summary>
/// <remarks>Rectangles, ellipses, circles and lines are rounded rectangles too.</remarks>
internal struct ShapeFormula
{
    // Larger shapes would lose precision in the shader.
    private const double MaxSize = 16384;

    // The sine of the smallest angle between the two axes. The formula is exact for a straight side, but not next to a corner, and the error grows if a matrix
    // makes this corner sharper: up to 0.02 of a pixel at 90°, 0.10 at 60°, 0.18 at 30° and 0.24 at 10°. A path has no such error, but loses up to 0.12 where it
    // is a curve. So corners with a small radius need 60°, and rounder ones 30°. The limits are a little lower than these usual angles, and than a usual radius:
    // a rounding error must not decide whether such a shape is a path.
    private const double MinSine = 0.499;
    private const double MinSineOfSharpCorner = 0.865;
    private const double MinRadius = 1.499;

    // What is farther away than this cannot touch a pixel of a target or of a layer.
    private const double MaxDistance = MaxSize * 4;

    // Numbers that should be the same can differ by the rounding of a rectangle, such as the radius of a circle and half the size of its bounds.
    private const double Tolerance = 1e-6;

    /// <summary>What the shader reads.</summary>
    public GpuShape Shape;

    /// <summary>A rectangle around the shape, in pixels.</summary>
    /// <remarks>
    /// The formula is only used for the pixels that this rectangle touches: next to a sharp corner of a turned shape, it also gives a little to pixels that
    /// the shape does not touch.
    /// </remarks>
    public RectF64 Bounds;

    /// <summary>A large rectangle in the shape, in pixels, or an empty one. All of it is inside, or none of it if the shape is hollow.</summary>
    public RectF64 Inner;

    /// <summary>Whether the shape is an outline, with nothing in its middle.</summary>
    public bool IsHollow;

    /// <summary>Whether its sides are neither horizontal nor vertical.</summary>
    public bool IsTurned;

    /// <summary>Gets whether a part of its edge is a curve.</summary>
    public readonly bool HasCurves => Shape.RadiusX != Vector4.Zero;

    /// <summary>Creates the inside of a rounded rectangle.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <param name="matrix">Moves it to pixels.</param>
    /// <param name="result">The formula.</param>
    /// <returns><c>false</c> if it must be drawn as a path.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryCreate(in RoundedRectF64 rect, in Matrix3x2F64 matrix, out ShapeFormula result)
    {
        result = default;
        var size = rect.Rect.Size * 0.5;
        var radii = new Radii(rect);
        return result.TryInitialize(rect.Rect.Center, size, radii, 0, matrix);
    }

    /// <summary>Creates the outline of a rounded rectangle.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <param name="stroke">The stroke.</param>
    /// <param name="matrix">Moves it to pixels.</param>
    /// <param name="result">The formula.</param>
    /// <returns><c>false</c> if it must be drawn as a path.</returns>
    public static bool TryCreate(in RoundedRectF64 rect, in Stroke stroke, in Matrix3x2F64 matrix, out ShapeFormula result)
    {
        result = default;
        var radii = new Radii(rect);

        // The outline of an ellipse has no simple form, and neither has a corner that is cut off.
        if (!stroke.Dashes.IsEmpty || !radii.TryAddStroke(stroke))
        {
            return false;
        }
        var halfWidth = stroke.Width * 0.5;
        var size = rect.Rect.Size * 0.5;
        return result.TryInitialize(rect.Rect.Center, new(size.Width + halfWidth, size.Height + halfWidth), radii, stroke.Width, matrix);
    }

    /// <summary>Creates a line.</summary>
    /// <param name="from">Its start.</param>
    /// <param name="to">Its end.</param>
    /// <param name="stroke">The stroke.</param>
    /// <param name="matrix">Moves it to pixels.</param>
    /// <param name="result">The formula.</param>
    /// <returns><c>false</c> if it must be drawn as a path.</returns>
    public static bool TryCreate(PointF64 from, PointF64 to, in Stroke stroke, in Matrix3x2F64 matrix, out ShapeFormula result)
    {
        result = default;
        if (!stroke.Dashes.IsEmpty)
        {
            return false;
        }

        double x = to.X - from.X, y = to.Y - from.Y, length = Math.Sqrt(x * x + y * y), halfWidth = stroke.Width * 0.5;
        if (!double.IsFinite(length))
        {
            return false;
        }
        (x, y) = length > 0 ? (x / length, y / length) : (1, 0);
        var toLine = new Matrix3x2F64(x, y, -y, x, from.X * 0.5 + to.X * 0.5, from.Y * 0.5 + to.Y * 0.5);
        var halfLength = length * 0.5 + (stroke.Cap == LineCap.Butt ? 0 : halfWidth);
        return result.TryInitialize(default, new(halfLength, halfWidth), new(stroke.Cap == LineCap.Round ? halfWidth : 0), 0, toLine * matrix);
    }

    // Initializes it, unless a matrix slants it so much that a path is better.
    private bool TryInitialize(PointF64 center, SizeF64 halfSize, in Radii radii, double inset, in Matrix3x2F64 matrix)
        => TryInitialize<BeforeCheck>(center, halfSize, radii, inset, matrix);

    // Few shapes are slanted. This is the last thing that the other method does for them, so all others need not keep their numbers for it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryInitializeSlanted(PointF64 center, SizeF64 halfSize, in Radii radii, double inset, in Matrix3x2F64 matrix)
    {
        double scaleX = Math.Sqrt(matrix.M11 * matrix.M11 + matrix.M12 * matrix.M12), scaleY = Math.Sqrt(matrix.M21 * matrix.M21 + matrix.M22 * matrix.M22);
        var inner = inset < Math.Min(halfSize.Width, halfSize.Height) ? inset : 0; // The corners of a hole are sharper
        return Math.Abs(matrix.Determinant) >= MinSine * (scaleX * scaleY) && !radii.HasSmaller(inner * scaleX + MinRadius, inner * scaleY + MinRadius, scaleX, scaleY)
            && TryInitialize<AfterCheck>(center, halfSize, radii, inset, matrix);
    }

    // Whether the angle between the axes still has to be checked.
    private readonly struct BeforeCheck;

    private readonly struct AfterCheck;

    private bool TryInitialize<TCheck>(PointF64 center, SizeF64 halfSize, in Radii radii, double inset, in Matrix3x2F64 matrix) where TCheck : struct
    {
        // How long a unit of each axis is in pixels. The space of the shape has the size of pixels too, so all its numbers have a size that the
        // shader can compute with.
        double scaleX = Math.Sqrt(matrix.M11 * matrix.M11 + matrix.M12 * matrix.M12), scaleY = Math.Sqrt(matrix.M21 * matrix.M21 + matrix.M22 * matrix.M22);
        double determinant = matrix.Determinant, width = halfSize.Width * scaleX, height = halfSize.Height * scaleY, scale = scaleX * scaleY;
        if (!(double.IsNormal(determinant) && scale > 0 && width <= MaxSize && height <= MaxSize))
        {
            return false;
        }
        if (typeof(TCheck) == typeof(BeforeCheck) && Math.Abs(determinant) < MinSineOfSharpCorner * scale)
        {
            return TryInitializeSlanted(center, halfSize, radii, inset, matrix);
        }

        // The point where the four corners meet is the middle, unless one of them reaches beyond it.
        double left = Math.Max(radii.TopX[0], radii.BottomX[1]), right = Math.Max(radii.TopX[1], radii.BottomX[0]);
        double top = Math.Max(radii.TopY[0], radii.TopY[1]), bottom = Math.Max(radii.BottomY[0], radii.BottomY[1]);
        if (!(left + right <= halfSize.Width * (2 + Tolerance) && top + bottom <= halfSize.Height * (2 + Tolerance)))
        {
            return false;
        }

        var position = matrix.Transform(center);
        if (!(Math.Abs(position.X) <= MaxDistance && Math.Abs(position.Y) <= MaxDistance))
        {
            return false;
        }

        double toShapeX = scaleX / determinant, toShapeY = scaleY / determinant;
        double m11 = matrix.M22 * toShapeX, m12 = -matrix.M12 * toShapeY, m21 = -matrix.M21 * toShapeX, m22 = matrix.M11 * toShapeY;
        Shape.X = (int)Math.Floor(position.X);
        Shape.Y = (int)Math.Floor(position.Y);
        double offsetX = Shape.X - position.X, offsetY = Shape.Y - position.Y;
        Shape.Matrix = new((float)m11, (float)m12, (float)m21, (float)m22);
        Shape.Offset = new((float)(offsetX * m11 + offsetY * m21), (float)(offsetX * m12 + offsetY * m22));
        Shape.HalfSize = new((float)width, (float)height);
        Shape.RadiusX = Vector128.Narrow(radii.TopX * scaleX, radii.BottomX * scaleX).AsVector4();
        Shape.RadiusY = Vector128.Narrow(radii.TopY * scaleY, radii.BottomY * scaleY).AsVector4();
        Shape.Split = new(
            (float)((Math.Max(left - halfSize.Width, 0) + Math.Min(halfSize.Width - right, 0)) * scaleX),
            (float)((Math.Max(top - halfSize.Height, 0) + Math.Min(halfSize.Height - bottom, 0)) * scaleY));
        double insetX = inset * scaleX, insetY = inset * scaleY;
        Shape.Inset = inset > 0 ? new((float)insetX, (float)insetY) : Shape.HalfSize;
        (Shape.Next, Shape.Tiles) = (GpuShape.None, GpuShape.None);

        // The box around a turned shape.
        double reachX = Math.Abs(matrix.M11) * halfSize.Width + Math.Abs(matrix.M21) * halfSize.Height;
        double reachY = Math.Abs(matrix.M12) * halfSize.Width + Math.Abs(matrix.M22) * halfSize.Height;
        IsTurned = !matrix.IsAxisAligned;
        IsHollow = inset > 0;
        if (IsTurned)
        {
            // Bounds on a whole pixel must not touch one more because of a rounding error, for which the formula may give something.
            reachX -= Tolerance;
            reachY -= Tolerance;
        }
        else
        {
            double radiusX = Math.Max(Math.Max(left, right) * scaleX - insetX, 0), radiusY = Math.Max(Math.Max(top, bottom) * scaleY - insetY, 0);
            if (matrix.M11 == 0)
            {
                (radiusX, radiusY, insetX, insetY) = (radiusY, radiusX, insetY, insetX);
            }
            Inner = GetInner(position, reachX - insetX, reachY - insetY, radiusX, radiusY);
        }
        Bounds = new(position.X - reachX, position.Y - reachY, position.X + reachX, position.Y + reachY);
        return true;
    }

    /// <summary>Gets the pixels that are completely in a rectangle.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Rect32 RoundIn(RectF64 rect) => new RectF64(Math.Ceiling(rect.Left), Math.Ceiling(rect.Top), Math.Floor(rect.Right), Math.Floor(rect.Bottom)).RoundOut();

    /// <summary>Gets a large rectangle in a rounded one.</summary>
    /// <param name="center">The middle of both.</param>
    /// <param name="reachX">Half the width of the rounded one.</param>
    /// <param name="reachY">Half its height.</param>
    /// <param name="radiusX">The largest radius of its corners.</param>
    /// <param name="radiusY"><inheritdoc cref="GetInner" path="/param[@name='radiusX']"/></param>
    /// <returns>The rectangle, or an empty one if there is none.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF64 GetInner(PointF64 center, double reachX, double reachY, double radiusX, double radiusY)
    {
        // The largest of three rectangles: from the left to the right between the corners, from the top to the bottom between them, and the one
        // that touches the corners in the middle of their curves.
        const double cut = 0.293; // A little more than 1 - sqrt(0.5)
        double wide = reachX * (reachY - radiusY), high = (reachX - radiusX) * reachY, middle = (reachX - radiusX * cut) * (reachY - radiusY * cut);
        if (middle > wide && middle > high)
        {
            (reachX, reachY) = (reachX - radiusX * cut, reachY - radiusY * cut);
        }
        else if (wide > high)
        {
            reachY -= radiusY;
        }
        else
        {
            reachX -= radiusX;
        }
        return reachX > 0 && reachY > 0 ? new(center.X - reachX, center.Y - reachY, center.X + reachX, center.Y + reachY) : default;
    }

    // The radii of the four corners, in the order of the shader.
    private struct Radii
    {
        // Top left, top right
        public Vector128<double> TopX;
        public Vector128<double> TopY;

        // Bottom right, bottom left
        public Vector128<double> BottomX;
        public Vector128<double> BottomY;

        public Radii(double radius) => TopX = TopY = BottomX = BottomY = Vector128.Create(radius);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Radii(in RoundedRectF64 rect)
        {
            SizeF64 topLeft = rect.TopLeftRadius, topRight = rect.TopRightRadius, bottomRight = rect.BottomRightRadius, bottomLeft = rect.BottomLeftRadius;
            TopX = Vector128.Create(topLeft.Width, topRight.Width);
            TopY = Vector128.Create(topLeft.Height, topRight.Height);
            BottomX = Vector128.Create(bottomRight.Width, bottomLeft.Width);
            BottomY = Vector128.Create(bottomRight.Height, bottomLeft.Height);
        }

        /// <summary>Gets whether a corner has a smaller radius in pixels than the given ones.</summary>
        public readonly bool HasSmaller(double radiusX, double radiusY, double scaleX, double scaleY)
            => Vector128.LessThanAny(VectorHelper.Min(TopX, BottomX) * scaleX, Vector128.Create(radiusX)) || Vector128.LessThanAny(VectorHelper.Min(TopY, BottomY) * scaleY, Vector128.Create(radiusY));

        /// <summary>Makes them the radii of the outer side of a stroke.</summary>
        public bool TryAddStroke(in Stroke stroke)
        {
            // The outline of an ellipse is not an ellipse.
            if (Vector128.GreaterThanAny(Vector128.Abs(TopX - TopY), TopX * Tolerance) || Vector128.GreaterThanAny(Vector128.Abs(BottomX - BottomY), BottomX * Tolerance))
            {
                return false;
            }

            var halfWidth = Vector128.Create(stroke.Width * 0.5);
            Vector128<double> addTop = halfWidth, addBottom = halfWidth;
            if (stroke.Join != LineJoin.Round)
            {
                // A corner without a radius stays sharp, if the stroke does not cut it.
                Vector128<double> isRoundTop = Vector128.GreaterThan(TopX, Vector128<double>.Zero), isRoundBottom = Vector128.GreaterThan(BottomX, Vector128<double>.Zero);
                if ((stroke.Join != LineJoin.Miter || !(stroke.MiterLimit >= 1.4143)) && (isRoundTop & isRoundBottom).AsInt64() != Vector128<long>.AllBitsSet)
                {
                    return false;
                }
                addTop &= isRoundTop;
                addBottom &= isRoundBottom;
            }
            TopX += addTop;
            TopY += addTop;
            BottomX += addBottom;
            BottomY += addBottom;
            return true;
        }
    }
}
