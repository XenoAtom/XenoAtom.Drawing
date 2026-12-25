using BenchmarkDotNet.Attributes;
using XenoAtom.Drawing.Benchmarks.Rendering;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>What the CPU does for a frame before the GPU gets it, for a scene in which nothing changed: its tiles are there already.</summary>
public class FrameBenchmarks
{
    private readonly RecorderCanvas _canvas = new();
    private readonly TileCache _cache = new(new());
    private FrameBuilder _builder = null!;

    [Params("Dashboard", "List", "Icons", "Map", "Moving shapes", "Editor", "Page")]
    public string Scene { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        var scene = Scenes.Scene.CreateAll().First(scene => scene.Name == Scene);
        scene.Load(_canvas);
        scene.Draw(_canvas, default);
        _cache.ResetAtlas(1 << 14);
        _builder = new(_cache);
    }

    [Benchmark]
    public int Build()
    {
        if (_cache.BeginFrame())
        {
            _cache.Compact(int.MaxValue);
        }
        _builder.Build(_canvas.Recorder.Content, Matrix3x2F64.Identity, new(0, 0, Scenes.Scene.Width, Scenes.Scene.Height), hasDepth: true);
        _cache.OnUploaded();
        _cache.OnAtlasWritten();
        return _builder.Instances.Count;
    }
}
