using BenchmarkDotNet.Attributes;
using XenoAtom.Drawing.Benchmarks.Scenes;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>The search for the images that a page shows, for the window and one more below it.</summary>
[MemoryDiagnoser(displayGenColumns: false)]
public class VisibleImagesBenchmarks
{
    private readonly RecorderCanvas _canvas = new();
    private readonly VisibleImages _images = new();
    private Rect32 _pixels;

    // Dashboard has no image at all.
    [Params("Web shop", "Page", "Dashboard")]
    public string Scene { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        var scene = Scenes.Scene.CreateAll().First(scene => scene.Name == Scene);
        scene.Load(_canvas);
        scene.Draw(_canvas, default);
        _pixels = new(0, 0, Scenes.Scene.Width, 2 * Scenes.Scene.Height);
        Console.WriteLine($"{Scene}: {Find()} images");
    }

    [Benchmark]
    public int Find()
    {
        _images.Update(_canvas.Recorder, default, _pixels);
        return _images.Items.Length;
    }
}
