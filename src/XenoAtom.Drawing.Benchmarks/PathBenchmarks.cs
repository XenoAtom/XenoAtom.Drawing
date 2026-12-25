using BenchmarkDotNet.Attributes;
using SkiaSharp;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>The curves of a path become lines. Skia has no method for it, but its measure does the same work to find a length.</summary>
public class FlattenBenchmarks
{
    private GeometryPath _path = GeometryPath.Empty;
    private SKPath _skiaPath = new();

    [Params("Text13", "Text32", "Circle", "Cubics", "Polyline")]
    public string Path { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        _path = PathData.Create(Path);
        _skiaPath = PathData.ToSkia(_path);
    }

    [Benchmark(Baseline = true)]
    public double Flatten()
    {
        var sink = new SumSink();
        PathFlattener.Flatten(_path, Matrix3x2F64.CreateTranslation(0.5, 0.25), PathFlattener.DefaultTolerance, ref sink);
        return sink.Sum;
    }

    /// <summary>Its tolerance is half a pixel, divided by the scale.</summary>
    [Benchmark]
    public float SkiaMeasure()
    {
        using var measure = new SKPathMeasure(_skiaPath, false, (float)(0.5 / PathFlattener.DefaultTolerance));
        var length = 0f;
        do
        {
            length += measure.Length;
        }
        while (measure.NextContour());
        return length;
    }
}

/// <summary>The outline of a stroke. Skia makes quadratic curves, which still have to become lines.</summary>
public class StrokeBenchmarks
{
    private readonly SKPathBuilder _skiaOutline = new();
    private readonly SKPaint _skiaPaint = new() { Style = SKPaintStyle.Stroke, StrokeMiter = 4 };
    private GeometryPath _path = GeometryPath.Empty;
    private SKPath _skiaPath = new();
    private Stroke _stroke;

    [Params("Line", "Rect", "RoundedRect", "Circle", "Text32", "Cubics", "Polyline")]
    public string Path { get; set; } = "";

    [Params("Thin", "Round", "Dashed")]
    public string Style { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        _path = PathData.Create(Path);
        _skiaPath = PathData.ToSkia(_path);
        _stroke = Style switch
        {
            "Thin" => new(1),
            "Round" => new(4) { Join = LineJoin.Round, Cap = LineCap.Round },
            _ => new(2) { Dashes = [4, 2] },
        };
        _skiaPaint.StrokeWidth = (float)_stroke.Width;
        _skiaPaint.StrokeJoin = Style == "Round" ? SKStrokeJoin.Round : SKStrokeJoin.Miter;
        _skiaPaint.StrokeCap = Style == "Round" ? SKStrokeCap.Round : SKStrokeCap.Butt;
        _skiaPaint.PathEffect = Style == "Dashed" ? SKPathEffect.CreateDash([4, 2], 0) : null;
    }

    [Benchmark(Baseline = true)]
    public double Stroke()
    {
        var sink = new SumSink();
        PathStroker.Stroke(_path, _stroke, Matrix3x2F64.CreateTranslation(0.5, 0.25), PathFlattener.DefaultTolerance, ref sink);
        return sink.Sum;
    }

    [Benchmark]
    public bool Skia()
    {
        _skiaOutline.Reset();
        return _skiaPaint.GetFillPath(_skiaPath, _skiaOutline);
    }
}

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

/// <summary>Finds out for 256 points, spread over the bounds, whether they are inside. SkiaSharp does the same.</summary>
public class HitTestBenchmarks
{
    private const int PointCount = 256;
    private readonly PointF64[] _points = new PointF64[PointCount];
    private GeometryPath _path = GeometryPath.Empty;
    private SKPath _skiaPath = new();

    [Params("Rect", "Circle", "Text32", "Cubics", "Polyline")]
    public string Path { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        _path = PathData.Create(Path);
        _skiaPath = PathData.ToSkia(_path);
        var random = new Random(1);
        var bounds = _path.Bounds;
        for (var i = 0; i < PointCount; i++)
        {
            _points[i] = bounds.TopLeft + new SizeF64(random.NextDouble() * bounds.Width, random.NextDouble() * bounds.Height);
        }
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = PointCount)]
    public int Contains()
    {
        var count = 0;
        foreach (var point in _points)
        {
            count += _path.Contains(point, FillRule.NonZero) ? 1 : 0;
        }
        return count;
    }

    [Benchmark(OperationsPerInvoke = PointCount)]
    public int Skia()
    {
        var count = 0;
        foreach (var point in _points)
        {
            count += _skiaPath.Contains((float)point.X, (float)point.Y) ? 1 : 0;
        }
        return count;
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
