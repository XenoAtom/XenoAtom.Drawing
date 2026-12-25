using BenchmarkDotNet.Attributes;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>The work of the processor for a path that is new or that got another scale: its curves become lines, and the lines go into tiles.</summary>
[MemoryDiagnoser]
public class TileBenchmarks
{
    private readonly PathTiler _tiler = new();
    private readonly TileList _tiles = new();
    private (GeometryPath Path, Stroke? Stroke, Rect32 View)[] _shapes = [];

    [Params("Star48", "Star192", "Star768", "Circle", "Text32", "Cubics", "Polyline", "PolylineInPart", "DashesInPart", "Mix")]
    public string Path { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        _shapes = Array.ConvertAll(Path == "Mix" ? TileShapes.Mix : [Path], TileShapes.Create);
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
}
