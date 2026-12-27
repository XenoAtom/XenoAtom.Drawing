// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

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

    /// <summary>Moves an outline to the tile grid after the last matrix has rounded its points.</summary>
    public SizeF64 Offset;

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

    /// <summary>Finds the space, and the bounds of the points there. Returns <c>false</c> if the stroke covers nothing, or something that is too large to compute.</summary>
    public static bool TryCreate(ReadOnlySpan<PointF64> points, in Stroke stroke, in Matrix3x2F64 matrix, double tolerance, out StrokeSpace space, out RectF64 bounds)
    {
        space = default;
        bounds = default;
        if (!(stroke.Width > 0) || points.IsEmpty || !matrix.IsFinite)
        {
            return false;
        }

        // The matrix is the sum of one that turns and scales, and of one that also mirrors. Its scales are the sum and the difference of both.
        var turned = double.Hypot(matrix.M11 * 0.5 + matrix.M22 * 0.5, matrix.M12 * 0.5 - matrix.M21 * 0.5);
        var mirrored = double.Hypot(matrix.M11 * 0.5 - matrix.M22 * 0.5, matrix.M12 * 0.5 + matrix.M21 * 0.5);
        var scale = turned + mirrored;
        if (scale < 1e-300)
        {
            // Half of a subnormal can be 0. Here the sums cannot overflow.
            turned = double.Hypot(matrix.M11 + matrix.M22, matrix.M12 - matrix.M21);
            mirrored = double.Hypot(matrix.M11 - matrix.M22, matrix.M12 + matrix.M21);
            scale = (turned + mirrored) * 0.5;
        }
        var other = Math.Min(turned, mirrored);
        if (other <= scale * 1e-12)
        {
            space.Before = matrix;
            // Without 1 / scale, which is infinite for a tiny scale.
            space.Across = new SizeF64(matrix.M11 / scale, matrix.M12 / scale);
        }
        else
        {
            // An outline has the same direction after any matrix, also after one that mirrors.
            var isMirrored = mirrored > turned;
            var horizontal = isMirrored ? -scale : scale;
            space.Before = Matrix3x2F64.CreateScale(horizontal, scale);
            space.After = new(matrix.M11 / horizontal, matrix.M12 / horizontal, matrix.M21 / scale, matrix.M22 / scale, matrix.M31, matrix.M32);
            space.HasAfter = true;
            space.Across = new SizeF64(1, 0);
        }
        space.Scale = scale;
        space.Radius = stroke.Width * scale * 0.5;

        // Also with the longest miter, which is about a million times the radius.
        bounds = RectF64.FromPoints(points);
        if (!bounds.IsFinite)
        {
            return false;
        }
        bounds = space.Before.TransformBounds(bounds);
        var size = space.Radius + Math.Max(Math.Max(Math.Abs(bounds.Left), Math.Abs(bounds.Right)), Math.Max(Math.Abs(bounds.Top), Math.Abs(bounds.Bottom)));
        space.Tolerance = Math.Max(tolerance, size * 1e-15);
        return space.Radius > SmallestSize * 0.5 && size <= LargestSize && (!space.HasAfter || space.After.IsFinite);
    }

    /// <summary>Gives a direction the length 1, also a tiny one whose square is 0.</summary>
    /// <remarks>
    /// The rare case is not a method of its own: on x64, its result would come back through memory, and so all results would go there. The next
    /// one to read them as a vector then waits until both numbers are stored.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 Normalize(SizeF64 direction)
    {
        double width = direction.Width, height = direction.Height, length2 = direction.LengthSquared;
        if (length2 < 1e-300)
        {
            // The longer side becomes 1 first, so that the square is not 0. No number is NaN here.
            var longest = double.MaxNative(Math.Abs(width), Math.Abs(height));
            width /= longest;
            height /= longest;
            length2 = width * width + height * height;
        }
        var factor = 1 / Math.Sqrt(length2);
        return new(width * factor, height * factor);
    }
}
