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

    // What each power of the parameter is multiplied with, for x and y.
    private readonly Vector128<double> _power0;
    private readonly Vector128<double> _power1;
    private readonly Vector128<double> _power2;
    private readonly Vector128<double> _power3;
    private readonly PointF64 _end;

    // The polynomial of a cubic curve. That of a quadratic one has no third power.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CurveFlattener(PointF64 p0, PointF64 p1, PointF64 p2, PointF64 p3)
    {
        SizeF64 bend0 = (p0 - p1) + (p2 - p1), bend1 = (p1 - p2) + (p3 - p2);
        _power0 = p0.Vector;
        _power1 = ((p1 - p0) * 3).Vector;
        _power2 = (bend0 * 3).Vector;
        _power3 = (bend1 - bend0).Vector;
        _end = p3;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CurveFlattener(PointF64 p0, PointF64 p1, PointF64 p2)
    {
        _power0 = p0.Vector;
        _power1 = ((p1 - p0) * 2).Vector;
        _power2 = ((p0 - p1) + (p2 - p1)).Vector;
        _end = p2;
    }

    /// <summary>Gets how many equal steps are always enough, as a number with digits after the point.</summary>
    /// <returns>The number. It is 0 for a curve whose bend is too large to compute.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double GetStepCount(double tolerance)
    {
        // The second derivative at both ends.
        Vector128<double> a = _power2 * 2, b = a + _power3 * 6;
        if (tolerance is < 1e-60 or > 1e60)
        {
            return GetStepCountOfExtremeSize(tolerance);
        }
        var bends = VectorHelper.SumPairs(a * a, b * b);
        var steps = VectorHelper.Max(bends.ToScalar(), bends.GetElement(1)) / (64 * tolerance * tolerance);
        return steps <= 1 ? 1 : steps <= double.MaxValue ? Math.Sqrt(Math.Sqrt(steps)) : 0;
    }

    // The square of such a length can be infinite, or 0.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private double GetStepCountOfExtremeSize(double tolerance)
    {
        SizeF64 a = new(_power2 * 2), b = new(_power2 * 2 + _power3 * 6);
        var magnitude = Math.Max(double.Hypot(a.Width, a.Height), double.Hypot(b.Width, b.Height));
        if (tolerance > 1e290 && !(double.IsFinite(magnitude) && new SizeF64(_power1).IsFinite))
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
        var bend = _power2 * 2;
        return IsNear(0, 1, _end.Vector - _power0, bend, bend + _power3 * 6, tolerance * tolerance);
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
        var speeds = Vector128.Narrow(_power1 * scale, _power2 * 2 * scale);
        var last = VectorHelper.NarrowLower(_power3 * 3 * scale);
        Vector128<float> x1 = Vector128.Shuffle(speeds, Vector128.Create(0, 0, 0, 0)), y1 = Vector128.Shuffle(speeds, Vector128.Create(1, 1, 1, 1));
        Vector128<float> x2 = Vector128.Shuffle(speeds, Vector128.Create(2, 2, 2, 2)), y2 = Vector128.Shuffle(speeds, Vector128.Create(3, 3, 3, 3));
        Vector128<float> x3 = Vector128.Shuffle(last, Vector128.Create(0, 0, 0, 0)), y3 = Vector128.Shuffle(last, Vector128.Create(1, 1, 1, 1));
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
        Vector128<double> bendAtStart = curve._power2 * 2, bendGrowth = curve._power3 * 6, from = curve._power0, bend0 = bendAtStart;
        double t0 = 0, step1 = 1.0 / lineCount, sample1 = 1.0 / sampleCount;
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
                Vector128<double> bend1;
                while (true)
                {
                    point = t1 == 1 ? curve._end : curve.GetPoint(t1);
                    bend1 = bendAtStart + bendGrowth * t1;
                    var step = t1 - t0;
                    if (curve.IsNear(t0, t1, point.Vector - from, bend0, bend1, tolerance2) || step * stepCount <= 0.25)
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
                (t0, from, bend0) = (t1, point.Vector, bend1);
            }
        }
        return count;
    }

    // Proves that the line between two parameters is near enough. The vectors are the way to its end, and the second derivatives at both ends.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsNear(double t0, double t1, Vector128<double> way, Vector128<double> bend0, Vector128<double> bend1, double tolerance2)
    {
        // The difference across the line, for both ends. Its largest value is exact if the bend is the same at both ends, or 0 at one of them.
        var step2 = (t1 - t0) * (t1 - t0);
        var normal = VectorHelper.Swap(way);
        var across = VectorHelper.SubtractPairs(bend0 * normal, bend1 * normal);
        var largest = GetLargest(across);
        var difference = step2 * (AcrossFactor * largest + (0.125 - AcrossFactor) * double.MaxNative(0, Math.Abs(Vector128.Sum(across)) - largest));

        // The speed along the line changes by at most half of the largest second derivative. If that is less than the speed, it stays positive.
        var along = step2 * 0.5 * GetLargest(VectorHelper.SumPairs(bend0 * way, bend1 * way));
        var length2 = Vector128.Sum(way * way);
        if (difference * difference <= tolerance2 * length2 && (along < length2 || IsForward(t0, t1, way)))
        {
            return true;
        }

        // The whole difference.
        var bends = VectorHelper.SumPairs(bend0 * bend0, bend1 * bend1);
        return step2 * step2 * VectorHelper.Max(bends.ToScalar(), bends.GetElement(1)) <= 64 * tolerance2;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double GetLargest(Vector128<double> values)
        {
            values = Vector128.Abs(values);
            return double.MaxNative(values.ToScalar(), values.GetElement(1));
        }
    }

    // Proves that a part of the curve never goes back along its line, also if its speed changes much. The three control points of its
    // derivative say it.
    private bool IsForward(double t0, double t1, Vector128<double> way)
    {
        var speed0 = _power1 + (_power2 * 2 + _power3 * 3 * t0) * t0;
        var speed2 = _power1 + (_power2 * 2 + _power3 * 3 * t1) * t1;
        var speed1 = speed0 + (_power2 * 2 + _power3 * 6 * t0) * ((t1 - t0) * 0.5);
        return Vector128.Sum(way * way) > 0
               && Vector128.GreaterThanOrEqualAll(VectorHelper.SumPairs(speed0 * way, speed2 * way), Vector128<double>.Zero)
               && Vector128.Sum(speed1 * way) >= 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private PointF64 GetPoint(double t) => new(_power0 + (_power1 + (_power2 + _power3 * t) * t) * t);
}
