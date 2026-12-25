using System.Numerics;
using BenchmarkDotNet.Attributes;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>Points in loops over arrays. The time is the one of a single point.</summary>
public class PointBenchmarks
{
    private const int Count = 1000;
    private readonly PointF64[] _from = new PointF64[Count];
    private readonly PointF64[] _to = new PointF64[Count];
    private readonly PointF64[] _result = new PointF64[Count];
    private readonly PointF32[] _from32 = new PointF32[Count];
    private readonly PointF32[] _to32 = new PointF32[Count];
    private readonly PointF32[] _result32 = new PointF32[Count];
    private readonly Vector2[] _fromVector = new Vector2[Count];
    private readonly Vector2[] _toVector = new Vector2[Count];
    private readonly Vector2[] _resultVector = new Vector2[Count];

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(1);
        for (var i = 0; i < Count; i++)
        {
            _from[i] = new(random.NextDouble() * 1000, random.NextDouble() * 1000);
            _to[i] = new(random.NextDouble() * 1000, random.NextDouble() * 1000);
            (_from32[i], _to32[i]) = ((PointF32)_from[i], (PointF32)_to[i]);
            (_fromVector[i], _toVector[i]) = ((Vector2)_from32[i], (Vector2)_to32[i]);
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void LerpF64()
    {
        PointF64[] from = _from, to = _to, result = _result;
        for (var i = 0; i < from.Length && i < to.Length && i < result.Length; i++)
        {
            result[i] = PointF64.Lerp(from[i], to[i], 0.25);
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void LerpF32()
    {
        PointF32[] from = _from32, to = _to32, result = _result32;
        for (var i = 0; i < from.Length && i < to.Length && i < result.Length; i++)
        {
            result[i] = PointF32.Lerp(from[i], to[i], 0.25f);
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void LerpVector2()
    {
        Vector2[] from = _fromVector, to = _toVector, result = _resultVector;
        for (var i = 0; i < from.Length && i < to.Length && i < result.Length; i++)
        {
            result[i] = Vector2.Lerp(from[i], to[i], 0.25f);
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public double LengthOfPolyline()
    {
        var points = _from;
        var length = 0.0;
        for (var i = 1; i < points.Length; i++)
        {
            length += PointF64.Distance(points[i - 1], points[i]);
        }
        return length;
    }
}
