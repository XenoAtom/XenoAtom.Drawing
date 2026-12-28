namespace XenoAtom.Drawing.Benchmarks;

/// <summary>What programs do with points, rectangles and matrices in loops. A single operation is too short to be measured, and says little.</summary>
internal static class ValueCases
{
    private const int Count = 1000;

    public static IEnumerable<(string Name, Func<double> Run)> Create()
    {
        var random = new Random(1);
        var rects = CreateArray(() => RectF64.FromSize(random.NextDouble() * 1500, random.NextDouble() * 1000, random.NextDouble() * 300, random.NextDouble() * 100));
        var points = CreateArray(() => new PointF64(random.NextDouble() * 1500, random.NextDouble() * 1000));
        var sizes = CreateArray(() => new SizeF64(random.NextDouble() * 300, random.NextDouble() * 30));
        var matrices = CreateArray(() => Matrix3x2F64.CreateRotation(random.NextDouble()) * Matrix3x2F64.CreateTranslation(random.NextDouble() * 100, random.NextDouble() * 100));
        var rounded = Array.ConvertAll(rects, r => new RoundedRectF64(r, 8, 12, 0, 4));
        var (rectResults, pixelResults, roundedResults, pointResults) = (new RectF64[Count], new Rect32[Count], new RoundedRectF64[Count], new Point32[Count]);

        // Another point for each run, so that the processor cannot learn the branches of all rectangles.
        var call = 0;

        yield return ("Values layout", () => Stack(sizes, new(0, 0, 400, 20000), new(4, 2, 4, 2), rectResults));
        yield return ("Values hit test outside", () => HitTest(rects, new(-1, 500)));
        yield return ("Values hit test inside", () => CountHits(rects, points[call++ % Count]));
        yield return ("Values scroll", () => CountVisible(rects, new(200, 200, 1200, 900), new(30, 400)));
        yield return ("Values union", () => Union(rects));
        yield return ("Values pixels", () => RoundOut(rects, pixelResults));
        yield return ("Values points to pixels", () => ToPixels(points, pointResults));
        yield return ("Values lerp", () => Lerp(rects, 0.3, rectResults));
        yield return ("Values bounds of rotated", () => TransformedBounds(points, matrices[0]));
        yield return ("Values matrices", () => Multiply(matrices));
        yield return ("Values polygon area", () => PolygonArea(points));
        yield return ("Values distance to line", () => DistanceToLine(points, new(100, 100), new(1200, 800)));
        yield return ("Values round corners", () => RoundCorners(rects, 8, roundedResults));
        yield return ("Values four corners", () => RoundCorners(rects, new(8, 8), new(12, 6), new(20, 20), new(4, 4), roundedResults));
        yield return ("Values borders", () => Deflate(rounded, new(1, 2, 1, 2), roundedResults));
        yield return ("Values hit test of rounded", () => HitTest(rounded, points));
    }

    private static T[] CreateArray<T>(Func<T> create)
    {
        var result = new T[Count];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = create();
        }
        return result;
    }

    private static double Stack(SizeF64[] sizes, RectF64 area, InsetsF64 margin, RectF64[] results)
    {
        for (var i = 0; i < sizes.Length && i < results.Length; i++)
        {
            var slot = new RectF64(area.TopLeft, new SizeF64(area.Width, sizes[i].Height)).Deflate(margin);
            results[i] = RectF64.Intersect(slot, area);
            area = new RectF64(area.Left, slot.Bottom, area.Right, area.Bottom);
        }
        return area.Top;
    }

    private static double HitTest(RectF64[] rects, PointF64 point)
    {
        for (var i = rects.Length - 1; i >= 0; i--)
        {
            if (rects[i].Contains(point))
            {
                return i;
            }
        }
        return -1;
    }

    private static double CountHits(RectF64[] rects, PointF64 point)
    {
        var count = 0;
        foreach (var rect in rects)
        {
            if (rect.Contains(point))
            {
                count++;
            }
        }
        return count;
    }

    private static double HitTest(RoundedRectF64[] shapes, PointF64[] points)
    {
        var count = 0;
        for (var i = 0; i < shapes.Length; i++)
        {
            var rect = shapes[i].Rect;
            count += shapes[i].Contains(rect.TopLeft + rect.Size * (points[i].X / 1500)) ? 1 : 0;
        }
        return count;
    }

    private static double CountVisible(RectF64[] items, RectF64 view, SizeF64 scroll)
    {
        var count = 0;
        foreach (var item in items)
        {
            count += view.IntersectsWith(item.Offset(-scroll)) ? 1 : 0;
        }
        return count;
    }

    private static double Union(RectF64[] rects)
    {
        var bounds = RectF64.Empty;
        foreach (var rect in rects)
        {
            bounds = RectF64.Union(bounds, rect);
        }
        return bounds.Right;
    }

    private static double RoundOut(RectF64[] rects, Rect32[] results)
    {
        for (var i = 0; i < rects.Length && i < results.Length; i++)
        {
            results[i] = rects[i].RoundOut();
        }
        return results[0].Left;
    }

    private static double ToPixels(PointF64[] points, Point32[] results)
    {
        for (var i = 0; i < points.Length && i < results.Length; i++)
        {
            results[i] = (Point32)points[i];
        }
        return results[0].X;
    }

    private static double Lerp(RectF64[] rects, double amount, RectF64[] results)
    {
        for (var i = 1; i < rects.Length && i < results.Length; i++)
        {
            results[i] = RectF64.Lerp(rects[i - 1], rects[i], amount);
        }
        return results[1].Left;
    }

    private static double TransformedBounds(PointF64[] points, Matrix3x2F64 matrix)
    {
        var (min, max) = (new PointF64(double.PositiveInfinity, double.PositiveInfinity), new PointF64(double.NegativeInfinity, double.NegativeInfinity));
        foreach (var point in points)
        {
            var place = matrix.Transform(point);
            (min, max) = (PointF64.Min(min, place), PointF64.Max(max, place));
        }
        return RectF64.FromPoints(min, max).Width;
    }

    private static double Multiply(Matrix3x2F64[] matrices)
    {
        var product = Matrix3x2F64.Identity;
        foreach (ref readonly var matrix in matrices.AsSpan())
        {
            product = matrix * product;
        }
        return product.M11;
    }

    private static double PolygonArea(PointF64[] points)
    {
        var area = 0.0;
        var last = points[^1] - PointF64.Zero;
        foreach (var point in points)
        {
            var next = point - PointF64.Zero;
            area += SizeF64.Cross(last, next);
            last = next;
        }
        return area / 2;
    }

    private static double DistanceToLine(PointF64[] points, PointF64 start, PointF64 end)
    {
        var smallest = double.PositiveInfinity;
        var way = end - start;
        var factor = 1 / way.LengthSquared;
        foreach (var point in points)
        {
            var place = Math.Clamp(SizeF64.Dot(point - start, way) * factor, 0, 1);
            smallest = Math.Min(smallest, (point - (start + way * place)).LengthSquared);
        }
        return smallest;
    }

    private static double RoundCorners(RectF64[] rects, double radius, RoundedRectF64[] results)
    {
        for (var i = 0; i < rects.Length && i < results.Length; i++)
        {
            results[i] = new(rects[i], radius);
        }
        return results[0].TopLeftRadius.Width;
    }

    private static double RoundCorners(RectF64[] rects, SizeF64 topLeft, SizeF64 topRight, SizeF64 bottomRight, SizeF64 bottomLeft, RoundedRectF64[] results)
    {
        for (var i = 0; i < rects.Length && i < results.Length; i++)
        {
            results[i] = new(rects[i], topLeft, topRight, bottomRight, bottomLeft);
        }
        return results[0].TopLeftRadius.Width;
    }

    private static double Deflate(RoundedRectF64[] shapes, InsetsF64 border, RoundedRectF64[] results)
    {
        for (var i = 0; i < shapes.Length && i < results.Length; i++)
        {
            results[i] = shapes[i].Deflate(border);
        }
        return results[0].TopLeftRadius.Width;
    }
}
