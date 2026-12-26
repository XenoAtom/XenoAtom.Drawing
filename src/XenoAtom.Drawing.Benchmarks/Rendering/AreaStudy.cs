using System.Diagnostics;
using System.Globalization;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Measures from which size on a transparent rectangle with a gradient is worth a pipeline of its own: what the GPU saves on its pixels, and what the CPU pays for
/// two more draw calls. Between two rectangles there is always a small one, so that each large one interrupts the draw call of the others.
/// </summary>
internal static class AreaStudy
{
    private const int Areas = 100;
    private const int Rounds = 60;

    public static void Run()
    {
        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine(ClockCheck.Run(device, isQuick: false).Summary);
        Console.WriteLine($"{device.Adapter.DeviceName}, {Areas} rectangles with a small one after each: time for one of them in us, without -> with the pipeline for areas");
        Console.WriteLine("| Target | Size | GPU | CPU | GPU saves | CPU pays |");
        Console.WriteLine("|---|--:|--:|--:|--:|--:|");
        foreach (var hasDepth in new[] { true, false })
        {
            using var renderer = new VulkanSceneRenderer(device, hasDepth);
            var gradient = new LinearGradient(new(0, 0), new(Scene.Width, Scene.Height), Colors.Teal.WithAlpha(0.1f), Colors.Orange.WithAlpha(0.1f));
            foreach (var size in new[] { 64, 128, 192, 256, 384, 512, 768, 1024, 2048 })
            {
                var picture = renderer.Canvas.CreatePicture(canvas =>
                {
                    var recorder = ((RecorderCanvas)canvas).Recorder;
                    for (var i = 0; i < Areas; i++)
                    {
                        // At different places, as in a real picture
                        var (left, top) = (i * 379 % (Scene.Width - size + 1), i * 211 % (Scene.Height - size + 1));
                        recorder.FillRect(RectF64.FromSize(left, top, size, size), gradient);
                        recorder.FillRect(RectF64.FromSize(left, top, 16, 16), Colors.Red.WithAlpha(0.5f));
                    }
                });
                List<double>[] times = [[], [], [], []];
                for (var round = -20; round < Rounds; round++)
                {
                    // In turns, because other programs use the same GPU
                    for (var i = 0; i < 2; i++)
                    {
                        renderer.MinAreaPixels = i == 0 ? long.MaxValue : 1;
                        var cpu = 0.0;
                        renderer.MeasureGpuTime(() =>
                        {
                            var start = Stopwatch.GetTimestamp();
                            renderer.Submit(picture, Matrix3x2F64.Identity);
                            cpu = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                        });
                        if (round >= 0)
                        {
                            times[i].Add(renderer.GetGpuTime() * 1000);
                            times[i + 2].Add(cpu);
                        }
                    }
                }
                var (gpu, gpuWithAreas, before, after) = (GetTime(times[0]), GetTime(times[1]), GetTime(times[2]), GetTime(times[3]));
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"| {renderer.Name} | {size} x {size} | {gpu:F2} -> {gpuWithAreas:F2} | {before:F2} -> {after:F2} | {gpu - gpuWithAreas:F2} | {after - before:F2} |"));
            }
        }

        static double GetTime(List<double> times) => times.Order().ElementAt(times.Count / 4) / Areas;
    }
}
