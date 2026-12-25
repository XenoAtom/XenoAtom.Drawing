using BenchmarkDotNet.Attributes;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Text;
using XenoAtom.Drawing.Vulkan;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>What 10,000 short texts cost that are made anew for each frame: what a run finds out once is never used a second time.</summary>
public class ShortRunBenchmarks
{
    private const int Count = 10_000;
    private readonly PictureRecorder _recorder = new();
    private readonly TileCache _cache = new(new());
    private FrameBuilder _builder = null!;
    private GlyphRun _run = null!;
    private PointF64[] _places = null!;

    [GlobalSetup]
    public void Setup()
    {
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        builder.Append("abcdefghij", new TextStyle(new Font(SceneText.Mono.Face, 14)));
        _run = builder.Build().Runs[0].Glyphs!;
        var random = new Random(1);
        _places = new PointF64[Count];
        foreach (ref var place in _places.AsSpan())
        {
            place = new(random.Next(Scenes.Scene.Width - 100), random.Next(20, Scenes.Scene.Height));
        }
        _cache.ResetAtlas(1 << 14);
        _builder = new(_cache);
    }

    [Benchmark]
    public int Record()
    {
        _recorder.Clear();
        foreach (var place in _places)
        {
            _recorder.DrawGlyphs(new GlyphRun(_run.Source, _run.Size, _run.Glyphs, _run.Positions), Colors.Black, Matrix3x2F64.CreateTranslation(place.X, place.Y));
        }
        return _recorder.Content.Commands.Length;
    }

    [Benchmark]
    public int RecordAndBuild()
    {
        Record();
        if (_cache.BeginFrame())
        {
            _cache.Compact(int.MaxValue);
        }
        _builder.Build(_recorder.Content, Matrix3x2F64.Identity, new(0, 0, Scenes.Scene.Width, Scenes.Scene.Height), hasDepth: true);
        _cache.OnUploaded();
        _cache.OnAtlasWritten();
        return _builder.Instances.Count;
    }
}
