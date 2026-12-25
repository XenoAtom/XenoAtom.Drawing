// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Reads the segments of one contour of a path, in the space of its stroke.</summary>
internal ref struct StrokeSegments
{
    private readonly ReadOnlySpan<PathVerb> _verbs;
    private readonly ReadOnlySpan<PointF64> _points;
    private readonly ref readonly Matrix3x2F64 _matrix;
    private readonly double _shortest2;
    private int _verbIndex;
    private int _pointIndex;

    /// <summary>The segment.</summary>
    public StrokeSegment Current;

    /// <param name="verbs">The verbs of the contour, with the move at its start. If it is closed, that is the last one.</param>
    /// <param name="points">The points of the contour.</param>
    /// <param name="matrix">What to do with the points.</param>
    /// <param name="shortest2">The square of a distance that counts as nothing.</param>
    public StrokeSegments(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, in Matrix3x2F64 matrix, double shortest2)
    {
        _verbs = verbs;
        _points = points;
        _matrix = ref matrix;
        _shortest2 = shortest2;
        _verbIndex = 1;
        _pointIndex = 1;
        Current = default;
        Current.Start = Current.End = matrix.Transform(points[0]);
    }

    /// <summary>Goes to the next segment. The end of a closed contour is a line too, back to its start.</summary>
    /// <returns><c>false</c> if there are no more.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)] // Long paths have mostly lines
    public bool MoveNext()
    {
        if (_verbIndex >= _verbs.Length)
        {
            return false;
        }

        Current.Start = Current.End;
        Current.IsCurve = false;
        var verb = _verbs[_verbIndex++];
        if (verb == PathVerb.Line)
        {
            Current.End = GetPoint(0);
            _pointIndex++;
        }
        else
        {
            SetCurveOrClose(verb);
        }
        return true;
    }

    private void SetCurveOrClose(PathVerb verb)
    {
        ref var current = ref Current;
        switch (verb)
        {
            case PathVerb.Quadratic:
                current.End = GetPoint(1);
                current.IsCurve = StrokeCurve.TryCreate(current.Start, GetPoint(0), current.End, _shortest2, out current.Curve);
                _pointIndex += 2;
                break;

            case PathVerb.Cubic:
                current.End = GetPoint(2);
                current.IsCurve = StrokeCurve.TryCreate(current.Start, GetPoint(0), GetPoint(1), current.End, _shortest2, out current.Curve);
                _pointIndex += 3;
                break;

            default: // Close
                current.End = _matrix.Transform(_points[0]);
                break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly PointF64 GetPoint(int offset) => _matrix.Transform(_points[_pointIndex + offset]);
}

/// <summary>A segment of a path, in the space of its stroke.</summary>
internal struct StrokeSegment
{
    public PointF64 Start;
    public PointF64 End;

    /// <summary>Whether the segment is a curve. A curve that covers the same points as a line is a line.</summary>
    public bool IsCurve;

    /// <summary>The curve, if <see cref="IsCurve"/>.</summary>
    public StrokeCurve Curve;

    /// <summary>Gets the point at a parameter from 0 to 1.</summary>
    public readonly PointF64 GetPoint(double t) => IsCurve ? Curve.GetPoint(t) : Start + (End - Start) * t;

    /// <summary>Gets the direction in which the segment goes on from a parameter.</summary>
    public readonly SizeF64 GetTangent(double t) => IsCurve ? Curve.GetTangent(t, false) : StrokeSpace.Normalize(End - Start);
}
