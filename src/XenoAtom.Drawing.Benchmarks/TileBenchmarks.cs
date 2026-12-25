using BenchmarkDotNet.Attributes;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>The work of the processor for a path that is new or that got another scale: its curves become lines, and the lines go into tiles.</summary>
[MemoryDiagnoser]
public class TileBenchmarks
{
    private readonly PathTiler _tiler = new();
    private readonly TileList _tiles = new();
    private (GeometryPath Path, Stroke? Stroke, Rect32 View)[] _shapes = [];

    // With a single kind of path, the profile of the JIT hides the cost of the code for the other kinds. The mix has all of them.
    [Params("Star48", "Star192", "Star768", "Circle", "Text32", "Cubics", "Polyline", "PolylineInPart", "DashesInPart", "Mix")]
    public string Path { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        string[] names = Path == "Mix" ? ["Star48", "Circle", "DashesInPart", "Text32", "Star768", "PolylineInPart"] : [Path];
        _shapes = Array.ConvertAll(names, CreateShape);
    }

    [Benchmark(Baseline = true)]
    public int Tile()
    {
        _tiles.Clear();
        foreach (ref readonly var shape in _shapes.AsSpan())
        {
            if (shape.Stroke is { } stroke)
            {
                _tiler.TryAdd(shape.Path, stroke, Matrix3x2F64.Identity, shape.View, _tiles, out _);
            }
            else
            {
                _tiler.TryAdd(shape.Path, FillRule.NonZero, Matrix3x2F64.Identity, shape.View, _tiles, out _);
            }
        }
        return _tiles.Tiles.Count;
    }

    [Benchmark]
    public double FlattenOnly()
    {
        var sink = new SumSink();
        foreach (ref readonly var shape in _shapes.AsSpan())
        {
            PathFlattener.Flatten(shape.Path, Matrix3x2F64.CreateTranslation(0.5, 0.25), PathFlattener.DefaultTolerance, ref sink);
        }
        return sink.Sum;
    }

    private static (GeometryPath Path, Stroke? Stroke, Rect32 View) CreateShape(string name) => (
        name.StartsWith("Star", StringComparison.Ordinal) ? CreateStar(name) : PathData.Create(name.Replace("InPart", "").Replace("Dashes", "Polyline")),
        name.StartsWith("Dashes", StringComparison.Ordinal) ? new Stroke(3) { Dashes = [12, 6] } : null,
        name.EndsWith("InPart", StringComparison.Ordinal) ? new(9000, 0, 11000, 1000) : new(0, -2000, 30000, 3000));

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
