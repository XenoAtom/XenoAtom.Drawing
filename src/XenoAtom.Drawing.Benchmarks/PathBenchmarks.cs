using System.Globalization;
using System.Text.RegularExpressions;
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

    /// <summary>As programs call it. Its tolerance is a quarter of a pixel then.</summary>
    [Benchmark]
    public bool Skia()
    {
        _skiaOutline.Reset();
        return _skiaPaint.GetFillPath(_skiaPath, _skiaOutline);
    }

    /// <summary>With a scale that gives it our tolerance.</summary>
    [Benchmark]
    public bool SkiaWithOurTolerance()
    {
        _skiaOutline.Reset();
        return _skiaPaint.GetFillPath(_skiaPath, _skiaOutline, (float)(0.25 / PathFlattener.DefaultTolerance));
    }
}

/// <summary>Makes the outline of large drawings, all of it and only for a view of 2000 × 1000 pixels in its middle.</summary>
public class StrokeViewBenchmarks
{
    private GeometryPath _path = GeometryPath.Empty;
    private Stroke _stroke;
    private RectF64 _view;

    [Params("LargeChart", "LargeMap", "LargeCircle")]
    public string Path { get; set; } = "";

    [Params("Solid", "Dashed")]
    public string Style { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        _path = PathData.Create(Path);

        // With shorter dashes, the chart has so many that it is solid without a view.
        _stroke = Style == "Solid" ? new(2) : new(2) { Dashes = [40, 20] };
        var center = Path == "LargeCircle" ? new PointF64(_path.Bounds.Left, _path.Bounds.Center.Y) : _path.Bounds.Center;
        _view = new RectF64(center - new SizeF64(1000, 500), new SizeF64(2000, 1000));
    }

    [Benchmark(Baseline = true)]
    public double Everything()
    {
        var sink = new SumSink();
        PathStroker.Stroke(_path, _stroke, Matrix3x2F64.Identity, PathFlattener.DefaultTolerance, ref sink);
        return sink.Sum;
    }

    [Benchmark]
    public double View()
    {
        var sink = new SumSink();
        PathStroker.Stroke(_path, _stroke, Matrix3x2F64.Identity, PathFlattener.DefaultTolerance, _view, ref sink);
        return sink.Sum;
    }
}

/// <summary>Reads and writes the path data of SVG. The numbers have two decimals, as in most files.</summary>
public class SvgPathBenchmarks
{
    private GeometryPath _path = GeometryPath.Empty;
    private SKPath _skiaPath = new();
    private string _text = "";

    [Params("Icon", "Text32", "Cubics", "Polyline")]
    public string Path { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        _text = Path == "Icon" ? "M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20zm1 15h-2v-6h2zm0-8h-2V7h2z" : WithTwoDecimals(PathData.Create(Path));
        _path = GeometryPath.Parse(_text);
        _skiaPath = PathData.ToSkia(_path);
    }

    [Benchmark(Baseline = true)]
    public GeometryPath Parse() => GeometryPath.Parse(_text);

    [Benchmark]
    public void SkiaParse() => SKPath.ParseSvgPathData(_text)!.Dispose();

    [Benchmark]
    public string Write() => _path.ToSvgString();

    [Benchmark]
    public string SkiaWrite() => _skiaPath.ToSvgPathData();

    private static string WithTwoDecimals(GeometryPath path)
        => Regex.Replace(path.ToSvgString(), @"[-+.\dE]+", number => double.Parse(number.ValueSpan, CultureInfo.InvariantCulture).ToString("0.##", CultureInfo.InvariantCulture));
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

    [Benchmark(OperationsPerInvoke = PointCount)]
    public int StrokeContains()
    {
        var count = 0;
        var stroke = new Stroke(5);
        foreach (var point in _points)
        {
            count += _path.StrokeContains(point, stroke) ? 1 : 0;
        }
        return count;
    }

    // Skia has no method for it: this makes the whole outline once for each point.
    [Benchmark]
    public bool SkiaStroke()
    {
        using var paint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 5 };
        using var outline = paint.GetFillPath(_skiaPath);
        return outline.Contains((float)_points[0].X, (float)_points[0].Y);
    }
}
