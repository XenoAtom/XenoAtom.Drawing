// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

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
    public static int GetWinding(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, PointF64 point)
    {
        PointF64 start = default, last = default;
        var winding = 0;
        var index = 0;
        foreach (var verb in verbs)
        {
            switch (verb)
            {
                case PathVerb.Move:
                    winding += GetLine(last, start, point);
                    start = points[index];
                    break;

                case PathVerb.Line:
                    winding += GetLine(last, points[index], point);
                    break;

                case PathVerb.Quadratic:
                    winding += GetQuadratic(last, points[index], points[index + 1], point, 0);
                    break;

                case PathVerb.Cubic:
                    winding += GetCubic(last, points[index], points[index + 1], points[index + 2], point, 0);
                    break;

                case PathVerb.Close:
                    // The next contour or the end does it.
                    continue;
            }
            index += PathData.GetPointCount(verb);
            last = points[index - 1];
        }
        return winding + GetLine(last, start, point);
    }

    /// <summary>Returns 1 if a line crosses the way from the point to the left upwards, -1 if downwards, and otherwise 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetLine(PointF64 from, PointF64 to, PointF64 point)
    {
        var crossing = GetCrossing(from, to, point);
        return crossing == 0 || !IsRight(from, to, point) ? 0 : crossing;
    }

    // What a line gives if it is completely left of the point.
    private static int GetCrossing(PointF64 from, PointF64 to, PointF64 point) => (to.Y <= point.Y ? 1 : 0) - (from.Y <= point.Y ? 1 : 0);

    // Whether the point is on a line or right of it. The line goes over the height of the point.
    private static bool IsRight(PointF64 from, PointF64 to, PointF64 point)
    {
        // Always from the top to the bottom, so that two shapes with the same edge agree about it.
        var (top, bottom) = from.Y < to.Y ? (from, to) : (to, from);
        SizeF64 way = bottom - top, toPoint = point - top;
        double left = toPoint.Width * way.Height, right = toPoint.Height * way.Width;
        var size = Math.Abs(left) + Math.Abs(right);
        if (size > 1e-280 && double.IsFinite(size))
        {
            return left >= right;
        }

        // The products are too large or too small. The ends of the line can even be farther apart than the largest number.
        double x = way.Width, y = way.Height, px = toPoint.Width, py = toPoint.Height;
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

    private static int GetQuadratic(PointF64 p0, PointF64 p1, PointF64 p2, PointF64 point, int depth)
    {
        var winding = 0;
        while (true)
        {
            PointF64 min = PointF64.Min(PointF64.Min(p0, p1), p2), max = PointF64.Max(PointF64.Max(p0, p1), p2);
            if (TryDecide(min, max, p0, p2, point, depth++, ref winding))
            {
                return winding;
            }
            PointF64 p01 = GetMiddle(p0, p1), p12 = GetMiddle(p1, p2), middle = GetMiddle(p01, p12);
            winding += GetQuadratic(p0, p01, middle, point, depth);
            (p0, p1) = (middle, p12);
        }
    }

    private static int GetCubic(PointF64 p0, PointF64 p1, PointF64 p2, PointF64 p3, PointF64 point, int depth)
    {
        var winding = 0;
        while (true)
        {
            PointF64 min = PointF64.Min(PointF64.Min(p0, p1), PointF64.Min(p2, p3)), max = PointF64.Max(PointF64.Max(p0, p1), PointF64.Max(p2, p3));
            if (TryDecide(min, max, p0, p3, point, depth++, ref winding))
            {
                return winding;
            }
            PointF64 p01 = GetMiddle(p0, p1), p12 = GetMiddle(p1, p2), p23 = GetMiddle(p2, p3);
            PointF64 p012 = GetMiddle(p01, p12), p123 = GetMiddle(p12, p23), middle = GetMiddle(p012, p123);
            winding += GetCubic(p0, p01, p012, middle, point, depth);
            (p0, p1, p2) = (middle, p123, p23);
        }
    }

    // Adds what a curve between two corners gives, if the point is not between them too. Then only the ends of the curve count.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryDecide(PointF64 min, PointF64 max, PointF64 start, PointF64 end, PointF64 point, int depth, ref int winding)
    {
        if (!(min.X <= point.X && min.Y <= point.Y && max.Y > point.Y))
        {
            return true;
        }
        if (max.X <= point.X)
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

    // Two products, because the sum of two huge numbers can be infinite.
    private static PointF64 GetMiddle(PointF64 first, PointF64 second) => new(first.X * 0.5 + second.X * 0.5, first.Y * 0.5 + second.Y * 0.5);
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
        var last = _last;
        var winding = 0;
        foreach (var next in points)
        {
            winding += PathWinding.GetLine(last, next, point);
            last = next;
        }
        _last = last;
        Winding += winding;
    }

    public void EndContour(bool isClosed) => Winding += PathWinding.GetLine(_last, _start, point);
}
