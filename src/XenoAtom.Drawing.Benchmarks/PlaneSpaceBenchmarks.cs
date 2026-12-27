// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>Measures <see cref="PlaneSpace.Build"/> for crossing planes and the worst case at the splitting limit.</summary>
[MemoryDiagnoser(displayGenColumns: false)]
public class PlaneSpaceBenchmarks
{
    private readonly PlaneSpace _tenSpace = new();
    private readonly PlaneSpace _crossing256Space = new();
    private readonly PlaneSpace _pairwise129Space = new();
    private readonly RectF64 _target = new(0, 0, 800, 600);
    private readonly RectF64 _strip = new(0, 0, 256, 1);

    [GlobalSetup]
    public void Setup()
    {
        var card = new RectF64(-150, -100, 150, 100);
        var perspective = Matrix4x4F64.CreatePerspective(800);
        var center = Matrix4x4F64.CreateTranslation(400, 300, 0);

        for (var i = 0; i < 10; i++)
        {
            var m = Matrix4x4F64.CreateRotation(Math.Cos(i), Math.Sin(i * 1.3), 0, 0.3 + i * 0.12)
                * Matrix4x4F64.CreateTranslation((i - 4.5) * 15, (i % 3 - 1) * 10, (i - 5) * 5)
                * perspective * center;
            _tenSpace.Add(i, card, m);
        }

        for (var i = 0; i < PlaneSpace.MaxSplitPlanes; i++)
        {
            var angle = (i + 1) * (Math.PI / 514);
            var m = Matrix4x4F64.CreateRotation(Math.Cos(i * 1.7), Math.Sin(i * 2.3), 0, angle)
                * Matrix4x4F64.CreateTranslation(400, 300, (i % 7) - 3);
            _crossing256Space.Add(i, new RectF64(-200, -150, 200, 150), m);
        }

        for (var i = 0; i < 129; i++)
        {
            var m = new Matrix4x4F64(
                1, 0, i, 0,
                0, 1, 0, 0,
                0, 0, 1, 0,
                0, 0, -(double)i * i, 1);
            _pairwise129Space.Add(i, _strip, m);
        }

        // Warm up internal buffers so measurements reflect steady-state Build time.
        _tenSpace.Build(_target);
        _crossing256Space.Build(_target);
        _pairwise129Space.Build(_strip);
    }

    [Benchmark]
    public int TenCrossingPlanes()
    {
        _tenSpace.Build(_target);
        return _tenSpace.Pieces.Length;
    }

    [Benchmark]
    public int WorstCase256Crossing()
    {
        _crossing256Space.Build(_target);
        return _crossing256Space.Pieces.Length;
    }

    [Benchmark]
    public int WorstCase129Pairwise()
    {
        _pairwise129Space.Build(_strip);
        return _pairwise129Space.Pieces.Length;
    }
}
