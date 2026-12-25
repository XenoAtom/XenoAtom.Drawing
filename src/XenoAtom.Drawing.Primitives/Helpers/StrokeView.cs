// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>The part of a stroke that somebody sees.</summary>
/// <remarks>
/// It takes places of the path in the space of the outline, and compares them with a view that is larger by what the stroke can reach from
/// there. What is hidden is completely on one side of the view.
/// </remarks>
internal struct StrokeView
{
    private const double ShortestStep = 1.0 / (1 << 30);

    // From the space of the outline to that of the view.
    private Matrix3x2F64 _matrix;

    // The view with the reach of the stroke around it.
    private RectF64 _reached;

    /// <summary>Gets whether something can be hidden.</summary>
    public bool IsLimited { get; private set; }

    /// <summary>Takes the view of a stroke.</summary>
    /// <param name="view">The view.</param>
    /// <param name="bounds">The bounds of the path, in the space of the outline.</param>
    /// <param name="space">The space of the outline.</param>
    /// <param name="stroke">The stroke.</param>
    /// <returns><c>false</c> if everything is hidden.</returns>
    public bool TrySet(RectF64 view, RectF64 bounds, in StrokeSpace space, in Stroke stroke)
    {
        // Miters are the farthest from the path, then the corners of square caps.
        var reach = stroke.Join == LineJoin.Miter && stroke.MiterLimit > 1 ? Math.Min(stroke.MiterLimit, StrokeOutline.LargestMiter) : 1;
        if (stroke.Cap == LineCap.Square)
        {
            reach = Math.Max(reach, 1.4142135623730952);
        }
        reach = reach * space.Radius + space.Tolerance;

        // Most strokes are completely in the view, or have none. No distance grows between both spaces. A number that is none hides nothing.
        if (space.HasAfter)
        {
            bounds = space.After.TransformBounds(bounds);
        }
        IsLimited = bounds.Left - reach < view.Left || bounds.Top - reach < view.Top || bounds.Right + reach > view.Right || bounds.Bottom + reach > view.Bottom;
        if (!IsLimited)
        {
            return true;
        }
        if (double.IsNaN(view.Left) || double.IsNaN(view.Top) || double.IsNaN(view.Right) || double.IsNaN(view.Bottom))
        {
            IsLimited = false;
            return true;
        }

        // A circle becomes an ellipse, and this is the half of its size.
        _matrix = space.HasAfter ? space.After : Matrix3x2F64.Identity;
        double reachX = reach * double.Hypot(_matrix.M11, _matrix.M21), reachY = reach * double.Hypot(_matrix.M12, _matrix.M22);
        _reached = new RectF64(view.Left - reachX, view.Top - reachY, view.Right + reachX, view.Bottom + reachY);
        return !IsHidden(Vector128.Create(bounds.Left, bounds.Top), Vector128.Create(bounds.Right, bounds.Bottom));
    }

    /// <summary>Returns whether nothing of a stroke can be seen, if its path is inside of a rectangle.</summary>
    public readonly bool IsHidden(RectF64 bounds)
    {
        bounds = _matrix.TransformBounds(bounds);
        return IsHidden(Vector128.Create(bounds.Left, bounds.Top), Vector128.Create(bounds.Right, bounds.Bottom));
    }

    /// <summary>Returns whether nothing of a line can be seen.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool IsHidden(PointF64 start, PointF64 end)
    {
        start = _matrix.Transform(start);
        end = _matrix.Transform(end);
        Vector128<double> v0 = Vector128.Create(start.X, start.Y), v1 = Vector128.Create(end.X, end.Y);
        return IsHidden(Vector128.MinNative(v0, v1), Vector128.MaxNative(v0, v1));
    }

    /// <summary>Finds the next part of a segment that can be seen.</summary>
    /// <param name="segment">The segment.</param>
    /// <param name="t">Where to begin, from 0 to 1.</param>
    /// <param name="step">The length of the last part of a curve that this method looked at. It is 1 at the start.</param>
    /// <returns>Until where the segment is hidden, and until where it can be seen from there. Both are 1 if there is no such part.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly (double HiddenEnd, double SeenEnd) FindNext(in StrokeSegment segment, double t, ref double step)
        => segment.IsCurve ? FindNext(segment.Curve, t, ref step) : FindNext(segment.Start, segment.End, t);

    /// <summary>Finds the next part of a curve that can be seen.</summary>
    /// <param name="curve">The curve.</param>
    /// <param name="t">Where to begin, from 0 to 1.</param>
    /// <param name="step">The length of the last part that this method looked at. It is 1 at the start.</param>
    /// <returns>Until where the curve is hidden, and until where it can be seen from there. Both are 1 if there is no such part.</returns>
    public readonly (double HiddenEnd, double SeenEnd) FindNext(in StrokeCurve curve, double t, ref double step)
    {
        while (t < 1)
        {
            // The control points of the part.
            var end = Math.Min(1, t + step);
            var third = (end - t) * (1.0 / 3);
            PointF64 p0 = curve.GetPoint(t), p3 = curve.GetPoint(end);
            PointF64 p1 = p0 + curve.GetSpeed(t) * third, p2 = p3 - curve.GetSpeed(end) * third;
            (p0, p1, p2, p3) = (_matrix.Transform(p0), _matrix.Transform(p1), _matrix.Transform(p2), _matrix.Transform(p3));
            Vector128<double> v0 = Vector128.Create(p0.X, p0.Y), v1 = Vector128.Create(p1.X, p1.Y), v2 = Vector128.Create(p2.X, p2.Y), v3 = Vector128.Create(p3.X, p3.Y);
            var min = Vector128.MinNative(Vector128.MinNative(v0, v1), Vector128.MinNative(v2, v3));
            var max = Vector128.MaxNative(Vector128.MaxNative(v0, v1), Vector128.MaxNative(v2, v3));
            if (IsHidden(min, max))
            {
                t = end;
                step *= 2;
                continue;
            }

            // A part that is larger than the view can still be outside of it for the most part.
            var size = max - min;
            if ((size[0] > _reached.Width || size[1] > _reached.Height) && step > ShortestStep)
            {
                step *= 0.5;
                continue;
            }
            return (t, end);
        }
        return (1, 1);
    }

    private readonly (double HiddenEnd, double SeenEnd) FindNext(PointF64 start, PointF64 end, double t)
    {
        start = _matrix.Transform(start);
        end = _matrix.Transform(end);
        double first = t, last = 1;
        Clip(start.X, end.X, _reached.Left, _reached.Right, ref first, ref last);
        Clip(start.Y, end.Y, _reached.Top, _reached.Bottom, ref first, ref last);
        return first < last ? (first, last) : (1, 1);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Clip(double start, double end, double least, double largest, ref double first, ref double last)
        {
            var way = end - start;
            if (way == 0)
            {
                if (start < least || start > largest)
                {
                    last = -1;
                }
                return;
            }
            double toLeast = (least - start) / way, toLargest = (largest - start) / way;
            first = Math.Max(first, Math.Min(toLeast, toLargest));
            last = Math.Min(last, Math.Max(toLeast, toLargest));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly bool IsHidden(Vector128<double> min, Vector128<double> max)
        => Vector128.LessThanAny(max, Vector128.Create(_reached.Left, _reached.Top)) || Vector128.GreaterThanAny(min, Vector128.Create(_reached.Right, _reached.Bottom));
}
