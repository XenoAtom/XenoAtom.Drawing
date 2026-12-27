using System.Diagnostics;
using System.Globalization;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Frames of a program in which little changes, such as a caret that blinks: how long it takes to find the area that changes, and to draw only
/// this area instead of everything.
/// </summary>
internal static class RedrawStudy
{
    private static readonly Rect32 s_caret = Rect32.FromSize(700, 500, 4, 34);

    private static readonly (string Name, Rect32[] Changes)[] s_kinds =
    [
        ("everything", []), ("caret", [s_caret]), ("row", [Rect32.FromSize(400, 800, 1200, 80)]), ("card", [Rect32.FromSize(1100, 700, 500, 400)]),
        ("caret and clock", [s_caret, Rect32.FromSize(Scene.Width - 160, Scene.Height - 60, 150, 40)]),
        ("half", [new(0, 0, Scene.Width, Scene.Height / 2)]),
    ];

    public static void Run(string[] names)
    {
        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine(ClockCheck.Run(device, isQuick: false).Summary);
        Console.WriteLine("Milliseconds: the fastest tenth of the frames, and the median.");
        Console.WriteLine($"| Scene | Time | {string.Join(" | ", s_kinds.Select(kind => kind.Name))} |");
        Console.WriteLine($"|---|---|{string.Concat(s_kinds.Select(_ => "--:|"))}");
        using var renderer = new VulkanSceneRenderer(device, hasDepth: true);
        foreach (var scene in Scene.CreateAll().Where(scene => names.Length == 0 || names.Contains(scene.Name, StringComparer.OrdinalIgnoreCase)))
        {
            Measure(renderer, scene);
        }
    }

    private static void Measure(VulkanSceneRenderer renderer, Scene scene)
    {
        const int count = 100;
        var (size, canvas, history) = (new Size32(Scene.Width, Scene.Height), new RecorderCanvas(), new RedrawHistory());
        scene.Load(canvas);
        var times = s_kinds.Select(_ => (Compare: new List<double>(), Render: new List<double>(), Gpu: new List<double>())).ToArray();
        for (var i = -5; i < 2 * count; i++)
        {
            for (var k = 0; k < s_kinds.Length; k++)
            {
                // Each frame has something else at these places, on top of the scene. The one before had what the last kind has changed, so one
                // frame between them does not count.
                Draw(k, 0, isMeasured: false);
                Draw(k, 1, isMeasured: i >= 0);
            }

            void Draw(int kind, int state, bool isMeasured)
            {
                canvas.Recorder.Clear();
                scene.Draw(canvas, default);
                for (var j = 0; j < s_kinds.Length; j++)
                {
                    foreach (var rect in s_kinds[j].Changes)
                    {
                        canvas.Recorder.FillRect((RectF64)rect, Colors.White.WithAlpha(j == kind ? 0.2f + state * 0.1f : 0.1f));
                    }
                }
                RenderOptions options = new() { Background = Colors.White };
                var start = Stopwatch.GetTimestamp();
                history.Update(canvas.Recorder, options);
                var area = history.GetArea(size, 1);
                history.EndFrame(default);
                var compared = Stopwatch.GetTimestamp();
                options = options with { Area = s_kinds[kind].Changes.Length == 0 ? PixelArea.Everything : area };
                if (isMeasured && i >= count)
                {
                    times[kind].Gpu.Add(renderer.MeasureGpuTime(() => renderer.Submit(canvas.Recorder, options)));
                    return;
                }
                renderer.Submit(canvas.Recorder, options);
                if (isMeasured)
                {
                    times[kind].Compare.Add(Stopwatch.GetElapsedTime(start, compared).TotalMilliseconds);
                    times[kind].Render.Add(Stopwatch.GetElapsedTime(compared).TotalMilliseconds);
                }
                renderer.Wait();
            }
        }
        Console.WriteLine($"| {scene.Name} | CPU, comparison | {string.Join(" | ", times.Select(kind => Format(kind.Compare)))} |");
        Console.WriteLine($"| | CPU, drawing | {string.Join(" | ", times.Select(kind => Format(kind.Render)))} |");
        Console.WriteLine($"| | GPU | {string.Join(" | ", times.Select(kind => Format(kind.Gpu)))} |");

        static string Format(List<double> times)
        {
            times.Sort();
            return string.Create(CultureInfo.InvariantCulture, $"{times[times.Count / 10]:F3} ({times[times.Count / 2]:F3})");
        }
    }
}
