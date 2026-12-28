// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Recognizes simple shapes in the points of a path.</summary>
internal static class PathShapeFinder
{
    // The start, two curves for each corner, four edges and a fifth one if the path starts in the middle of one, and the end.
    private const int MaxVerbCount = 15;

    /// <summary>Finds the simple shape of a path.</summary>
    /// <param name="verbs">The verbs.</param>
    /// <param name="points">The points of all verbs. They are finite.</param>
    /// <param name="bounds">The smallest rectangle around the lines and the curves.</param>
    /// <param name="roundedRect">The rectangle and its corners, for every shape with an area.</param>
    public static PathShape Find(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, RectF64 bounds, out RoundedRectF64 roundedRect)
    {
        roundedRect = default;
        if (verbs.Length < 2 || verbs.Length > MaxVerbCount)
        {
            return PathShape.General;
        }
        if (verbs.Length == 2)
        {
            return verbs[1] == PathVerb.Line ? PathShape.Line : PathShape.General;
        }
        if (verbs[^1] != PathVerb.Close || bounds.IsEmpty)
        {
            return PathShape.General;
        }

        var walk = new Walk(bounds);
        var start = points[0];
        var index = 1;
        for (var i = 1; i < verbs.Length - 1; i++)
        {
            bool isPossible;
            if (verbs[i] == PathVerb.Line)
            {
                isPossible = walk.AddEdge(start, points[index]);
                index++;
            }
            else if (verbs[i] == PathVerb.Cubic && verbs[i + 1] == PathVerb.Cubic)
            {
                isPossible = walk.AddCorner(start, points.Slice(index, 6));
                index += 6;
                i++;
            }
            else
            {
                return PathShape.General;
            }
            if (!isPossible)
            {
                return PathShape.General;
            }
            start = points[index - 1];
        }
        return walk.AddEdge(start, points[0]) && walk.End(points[0]) ? walk.GetShape(out roundedRect) : PathShape.General;
    }

    /// <summary>Finds out whether the control points form one convex polygon.</summary>
    public static bool IsConvex(GeometryPath path)
    {
        var points = path.Points;
        if (!path.IsFinite || points.Length < 3 || path.Verbs[1..].Contains(PathVerb.Move))
        {
            return false;
        }

        // Points of a smooth outline are on a line, and rounding errors move them to both sides of it.
        const double tolerance = 1e-12;
        var bounds = RectF64.FromPoints(points);
        var minLength = Math.Max(bounds.Width, bounds.Height) * tolerance;
        SizeF64 first = default, last = default;
        var angle = 0.0;
        var previous = points[0];
        for (var i = 1; i <= points.Length; i++)
        {
            var point = points[i % points.Length];
            var edge = point - previous;
            if (edge.Length <= minLength)
            {
                continue;
            }
            if (last == default)
            {
                first = edge;
            }
            else if (!Turn(edge))
            {
                return false;
            }
            last = edge;
            previous = point;
        }

        // All turns together are one, not more.
        return last != default && Turn(first) && Math.Abs(angle) is > Math.PI and < 3 * Math.PI;

        bool Turn(SizeF64 next)
        {
            var turn = Math.Atan2(SizeF64.Cross(last, next), SizeF64.Dot(last, next));
            if (Math.Abs(turn) <= tolerance)
            {
                return true;
            }
            var isPossible = Math.Abs(turn) < Math.PI - tolerance && (angle == 0 || angle < 0 == turn < 0);
            angle += turn;
            return isPossible;
        }
    }

    // Follows an outline and collects its corners. Everything else than a rectangle with corners stops it.
    private struct Walk(RectF64 bounds)
    {
        private readonly RectF64 _bounds = bounds;

        // A billionth of the size, and the rounding errors of the coordinates.
        private readonly double _tolerance = Math.Max(bounds.Width, bounds.Height) * 1e-9
            + Math.Max(Math.Max(Math.Abs(bounds.Left), Math.Abs(bounds.Right)), Math.Max(Math.Abs(bounds.Top), Math.Abs(bounds.Bottom))) * 1e-14;

        private Point32 _firstDirection;
        private Point32 _direction;

        // The corners in the order of CSS, and which ones were found.
        private Corners _radii;
        private int _found;
        private int _lastCorner = -1;
        private int _step;

        public bool AddEdge(PointF64 from, PointF64 to)
        {
            var direction = GetDirection(to - from);
            return direction == default || ((direction.X == 0 || direction.Y == 0) && Turn(from, direction));
        }

        // The six points after the start are the ones of two curves.
        public bool AddCorner(PointF64 from, ReadOnlySpan<PointF64> points)
        {
            var to = points[5];
            var tangent = points[0] - from;
            var corner = Math.Abs(tangent.Width) >= Math.Abs(tangent.Height) ? new PointF64(to.X, from.Y) : new(from.X, to.Y);
            Span<PointF64> expected = stackalloc PointF64[6];
            Arc.GetCorner(from, corner, to, expected);
            for (var i = 0; i < points.Length; i++)
            {
                if (!IsNear(points[i], expected[i]))
                {
                    return false;
                }
            }

            if (!Turn(from, GetDirection(corner - from)) || !Add(corner, new(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y))))
            {
                return false;
            }
            _direction = GetDirection(to - corner);
            return true;
        }

        // The outline is back at its start.
        public bool End(PointF64 start) => _direction != default && Turn(start, _firstDirection) && _found == 0b1111;

        public readonly PathShape GetShape(out RoundedRectF64 roundedRect)
        {
            roundedRect = new(_bounds, _radii[0], _radii[1], _radii[2], _radii[3]);
            if (roundedRect.IsRect)
            {
                return PathShape.Rectangle;
            }
            for (var i = 0; i < 4; i++)
            {
                if (Math.Abs(_radii[i].Width * 2 - _bounds.Width) > _tolerance || Math.Abs(_radii[i].Height * 2 - _bounds.Height) > _tolerance)
                {
                    return PathShape.RoundedRectangle;
                }
            }
            roundedRect = new(_bounds, _bounds.Size * 0.5);
            return PathShape.Ellipse;
        }

        // Another direction than the last one is a sharp corner.
        private bool Turn(PointF64 point, Point32 direction)
        {
            if (_direction == default)
            {
                _firstDirection = direction;
            }
            else if (direction.X == -_direction.X && direction.Y == -_direction.Y)
            {
                return false;
            }
            else if (direction != _direction && !Add(point, default))
            {
                return false;
            }
            _direction = direction;
            return true;
        }

        private bool Add(PointF64 point, SizeF64 radius)
        {
            var isRight = Math.Abs(point.X - _bounds.Right) <= Math.Abs(point.X - _bounds.Left);
            var isBottom = Math.Abs(point.Y - _bounds.Bottom) <= Math.Abs(point.Y - _bounds.Top);
            var corner = isBottom ? (isRight ? 2 : 3) : (isRight ? 1 : 0);
            if (!IsNear(point, new(isRight ? _bounds.Right : _bounds.Left, isBottom ? _bounds.Bottom : _bounds.Top)) || (_found & (1 << corner)) != 0)
            {
                return false;
            }

            // The next corner is always the one beside the last, in the same direction.
            if (_lastCorner >= 0)
            {
                var step = (corner - _lastCorner) & 3;
                if (step == 2 || (_step != 0 && step != _step))
                {
                    return false;
                }
                _step = step;
            }
            _lastCorner = corner;
            _found |= 1 << corner;
            _radii[corner] = radius;
            return true;
        }

        private readonly bool IsNear(PointF64 left, PointF64 right) => Vector128.LessThanOrEqualAll(Vector128.Abs((left - right).Vector), Vector128.Create(_tolerance));

        private readonly Point32 GetDirection(SizeF64 vector) => new(GetSign(vector.Width), GetSign(vector.Height));

        private readonly int GetSign(double value) => Math.Abs(value) <= _tolerance ? 0 : Math.Sign(value);
    }

    [System.Runtime.CompilerServices.InlineArray(4)]
    private struct Corners
    {
        private SizeF64 _first;
    }
}
