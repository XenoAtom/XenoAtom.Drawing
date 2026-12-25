using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Measures all that the GPU does, for our renderer and for each Skia of this computer, and writes one file. So two computers can be compared.
/// Each part runs in a process of its own, because the JIT makes the code of a scene for what it has seen before, and because a driver that ends
/// the process then only costs one part.
/// </summary>
internal static class GpuStudy
{
    private const string ClockPart = "Clock"; // Always, and first
    private const string LayersPart = "Layers";
    private const string NothingPart = "Nothing";
    private const int DashboardIndex = 0;

    private static readonly TimeSpan s_maxTime = TimeSpan.FromMinutes(10);
    private static readonly int[] s_skiaSamples = [0, 4, 1];
    private static readonly JsonSerializerOptions s_json = new() { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    /// <summary>Runs the command.</summary>
    /// <returns>The exit code of the process.</returns>
    public static int Run(string[] arguments)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; // For the numbers in the texts of other libraries
        if (!Options.TryParse(arguments, out var options, out var error))
        {
            Console.Error.WriteLine(error);
            return 1;
        }
        try
        {
            return options.ResultFile is null ? RunAll(options) : RunPart(options);
        }
        catch (GraphicsException exception)
        {
            Console.Error.WriteLine($"Vulkan cannot be used: {exception.Message}");
            return 1;
        }
    }

    private static int RunAll(Options options)
    {
        GpuReport report;
        using (var manager = GraphicsManager.Create())
        {
            if (!TryFindAdapter(manager, options.Adapter, out var index))
            {
                Console.Error.WriteLine($"No GPU with Vulkan 1.3 is called '{options.Adapter}'. This computer has:");
                foreach (var name in GpuReport.DescribeAdapters(manager))
                {
                    Console.Error.WriteLine(name);
                }
                return 1;
            }
            options = options with { Adapter = index.ToString(CultureInfo.InvariantCulture) };
            report = new GpuReport(manager, index, options.IsQuick);
        }
        var file = Path.GetFullPath(options.File ?? report.DefaultFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        Console.WriteLine($"Measures {report.Gpu}");
        if (report.Warning is not null)
        {
            Console.WriteLine($"WARNING: {report.Warning}");
        }
        foreach (var other in report.OtherGpus)
        {
            Console.WriteLine($"Not measured, choose it with --adapter: {other}");
        }
        Console.WriteLine($"Writes {file}");
        var start = Stopwatch.GetTimestamp();

        // All other parts get the same load
        var clockResult = Start(options with { Parts = [ClockPart], Skia = [] }, report.Gpu, out var clockProblem);
        report.Clock = clockResult?.Clock;
        if (clockResult is not null)
        {
            report.Add(ClockPart, clockResult);
        }
        if (report.Clock is null)
        {
            report.Notes.Add($"The clock of the GPU could not be checked, so the numbers of light frames cannot be trusted: {clockProblem}");
        }
        Console.WriteLine(report.Clock?.Summary ?? report.Notes[^1]);
        options = options with { Load = report.Clock?.Layers ?? options.Load };

        // A Skia that ends its process must not take our numbers with it. So each one first draws something alone.
        var skia = new List<int>();
        foreach (var samples in s_skiaSamples)
        {
            var name = SkiaSceneRenderer.GetName(samples);
            Console.Write($"{name}: ");
            var result = Start(options with { Parts = [Scene.CreateAll()[DashboardIndex].Name], Skia = [samples], IsQuick = true, Images = null }, report.Gpu, out var problem);
            if (result is null)
            {
                report.Notes.Add($"{name} does not run here: {problem}");
            }
            else if (result.Notes.Count > 0)
            {
                report.Notes.AddRange(result.Notes);
            }
            else
            {
                skia.Add(samples);
            }
            Console.WriteLine(result is { Notes.Count: 0 } ? "runs" : report.Notes[^1]);
        }
        options = options with { Skia = [.. skia] };

        string[] parts = [LayersPart, NothingPart, .. Scene.CreateAll().Select(scene => scene.Name)];
        parts = [.. parts.Where(part => options.Parts.Count == 0 || options.Parts.Contains(part, StringComparer.OrdinalIgnoreCase))];
        for (var i = 0; i < parts.Length; i++)
        {
            var partStart = Stopwatch.GetTimestamp();
            Console.Write($"{i + 1} of {parts.Length}, {parts[i]}: ");
            var result = Start(options with { Parts = [parts[i]] }, report.Gpu, out var problem);
            if (result is null && skia.Count > 0)
            {
                report.Notes.Add($"{parts[i]} is measured without Skia, because the first try failed: {problem}");
                Console.Write($"{problem}. Again without Skia: ");
                result = Start(options with { Parts = [parts[i]], Skia = [] }, report.Gpu, out problem);
            }
            if (result is null)
            {
                report.Notes.Add($"{parts[i]} failed: {problem}");
            }
            else
            {
                report.Add(parts[i], result);
            }
            Console.WriteLine(result is null ? problem : string.Create(CultureInfo.InvariantCulture, $"{Stopwatch.GetElapsedTime(partStart).TotalSeconds:F0} s"));
            File.WriteAllText(file, report.Format()); // After each part, so that something is left if the run is stopped
        }
        Console.WriteLine(report.Others);
        if (report.OthersWarning is { } warning)
        {
            Console.WriteLine($"WARNING: {warning}");
        }
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Done after {Stopwatch.GetElapsedTime(start).TotalMinutes:F1} minutes, on {report.Gpu}: {file}"));
        return 0;
    }

    // Runs one part in another process with the same program. It must find the same GPU behind the number.
    private static GpuResult? Start(Options options, string gpu, out string problem)
    {
        var resultFile = Path.Combine(Path.GetTempPath(), $"xenoatom-drawing-gpu-{Guid.NewGuid():N}.json");
        var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(info.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            info.ArgumentList.Add(typeof(GpuStudy).Assembly.Location); // Started with "dotnet <file>.dll"
        }
        info.ArgumentList.Add("gpu");
        foreach (var argument in (options with { File = null, ResultFile = resultFile }).ToArguments())
        {
            info.ArgumentList.Add(argument);
        }
        try
        {
            using var process = Process.Start(info)!;
            if (!process.WaitForExit(s_maxTime))
            {
                process.Kill(entireProcessTree: true);
                problem = string.Create(CultureInfo.InvariantCulture, $"it was not done after {s_maxTime.TotalMinutes} minutes");
                return null;
            }
            var result = File.Exists(resultFile) ? JsonSerializer.Deserialize<GpuResult>(File.ReadAllText(resultFile), s_json) : null;
            if (result is { Error: null } && result.Gpu != gpu)
            {
                result.Error = $"it ran on another GPU: {result.Gpu}";
            }
            problem = result?.Error ?? $"the process ended with the code 0x{process.ExitCode:X8}";
            return process.ExitCode == 0 && result is { Error: null } ? result : null;
        }
        finally
        {
            File.Delete(resultFile);
        }
    }

    // In the other process. It frees nothing, because it ends after this, also if the device is lost.
    private static int RunPart(Options options)
    {
        var result = new GpuResult();
        var start = OtherPrograms.TryCount(out var problem);
        try
        {
            var manager = GraphicsManager.Create(new GraphicsManagerOptions(options.IsDebug));
            var device = manager.Adapters[int.Parse(options.Adapter!, CultureInfo.InvariantCulture)].CreateDevice();
            result.Gpu = GpuReport.Describe(device.Adapter);
            var part = options.Parts.Single();
            GpuLoad.Layers = options.Load;
            if (part == ClockPart)
            {
                result.Clock = ClockCheck.Run(device, options.IsQuick);
            }
            else if (part == LayersPart)
            {
                // The edges are the only difference between the two kinds of Graphite, and a whole layer has none.
                var renderers = SceneRenderer.CreateAll(device, [.. options.Skia.Where(samples => samples != 1)], result.Notes.Add);
                PaintStudy.MeasureTime(device, renderers, options.IsQuick, times => result.Layers.AddRange(times), result.Pictures.AddRange);
            }
            else
            {
                MeasureScene(SceneRenderer.CreateAll(device, options.Skia, result.Notes.Add), part, options, result);
            }
            result.Others = start is null ? null : OtherPrograms.TryCount(out problem)?.GetUseSince(start);
            result.OthersProblem = problem;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            result.Error = exception.GetBaseException().Message;
        }
        File.WriteAllText(options.ResultFile!, JsonSerializer.Serialize(result, s_json));
        return result.Error is null ? 0 : 1;
    }

    // The renderers take turns, so that the other work of the computer and the clock of the GPU are the same for all.
    private static void MeasureScene(SceneRenderer[] renderers, string name, Options options, GpuResult result)
    {
        const double warmUpTime = 0.4, minTime = 0.04;
        var blocks = options.IsQuick ? 1 : 7;
        var items = renderers.Select(renderer =>
        {
            var scene = name == NothingPart ? new NothingScene() : Scene.CreateAll().First(scene => scene.Name == name);
            scene.Load(renderer.Canvas);
            return (Renderer: renderer, Scene: scene, Picture: renderer.Canvas.CreatePicture(canvas => scene.Draw(canvas, default)));
        }).ToArray();
        var kinds = new[] { false, true };
        var times = items.SelectMany(_ => kinds, (item, isChanged) => (Item: item, IsChanged: isChanged, Cpu: new List<double>(), Gpu: new List<double>())).ToArray();
        var index = 0;
        for (var block = options.IsQuick ? 1 : 0; block <= blocks; block++)
        {
            foreach (var (item, isChanged, cpu, gpu) in times)
            {
                var (cpuTime, gpuTime) = options.IsQuick ? MeasureBlock(item.Renderer, Submit, 1, 0) : MeasureBlock(item.Renderer, Submit, 5, block == 0 ? warmUpTime : minTime);
                if (block > 0) // The first one gives all methods their final code
                {
                    cpu.Add(cpuTime);
                    gpu.Add(gpuTime);
                }

                void Submit()
                {
                    if (isChanged)
                    {
                        SceneStudy.SubmitChanged(item.Renderer, item.Scene, item.Picture, index++);
                    }
                    else
                    {
                        item.Renderer.Submit(item.Picture, Matrix3x2F64.Identity);
                    }
                }
            }
        }
        result.Scenes.AddRange(times.Select(time => new SceneTime(name, time.Item.Renderer.Name, time.IsChanged, Spread.Of(time.Cpu), Spread.Of(time.Gpu))));
        if (name != NothingPart)
        {
            result.Pictures.AddRange(PictureStudy.Compare(name, [.. items.Select(item => (item.Renderer, item.Picture))], options.Images));
        }
    }

    // First frames without a pause, for the time of the processor. They also raise the clock of the GPU. Then the ones for the time of the GPU.
    private static (double Cpu, double Gpu) MeasureBlock(SceneRenderer renderer, Action submit, int minFrames, double minTime)
    {
        var (cpu, gpu) = (new List<double>(), new List<double>());
        var start = Stopwatch.GetTimestamp();
        do
        {
            for (var i = 0; i < minFrames; i++)
            {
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
            gpu.Add(renderer.MeasureGpuTime(submit));
        }
        while (gpu.Count < minFrames || Stopwatch.GetElapsedTime(start).TotalSeconds < minTime);
        return (Spread.Of(cpu).Median, Spread.Of(gpu).Median);
    }

    private static bool TryFindAdapter(GraphicsManager manager, string? name, out int index)
    {
        index = -1;
        if (name is null)
        {
            index = manager.Adapters.IndexOf(manager.GetBestAdapter());
        }
        else if (int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number < manager.Adapters.Length)
        {
            index = number;
        }
        else
        {
            for (var i = 0; i < manager.Adapters.Length && index < 0; i++)
            {
                index = manager.Adapters[i].IsSupported && manager.Adapters[i].DeviceName.Contains(name, StringComparison.OrdinalIgnoreCase) ? i : -1;
            }
        }
        return index >= 0 && manager.Adapters[index].IsSupported;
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

    private sealed record Options
    {
        /// <summary>Gets the file to write.</summary>
        public string? File { get; init; }

        /// <summary>Gets a part of the name of the GPU, or its number.</summary>
        public string? Adapter { get; init; }

        /// <summary>Gets the folder for the pictures of the scenes.</summary>
        public string? Images { get; init; }

        /// <summary>Gets the parts to measure, or none for all.</summary>
        public IReadOnlyList<string> Parts { get; init; } = [];

        /// <summary>Gets the kinds of Skia to compare with.</summary>
        public int[] Skia { get; init; } = s_skiaSamples;

        /// <summary>Gets the value for <see cref="GpuLoad.Layers"/>.</summary>
        public int Load { get; init; } = 100;

        /// <summary>Gets whether each frame is drawn only a few times, to see that everything runs.</summary>
        public bool IsQuick { get; init; }

        /// <summary>Gets whether the validation layer of Vulkan is on.</summary>
        public bool IsDebug { get; init; }

        /// <summary>Gets where a process for one part writes its numbers, or null for the process that starts them.</summary>
        public string? ResultFile { get; init; }

        public static bool TryParse(string[] arguments, out Options options, out string error)
        {
            options = new();
            error = "";
            string[] partNames = [ClockPart, LayersPart, NothingPart, .. Scene.CreateAll().Select(scene => scene.Name)];
            for (var i = 0; i < arguments.Length; i++)
            {
                var argument = arguments[i];
                if (argument is "--adapter" or "--images" or "--skia" or "--load" or "--result" && i == arguments.Length - 1)
                {
                    error = $"A value is missing after {argument}.";
                    return false;
                }
                if (argument.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                {
                    options = options with { File = argument };
                }
                else if (partNames.FirstOrDefault(name => name.Equals(argument, StringComparison.OrdinalIgnoreCase)) is { } part)
                {
                    options = options with { Parts = [.. options.Parts, part] };
                }
                else
                {
                    switch (argument)
                    {
                        case "--adapter":
                            options = options with { Adapter = arguments[++i] };
                            break;
                        case "--images":
                            options = options with { Images = Directory.CreateDirectory(arguments[++i]).FullName };
                            break;
                        case "--quick":
                            options = options with { IsQuick = true };
                            break;
                        case "--debug":
                            options = options with { IsDebug = true };
                            break;
                        case "--skia":
                            options = options with { Skia = [.. arguments[++i].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(samples => int.Parse(samples, CultureInfo.InvariantCulture))] };
                            break;
                        case "--load":
                            options = options with { Load = int.Parse(arguments[++i], CultureInfo.InvariantCulture) };
                            break;
                        case "--result":
                            options = options with { ResultFile = arguments[++i] };
                            break;
                        default:
                            error = $"'{argument}' is neither a file that ends with .md nor one of the parts: {string.Join(", ", partNames)}. The options are --adapter <name or number>, --images <folder>, --quick and --debug.";
                            return false;
                    }
                }
            }
            return true;
        }

        public IEnumerable<string> ToArguments()
        {
            List<string> result = [.. Parts, "--skia", string.Join(',', Skia.Select(samples => samples.ToString(CultureInfo.InvariantCulture))), "--load", Load.ToString(CultureInfo.InvariantCulture)];
            Add("--adapter", Adapter);
            Add("--images", Images);
            Add("--result", ResultFile);
            result.AddRange(IsQuick ? ["--quick"] : []);
            result.AddRange(IsDebug ? ["--debug"] : []);
            return result;

            void Add(string name, string? value) => result.AddRange(value is null ? [] : [name, value]);
        }
    }
}

/// <summary>What the process for one part has measured.</summary>
internal sealed class GpuResult
{
    /// <summary>Gets or sets why there are no numbers.</summary>
    public string? Error { get; set; }

    /// <summary>Gets or sets the GPU that the process used.</summary>
    public string? Gpu { get; set; }

    /// <summary>Gets or sets whether the clock was steady, from the part that checks it.</summary>
    public ClockCheck? Clock { get; set; }

    /// <summary>Gets or sets what other programs used meanwhile, or null if this is not known.</summary>
    public OtherUse? Others { get; set; }

    /// <summary>Gets or sets why it is not known.</summary>
    public string? OthersProblem { get; set; }

    /// <summary>Gets sentences about what does not run.</summary>
    public List<string> Notes { get; init; } = [];

    public List<LayerTime> Layers { get; init; } = [];

    public List<SceneTime> Scenes { get; init; } = [];

    public List<PictureDifference> Pictures { get; init; } = [];
}

/// <summary>The time of a frame, in milliseconds.</summary>
/// <param name="Scene">What was drawn.</param>
/// <param name="Renderer">Who drew it.</param>
/// <param name="IsChanged">Whether all changed since the frame before, or nothing.</param>
/// <param name="Cpu">The time of the processor until the frame is submitted.</param>
/// <param name="Gpu">The time of the GPU.</param>
internal sealed record SceneTime(string Scene, string Renderer, bool IsChanged, Spread Cpu, Spread Gpu);
