using BenchmarkDotNet.Attributes;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>What a renderer asks about rectangles. The time is the one of a single rectangle.</summary>
public class RectBenchmarks
{
    private const int Count = 1000;
    private readonly RectF64[] _rects = new RectF64[Count];
    private readonly RectF64[] _result = new RectF64[Count];
    private readonly Rect32[] _pixels = new Rect32[Count];
    private readonly RoundedRectF64[] _rounded = new RoundedRectF64[Count];
    private readonly RectF64 _clip = new(200, 200, 1200, 900);

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(1);
        for (var i = 0; i < Count; i++)
        {
            _rects[i] = RectF64.FromSize(random.NextDouble() * 1500, random.NextDouble() * 1000, random.NextDouble() * 300, random.NextDouble() * 100);
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void Clip()
    {
        RectF64[] rects = _rects, result = _result;
        var clip = _clip;
        for (var i = 0; i < rects.Length && i < result.Length; i++)
        {
            result[i] = RectF64.Intersect(rects[i], clip);
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public int CountVisible()
    {
        var clip = _clip;
        var count = 0;
        foreach (var rect in _rects)
        {
            count += rect.IntersectsWith(clip) ? 1 : 0;
        }
        return count;
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public int CountHits()
    {
        var point = new PointF64(700, 500);
        var count = 0;
        foreach (var rect in _rects)
        {
            count += rect.Contains(point) ? 1 : 0;
        }
        return count;
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public RectF64 UnionOfAll()
    {
        var bounds = RectF64.Empty;
        foreach (var rect in _rects)
        {
            bounds = RectF64.Union(bounds, rect);
        }
        return bounds;
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void RoundOut()
    {
        var rects = _rects;
        var result = _pixels;
        for (var i = 0; i < rects.Length && i < result.Length; i++)
        {
            result[i] = rects[i].RoundOut();
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void RoundCorners()
    {
        var rects = _rects;
        var result = _rounded;
        for (var i = 0; i < rects.Length && i < result.Length; i++)
        {
            result[i] = new(rects[i], 8);
        }
    }
}
