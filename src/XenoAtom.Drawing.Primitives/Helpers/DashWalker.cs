// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Cuts the contours of a path into dashes, and gives their outlines to a sink.</summary>
internal struct DashWalker
{
    // With more dashes and gaps than this, a contour is solid. Nobody sees them, and they would take forever. Wide round caps count for more.
    private const double MaxDashesPerContour = 1 << 18;
    private const double SmallCircleLineCount = 32;

    private readonly double[] _dashes;
    private readonly int _count;
    private readonly StrokeSpace _space;
    private readonly double _sum;
    private readonly double _offset;
    private readonly double _accuracy;
    private readonly double _shortest;

    // The dash or the gap where the walker is, and where it ends. An even index is a dash. All positions are lengths from the start of the
    // contour.
    private int _index;
    private double _end;
    private double _position;

    // Whether the outline has a dash that did not end.
    private bool _isDrawing;
    private SizeF64 _tangent;

    // The first dash of a closed contour is drawn last, because the last one can continue into it.
    private bool _isWaiting;
    private double _firstEnd;
    private bool _isLast;
    private bool _isDone;

    private DashWalker(double[] dashes, double sum, double offset, in StrokeSpace space)
    {
        _dashes = dashes;
        _count = dashes.Length + (dashes.Length & 1) * dashes.Length;
        _space = space;
        _sum = sum;
        _offset = offset;

        // A dash can end where the curve turns. A small error turns its cap, and the more so the wider it is.
        _accuracy = space.Tolerance / 256 * Math.Min(1, space.Tolerance / space.Radius);
        _shortest = space.Tolerance / 65536;
    }

    /// <summary>Creates a walker, if the stroke has dashes that make sense.</summary>
    public static bool TryCreate(in Stroke stroke, in StrokeSpace space, out DashWalker walker)
    {
        walker = default;
        if (stroke.DashArray is not { } dashes)
        {
            return false;
        }

        // A line that is shorter than the pattern can still have nearly all of it, for example many dots before one long gap.
        if (dashes.Length + (long)(dashes.Length & 1) * dashes.Length > MaxDashesPerContour)
        {
            return false;
        }
        var sum = 0.0;
        foreach (var dash in dashes)
        {
            if (!(dash >= 0))
            {
                return false;
            }
            sum += dash;
        }

        if ((dashes.Length & 1) != 0)
        {
            sum *= 2;
        }
        if (!(sum > 0 && sum <= double.MaxValue && double.IsFinite(stroke.DashOffset)))
        {
            return false;
        }

        var offset = Math.IEEERemainder(stroke.DashOffset, sum);
        walker = new DashWalker(dashes, sum, offset < 0 ? offset + sum : offset, space);
        return true;
    }

    /// <summary>Gives the outlines of all dashes of a contour to a sink.</summary>
    /// <param name="verbs">The verbs of the contour, with the move at its start.</param>
    /// <param name="points">The points of the contour.</param>
    /// <param name="outline">What makes the outlines.</param>
    /// <param name="sink">What takes the lines.</param>
    /// <returns><c>false</c> if the contour has to be solid. Then nothing is done.</returns>
    public bool TryAddContour<TSink>(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, ref StrokeOutline outline, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        // The way through the control points is not shorter than the curves.
        var isClosed = verbs[^1] == PathVerb.Close;
        var longest = isClosed ? LengthOf(points[0] - points[^1]) : 0;
        for (var i = 1; i < points.Length; i++)
        {
            longest += LengthOf(points[i] - points[i - 1]);
        }
        var cost = Math.Max(1, outline.CircleLineCount / SmallCircleLineCount);
        // The pattern at the end counts as a whole one.
        if (!(longest > 0 && Math.Ceiling(longest / _sum) * _count * cost <= MaxDashesPerContour))
        {
            return false;
        }

        // Where the offset is in the dashes. A dash without a length is there if it is exactly at the offset.
        _index = 0;
        var offset = _offset;
        while (offset > Length || (offset == Length && offset > 0))
        {
            offset -= Length;
            Advance();
        }
        _end = (Length - offset) * _space.Scale;
        _position = 0;
        _isDrawing = false;
        _isLast = false;
        _isWaiting = isClosed && IsDash;
        _firstEnd = -1;

        AddSegments(verbs, points, ref outline, ref sink);
        if (_isWaiting)
        {
            // The first dash is longer than the contour.
            return false;
        }
        if (_isDrawing && !(_firstEnd > 0))
        {
            EndDash(ref outline, ref sink);
        }
        if (_firstEnd >= 0)
        {
            // If the last dash reaches the end of the contour, this is still the same one.
            _index = 0;
            _end = _position + _firstEnd;
            _isLast = true;
            AddSegments(verbs, points, ref outline, ref sink);
            if (_isDrawing)
            {
                EndDash(ref outline, ref sink);
            }
        }
        return true;
    }

    // The units of the path can be so large or so small that a square has no place in a double.
    private static double LengthOf(SizeF64 way)
    {
        var length2 = way.LengthSquared;
        return length2 is > 1e-280 and < double.PositiveInfinity ? Math.Sqrt(length2) : double.Hypot(way.Width, way.Height);
    }

    private readonly bool IsDash => (_index & 1) == 0;

    // An odd number of lengths is used twice, so that a dash always has an even index.
    private readonly double Length => _dashes[_index < _dashes.Length ? _index : _index - _dashes.Length];

    private void Advance() => _index = _index + 1 < _count ? _index + 1 : 0;

    private void AddSegments<TSink>(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, ref StrokeOutline outline, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        _isDone = false;
        var segments = new StrokeSegments(verbs, points, _space.Before, outline.Shortest2);
        while (!_isDone && segments.MoveNext())
        {
            AddSegment(segments.Current, ref outline, ref sink);
        }
    }

    [SkipLocalsInit]
    private void AddSegment<TSink>(in StrokeSegment segment, ref StrokeOutline outline, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        Span<(double End, double Length)> parts = stackalloc (double, double)[StrokeCurve.MaxPartCount];
        PointF64 start = segment.Start, end = segment.End;
        var way = end - start;
        var length = LengthOf(way);
        if (segment.IsCurve)
        {
            var partCount = segment.Curve.Measure(_accuracy, parts);
            parts = parts[..partCount];
            length = 0;
            foreach (var part in parts)
            {
                length += part.Length;
            }
        }
        if (!(length > 0))
        {
            return;
        }

        // The place on the segment is a parameter from 0 to 1.
        var t0 = 0.0;
        var partIndex = 0;
        double partStart = 0, partPosition = 0;
        while (true)
        {
            if (IsDash && !_isDrawing && !_isWaiting)
            {
                outline.Begin(segment.IsCurve ? segment.Curve.GetPoint(t0) : start + way * t0);
                _tangent = segment.IsCurve ? segment.Curve.GetTangent(t0, false) : StrokeSpace.Normalize(way);
                _isDrawing = true;
            }

            // What ends next to the end of the segment ends there. Otherwise, a rounding error could turn the cap of a dash around a corner.
            var distance = _end - _position;
            var isInside = distance < length - _shortest;
            var t1 = 1.0;
            if (isInside)
            {
                if (segment.IsCurve)
                {
                    while (partIndex < parts.Length - 1 && distance > partPosition + parts[partIndex].Length)
                    {
                        partPosition += parts[partIndex].Length;
                        partStart = parts[partIndex++].End;
                    }
                    t1 = segment.Curve.GetParameter(partStart, parts[partIndex].End, parts[partIndex].Length, distance - partPosition, _accuracy);
                }
                else
                {
                    t1 = distance / length;
                }
                t1 = Math.Clamp(t1, t0, 1);
            }

            if (_isDrawing && t1 > t0)
            {
                if (segment.IsCurve)
                {
                    outline.AddCurve(segment.Curve.GetPart(t0, t1));
                }
                else
                {
                    outline.AddLine(t1 == 1 ? end : start + way * t1, t0 > 0 || t1 < 1);
                }
            }
            if (!isInside)
            {
                break;
            }

            t0 = t1;
            if (_isWaiting)
            {
                _isWaiting = false;
                _firstEnd = _end;
            }
            else if (_isDrawing)
            {
                EndDash(ref outline, ref sink);
                if (_isLast)
                {
                    _isDone = true;
                    return;
                }
            }
            Advance();
            _end += Length * _space.Scale;
        }
        _position += length;
    }

    private void EndDash<TSink>(ref StrokeOutline outline, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        outline.EndOpen(_tangent);
        outline.Write(_space, ref sink);
        _isDrawing = false;
    }
}
