using System.Globalization;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>The section about one GPU in the file of <see cref="AllStudy"/>.</summary>
internal static class GpuReport
{
    /// <summary>Gets the name of a GPU, what kind it is, and its driver.</summary>
    public static string Describe(GraphicsAdapter adapter)
    {
        var kind = adapter.Kind switch
        {
            GraphicsAdapterKind.DiscreteGpu => "a GPU with memory of its own",
            GraphicsAdapterKind.IntegratedGpu => "a GPU that shares the memory of the processor",
            GraphicsAdapterKind.Cpu => "a driver in software and not a GPU",
            _ => adapter.Kind.ToString(),
        };
        var driver = $"{adapter.DriverName} {adapter.DriverInfo}".Trim(); // Empty if it is too old
        return $"{adapter.DeviceName}, {kind}{(driver.Length == 0 ? "" : $", driver {driver}")}, Vulkan {adapter.ApiVersion}{(adapter.IsSupported ? "" : ", too old")}";
    }

    /// <summary>Adds the tables of all parts that were measured.</summary>
    public static void Add(MarkdownText text, IReadOnlyCollection<PartResult> results)
    {
        AddClock(text, results.FirstOrDefault(result => result.Clock is not null)?.Clock);

        LayerTime[] layers = [.. results.SelectMany(result => result.Layers)];
        AddDecision(text, [.. layers.Where(time => time.Least is not null)]);
        if (layers.Length > 0)
        {
            text.AddSection(3, "The time of a pixel");
            text.AddLine("Layers over the whole target, in ns of the GPU for each pixel: the first layer / each further one.");
            text.AddLine();
            string[] renderers = [.. layers.Select(time => time.Renderer).Distinct()];
            text.AddHeader(["Layer", .. renderers], labels: 1);
            foreach (var times in layers.GroupBy(time => time.Layer))
            {
                text.AddLine(LayerTime.FormatRow([.. times], renderers));
            }
        }

        SceneTime[] scenes = [.. results.SelectMany(result => result.Scenes)];
        if (scenes.Length > 0)
        {
            text.AddSection(3, "The scenes: the GPU");
            text.AddLine("Milliseconds for a frame, with the copies to its buffers.");
            AddScenes(text, scenes, time => (time.Gpu, time.GpuHigh));
            text.AddSection(3, "The scenes: the processor");
            text.AddLine("Milliseconds until a frame is submitted.");
            AddScenes(text, scenes, time => (time.Cpu, time.CpuHigh));
        }

        PictureDifference[] pictures = [.. results.SelectMany(result => result.Pictures)];
        if (pictures.Length > 0)
        {
            text.AddSection(3, "The pictures");
            text.AddLine("How far each picture is from ours: the mean difference in steps of 255, and the share of the pixels that are more than 64 steps away.");
            text.AddLine();
            string[] renderers = [.. pictures.Select(picture => picture.Renderer).Distinct().Skip(1)];
            text.AddHeader(["Picture", .. renderers], labels: 1);
            foreach (var differences in pictures.GroupBy(picture => picture.Name))
            {
                text.AddLine($"| {differences.Key} | {string.Join(" | ", renderers.Select(name => differences.FirstOrDefault(picture => picture.Renderer == name)?.Format().Replace(" |", ",")))} |");
            }
        }

        foreach (var result in results.Where(result => result.Text is not null))
        {
            text.AddSection(3, result.Title!);
            text.AddLine(result.Text!.Trim());
        }
    }

    private static void AddClock(MarkdownText text, ClockCheck? clock)
    {
        if (clock is null)
        {
            return;
        }
        text.AddSection(3, "The clock of the GPU");
        if (clock.IsSteady)
        {
            text.AddLine($"**{clock.Summary}**");
            text.AddLine();
        }
        else
        {
            text.AddWarning(clock.Summary);
        }
        text.AddLine("A GPU lowers its clock when it has little to do. So it works right before each frame that is measured, for the same time with all renderers, and this work does not count. The check draws the least that is possible, in ns for each pixel:");
        text.AddLine();
        text.AddHeader(["Work before the frame", "The first layer", "Each further layer"], labels: 1);
        foreach (var time in (LayerTime[])[clock.Normal, clock.Long])
        {
            text.AddLine($"| {time.Renderer} | {time.First.ToString("F4")} | {time.Further.ToString("F4")} |");
        }
    }

    private static void AddDecision(MarkdownText text, LayerTime[] times)
    {
        if (times.Length == 0)
        {
            return;
        }
        text.AddSection(3, "What our large shader costs");
        text.AddLine("One transparent color over the whole target, in ns of the GPU for each pixel. The least that is possible is a shader that only writes the color. Some renderers mix linear light, and the GPU converts each pixel of their target. The others mix the numbers of sRGB. So there is a least for both, and each renderer is compared with the one for its target.");
        text.AddLine();
        text.AddHeader(["", "The first layer", "times the least", "Each further layer", "times the least"], labels: 1);
        foreach (var time in times)
        {
            var least = times.First(least => least.Renderer == time.Least);
            text.AddLine(string.Create(CultureInfo.InvariantCulture, $"| {time.Renderer} | {time.First.ToString("F4")} | **{time.First.Median / least.First.Median:F1}** | {time.Further.ToString("F4")} | **{time.Further.Median / least.Further.Median:F1}** |"));
        }
    }

    private static void AddScenes(MarkdownText text, SceneTime[] scenes, Func<SceneTime, (Spread Time, double High)> getTime)
    {
        text.AddLine();
        var movingScenes = Scene.CreateAll().Where(scene => scene.MovesByItself).Select(scene => scene.Name).ToHashSet();
        string[] renderers = [.. scenes.Select(time => time.Renderer).Distinct()];
        text.AddHeader(["Scene", "Changed", .. renderers], labels: 2);
        foreach (var times in scenes.GroupBy(time => (time.Scene, time.Kind)).OrderBy(times => Array.FindIndex(scenes, time => time.Scene == times.Key.Scene)).ThenBy(times => GetOrder(times.Key.Kind)))
        {
            var changed = times.Key.Kind switch
            {
                FrameKind.Same => "nothing",
                FrameKind.Scroll => "the place",
                FrameKind.ScrollByParts => "the place, by parts of a pixel",
                FrameKind.Changed => movingScenes.Contains(times.Key.Scene) ? "what moves" : "all",
                _ => "first frame",
            };
            text.AddLine($"| {times.Key.Scene} | {changed} | {string.Join(" | ", renderers.Select(name => times.FirstOrDefault(time => time.Renderer == name) is { } time ? Format(time) : ""))} |");
        }
        foreach (var scene in Scene.CreateAll().Where(scene => scene.MissingInSkia is not null && scenes.Any(time => time.Scene == scene.Name)))
        {
            text.AddLine();
            text.AddLine($"**{scene.Name}:** {scene.MissingInSkia}, so it does less work than ours, and its time is no target.");
        }

        // One slow frame of many is seen while a page scrolls, and a median does not show it
        string Format(SceneTime sceneTime)
        {
            var (time, high) = getTime(sceneTime);
            return time.ToString("F3") + (sceneTime.Kind is FrameKind.Scroll or FrameKind.ScrollByParts ? string.Create(CultureInfo.InvariantCulture, $", 95 %: {high:F3}") : "");
        }

        // The first frame comes last, because all others are more frequent
        static int GetOrder(FrameKind kind) => kind == FrameKind.First ? int.MaxValue : (int)kind;
    }
}
