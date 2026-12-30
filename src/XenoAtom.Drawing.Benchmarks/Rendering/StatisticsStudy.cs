using System.Diagnostics;
using System.Globalization;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>What it costs that a renderer counts what a frame does, and that the GPU measures how long it takes.</summary>
/// <remarks>Blocks of frames take turns with and without it, so that the other work of the computer is the same for all.</remarks>
internal static class StatisticsStudy
{
    private const int Blocks = 40;
    private const int WarmUp = 6;
    private const double SecondsPerBlock = 0.05;

    private static readonly Size32 s_size = new(Scene.Width, Scene.Height);

    /// <summary>Runs the study.</summary>
    /// <param name="names">The scenes, or nothing for some that differ much. <c>Small</c> is a frame of three shapes.</param>
    public static void Run(string[] names)
    {
        if (names.Length == 0)
        {
            names = ["Small", "Dashboard", "Icons", "Editor", "Small groups"];
        }
        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine($"{device.Adapter.DeviceName}, {Blocks} blocks of frames: median (least to most) in microseconds for each frame, without its recording by the program");
        Console.WriteLine();
        Console.WriteLine("| Scene | Renderer | Statistics | Processor | Until the GPU is done |");
        Console.WriteLine("|---|---|---|--:|--:|");
        foreach (var name in names)
        {
            var canvas = new RecorderCanvas();
            if (name == "Small")
            {
                canvas.Recorder.FillRect(new(4, 4, 60, 20), Colors.Red);
                canvas.Recorder.FillRoundedRect(new(new RectF64(4, 30, 60, 50), 6), Colors.Green);
                canvas.Recorder.FillEllipse(new(70, 4, 100, 34), Colors.Blue);
                Measure(device, name, new(128, 64), canvas.Recorder.Finish());
            }
            else if (Scene.CreateAll().FirstOrDefault(scene => scene.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } scene)
            {
                scene.Load(canvas);
                canvas.Recorder.Clear();
                scene.Draw(canvas, default);
                Measure(device, name, s_size, canvas.Recorder.Finish());
            }
            else
            {
                Console.WriteLine($"| {name} | not found: {string.Join(", ", Scene.CreateAll().Select(other => other.Name))} | | | |");
            }
        }
    }

    private static void Measure(GraphicsDevice device, string name, Size32 size, Picture picture)
    {
        var options = new RenderOptions { Background = Colors.White };
        var bitmap = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        MeasureTurns(name, "without a GPU", ["off", "counted"], turn =>
        {
            var renderer = new BitmapRenderer { MaxThreads = 1 };
            renderer.CollectsStatistics = turn == 1;
            return () =>
            {
                var start = Stopwatch.GetTimestamp();
                renderer.Render(bitmap, picture, options);
                _ = renderer.LastStatistics;
                return (Stopwatch.GetTimestamp() - start, 0);
            };
        });

        var description = TextureDescription.Texture2D((uint)size.Width, (uint)size.Height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget);
        using var texture = device.CreateTexture(description);
        using var depth = device.CreateTexture(description with { Format = PixelFormat.D32_Float_S8_UInt, Usage = TextureUsage.DepthStencil });
        using var framebuffer = device.CreateFramebuffer(new FramebufferDescription(depth, texture));
        using var commands = device.CreateCommandBuffer();
        var renderers = new List<VulkanRenderer>();
        bool canMeasure;
        using (var renderer = new VulkanRenderer(device))
        {
            canMeasure = renderer.CanMeasureGpuTime;
        }
        var times = new GpuFrameTime[4];
        MeasureTurns(name, "with a GPU", canMeasure ? ["off", "counted", "counted, with the time of the GPU"] : ["off", "counted"], turn =>
        {
            var renderer = new VulkanRenderer(device);
            renderers.Add(renderer);
            renderer.CollectsStatistics = turn >= 1;
            renderer.MeasuresGpuTime = turn == 2;
            return () =>
            {
                commands.Begin(CommandBufferBeginFlags.OneTime);
                var start = Stopwatch.GetTimestamp();
                renderer.Render(commands, framebuffer, picture, options);
                _ = renderer.LastStatistics;
                _ = renderer.ReadGpuTimes(times);
                var recorded = Stopwatch.GetTimestamp();
                commands.End();
                device.Submit(commands).Wait();
                return (recorded - start, Stopwatch.GetTimestamp() - start);
            };
        });
        renderers.ForEach(static renderer => renderer.Dispose());
    }

    // Each turn has a renderer of its own.
    private static void MeasureTurns(string name, string renderer, string[] turns, Func<int, Func<(long Processor, long All)>> create)
    {
        var draws = turns.Select((_, turn) => create(turn)).ToArray();
        var results = turns.Select(_ => (Processor: new List<double>(), All: new List<double>())).ToArray();
        for (var block = 0; block < Blocks + WarmUp; block++)
        {
            for (var i = 0; i < turns.Length; i++)
            {
                var turn = (block + i) % turns.Length; // Not always after the same one
                var (processor, all, frames) = (0L, 0L, 0);
                for (var start = Stopwatch.GetTimestamp(); frames < 5 || Stopwatch.GetElapsedTime(start).TotalSeconds < SecondsPerBlock; frames++)
                {
                    var time = draws[turn]();
                    (processor, all) = (processor + time.Processor, all + time.All);
                }
                if (block >= WarmUp)
                {
                    results[turn].Processor.Add(processor * 1e6 / Stopwatch.Frequency / frames);
                    results[turn].All.Add(all * 1e6 / Stopwatch.Frequency / frames);
                }
            }
        }
        for (var turn = 0; turn < turns.Length; turn++)
        {
            var (processor, all) = (Spread.Of(results[turn].Processor), Spread.Of(results[turn].All));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"| {name} | {renderer} | {turns[turn]} | {processor.ToString("F2")} | {(all.Median > 0 ? all.ToString("F1") : "")} |"));
        }
    }
}
