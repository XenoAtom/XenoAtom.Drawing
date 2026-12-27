using BenchmarkDotNet.Attributes;
using XenoAtom.Drawing.Vulkan;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>What a new gradient costs: the object, as an animation creates it in each frame, and its pieces for one target.</summary>
[MemoryDiagnoser]
public class GradientPiecesBenchmarks
{
    private GradientStop[] _stops = [];

    [Params(2, 8, 256)]
    public int Stops { get; set; }

    [ParamsAllValues]
    public ColorSpace Interpolation { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        // Opaque colors, some of them dark. Every fourth one is transparent, so that the alpha changes with the color.
        var random = new Random(1);
        _stops = [.. Enumerable.Range(0, Stops).Select(i => new GradientStop(i / (Stops - 1.0), Color.FromEncodedSrgb(random.NextSingle(), random.NextSingle(), random.NextSingle(), i % 4 == 3 ? 0.5 : 1)))];
    }

    [Benchmark(Baseline = true)]
    public object Gradient() => Create();

    [Benchmark]
    public object Gradient_AndPiecesForLight() => new GradientPieces(Create(), BlendSpace.Linear);

    [Benchmark]
    public object Gradient_AndPiecesForSrgb() => new GradientPieces(Create(), BlendSpace.EncodedSrgb);

    private LinearGradient Create() => new(new(0, 0), new(100, 0), _stops) { Interpolation = Interpolation };
}

/// <summary>What fitting a new gradient costs when it stays in sRGB and when only its ends fit.</summary>
[MemoryDiagnoser]
public class GradientGamutBenchmarks
{
    private GradientStop[] _stops = [];

    [Params(ColorSpace.EncodedSrgb, ColorSpace.Oklab, ColorSpace.Oklch)]
    public ColorSpace Interpolation { get; set; }

    [Params(BlendSpace.Linear, BlendSpace.EncodedSrgb)]
    public BlendSpace BlendSpace { get; set; }

    [GlobalSetup]
    public void Setup() => _stops = Interpolation == ColorSpace.Oklch
        ? [new(0, Color.Parse("#1a1")), new(1, Color.Parse("#23f"))]
        : [new(0, Colors.SteelBlue), new(1, Colors.Gold)];

    [Benchmark(Baseline = true)]
    public object WithoutGamut() => new GradientPieces(new LinearGradient(default, new(100, 0), _stops) { Interpolation = Interpolation }, BlendSpace);

    [Benchmark]
    public object WithGamut() => new GradientPieces(new LinearGradient(default, new(100, 0), _stops)
    {
        Interpolation = Interpolation,
        Gamut = ColorSpace.EncodedSrgb,
    }, BlendSpace);
}

/// <summary>
/// What the CPU does in a frame with 1000 gradients of two colors. An animation that moves them creates each one again with the same colors, or also with
/// other ones, and a frame that shows the same as before has the old objects.
/// </summary>
[MemoryDiagnoser]
public class NewGradientsBenchmarks
{
    public enum Gradients
    {
        Old,
        NewWithTheSameColors,
        NewWithOtherColors,
    }

    public enum PiecesFor
    {
        Nothing,
        Light,
        Srgb,
    }

    private const int Count = 1000;

    private readonly FrameBuilder _builder = new(new(new()));
    private readonly PictureRecorder _recorder = new();
    private readonly GradientPiecesCache _cache = new();
    private readonly LinearGradient[] _gradients = new LinearGradient[Count];
    private int _frame;

    [ParamsAllValues]
    public Gradients Kind { get; set; }

    [ParamsAllValues]
    public PiecesFor Pieces { get; set; }

    [Benchmark(OperationsPerInvoke = Count)]
    public int Frame()
    {
        _recorder.Clear();
        _cache.BeginFrame();
        _frame++;
        var gradients = _gradients;
        Span<GradientStop> stops = [new(0, Colors.Teal), new(1, Colors.Gold)];
        for (var i = 0; i < gradients.Length; i++)
        {
            if (gradients[i] is null || Kind != Gradients.Old)
            {
                // Without other colors, 50 gradients have different ones.
                var number = Kind == Gradients.NewWithOtherColors ? _frame * Count + i : i % 50;
                stops[1] = new(1, Color.FromLinear((number & 255) / 255f, (number >> 8 & 255) / 255f, (number >> 16 & 255) / 255f));
                gradients[i] = new LinearGradient(new(_frame % 100, 0), new(_frame % 100 + 50, 0), stops);
            }
            if (Pieces != PiecesFor.Nothing)
            {
                _cache.GetPieces(gradients[i], Pieces == PiecesFor.Srgb ? BlendSpace.EncodedSrgb : BlendSpace.Linear);
            }
            _recorder.FillRect(new(0, i, 100, i + 1), gradients[i]);
        }
        _builder.Build(_recorder.Content, Matrix3x2F64.Identity, new(0, 0, 100, Count), hasDepth: true);
        return _builder.Draws.Count;
    }
}
