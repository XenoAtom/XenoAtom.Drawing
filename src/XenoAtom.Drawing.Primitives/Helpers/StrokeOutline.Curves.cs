// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

// Where the ribs of a curve are.
internal partial struct StrokeOutline
{
    // The most pieces that the density asks for.
    private const int MaxPiecesPerCurve = PathFlattener.MaxLinesPerCurve / 2;

    // A curve can have many times the pieces that it asks for, and these for its cusps. A few need them where a bend is about as tight as the
    // stroke. The rest is not checked any more, because rounding errors can make all checks fail, if the coordinates are much larger than the
    // curve.
    private const int SparePieceCount = 256;

    // A cubic curve turns by less than this. Rounding errors can turn it more often.
    private const double LargestTurn = 6 * Math.PI;

    // More ribs than the curve needs are better than many that fail the check.
    private const double Margin = 1.03;

    private const int MaxSampleCount = 32;

    private const double LastBefore1 = 1 - 1.0 / (1L << 53);

    // The largest value of t (1 - t) (2 - t) / 6: see CurveFlattener.
    private const double AcrossFactor = 0.0641500299099585;

    /// <summary>Adds a curve that starts where the last segment ended.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AddCurve(in StrokeCurve curve)
    {
        if (_lists.View.IsLimited)
        {
            AddCurveInView(curve);
        }
        else
        {
            AddPieces<SeenCurve>(curve, 0, 1, 1, 0);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddCurveInView(in StrokeCurve curve)
    {
        var viewStep = 1.0;
        var (hiddenEnd, seenEnd) = _lists.View.FindNext(curve, 0, ref viewStep);
        if (hiddenEnd <= 0 && seenEnd >= 1)
        {
            AddPieces<SeenCurve>(curve, 0, 1, 1, 0);
        }
        else if (hiddenEnd >= 1 && !_hasRib)
        {
            SkipCurve(curve, 1, GetTangentBefore(curve));
        }
        else
        {
            AddPieces<CutCurve>(curve, hiddenEnd, seenEnd, viewStep, 0);
        }
    }

    private readonly SizeF64 GetTangentBefore(in StrokeCurve curve) => _hasPiece ? _tangent : curve.StartTangent;

    // There are two versions of the loop over the pieces, because the questions about the view cost up to 6 % more instructions, and few curves need them.
    private interface ICurveKind
    {
        /// <summary>Gets whether the view hides a part of the curve.</summary>
        static abstract bool IsCut { get; }
    }

    private readonly struct SeenCurve : ICurveKind
    {
        public static bool IsCut => false;
    }

    private readonly struct CutCurve : ICurveKind
    {
        public static bool IsCut => true;
    }

    // From the start to hiddenEnd, nobody sees the curve. From there to seenEnd, somebody can. If hiddenPiece is not 0, it is the first piece that the
    // view hides, and only the last piece of the curve is added.
    [SkipLocalsInit]
    private void AddPieces<TKind>(in StrokeCurve curve, double hiddenEnd, double seenEnd, double viewStep, int hiddenPiece) where TKind : struct, ICurveKind
    {
        var tangentBefore = TKind.IsCut ? GetTangentBefore(curve) : default;
        var needsFirstPiece = TKind.IsCut && _hasRib;

        // Between two ribs, the curve bends only to one side.
        Span<double> stops = stackalloc double[3];
        var stopCount = GetInflections(curve, stops);
        stops[stopCount++] = 1;

        Span<float> densities = stackalloc float[MaxSampleCount];
        var sampleCount = 8;
        var sum = GetDensities(curve, densities[..sampleCount]);
        if (!(sum <= 8))
        {
            sampleCount = MaxSampleCount;
            sum = GetDensities(curve, densities);
        }
        var pieceCount = sum <= MaxPiecesPerCurve / Margin ? Math.Max(1, (int)Math.Ceiling(sum * Margin)) : MaxPiecesPerCurve;

        if (TKind.IsCut && hiddenEnd > 0 && IsBehindHidden && GetPieceIndex(densities[..sampleCount], pieceCount / sum, hiddenEnd) > 1)
        {
            // Nobody sees the first piece, and so not the join before it either.
            _hidden = HiddenSegment.None;
        }
        StartSegment(curve.StartTangent, false);

        var rib = new Rib { Point = curve.Start, Tangent = curve.StartTangent, Speed = curve.X1, Bend = curve.X2 * 2 };
        var third = curve.X3 * 6;
        var t0 = 0.0;
        var sparePieceCount = Math.Min(16 * pieceCount, 2 * MaxPiecesPerCurve) + SparePieceCount;
        _turnLeft = LargestTurn;
        int stop = 0, sample = 0;
        double before = 0, density = densities[0];
        for (var i = 1; i <= pieceCount; i++)
        {
            var isHidden = false;
            if (TKind.IsCut)
            {
                if (t0 >= seenEnd && seenEnd < 1)
                {
                    (hiddenEnd, seenEnd) = _lists.View.FindNext(curve, t0, ref viewStep);
                }
                isHidden = hiddenEnd > t0;
                if (isHidden && !needsFirstPiece)
                {
                    if (hiddenEnd >= 1)
                    {
                        SkipCurve(curve, i, tangentBefore);
                        return;
                    }

                    // To the last rib that is still hidden, or one before it.
                    i = Math.Max(i, Math.Max(hiddenPiece, GetPieceIndex(densities[..sampleCount], pieceCount / sum, hiddenEnd)) - 1);
                }
            }

            var target = 1.0;
            if (i < pieceCount)
            {
                var part = sum * i / pieceCount;
                while (before + density < part && sample < sampleCount - 1)
                {
                    before += density;
                    density = densities[++sample];
                }
                target = Math.Min(1, (sample + (part - before) / density) / sampleCount);
                if (!(target > t0))
                {
                    continue;
                }
            }

            isHidden = isHidden && target <= hiddenEnd;
            if (isHidden && !needsFirstPiece)
            {
                rib = GetRib(curve, target, out var isTurning);
                SkipTo(rib.Point, isTurning ? -rib.Tangent : rib.Tangent);
                if (IsDone)
                {
                    return;
                }
                rib.Tangent = _tangent;
                StartPart();
                t0 = target;
                while (stops[stop] <= t0)
                {
                    stop++;
                }
                continue;
            }

            while (t0 < target)
            {
                if (stops[stop] <= t0)
                {
                    stop++;
                }
                var t1 = Math.Min(target, stops[stop]);
                Rib next;
                bool isStop;
                while (true)
                {
                    next = GetRib(curve, t1, out isStop);
                    var step = t1 - t0;
                    if (sparePieceCount <= 0 || step < 1e-14 || IsNear(rib, next, third, step))
                    {
                        AddPiece(next.Point, next.Tangent, false);
                        break;
                    }
                    var middle = rib.Speed + rib.Bend * (step * 0.5);
                    if (step * step * double.MaxNative(middle.LengthSquared, double.MaxNative(rib.Speed.LengthSquared, next.Speed.LengthSquared)) <= _smallTolerance * _smallTolerance)
                    {
                        AddTurn(rib, middle, next);
                        break;
                    }
                    t1 = t0 + step * 0.5;
                }
                if (isStop)
                {
                    var back = next with { Tangent = -next.Tangent };
                    AddTurn(next, default, back);
                    next = back;
                }
                sparePieceCount--;
                t0 = t1;
                rib = next;
            }
            if (isHidden)
            {
                // The first piece was only there for the join before it. The part ends behind it, also if the next piece can be seen: the second
                // round of a closed contour has to end where the first one began.
                SkipTo(rib.Point, rib.Tangent);
                if (IsDone)
                {
                    return;
                }
                rib.Tangent = _tangent;
                StartPart();
            }
            needsFirstPiece = false;
        }
        _end = curve.End;
        if (TKind.IsCut && hiddenEnd >= 1)
        {
            // It has only one piece.
            SkipCurve(curve, pieceCount, tangentBefore);
        }
    }

    // The last piece that ends before a place, from the same densities as in AddPieces.
    private static int GetPieceIndex(ReadOnlySpan<float> densities, double piecesPerDensity, double t)
    {
        var place = t * densities.Length;
        var sample = Math.Min((int)place, densities.Length - 1);
        var part = densities[sample] * (place - sample);
        for (var i = 0; i < sample; i++)
        {
            part += densities[i];
        }
        return (int)(part * piecesPerDensity);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Rib GetRib(in StrokeCurve curve, double t, out bool isStop)
    {
        isStop = false;
        var bend = curve.GetBend(t);
        if (t >= 1)
        {
            return new Rib { Point = curve.End, Tangent = curve.EndTangent, Speed = curve.EndSpeed, Bend = bend };
        }

        var speed = curve.GetSpeed(t);
        var speed2 = speed.LengthSquared;
        isStop = StrokeCurve.IsStop(speed2, bend);
        var tangent = isStop || speed2 < 1e-300 ? curve.GetTangent(t, true) : speed * (1 / Math.Sqrt(speed2));
        return new Rib { Point = curve.GetPoint(t), Tangent = tangent, Speed = speed, Bend = bend };
    }

    // A place where the curve turns while it does not move: a cusp, or nearly one. The rib turns around its middle.
    private void AddTurn(in Rib from, SizeF64 middleSpeed, in Rib to)
    {
        // The derivative goes along a parabola with these three control points. If the origin is between it and the line from its start to its
        // end, the curve turns to the other side than the directions at both ends say, by more than half of a circle.
        var angle = Math.Atan2(SizeF64.Cross(from.Tangent, to.Tangent), SizeF64.Dot(from.Tangent, to.Tangent));
        double part0 = SizeF64.Cross(middleSpeed, to.Speed), part1 = SizeF64.Cross(to.Speed, from.Speed), part2 = SizeF64.Cross(from.Speed, middleSpeed);
        if (part0 * part1 > 0 && part1 * part2 > 0 && part1 * part1 < 4 * part0 * part2)
        {
            angle -= Math.CopySign(2 * Math.PI, angle);
        }

        _turnLeft -= Math.Abs(angle);
        var count = _turnLeft > 0 ? (int)Math.Ceiling(Math.Abs(angle) / Math.Acos(_arcCos)) : 1;
        for (var i = 1; i < count; i++)
        {
            var (sin, cos) = Math.SinCos(angle * i / count);
            var tangent = from.Tangent;
            AddPiece(_point, new SizeF64(tangent.Width * cos - tangent.Height * sin, tangent.Width * sin + tangent.Height * cos), false);
        }
        AddPiece(_point, to.Tangent, false);
    }

    // Proves that the piece between two ribs covers what the stroke covers there. All numbers are finite here and in the next method, so no
    // order of NaN is needed, which costs many instructions on x64.
    private readonly bool IsNear(in Rib from, in Rib to, SizeF64 third, double step)
    {
        // The curve goes forward: the three control points of its derivative say it. Then its pieces have the right direction.
        var chord = to.Point - from.Point;
        var middle = from.Speed + from.Bend * (step * 0.5);
        double forward0 = SizeF64.Dot(from.Speed, chord), forward1 = SizeF64.Dot(middle, chord), forward2 = SizeF64.Dot(to.Speed, chord);
        var length = chord.Length;
        var leastForward = LeastCos * length;
        if (!(forward0 >= 0 && forward1 >= 0 && forward2 >= 0 && SizeF64.Dot(from.Tangent, chord) > leastForward && SizeF64.Dot(to.Tangent, chord) > leastForward))
        {
            return false;
        }

        // The outer side. The way between the ends of both ribs is that of the curve and that of the turn.
        var turn = SizeF64.Cross(from.Tangent, to.Tangent);
        var side = turn > 0 ? 1 : -1;
        var turnWay = GetNormal(to.Tangent - from.Tangent) * side;
        var (isOuterNear, isInnerNear) = AreEdgesNear(from, to, chord, turnWay, step);
        if (!isOuterNear)
        {
            return false;
        }

        // The inner side. While the radius of the bend is larger than that of the stroke, its edge goes forward, like the outer one.
        double bend0 = side * SizeF64.Cross(from.Speed, from.Bend), bend2 = side * SizeF64.Cross(to.Speed, to.Bend);
        var bend1 = bend0 + side * step * 0.5 * SizeF64.Cross(from.Speed, third);
        var largestBend = double.MaxNative(bend0, double.MaxNative(bend1, bend2));
        var leastSpeed = double.MinNative(forward0, double.MinNative(forward1, forward2)) / length;
        var leastSpeed3 = leastSpeed * leastSpeed * leastSpeed;
        if (!isInnerNear || !(_radius * largestBend <= leastSpeed3))
        {
            // It can also go backward all the time.
            var leastBend = double.MaxNative(0, double.MinNative(bend0, double.MinNative(bend1, bend2)));
            var largestSpeed = Math.Sqrt(double.MaxNative(middle.LengthSquared, double.MaxNative(from.Speed.LengthSquared, to.Speed.LengthSquared)));
            var largestSpeed3 = largestSpeed * largestSpeed * largestSpeed;
            if (!(_radius * leastBend > largestSpeed3 && IsBackwardEdgeNear(from, to, -chord, turnWay, step)))
            {
                // The edge turns around, or it is so short that it has no direction. Then its length is a limit: that of the curve, times the
                // difference between 1 and the radius of the stroke divided by that of the bend.
                double least = 1 - _radius * largestBend / leastSpeed3, largest = 1 - _radius * leastBend / largestSpeed3;
                var way = step * largestSpeed;
                var edge = double.MinNative(way * double.MaxNative(Math.Abs(least), Math.Abs(largest)), way + GetTurnLengthBound(turnWay));
                if (!(edge <= 2 * _tolerance))
                {
                    return false;
                }
            }
        }

        // Where ribs cross, all ribs between them have to come near to the crossing.
        var distance0 = SizeF64.Dot(chord, to.Tangent);
        var reach = _radius * Math.Abs(turn);
        if (distance0 < reach || SizeF64.Dot(chord, from.Tangent) < reach)
        {
            var toCrossing = GetNormal(from.Tangent) * (-side * distance0 / reach);
            var second0 = GetCrossingBendBound(toCrossing, from.Speed, from.Bend, third, step);
            var second1 = GetCrossingBendBound(toCrossing - chord, to.Speed, to.Bend, third, -step);
            return step * step * 0.125 * double.MaxNative(second0, second1) <= _tolerance * leastSpeed;
        }
        return true;
    }

    // The longest way of the end of a rib that turns with a radius of 1, by the way between its first and last place. The turn goes one way,
    // and is at most half of a circle.
    internal static double GetTurnLengthBound(SizeF64 turnWay) => (Math.PI / 2) * turnWay.Length;

    // How far the ribs are from the crossing X depends on (X - p) · p', which is 0 at both ends. Its second derivative is a cubic curve, which
    // stays below the largest of its four control values. This gives the one at an end, and the one beside it.
    internal static double GetCrossingBendBound(SizeF64 offset, SizeF64 speed, SizeF64 bend, SizeF64 third, double step)
    {
        var second = SizeF64.Dot(offset, third) - 3 * SizeF64.Dot(speed, bend);
        var derivative = -4 * SizeF64.Dot(speed, third) - 3 * bend.LengthSquared;
        return double.MaxNative(Math.Abs(second), Math.Abs(second + step / 3 * derivative));
    }

    // Proves that both ends of the rib stay near to the line between their first and their last place, which is the chord plus the way of the
    // turn on the outer side, and minus that way on the inner side. An end moves with the curve, which is at most as far from its own line as
    // its bend says, and it turns, at most as far as the directions at both ends say. The rest is the angle between both lines.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly (bool IsOuterNear, bool IsInnerNear) AreEdgesNear(in Rib from, in Rib to, SizeF64 chord, SizeF64 turnWay, double step)
    {
        var edgeX = Vector128.Create(chord.Width) + Vector128.Create(turnWay.Width, -turnWay.Width);
        var edgeY = Vector128.Create(chord.Height) + Vector128.Create(turnWay.Height, -turnWay.Height);
        var length = Vector128.Sqrt(edgeX * edgeX + edgeY * edgeY);
        var direction = Vector128.MinNative(edgeX * from.Tangent.Width + edgeY * from.Tangent.Height, edgeX * to.Tangent.Width + edgeY * to.Tangent.Height);
        Vector128<double> across0 = edgeY * from.Bend.Width - edgeX * from.Bend.Height, across1 = edgeY * to.Bend.Width - edgeX * to.Bend.Height;
        var largest = Vector128.MaxNative(Vector128.Abs(across0), Vector128.Abs(across1));
        var across = AcrossFactor * largest + (0.125 - AcrossFactor) * Vector128.MaxNative(Vector128<double>.Zero, Vector128.Abs(across0 + across1) - largest);
        var lean = Vector128.Abs(edgeY * chord.Width - edgeX * chord.Height);
        var isNear = Vector128.GreaterThan(direction, Vector128<double>.Zero)
                     & Vector128.LessThanOrEqual(step * step * across + _radius * (length - direction) + lean, _tolerance * length);
        return (isNear.AsUInt64().ToScalar() != 0, isNear.AsUInt64().GetElement(1) != 0);
    }

    // The same for an edge that goes backward all the time. That is rare, so it stays a call.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private readonly bool IsBackwardEdgeNear(in Rib from, in Rib to, SizeF64 chord, SizeF64 turnWay, double step)
        => AreEdgesNear(from, to, chord, turnWay, step).IsOuterNear;

    // How many pieces a part of the curve needs: the integral of the root of |d1 × d2| / |d1| × (1 + radius / radius of the bend) / (8 × tolerance).
    // Samples in float are enough, because each piece is checked. Returns the sum.
    [SkipLocalsInit]
    private readonly double GetDensities(in StrokeCurve curve, Span<float> densities)
    {
        SizeF64 x1 = curve.X1, x2 = curve.X2, x3 = curve.X3;
        var scale = 1 / (8 * _tolerance);
        var stepSize = 1f / densities.Length;
        Vector128<float> x1x = Vector128.Create((float)(x1.Width * scale)), x1y = Vector128.Create((float)(x1.Height * scale));
        Vector128<float> x2x = Vector128.Create((float)(x2.Width * 2 * scale)), x2y = Vector128.Create((float)(x2.Height * 2 * scale));
        Vector128<float> x3x = Vector128.Create((float)(x3.Width * 3 * scale)), x3y = Vector128.Create((float)(x3.Height * 3 * scale));
        var radius = Vector128.Create((float)(_radius * scale));

        // Near a cusp, the samples say more than the half of a circle that it is at most.
        var largestTurn = Vector128.Create(MathF.PI * densities.Length);
        var t = Vector128.Create(0.5f, 1.5f, 2.5f, 3.5f) * stepSize;
        var next = Vector128.Create(4 * stepSize);
        var total = Vector128<float>.Zero;
        for (var i = 0; i < densities.Length; i += 4)
        {
            Vector128<float> x3t = x3x * t, y3t = x3y * t;
            Vector128<float> dx = x1x + (x2x + x3t) * t, dy = x1y + (x2y + y3t) * t;
            var bend = Vector128.Abs(dx * (x2y + y3t + y3t) - dy * (x2x + x3t + x3t));
            var speed2 = dx * dx + dy * dy + Vector128.Create(1e-30f);
            var turn = VectorHelper.Min(bend / speed2, largestTurn);
            var density = Vector128.Sqrt(turn * (Vector128.Sqrt(speed2) + radius * turn)) * stepSize;
            density.CopyTo(densities[i..]);
            total += density;
            t += next;
        }
        return Vector128.Sum(total);
    }

    // Where the curve starts to bend to the other side: the roots of d1 × d2, in order. At a cusp, both are the same.
    private static int GetInflections(in StrokeCurve curve, Span<double> result)
    {
        if (curve.IsOneBend)
        {
            return 0;
        }
        SizeF64 x1 = curve.X1, x2 = curve.X2, x3 = curve.X3;
        double a = SizeF64.Cross(x1, x2), b = 3 * SizeF64.Cross(x1, x3), c = 3 * SizeF64.Cross(x2, x3);
        var discriminant = b * b - 4 * a * c;
        double first, second;

        // One place, whose discriminant is a little below 0 by rounding. Two places stay two, however near they are: the curve can turn much
        // between them.
        if (discriminant <= 0 && -discriminant <= 1e-12 * b * b)
        {
            first = second = -0.5 * b / c;
        }
        else if (discriminant > 0)
        {
            var q = -0.5 * (b + Math.CopySign(Math.Sqrt(discriminant), b));
            (first, second) = (q / c, a / q);
            if (first > second)
            {
                (first, second) = (second, first);
            }
        }
        else
        {
            return 0;
        }

        // Also next to the ends of the curve, where a tiny piece can turn a wide rib.
        var count = 0;
        if (first > 0 && first < 1)
        {
            result[count++] = first;
        }
        if (second > first && second > 0 && second < 1)
        {
            result[count++] = second;
        }
        return count;
    }

    // A rib with its place on the curve, and the first and the second derivative there.
    private struct Rib
    {
        public PointF64 Point;
        public SizeF64 Tangent;
        public SizeF64 Speed;
        public SizeF64 Bend;
    }
}
