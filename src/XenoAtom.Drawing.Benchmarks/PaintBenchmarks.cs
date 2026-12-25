using BenchmarkDotNet.Attributes;
using XenoAtom.Drawing.Vulkan;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>What the CPU does in a frame for 1000 rectangles, with each kind of paint.</summary>
[MinColumn]
public class PaintBenchmarks
{
    private const int Count = 1000;

    private readonly FrameBuilder _builder = new(new(new()));
    private readonly PictureRecorder _recorder = new();

    [Params("Color", "Two colors", "16 stops", "16 stops, two in turns")]
    public string Paint { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        var stops = Enumerable.Range(0, 16).Select(i => new GradientStop(i / 15.0, i % 2 == 0 ? Colors.Teal : Colors.Gold)).ToArray();
        Gradient first = new LinearGradient(new(0, 0), new(100, 0), stops), second = new LinearGradient(new(0, 0), new(0, 100), stops);
        Paint[] paints = Paint switch
        {
            "Color" => [Colors.Teal],
            "Two colors" => [new LinearGradient(new(0, 0), new(100, 0), Colors.Teal, Colors.Gold)],
            "16 stops" => [first],
            _ => [first, second],
        };
        for (var i = 0; i < Count; i++)
        {
            _recorder.FillRect(new(0, i, 100, i + 1), paints[i % paints.Length]);
        }
    }

    [Benchmark(OperationsPerInvoke = Count)]
    public int Build()
    {
        _builder.Build(_recorder.Content, Matrix3x2F64.Identity, new(0, 0, 100, Count), hasDepth: true);
        return _builder.Draws.Count;
    }
}
