// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Counts how often a path goes around a point.</summary>
/// <remarks>
/// It counts the crossings of the path with the horizontal line from the point to the left. A point on an edge counts as right of it, and one
/// at the height of a corner as below it. So a shape contains its left and top edges, and a point is in only one of two shapes side by side.
/// </remarks>
internal static class PathWinding
{
    // Halving a curve so many times makes pieces that are smaller than the last bit of its size.
    private const int MaxDepth = 64;

    /// <summary>
    /// Returns the winding number of a path whose numbers are finite. All contours count as closed. A turn from +x to +y is positive.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetWinding(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, PointF64 point)
    {
        // Polylines are at the start of a path, or it has none. To look for them between all verbs makes text slower, also in the same method.
        return VerbHelper.HasManyLines(verbs, 1) ? GetWindingOfPolylines(verbs, points, point) : GetWindingOfContours(verbs, points, point);
    }

    private static int GetWindingOfPolylines(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, PointF64 point)
    {
        var winding = 0;
        do
        {
            var count = 1 + VerbHelper.CountLines(verbs, 1);
            if (count < verbs.Length && verbs[count] is PathVerb.Quadratic or PathVerb.Cubic)
            {
                break;
            }
            winding += GetLines(points[..count], point) + GetLine(points[count - 1], points[0], point);
            points = points[count..];
            verbs = verbs[(count < verbs.Length && verbs[count] == PathVerb.Close ? count + 1 : count)..];
        }
        while (VerbHelper.HasManyLines(verbs, 1));
        return winding + GetWindingOfContours(verbs, points, point);
    }

    private static int GetWindingOfContours(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, PointF64 point)
    {
        PointF64 start = default, last = default;
        var winding = 0;
        var index = 0;
        foreach (var verb in verbs)
        {
            PointF64 next;

            // Not a case of the switch: its jump would take a quarter of the time of a long polyline.
            if (verb == PathVerb.Line)
            {
                next = points[index++];
                winding += GetLine(last, next, point);
                last = next;
                continue;
            }
            switch (verb)
            {
                case PathVerb.Move:
                    next = points[index++];
                    winding += GetLine(last, start, point);
                    start = next;
                    break;

                case PathVerb.Quadratic:
                    next = points[index + 1];
                    winding += GetQuadratic(last, points[index], next, point, 0);
                    index += 2;
                    break;

                case PathVerb.Cubic:
                    next = points[index + 2];
                    winding += GetCubic(last, points[index], points[index + 1], next, point, 0);
                    index += 3;
                    break;

                default:
                    // The end of a contour: the next one, or the end of the path, does it.
                    continue;
            }
            last = next;
        }
        return winding + GetLine(last, start, point);
    }

    /// <summary>Returns the sum of <see cref="GetLine"/> for the lines from each point to the next.</summary>
    /// <param name="points">The points, at least one.</param>
    /// <param name="point">The point that the lines go around.</param>
    public static int GetLines(ReadOnlySpan<PointF64> points, PointF64 point)
    {
        // Most lines do not go over the height of the point, and then they do not count.
        var winding = 0;
        while (true)
        {
            var count = PointKernels.CountOnSide(points, point.Y, points[0].Y <= point.Y);
            if (count == points.Length)
            {
                return winding;
            }
            winding += GetLine(points[count - 1], points[count], point);
            points = points[count..];
        }
    }

    /// <summary>Returns 1 if a line crosses the way from the point to the left upwards, -1 if downwards, and otherwise 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetLine(PointF64 from, PointF64 to, PointF64 point)
    {
        var crossing = GetCrossing(from, to, point);
        if (crossing == 0)
        {
            return 0;
        }

        // Always from the top to the bottom, so that two shapes with the same edge agree about it.
        var (top, bottom) = crossing < 0 ? (from, to) : (to, from);
        return IsRight(top, bottom, point) ? crossing : 0;
    }

    // What a line gives if it is completely left of the point.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetCrossing(PointF64 from, PointF64 to, PointF64 point)
        => (int)(Vector128.LessThanOrEqual(from.Vector, point.Vector).AsInt64() - Vector128.LessThanOrEqual(to.Vector, point.Vector).AsInt64()).GetElement(1);

    // Whether the point is on a line or right of it. The line goes over the height of the point.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsRight(PointF64 top, PointF64 bottom, PointF64 point)
    {
        SizeF64 way = bottom - top, toPoint = point - top;
        var products = toPoint.Vector * VectorHelper.Swap(way.Vector);
        double left = products.ToScalar(), right = products.GetElement(1);
        var size = Math.Abs(left) + Math.Abs(right);
        return size > 1e-280 && double.IsFinite(size) ? left >= right : IsRightOfExtremeLine(top, bottom, point);
    }

    // The products are too large or too small. The ends of the line can even be farther apart than the largest number.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsRightOfExtremeLine(PointF64 top, PointF64 bottom, PointF64 point)
    {
        double x = bottom.X - top.X, y = bottom.Y - top.Y, px = point.X - top.X, py = point.Y - top.Y;
        if (!double.IsFinite(x))
        {
            x = bottom.X * 0.5 - top.X * 0.5;
            px = point.X * 0.5 - top.X * 0.5;
        }
        if (!double.IsFinite(y))
        {
            y = bottom.Y * 0.5 - top.Y * 0.5;
            py = point.Y * 0.5 - top.Y * 0.5;
        }
        return x == 0 ? px >= 0 : x > 0 ? px / x >= py / y : px / x <= py / y;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetQuadratic(PointF64 p0, PointF64 p1, PointF64 p2, PointF64 point, int depth)
    {
        var winding = 0;
        Vector128<double> is0 = IsBefore(p0, point), is1 = IsBefore(p1, point), is2 = IsBefore(p2, point);
        return TryDecide(is0 & is1 & is2, is0 | is1 | is2, p0, p2, point, depth, ref winding) ? winding : DivideQuadratic(p0, p1, p2, point, depth + 1);
    }

    // Few curves need it. Inlined, both methods would unroll their recursion into the loop over the path.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int DivideQuadratic(PointF64 p0, PointF64 p1, PointF64 p2, PointF64 point, int depth)
    {
        if (depth == 1 && IsTiny(p0) && IsTiny(p1) && IsTiny(p2))
        {
            return DivideQuadratic(p0 * Scale, p1 * Scale, p2 * Scale, point * Scale, depth + 1);
        }
        PointF64 p01 = GetMiddle(p0, p1), p12 = GetMiddle(p1, p2), middle = GetMiddle(p01, p12);
        return GetQuadratic(p0, p01, middle, point, depth) + GetQuadratic(middle, p12, p2, point, depth);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetCubic(PointF64 p0, PointF64 p1, PointF64 p2, PointF64 p3, PointF64 point, int depth)
    {
        var winding = 0;
        Vector128<double> is0 = IsBefore(p0, point), is1 = IsBefore(p1, point), is2 = IsBefore(p2, point), is3 = IsBefore(p3, point);
        return TryDecide(is0 & is1 & (is2 & is3), is0 | is1 | (is2 | is3), p0, p3, point, depth, ref winding) ? winding : DivideCubic(p0, p1, p2, p3, point, depth + 1);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int DivideCubic(PointF64 p0, PointF64 p1, PointF64 p2, PointF64 p3, PointF64 point, int depth)
    {
        if (depth == 1 && IsTiny(p0) && IsTiny(p1) && IsTiny(p2) && IsTiny(p3))
        {
            return DivideCubic(p0 * Scale, p1 * Scale, p2 * Scale, p3 * Scale, point * Scale, depth + 1);
        }
        PointF64 p01 = GetMiddle(p0, p1), p12 = GetMiddle(p1, p2), p23 = GetMiddle(p2, p3);
        PointF64 p012 = GetMiddle(p01, p12), p123 = GetMiddle(p12, p23), middle = GetMiddle(p012, p123);
        return GetCubic(p0, p01, p012, middle, point, depth) + GetCubic(middle, p123, p23, p3, point, depth);
    }

    // In which directions a control point is not after the point.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<double> IsBefore(PointF64 control, PointF64 point) => Vector128.LessThanOrEqual(control.Vector, point.Vector);

    // Adds what a curve gives, if its control points are not on all sides of the point. Then only the ends of the curve count. The masks say
    // in which directions all control points are not after the point, and in which any one is.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryDecide(Vector128<double> all, Vector128<double> any, PointF64 start, PointF64 end, PointF64 point, int depth, ref int winding)
    {
        // First whether the curve is right of the point: along a line of text, the processor can guess it. Then whether it is above or below.
        if (!VectorHelper.IsTrue(any, 0) || !VectorHelper.IsTrue(Vector128.AndNot(any, all), 1))
        {
            return true;
        }
        if (VectorHelper.IsTrue(all, 0))
        {
            winding += GetCrossing(start, end, point);
            return true;
        }
        if (depth == MaxDepth)
        {
            winding += GetLine(start, end, point);
            return true;
        }
        return false;
    }

    // Leave room to halve the points of even the smallest curve without rounding a middle to zero.
    private static readonly double Scale = Math.ScaleB(1, 1000);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsTiny(PointF64 point) => Vector128.LessThanAll(Vector128.Abs(point.Vector), Vector128.Create(1e-280));

    // Two products, because the sum of two huge numbers can be infinite.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PointF64 GetMiddle(PointF64 first, PointF64 second) => new(first.Vector * 0.5 + second.Vector * 0.5);
}

/// <summary>Counts how often lines go around a point.</summary>
internal struct WindingCounter(PointF64 point) : ILineSink
{
    private PointF64 _start;
    private PointF64 _last;

    /// <summary>Gets the winding number, after the end of a contour.</summary>
    public int Winding { get; private set; }

    public void BeginContour(PointF64 start) => _start = _last = start;

    public void AddLines(scoped ReadOnlySpan<PointF64> points)
    {
        if (!points.IsEmpty)
        {
            Winding += PathWinding.GetLine(_last, points[0], point) + PathWinding.GetLines(points, point);
            _last = points[^1];
        }
    }

    public void EndContour(bool isClosed) => Winding += PathWinding.GetLine(_last, _start, point);
}
