using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Testing;

/// <summary>Proves how far lines are from curves.</summary>
/// <remarks>
/// <para>
/// The distance is the one of Fréchet: two walkers, one on the curve and one on the lines, go from the start to the end without ever turning
/// back, and never have to be farther from each other. So no point of the curve is farther from the lines, no point of the lines is farther
/// from the curve, and the lines follow the curve in its order.
/// </para>
/// <para>
/// The curve is divided until the control points of each part prove that it is as good as a line. Between these lines and the others, the
/// distance is decided exactly, by the algorithm of Alt and Godau. No sample can miss something.
/// </para>
/// </remarks>
public static class CurveVerifier
{
    /// <summary>Finds out whether lines are within a distance of the contour of a path.</summary>
    /// <param name="path">A path with one contour.</param>
    /// <param name="lines">The points of the lines, with the first one.</param>
    /// <param name="distance">The distance. A thousandth more is not told from it.</param>
    public static bool IsWithin(GeometryPath path, ReadOnlySpan<PointF64> lines, double distance)
    {
        var error = distance / 2000;
        return IsWithin(CollectionsMarshal.AsSpan(GetLines(path, error)), lines, distance + error);
    }

    /// <summary>Finds the distance between lines and the contour of a path, up to a hundredth of it.</summary>
    /// <exception cref="ArgumentException">The contours have no finite distance.</exception>
    public static double GetDistance(GeometryPath path, ReadOnlySpan<PointF64> lines)
    {
        // Start with a coarse proof. Starting at a fixed tiny distance can spend millions of lines
        // proving what a few lines would have ruled out.
        var first = RectF64.FromPoints(path.Points);
        var second = RectF64.FromPoints(lines);
        var size = PointF64.Max(first.BottomRight, second.BottomRight) - PointF64.Min(first.TopLeft, second.TopLeft);
        var (low, high) = (0.0, Length(size));
        var coarse = CollectionsMarshal.AsSpan(GetLines(path, high / 2000, out var exact));
        if (!double.IsFinite(high) || !IsWithin(coarse, lines, high))
        {
            throw new ArgumentException("The contours have no finite distance.");
        }
        if (exact && IsWithin(coarse, lines, 0))
        {
            return 0;
        }
        while (high - low > high * 0.01)
        {
            var middle = low + (high - low) * 0.5;
            if (middle == low || middle == high)
            {
                break;
            }
            (low, high) = IsWithin(path, lines, middle) ? (low, middle) : (middle, high);
        }
        return high;
    }

    /// <summary>Replaces the curves of a contour by so many lines that they are proven to be within an error.</summary>
    public static List<PointF64> GetLines(GeometryPath path, double error) => GetLines(path, error, out _);

    private static List<PointF64> GetLines(GeometryPath path, double error, out bool exact)
    {
        exact = true;
        var result = new List<PointF64>();
        var index = 0;
        foreach (var verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.Move:
                    if (index > 0)
                    {
                        throw new ArgumentException("The path has more than one contour.", nameof(path));
                    }
                    result.Add(path.Points[index++]);
                    break;
                case PathVerb.Line:
                    result.Add(path.Points[index++]);
                    break;
                case PathVerb.Quadratic:
                case PathVerb.Cubic:
                    var curve = path.Points.Slice(index - 1, verb == PathVerb.Quadratic ? 3 : 4);
                    index += curve.Length - 1;
                    // Control points in order on the chord prove zero distance even when the speed varies.
                    if (IsWithin(curve, [curve[0], curve[^1]], 0))
                    {
                        result.Add(curve[^1]);
                        break;
                    }
                    exact = false;
                    if (verb == PathVerb.Quadratic)
                    {
                        // The same curve as a cubic one.
                        Divide(curve[0], PointF64.Lerp(curve[0], curve[1], 2.0 / 3), PointF64.Lerp(curve[2], curve[1], 2.0 / 3), curve[2], error, result, 0);
                    }
                    else
                    {
                        Divide(curve[0], curve[1], curve[2], curve[3], error, result, 0);
                    }
                    break;
                case PathVerb.Close:
                    result.Add(result[0]);
                    break;
            }
        }
        return result;
    }

    private static void Divide(PointF64 p0, PointF64 p1, PointF64 p2, PointF64 p3, double error, List<PointF64> result, int depth)
    {
        // The curve minus its chord is 3 t (1 - t) ((1 - t) e1 + t e2), with the distances of the control points from the thirds of the chord.
        var e1 = Length(p1 - PointF64.Lerp(p0, p3, 1.0 / 3));
        var e2 = Length(p2 - PointF64.Lerp(p0, p3, 2.0 / 3));
        if (0.75 * Math.Max(e1, e2) <= error)
        {
            result.Add(p3);
            return;
        }
        if (depth == 40)
        {
            throw new InvalidOperationException("The error is smaller than the rounding errors of the curve.");
        }

        PointF64 p01 = PointF64.Lerp(p0, p1, 0.5), p12 = PointF64.Lerp(p1, p2, 0.5), p23 = PointF64.Lerp(p2, p3, 0.5);
        PointF64 p012 = PointF64.Lerp(p01, p12, 0.5), p123 = PointF64.Lerp(p12, p23, 0.5);
        var middle = PointF64.Lerp(p012, p123, 0.5);
        Divide(p0, p01, p012, middle, error, result, depth + 1);
        Divide(middle, p123, p23, p3, error, result, depth + 1);
    }

    /// <summary>Finds out whether the Fréchet distance between two rows of lines is not larger than a number.</summary>
    public static bool IsWithin(ReadOnlySpan<PointF64> first, ReadOnlySpan<PointF64> second, double distance)
    {
        if (first.IsEmpty || second.IsEmpty)
        {
            return first.IsEmpty && second.IsEmpty;
        }

        // Rows of lines with one point do not exist.
        PointF64[] first1 = first.Length == 1 ? [first[0], first[0]] : [.. first], second1 = second.Length == 1 ? [second[0], second[0]] : [.. second];
        if (Length(first1[0] - second1[0]) > distance || Length(first1[^1] - second1[^1]) > distance)
        {
            return false;
        }

        // A cell is a pair of lines, one of each row. A border of it is a point of one row and a line of the other one, and has a part that is
        // near enough and can be reached. Within a cell, everything that is near enough is convex, so both walkers go straight.
        int columns = first1.Length - 1, rows = second1.Length - 1;
        var left = new (double From, double To)[rows];
        var bottom = new (double From, double To)[columns];
        Array.Fill(left, (1, 0));
        Array.Fill(bottom, (1, 0));

        // Along the first column and the first row, one walker has to wait at the start.
        for (var row = 0; row < rows; row++)
        {
            var near = GetNearPart(first1[0], second1[row], second1[row + 1], distance);
            if (near.From > 0 || near.To < 0)
            {
                break;
            }
            left[row] = near;
            if (near.To < 1)
            {
                break;
            }
        }
        for (var column = 0; column < columns; column++)
        {
            var near = GetNearPart(second1[0], first1[column], first1[column + 1], distance);
            if (near.From > 0 || near.To < 0)
            {
                break;
            }
            bottom[column] = near;
            if (near.To < 1)
            {
                break;
            }
        }

        // Only a few rows can be reached from the last column, so the others are not looked at.
        var (firstRow, lastRow) = (0, rows - 1);
        for (var column = 0; column < columns; column++)
        {
            var below = bottom[column];
            var (row, previousLastRow) = (below.From <= below.To ? 0 : firstRow, lastRow);
            (firstRow, lastRow) = (rows, -1);
            for (; row < rows && (row <= previousLastRow || below.From <= below.To); row++)
            {
                var beside = left[row];
                bool isBelow = below.From <= below.To, isBeside = beside.From <= beside.To;
                if (!isBelow && !isBeside)
                {
                    continue;
                }
                (firstRow, lastRow) = (Math.Min(firstRow, row), row);

                var right = GetNearPart(first1[column + 1], second1[row], second1[row + 1], distance);
                var above = GetNearPart(second1[row + 1], first1[column], first1[column + 1], distance);
                left[row] = isBelow ? right : (Math.Max(right.From, beside.From), right.To);
                below = isBeside ? above : (Math.Max(above.From, below.From), above.To);
            }
            if (lastRow < 0)
            {
                return false;
            }
        }
        return left[rows - 1].From <= left[rows - 1].To && left[rows - 1].To >= 1;
    }

    private static double Length(SizeF64 way) => double.Hypot(way.Width, way.Height);

    // The part of a line that is near enough to a point, from 0 to 1. It is empty if it starts after its end.
    private static (double From, double To) GetNearPart(PointF64 point, PointF64 start, PointF64 end, double distance)
    {
        // Rounding errors must not refuse lines that touch the limit.
        distance *= 1 + 1e-12;
        SizeF64 line = end - start, way = point - start;
        var length = Length(line);
        if (length == 0)
        {
            return Length(way) <= distance ? (0, 1) : (1, 0);
        }

        var direction = line / length;
        double along = SizeF64.Dot(way, direction), across = SizeF64.Cross(way, direction);
        if (Math.Abs(across) > distance)
        {
            return (1, 0);
        }
        var half = Math.Sqrt(distance - across) * Math.Sqrt(distance + across);
        if (!(half >= 0) || along + half < 0 || along - half > length)
        {
            return (1, 0);
        }
        return (Math.Max(0, (along - half) / length), Math.Min(1, (along + half) / length));
    }
}
