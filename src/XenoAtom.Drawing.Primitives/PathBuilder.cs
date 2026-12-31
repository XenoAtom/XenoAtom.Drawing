// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;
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
    private UnsafeList<PathVerb> _verbs = new();
    private UnsafeList<PointF64> _points = new();

    // The index of the first point of the last contour, and whether that contour can go on.
    private int _start;
    private bool _isOpen;

    /// <summary>Gets whether there is no contour yet.</summary>
    public bool IsEmpty => _verbs.Count == 0;

    /// <summary>Gets the point where the next line or curve starts, or the origin if there is no contour yet.</summary>
    public PointF64 CurrentPoint => _points.Count == 0 ? default : _points[_isOpen ? _points.Count - 1 : _start];

    // Without a move at the end, which draws nothing.
    internal ReadOnlySpan<PathVerb> Verbs => EndsWithMove ? _verbs.AsSpan()[..^1] : _verbs.AsSpan();

    internal ReadOnlySpan<PointF64> Points => EndsWithMove ? _points.AsSpan()[..^1] : _points.AsSpan();

    // Whether the last contour has nothing but its start.
    private bool EndsWithMove => _verbs.Count > 0 && _verbs.Peek() == PathVerb.Move;

    /// <summary>Removes everything, and keeps the memory for the next path.</summary>
    public PathBuilder Clear()
    {
        _verbs.Clear();
        _points.Clear();
        _start = 0;
        _isOpen = false;
        return this;
    }

    /// <summary>Makes a path of everything so far. The builder does not change.</summary>
    /// <returns>The path. A contour at the end that has nothing but its start is left out.</returns>
    public GeometryPath Build()
    {
        ReadOnlySpan<PathVerb> verbs = Verbs;
        ReadOnlySpan<PointF64> points = Points;
        return verbs.IsEmpty ? GeometryPath.Empty : new(verbs.ToArray(), points.ToArray());
    }

    /// <summary>Starts a contour. The one before stays open, except if it was closed.</summary>
    /// <param name="point">Its first point.</param>
    public PathBuilder MoveTo(PointF64 point)
    {
        if (EndsWithMove)
        {
            // Nothing came after the last one.
            _points.Peek() = point;
            return this;
        }
        _start = _points.Count;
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
    /// <param name="arcSize">Whether to take the shorter or the longer way around the ellipse.</param>
    /// <param name="direction">The way around the ellipse.</param>
    /// <param name="end">The end of the arc. If it is the last point, nothing is added.</param>
    /// <remarks>
    /// The arc becomes cubic curves of at most an eighth of a turn. They are nowhere farther from the ellipse than 4.3 millionths of its
    /// radius: 0.004 pixels for a radius of 1000 pixels. The arc back from the end to the start has the same curves.
    /// </remarks>
    /// <exception cref="InvalidOperationException">There is no contour. Start one with <see cref="MoveTo"/>.</exception>
    public PathBuilder ArcTo(SizeF64 radius, double rotation, ArcSize arcSize, SweepDirection direction, PointF64 end)
    {
        Continue();
        if (Arc.TryCreate(CurrentPoint, radius, rotation, arcSize == ArcSize.Large, direction == SweepDirection.Clockwise, end, out var arc))
        {
            AddArc(arc);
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
        var arc = Arc.Create(center, radius, rotation, startAngle, sweepAngle);
        if (!_isOpen)
        {
            MoveTo(arc.Start);
        }
        else if (CurrentPoint != arc.Start)
        {
            LineTo(arc.Start);
        }
        AddArc(arc);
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

    /// <summary>Adds an ellipse as a closed contour, clockwise from its right end, as in SVG. Dashes start there.</summary>
    /// <param name="bounds">The rectangle around it. A square gives a circle.</param>
    /// <remarks>It becomes eight cubic curves, as precise as those of <see cref="ArcTo"/>.</remarks>
    public PathBuilder AddEllipse(RectF64 bounds)
    {
        var center = bounds.Center;
        PointF64 top = new(center.X, bounds.Top), right = new(bounds.Right, center.Y), bottom = new(center.X, bounds.Bottom), left = new(bounds.Left, center.Y);
        MoveTo(right);
        AddCorner(right, bounds.BottomRight, bottom);
        AddCorner(bottom, bounds.BottomLeft, left);
        AddCorner(left, bounds.TopLeft, top);
        AddCorner(top, bounds.TopRight, right);
        return Close();
    }

    /// <summary>Adds all contours of another path. They stay apart from the ones that are here.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public PathBuilder AddPath(GeometryPath path) => AddPath(path, Matrix3x2F64.Identity);

    /// <summary>Adds all contours of another path after a transform. They stay apart from the ones that are here.</summary>
    /// <param name="path">The other path.</param>
    /// <param name="transform">What to do with its points.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public PathBuilder AddPath(GeometryPath path, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(path);
        return AddPath(path.Verbs, path.Points, transform);
    }

    internal PathBuilder AddPath(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, in Matrix3x2F64 transform)
    {
        if (verbs.IsEmpty)
        {
            return this;
        }

        if (EndsWithMove)
        {
            _verbs.RemoveLast();
            _points.RemoveLast();
        }
        _start = _points.Count + PathData.GetLastContourStart(verbs, points.Length);
        _isOpen = verbs[^1] != PathVerb.Close;
        transform.Transform(points, AddBatch(ref _points, points.Length));
        verbs.CopyTo(AddBatch(ref _verbs, verbs.Length));
        return this;
    }

    /// <summary>Adds the outlines of glyphs at their places, such as for a clip by a text. Fill them with <see cref="FillRule.NonZero"/>.</summary>
    /// <remarks>
    /// The letters go clockwise like <see cref="AddRect"/>, whatever the font has, and their holes the other way. So a rectangle over them, such as a line
    /// through the text, makes no hole.
    /// </remarks>
    /// <param name="glyphs">The glyphs. One without an outline, such as a space or a bitmap, adds nothing, and no glyph does if the size is 0.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="glyphs"/> is null.</exception>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)] // So AddGlyphs(new(...)) picks GlyphRun
    public PathBuilder AddGlyphs(GlyphRun glyphs)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        return AddGlyphs(new GlyphSpan(glyphs));
    }

    /// <summary>Adds the outlines of glyphs from caller memory at their places, such as for a clip by a text. Fill them with <see cref="FillRule.NonZero"/>.</summary>
    /// <remarks>
    /// The letters go clockwise like <see cref="AddRect"/>, whatever the font has, and their holes the other way. So a rectangle over them, such as a line
    /// through the text, makes no hole.
    /// </remarks>
    /// <param name="glyphs">The glyphs. The default value, a glyph without an outline, or a size of 0 adds nothing.</param>
    /// <returns>This builder.</returns>
    public PathBuilder AddGlyphs(GlyphSpan glyphs)
    {
        if (glyphs.Source is null || glyphs.Size == 0)
        {
            return this; // A stroke with round caps would draw a dot for a contour that is one point
        }
        var numbers = glyphs.Glyphs;
        for (var i = 0; i < numbers.Length; i++)
        {
            // The first point of the glyph takes the place of a move at the end.
            var replaced = EndsWithMove ? 1 : 0;
            var (verbCount, first) = (_verbs.Count, _points.Count - replaced);
            var transform = glyphs.GetGlyphTransform(i);
            if (transform.IsFinite && glyphs.Source.TryGetOutline(numbers[i], this) && _verbs.Count > verbCount)
            {
                var points = _points.AsSpan()[first..];
                transform.Transform(points, points);
                MakeClockwise(verbCount - replaced, first);
            }
        }
        return this;
    }

    // The contours of a TrueType font go the other way than those of a CFF font. A glyph is turned around as a whole, so its holes stay.
    private void MakeClockwise(int firstVerb, int firstPoint)
    {
        var verbs = _verbs.AsSpan()[firstVerb..];
        var points = _points.AsSpan()[firstPoint..];
        if (verbs.IsEmpty || verbs[0] != PathVerb.Move)
        {
            return; // A source that went on with the contour that was here does not follow the rules.
        }
        var area = 0.0;
        for (int i = 0, start = 0, end; i < verbs.Length; start = end)
        {
            i = FindContourEnd(verbs, i, start, out end);
            var last = points[end - 1];
            foreach (var point in points[start..end])
            {
                area += (last.X - points[start].X) * (point.Y - points[start].Y) - (point.X - points[start].X) * (last.Y - points[start].Y);
                last = point;
            }
        }
        if (!(area < 0))
        {
            return;
        }
        for (int i = 0, start = 0, end; i < verbs.Length; start = end)
        {
            var move = i;
            i = FindContourEnd(verbs, i, start, out end);
            points[start..end].Reverse();
            verbs[(move + 1)..(verbs[i - 1] == PathVerb.Close ? i - 1 : i)].Reverse();
        }

        static int FindContourEnd(ReadOnlySpan<PathVerb> verbs, int move, int start, out int end)
        {
            var next = move + 1;
            end = start + 1;
            while (next < verbs.Length && verbs[next] != PathVerb.Move)
            {
                end += PathData.GetPointCount(verbs[next++]);
            }
            return next;
        }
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

    private void AddArc(in Arc arc)
    {
        if (arc.CurveCount > 0)
        {
            arc.GetCurves(Add(PathVerb.Cubic, arc.CurveCount * 3, arc.CurveCount));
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
        if (_verbs.Count == 0)
        {
            throw new InvalidOperationException($"There is no contour to continue. Call {nameof(MoveTo)} first.");
        }
        MoveTo(_points[_start]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Span<PointF64> Add(PathVerb verb, int pointCount)
    {
        var points = AddBatch(ref _points, pointCount);
        _verbs.Add(verb);
        return points;
    }

    private Span<PointF64> Add(PathVerb verb, int pointCount, int verbCount)
    {
        var points = AddBatch(ref _points, pointCount);
        AddBatch(ref _verbs, verbCount).Fill(verb);
        return points;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Span<T> AddBatch<T>(ref UnsafeList<T> list, int count) => MemoryMarshal.CreateSpan(ref list.UnsafeGetBatch(count, 0), count);
}
