// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Knows how long a path is, and finds what is at a distance from its start. It never changes, and all threads can use it.</summary>
/// <remarks>
/// <para>
/// The distance goes along all contours, one after the other. The way from the end of one to the start of the next does not count, and the
/// line that closes a contour does. Lengths are right up to about a billionth.
/// </para>
/// <para>
/// To make one takes a little longer than to find the lines of the path. Keep it to ask more than once. A path that is not finite has no length.
/// </para>
/// </remarks>
public sealed class PathMeasure
{
    // The difference between two estimates can be much smaller than the error near a slow end.
    private const double LengthAccuracy = 1e-11;
    private const double PointAccuracy = 1e-12;

    private readonly Piece[] _pieces;

    // A power of 2 that gives the path a size of about 1, so that no square is infinite or 0.
    private readonly double _scale = 1;

    /// <summary>Measures a path.</summary>
    /// <param name="path">The path.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public PathMeasure(GeometryPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        Path = path;
        _pieces = [];
        var points = path.Points;
        if (!path.IsFinite || path.IsEmpty)
        {
            return;
        }

        // The size of a step, not the distance between contours. A difference that overflows gets the smallest scale.
        double size = 0;
        var next = 0;
        foreach (var verb in path.Verbs)
        {
            var end = next + PathData.GetPointCount(verb);
            if (verb == PathVerb.Move)
            {
                next++;
            }
            for (; next < end; next++)
            {
                var step = points[next] - points[next - 1];
                size = Math.Max(size, Math.Max(Math.Abs(step.Width), Math.Abs(step.Height)));
            }
        }
        if (size == 0)
        {
            return;
        }
        _scale = Math.ScaleB(1, Math.Clamp(-Math.ILogB(size), -1022, 1022));

        var pieces = new List<Piece>(path.Verbs.Length);
        Span<(double End, double Length)> parts = stackalloc (double, double)[StrokeCurve.MaxPartCount];
        double total = 0;
        int index = 0, contour = 0;
        foreach (var verb in path.Verbs)
        {
            if (verb == PathVerb.Move)
            {
                contour = index++;
                continue;
            }

            var count = PathData.GetPointCount(verb);
            var piece = new Piece { From = index - 1, To = verb == PathVerb.Close ? contour : index + count - 1, Contour = contour, Verb = verb, End = 1 };
            if (TryGetCurve(piece, out var curve, out var way))
            {
                var length = (curve.X1.Length + curve.X2.Length + curve.X3.Length) * LengthAccuracy;
                foreach (var part in parts[..curve.Measure(length, parts)])
                {
                    total += part.Length;
                    pieces.Add(piece with { End = part.End, EndDistance = total });
                    piece.Start = part.End;
                }
            }
            else if (way != default)
            {
                total += StrokeRuler.LengthOf(way);
                pieces.Add(piece with { EndDistance = total });
            }
            index += count;

            // The contour can be closed without a last line.
            if (verb == PathVerb.Close && pieces.Count > 0 && pieces[^1].Contour == contour)
            {
                pieces[^1] = pieces[^1] with { ClosesContour = true };
            }
        }
        _pieces = [.. pieces];
        Length = total / _scale;
    }

    /// <summary>Gets the path.</summary>
    public GeometryPath Path { get; }

    /// <summary>Gets the length of all contours together. It is infinite if it is too large for a <see cref="double"/>.</summary>
    public double Length { get; }

    /// <summary>Finds the point at a distance from the start, and the direction of the path there.</summary>
    /// <param name="distance">The distance. The start counts for a negative one, and the end for one above <see cref="Length"/>.</param>
    /// <param name="point">Gets the point.</param>
    /// <param name="direction">Gets the direction in which the path goes on, with the length 1. At a corner, it is the one after it.</param>
    /// <returns><c>false</c> if the path has no length, or if the distance is <c>NaN</c>.</returns>
    public bool TryGetPoint(double distance, out PointF64 point, out SizeF64 direction)
    {
        if (_pieces.Length == 0 || double.IsNaN(distance))
        {
            point = default;
            direction = default;
            return false;
        }

        var index = FindPiece(distance *= _scale, false);
        ref readonly var piece = ref _pieces[index];
        var isCurve = TryGetCurve(piece, out var curve, out var way);
        var t = GetParameter(index, distance, isCurve, curve);
        point = GetPoint(piece, t);
        direction = isCurve ? curve.GetTangent(t, false) : StrokeSpace.Normalize(way);
        return true;
    }

    /// <summary>Makes a path of what is between two distances from the start, for example to draw a line little by little.</summary>
    /// <param name="start">The distance where the part starts. Below 0 is the same as 0.</param>
    /// <param name="end">The distance where the part ends. Above <see cref="Length"/> is the same as that.</param>
    /// <returns>
    /// The part. Curves stay curves, and a closed contour stays closed if all of it is in the part. It is empty if <paramref name="end"/> is
    /// not larger than <paramref name="start"/>.
    /// </returns>
    public GeometryPath GetPart(double start, double end)
    {
        if (_pieces.Length == 0 || !(start < end) || !(end > 0) || !(start < Length))
        {
            return GeometryPath.Empty;
        }
        if (start <= 0 && end >= Length)
        {
            return Path;
        }

        int first = FindPiece(start *= _scale, false), last = FindPiece(end *= _scale, true);
        double t0 = GetParameter(first, start), t1 = GetParameter(last, end);
        var builder = new PathBuilder();
        var isWhole = false;
        for (var i = first; i <= last; i++)
        {
            ref readonly var piece = ref _pieces[i];
            if (i > first)
            {
                t0 = piece.Start;
            }
            var isFirstOfContour = i == 0 || _pieces[i - 1].Contour != piece.Contour;
            if (i == first || isFirstOfContour)
            {
                isWhole = isFirstOfContour && t0 == 0;
                builder.MoveTo(GetPoint(piece, t0));
            }

            // All pieces of a curve make one curve again.
            while (i < last && _pieces[i + 1].From == piece.From)
            {
                i++;
            }
            var endOfPiece = i == last ? t1 : _pieces[i].End;
            isWhole &= endOfPiece == _pieces[i].End;
            AddPiece(builder, piece, t0, endOfPiece, isWhole && _pieces[i].ClosesContour);
        }
        return builder.Build();
    }

    // The piece at a distance. Where one ends and the next one starts, it is the next one, or the one before.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int FindPiece(double distance, bool isEnd)
    {
        int low = 0, high = _pieces.Length - 1;
        while (low < high)
        {
            var middle = (low + high) >>> 1;
            var end = _pieces[middle].EndDistance;
            if (isEnd ? end >= distance : end > distance)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }
        return low;
    }

    // The parameter of the line or the curve of a piece at a distance from the start of the path.
    private double GetParameter(int index, double distance)
        => GetParameter(index, distance, TryGetCurve(_pieces[index], out var curve, out _), curve);

    private double GetParameter(int index, double distance, bool isCurve, in StrokeCurve curve)
    {
        ref readonly var piece = ref _pieces[index];
        var startDistance = index == 0 ? 0 : _pieces[index - 1].EndDistance;
        // A short last step can end at the same distance at which it starts.
        if (distance >= piece.EndDistance)
        {
            return piece.End;
        }
        if (distance <= startDistance)
        {
            return piece.Start;
        }
        var length = piece.EndDistance - startDistance;
        if (isCurve)
        {
            return curve.GetParameter(piece.Start, piece.End, length, distance - startDistance, length * PointAccuracy);
        }

        // A curve with all controls at one end covers a line, but not at a constant speed. They can also be so near that the square of the
        // distance is 0.
        var part = (distance - startDistance) / length;
        if (piece.Verb is PathVerb.Line or PathVerb.Close)
        {
            return part;
        }
        var control = Path.Points[piece.From + 1];
        var atStart = StrokeRuler.LengthOf(control - Path.Points[piece.From]) < StrokeRuler.LengthOf(Path.Points[piece.To] - control);
        if (piece.Verb == PathVerb.Quadratic)
        {
            return atStart ? Math.Sqrt(part) : 1 - Math.Sqrt(1 - part);
        }
        return atStart ? Math.Cbrt(part) : 1 - Math.Cbrt(1 - part);
    }

    // Gets the curve of a piece, or the way from the start to the end if it is a line, or a curve that covers the same points as one. Both have
    // the scale of this measure.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryGetCurve(in Piece piece, out StrokeCurve curve, out SizeF64 way)
    {
        var points = Path.Points;
        var origin = points[piece.From];
        var start = origin * _scale;
        if (start.IsFinite)
        {
            origin = default;
        }
        else
        {
            // A small step can be very far from the origin.
            start = default;
        }
        var end = Scale(points[piece.To], origin);
        way = end - start;
        switch (piece.Verb)
        {
            case PathVerb.Quadratic:
                return StrokeCurve.TryCreate(start, Scale(points[piece.From + 1], origin), end, 0, out curve);

            case PathVerb.Cubic:
                return StrokeCurve.TryCreate(start, Scale(points[piece.From + 1], origin), Scale(points[piece.From + 2], origin), end, 0, out curve);

            default:
                curve = default;
                return false;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private PointF64 Scale(PointF64 point, PointF64 origin) => (PointF64)((point - origin) * _scale);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PointF64 Lerp(PointF64 from, PointF64 to, double t)
    {
        var point = PointF64.Lerp(from, to, t);
        return point.IsFinite ? point : from * (1 - t) + (SizeF64)(to * t);
    }

    // Computed from the points of the path, so that it is exact at both ends.
    private PointF64 GetPoint(in Piece piece, double t) => piece.Verb switch
    {
        PathVerb.Quadratic => GetQuadratic(Path.Points[piece.From..], t, t),
        PathVerb.Cubic => GetCubic(Path.Points[piece.From..], t, t, t),
        _ => Lerp(Path.Points[piece.From], Path.Points[piece.To], t),
    };

    private void AddPiece(PathBuilder builder, in Piece piece, double t0, double t1, bool closes)
    {
        var points = Path.Points[piece.From..];
        switch (piece.Verb)
        {
            case PathVerb.Quadratic:
                builder.QuadraticTo(GetQuadratic(points, t0, t1), GetQuadratic(points, t1, t1));
                break;

            case PathVerb.Cubic:
                builder.CubicTo(GetCubic(points, t0, t0, t1), GetCubic(points, t0, t1, t1), GetCubic(points, t1, t1, t1));
                break;

            default:
                // The line back to the start is what closing makes.
                if (!closes || piece.To != piece.Contour)
                {
                    builder.LineTo(GetPoint(piece, t1));
                }
                break;
        }
        if (closes)
        {
            builder.Close();
        }
    }

    // The control points of a part of a curve are what its construction gives with the start in some steps and the end in the others.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PointF64 GetQuadratic(ReadOnlySpan<PointF64> points, double a, double b)
        => Lerp(Lerp(points[0], points[1], a), Lerp(points[1], points[2], a), b);

    private static PointF64 GetCubic(ReadOnlySpan<PointF64> points, double a, double b, double c)
        => Lerp(GetQuadratic(points, a, b), GetQuadratic(points[1..], a, b), c);

    // A line, or a part of a curve.
    private struct Piece
    {
        // From the start of the path to the end of this piece.
        public double EndDistance;

        // The parameters of the curve.
        public double Start;
        public double End;

        // The indices of the points where the line or the curve starts and ends, and where its contour starts.
        public int From;
        public int To;
        public int Contour;

        // A line or a curve.
        public PathVerb Verb;

        // Whether it is the last piece of a contour that is closed.
        public bool ClosesContour;
    }
}
