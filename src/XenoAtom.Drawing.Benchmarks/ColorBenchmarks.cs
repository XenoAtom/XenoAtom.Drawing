using BenchmarkDotNet.Attributes;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>Colors in loops over many. The time is the one of a single color.</summary>
[WideVectors]
public class ColorBenchmarks
{
    private const int Count = 1000;

    private readonly ColorRgba8[] _colors8 = new ColorRgba8[Count];
    private readonly Color[] _colors = new Color[Count];
    private readonly Color[] _result = new Color[Count];
    private readonly ColorRgba8[] _result8 = new ColorRgba8[Count];

    [GlobalSetup]
    public void Setup()
    {
        new Random(1).NextBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(_colors8.AsSpan()));
        Color.FromSrgb(_colors8, _colors);
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void FromSrgb() => Color.FromSrgb(_colors8, _result);

    [Benchmark(OperationsPerInvoke = Count)]
    public void FromSrgbOneByOne()
    {
        var colors = _colors8;
        var result = _result;
        for (var i = 0; i < colors.Length && i < result.Length; i++)
        {
            result[i] = colors[i];
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void ToSrgb() => Color.ToSrgb(_colors, _result8);

    [Benchmark(OperationsPerInvoke = Count)]
    public void ToSrgbOneByOne()
    {
        var colors = _colors;
        var result = _result8;
        for (var i = 0; i < colors.Length && i < result.Length; i++)
        {
            result[i] = (ColorRgba8)colors[i];
        }
    }

    /// <summary>What the curve costs without the tables. It rounds a few numbers to the wrong side.</summary>
    [Benchmark(OperationsPerInvoke = Count)]
    public void ToSrgbWithPow()
    {
        var colors = _colors;
        var result = _result8;
        for (var i = 0; i < colors.Length && i < result.Length; i++)
        {
            var color = colors[i];
            result[i] = new(Encode(color.R), Encode(color.G), Encode(color.B), (byte)(color.A * 255 + 0.5f));
        }

        static byte Encode(float value) => (byte)(255 * (value <= 0.0031308f ? value * 12.92f : 1.055f * MathF.Pow(value, 1 / 2.4f) - 0.055f) + 0.5f);
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public void Lerp() => Lerp(ColorInterpolation.Linear);

    [Benchmark(OperationsPerInvoke = Count)]
    public void LerpSrgb() => Lerp(ColorInterpolation.EncodedSrgb);

    [Benchmark(OperationsPerInvoke = Count)]
    public void LerpOklab() => Lerp(ColorInterpolation.Oklab);

    private void Lerp(ColorInterpolation interpolation)
    {
        var colors = _colors;
        var result = _result;
        for (var i = 1; i < colors.Length && i < result.Length; i++)
        {
            result[i] = Color.Lerp(colors[i - 1], colors[i], 0.3f, interpolation);
        }
    }
}
