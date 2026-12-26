using System.Diagnostics;
using System.Globalization;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Measures content that moves, turns or grows in each frame: drawn again as a picture, which prepares its edges for each new scale and angle, and as a
/// <see cref="PictureImage"/>, whose pixels stay. A part of the scene with the size of a card, or all of it, is moved.
/// </summary>
internal static class MotionStudy
{
    private const int Frames = 90;

    // Before the times count, the JIT has compiled everything, and all lists have their size.
    private const int FramesBefore = 60;

    private static readonly (string Name, RectF64 Area)[] s_parts =
    [
        ("800 x 600", new(0, 0, 800, 600)),
        ("everything", new(0, 0, Scene.Width, Scene.Height)),
    ];

    private static readonly (string Name, Func<double, Matrix3x2F64> GetMatrix)[] s_motions =
    [
        ("moves by whole pixels", static t => Matrix3x2F64.CreateTranslation(Math.Round(t * 300), Math.Round(t * 200))),
        ("moves", static t => Matrix3x2F64.CreateTranslation(t * 300, t * 200)),
        ("grows", static t => Matrix3x2F64.CreateScale(1 + t * 0.5)),
        ("turns", static t => Matrix3x2F64.CreateRotation(t * 0.3)),
    ];

    public static void Run(ReadOnlySpan<string> names)
    {
        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine(ClockCheck.Run(device, isQuick: false).Summary);
        Console.WriteLine($"{device.Adapter.DeviceName}, {Frames} frames: median (range) in ms");
        Console.WriteLine();
        Console.WriteLine("| Scene | Part | Motion | Processor, picture | Processor, image | GPU, picture | GPU, image |");
        Console.WriteLine("|---|---|---|--:|--:|--:|--:|");
        var firstFrames = new List<string>();
        foreach (var scene in Scene.CreateAll())
        {
            if (names.IsEmpty ? scene is not (PageScene or IconScene or MapScene or DashboardScene) : !names.Contains(scene.Name))
            {
                continue;
            }
            using var renderer = new VulkanSceneRenderer(device, hasDepth: true);
            scene.Load(renderer.Canvas);
            var content = (Picture)renderer.Canvas.CreatePicture(canvas => scene.Draw(canvas, default));
            foreach (var (part, area) in s_parts)
            {
                var picture = Create(recorder =>
                {
                    using var clip = recorder.Clip(area);
                    recorder.Draw(content);
                });
                var image = CreateImage(content, area);
                foreach (var (motion, getMatrix) in s_motions)
                {
                    var (first, second) = (Measure(renderer, picture, getMatrix), Measure(renderer, image, getMatrix));
                    Console.WriteLine($"| {scene.Name} | {part} | {motion} | {first.Processor.ToString("0.00")} | {second.Processor.ToString("0.00")} | {first.Gpu.ToString("0.00")} | {second.Gpu.ToString("0.00")} |");
                }

                // The frame that draws the pixels of the image pays for all others.
                var gpu = new List<double>();
                for (var i = 0; i < 20; i++)
                {
                    var next = CreateImage(content, area);
                    gpu.Add(renderer.MeasureGpuTime(() => renderer.Submit(next, Matrix3x2F64.Identity)));
                }
                firstFrames.Add(string.Create(CultureInfo.InvariantCulture, $"| {scene.Name} | {part} | {Spread.Of(gpu).ToString("0.00")} | {Spread.Of(GetTimes(renderer, picture)).ToString("0.00")} |"));
            }
        }

        Console.WriteLine();
        Console.WriteLine("| Scene | Part | GPU, first frame of an image | GPU, the picture that does not move |");
        Console.WriteLine("|---|---|--:|--:|");
        firstFrames.ForEach(Console.WriteLine);
    }

    private static (Spread Processor, Spread Gpu) Measure(VulkanSceneRenderer renderer, Picture picture, Func<double, Matrix3x2F64> getMatrix)
    {
        List<double> processor = [], gpu = [];
        for (var i = -FramesBefore; i < Frames; i++)
        {
            // No two frames have the same matrix, because the tiles of one that comes back are there already.
            var matrix = getMatrix((i + FramesBefore + 0.5) / (Frames + FramesBefore));
            var time = 0.0;
            var gpuTime = renderer.MeasureGpuTime(() =>
            {
                var start = Stopwatch.GetTimestamp();
                renderer.Submit(picture, matrix);
                time = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            });
            if (i >= 0)
            {
                processor.Add(time);
                gpu.Add(gpuTime);
            }
        }
        return (Spread.Of(processor), Spread.Of(gpu));
    }

    private static IEnumerable<double> GetTimes(VulkanSceneRenderer renderer, Picture picture)
    {
        for (var i = -5; i < 20; i++)
        {
            var time = renderer.MeasureGpuTime(picture);
            if (i >= 0)
            {
                yield return time;
            }
        }
    }

    // As many pixels as it covers on the screen when it does not move
    private static Picture CreateImage(Picture content, RectF64 area)
    {
        var image = new PictureImage(content, area, new((int)area.Width, (int)area.Height));
        return Create(recorder => recorder.DrawImage(image, area));
    }

    private static Picture Create(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }
}
