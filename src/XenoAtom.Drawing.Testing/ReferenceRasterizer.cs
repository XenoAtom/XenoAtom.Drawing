namespace XenoAtom.Drawing.Testing;

/// <summary>
/// Computes how much of each pixel a set of lines covers, straight from the definition. It is slow and simple on purpose: it judges the code
/// that is fast.
/// </summary>
/// <remarks>
/// Each row of pixels is cut into strips at every height where a line starts, ends, crosses another line, or crosses the border between two
/// pixels. Within such a strip nothing changes its order, so everything covered is a trapezoid in one pixel, and its area is its height times
/// its width in the middle. There is no other approximation than the rounding of <see cref="double"/>.
/// </remarks>
public sealed class ReferenceRasterizer
{
    private readonly List<(PointF64 From, PointF64 To, int Shape)> _lines = [];

    // The rules of the shapes, or null for the one that a caller gives.
    private readonly List<FillRule?> _rules = [null];

    /// <summary>Starts another shape with a rule of its own. What one of the shapes covers is covered.</summary>
    public void BeginShape(FillRule fillRule) => _rules.Add(fillRule);

    /// <summary>Adds the lines of a contour. The last point is connected to the first one.</summary>
    public void AddContour(params ReadOnlySpan<PointF64> points)
    {
        for (var i = 0; i < points.Length; i++)
        {
            AddLine(points[i], points[(i + 1) % points.Length]);
        }
    }

    /// <summary>Adds one line. Only lines that form closed contours together have an inside.</summary>
    public void AddLine(PointF64 from, PointF64 to)
    {
        if (!from.IsFinite || !to.IsFinite)
        {
            throw new ArgumentException($"The line from {from} to {to} is not finite.");
        }

        // A horizontal line has nothing at its left or its right.
        if (from.Y != to.Y)
        {
            _lines.Add((from, to, _rules.Count - 1));
        }
    }

    /// <summary>Counts how many times the lines of all shapes turn around a point. A turn is positive if it goes from +x to +y.</summary>
    public int GetWinding(PointF64 point)
    {
        var winding = 0;
        foreach (var (from, to, _) in _lines)
        {
            // The lines that a ray to the left meets. A line contains its upper end and not its lower one, so that a corner counts once.
            if (from.Y <= point.Y != to.Y <= point.Y && GetX(from, to, point.Y) <= point.X)
            {
                winding += from.Y < to.Y ? -1 : 1;
            }
        }
        return winding;
    }

    /// <summary>Computes the coverage of pixels.</summary>
    public CoverageMap Rasterize(Rect32 pixels, FillRule fillRule)
    {
        var map = new CoverageMap(pixels);
        Parallel.For(pixels.Top, pixels.Bottom, y => FillRow(map, y, fillRule));
        return map;
    }

    /// <summary>Computes the area of everything that is inside.</summary>
    public double GetArea(FillRule fillRule)
    {
        if (_lines.Count == 0)
        {
            return 0;
        }

        // The same with one pixel, which is as large as everything.
        var (heights, area) = (GetHeights(_lines, double.NegativeInfinity, double.PositiveInfinity), 0.0);
        for (var i = 1; i < heights.Count; i++)
        {
            foreach (var (left, right) in GetSpans(_lines, heights[i - 1], heights[i], fillRule))
            {
                var width = right - left;
                var height = heights[i] - heights[i - 1];
                // An extent may overflow even though the area fits.
                area += double.IsInfinity(height) ? width * heights[i] - width * heights[i - 1]
                    : double.IsInfinity(width) ? right * height - left * height
                    : width * height;
            }
        }
        return area;
    }

    private void FillRow(CoverageMap map, int y, FillRule fillRule)
    {
        var lines = _lines.FindAll(line => Math.Min(line.From.Y, line.To.Y) < y + 1 && Math.Max(line.From.Y, line.To.Y) > y);
        if (lines.Count == 0)
        {
            return;
        }

        var heights = GetHeights(lines, y, y + 1);
        foreach (var (from, to, _) in lines)
        {
            // Where the line crosses the border between two pixels.
            double x0 = GetX(from, to, Math.Clamp(from.Y, y, y + 1)), x1 = GetX(from, to, Math.Clamp(to.Y, y, y + 1));
            var first = Math.Max(Math.Ceiling(Math.Min(x0, x1)), map.Pixels.Left);
            var last = Math.Min(Math.Floor(Math.Max(x0, x1)), map.Pixels.Right);
            for (var x = first; x <= last && x0 != x1; x++)
            {
                heights.Add(Math.Clamp(Interpolate(from.X, to.X, from.Y, to.Y, x), y, y + 1));
            }
        }
        heights.Sort();

        var row = map.GetRow(y);
        for (var i = 1; i < heights.Count; i++)
        {
            var height = heights[i] - heights[i - 1];
            if (height == 0)
            {
                continue;
            }

            foreach (var (left, right) in GetSpans(lines, heights[i - 1], heights[i], fillRule))
            {
                var first = (int)Math.Clamp(Math.Floor(left), map.Pixels.Left, map.Pixels.Right);
                for (var x = first; x < map.Pixels.Right && x < right; x++)
                {
                    row[x - map.Pixels.Left] += height * Math.Max(0, Math.Min(right, x + 1) - Math.Max(left, x));
                }
            }
        }
    }

    // The heights between which no line starts, ends or crosses another one, in order.
    private static List<double> GetHeights(List<(PointF64 From, PointF64 To, int Shape)> lines, double top, double bottom)
    {
        var heights = new List<double>();
        if (double.IsFinite(top))
        {
            heights.Add(top);
            heights.Add(bottom);
        }
        for (var i = 0; i < lines.Count; i++)
        {
            var (from, to, _) = lines[i];
            Add(from.Y);
            Add(to.Y);
            for (var j = 0; j < i; j++)
            {
                var (otherFrom, otherTo, _) = lines[j];
                var upper = Math.Max(Math.Max(top, Math.Min(from.Y, to.Y)), Math.Min(otherFrom.Y, otherTo.Y));
                var lower = Math.Min(Math.Min(bottom, Math.Max(from.Y, to.Y)), Math.Max(otherFrom.Y, otherTo.Y));
                if (upper >= lower)
                {
                    continue;
                }

                // Both lines cross these heights. The distance between them changes its sign where they meet.
                var difference0 = GetX(from, to, upper) - GetX(otherFrom, otherTo, upper);
                var difference1 = GetX(from, to, lower) - GetX(otherFrom, otherTo, lower);
                if (difference0 < 0 != difference1 < 0)
                {
                    Add(upper + (lower - upper) * (difference0 / (difference0 - difference1)));
                }
            }
        }
        heights.Sort();
        return heights;

        void Add(double y)
        {
            if (y > top && y < bottom)
            {
                heights.Add(y);
            }
        }
    }

    // What is covered between two heights: the left and the right end of each trapezoid, in its middle.
    private List<(double Left, double Right)> GetSpans(List<(PointF64 From, PointF64 To, int Shape)> lines, double top, double bottom, FillRule fillRule)
    {
        var middle = double.IsInfinity(bottom - top) ? top * 0.5 + bottom * 0.5 : top + (bottom - top) * 0.5;
        var crossings = new List<(double X, int Winding, int Shape)>();
        foreach (var (from, to, shape) in lines)
        {
            if (from.Y <= middle != to.Y <= middle)
            {
                crossings.Add((GetX(from, to, middle), from.Y < to.Y ? 1 : -1, shape));
            }
        }
        crossings.Sort((left, right) => left.X.CompareTo(right.X));

        var spans = new List<(double, double)>();
        var windings = new int[_rules.Count];
        for (var i = 0; i < crossings.Count; i++)
        {
            if (windings.Where((winding, shape) => (_rules[shape] ?? fillRule) == FillRule.NonZero ? winding != 0 : (winding & 1) != 0).Any())
            {
                spans.Add((crossings[i - 1].X, crossings[i].X));
            }
            windings[crossings[i].Shape] += crossings[i].Winding;
        }
        return spans;
    }

    // Computed from the nearer end, so that it is exact at both.
    private static double GetX(PointF64 from, PointF64 to, double y)
        => Interpolate(from.Y, to.Y, from.X, to.X, y);

    private static double Interpolate(double start, double end, double from, double to, double at)
    {
        if (Math.Abs(at - start) > Math.Abs(at - end))
        {
            (start, end) = (end, start);
            (from, to) = (to, from);
        }
        var t = double.IsInfinity(end - start)
            ? (at * 0.5 - start * 0.5) / (end * 0.5 - start * 0.5)
            : (at - start) / (end - start);
        return double.IsInfinity(to - from) ? (1 - t) * from + t * to : from + t * (to - from);
    }
}
