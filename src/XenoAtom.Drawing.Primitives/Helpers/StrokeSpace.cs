// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Helpers;

/// <summary>The space in which the outline of a stroke is made.</summary>
/// <remarks>
/// A matrix that only scales, turns, moves and mirrors leaves the stroke a stroke: the points go through it before, and the outline is made
/// where the tolerance is. Any other matrix makes the line wider in one direction than in the other. Then the path only gets the largest
/// scale of the matrix, and the outline goes through the rest. No distance grows there, so the tolerance is the same.
/// </remarks>
internal struct StrokeSpace
{
    /// <summary>What to do with the points of the path before.</summary>
    public Matrix3x2F64 Before;

    /// <summary>What to do with the outline, if <see cref="HasAfter"/>.</summary>
    public Matrix3x2F64 After;

    public bool HasAfter;

    /// <summary>How much longer lengths of the path are here.</summary>
    public double Scale;

    /// <summary>Half of the width of the stroke.</summary>
    public double Radius;

    /// <summary>The direction of x in the space of the path, for a square around a point.</summary>
    public SizeF64 Across;

    /// <summary>The tolerance. It is not smaller than what rounding makes of the largest coordinate.</summary>
    public double Tolerance;

    // Squares, and products of four lengths, stay finite and keep all of their digits.
    private const double LargestSize = 1e70;
    private const double SmallestSize = 1e-60;

    /// <summary>Finds the space. Returns <c>false</c> if the stroke covers nothing, or something that is too large to compute.</summary>
    public static bool TryCreate(ReadOnlySpan<PointF64> points, in Stroke stroke, in Matrix3x2F64 matrix, double tolerance, out StrokeSpace space)
    {
        space = default;
        if (!(stroke.Width > 0) || points.IsEmpty || !matrix.IsFinite)
        {
            return false;
        }

        // The matrix is the sum of one that turns and scales, and of one that also mirrors. Its scales are the sum and the difference of both.
        var turned = new SizeF64((matrix.M11 + matrix.M22) * 0.5, (matrix.M12 - matrix.M21) * 0.5).Length;
        var mirrored = new SizeF64((matrix.M11 - matrix.M22) * 0.5, (matrix.M12 + matrix.M21) * 0.5).Length;
        var scale = turned + mirrored;
        var other = Math.Min(turned, mirrored);
        if (other <= scale * 1e-12)
        {
            space.Before = matrix;
            space.Across = matrix.Transform(new SizeF64(1 / scale, 0));
        }
        else
        {
            // An outline has the same direction after any matrix, also after one that mirrors.
            var isMirrored = mirrored > turned;
            space.Before = Matrix3x2F64.CreateScale(isMirrored ? -scale : scale, scale);
            space.After = Matrix3x2F64.CreateScale((isMirrored ? -1 : 1) / scale, 1 / scale) * matrix;
            space.HasAfter = true;
            space.Across = new SizeF64(1, 0);
        }
        space.Scale = scale;
        space.Radius = stroke.Width * 0.5 * scale;

        // Also with the longest miter, which is not longer than a million times the radius.
        var bounds = RectF64.FromPoints(points);
        if (!bounds.IsFinite)
        {
            return false;
        }
        bounds = space.Before.TransformBounds(bounds);
        var size = space.Radius + Math.Max(Math.Max(Math.Abs(bounds.Left), Math.Abs(bounds.Right)), Math.Max(Math.Abs(bounds.Top), Math.Abs(bounds.Bottom)));
        space.Tolerance = Math.Max(tolerance, size * 1e-15);
        return space.Radius > SmallestSize && size <= LargestSize && (!space.HasAfter || space.After.IsFinite);
    }
}
