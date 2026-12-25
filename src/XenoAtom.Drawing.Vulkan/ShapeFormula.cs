// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>A shape that a shader computes from a few numbers, without tiles: a rounded rectangle, or its outline.</summary>
/// <remarks>Rectangles, ellipses, circles and lines are rounded rectangles too.</remarks>
internal struct ShapeFormula
{
    // Larger shapes would lose precision in the shader.
    private const double MaxSize = 16384;

    // Two axes with a smaller angle between them, in radians, give a shape that is almost a line.
    private const double MinAngle = 0.05;

    /// <summary>What the shader reads.</summary>
    public GpuShape Shape;

    /// <summary>A rectangle around the shape, in pixels.</summary>
    public RectF64 Bounds;

    /// <summary>A large rectangle in the shape, in pixels, or an empty one. All of it is inside, or none of it if the shape is hollow.</summary>
    public RectF64 Inner;

    /// <summary>Whether the shape is an outline, with nothing in its middle.</summary>
    public bool IsHollow;

    /// <summary>Whether its sides are neither horizontal nor vertical.</summary>
    public bool IsTurned;

    /// <summary>Creates the inside of a rounded rectangle.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <param name="matrix">Moves it to pixels.</param>
    /// <param name="result">The formula.</param>
    /// <returns><c>false</c> if it must be drawn as a path.</returns>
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

    private bool TryInitialize(PointF64 center, SizeF64 halfSize, in Radii radii, double inset, in Matrix3x2F64 matrix)
    {
        // How long a unit of each axis is in pixels. The space of the shape has the size of pixels too, so all its numbers have a size that the
        // shader can compute with.
        double scaleX = Math.Sqrt(matrix.M11 * matrix.M11 + matrix.M12 * matrix.M12), scaleY = Math.Sqrt(matrix.M21 * matrix.M21 + matrix.M22 * matrix.M22);
        double determinant = matrix.Determinant, width = halfSize.Width * scaleX, height = halfSize.Height * scaleY;
        if (!(Math.Abs(determinant) >= MinAngle * scaleX * scaleY && scaleX * scaleY > 0 && width <= MaxSize && height <= MaxSize))
        {
            return false;
        }

        var position = matrix.Transform(center);
        if (!(Math.Abs(position.X) <= MaxSize * 2 && Math.Abs(position.Y) <= MaxSize * 2))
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
        Shape.RadiusX = radii.X * (float)scaleX;
        Shape.RadiusY = radii.Y * (float)scaleY;
        Shape.Next = GpuShape.None;
        if (inset > 0)
        {
            double insetX = inset * scaleX, insetY = inset * scaleY;
            Shape.Inset = new((float)insetX, (float)insetY);
            Shape.InnerHalfSize = new((float)(width - insetX), (float)(height - insetY));
        }

        // The box around a turned shape.
        double reachX = Math.Abs(matrix.M11) * halfSize.Width + Math.Abs(matrix.M21) * halfSize.Height;
        double reachY = Math.Abs(matrix.M12) * halfSize.Width + Math.Abs(matrix.M22) * halfSize.Height;
        Bounds = new(position.X - reachX, position.Y - reachY, position.X + reachX, position.Y + reachY);
        IsTurned = !matrix.IsAxisAligned;
        IsHollow = inset > 0;
        if (!IsTurned)
        {
            double insetX = Shape.Inset.X, insetY = Shape.Inset.Y;
            double radiusX = Math.Max(Max(Shape.RadiusX) - insetX, 0), radiusY = Math.Max(Max(Shape.RadiusY) - insetY, 0);
            if (matrix.M11 == 0)
            {
                (radiusX, radiusY, insetX, insetY) = (radiusY, radiusX, insetY, insetX);
            }
            Inner = GetInner(position, reachX - insetX, reachY - insetY, radiusX, radiusY);
        }
        return true;

        // The largest of three rectangles: from the left to the right between the corners, from the top to the bottom between them, and the one
        // that touches the corners in the middle of their curves.
        static RectF64 GetInner(PointF64 center, double reachX, double reachY, double radiusX, double radiusY)
        {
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

        static float Max(Vector4 values) => MathF.Max(MathF.Max(values.X, values.Y), MathF.Max(values.Z, values.W));
    }

    // The radii of the four corners, in the order of the shader.
    private struct Radii
    {
        public Vector4 X;
        public Vector4 Y;

        public Radii(double radius) => X = Y = new((float)radius);

        public Radii(in RoundedRectF64 rect)
        {
            X = new((float)rect.TopLeftRadius.Width, (float)rect.TopRightRadius.Width, (float)rect.BottomRightRadius.Width, (float)rect.BottomLeftRadius.Width);
            Y = new((float)rect.TopLeftRadius.Height, (float)rect.TopRightRadius.Height, (float)rect.BottomRightRadius.Height, (float)rect.BottomLeftRadius.Height);
        }

        /// <summary>Makes them the radii of the outer side of a stroke.</summary>
        public bool TryAddStroke(in Stroke stroke)
        {
            var halfWidth = (float)(stroke.Width * 0.5);
            for (var i = 0; i < 4; i++)
            {
                if (X[i] != Y[i])
                {
                    return false;
                }
                if (X[i] > 0 || stroke.Join == LineJoin.Round)
                {
                    X[i] = Y[i] = X[i] + halfWidth;
                }
                else if (stroke.Join != LineJoin.Miter || stroke.MiterLimit < 1.4143)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
