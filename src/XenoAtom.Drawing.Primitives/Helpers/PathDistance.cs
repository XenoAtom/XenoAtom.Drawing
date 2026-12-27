// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Helpers;

/// <summary>Finds out whether an outline goes past a point within a distance.</summary>
internal static class PathDistance
{
    // Each half bends four times less, and a distance of a millionth of the size needs 14 halves of halves. Whatever the numbers are, more never help:
    // a curve has at most 65,536 pieces.
    private const int MaxDepth = 16;

    /// <summary>Returns whether a point is on the outline of a path, or very close to it. All contours count as closed.</summary>
    /// <param name="verbs">The verbs of the path.</param>
    /// <param name="points">Their points. All are finite.</param>
    /// <param name="bounds">The rectangle around the lines and curves.</param>
    /// <param name="controlBounds">The rectangle around all points. Those that control a curve can be far outside of the other one.</param>
    /// <param name="point">The point.</param>
    /// <param name="share">How far away the point can be, as a share of the longer side of the bounds. Not less than a millionth, see <see cref="MaxDepth"/>.</param>
    public static bool IsOnOutline(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, RectF64 bounds, RectF64 controlBounds, PointF64 point, double share)
    {
        // Make the point the origin. Scale the size before taking a share, which could be smaller than double.Epsilon.
        var scale = Math.Min(1 / Math.Max(controlBounds.Width, controlBounds.Height), Math.ScaleB(1, 1000));
        if (scale == 0)
        {
            return false; // The size is infinite
        }
        var distance = Math.Max(bounds.Width, bounds.Height) * scale * share;
        var (min, max) = (Get(bounds.TopLeft), Get(bounds.BottomRight));
        if (!(min.X <= distance && min.Y <= distance && max.X >= -distance && max.Y >= -distance))
        {
            return false;
        }
        PointF64 start = default, last = default;
        var index = 0;
        var hasSegment = false;
        foreach (var verb in verbs)
        {
            PointF64 next;
            bool isNear;
            switch (verb)
            {
                case PathVerb.Move:
                    if (hasSegment && IsNear(last, start, distance))
                    {
                        return true;
                    }
                    start = last = Get(points[index++]);
                    hasSegment = false;
                    continue;

                case PathVerb.Line:
                    next = Get(points[index++]);
                    isNear = IsNear(last, next, distance);
                    break;

                case PathVerb.Quadratic:
                    var control = Get(points[index]);
                    next = Get(points[index + 1]);
                    isNear = IsNear(last, PointF64.Lerp(last, control, 2.0 / 3), PointF64.Lerp(next, control, 2.0 / 3), next, distance, 0);
                    index += 2;
                    break;

                case PathVerb.Cubic:
                    next = Get(points[index + 2]);
                    isNear = IsNear(last, Get(points[index]), Get(points[index + 1]), next, distance, 0);
                    index += 3;
                    break;

                default:
                    continue; // The next contour, or the end of the path, closes this one
            }
            if (isNear)
            {
                return true;
            }
            (last, hasSegment) = (next, true);
        }
        return hasSegment && IsNear(last, start, distance);

        PointF64 Get(PointF64 value)
        {
            var delta = value - point;
            return delta.IsFinite ? (PointF64)(delta * scale) : (PointF64)(value * scale - point * scale);
        }
    }

    /// <summary>Returns whether a line goes past the origin within a distance.</summary>
    public static bool IsNear(PointF64 from, PointF64 to, double distance)
    {
        var way = to - from;
        var (a, b) = ((SizeF64)from, (SizeF64)to);
        if (SizeF64.Dot(a, way) >= 0)
        {
            return a.LengthSquared <= distance * distance;
        }
        if (SizeF64.Dot(b, way) <= 0)
        {
            return b.LengthSquared <= distance * distance;
        }
        // The height of the triangle from the origin. A projection from the far end can lose the entire distance.
        var area = SizeF64.Cross(a, b);
        return area * area <= distance * distance * way.LengthSquared;
    }

    private static bool IsNear(PointF64 p0, PointF64 p1, PointF64 p2, PointF64 p3, double distance, int depth)
    {
        PointF64 min = PointF64.Min(PointF64.Min(p0, p1), PointF64.Min(p2, p3)), max = PointF64.Max(PointF64.Max(p0, p1), PointF64.Max(p2, p3));
        if (!(min.X <= distance && min.Y <= distance && max.X >= -distance && max.Y >= -distance))
        {
            return false;
        }

        // A curve is never farther from its chord than its control points are from the thirds of it.
        var bend = Math.Max((p1 - PointF64.Lerp(p0, p3, 1.0 / 3)).LengthSquared, (p2 - PointF64.Lerp(p0, p3, 2.0 / 3)).LengthSquared);
        if (bend == 0 || depth == MaxDepth)
        {
            return IsNear(p0, p3, distance);
        }
        // Even a small bend can put the curve and its chord on different sides of the limit.
        if (bend <= distance * distance)
        {
            var error = Math.Sqrt(bend);
            if (IsNear(p0, p3, distance - error))
            {
                return true;
            }
            if (!IsNear(p0, p3, distance + error))
            {
                return false;
            }
        }
        PointF64 p01 = PointF64.Lerp(p0, p1, 0.5), p12 = PointF64.Lerp(p1, p2, 0.5), p23 = PointF64.Lerp(p2, p3, 0.5);
        PointF64 p012 = PointF64.Lerp(p01, p12, 0.5), p123 = PointF64.Lerp(p12, p23, 0.5), middle = PointF64.Lerp(p012, p123, 0.5);
        return IsNear(p0, p01, p012, middle, distance, depth + 1) || IsNear(middle, p123, p23, p3, distance, depth + 1);
    }
}

/// <summary>Finds out whether lines go around a point, or past it within a distance.</summary>
internal struct TouchFinder(PointF64 point, double distance) : ILineSink
{
    private WindingCounter _counter = new(point);
    private PointF64 _start;
    private PointF64 _last;
    private bool _isNear;

    /// <summary>Gets whether the point is inside or on a line, after the end of a contour.</summary>
    public readonly bool HasTouched => _isNear || _counter.Winding != 0;

    public void BeginContour(PointF64 start)
    {
        _start = _last = start;
        _counter.BeginContour(start);
    }

    public void AddLines(scoped ReadOnlySpan<PointF64> points)
    {
        foreach (var next in points)
        {
            AddLine(next);
        }
        _counter.AddLines(points);
    }

    public void EndContour(bool isClosed)
    {
        AddLine(_start);
        _counter.EndContour(isClosed);
    }

    private void AddLine(PointF64 next)
    {
        _isNear |= PathDistance.IsNear((PointF64)(_last - point), (PointF64)(next - point), distance);
        _last = next;
    }
}
