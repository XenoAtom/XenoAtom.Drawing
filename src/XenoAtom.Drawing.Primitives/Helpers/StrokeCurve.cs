// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>A curve for a stroke: start + x1 t + x2 t² + x3 t³, with its directions at both ends, and how long its parts are.</summary>
/// <remarks>
/// There is no formula for the length of a cubic curve. The speed at 8 places gives a very good value for a part that has nothing special, and
/// a bad one near a cusp. So parts are divided until both halves together give the same as the whole.
/// </remarks>
internal readonly struct StrokeCurve
{
    /// <summary>The most parts that <see cref="Measure"/> makes.</summary>
    public const int MaxPartCount = 64;

    private const int MaxDepth = 24;

    public readonly PointF64 Start;
    public readonly PointF64 End;
    public readonly SizeF64 StartTangent;
    public readonly SizeF64 EndTangent;
    public readonly SizeF64 X1;
    public readonly SizeF64 X2;
    public readonly SizeF64 X3;

    /// <summary>
    /// The first derivative at the end. The one that <see cref="GetSpeed"/> computes has a rounding error, which would be a direction where
    /// this is 0.
    /// </summary>
    public readonly SizeF64 EndSpeed;

    /// <summary>
    /// Whether it is certain that the curve bends to one side only. A cubic curve does so if a control point is at its end: its derivative is
    /// (1 - t) or t times a line then.
    /// </summary>
    public readonly bool IsOneBend;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private StrokeCurve(PointF64 start, SizeF64 x1, SizeF64 x2, SizeF64 x3, PointF64 end, SizeF64 endSpeed, SizeF64 startDirection, SizeF64 endDirection, bool isOneBend)
    {
        Start = start;
        End = end;
        StartTangent = StrokeSpace.Normalize(startDirection);
        EndTangent = StrokeSpace.Normalize(endDirection);
        X1 = x1;
        X2 = x2;
        X3 = x3;
        EndSpeed = endSpeed;
        IsOneBend = isOneBend;
    }

    /// <summary>Creates a quadratic curve. Returns <c>false</c> if it covers the same points as the line between its ends.</summary>
    /// <param name="p0">The start.</param>
    /// <param name="p1">The control point.</param>
    /// <param name="p2">The end.</param>
    /// <param name="shortest2">The square of a distance that counts as nothing.</param>
    /// <param name="curve">The curve.</param>
    public static bool TryCreate(PointF64 p0, PointF64 p1, PointF64 p2, double shortest2, out StrokeCurve curve)
    {
        SizeF64 start = p1 - p0, end = p2 - p1;
        if (start.LengthSquared <= shortest2 || end.LengthSquared <= shortest2)
        {
            curve = default;
            return false;
        }
        curve = new StrokeCurve(p0, start * 2, end - start, default, p2, end * 2, start, end, true);
        return true;
    }

    /// <summary>Creates a cubic curve. Returns <c>false</c> if it covers the same points as the line between its ends.</summary>
    /// <param name="p0">The start.</param>
    /// <param name="p1">The first control point.</param>
    /// <param name="p2">The second control point.</param>
    /// <param name="p3">The end.</param>
    /// <param name="shortest2">The square of a distance that counts as nothing.</param>
    /// <param name="curve">The curve.</param>
    public static bool TryCreate(PointF64 p0, PointF64 p1, PointF64 p2, PointF64 p3, double shortest2, out StrokeCurve curve)
    {
        // A control point at an end gives no direction, but the other one does.
        curve = default;
        SizeF64 start = p1 - p0, end = p3 - p2;
        var isOneBend = false;
        if (start.LengthSquared <= shortest2)
        {
            isOneBend = true;
            p1 = p0;
            start = p2 - p0;
            if (start.LengthSquared <= shortest2)
            {
                return false;
            }
        }
        if (end.LengthSquared <= shortest2)
        {
            isOneBend = true;
            p2 = p3;
            end = p3 - p1;
            if (end.LengthSquared <= shortest2)
            {
                return false;
            }
        }
        SizeF64 bend0 = (p0 - p1) + (p2 - p1), bend1 = (p1 - p2) + (p3 - p2);
        curve = new StrokeCurve(p0, (p1 - p0) * 3, bend0 * 3, bend1 - bend0, p3, (p3 - p2) * 3, start, end, isOneBend);
        return true;
    }

    /// <summary>Gets the part between two parameters.</summary>
    public StrokeCurve GetPart(double start, double end)
    {
        var step = end - start;
        SizeF64 startSpeed = GetSpeed(start), startBend = GetBend(start), endSpeed = end == 1 ? EndSpeed : GetSpeed(end);
        return new StrokeCurve(start == 0 ? Start : GetPoint(start), startSpeed * step, startBend * (0.5 * step * step), X3 * (step * step * step),
            end == 1 ? End : GetPoint(end), endSpeed * step,
            start == 0 ? StartTangent : GetTangent(startSpeed, startBend, false), end == 1 ? EndTangent : GetTangent(endSpeed, GetBend(end), true), IsOneBend);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PointF64 GetPoint(double t) => Start + (X1 + (X2 + X3 * t) * t) * t;

    /// <summary>Gets the first derivative.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SizeF64 GetSpeed(double t) => X1 + (X2 * 2 + X3 * (3 * t)) * t;

    /// <summary>Gets the second derivative.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SizeF64 GetBend(double t) => X2 * 2 + X3 * (6 * t);

    /// <summary>Gets the direction. Where the curve stops and goes back, there are two.</summary>
    /// <param name="t">The parameter.</param>
    /// <param name="isArriving">Whether to get the direction before the point, and not the one after it.</param>
    public SizeF64 GetTangent(double t, bool isArriving)
    {
        if (t <= 0)
        {
            return StartTangent;
        }
        if (t >= 1)
        {
            return EndTangent;
        }
        return GetTangent(GetSpeed(t), GetBend(t), isArriving);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private SizeF64 GetTangent(SizeF64 speed, SizeF64 bend, bool isArriving)
    {
        var direction = IsStop(speed.LengthSquared, bend) ? (isArriving ? -bend : bend) : speed == default ? X3 : speed;
        return StrokeSpace.Normalize(direction);
    }

    /// <summary>Returns whether the curve stops at a point and goes back: a cusp, except for rounding errors.</summary>
    /// <param name="speed2">The square of the first derivative.</param>
    /// <param name="bend">The second derivative.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsStop(double speed2, SizeF64 bend) => speed2 < 1e-28 * bend.LengthSquared;

    /// <summary>Divides the curve into parts whose length is known.</summary>
    /// <param name="accuracy">How wrong the length of a part can be.</param>
    /// <param name="parts">Gets the parts in their order, at most <see cref="MaxPartCount"/>: where each one ends, and its length.</param>
    /// <returns>The number of parts.</returns>
    public int Measure(double accuracy, Span<(double End, double Length)> parts)
    {
        Span<(double End, double Length)> waiting = stackalloc (double, double)[MaxDepth];
        var count = 0;
        var waitingCount = 0;
        double start = 0, end = 1, length = GetLength(0, 1);
        while (true)
        {
            var middle = (start + end) * 0.5;
            double first = GetLength(start, middle), second = GetLength(middle, end);
            if (waitingCount < MaxDepth && count + 2 * waitingCount + 4 <= MaxPartCount
                && (Math.Abs(first + second - length) > accuracy || (length > accuracy && CanTurnBack(start, end))))
            {
                waiting[waitingCount++] = (end, second);
                (end, length) = (middle, first);
                continue;
            }

            parts[count++] = (middle, first);
            parts[count++] = (end, second);
            if (waitingCount == 0)
            {
                return count;
            }
            start = end;
            (end, length) = waiting[--waitingCount];
        }
    }

    // Both sets of samples can miss a short way back. The derivative stays between its three control vectors.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool CanTurnBack(double start, double end)
    {
        var first = GetSpeed(start);
        var middle = first + GetBend(start) * ((end - start) * 0.5);
        var last = end == 1 ? EndSpeed : GetSpeed(end);
        return SizeF64.Dot(first, last) < 0 || SizeF64.Dot(first, middle) < 0 || SizeF64.Dot(middle, last) < 0;
    }

    /// <summary>Finds the parameter at a distance from the start of a part.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double GetParameter(double start, double end, double length, double distance, double accuracy)
    {
        // Newton, inside of limits that come nearer with each step.
        double least = start, largest = end;
        var t = start + (end - start) * (distance / length);
        for (var i = 0; i < 32; i++)
        {
            var error = GetLength(start, t) - distance;
            if (!(Math.Abs(error) > accuracy))
            {
                break;
            }
            if (error > 0)
            {
                largest = t;
            }
            else
            {
                least = t;
            }
            t -= error / GetSpeed(t).Length;
            if (!(t > least && t < largest))
            {
                t = (least + largest) * 0.5;
            }
        }
        return t;
    }

    /// <summary>Gets the length between two parameters that are in the same part.</summary>
    // Gauss-Legendre with 8 places, which come in pairs around the middle.
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double GetLength(double start, double end)
    {
        var half = (end - start) * 0.5;
        if (Vector256.IsHardwareAccelerated)
        {
            // The same sums in the same order as below.
            var middles = Vector256.Create((start + end) * 0.5);
            var ways = Vector256.Create(0.1834346424956498, 0.5255324099163290, 0.7966664774136267, 0.9602898564975363) * half;
            var sums = (GetSpeeds(middles - ways) + GetSpeeds(middles + ways))
                       * Vector256.Create(0.3626837833783620, 0.3137066458778873, 0.2223810344533745, 0.1012285362903763);
            return Vector128.Sum(sums.GetLower() + sums.GetUpper()) * half;
        }

        var middle = Vector128.Create((start + end) * 0.5);
        var way0 = Vector128.Create(0.1834346424956498, 0.5255324099163290) * half;
        var way1 = Vector128.Create(0.7966664774136267, 0.9602898564975363) * half;
        var sum = (GetSpeeds(middle - way0) + GetSpeeds(middle + way0)) * Vector128.Create(0.3626837833783620, 0.3137066458778873)
                  + (GetSpeeds(middle - way1) + GetSpeeds(middle + way1)) * Vector128.Create(0.2223810344533745, 0.1012285362903763);
        return Vector128.Sum(sum) * half;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector128<double> GetSpeeds(Vector128<double> t)
    {
        Vector128<double> x1 = X1.Vector, x2 = X2.Vector * 2, x3 = X3.Vector * 3;
        var x = VectorHelper.RepeatFirst(x1) + (VectorHelper.RepeatFirst(x2) + VectorHelper.RepeatFirst(x3) * t) * t;
        var y = VectorHelper.RepeatSecond(x1) + (VectorHelper.RepeatSecond(x2) + VectorHelper.RepeatSecond(x3) * t) * t;
        return Vector128.Sqrt(x * x + y * y);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector256<double> GetSpeeds(Vector256<double> t)
    {
        var x = Vector256.Create(X1.Width) + (Vector256.Create(X2.Width * 2) + Vector256.Create(X3.Width * 3) * t) * t;
        var y = Vector256.Create(X1.Height) + (Vector256.Create(X2.Height * 2) + Vector256.Create(X3.Height * 3) * t) * t;
        return Vector256.Sqrt(x * x + y * y);
    }
}
