using BenchmarkDotNet.Attributes;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>Frames of a video of 1920 × 1080 pixels, converted without a GPU by one thread.</summary>
[MemoryDiagnoser(displayGenColumns: false)]
[WideVectors]
public class VideoBenchmarks
{
    private static readonly Size32 s_size = new(1920, 1080);

    private readonly WritableBitmap _target = new(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
    private readonly WritableBitmap _floatTarget = new(s_size, BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
    private readonly VideoConverter _converter = new(s_size, default);
    private readonly VideoConverter _curveConverter = new(s_size, new() { Profile = ColorProfile.FromCicp(1, 1) });
    private readonly VideoConverter _converter10 = new(s_size, new() { BitDepth = 10, UsesUpperBits = true });
    private readonly VideoConverter _hdrConverter = new(s_size, new() { BitDepth = 10, UsesUpperBits = true, Matrix = VideoMatrix.Bt2020, ChromaPosition = ChromaPosition.TopLeft, Profile = ColorProfile.FromCicp(9, 16) });
    private readonly byte[] _planes = new byte[1920 * 1080 * 3];

    [GlobalSetup]
    public void Setup()
    {
        for (var i = 0; i < _planes.Length; i++)
        {
            _planes[i] = (byte)(64 + (i * 7 % 1920 + i / 1920 * 3) % 128);
        }
    }

    [Benchmark(Description = "NV12")]
    public void Nv12() => _converter.Convert(new VideoPlanes(_planes.AsSpan(0, 1920 * 1080), 1920, _planes.AsSpan(1920 * 1080), 1920), _target);

    [Benchmark(Description = "NV12 with the curve of BT.1886")]
    public void Nv12WithCurve() => _curveConverter.Convert(new VideoPlanes(_planes.AsSpan(0, 1920 * 1080), 1920, _planes.AsSpan(1920 * 1080), 1920), _target);

    [Benchmark(Description = "I420")]
    public void I420() => _converter.Convert(new VideoPlanes(_planes.AsSpan(0, 1920 * 1080), 1920, _planes.AsSpan(1920 * 1080), 960, _planes.AsSpan(1920 * 1080 * 5 / 4), 960), _target);

    [Benchmark(Description = "P010")]
    public void P010() => _converter10.Convert(new VideoPlanes(_planes.AsSpan(0, 1920 * 1080 * 2), 3840, _planes.AsSpan(1920 * 1080 * 2), 3840), _target);

    [Benchmark(Description = "P010 with PQ, to half floats")]
    public void Hdr() => _hdrConverter.Convert(new VideoPlanes(_planes.AsSpan(0, 1920 * 1080 * 2), 3840, _planes.AsSpan(1920 * 1080 * 2), 3840), _floatTarget);
}
