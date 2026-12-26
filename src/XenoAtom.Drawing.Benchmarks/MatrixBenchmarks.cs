using System.Numerics;
using BenchmarkDotNet.Attributes;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>What a renderer does with matrices. The time is the one of a single value.</summary>
public class MatrixBenchmarks
{
    private const int Count = 1000;
    private readonly Matrix3x2F64[] _matrices = new Matrix3x2F64[Count];
    private readonly Matrix3x2F64[] _result = new Matrix3x2F64[Count];
    private readonly Matrix3x2[] _numerics = new Matrix3x2[Count];
    private readonly Matrix3x2[] _numericsResult = new Matrix3x2[Count];
    private readonly Matrix4x4F64[] _matrices4x4 = new Matrix4x4F64[Count];
    private readonly Matrix4x4F64[] _result4x4 = new Matrix4x4F64[Count];
    private readonly Matrix4x4[] _numerics4x4 = new Matrix4x4[Count];
    private readonly Matrix4x4[] _numericsResult4x4 = new Matrix4x4[Count];
    private readonly PointF64[] _points = new PointF64[Count];
    private readonly PointF64[] _pointsResult = new PointF64[Count];
    private readonly RectF64[] _rects = new RectF64[Count];
    private readonly RectF64[] _rectsResult = new RectF64[Count];
    private readonly Matrix3x2F64 _rotation = Matrix3x2F64.CreateRotation(0.3, new(100, 50));
    private readonly Matrix4x4F64 _perspective = Matrix4x4F64.CreateRotationY(0.4) * Matrix4x4F64.CreatePerspective(800, new(400, 300));

    [GlobalSetup]
    public void Setup()
    {
        var random = new Random(1);
        for (var i = 0; i < Count; i++)
        {
            _matrices[i] = Matrix3x2F64.CreateRotation(random.NextDouble() * 6) * Matrix3x2F64.CreateTranslation(random.NextDouble() * 1000, random.NextDouble() * 1000);
            _numerics[i] = (Matrix3x2)(Matrix3x2F32)_matrices[i];
            _matrices4x4[i] = Matrix4x4F64.CreateRotation(random.NextDouble() * 2 - 1, random.NextDouble() * 2 - 1, random.NextDouble() * 2 - 1, random.NextDouble() * 6)
                * Matrix4x4F64.CreateTranslation(random.NextDouble() * 1000, random.NextDouble() * 1000, random.NextDouble() * 200 - 100)
                * Matrix4x4F64.CreatePerspective(400 + random.NextDouble() * 1200);
            _numerics4x4[i] = (Matrix4x4)_matrices4x4[i];
            _points[i] = new(random.NextDouble() * 1000, random.NextDouble() * 1000);
            _rects[i] = RectF64.FromSize(random.NextDouble() * 1500, random.NextDouble() * 1000, random.NextDouble() * 300, random.NextDouble() * 100);
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void Multiply()
    {
        Matrix3x2F64[] matrices = _matrices, result = _result;
        var parent = _rotation;
        for (var i = 0; i < matrices.Length && i < result.Length; i++)
        {
            result[i] = matrices[i] * parent;
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void MultiplyNumerics()
    {
        Matrix3x2[] matrices = _numerics, result = _numericsResult;
        var parent = (Matrix3x2)(Matrix3x2F32)_rotation;
        for (var i = 0; i < matrices.Length && i < result.Length; i++)
        {
            result[i] = matrices[i] * parent;
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void Invert()
    {
        Matrix3x2F64[] matrices = _matrices, result = _result;
        for (var i = 0; i < matrices.Length && i < result.Length; i++)
        {
            matrices[i].TryInvert(out result[i]);
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void InvertNumerics()
    {
        Matrix3x2[] matrices = _numerics, result = _numericsResult;
        for (var i = 0; i < matrices.Length && i < result.Length; i++)
        {
            Matrix3x2.Invert(matrices[i], out result[i]);
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void TransformPoints()
    {
        PointF64[] points = _points, result = _pointsResult;
        var matrix = _rotation;
        for (var i = 0; i < points.Length && i < result.Length; i++)
        {
            result[i] = matrix.Transform(points[i]);
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void TransformBounds()
    {
        RectF64[] rects = _rects, result = _rectsResult;
        var matrix = _rotation;
        for (var i = 0; i < rects.Length && i < result.Length; i++)
        {
            result[i] = matrix.TransformBounds(rects[i]);
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public int CountTranslations()
    {
        var count = 0;
        foreach (ref readonly var matrix in _matrices.AsSpan())
        {
            count += matrix.IsTranslation ? 1 : 0;
        }
        return count;
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void Multiply4x4()
    {
        Matrix4x4F64[] matrices = _matrices4x4, result = _result4x4;
        var parent = _perspective;
        for (var i = 0; i < matrices.Length && i < result.Length; i++)
        {
            result[i] = matrices[i] * parent;
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void Multiply4x4Numerics()
    {
        Matrix4x4[] matrices = _numerics4x4, result = _numericsResult4x4;
        var parent = (Matrix4x4)_perspective;
        for (var i = 0; i < matrices.Length && i < result.Length; i++)
        {
            result[i] = matrices[i] * parent;
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void Invert4x4()
    {
        Matrix4x4F64[] matrices = _matrices4x4, result = _result4x4;
        for (var i = 0; i < matrices.Length && i < result.Length; i++)
        {
            matrices[i].TryInvert(out result[i]);
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void Invert4x4Numerics()
    {
        Matrix4x4[] matrices = _numerics4x4, result = _numericsResult4x4;
        for (var i = 0; i < matrices.Length && i < result.Length; i++)
        {
            Matrix4x4.Invert(matrices[i], out result[i]);
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public double TransformPoints4x4()
    {
        PointF64[] points = _points;
        var matrix = _perspective;
        var sum = 0.0;
        for (var i = 0; i < points.Length; i++)
        {
            var (x, y, z, w) = matrix.Transform(points[i]);
            sum += x + y + z + w;
        }
        return sum;
    }
}
