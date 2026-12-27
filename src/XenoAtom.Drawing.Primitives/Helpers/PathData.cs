// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>What the verbs and the points of a path say, for a path and for its builder.</summary>
internal static class PathData
{
    // Each side of the control polygon, including the closing one, fits in this rectangle.
    public static double GetMaxContourLength(RectF64 controlBounds, int count) => (controlBounds.Width + controlBounds.Height) * count;

    /// <summary>Gets the number of points that a verb takes.</summary>
    public static int GetPointCount(PathVerb verb)
    {
        ReadOnlySpan<byte> counts = [1, 1, 2, 3, 0];
        return counts[(int)verb];
    }

    /// <summary>Gets the index of the first point of the last contour.</summary>
    /// <param name="verbs">The verbs of at least one contour.</param>
    /// <param name="pointCount">The number of points of all verbs.</param>
    public static int GetLastContourStart(ReadOnlySpan<PathVerb> verbs, int pointCount)
    {
        for (var i = verbs.Length - 1; ; i--)
        {
            pointCount -= GetPointCount(verbs[i]);
            if (verbs[i] == PathVerb.Move)
            {
                return pointCount;
            }
        }
    }

    /// <summary>Gets the smallest rectangle around the lines and the curves.</summary>
    /// <param name="verbs">The verbs.</param>
    /// <param name="points">The points of all verbs.</param>
    /// <param name="bounds">Gets the rectangle.</param>
    /// <param name="controlBounds">Gets the smallest rectangle around the points, which can be larger.</param>
    /// <returns><c>false</c> if a point is not finite. Both rectangles are empty then.</returns>
    public static bool TryGetBounds(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, out RectF64 bounds, out RectF64 controlBounds)
    {
        bounds = controlBounds = RectF64.FromPoints(points);
        if (!bounds.IsFinite)
        {
            bounds = controlBounds = default;
            return false;
        }
        if (!MemoryMarshal.AsBytes(verbs).ContainsAnyInRange((byte)PathVerb.Quadratic, (byte)PathVerb.Cubic))
        {
            return true;
        }

        // Control points can be outside of the curve. So first the points on the curves, then what goes beyond them. All numbers are finite
        // here, so the fast minimum and maximum are exact.
        var min = GetVector(points[0]);
        var max = min;
        var index = 0;
        foreach (var verb in verbs)
        {
            index += GetPointCount(verb);
            if (verb != PathVerb.Close)
            {
                var point = GetVector(points[index - 1]);
                min = Vector128.MinNative(min, point);
                max = Vector128.MaxNative(max, point);
            }
        }

        // Most circles and glyphs have a point where they turn back, so nothing goes beyond.
        if (RectF64.FromEdges(min, max) != controlBounds)
        {
            index = 0;
            foreach (var verb in verbs)
            {
                if (verb == PathVerb.Quadratic)
                {
                    var curve = points.Slice(index - 1, 3);
                    if (!IsInside(curve[1], min, max))
                    {
                        var extremum = GetExtremum(curve);
                        min = Vector128.MinNative(min, extremum);
                        max = Vector128.MaxNative(max, extremum);
                    }
                }
                else if (verb == PathVerb.Cubic)
                {
                    var curve = points.Slice(index - 1, 4);
                    if (!IsInside(curve[1], min, max) || !IsInside(curve[2], min, max))
                    {
                        var (first, second) = GetExtrema(curve);
                        min = Vector128.MinNative(min, Vector128.MinNative(first, second));
                        max = Vector128.MaxNative(max, Vector128.MaxNative(first, second));
                    }
                }
                index += GetPointCount(verb);
            }
        }
        bounds = RectF64.FromEdges(min, max);
        return true;
    }

    /// <summary>Gets how many lines and curves there are, with the lines that close the contours, and how long they are.</summary>
    /// <param name="verbs">The verbs.</param>
    /// <param name="points">The points of all verbs.</param>
    /// <returns>A curve has the length of the lines between its points, which is never shorter. Of huge numbers, the length can be infinite.</returns>
    public static PathSize GetSize(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points)
    {
        var (edgeCount, contourCount, length, index) = (0, 0, 0.0, 0);
        var (start, last) = (default(PointF64), default(PointF64));
        foreach (var verb in verbs)
        {
            if (verb == PathVerb.Move)
            {
                Close(ref edgeCount, ref length);
                contourCount++;
                start = last = points[index++];
                continue;
            }
            var count = GetPointCount(verb);
            edgeCount += count > 0 ? 1 : 0;
            for (var i = 0; i < count; i++)
            {
                var point = points[index++];
                length += GetDistance(last, point);
                last = point;
            }
        }
        Close(ref edgeCount, ref length);
        return new(edgeCount, contourCount, length);

        void Close(ref int edgeCount, ref double length)
        {
            if (last != start)
            {
                edgeCount++;
                length += GetDistance(last, start);
            }
        }
    }

    /// <summary>Gets the length of the lines and curves that can be seen in a rectangle.</summary>
    /// <param name="verbs">The verbs.</param>
    /// <param name="points">The points of all verbs.</param>
    /// <param name="matrix">Moves the points to the space of the rectangle.</param>
    /// <param name="visible">The rectangle, which is finite.</param>
    /// <returns>
    /// The length in the space of the rectangle, and the one of the same parts in the space of the path. A curve near the rectangle counts as if all of it was there,
    /// but not more than twice around the rectangle. The last number says in how many pieces the path is there, at most.
    /// </returns>
    public static (double Visible, double Length, int Pieces) GetVisibleLength(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, in Matrix3x2F64 matrix, RectF64 visible)
    {
        const int piecesOfCurve = 6; // A cubic curve crosses each side up to three times
        var (sum, length, index, around) = (0.0, 0.0, 0, 4 * (visible.Width + visible.Height));
        var (pieces, isInside) = (0, false); // Whether the end of the last line is in the rectangle
        var (start, last) = (default(PointF64), default(PointF64));
        foreach (var verb in verbs)
        {
            if (verb == PathVerb.Move)
            {
                AddLine(last, start, matrix);
                (start, isInside) = (points[index++], false);
                last = start;
            }
            else if (verb == PathVerb.Line)
            {
                AddLine(last, points[index], matrix);
                last = points[index++];
            }
            else if (verb != PathVerb.Close)
            {
                var from = matrix.Transform(last);
                var (min, max, sumOfCurve, lengthOfCurve) = (GetVector(from), GetVector(from), 0.0, 0.0);
                for (var i = GetPointCount(verb); i > 0; i--)
                {
                    var to = matrix.Transform(points[index]);
                    (min, max) = (Vector128.MinNative(min, GetVector(to)), Vector128.MaxNative(max, GetVector(to)));
                    sumOfCurve += GetDistance(from, to);
                    lengthOfCurve += GetDistance(last, points[index]);
                    (from, last) = (to, points[index++]);
                }
                if (!(max[0] < visible.Left || max[1] < visible.Top || min[0] > visible.Right || min[1] > visible.Bottom))
                {
                    var part = sumOfCurve > around ? around / sumOfCurve : 1;
                    sum += Math.Min(sumOfCurve, around);
                    length += lengthOfCurve * part;
                    var isComplete = min[0] >= visible.Left && min[1] >= visible.Top && max[0] <= visible.Right && max[1] <= visible.Bottom;
                    pieces += !isComplete ? piecesOfCurve : isInside ? 0 : 1;
                    isInside = isComplete;
                }
                else
                {
                    isInside = false;
                }
            }
        }
        AddLine(last, start, matrix);
        return (sum, length, pieces);

        void AddLine(PointF64 from, PointF64 to, in Matrix3x2F64 matrix)
        {
            if (from == to)
            {
                return; // Such as before the first contour. It is where the last line has ended.
            }
            var (first, second) = (matrix.Transform(from), matrix.Transform(to));
            var (begin, end) = GetVisiblePart(first, second, visible);
            if (end > begin)
            {
                sum += (end - begin) * GetDistance(first, second);
                length += (end - begin) * GetDistance(from, to);
                pieces += isInside && begin == 0 ? 0 : 1;
                isInside = end == 1;
            }
            else
            {
                isInside = false;
            }
        }
    }

    // The part of a line in a rectangle, from 0 to 1. Each side cuts one of its ends. There is none if it does not begin before it ends.
    private static (double Begin, double End) GetVisiblePart(PointF64 from, PointF64 to, RectF64 visible)
    {
        var (x, y) = (to.X - from.X, to.Y - from.Y);
        var (first, last) = (0.0, 1.0);
        Cut(-x, from.X - visible.Left, ref first, ref last);
        Cut(x, visible.Right - from.X, ref first, ref last);
        Cut(-y, from.Y - visible.Top, ref first, ref last);
        Cut(y, visible.Bottom - from.Y, ref first, ref last);
        return (first, last);

        static void Cut(double direction, double distance, ref double first, ref double last)
        {
            if (direction < 0)
            {
                first = Math.Max(first, distance / direction);
            }
            else if (direction > 0)
            {
                last = Math.Min(last, distance / direction);
            }
            else if (distance < 0)
            {
                last = double.NegativeInfinity; // Beside the rectangle, and never nearer
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double GetDistance(PointF64 from, PointF64 to)
    {
        var (x, y) = (to.X - from.X, to.Y - from.Y);
        return Math.Sqrt(x * x + y * y);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<double> GetVector(PointF64 point) => Vector128.Create(point.X, point.Y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsInside(PointF64 point, Vector128<double> min, Vector128<double> max)
        => VectorHelper.IsAllTrue(Vector128.GreaterThanOrEqual(GetVector(point), min) & Vector128.LessThanOrEqual(GetVector(point), max));

    private static Vector128<double> GetExtremum(ReadOnlySpan<PointF64> curve)
        => Vector128.Create(QuadraticExtremum(curve[0].X, curve[1].X, curve[2].X), QuadraticExtremum(curve[0].Y, curve[1].Y, curve[2].Y));

    private static (Vector128<double> First, Vector128<double> Second) GetExtrema(ReadOnlySpan<PointF64> curve)
    {
        var (x0, x1) = CubicExtrema(curve[0].X, curve[1].X, curve[2].X, curve[3].X);
        var (y0, y1) = CubicExtrema(curve[0].Y, curve[1].Y, curve[2].Y, curve[3].Y);
        return (Vector128.Create(x0, y0), Vector128.Create(x1, y1));
    }

    // The value where the curve turns back, or one of its ends if it does not.
    private static double QuadraticExtremum(double p0, double p1, double p2)
    {
        if ((p0 <= p1 && p1 <= p2) || (p0 >= p1 && p1 >= p2))
        {
            return p0;
        }

        double d0 = p1 - p0, d1 = p1 - p2;
        if (double.IsInfinity(d0 + d1))
        {
            // Quarters, because the sum of four huge numbers can be infinite.
            d0 = p1 * 0.25 - p0 * 0.25;
            d1 = p1 * 0.25 - p2 * 0.25;
        }
        var t = d0 / (d0 + d1);
        return Lerp(Lerp(p0, p1, t), Lerp(p1, p2, t), t);
    }

    // The two values where the curve turns back, or one of its ends for each one that there is not.
    private static (double First, double Second) CubicExtrema(double p0, double p1, double p2, double p3)
    {
        if (Math.Min(p1, p2) >= Math.Min(p0, p3) && Math.Max(p1, p2) <= Math.Max(p0, p3))
        {
            return (p0, p0);
        }

        // The derivative is d0 (1 - t)² + 2 d1 t (1 - t) + d2 t². Its largest number becomes 1, so that no product is infinite or 0.
        double d0 = p1 * 0.5 - p0 * 0.5, d1 = p2 * 0.5 - p1 * 0.5, d2 = p3 * 0.5 - p2 * 0.5;
        var size = Math.Max(Math.Max(Math.Abs(d0), Math.Abs(d1)), Math.Abs(d2));
        (d0, d1, d2) = (d0 / size, d1 / size, d2 / size);

        // The formula for the roots that never subtracts two nearly equal numbers.
        double a = d0 - 2 * d1 + d2, b = d1 - d0;
        var discriminant = d1 * d1 - d0 * d2;
        if (!(discriminant >= 0))
        {
            return (p0, p0);
        }
        var q = -(b + Math.CopySign(Math.Sqrt(discriminant), b));
        return (Evaluate(q / a), Evaluate(d0 / q));

        double Evaluate(double t)
        {
            if (!(t > 0 && t < 1))
            {
                return p0;
            }
            double p01 = Lerp(p0, p1, t), p12 = Lerp(p1, p2, t), p23 = Lerp(p2, p3, t);
            return Lerp(Lerp(p01, p12, t), Lerp(p12, p23, t), t);
        }
    }

    // Two products, because the difference of two huge numbers can be infinite.
    private static double Lerp(double from, double to, double amount) => from * (1 - amount) + to * amount;
}

/// <summary>How much there is to draw of a path.</summary>
/// <param name="EdgeCount">How many lines and curves it has, with the lines that close its contours.</param>
/// <param name="ContourCount">How many contours it has.</param>
/// <param name="Length">How long the lines between all its points are.</param>
internal readonly record struct PathSize(int EdgeCount, int ContourCount, double Length);
