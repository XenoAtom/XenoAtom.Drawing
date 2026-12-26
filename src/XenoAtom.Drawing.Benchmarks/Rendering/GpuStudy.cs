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

    /// <summary>Measures a part.</summary>
    public static void Measure(PartRequest request, PartResult result)
    {
        var part = request.Name;
        using var manager = GraphicsManager.Create(new GraphicsManagerOptions(request.IsDebug));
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

        using var device = adapter.CreateDevice();
        GpuLoad.Layers = request.Load;
        if (part == ClockPart)
        {
            result.Clock = ClockCheck.Run(device, request.IsQuick);
        }
        else if (part == LayersPart)
        {
            Draw([.. request.Without, .. PaintStudy.LeftOut], result.Notes.Add,
                renderers => PaintStudy.MeasureTime(device, renderers, request.IsQuick, times => result.Layers.AddRange(times), result.Pictures.AddRange));
        }
        else if (part == SeamlessPart)
        {
            var text = new StringWriter { NewLine = "\n" };
            SeamlessStudy.Measure(device, request.IsQuick, text);
            (result.Title, result.Text) = ("Seamless layers: the worst cases", text.ToString());
        }
        else if (OtherRenderers.Contains(part))
        {
            Draw([.. OtherRenderers.Except([part])], reason => throw new InvalidOperationException(reason),
                renderers => MeasureScene(device, renderers, Scene.CreateAll()[0].Name, request with { IsQuick = true, Images = null }, new()));
        }
        else
        {
            Draw(request.Without, result.Notes.Add, renderers => MeasureScene(device, renderers, part, request, result));
        }

        // Skia ends the process if the garbage collector frees its objects after their context, so each renderer frees what it has. The ones of Skia are
        // the last and go first: ours throws if the device is lost.
        void Draw(IReadOnlyCollection<string> without, Action<string> reportMissing, Action<SceneRenderer[]> measure)
        {
            var renderers = SceneRenderer.CreateAll(device, without, reportMissing);
            try
            {
                measure(renderers);
            }
            finally
            {
                for (var i = renderers.Length - 1; i >= 0; i--)
                {
                    renderers[i].Dispose();
                }
            }
        }
    }

    // The renderers take turns, so that the other work of the computer and the clock of the GPU are the same for all.
    private static void MeasureScene(GraphicsDevice device, SceneRenderer[] renderers, string name, PartRequest request, PartResult result)
    {
        const double warmUpTime = 0.25, minTime = 0.04, maxClockTime = 3;
        var blocks = request.IsQuick ? 1 : 5;
        var items = renderers.Select(renderer =>
        {
            var scene = name == NothingPart ? new NothingScene() : Scene.CreateAll().First(scene => scene.Name == name);
            var picture = Load(renderer, scene);
            var isSlow = !request.IsQuick && IsSlow(renderer, picture);
            if (isSlow)
            {
                result.Notes.Add($"{renderer.Name} needs more than a second for a frame, so each of its numbers is the time of one frame.");
            }
            return (Renderer: renderer, Scene: scene, Picture: picture, IsSlow: isSlow, Times: scene.Kinds.Select(kind => (Kind: kind, Cpu: new FrameTimes(), Gpu: new FrameTimes())).ToArray());
        }).ToArray();
        using var clock = new SteadyClock(device, request.IsQuick ? 0 : maxClockTime);
        for (var block = request.IsQuick ? 1 : 0; block <= blocks; block++)
        {
            foreach (var (renderer, scene, picture, isSlow, times) in items)
            {
                if (isSlow && block != 1)
                {
                    continue;
                }
                clock.Wait();
                foreach (var (kind, cpu, gpu) in times)
                {
                    var (newPicture, index) = (picture, block * 100); // All renderers begin with the same frame
                    Action prepare = kind == FrameKind.First ? LoadAgain : () => { };
                    Action submit = () => renderer.Submit(scene, newPicture, kind, index++);
                    var (cpuTimes, gpuTimes) = request.IsQuick || isSlow ? MeasureBlock(renderer, prepare, submit, 1, 0) : MeasureBlock(renderer, prepare, submit, 5, block == 0 ? warmUpTime : minTime);
                    if (block > 0) // The first one gives all methods their final code
                    {
                        cpu.Add(cpuTimes);
                        gpu.Add(gpuTimes);
                    }

                    void LoadAgain()
                    {
                        renderer.Canvas.FreeLastLoad();
                        newPicture = Load(renderer, scene);
                    }
                }
            }
        }
        result.Scenes.AddRange(items.SelectMany(item => item.Times, (item, time) => new SceneTime(name, item.Renderer.Name, time.Kind, time.Cpu.Blocks, time.Gpu.Blocks, time.Cpu.High, time.Gpu.High)));
        if (!request.IsQuick && clock.GetProblem() is { } problem)
        {
            result.Notes.Add(problem);
        }
        if (name != NothingPart)
        {
            result.Pictures.AddRange(PictureStudy.Compare(name, [.. items.Select(item => (item.Renderer, item.Picture))], request.Images));
        }

        static object Load(SceneRenderer renderer, Scene scene)
        {
            scene.Load(renderer.Canvas);
            return renderer.Canvas.CreatePicture(canvas => scene.Draw(canvas, default));
        }

        // The first frame can be slow only because the shaders are compiled for it, so the next one decides.
        static bool IsSlow(SceneRenderer renderer, object picture)
        {
            const double maxSeconds = 1;
            return Draw() && Draw();

            bool Draw()
            {
                var start = Stopwatch.GetTimestamp();
                renderer.Submit(picture, Matrix3x2F64.Identity);
                renderer.Wait();
                return Stopwatch.GetElapsedTime(start).TotalSeconds > maxSeconds;
            }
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
