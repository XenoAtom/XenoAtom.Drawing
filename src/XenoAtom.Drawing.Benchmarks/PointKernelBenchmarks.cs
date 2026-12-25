using BenchmarkDotNet.Attributes;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>Many points at once: a short path, and a long one. The time is the one of all points.</summary>
[WideVectors]
public class PointKernelBenchmarks
{
    private readonly Matrix3x2F64 _translation = Matrix3x2F64.CreateTranslation(10.5, 20.25);
    private readonly Matrix3x2F64 _scale = Matrix3x2F64.CreateScale(1.5) * Matrix3x2F64.CreateTranslation(10.5, 20.25);
    private readonly Matrix3x2F64 _rotation = Matrix3x2F64.CreateRotation(0.3, new(100, 50));
    private PointF64[] _points = [];
    private PointF64[] _result = [];
    private PointF32[] _result32 = [];

    [Params(12, 1000)]
    public int Count { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(1);
        _points = Enumerable.Range(0, Count).Select(_ => new PointF64(random.NextDouble() * 1000, random.NextDouble() * 1000)).ToArray();
        _result = new PointF64[Count];
        _result32 = new PointF32[Count];
    }

    [Benchmark]
    public void Translate() => _translation.Transform(_points, _result);

    [Benchmark]
    public void Scale() => _scale.Transform(_points, _result);

    [Benchmark]
    public void Rotate() => _rotation.Transform(_points, _result);

    [Benchmark]
    public void RotateOneByOne()
    {
        PointF64[] points = _points, result = _result;
        var matrix = _rotation;
        for (var i = 0; i < points.Length && i < result.Length; i++)
        {
            result[i] = matrix.Transform(points[i]);
        }
    }

    [Benchmark]
    public void TranslateToF32() => _translation.Transform(_points, _result32);

    [Benchmark]
    public void ScaleToF32() => _scale.Transform(_points, _result32);

    [Benchmark]
    public void RotateToF32() => _rotation.Transform(_points, _result32);

    [Benchmark]
    public void RotateToF32OneByOne()
    {
        var points = _points;
        var result = _result32;
        var matrix = _rotation;
        for (var i = 0; i < points.Length && i < result.Length; i++)
        {
            result[i] = (PointF32)matrix.Transform(points[i]);
        }
    }

    [Benchmark]
    public RectF64 Bounds() => RectF64.FromPoints(_points);

    [Benchmark]
    public RectF64 BoundsOneByOne()
    {
        var points = _points;
        PointF64 min = points[0], max = points[0];
        foreach (var point in points)
        {
            min = PointF64.Min(min, point);
            max = PointF64.Max(max, point);
        }
        return new(min, max);
    }
}
