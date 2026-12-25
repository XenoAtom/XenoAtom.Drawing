using SkiaSharp;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>The cheapest sink that still needs all lines.</summary>
internal struct SumSink : ILineSink
{
    public double Sum;

    public void BeginContour(PointF64 start) => Sum += start.X;

    public void AddLines(scoped ReadOnlySpan<PointF64> points) => Sum += points[^1].X + points.Length;

    public void EndContour(bool isClosed)
    {
    }
}

internal static class PathData
{
    public static GeometryPath Create(string name) => name switch
    {
        "Line" => new PathBuilder().MoveTo(new(10, 10)).LineTo(new(300, 200)).Build(),
        "Rect" => new PathBuilder().AddRect(new(10, 10, 200, 100)).Build(),
        "RoundedRect" => new PathBuilder().AddRoundedRect(new(new(10, 10, 200, 100), 8)).Build(),
        "Circle" => new PathBuilder().AddEllipse(new(10, 10, 110, 110)).Build(),
        "Text13" => CreateText(13),
        "Text32" => CreateText(32),
        "Cubics" => CreateCubics(),
        "Polyline" => CreatePolyline(),
        "LargeChart" => CreateLargeChart(),
        "LargeMap" => CreateLargeMap(),
        "LargeCircle" => new PathBuilder().AddEllipse(new(0, 0, 200_000, 200_000)).Build(),
        _ => throw new ArgumentException($"There is no path {name}.", nameof(name)),
    };

    public static SKPath ToSkia(GeometryPath path)
    {
        using var result = new SKPathBuilder();
        var points = path.Points.ToArray().Select(p => new SKPoint((float)p.X, (float)p.Y)).ToArray();
        var i = 0;
        foreach (var verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.Move:
                    result.MoveTo(points[i++]);
                    break;
                case PathVerb.Line:
                    result.LineTo(points[i++]);
                    break;
                case PathVerb.Quadratic:
                    result.QuadTo(points[i], points[i + 1]);
                    i += 2;
                    break;
                case PathVerb.Cubic:
                    result.CubicTo(points[i], points[i + 1], points[i + 2]);
                    i += 3;
                    break;
                case PathVerb.Close:
                    result.Close();
                    break;
            }
        }
        return result.Detach();
    }

    // 100,000 points, one every two pixels.
    private static GeometryPath CreateLargeChart()
    {
        var random = new Random(1);
        var builder = new PathBuilder().MoveTo(new(0, 500));
        for (var i = 1; i < 100_000; i++)
        {
            builder.LineTo(new(i * 2, random.Next(400, 600)));
        }
        return builder.Build();
    }

    // 2000 closed contours of 20 curves, spread over 20,000 × 20,000 pixels.
    private static GeometryPath CreateLargeMap()
    {
        var random = new Random(1);
        var builder = new PathBuilder();
        for (var i = 0; i < 2000; i++)
        {
            var corner = new PointF64(random.Next(20_000), random.Next(20_000));
            builder.MoveTo(corner);
            for (var j = 0; j < 20; j++)
            {
                builder.CubicTo(Next(), Next(), Next());
            }
            builder.Close();

            PointF64 Next() => corner + new SizeF64(random.Next(200), random.Next(200));
        }
        return builder.Build();
    }

    // 1000 curves in a box of 300 pixels.
    private static GeometryPath CreateCubics()
    {
        var random = new Random(1);
        var builder = new PathBuilder().MoveTo(Next());
        for (var i = 0; i < 1000; i++)
        {
            builder.CubicTo(Next(), Next(), Next());
        }
        return builder.Build();

        PointF64 Next() => new(random.NextDouble() * 300, random.NextDouble() * 300);
    }

    // A chart with 10,000 lines.
    private static GeometryPath CreatePolyline()
    {
        var random = new Random(1);
        var y = 500.0;
        var builder = new PathBuilder().MoveTo(new(0, y));
        for (var i = 1; i <= 10_000; i++)
        {
            y += random.NextDouble() * 20 - 10;
            builder.LineTo(new(i * 2, y));
        }
        return builder.Build();
    }

    // The glyphs of the default font of the system, one after the other.
    private static GeometryPath CreateText(float size)
    {
        using var font = new SKFont(SKTypeface.Default, size) { Hinting = SKFontHinting.None, Subpixel = true };
        var builder = new PathBuilder();
        var points = new SKPoint[4];
        var x = 0f;
        foreach (var glyph in font.GetGlyphs("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789&@?!$%(){}[]"))
        {
            using var outline = font.GetGlyphPath(glyph);
            if (outline is not null)
            {
                AddOutline(outline);
            }
            x += size;
        }
        return builder.Build();

        void AddOutline(SKPath outline)
        {
            using var iterator = outline.CreateRawIterator();
            for (var verb = iterator.Next(points); verb != SKPathVerb.Done; verb = iterator.Next(points))
            {
                _ = verb switch
                {
                    SKPathVerb.Move => builder.MoveTo(Point(0)),
                    SKPathVerb.Line => builder.LineTo(Point(1)),
                    SKPathVerb.Quad => builder.QuadraticTo(Point(1), Point(2)),
                    SKPathVerb.Cubic => builder.CubicTo(Point(1), Point(2), Point(3)),
                    SKPathVerb.Close => builder.Close(),
                    _ => throw new NotSupportedException($"{verb}"),
                };
            }
        }

        PointF64 Point(int index) => new(points[index].X + x, points[index].Y);
    }
}
