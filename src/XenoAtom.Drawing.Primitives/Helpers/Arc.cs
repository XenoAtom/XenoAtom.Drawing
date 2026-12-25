// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Helpers;

/// <summary>A part of an ellipse, as cubic curves of at most an eighth of a turn.</summary>
/// <remarks>
/// A curve for the angle a is farther from a circle by at most 2/27 sin⁶(a/4) / cos²(a/4) of the radius. That is 4.25E-6 for an eighth of a
/// turn, and 64 times more for a quarter.
/// </remarks>
internal readonly struct Arc
{
    /// <summary>The number of curves of a whole turn.</summary>
    public const int MaxCurveCount = 8;

    private const double MaxCurveAngle = 2 * Math.PI / MaxCurveCount;

    // The ends in the order in which the points are computed. A backward arc goes from the last one to the first one.
    private readonly PointF64 _first;
    private readonly PointF64 _last;
    private readonly bool _isBackward;

    // The point for an angle is the center + axisX * cos + axisY * sin. The center itself is never needed: it can be so far away that the
    // points would lose their precision.
    private readonly SizeF64 _axisX;
    private readonly SizeF64 _axisY;
    private readonly double _startAngle;
    private readonly double _sweepAngle;

    private Arc(PointF64 first, PointF64 last, SizeF64 axisX, SizeF64 axisY, double startAngle, double sweepAngle, bool isBackward)
    {
        _first = first;
        _last = last;
        _axisX = axisX;
        _axisY = axisY;
        _startAngle = startAngle;
        _sweepAngle = sweepAngle;
        _isBackward = isBackward;

        // Without the small factor, a rounding error could cut a quarter of a turn into three. NaN gives one curve, which has it too.
        CurveCount = sweepAngle == 0 ? 0 : Math.Clamp((int)Math.Ceiling(Math.Abs(sweepAngle) / MaxCurveAngle * (1 - 1e-9)), 1, MaxCurveCount);
    }

    public PointF64 Start => _isBackward ? _last : _first;

    public int CurveCount { get; }

    /// <summary>Creates an arc between two points, as SVG defines it.</summary>
    /// <returns><c>false</c> if the arc is a line, or nothing because its end is its start.</returns>
    public static bool TryCreate(PointF64 start, SizeF64 radius, double rotation, bool isLargeArc, bool isClockwise, PointF64 end, out Arc arc)
    {
        double radiusX = Math.Abs(radius.Width), radiusY = Math.Abs(radius.Height);
        if (radiusX == 0 || radiusY == 0 || start == end)
        {
            arc = default;
            return false;
        }

        // An arc and its reverse get the same points, to the last bit: both are computed from the smaller one of their ends.
        var isBackward = start.X != end.X ? start.X > end.X : start.Y > end.Y;
        if (isBackward)
        {
            (start, end) = (end, start);
            isClockwise = !isClockwise;
        }

        // Half of the way from the end to the start, seen by a circle with a radius of 1.
        var (sin, cos) = Matrix3x2F64.SinCos(rotation);
        var half = (start - end) * 0.5;
        var alongX = half.Width * cos + half.Height * sin;
        var alongY = half.Height * cos - half.Width * sin;
        var x = alongX / radiusX;
        var y = alongY / radiusY;
        var length = double.Hypot(x, y);
        if (double.IsInfinity(length))
        {
            // The ellipse is so small that the factor below would be infinite. It grows by a power of 2 before.
            var shiftX = alongX == 0 ? 0 : Math.ILogB(Math.Abs(alongX)) - Math.ILogB(radiusX);
            var shiftY = alongY == 0 ? 0 : Math.ILogB(Math.Abs(alongY)) - Math.ILogB(radiusY);
            var shift = Math.Max(shiftX, shiftY) - 2;
            radiusX = Math.ScaleB(radiusX, shift);
            radiusY = Math.ScaleB(radiusY, shift);
            x = alongX / radiusX;
            y = alongY / radiusY;
            length = double.Hypot(x, y);
        }
        if (length > 1)
        {
            // The ellipse is too small, so it grows until the two points are on opposite sides.
            radiusX *= length;
            radiusY *= length;
        }

        // The angle in the middle of the arc is at a right angle to the way between its ends.
        var sweepAngle = 2 * Math.Asin(Math.Min(length, 1));
        if (isLargeArc)
        {
            sweepAngle = 2 * Math.PI - sweepAngle;
        }
        else if (sweepAngle == 0)
        {
            // The ellipse is infinitely larger than the way.
            arc = default;
            return false;
        }
        var middle = Math.Atan2(x, -y);
        if (!isClockwise)
        {
            sweepAngle = -sweepAngle;
            middle = Math.Atan2(-x, y);
        }
        arc = new(start, end, new(radiusX * cos, radiusX * sin), new(-radiusY * sin, radiusY * cos), middle - sweepAngle * 0.5, sweepAngle, isBackward);
        return true;
    }

    /// <summary>Creates an arc around a point.</summary>
    public static Arc Create(PointF64 center, SizeF64 radius, double rotation, double startAngle, double sweepAngle)
    {
        double radiusX = Math.Abs(radius.Width), radiusY = Math.Abs(radius.Height);
        var (sin, cos) = Matrix3x2F64.SinCos(rotation);
        SizeF64 axisX = new(radiusX * cos, radiusX * sin), axisY = new(-radiusY * sin, radiusY * cos);
        var (startSin, startCos) = Matrix3x2F64.SinCos(startAngle);

        // A step would vanish in a huge angle. The direction counts, not the number of turns.
        if (Math.Abs(startAngle) > Math.Tau)
        {
            startAngle = Math.Atan2(startSin, startCos);
        }
        var start = center + axisX * startCos + axisY * startSin;
        var end = start;
        if (Math.Abs(sweepAngle) >= 2 * Math.PI)
        {
            sweepAngle = Math.CopySign(2 * Math.PI, sweepAngle);
        }
        else
        {
            var (endSin, endCos) = Matrix3x2F64.SinCos(startAngle + sweepAngle);
            end = center + axisX * endCos + axisY * endSin;
        }
        return new(start, end, axisX, axisY, startAngle, sweepAngle, isBackward: false);
    }

    /// <summary>Writes the curves.</summary>
    /// <param name="points">Three points for each curve: two control points and the end.</param>
    public void GetCurves(Span<PointF64> points)
    {
        var step = _sweepAngle / CurveCount;
        var length = 4.0 / 3 * Math.Tan(step / 4);
        var tangent = GetTangent(_startAngle) * length;
        points[0] = _first + tangent;
        for (var i = 1; i <= CurveCount; i++)
        {
            var point = _last;
            if (i < CurveCount)
            {
                // The way from the start to another point has the direction of the tangent in the middle between both.
                var angle = step * i;
                point = _first + GetTangent(_startAngle + angle * 0.5) * (2 * Math.Sin(angle * 0.5));
            }
            tangent = GetTangent(_startAngle + step * i) * length;
            points[i * 3 - 2] = point - tangent;
            points[i * 3 - 1] = point;
            if (i < CurveCount)
            {
                points[i * 3] = point + tangent;
            }
        }
        if (_isBackward)
        {
            points[^1] = _first;
            points[..^1].Reverse();
        }
    }

    /// <summary>Writes the two curves of a quarter of an ellipse that rounds a corner.</summary>
    /// <param name="start">The start of the quarter. The line from there to the corner is one half axis.</param>
    /// <param name="corner">The corner, which the ellipse does not reach.</param>
    /// <param name="end">The end of the quarter. The line from there to the corner is the other half axis.</param>
    /// <param name="points">Six points: two control points and the end for each curve.</param>
    public static void GetCorner(PointF64 start, PointF64 corner, PointF64 end, Span<PointF64> points)
    {
        // Everything is seen from the corner, so that the control points beside a vertical or a horizontal edge are exactly on it.
        const double length = 0.26521648983954400922; // 4/3 tan(π/16)
        const double middle = 0.70710678118654752440; // sin(π/4)
        SizeF64 toStart = start - corner, toEnd = end - corner;
        points[5] = end;
        points[0] = corner + toStart * (1 - length);
        points[1] = corner + (toStart * (1 - middle + middle * length) + toEnd * (1 - middle - middle * length));
        points[2] = corner + (toStart + toEnd) * (1 - middle);
        points[3] = corner + (toStart * (1 - middle - middle * length) + toEnd * (1 - middle + middle * length));
        points[4] = corner + toEnd * (1 - length);
    }

    // The change of the point with the angle.
    private SizeF64 GetTangent(double angle)
    {
        var (sin, cos) = Matrix3x2F64.SinCos(angle);
        return _axisY * cos - _axisX * sin;
    }
}
