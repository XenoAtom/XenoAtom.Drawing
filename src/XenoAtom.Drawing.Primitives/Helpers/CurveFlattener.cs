// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>A cubic or quadratic curve as a polynomial, and the lines that replace it.</summary>
/// <remarks>
/// <para>
/// A part of a curve between the parameters a and b is replaced by the line between its ends. With h = b - a and the second derivative d2,
/// which is linear, the difference between both is exactly t (1 - t) h² ((2 - t) d2(a) + (1 + t) d2(b)) / 6, where t goes from 0 to 1. Its
/// largest value is known, so there are two ways to prove a tolerance:
/// </para>
/// <para>
/// 1. The whole difference is small enough. It is at most h² / 8 times the largest second derivative, so this gives a number of equal steps
/// that is always enough.
/// </para>
/// <para>
/// 2. Its part across the line is small enough, and along the line the curve never goes back. This needs fewer lines, because the part along
/// the line does no harm. The steps follow the density of the bend, and each line is checked. One that fails is divided.
/// </para>
/// <para>
/// All that a short curve needs is always inlined, because NativeAOT has no profile that tells it. With four calls for each curve, text took
/// twice as long. What only long curves or extreme sizes need stays a call.
/// </para>
/// </remarks>
internal readonly struct CurveFlattener
{
    /// <summary>The most lines that <see cref="Flatten"/> writes. A longer curve has to be divided before.</summary>
    public const int MaxLineCount = 128;

    // The largest value of t (1 - t) (2 - t) / 6, for a second derivative that ends at 0. If it stays the same, it is 1/8.
    private const double AcrossFactor = 0.0641500299099585;

    // A few more lines than the bend needs are better than many that fail the check.
    private const double Margin = 1.02;

    private readonly double _x0, _x1, _x2, _x3;
    private readonly double _y0, _y1, _y2, _y3;
    private readonly PointF64 _end;

    // The polynomial of a cubic curve. That of a quadratic one has no third power.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CurveFlattener(PointF64 p0, PointF64 p1, PointF64 p2, PointF64 p3)
    {
        SizeF64 bend0 = (p0 - p1) + (p2 - p1), bend1 = (p1 - p2) + (p3 - p2);
        (_x0, _y0) = p0;
        (_x1, _y1) = (p1 - p0) * 3;
        (_x2, _y2) = bend0 * 3;
        (_x3, _y3) = bend1 - bend0;
        _end = p3;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CurveFlattener(PointF64 p0, PointF64 p1, PointF64 p2)
    {
        (_x0, _y0) = p0;
        (_x1, _y1) = (p1 - p0) * 2;
        (_x2, _y2) = (p0 - p1) + (p2 - p1);
        _end = p2;
    }

    /// <summary>Gets how many equal steps are always enough, as a number with digits after the point.</summary>
    /// <returns>The number. It is 0 for a curve whose bend is too large to compute.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double GetStepCount(double tolerance)
    {
        // The second derivative at both ends.
        double ax = 2 * _x2, ay = 2 * _y2, bx = ax + 6 * _x3, by = ay + 6 * _y3;
        if (tolerance is < 1e-60 or > 1e60)
        {
            return GetStepCountOfExtremeSize(tolerance);
        }
        var bend = Math.Max(ax * ax + ay * ay, bx * bx + by * by);
        var steps = bend / (64 * tolerance * tolerance);
        return steps <= 1 ? 1 : steps <= double.MaxValue ? Math.Sqrt(Math.Sqrt(steps)) : 0;
    }

    // The square of such a length can be infinite, or 0.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private double GetStepCountOfExtremeSize(double tolerance)
    {
        double ax = 2 * _x2, ay = 2 * _y2, bx = ax + 6 * _x3, by = ay + 6 * _y3;
        var magnitude = Math.Max(double.Hypot(ax, ay), double.Hypot(bx, by));
        if (tolerance > 1e290 && !(double.IsFinite(magnitude) && double.IsFinite(_x1) && double.IsFinite(_y1)))
        {
            // Even the numbers of the curve are infinite. Its halves have smaller ones.
            return MaxLineCount + 1;
        }
        var ratio = magnitude / tolerance;
        return ratio <= 1e150 ? Math.Max(1, Math.Sqrt(ratio / 8)) : 0;
    }

    /// <summary>Writes the ends of the lines.</summary>
    /// <param name="stepCount">The number of equal steps that are enough, at most <see cref="MaxLineCount"/>.</param>
    /// <param name="tolerance">The largest distance between the curve and its lines.</param>
    /// <param name="result">Where to write the points. It needs space for <paramref name="stepCount"/>.</param>
    /// <returns>The number of points. The last one is the end of the curve.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Flatten(int stepCount, double tolerance, Span<PointF64> result)
    {
        // To look at the bend takes fourth powers of lengths. Where these have no place in a double, equal steps are proven too.
        var checkBend = tolerance is >= 1e-60 and <= 1e60;
        if (stepCount == 1 || (checkBend && IsLine(tolerance)))
        {
            result[0] = _end;
            return 1;
        }
        if (stepCount > 2 && checkBend)
        {
            var count = FlattenByBend(stepCount, tolerance, result);
            if (count > 0)
            {
                return count;
            }
        }

        result = result[..stepCount];
        var step = 1.0 / stepCount;
        for (var i = 0; i < result.Length - 1; i++)
        {
            result[i] = GetPoint((i + 1) * step);
        }
        result[^1] = _end;
        return stepCount;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsLine(double tolerance)
    {
        double ax = 2 * _x2, ay = 2 * _y2;
        return IsNear(0, 1, _end.X - _x0, _end.Y - _y0, ax, ay, ax + 6 * _x3, ay + 6 * _y3, tolerance * tolerance);
    }

    // Steps that follow the bend. Returns 0 if equal ones need no more lines.
    [SkipLocalsInit]
    private int FlattenByBend(int stepCount, double tolerance, Span<PointF64> result)
    {
        // The number of lines that a piece needs is the integral of the root of |d1 × d2| / |d1| / (8 × tolerance). Samples are enough, and
        // float too, because each line is checked. In units of 8 times the tolerance, a curve with so few steps is far from its limits.
        var sampleCount = stepCount <= 8 ? 4 : stepCount <= 16 ? 8 : stepCount <= 32 ? 16 : 32;
        Span<float> densities = stackalloc float[32];
        var scale = 1 / (8 * tolerance);
        var x1 = Vector128.Create((float)(_x1 * scale));
        var y1 = Vector128.Create((float)(_y1 * scale));
        var x2 = Vector128.Create((float)(_x2 * 2 * scale));
        var y2 = Vector128.Create((float)(_y2 * 2 * scale));
        var x3 = Vector128.Create((float)(_x3 * 3 * scale));
        var y3 = Vector128.Create((float)(_y3 * 3 * scale));
        var t = Vector128.Create(0.5f, 1.5f, 2.5f, 3.5f) / sampleCount;
        var next = Vector128.Create(4f / sampleCount);
        var total = Vector128<float>.Zero;
        for (var i = 0; i < sampleCount; i += 4)
        {
            Vector128<float> x3t = x3 * t, y3t = y3 * t;
            Vector128<float> dx = x1 + (x2 + x3t) * t, dy = y1 + (y2 + y3t) * t;
            var bend = Vector128.Abs(dx * (y2 + y3t + y3t) - dy * (x2 + x3t + x3t));
            var speed = Vector128.Sqrt(dx * dx + dy * dy + Vector128.Create(1e-30f));
            var density = Vector128.Sqrt(bend / speed);
            density.CopyTo(densities[i..]);
            total += density;
            t += next;
        }
        double sum = Vector128.Sum(total);
        var needed = sum / sampleCount * Margin;
        if (!(needed <= stepCount - 1))
        {
            return 0;
        }

        var lineCount = Math.Max(2, (int)Math.Ceiling(needed));
        var tolerance2 = tolerance * tolerance;
        var count = 0;
        var sample = 0;
        double before = 0, density0 = densities[0];

        // Locals, because the result could be the memory of the fields for all the JIT knows.
        var curve = this;
        double x6 = 6 * _x3, y6 = 6 * _y3, startX = 2 * _x2, startY = 2 * _y2, step1 = 1.0 / lineCount, sample1 = 1.0 / sampleCount;
        double t0 = 0, x0 = _x0, y0 = _y0, ax = startX, ay = startY;
        for (var i = 1; i <= lineCount; i++)
        {
            var target = 1.0;
            if (i < lineCount)
            {
                var part = sum * i * step1;
                while (before + density0 < part && sample < sampleCount - 1)
                {
                    before += density0;
                    density0 = densities[++sample];
                }
                target = double.MinNative(1, (sample + (part - before) / density0) * sample1);
                if (!(target > t0))
                {
                    continue;
                }
            }

            while (t0 < target)
            {
                // Half of a step that fails, until one is good. A quarter of an equal step always is.
                var t1 = target;
                PointF64 point;
                double bx, by;
                while (true)
                {
                    point = t1 == 1 ? curve._end : curve.GetPoint(t1);
                    bx = startX + x6 * t1;
                    by = startY + y6 * t1;
                    var step = t1 - t0;
                    if (curve.IsNear(t0, t1, point.X - x0, point.Y - y0, ax, ay, bx, by, tolerance2) || step * stepCount <= 0.25)
                    {
                        break;
                    }
                    t1 = t0 + step * 0.5;
                }

                // As many as equal steps need, or more: then those are better.
                if (count + 1 >= stepCount)
                {
                    return 0;
                }
                result[count++] = point;
                (t0, x0, y0, ax, ay) = (t1, point.X, point.Y, bx, by);
            }
        }
        return count;
    }

    // Proves that the line between two parameters is near enough. (x, y) is the way to its end, a and b are the second derivatives at both ends.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsNear(double t0, double t1, double x, double y, double ax, double ay, double bx, double by, double tolerance2)
    {
        // The difference across the line. Its largest value is exact if the bend is the same at both ends, or 0 at one of them.
        var step2 = (t1 - t0) * (t1 - t0);
        double acrossA = ax * y - ay * x, acrossB = bx * y - by * x;
        var largest = double.MaxNative(Math.Abs(acrossA), Math.Abs(acrossB));
        var across = step2 * (AcrossFactor * largest + (0.125 - AcrossFactor) * double.MaxNative(0, Math.Abs(acrossA + acrossB) - largest));

        // The speed along the line changes by at most half of the largest second derivative. If that is less than the speed, it stays positive.
        var along = step2 * 0.5 * double.MaxNative(Math.Abs(ax * x + ay * y), Math.Abs(bx * x + by * y));
        var length2 = x * x + y * y;
        if (across * across <= tolerance2 * length2 && (along < length2 || IsForward(t0, t1, x, y)))
        {
            return true;
        }

        // The whole difference.
        return step2 * step2 * Math.Max(ax * ax + ay * ay, bx * bx + by * by) <= 64 * tolerance2;
    }

    // Proves that a part of the curve never goes back along its line, also if its speed changes much. The three control points of its
    // derivative say it.
    private bool IsForward(double t0, double t1, double x, double y)
    {
        double x0 = _x1 + (2 * _x2 + 3 * _x3 * t0) * t0, y0 = _y1 + (2 * _y2 + 3 * _y3 * t0) * t0;
        double x2 = _x1 + (2 * _x2 + 3 * _x3 * t1) * t1, y2 = _y1 + (2 * _y2 + 3 * _y3 * t1) * t1;
        var half = (t1 - t0) * 0.5;
        double x1 = x0 + (2 * _x2 + 6 * _x3 * t0) * half, y1 = y0 + (2 * _y2 + 6 * _y3 * t0) * half;
        return x * x + y * y > 0 && x0 * x + y0 * y >= 0 && x1 * x + y1 * y >= 0 && x2 * x + y2 * y >= 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private PointF64 GetPoint(double t) => new(_x0 + (_x1 + (_x2 + _x3 * t) * t) * t, _y0 + (_y1 + (_y2 + _y3 * t) * t) * t);
}
