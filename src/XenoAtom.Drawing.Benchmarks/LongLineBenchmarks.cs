using BenchmarkDotNet.Attributes;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Text;
using XenoAtom.Drawing.Vulkan;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>What the CPU does for a frame with one line of text that is much longer than the window, as in a log file or a minified script.</summary>
public class LongLineBenchmarks
{
    private readonly PictureRecorder _recorder = new();
    private readonly TileCache _cache = new(new());
    private FrameBuilder _builder = null!;

    [Params(1_000, 100_000)]
    public int Letters { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        builder.Append(string.Create(Letters, 0, static (text, _) =>
        {
            for (var i = 0; i < text.Length; i++)
            {
                text[i] = (char)('a' + i % 26);
            }
        }), new TextStyle(new Font(SceneText.Mono.Face, 14)));
        builder.Build().Draw(_recorder, new PointF64(0, 10));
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
        _builder.Build(_recorder.Content, Matrix3x2F64.Identity, new(0, 0, Scenes.Scene.Width, Scenes.Scene.Height), hasDepth: true);
        _cache.OnUploaded();
        _cache.OnAtlasWritten();
        return _builder.Instances.Count;
    }
}
