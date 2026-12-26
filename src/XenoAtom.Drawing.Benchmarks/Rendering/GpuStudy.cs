using System.Diagnostics;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Measures all that one GPU does, for all renderers: the parts of <see cref="AllStudy"/> for a GPU. Each part runs in a process of its own. Scenes
/// and renderers come from <see cref="Scene.CreateAll"/> and <see cref="SceneRenderer.All"/>.
/// </summary>
internal static class GpuStudy
{
    /// <summary>The part that chooses the load for all others, and checks the clock.</summary>
    public const string ClockPart = "Clock";

    private const string LayersPart = "Layers";
    private const string NothingPart = "Nothing";
    private const string PipelinesPart = "Pipelines";
    private const string SeamlessPart = "Seamless layers";

    /// <summary>Gets the names of all renderers that may not run. Each one is a part that draws a scene with it, so that one that ends its process does not take the numbers of the others with it.</summary>
    public static string[] OtherRenderers { get; } = [.. SceneRenderer.All.Skip(1).Select(renderer => renderer.Name)];

    /// <summary>Gets the names of all parts, in the order in which they run.</summary>
    public static string[] GetParts() => [ClockPart, .. OtherRenderers, LayersPart, NothingPart, .. Scene.CreateAll().Select(scene => scene.Name), SeamlessPart, PipelinesPart];

    /// <summary>Measures a part. It frees nothing, because the process ends after this, also if the device is lost.</summary>
    public static void Measure(PartRequest request, PartResult result)
    {
        var part = request.Name;
        var manager = GraphicsManager.Create(new GraphicsManagerOptions(request.IsDebug));
        var adapter = GpuChoice.GetAdapter(manager);
        result.Gpu = GpuReport.Describe(adapter);
        if (part == PipelinesPart)
        {
            var text = new StringWriter { NewLine = "\n" };
            var console = Console.Out;
            Console.SetOut(text);
            PipelineStudy.Run(request.IsQuick ? ["--quick"] : []);
            Console.SetOut(console);
            (result.Title, result.Text) = ("The creation of the pipelines", text.ToString());
            return;
        }

        var device = adapter.CreateDevice();
        GpuLoad.Layers = request.Load;
        if (part == ClockPart)
        {
            result.Clock = ClockCheck.Run(device, request.IsQuick);
        }
        else if (part == LayersPart)
        {
            var renderers = SceneRenderer.CreateAll(device, [.. request.Without, .. PaintStudy.LeftOut], result.Notes.Add);
            PaintStudy.MeasureTime(device, renderers, request.IsQuick, times => result.Layers.AddRange(times), result.Pictures.AddRange);
        }
        else if (part == SeamlessPart)
        {
            var text = new StringWriter { NewLine = "\n" };
            SeamlessStudy.Measure(device, request.IsQuick, text);
            (result.Title, result.Text) = ("Seamless layers: the worst cases", text.ToString());
        }
        else if (OtherRenderers.Contains(part))
        {
            var renderers = SceneRenderer.CreateAll(device, [.. OtherRenderers.Except([part])], reason => throw new InvalidOperationException(reason));
            MeasureScene(renderers, Scene.CreateAll()[0].Name, request with { IsQuick = true, Images = null }, new());
        }
        else
        {
            MeasureScene(SceneRenderer.CreateAll(device, request.Without, result.Notes.Add), part, request, result);
        }
    }

    // The renderers take turns, so that the other work of the computer and the clock of the GPU are the same for all.
    private static void MeasureScene(SceneRenderer[] renderers, string name, PartRequest request, PartResult result)
    {
        const double warmUpTime = 0.25, minTime = 0.04;
        var blocks = request.IsQuick ? 1 : 5;
        var items = renderers.Select(renderer =>
        {
            var scene = name == NothingPart ? new NothingScene() : Scene.CreateAll().First(scene => scene.Name == name);
            return (Renderer: renderer, Scene: scene, Picture: Load(renderer, scene));
        }).ToArray();
        var times = items.SelectMany(item => item.Scene.Kinds, (item, kind) => (Item: item, Kind: kind, Cpu: new FrameTimes(), Gpu: new FrameTimes())).ToArray();
        for (var block = request.IsQuick ? 1 : 0; block <= blocks; block++)
        {
            foreach (var ((renderer, scene, picture), kind, cpu, gpu) in times)
            {
                var (newPicture, index) = (picture, block * 100); // All renderers begin with the same frame
                Action prepare = kind == FrameKind.First ? () => newPicture = Load(renderer, scene) : () => { };
                Action submit = () => renderer.Submit(scene, newPicture, kind, index++);
                var (cpuTimes, gpuTimes) = request.IsQuick ? MeasureBlock(renderer, prepare, submit, 1, 0) : MeasureBlock(renderer, prepare, submit, 5, block == 0 ? warmUpTime : minTime);
                if (block > 0) // The first one gives all methods their final code
                {
                    cpu.Add(cpuTimes);
                    gpu.Add(gpuTimes);
                }
            }
        }
        result.Scenes.AddRange(times.Select(time => new SceneTime(name, time.Item.Renderer.Name, time.Kind, time.Cpu.Blocks, time.Gpu.Blocks, time.Cpu.High, time.Gpu.High)));
        if (name != NothingPart)
        {
            result.Pictures.AddRange(PictureStudy.Compare(name, [.. items.Select(item => (item.Renderer, item.Picture))], request.Images));
        }

        static object Load(SceneRenderer renderer, Scene scene)
        {
            scene.Load(renderer.Canvas);
            return renderer.Canvas.CreatePicture(canvas => scene.Draw(canvas, default));
        }
    }

    // First frames without a pause, for the time of the processor. They also raise the clock of the GPU. Then the ones for the time of the GPU.
    private static (List<double> Cpu, List<double> Gpu) MeasureBlock(SceneRenderer renderer, Action prepare, Action submit, int minFrames, double minTime)
    {
        var (cpu, gpu) = (new List<double>(), new List<double>());
        var start = Stopwatch.GetTimestamp();
        do
        {
            for (var i = 0; i < minFrames; i++)
            {
                prepare();
                var frameStart = Stopwatch.GetTimestamp();
                submit();
                cpu.Add(Stopwatch.GetElapsedTime(frameStart).TotalMilliseconds);
            }
            renderer.Wait();
        }
        while (Stopwatch.GetElapsedTime(start).TotalSeconds < minTime);

        start = Stopwatch.GetTimestamp();
        do
        {
            prepare();
            gpu.Add(renderer.MeasureGpuTime(submit));
        }
        while (gpu.Count < minFrames || Stopwatch.GetElapsedTime(start).TotalSeconds < minTime);
        return (cpu, gpu);
    }

    /// <summary>The times of the frames of one kind: the median of each block, and all of them.</summary>
    private sealed class FrameTimes
    {
        private readonly List<double> _medians = [];
        private readonly List<double> _frames = [];

        public Spread Blocks => Spread.Of(_medians);

        public double High => Spread.GetHigh(_frames);

        public void Add(List<double> block)
        {
            _medians.Add(Spread.Of(block).Median);
            _frames.AddRange(block);
        }
    }

    /// <summary>What a frame costs that shows nothing.</summary>
    private sealed class NothingScene : Scene
    {
        public override string Name => NothingPart;

        public override void Load(SceneCanvas canvas)
        {
        }

        public override void Draw(SceneCanvas canvas, SceneFrame frame)
        {
        }
    }
}

/// <summary>The time of a frame, in milliseconds.</summary>
/// <param name="Scene">What was drawn.</param>
/// <param name="Renderer">Who drew it.</param>
/// <param name="Kind">What changed since the frame before.</param>
/// <param name="Cpu">The time of the processor until the frame is submitted.</param>
/// <param name="Gpu">The time of the GPU.</param>
/// <param name="CpuHigh">The time of the processor that 95 % of the frames do not exceed.</param>
/// <param name="GpuHigh">The time of the GPU that 95 % of the frames do not exceed.</param>
internal sealed record SceneTime(string Scene, string Renderer, FrameKind Kind, Spread Cpu, Spread Gpu, double CpuHigh, double GpuHigh);
