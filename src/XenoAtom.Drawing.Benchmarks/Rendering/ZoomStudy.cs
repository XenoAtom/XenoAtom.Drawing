using System.Diagnostics;
using System.Globalization;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Pages that grow and shrink with each frame, as below two fingers. No glyph has the size that it had before, so its image is made again for each frame, or it is drawn with
/// tiles like a path. The study answers whether text that zooms needs another way.
/// </summary>
internal static class ZoomStudy
{
    // How much larger a frame is than the one before: slow fingers, and fast ones.
    private static readonly double[] s_steps = [0.003, 0.02];

    private static readonly string[] s_names = ["Page", "Editor", "Web article"];

    // The page grows to this size, and shrinks back to its own one.
    private const double MaxScale = 4;

    // A turn that nobody sees. With it, no glyph is an image.
    private const double NoTurn = 1e-9;

    private const int WarmUpFrames = 30;
    private const int FrameCount = 240;

    // Without a GPU, a frame takes many times as long.
    private const int BitmapFrameCount = 90;

    public static void Run(string[] names)
    {
        var scenes = Scene.CreateAll().Where(scene => (names.Length == 0 ? s_names : names).Contains(scene.Name, StringComparer.OrdinalIgnoreCase)).ToArray();
        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine($"{device.Adapter.DeviceName}, {Scene.Width} × {Scene.Height}. Milliseconds of a frame: median / 95 % / the longest one.");
        Console.WriteLine("| Scene | A frame is larger by | Glyphs up to 64 pixels | With a GPU: the processor | With a GPU: the GPU | Without a GPU, one thread | Without a GPU, 8 threads |");
        Console.WriteLine("|---|--:|---|--:|--:|--:|--:|");
        foreach (var scene in scenes)
        {
            foreach (var isStill in new[] { true, false })
            {
                foreach (var hasImages in new[] { true, false })
                {
                    foreach (var step in isStill ? [0] : s_steps)
                    {
                        MeasureRow(device, scene, step, hasImages);
                    }
                }
            }
        }
    }

    private static void MeasureRow(GraphicsDevice device, Scene scene, double step, bool hasImages)
    {
        // A renderer of its own, so that none finds the images of the row before.
        using var gpu = new VulkanSceneRenderer(device, hasDepth: true);
        scene.Load(gpu.Canvas);
        var picture = (Picture)gpu.Canvas.CreatePicture(canvas => scene.Draw(canvas, default));

        var columns = new List<string> { Format(Measure(FrameCount, 5, index => gpu.Submit(picture, GetOptions(index)), gpu.Wait)) };
        var gpuTimes = new List<double>();
        Measure(FrameCount, 1, index => gpuTimes.Add(gpu.MeasureGpuTime(() => gpu.Submit(picture, GetOptions(index)))), () => { });
        columns.Add(Format(gpuTimes[WarmUpFrames..]));
        foreach (var threads in new[] { 1, 8 })
        {
            var renderer = new BitmapRenderer { MaxThreads = threads };
            var bitmap = new WritableBitmap(new(Scene.Width, Scene.Height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            columns.Add(Format(Measure(BitmapFrameCount, 1, index => renderer.Render(bitmap, picture, GetOptions(index)), () => { })));
        }
        var growth = step == 0 ? "nothing" : (step * 100).ToString("0.0 '%'", CultureInfo.InvariantCulture);
        Console.WriteLine($"| {scene.Name} | {growth} | {(hasImages ? "images" : "tiles")} | {string.Join(" | ", columns)} |");

        RenderOptions GetOptions(int index)
        {
            // Down and up again on a scale of factors. The size of a frame never comes again.
            var range = Math.Log(MaxScale);
            var place = index * Math.Log(1 + step) % (2 * range);
            var scale = Math.Exp(place <= range ? place : 2 * range - place);
            var matrix = Matrix3x2F64.CreateScale(scale) * Matrix3x2F64.CreateTranslation((1 - scale) * Scene.Width / 2, (1 - scale) * Scene.Height / 2);
            return new() { Transform = hasImages ? matrix : Matrix3x2F64.CreateRotation(NoTurn) * matrix, Background = Colors.White };
        }
    }

    private static List<double> Measure(int frameCount, int framesBeforeWait, Action<int> draw, Action wait)
    {
        var times = new List<double>();
        for (var i = 0; i < WarmUpFrames + frameCount; i++)
        {
            var start = Stopwatch.GetTimestamp();
            draw(i);
            var time = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (i >= WarmUpFrames)
            {
                times.Add(time);
            }
            if ((i + 1) % framesBeforeWait == 0)
            {
                wait();
            }
        }
        return times;
    }

    private static string Format(List<double> times)
        => string.Create(CultureInfo.InvariantCulture, $"{Spread.Of(times).Median:F2} / {Spread.GetHigh(times):F2} / {times.Max():F2}");
}
