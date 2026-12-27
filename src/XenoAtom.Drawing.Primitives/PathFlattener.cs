// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Replaces the curves of a path by lines.</summary>
/// <remarks>
/// <para>
/// The tolerance is a promise: the lines follow the curve in its order, no point of a curve is farther from its lines, and no point of the
/// lines is farther from the curve. The number of lines is close to the smallest one that is possible with points on the curve.
/// </para>
/// <para>
/// A curve and its reverse get the same points, so two shapes with a common edge have no gap there.
/// </para>
/// <para>
/// Three things end the promise. The points are rounded, which matters when a coordinate is more than about 10¹³ times the tolerance. A
/// curve gets at most 65,536 lines, which are enough for one with a size of a billion times the tolerance. And one
/// whose bend is too large to compute becomes a single line.
/// </para>
/// <para>
/// If a point of the path is infinite or <c>NaN</c>, or the matrix makes its bounds infinite, there are no lines at all.
/// </para>
/// </remarks>
public static class PathFlattener
{
    internal const double DefaultToleranceValue = 0.1;

    /// <summary>
    /// Gets the tolerance for a path that is drawn at the scale of its matrix, in pixels. Curves are then a tenth of a pixel away from their lines
    /// at most, which nobody sees.
    /// </summary>
    public static double DefaultTolerance => DefaultToleranceValue;

    // The docs of this class say the number.
    internal const int MaxLinesPerCurve = 1 << 16;

    // Enough for the lines of most contours, so that a sink gets them in one call.
    private const int BufferLength = CurveFlattener.MaxLineCount * 2;

    internal static readonly RectF64 Everything = new(double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity);

    /// <summary>Gives the lines of a path to a sink.</summary>
    /// <typeparam name="TSink">The type of the sink. A struct is fast.</typeparam>
    /// <param name="path">The path.</param>
    /// <param name="transform">What to do with the points of the path before.</param>
    /// <param name="tolerance">
    /// The largest distance between a curve and its lines, after the matrix. For a matrix that gives pixels, see <see cref="DefaultTolerance"/>.
    /// </param>
    /// <param name="sink">What takes the lines.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not larger than 0, or not finite.</exception>
    public static void Flatten<TSink>(GeometryPath path, in Matrix3x2F64 transform, double tolerance, ref TSink sink) where TSink : ILineSink, allows ref struct
        => Flatten(path, transform, tolerance, Everything, ref sink);

    /// <summary>Gives the lines of a path to a sink, with less work for what is outside of a view.</summary>
    /// <typeparam name="TSink">The type of the sink. A struct is fast.</typeparam>
    /// <param name="path">The path.</param>
    /// <param name="transform">What to do with the points of the path before.</param>
    /// <param name="tolerance">
    /// The largest distance between a curve and its lines, after the matrix. For a matrix that gives pixels, see <see cref="DefaultTolerance"/>.
    /// </param>
    /// <param name="view">
    /// The part that somebody sees, after the matrix. A piece of a curve that is completely above, below, at the left or at the right of it
    /// can become one line. The view moves no point, unless a curve needs more than 65,536 lines.
    /// </param>
    /// <param name="sink">What takes the lines.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not larger than 0, or not finite.</exception>
    public static void Flatten<TSink>(GeometryPath path, in Matrix3x2F64 transform, double tolerance, RectF64 view, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        ArgumentNullException.ThrowIfNull(path);
        Flatten(path.Verbs, path.Points, transform, tolerance, view, ref sink);
    }

    /// <summary>Gives the lines of a path that is still in its builder to a sink.</summary>
    /// <typeparam name="TSink">The type of the sink. A struct is fast.</typeparam>
    /// <param name="builder">The builder of the path. It does not change.</param>
    /// <param name="transform">What to do with the points of the path before.</param>
    /// <param name="tolerance">The largest distance between a curve and its lines, after the matrix.</param>
    /// <param name="sink">What takes the lines.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not larger than 0, or not finite.</exception>
    public static void Flatten<TSink>(PathBuilder builder, in Matrix3x2F64 transform, double tolerance, ref TSink sink) where TSink : ILineSink, allows ref struct
        => Flatten(builder, transform, tolerance, Everything, ref sink);

    /// <summary>Gives the lines of a path that is still in its builder to a sink, with less work for what is outside of a view.</summary>
    /// <typeparam name="TSink">The type of the sink. A struct is fast.</typeparam>
    /// <param name="builder">The builder of the path. It does not change.</param>
    /// <param name="transform">What to do with the points of the path before.</param>
    /// <param name="tolerance">The largest distance between a curve and its lines, after the matrix.</param>
    /// <param name="view">The part that somebody sees, after the matrix. Curves outside of it become one line.</param>
    /// <param name="sink">What takes the lines.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tolerance"/> is not larger than 0, or not finite.</exception>
    public static void Flatten<TSink>(PathBuilder builder, in Matrix3x2F64 transform, double tolerance, RectF64 view, ref TSink sink) where TSink : ILineSink, allows ref struct
    {
        ArgumentNullException.ThrowIfNull(builder);
        Flatten(builder.Verbs, builder.Points, transform, tolerance, view, ref sink);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void CheckTolerance(double tolerance)
    {
        if (!(tolerance > 0 && tolerance <= double.MaxValue))
        {
            Throw(tolerance);
        }

        static void Throw(double tolerance) => throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "The tolerance must be larger than 0, and finite.");
    }

    [SkipLocalsInit]
    internal static void Flatten<TSink>(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, in Matrix3x2F64 transform, double tolerance, RectF64 view, ref TSink sink, Action? check = null) where TSink : ILineSink, allows ref struct
    {
        CheckTolerance(tolerance);
        var bounds = RectF64.FromPoints(points);
        if (!bounds.IsFinite || !transform.TransformBounds(bounds).IsFinite)
        {
            return;
        }

        Writer writer;
        Unsafe.SkipInit(out writer);
        writer.Initialize(tolerance, view);
        var index = 0;
        while (!verbs.IsEmpty)
        {
            var part = verbs[..Math.Min(verbs.Length, 4096)];
            var i = 0;
            for (; i < part.Length; i++)
            {
                switch (part[i])
                {
                    case PathVerb.Move:
                        writer.End(ref sink, false);
                        writer.Begin(transform.Transform(points[index++]));
                        break;

                    case PathVerb.Line:
                        var count = VerbHelper.CountLines(verbs, i);
                        writer.AddLines(ref sink, points.Slice(index, count), transform, check);
                        index += count;
                        i += count - 1;
                        break;

                    case PathVerb.Quadratic:
                        writer.AddQuadratic(ref sink, transform.Transform(points[index]), transform.Transform(points[index + 1]));
                        index += 2;
                        break;

                    case PathVerb.Cubic:
                        writer.AddCubic(ref sink, transform.Transform(points[index]), transform.Transform(points[index + 1]), transform.Transform(points[index + 2]));
                        index += 3;
                        break;

                    case PathVerb.Close:
                        writer.End(ref sink, true);
                        break;
                }
            }
            // A run of lines can reach beyond this part. AddLines checks each time its buffer fills.
            verbs = verbs[i..];
            if (!verbs.IsEmpty)
            {
                check?.Invoke();
            }
        }
        writer.End(ref sink, false);
    }

    // Collects the points, and gives them to the sink when the space is full or the contour ends.
    private struct Writer
    {
        private Vector128<double> _viewTopLeft;
        private Vector128<double> _viewBottomRight;
        private double _tolerance;
        private PointF64 _start;
        private PointF64 _last;
        private int _count;
        private bool _hasBegun;
        private Buffer _buffer;

        // All but the buffer, which would take longer to clear than many paths take to flatten.
        public void Initialize(double tolerance, RectF64 view)
        {
            _viewTopLeft = Vector128.Create(view.Left, view.Top);
            _viewBottomRight = Vector128.Create(view.Right, view.Bottom);
            _tolerance = tolerance;
            _start = default;
            _last = default;
            _count = 0;
            _hasBegun = false;
        }

        public void Begin(PointF64 start)
        {
            _start = start;
            _last = start;
        }

        // A contour without lines never begins.
        public void End<TSink>(ref TSink sink, bool isClosed) where TSink : ILineSink, allows ref struct
        {
            if (_count > 0)
            {
                Flush(ref sink);
            }
            if (_hasBegun)
            {
                sink.EndContour(isClosed);
                _hasBegun = false;
            }
        }

        public void AddLines<TSink>(ref TSink sink, ReadOnlySpan<PointF64> points, in Matrix3x2F64 transform, Action? check) where TSink : ILineSink, allows ref struct
        {
            while (true)
            {
                var count = Math.Min(points.Length, BufferLength - _count);
                transform.Transform(points[..count], _buffer[_count..]);
                _count += count;
                if (count == points.Length)
                {
                    break;
                }
                Flush(ref sink);
                check?.Invoke();
                points = points[count..];
            }
            _last = _buffer[_count - 1];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void AddQuadratic<TSink>(ref TSink sink, PointF64 control, PointF64 end) where TSink : ILineSink, allows ref struct
        {
            var isBackward = IsBackward(_last, control, control, end);
            var curve = isBackward ? new CurveFlattener(end, control, _last) : new CurveFlattener(_last, control, end);
            var steps = curve.GetStepCount(_tolerance);
            if (steps > 1 && IsOutside(_last, control, control, end))
            {
                steps = 1;
            }
            if (steps <= CurveFlattener.MaxLineCount)
            {
                AddCurve(ref sink, curve, steps, _tolerance, end, isBackward);
            }
            else
            {
                // The same curve as a cubic one.
                AddLongCubic(ref sink, _last, Third(_last, control), Third(end, control), end, _tolerance, MaxLinesPerCurve, 0);

                // Two products, because the difference of two huge numbers can be infinite.
                static PointF64 Third(PointF64 from, PointF64 to) => new(from.X / 3 + to.X * (2.0 / 3), from.Y / 3 + to.Y * (2.0 / 3));
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void AddCubic<TSink>(ref TSink sink, PointF64 control1, PointF64 control2, PointF64 end) where TSink : ILineSink, allows ref struct
        {
            var isBackward = IsBackward(_last, control1, control2, end);
            var curve = isBackward ? new CurveFlattener(end, control2, control1, _last) : new CurveFlattener(_last, control1, control2, end);
            var steps = curve.GetStepCount(_tolerance);
            if (steps > 1 && IsOutside(_last, control1, control2, end))
            {
                steps = 1;
            }
            if (steps <= CurveFlattener.MaxLineCount)
            {
                AddCurve(ref sink, curve, steps, _tolerance, end, isBackward);
            }
            else
            {
                AddLongCubic(ref sink, _last, control1, control2, end, _tolerance, MaxLinesPerCurve, 0);
            }
        }

        // Whether a curve starts at the larger one of its ends. Then it is computed from the other end, and its points are written backwards.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsBackward(PointF64 p0, PointF64 p1, PointF64 p2, PointF64 p3)
            => p0.X != p3.X ? p0.X > p3.X : p0.Y != p3.Y ? p0.Y > p3.Y : p1.X != p2.X ? p1.X > p2.X : p1.Y > p2.Y;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void AddCurve<TSink>(ref TSink sink, in CurveFlattener curve, double steps, double tolerance, PointF64 end, bool isBackward) where TSink : ILineSink, allows ref struct
        {
            // A bend that is too large to compute has 0 steps, and becomes a line.
            var stepCount = Math.Max(1, (int)Math.Ceiling(steps));
            if (_count + stepCount > BufferLength)
            {
                Flush(ref sink);
            }
            var result = _buffer[_count..];
            var count = curve.Flatten(stepCount, tolerance, result);
            if (isBackward)
            {
                result[count - 1] = end;
                if (count > 2)
                {
                    result[..(count - 1)].Reverse();
                }
            }
            _count += count;
            _last = end;
        }

        // A curve with too many lines for one step. Its middle divides it, whatever the view is, which only decides what becomes one line. So
        // the same curve has the same points in each view.
        private void AddLongCubic<TSink>(ref TSink sink, PointF64 p0, PointF64 p1, PointF64 p2, PointF64 p3, double tolerance, int budget, int depth) where TSink : ILineSink, allows ref struct
        {
            // After 64 halves, there is nothing left but rounding: the middle of two neighboring numbers is one of them.
            if (budget == 1 || depth == 64 || IsOutside(p0, p1, p2, p3))
            {
                if (_count == BufferLength)
                {
                    Flush(ref sink);
                }
                _buffer[_count++] = p3;
                _last = p3;
                return;
            }

            var isBackward = IsBackward(p0, p1, p2, p3);
            var curve = isBackward ? new CurveFlattener(p3, p2, p1, p0) : new CurveFlattener(p0, p1, p2, p3);
            var steps = curve.GetStepCount(tolerance);
            if (steps <= budget && steps <= CurveFlattener.MaxLineCount)
            {
                AddCurve(ref sink, curve, steps, tolerance, p3, isBackward);
                return;
            }

            PointF64 p01 = Middle(p0, p1), p12 = Middle(p1, p2), p23 = Middle(p2, p3), p012 = Middle(p01, p12), p123 = Middle(p12, p23), middle = Middle(p012, p123);

            // All parts of the curve share its lines. Of one that is much larger than the view, a half outside needs only one.
            var left = budget / 2;
            if (steps > budget)
            {
                if (IsLargerThanView(p0, p1, p2, p3))
                {
                    if (IsOutside(p0, p01, p012, middle))
                    {
                        left = 1;
                    }
                    else if (IsOutside(middle, p123, p23, p3))
                    {
                        left = budget - 1;
                    }
                }
                else
                {
                    // The number of steps shrinks with the root of the tolerance.
                    var factor = steps / budget;
                    tolerance *= factor * factor * (1 + 1e-9);
                }
            }

            AddLongCubic(ref sink, p0, p01, p012, middle, tolerance, left, depth + 1);
            AddLongCubic(ref sink, middle, p123, p23, p3, tolerance, budget - left, depth + 1);

            static PointF64 Middle(PointF64 left, PointF64 right) => new(left.X * 0.5 + right.X * 0.5, left.Y * 0.5 + right.Y * 0.5);
        }

        private void Flush<TSink>(ref TSink sink) where TSink : ILineSink, allows ref struct
        {
            if (!_hasBegun)
            {
                sink.BeginContour(_start);
                _hasBegun = true;
            }
            sink.AddLines(_buffer[.._count]);
            _count = 0;
        }

        // A line between two points on one side of the view stays on that side, as the curve does.
        private readonly bool IsOutside(PointF64 p0, PointF64 p1, PointF64 p2, PointF64 p3)
        {
            GetBounds(p0, p1, p2, p3, out var min, out var max);
            return Vector128.LessThanOrEqualAny(max, _viewTopLeft) || Vector128.GreaterThanOrEqualAny(min, _viewBottomRight);
        }

        private readonly bool IsLargerThanView(PointF64 p0, PointF64 p1, PointF64 p2, PointF64 p3)
        {
            GetBounds(p0, p1, p2, p3, out var min, out var max);
            Vector128<double> size = max - min, view = _viewBottomRight - _viewTopLeft;
            return Math.Max(size[0], size[1]) > Math.Max(view[0], view[1]) * 2;
        }

        // The points are finite, so no order of NaN is needed, which costs many instructions on x64.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void GetBounds(PointF64 p0, PointF64 p1, PointF64 p2, PointF64 p3, out Vector128<double> min, out Vector128<double> max)
        {
            Vector128<double> v0 = Vector128.Create(p0.X, p0.Y), v1 = Vector128.Create(p1.X, p1.Y), v2 = Vector128.Create(p2.X, p2.Y), v3 = Vector128.Create(p3.X, p3.Y);
            min = Vector128.MinNative(Vector128.MinNative(v0, v1), Vector128.MinNative(v2, v3));
            max = Vector128.MaxNative(Vector128.MaxNative(v0, v1), Vector128.MaxNative(v2, v3));
        }
    }

    [InlineArray(BufferLength)]
    private struct Buffer
    {
        private PointF64 _first;
    }
}
