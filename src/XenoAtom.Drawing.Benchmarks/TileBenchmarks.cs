using BenchmarkDotNet.Attributes;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>The work of the processor for a path that is new or that got another scale: its curves become lines, and the lines go into tiles.</summary>
[MemoryDiagnoser]
public class TileBenchmarks
{
    private readonly PathTiler _tiler = new();
    private readonly TileList _tiles = new();
    private GeometryPath _path = GeometryPath.Empty;
    private Stroke? _stroke;
    private Rect32 _view;

    [Params("Star48", "Star192", "Star768", "Circle", "Text32", "Cubics", "Polyline", "PolylineInPart", "DashesInPart")]
    public string Path { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        _path = Path.StartsWith("Star", StringComparison.Ordinal) ? CreateStar(Path) : PathData.Create(Path.Replace("InPart", "").Replace("Dashes", "Polyline"));
        _stroke = Path.StartsWith("Dashes", StringComparison.Ordinal) ? new Stroke(3) { Dashes = [12, 6] } : null;
        _view = Path.EndsWith("InPart", StringComparison.Ordinal) ? new(9000, 0, 11000, 1000) : new(0, -2000, 30000, 3000);
    }

    [Benchmark(Baseline = true)]
    public int Tile()
    {
        _tiles.Clear();
        if (_stroke is { } stroke)
        {
            _tiler.TryAdd(_path, stroke, Matrix3x2F64.Identity, _view, _tiles, out _);
        }
        else
        {
            _tiler.TryAdd(_path, FillRule.NonZero, Matrix3x2F64.Identity, _view, _tiles, out _);
        }
        return _tiles.Tiles.Count;
    }

    [Benchmark]
    public double FlattenOnly()
    {
        var sink = new SumSink();
        PathFlattener.Flatten(_path, Matrix3x2F64.CreateTranslation(0.5, 0.25), PathFlattener.DefaultTolerance, ref sink);
        return sink.Sum;
    }

    // 48 lines around a center.
    private static GeometryPath CreateStar(string name)
    {
        var radius = int.Parse(name.AsSpan(4), System.Globalization.CultureInfo.InvariantCulture) / 2.0 - 1;
        var points = new PointF64[48];
        for (var i = 0; i < points.Length; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.Tau / points.Length);
            var distance = i % 2 == 0 ? radius : radius * 0.6;
            points[i] = new(radius + 1.3 + cos * distance, radius + 1.7 + sin * distance);
        }
        return new PathBuilder().AddPolygon(points).Build();
    }
}
