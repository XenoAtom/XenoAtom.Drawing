using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>What the program measures. Each case returns a number that depends on its work.</summary>
internal static class Cases
{
    private static readonly Matrix3x2F64 s_translation = Matrix3x2F64.CreateTranslation(0.5, 0.25);

    public static IEnumerable<(string Name, Func<double> Run)> Create()
    {
        foreach (var name in (string[])["Rect", "Circle", "Text32", "Cubics", "Polyline"])
        {
            var path = PathData.Create(name);
            yield return ($"Flatten {name}", () => Flatten(path));
        }

        foreach (var name in (string[])["Line", "Rect", "RoundedRect", "Circle", "Text32", "Cubics", "Polyline"])
        {
            var path = PathData.Create(name);
            yield return ($"Stroke {name}", () => Stroke(path, new(1)));
        }
        foreach (var name in (string[])["Rect", "Text32", "Cubics", "Polyline"])
        {
            var path = PathData.Create(name);
            yield return ($"Round {name}", () => Stroke(path, new(4) { Join = LineJoin.Round, Cap = LineCap.Round }));
        }
        var dashed = new Stroke(3) { Dashes = [12, 6] };
        foreach (var name in (string[])["Rect", "Circle", "Text32", "Cubics", "Polyline"])
        {
            var path = PathData.Create(name);
            yield return ($"Dashes {name}", () => Stroke(path, dashed));
        }

        var polyline = PathData.Create("Polyline");
        var view = new RectF64(9000, 0, 11000, 1000);
        yield return ("View Polyline", () => Stroke(polyline, new(3), view));
        yield return ("View dashes Polyline", () => Stroke(polyline, dashed, view));

        foreach (var name in (string[])["Circle", "Text32", "Cubics", "Polyline"])
        {
            var path = PathData.Create(name);
            var points = CreatePoints(16, path.Bounds);
            yield return ($"Contains {name}", () => Contains(path, points));
            yield return ($"StrokeContains {name}", () => StrokeContains(path, points));
        }

        foreach (var name in (string[])["Text32", "Cubics", "Polyline"])
        {
            var path = PathData.Create(name);
            var measure = new PathMeasure(path);
            yield return ($"Measure {name}", () => new PathMeasure(path).Length);
            yield return ($"Points {name}", () => GetPoints(measure));
        }

        foreach (var name in (string[])["Circle", "Text32", "Cubics", "Polyline"])
        {
            // A new path, with its bounds.
            var path = PathData.Create(name);
            var matrix = Matrix3x2F64.CreateScale(1.5);
            yield return ($"Transform {name}", () => path.Transform(matrix).Bounds.Left);
        }

        const string icon = "M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20zm1 15h-2v-6h2zm0-8h-2V7h2z";
        yield return ("Parse Icon", () => GeometryPath.Parse(icon).Bounds.Left);
        foreach (var name in (string[])["Text32", "Cubics", "Polyline"])
        {
            // Two decimals, as in most files.
            var path = Round(PathData.Create(name));
            var text = path.ToSvgString();
            yield return ($"Parse {name}", () => GeometryPath.Parse(text).Bounds.Left);
            yield return ($"Write {name}", () => path.ToSvgString().Length);
        }

        Matrix3x2F64 translation = Matrix3x2F64.CreateTranslation(10.5, 20.25), scale = Matrix3x2F64.CreateScale(1.5) * translation, rotation = Matrix3x2F64.CreateRotation(0.3, new(100, 50));
        foreach (var count in (int[])[4, 12, 1000])
        {
            var points = CreatePoints(count, new(0, 0, 1000, 1000));
            var result = new PointF64[count];
            var result32 = new PointF32[count];
            foreach (var (name, matrix) in ((string, Matrix3x2F64)[])[("Translate", translation), ("Scale", scale), ("Rotate", rotation)])
            {
                yield return ($"{name} {count} F64", () => Transform(matrix, points, result));
                yield return ($"{name} {count} F32", () => Transform(matrix, points, result32));
            }
            yield return ($"Bounds {count}", () => GetBounds(points));
        }

        var colors8 = new ColorRgba8[1000];
        var colors = new Color[1000];
        new Random(1).NextBytes(MemoryMarshal.AsBytes(colors8.AsSpan()));
        Color.FromSrgb(colors8, colors);
        yield return ("Colors from sRGB", () => FromSrgb(colors8, colors));
        yield return ("Colors to sRGB", () => ToSrgb(colors, colors8));
    }

    private static double Flatten(GeometryPath path)
    {
        var sink = new SumSink();
        PathFlattener.Flatten(path, s_translation, PathFlattener.DefaultTolerance, ref sink);
        return sink.Sum;
    }

    private static double Stroke(GeometryPath path, in Stroke stroke)
    {
        var sink = new SumSink();
        PathStroker.Stroke(path, stroke, s_translation, PathFlattener.DefaultTolerance, ref sink);
        return sink.Sum;
    }

    private static double Stroke(GeometryPath path, in Stroke stroke, RectF64 view)
    {
        var sink = new SumSink();
        PathStroker.Stroke(path, stroke, s_translation, PathFlattener.DefaultTolerance, view, ref sink);
        return sink.Sum;
    }

    private static double Contains(GeometryPath path, PointF64[] points)
    {
        var count = 0;
        foreach (var point in points)
        {
            count += path.Contains(point, FillRule.NonZero) ? 1 : 0;
        }
        return count;
    }

    private static double StrokeContains(GeometryPath path, PointF64[] points)
    {
        var count = 0;
        foreach (var point in points)
        {
            count += path.StrokeContains(point, new(5)) ? 1 : 0;
        }
        return count;
    }

    private static double GetPoints(PathMeasure measure)
    {
        var sum = 0.0;
        for (var i = 0; i < 16; i++)
        {
            measure.TryGetPoint(measure.Length * (i + 0.5) / 16, out var point, out _);
            sum += point.X;
        }
        return sum;
    }

    // Many times, because one call is too short for a delegate.
    private static double Transform(in Matrix3x2F64 matrix, PointF64[] points, PointF64[] result)
    {
        for (var i = 0; i < 100; i++)
        {
            matrix.Transform(points, result);
        }
        return result[0].X;
    }

    private static double Transform(in Matrix3x2F64 matrix, PointF64[] points, PointF32[] result)
    {
        for (var i = 0; i < 100; i++)
        {
            matrix.Transform(points, result);
        }
        return result[0].X;
    }

    private static double GetBounds(PointF64[] points)
    {
        var sum = 0.0;
        for (var i = 0; i < 100; i++)
        {
            sum += RectF64.FromPoints(points).Left;
        }
        return sum;
    }

    private static double FromSrgb(ColorRgba8[] colors, Color[] result)
    {
        Color.FromSrgb(colors, result);
        return result[0].R;
    }

    // The colors stay the same: the way there and back is exact.
    private static double ToSrgb(Color[] colors, ColorRgba8[] result)
    {
        Color.ToSrgb(colors, result);
        return result[0].R;
    }

    private static PointF64[] CreatePoints(int count, RectF64 bounds)
    {
        var random = new Random(1);
        return [.. Enumerable.Range(0, count).Select(_ => bounds.TopLeft + new SizeF64(random.NextDouble() * bounds.Width, random.NextDouble() * bounds.Height))];
    }

    private static GeometryPath Round(GeometryPath path)
    {
        var builder = new PathBuilder();
        var points = Array.ConvertAll(path.Points.ToArray(), p => new PointF64(Math.Round(p.X, 2), Math.Round(p.Y, 2)));
        var i = 0;
        foreach (var verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.Move:
                    builder.MoveTo(points[i++]);
                    break;
                case PathVerb.Line:
                    builder.LineTo(points[i++]);
                    break;
                case PathVerb.Quadratic:
                    builder.QuadraticTo(points[i], points[i + 1]);
                    i += 2;
                    break;
                case PathVerb.Cubic:
                    builder.CubicTo(points[i], points[i + 1], points[i + 2]);
                    i += 3;
                    break;
                case PathVerb.Close:
                    builder.Close();
                    break;
            }
        }
        return builder.Build();
    }
}
