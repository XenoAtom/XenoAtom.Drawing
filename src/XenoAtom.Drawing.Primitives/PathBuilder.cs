// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Makes a path from lines, curves and simple shapes.</summary>
/// <remarks>
/// <para>
/// A path has contours. <see cref="MoveTo"/> starts one, the other methods with <c>To</c> continue it from its last point, and
/// <see cref="Close"/> joins its end with its start. What continues after that starts at the same point again.
/// </para>
/// <para>
/// A builder keeps its memory: <see cref="Clear"/> it and use it again. A path that is needed only once can go from here directly to
/// <see cref="PathFlattener"/>, without <see cref="Build"/> and without any allocation. As a sink, it makes a path of lines.
/// </para>
/// <para>
/// All methods take any number. A path with one that is infinite or <c>NaN</c> has no inside and no outline: see
/// <see cref="GeometryPath.IsFinite"/>. A builder must not be used by several threads at the same time.
/// </para>
/// </remarks>
public sealed class PathBuilder : ILineSink
{
    private PathVerb[] _verbs = [];
    private PointF64[] _points = [];
    private int _verbCount;
    private int _pointCount;

    // The index of the first point of the last contour, and whether that contour can go on.
    private int _start;
    private bool _isOpen;

    /// <summary>Gets whether there is no contour yet.</summary>
    public bool IsEmpty => _verbCount == 0;

    /// <summary>Gets the point where the next line or curve starts, or the origin if there is no contour yet.</summary>
    public PointF64 CurrentPoint => _pointCount == 0 ? default : _points[_isOpen ? _pointCount - 1 : _start];

    internal ReadOnlySpan<PathVerb> Verbs => _verbs.AsSpan(0, _verbCount);

    internal ReadOnlySpan<PointF64> Points => _points.AsSpan(0, _pointCount);

    /// <summary>Removes everything, and keeps the memory for the next path.</summary>
    public PathBuilder Clear()
    {
        _verbCount = 0;
        _pointCount = 0;
        _start = 0;
        _isOpen = false;
        return this;
    }

    /// <summary>Makes a path of everything so far. The builder does not change.</summary>
    /// <returns>The path. A contour at the end that has nothing but its start is left out.</returns>
    public GeometryPath Build()
    {
        int verbCount = _verbCount, pointCount = _pointCount;
        if (verbCount > 0 && _verbs[verbCount - 1] == PathVerb.Move)
        {
            verbCount--;
            pointCount--;
        }
        return verbCount == 0 ? GeometryPath.Empty : new(_verbs.AsSpan(0, verbCount).ToArray(), _points.AsSpan(0, pointCount).ToArray());
    }

    /// <summary>Starts a contour. The one before stays open, except if it was closed.</summary>
    /// <param name="point">Its first point.</param>
    public PathBuilder MoveTo(PointF64 point)
    {
        if (_verbCount > 0 && _verbs[_verbCount - 1] == PathVerb.Move)
        {
            // Nothing came after the last one.
            _points[_pointCount - 1] = point;
            return this;
        }
        _start = _pointCount;
        _isOpen = true;
        Add(PathVerb.Move, 1)[0] = point;
        return this;
    }

    /// <summary>Adds a line from the last point.</summary>
    /// <param name="point">Its end.</param>
    /// <exception cref="InvalidOperationException">There is no contour. Start one with <see cref="MoveTo"/>.</exception>
    public PathBuilder LineTo(PointF64 point)
    {
        Continue();
        Add(PathVerb.Line, 1)[0] = point;
        return this;
    }

    /// <summary>Adds a line to each of many points, one after the other.</summary>
    /// <param name="points">The ends of the lines.</param>
    /// <exception cref="InvalidOperationException">There is no contour. Start one with <see cref="MoveTo"/>.</exception>
    public PathBuilder LinesTo(params ReadOnlySpan<PointF64> points)
    {
        if (!points.IsEmpty)
        {
            Continue();
            points.CopyTo(Add(PathVerb.Line, points.Length, points.Length));
        }
        return this;
    }

    /// <summary>Adds a quadratic Bézier curve from the last point.</summary>
    /// <param name="control">The control point: the curve leaves its start in this direction, and comes to its end from there.</param>
    /// <param name="end">Its end.</param>
    /// <exception cref="InvalidOperationException">There is no contour. Start one with <see cref="MoveTo"/>.</exception>
    public PathBuilder QuadraticTo(PointF64 control, PointF64 end)
    {
        Continue();
        var points = Add(PathVerb.Quadratic, 2);
        points[1] = end;
        points[0] = control;
        return this;
    }

    /// <summary>Adds a cubic Bézier curve from the last point.</summary>
    /// <param name="control1">The first control point: the curve leaves its start in this direction.</param>
    /// <param name="control2">The second control point: the curve comes to its end from there.</param>
    /// <param name="end">Its end.</param>
    /// <exception cref="InvalidOperationException">There is no contour. Start one with <see cref="MoveTo"/>.</exception>
    public PathBuilder CubicTo(PointF64 control1, PointF64 control2, PointF64 end)
    {
        Continue();
        var points = Add(PathVerb.Cubic, 3);
        points[2] = end;
        points[1] = control2;
        points[0] = control1;
        return this;
    }

    /// <summary>Adds a part of an ellipse from the last point to another one, as the command <c>A</c> of SVG does.</summary>
    /// <param name="radius">
    /// The horizontal and the vertical radius. Their signs do not matter. If they are too small to reach the end, both grow by the same factor
    /// until they do. If one is 0, the arc is a line.
    /// </param>
    /// <param name="rotation">The angle in radians by which the ellipse is turned. A positive one turns to the right on a screen.</param>
    /// <param name="isLargeArc">Whether to take the way around the ellipse that is longer than half of it.</param>
    /// <param name="isClockwise">Whether to go around to the right, as a clock on a screen: the flag <c>sweep</c> of SVG.</param>
    /// <param name="end">The end of the arc. If it is the last point, nothing is added.</param>
    /// <remarks>
    /// The arc becomes cubic curves of at most an eighth of a turn. They are nowhere farther from the ellipse than 4.3 millionths of its
    /// radius: 0.004 pixels for a radius of 1000 pixels.
    /// </remarks>
    /// <exception cref="InvalidOperationException">There is no contour. Start one with <see cref="MoveTo"/>.</exception>
    public PathBuilder ArcTo(SizeF64 radius, double rotation, bool isLargeArc, bool isClockwise, PointF64 end)
    {
        Continue();
        if (Arc.TryCreate(CurrentPoint, radius, rotation, isLargeArc, isClockwise, end, out var arc))
        {
            AddArc(arc, end);
        }
        else if (end != CurrentPoint)
        {
            LineTo(end);
        }
        return this;
    }

    /// <summary>Adds a part of a circle around a point.</summary>
    /// <param name="center">The center of the circle.</param>
    /// <param name="radius">The radius. Its sign does not matter.</param>
    /// <param name="startAngle">The angle in radians where the arc starts. 0 is at the right of the center, and a quarter of a turn below it.</param>
    /// <param name="sweepAngle">How far it goes. A positive angle turns to the right on a screen. At most one turn is used.</param>
    /// <remarks>A line connects the last point with the start of the arc. Without a contour, the arc starts one.</remarks>
    public PathBuilder ArcAround(PointF64 center, double radius, double startAngle, double sweepAngle) => ArcAround(center, new(radius, radius), 0, startAngle, sweepAngle);

    /// <summary>Adds a part of an ellipse around a point.</summary>
    /// <param name="center">The center of the ellipse.</param>
    /// <param name="radius">The horizontal and the vertical radius. Their signs do not matter.</param>
    /// <param name="rotation">The angle in radians by which the ellipse is turned. A positive one turns to the right on a screen.</param>
    /// <param name="startAngle">
    /// The angle in radians where the arc starts, before the rotation. 0 is at the right of the center, and a quarter of a turn below it. In
    /// between, it is the angle on a circle that is then stretched to the ellipse.
    /// </param>
    /// <param name="sweepAngle">How far it goes. A positive angle turns to the right on a screen. At most one turn is used.</param>
    /// <remarks>
    /// A line connects the last point with the start of the arc. Without a contour, the arc starts one. The curves are those of
    /// <see cref="ArcTo"/>.
    /// </remarks>
    public PathBuilder ArcAround(PointF64 center, SizeF64 radius, double rotation, double startAngle, double sweepAngle)
    {
        var arc = Arc.Create(center, radius, rotation, startAngle, sweepAngle, out var end);
        if (!_isOpen)
        {
            MoveTo(arc.Start);
        }
        else if (CurrentPoint != arc.Start)
        {
            LineTo(arc.Start);
        }
        AddArc(arc, end);
        return this;
    }

    /// <summary>Joins the end of the contour with its start, by a line if they differ. Without a contour, nothing happens.</summary>
    public PathBuilder Close()
    {
        if (_isOpen)
        {
            Add(PathVerb.Close, 0);
            _isOpen = false;
        }
        return this;
    }

    /// <summary>Adds a rectangle as a closed contour, clockwise from the corner at the left and the top.</summary>
    public PathBuilder AddRect(RectF64 rect) => AddPolygon(rect.TopLeft, rect.TopRight, rect.BottomRight, rect.BottomLeft);

    /// <summary>Adds a closed contour of straight lines.</summary>
    /// <param name="points">Its corners.</param>
    public PathBuilder AddPolygon(params ReadOnlySpan<PointF64> points)
    {
        if (!points.IsEmpty)
        {
            MoveTo(points[0]).LinesTo(points[1..]).Close();
        }
        return this;
    }

    /// <summary>Adds a rectangle with round corners as a closed contour, clockwise from the left end of its upper edge.</summary>
    /// <remarks>Each corner becomes two cubic curves, as precise as those of <see cref="ArcTo"/>.</remarks>
    public PathBuilder AddRoundedRect(in RoundedRectF64 roundedRect)
    {
        var rect = roundedRect.Rect;
        if (roundedRect.IsRect)
        {
            return AddRect(rect);
        }

        SizeF64 topLeft = roundedRect.TopLeftRadius, topRight = roundedRect.TopRightRadius, bottomRight = roundedRect.BottomRightRadius, bottomLeft = roundedRect.BottomLeftRadius;
        // A radius as long as the side can end beyond it by a rounding error.
        PointF64 start = new(Math.Min(rect.Left + topLeft.Width, rect.Right), rect.Top);
        MoveTo(start);
        AddCorner(new(Math.Max(rect.Right - topRight.Width, rect.Left), rect.Top), rect.TopRight, new(rect.Right, Math.Min(rect.Top + topRight.Height, rect.Bottom)));
        AddCorner(new(rect.Right, Math.Max(rect.Bottom - bottomRight.Height, rect.Top)), rect.BottomRight, new(Math.Max(rect.Right - bottomRight.Width, rect.Left), rect.Bottom));
        AddCorner(new(Math.Min(rect.Left + bottomLeft.Width, rect.Right), rect.Bottom), rect.BottomLeft, new(rect.Left, Math.Max(rect.Bottom - bottomLeft.Height, rect.Top)));
        AddCorner(new(rect.Left, Math.Min(rect.Top + topLeft.Height, rect.Bottom)), rect.TopLeft, start);
        return Close();
    }

    /// <summary>Adds an ellipse as a closed contour, clockwise from its top.</summary>
    /// <param name="rect">The rectangle around it. A square gives a circle.</param>
    /// <remarks>It becomes eight cubic curves, as precise as those of <see cref="ArcTo"/>.</remarks>
    public PathBuilder AddEllipse(RectF64 rect)
    {
        var center = rect.Center;
        PointF64 top = new(center.X, rect.Top), right = new(rect.Right, center.Y), bottom = new(center.X, rect.Bottom), left = new(rect.Left, center.Y);
        MoveTo(top);
        AddCorner(top, rect.TopRight, right);
        AddCorner(right, rect.BottomRight, bottom);
        AddCorner(bottom, rect.BottomLeft, left);
        AddCorner(left, rect.TopLeft, top);
        return Close();
    }

    /// <summary>Adds all contours of another path. They stay apart from the ones that are here.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public PathBuilder AddPath(GeometryPath path) => AddPath(path, Matrix3x2F64.Identity);

    /// <summary>Adds all contours of another path after a transform. They stay apart from the ones that are here.</summary>
    /// <param name="path">The other path.</param>
    /// <param name="matrix">What to do with its points.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public PathBuilder AddPath(GeometryPath path, in Matrix3x2F64 matrix)
    {
        ArgumentNullException.ThrowIfNull(path);
        var verbs = path.Verbs;
        if (verbs.IsEmpty)
        {
            return this;
        }

        if (_verbCount > 0 && _verbs[_verbCount - 1] == PathVerb.Move)
        {
            _verbCount--;
            _pointCount--;
        }
        EnsureCapacity(verbs.Length, path.Points.Length);
        verbs.CopyTo(_verbs.AsSpan(_verbCount));
        matrix.Transform(path.Points, _points.AsSpan(_pointCount, path.Points.Length));
        _start = _pointCount + PathData.GetLastContourStart(verbs, path.Points.Length);
        _isOpen = verbs[^1] != PathVerb.Close;
        _verbCount += verbs.Length;
        _pointCount += path.Points.Length;
        return this;
    }

    void ILineSink.BeginContour(PointF64 start) => MoveTo(start);

    void ILineSink.AddLines(scoped ReadOnlySpan<PointF64> points) => LinesTo(points);

    void ILineSink.EndContour(bool isClosed)
    {
        if (isClosed)
        {
            Close();
        }
    }

    // A line to the start of a corner, if there is a distance, and the corner itself, if it is round.
    private void AddCorner(PointF64 start, PointF64 corner, PointF64 end)
    {
        // Radii that fill a side can miss each other by a rounding error. A tiny line, maybe backwards, would have joins as large as the stroke.
        var isRound = start != end;
        var last = CurrentPoint;
        if (!((start - last).Length <= (Math.Abs(start.X) + Math.Abs(start.Y)) * 1e-15))
        {
            LineTo(start);
        }
        else
        {
            start = last;
        }
        if (isRound)
        {
            Arc.GetCorner(start, corner, end, Add(PathVerb.Cubic, 6, 2));
        }
    }

    private void AddArc(in Arc arc, PointF64 end)
    {
        if (arc.CurveCount > 0)
        {
            arc.GetCurves(end, Add(PathVerb.Cubic, arc.CurveCount * 3, arc.CurveCount));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Continue()
    {
        if (!_isOpen)
        {
            StartAgain();
        }
    }

    // After a contour was closed, the next one starts where that one did.
    private void StartAgain()
    {
        if (_verbCount == 0)
        {
            throw new InvalidOperationException($"There is no contour to continue. Call {nameof(MoveTo)} first.");
        }
        MoveTo(_points[_start]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Span<PointF64> Add(PathVerb verb, int pointCount)
    {
        int verbIndex = _verbCount, pointIndex = _pointCount;
        if (verbIndex >= _verbs.Length || pointIndex + pointCount > _points.Length)
        {
            EnsureCapacity(1, pointCount);
        }
        _verbs[verbIndex] = verb;
        _verbCount = verbIndex + 1;
        _pointCount = pointIndex + pointCount;
        return _points.AsSpan(pointIndex, pointCount);
    }

    private Span<PointF64> Add(PathVerb verb, int pointCount, int verbCount)
    {
        EnsureCapacity(verbCount, pointCount);
        _verbs.AsSpan(_verbCount, verbCount).Fill(verb);
        _verbCount += verbCount;
        _pointCount += pointCount;
        return _points.AsSpan(_pointCount - pointCount, pointCount);
    }

    private void EnsureCapacity(int verbCount, int pointCount)
    {
        if (_verbs.Length - _verbCount < verbCount)
        {
            Array.Resize(ref _verbs, Grow(_verbs.Length, checked(_verbCount + verbCount)));
        }
        if (_points.Length - _pointCount < pointCount)
        {
            Array.Resize(ref _points, Grow(_points.Length, checked(_pointCount + pointCount)));
        }

        static int Grow(int length, int needed) => Math.Max(Math.Max(16, needed), (int)Math.Min(length * 2L, Array.MaxLength));
    }
}
