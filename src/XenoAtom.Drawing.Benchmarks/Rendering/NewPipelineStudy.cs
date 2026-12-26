using System.Diagnostics;
using System.Globalization;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Measures what each new pipeline costs a process that has just started. A process of its own creates all of them, one after the other. The first
/// process has shaders that no driver has seen. The second one has the same again, and the third one also has the data that the first one saved.
/// </summary>
internal static class NewPipelineStudy
{
    /// <summary>The name of the part.</summary>
    public const string Part = "New pipelines";

    /// <summary>The first argument of the processes that it starts.</summary>
    public const string Command = "new-pipelines";

    private const string NoFile = "-";
    private const int Rounds = 7;
    private static readonly TimeSpan s_maxTime = TimeSpan.FromMinutes(3);

    // What the renderer creates at once. The shapes need two: one for what is opaque, and one for what is blended.
    private static readonly (string Name, StudyPipeline[] Pipelines)[] s_items =
    [
        ("Large areas: one color", [new(ShaderStudy.Area, StudyKind.Area, "0000")]),
        ("Large areas: gradients of one piece, today", [new(ShaderStudy.Area, StudyKind.Area, "1001")]),
        ("Large areas: gradients of one piece, lean", [new(ShaderStudy.AreaLean, StudyKind.Area, "1001")]),
        ("Large areas: all gradients, today", [new(ShaderStudy.Area, StudyKind.Area, "1000")]),
        ("Large areas: gradients of several pieces, lean", [new(ShaderStudy.AreaLean, StudyKind.Area, "1000")]),
        ("Large areas: images, today. It can draw everything", [new(ShaderStudy.AreaWithImages, StudyKind.Area, "1000", StudyImages.Array)]),
        ("Large areas: images, lean", [new(ShaderStudy.AreaPlainImages, StudyKind.Area, "1000", StudyImages.Array)]),
        ("Large areas: only layers", [new(ShaderStudy.AreaLayers, StudyKind.Area, "1000", StudyImages.Array)]),
        ("Small shapes: colors", [new(ShaderStudy.Solid, StudyKind.Solid, "0000"), new(ShaderStudy.Shape, StudyKind.Shape, "0000")]),
        ("Small shapes: gradients, today", [new(ShaderStudy.Solid, StudyKind.Solid, "1000"), new(ShaderStudy.Shape, StudyKind.Shape, "1000")]),
        ("Small shapes: gradients, lean", [new(ShaderStudy.SolidLean, StudyKind.Solid, "1000"), new(ShaderStudy.ShapeLean, StudyKind.Shape, "1000")]),
        ("Small shapes: images, today", [new(ShaderStudy.SolidWithImages, StudyKind.Solid, "1000", StudyImages.Array), new(ShaderStudy.ShapeWithImages, StudyKind.Shape, "1000", StudyImages.Array)]),
        ("Small shapes: images, lean", [new(ShaderStudy.SolidWithPlainImages, StudyKind.Solid, "1000", StudyImages.Array), new(ShaderStudy.ShapeWithPlainImages, StudyKind.Shape, "1000", StudyImages.Array)]),
        ("Small shapes: everything but effects", [new(ShaderStudy.SolidWithImages, StudyKind.Solid, "1100", StudyImages.Array), new(ShaderStudy.ShapeWithImages, StudyKind.Shape, "1100", StudyImages.Array)]),
        ("Small shapes: everything", [new(ShaderStudy.SolidWithImages, StudyKind.Solid, "1110", StudyImages.Array), new(ShaderStudy.ShapeWithImages, StudyKind.Shape, "1110", StudyImages.Array)]),
    ];

    /// <summary>Measures the part.</summary>
    public static void Measure(PartRequest request, PartResult result)
    {
        string[] states = ["The first time on this computer", "The next start", "The next start, with our saved data"];
        var times = states.Select(_ => s_items.Select(_ => new List<double>()).ToArray()).ToArray();
        var folder = Directory.CreateTempSubdirectory("xenoatom-drawing-").FullName;
        var file = Path.Combine(folder, "pipelines.data");
        var (rounds, size) = (0, 0L);
        try
        {
            var start = Stopwatch.GetTimestamp();
            for (; rounds < (request.IsQuick ? 1 : Rounds) && Stopwatch.GetElapsedTime(start) < s_maxTime; rounds++)
            {
                var salt = (1 + Random.Shared.NextSingle()) * 1e-30f;
                Add(0, StartProcess(salt, rounds, NoFile, file));
                size = new FileInfo(file).Length;
                Add(1, StartProcess(salt, rounds, NoFile, NoFile));
                Add(2, StartProcess(salt, rounds, file, NoFile));
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        var text = new MarkdownText();
        text.AddLine(string.Create(CultureInfo.InvariantCulture, $"Milliseconds until a pipeline is there, in a process that has just started and has created one other pipeline before: the median of {rounds} processes, and the range of all. The code of .NET is not compiled ahead, but it is warm. The small shapes have two pipelines each time. The saved data has {size / 1024.0:F0} KB for all of them. A driver can have its own cache, so the last two columns can be the same."));
        text.AddLine();
        text.AddHeader(["Pipeline", .. states], labels: 1);
        for (var i = 0; i < s_items.Length; i++)
        {
            text.AddLine($"| {s_items[i].Name} | {string.Join(" | ", times.Select(state => Spread.Of(state[i]).ToString("F1")))} |");
        }
        (result.Title, result.Text) = ("What a new pipeline costs", text.ToString());

        void Add(int state, double[] values)
        {
            for (var i = 0; i < values.Length; i++)
            {
                times[state][i].Add(values[i]);
            }
        }
    }

    /// <summary>Creates all pipelines once, and writes a line with the time of each one: what a process of the study does.</summary>
    /// <param name="arguments">The salt, the number of the round, a file with saved data, and a file to save it to.</param>
    public static void RunProcess(string[] arguments)
    {
        var culture = CultureInfo.InvariantCulture;
        var (salt, round) = (float.Parse(arguments[0], culture), int.Parse(arguments[1], culture));
        var manager = GraphicsManager.Create();
        var device = GpuChoice.GetAdapter(manager).CreateDevice(new GraphicsDeviceOptions { PipelineCacheData = arguments[2] == NoFile ? [] : File.ReadAllBytes(arguments[2]) });
        var color = device.CreateTexture(TextureDescription.Texture2D(64, 64, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget));
        var depth = device.CreateTexture(TextureDescription.Texture2D(64, 64, 1, 1, PixelFormat.R32_Float, TextureUsage.DepthStencil));
        var output = device.CreateFramebuffer(new FramebufferDescription(depth, color)).OutputDescription;

        // Always the same one first: for the JIT, and for what a driver does only once.
        new StudyPipelines(device, 3e-30f).Create(s_items[8].Pipelines[0], output);

        var pipelines = new StudyPipelines(device, salt);
        for (var i = 0; i < s_items.Length; i++)
        {
            var index = (i + round * 4) % s_items.Length;
            pipelines.Salt = salt * (1 + index / 64f); // So that no one gets a shader that another one has already paid for
            var start = Stopwatch.GetTimestamp();
            foreach (var pipeline in s_items[index].Pipelines)
            {
                pipelines.Create(pipeline, output);
            }
            Console.WriteLine(string.Create(culture, $"{index} {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F3}"));
        }
        if (arguments[3] != NoFile)
        {
            File.WriteAllBytes(arguments[3], device.GetPipelineCacheData());
        }
        device.WaitForIdle();
        device.Dispose(); // A driver can write its cache now
        manager.Dispose();
    }

    private static double[] StartProcess(float salt, int round, string from, string to)
    {
        var culture = CultureInfo.InvariantCulture;
        var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, RedirectStandardOutput = true };
        if (Path.GetFileNameWithoutExtension(info.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            info.ArgumentList.Add(typeof(NewPipelineStudy).Assembly.Location); // Started with "dotnet <file>.dll"
        }
        foreach (var argument in (string[])[Command, salt.ToString("R", culture), round.ToString(culture), from, to])
        {
            info.ArgumentList.Add(argument);
        }
        using var process = Process.Start(info)!;
        var lines = process.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        process.WaitForExit();
        if (process.ExitCode != 0 || lines.Length != s_items.Length)
        {
            throw new InvalidOperationException($"The process ended with the code 0x{process.ExitCode:X8} after {lines.Length} of {s_items.Length} pipelines.");
        }
        var times = new double[lines.Length];
        foreach (var line in lines)
        {
            var (index, time) = line.Split(' ') is [var first, var second] ? (int.Parse(first, culture), double.Parse(second, culture)) : throw new FormatException(line);
            times[index] = time;
        }
        return times;
    }
}
