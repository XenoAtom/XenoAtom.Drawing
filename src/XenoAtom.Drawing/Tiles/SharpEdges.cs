// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What <see cref="PictureRecorder.SharpEdges()"/> makes of a shape, the same for both renderers.</summary>
/// <remarks>
/// A shape covers the pixels whose middle is in it. A middle on an edge belongs to the shape at the left of the edge or above it, so two shapes with a common
/// edge cover each pixel once.
/// </remarks>
internal static class SharpEdges
{
    /// <summary>
    /// How far a line may be away from its curve, in pixels. This is less than for a smooth edge, where nobody sees a tenth of a pixel: here, a whole pixel
    /// can be another one.
    /// </summary>
    public const double Tolerance = 0.01;

    // Break ties to the left when choosing a column and upwards when choosing a row, also after a layer moves to its page.
    private const double SampleX = 0.5 - 1.0 / (1 << 26);
    private const double SampleY = 0.5 - 0.7 / (1 << 30);

    public static double RoundX(double value) => Math.Floor(value + (1 - SampleX));

    public static double RoundY(double value) => Math.Floor(value + (1 - SampleY));

    /// <summary>Gets the pixels of a rectangle.</summary>
    /// <param name="rect">The rectangle, in pixels. It can be infinite.</param>
    /// <returns>Whole pixels, or an empty rectangle if no middle is in it.</returns>
    public static RectF64 Round(RectF64 rect) => new(RoundX(rect.Left), RoundY(rect.Top), RoundX(rect.Right), RoundY(rect.Bottom));

    /// <summary>Gets the pixels of a shape if they are a rectangle: of a rectangle, of an image, and of a horizontal or vertical line.</summary>
    /// <param name="content">The picture.</param>
    /// <param name="command">The command that draws the shape.</param>
    /// <param name="transform">Moves the shape to pixels.</param>
    /// <param name="pixels">The pixels, which can be empty.</param>
    /// <returns><c>false</c> if it needs tiles.</returns>
    public static bool TryGetRect(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, out RectF64 pixels)
    {
        pixels = default;
        if (!transform.IsAxisAligned)
        {
            return false;
        }
        if (command.IsImage || command is { Kind: PictureCommandKind.Rect, Stroke: 0 })
        {
            pixels = Round(transform.TransformBounds(content.GetRect(command.Shape)));
            return true;
        }
        if (command.Kind != PictureCommandKind.Line)
        {
            return false;
        }

        ref readonly var stroke = ref content.GetStroke(command.Stroke);
        var line = content.GetLine(command.Shape);
        var (from, to) = (transform.Transform(line.From), transform.Transform(line.To));
        var isHorizontal = from.Y == to.Y;
        if (!(isHorizontal || from.X == to.X) || from == to || stroke.Cap == LineCap.Round || !stroke.Dashes.IsEmpty)
        {
            return false;
        }
        if (!(stroke.Width > 0) || !double.IsFinite(stroke.Width))
        {
            return true; // Nothing
        }
        var pen = new SizeF64(Math.Max(stroke.Width * (Math.Abs(transform.M11) + Math.Abs(transform.M21)), 1) * 0.5, Math.Max(stroke.Width * (Math.Abs(transform.M12) + Math.Abs(transform.M22)), 1) * 0.5);
        if (stroke.Cap == LineCap.Butt)
        {
            pen = isHorizontal ? new(0, pen.Height) : new(pen.Width, 0);
        }
        pixels = Round(new RectF64(Math.Min(from.X, to.X) - pen.Width, Math.Min(from.Y, to.Y) - pen.Height, Math.Max(from.X, to.X) + pen.Width, Math.Max(from.Y, to.Y) + pen.Height));
        return true;
    }

    /// <summary>
    /// Gets a rectangle around the pixels of a shape. It comes from the stroke as it was recorded, like the bounds of its picture. So the corner of a line that
    /// has become wider ends there, and nothing is drawn where nobody expects it.
    /// </summary>
    /// <param name="content">The picture.</param>
    /// <param name="command">The command that draws the shape.</param>
    /// <param name="transform">Moves the shape to pixels.</param>
    public static Rect32 GetPixels(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        var bounds = transform.TransformBounds(content.GetBoundsOfShape(command));
        return bounds.IsFinite ? bounds.RoundOut() : Rect32.Empty;
    }

    /// <summary>Makes a pen at least as wide as a pixel in each direction. A thinner line would lose pixels, or all of them.</summary>
    /// <param name="stroke">The stroke.</param>
    /// <param name="matrix">Moves its path to pixels. After the call, it moves what <paramref name="toPen"/> has made of the path.</param>
    /// <param name="toPen">
    /// Moves the path to a space in which the pen is round. It is only needed if the matrix makes a pixel of the pen thinner in one direction than in the other.
    /// The dash walker measures the path in that space, so dashes can get longer.
    /// </param>
    /// <returns>The stroke with its new width.</returns>
    public static Stroke WidenPen(in Stroke stroke, ref Matrix3x2F64 matrix, out Matrix3x2F64 toPen)
    {
        toPen = Matrix3x2F64.Identity;

        // In pixels, the pen is an ellipse. These are the numbers of its matrix, and the lengths of its axes for a width of 1.
        double xx = matrix.M11 * matrix.M11 + matrix.M21 * matrix.M21, yy = matrix.M12 * matrix.M12 + matrix.M22 * matrix.M22, xy = matrix.M11 * matrix.M12 + matrix.M21 * matrix.M22;
        var length = Math.Sqrt((xx + yy) * 0.5 + double.Hypot((xx - yy) * 0.5, xy));
        var shortLength = Math.Abs(matrix.Determinant) / length;
        if (!(stroke.Width > 0) || !(shortLength > 0) || !double.IsFinite(length) || shortLength * stroke.Width >= 1)
        {
            return stroke;
        }

        var width = Math.Max(stroke.Width, 1 / length);
        var stretch = 1 / (shortLength * width);
        if (stretch > 1 + 1e-9)
        {
            var linear = new Matrix3x2F64(matrix.M11, matrix.M12, matrix.M21, matrix.M22, 0, 0);
            var (sin, cos) = xy == 0 ? (xx >= yy ? (0.0, 1.0) : (1.0, 0.0)) : Math.SinCos(Math.Atan2(2 * xy, xx - yy) * 0.5);
            var across = new SizeF64(-sin, cos);
            if (!linear.TryInvert(out var inverse))
            {
                return stroke;
            }
            toPen = linear * Stretch(across, 1 / stretch) * inverse;
            matrix = linear * Stretch(across, stretch) * Matrix3x2F64.CreateTranslation(matrix.M31, matrix.M32);
        }
        return stroke with { Width = width };

        static Matrix3x2F64 Stretch(SizeF64 direction, double factor)
        {
            // Adding the change to 1 would lose a very small factor.
            var (x, y) = (direction.Width, direction.Height);
            var cross = x * y * (factor - 1);
            return new(y * y + factor * x * x, cross, cross, x * x + factor * y * y, 0, 0);
        }
    }
}
