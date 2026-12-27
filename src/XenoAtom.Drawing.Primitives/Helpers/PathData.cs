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
