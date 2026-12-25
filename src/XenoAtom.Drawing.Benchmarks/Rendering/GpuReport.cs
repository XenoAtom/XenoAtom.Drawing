using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using BenchmarkDotNet.Environments;
using SkiaSharp;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>The file that <see cref="GpuStudy"/> writes. The page beside the numbers in the repository says how to read it.</summary>
internal sealed class GpuReport
{
    private readonly string _name;
    private readonly List<string> _computer;
    private readonly GpuResult _result = new();
    private readonly List<(string Part, OtherUse Use)> _others = [];
    private readonly bool _isQuick;
    private string? _othersProblem;

    public GpuReport(GraphicsManager manager, int adapterIndex, bool isQuick)
    {
        _isQuick = isQuick;
        var adapter = manager.Adapters[adapterIndex];
        _name = adapter.DeviceName;
        Gpu = Describe(adapter);
        Warning = adapter.Kind == GraphicsAdapterKind.Cpu ? "This is not a GPU. It is a driver in software, so the processor did all the work, and the numbers say nothing about a GPU." : null;
        OtherGpus = [.. DescribeAdapters(manager).Where((_, i) => i != adapterIndex)];
        _computer =
        [
            OperatingSystem.IsMacOS() ? "Skia: on Metal, without the driver for Vulkan that ours needs" : "Skia: on Vulkan, with the device and the queue of ours",
            // The system, the processor, the memory and the SDK
            .. HostEnvironmentInfo.GetCurrent().ToFormattedString(),
            $"{RuntimeInformation.FrameworkDescription}, SkiaSharp {GetVersion(typeof(SKCanvas)).Version}, XenoAtom.Graphics {GetVersion(typeof(GraphicsDevice)).Version}",
            $"Commit: {GetVersion(typeof(GpuReport)).Commit}",
        ];
    }

    /// <summary>Gets the GPU that is measured, with its driver.</summary>
    public string Gpu { get; }

    /// <summary>Gets why the numbers are worth nothing, or null.</summary>
    public string? Warning { get; }

    /// <summary>Gets the GPUs of this computer that are not measured, each with the number that chooses it.</summary>
    public IReadOnlyList<string> OtherGpus { get; }

    /// <summary>Gets a name with only letters, digits and hyphens before the extension.</summary>
    public string DefaultFileName
        => $"gpu-{string.Join('-', new string([.. _name.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries))}.md";

    /// <summary>Gets sentences about what does not run.</summary>
    public List<string> Notes => _result.Notes;

    /// <summary>Gets or sets whether the clock of the GPU was steady, or null if this is not known.</summary>
    public ClockCheck? Clock { get; set; }

    /// <summary>Gets a line for each GPU, with the number that chooses it.</summary>
    public static List<string> DescribeAdapters(GraphicsManager manager)
    {
        var result = new List<string>();
        foreach (var adapter in manager.Adapters)
        {
            result.Add($"{result.Count.ToString(CultureInfo.InvariantCulture)}: {Describe(adapter)}{(adapter.IsSupported ? "" : ", too old")}");
        }
        return result;
    }

    /// <summary>Gets what other programs used until now, in one sentence.</summary>
    public string Others => _others.Count == 0 || _othersProblem is not null
        ? $"What other programs used meanwhile is not known: {_othersProblem?.ReplaceLineEndings(" ") ?? "nothing was measured"}"
        : $"Meanwhile, other programs used {OtherUse.Sum([.. _others.Select(other => other.Use)])}.";

    /// <summary>Gets a sentence with the parts in which other programs used too much, or null.</summary>
    public string? OthersWarning => _others.Any(other => other.Use.IsTooMuch)
        ? $"Other programs used too much of the computer, so these parts must be measured again: {string.Join(", ", _others.Where(other => other.Use.IsTooMuch).Select(other => other.Part))}."
        : null;

    /// <summary>Adds what the process for a part has measured.</summary>
    public void Add(string part, GpuResult result)
    {
        if (result.Others is { } others)
        {
            _others.Add((part, others));
        }
        _othersProblem ??= result.OthersProblem;
        _result.Notes.AddRange(result.Notes.Except(_result.Notes));
        _result.Layers.AddRange(result.Layers);
        _result.Scenes.AddRange(result.Scenes);
        _result.Pictures.AddRange(result.Pictures);
    }

    public string Format()
    {
        var text = new StringBuilder();
        AddLine($"# The GPU: {_name}");
        AddLine();
        AddLine($"**Measured on {Gpu}.**");
        AddLine();
        if (Warning is not null)
        {
            AddLine("> [!WARNING]");
            AddLine($"> {Warning}");
            AddLine();
        }
        AddLine(Others);
        AddLine();
        if (OthersWarning is not null)
        {
            AddLine("> [!WARNING]");
            AddLine($"> {OthersWarning}");
            AddLine(">");
            foreach (var (part, use) in _others.Where(other => other.Use.IsTooMuch))
            {
                AddLine($"> - {part}: {use}");
            }
            AddLine();
        }
        if (OtherGpus.Count > 0)
        {
            AddLine($"Not measured, but also in this computer: {string.Join("; ", OtherGpus)}. The option `--adapter` with the number chooses another one.");
            AddLine();
        }
        AddLine($"Written by `dotnet run -c Release -- gpu` on {DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}. Each number is the median of several blocks, and the range of all blocks follows in brackets.");
        if (_isQuick)
        {
            AddLine();
            AddLine("**This was a quick run, to see that everything works. The numbers mean nothing.**");
        }

        AddSection("The computer");
        foreach (var line in _computer)
        {
            AddLine($"- {line}");
        }

        if (Notes.Count > 0)
        {
            AddSection("What did not run");
            foreach (var note in Notes)
            {
                AddLine($"- {note.ReplaceLineEndings(" ")}");
            }
        }

        if (Clock is not null)
        {
            AddSection("The clock of the GPU");
            if (Clock.IsSteady)
            {
                AddLine($"**{Clock.Summary}**");
            }
            else
            {
                AddLine("> [!WARNING]");
                AddLine($"> {Clock.Summary}");
            }
            AddLine();
            AddLine("A GPU lowers its clock when it has little to do. So it works right before each frame that is measured, for the same time with all renderers, and this work does not count. The check draws the least that is possible, in ns for each pixel:");
            AddLine();
            AddHeader(["Work before the frame", "The first layer", "Each further layer"], labels: 1);
            foreach (var time in (LayerTime[])[Clock.Normal, Clock.Long])
            {
                AddLine($"| {time.Renderer} | {time.First.ToString("F4")} | {time.Further.ToString("F4")} |");
            }
        }

        AddDecision();
        if (_result.Layers.Count > 0)
        {
            AddSection("The time of a pixel");
            AddLine("Layers over the whole target, in ns of the GPU for each pixel: the first layer / each further one.");
            AddLine();
            string[] renderers = [.. _result.Layers.Select(time => time.Renderer).Distinct()];
            AddHeader(["Layer", .. renderers], labels: 1);
            foreach (var times in _result.Layers.GroupBy(time => time.Layer))
            {
                AddLine(LayerTime.FormatRow([.. times], renderers));
            }
        }

        if (_result.Scenes.Count > 0)
        {
            AddSection("The scenes: the GPU");
            AddLine("Milliseconds for a frame, with the copies to its buffers.");
            AddScenes(time => time.Gpu);
            AddSection("The scenes: the processor");
            AddLine("Milliseconds until a frame is submitted.");
            AddScenes(time => time.Cpu);
        }

        if (_result.Pictures.Count > 0)
        {
            AddSection("The pictures");
            AddLine("How far each picture is from ours: the mean difference in steps of 255, and the share of the pixels that are more than 64 steps away.");
            AddLine();
            string[] renderers = [.. _result.Pictures.Select(picture => picture.Renderer).Distinct().Skip(1)];
            AddHeader(["Picture", .. renderers], labels: 1);
            foreach (var pictures in _result.Pictures.GroupBy(picture => picture.Name))
            {
                AddLine($"| {pictures.Key} | {string.Join(" | ", renderers.Select(name => pictures.FirstOrDefault(picture => picture.Renderer == name)?.Format().Replace(" |", ",")))} |");
            }
        }
        return text.ToString();

        // Always the same ends of lines, so that a file from Windows shows only its numbers in a diff
        void AddLine(string line = "") => text.Append(line).Append('\n');

        void AddSection(string title)
        {
            AddLine();
            AddLine($"## {title}");
            AddLine();
        }

        void AddHeader(string[] names, int labels)
        {
            AddLine($"| {string.Join(" | ", names)} |");
            AddLine($"|{string.Concat(names.Select((_, i) => i < labels ? "---|" : "--:|"))}");
        }

        void AddScenes(Func<SceneTime, Spread> getTime)
        {
            AddLine();
            string[] renderers = [.. _result.Scenes.Select(time => time.Renderer).Distinct()];
            AddHeader(["Scene", "Changed", .. renderers], labels: 2);
            foreach (var times in _result.Scenes.GroupBy(time => (time.Scene, time.IsChanged)))
            {
                AddLine($"| {times.Key.Scene} | {(times.Key.IsChanged ? "all" : "nothing")} | {string.Join(" | ", renderers.Select(name => times.FirstOrDefault(time => time.Renderer == name) is { } time ? getTime(time).ToString("F3") : ""))} |");
            }
            foreach (var scene in Scene.CreateAll().Where(scene => scene.MissingInSkia is not null && _result.Scenes.Any(time => time.Scene == scene.Name)))
            {
                AddLine();
                AddLine($"**{scene.Name}:** {scene.MissingInSkia}, so it does less work than ours, and its time is no target.");
            }
        }

        void AddDecision()
        {
            if (_result.Layers.FirstOrDefault(time => time.Renderer == PaintStudy.LeastRenderer) is not { } leastLinear)
            {
                return;
            }
            var leastEncoded = _result.Layers.First(time => time.Renderer == PaintStudy.LeastEncodedRenderer);
            AddSection("What our large shader costs");
            AddLine($"One transparent color over the whole target, in ns of the GPU for each pixel. The least that is possible is a shader that only writes the color. Skia and *{VulkanSceneRenderer.EncodedName}* mix the numbers of sRGB in a target without a conversion, so they are compared with the least for such a target.");
            AddLine();
            AddHeader(["", "The first layer", "times the least", "Each further layer", "times the least"], labels: 1);
            foreach (var time in _result.Layers.Where(time => time.Layer == leastLinear.Layer))
            {
                var least = time.Renderer is PaintStudy.LeastEncodedRenderer or VulkanSceneRenderer.EncodedName || time.Renderer.StartsWith("Skia", StringComparison.Ordinal) ? leastEncoded : leastLinear;
                AddLine(string.Create(CultureInfo.InvariantCulture, $"| {time.Renderer} | {time.First.ToString("F4")} | **{time.First.Median / least.First.Median:F1}** | {time.Further.ToString("F4")} | **{time.Further.Median / least.Further.Median:F1}** |"));
            }
        }
    }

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
        return $"{adapter.DeviceName}, {kind}{(driver.Length == 0 ? "" : $", driver {driver}")}, Vulkan {adapter.ApiVersion}";
    }

    private static (string Version, string Commit) GetVersion(Type type)
        => type.Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+') is [var version, .. var commit] ? (version, commit is [var hash, ..] ? hash : "unknown") : ("unknown", "unknown");
}
