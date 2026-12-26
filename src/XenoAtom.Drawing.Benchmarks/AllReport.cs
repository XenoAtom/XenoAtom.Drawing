using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using BenchmarkDotNet.Environments;
using SkiaSharp;
using XenoAtom.Drawing.Benchmarks.Rendering;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>
/// The file that <see cref="AllStudy"/> writes. The page beside the numbers in the repository says how to read it. The repository is public, so the
/// file has no name of the user or of the computer, and no path.
/// </summary>
internal sealed partial class AllReport
{
    private readonly IReadOnlyList<MeasuredGpu> _gpus;
    private readonly IReadOnlyList<string> _notes;
    private readonly bool _isQuick;
    private readonly bool _isOneGpu;
    private readonly string _processor;
    private readonly List<string> _computer;

    /// <param name="gpus">All GPUs of this computer.</param>
    /// <param name="notes">Sentences about what cannot run at all.</param>
    /// <param name="isQuick">Whether the numbers mean nothing.</param>
    /// <param name="isOneGpu">Whether the file is only about one GPU.</param>
    public AllReport(IReadOnlyList<MeasuredGpu> gpus, IReadOnlyList<string> notes, bool isQuick, bool isOneGpu)
    {
        _gpus = gpus;
        _notes = notes;
        _isQuick = isQuick;
        _isOneGpu = isOneGpu;

        // The system, the processor, the memory and the SDK
        string[] environment = [.. HostEnvironmentInfo.GetCurrent().ToFormattedString()];
        var processor = environment.FirstOrDefault(line => line.EndsWith(" cores", StringComparison.Ordinal) || line.EndsWith(" core", StringComparison.Ordinal))?.Split(", ")[0] ?? "unknown processor";
        _processor = Frequency().Replace(processor, ""); // On Linux it is another one each time, and then a run that was stopped would go on in another file
        _computer =
        [
            .. environment,
            $"{RuntimeInformation.FrameworkDescription}, SkiaSharp {GetVersion(typeof(SKCanvas)).Version}, XenoAtom.Graphics {GetVersion(typeof(GraphicsDevice)).Version}",
            OperatingSystem.IsMacOS() ? "Skia: on Metal, without the driver for Vulkan that ours needs" : "Skia: on Vulkan, with the device and the queue of ours",
            $"Commit: {GetVersion(typeof(AllReport)).Commit}",
        ];
    }

    /// <summary>Gets a name with only letters, digits and hyphens before the extension. A quick run has a file of its own.</summary>
    public string DefaultFileName
    {
        get
        {
            var name = _isOneGpu ? $"{(ShaderStudy.IsCommand ? "shaders" : "gpu")} {_gpus.First(gpu => gpu.IsMeasured).Name}" : _processor;
            return $"{string.Join('-', new string([.. (_isQuick ? $"{name} quick" : name).ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries))}.md";
        }
    }

    /// <summary>Gets lines about what is measured. They begin the output of the command, so that a wrong GPU is seen at once.</summary>
    public IEnumerable<string> Describe()
    {
        yield return $"Processor: {_processor}{(_isOneGpu ? ", which is not measured" : "")}";
        foreach (var gpu in _gpus)
        {
            yield return $"GPU {gpu.Number.ToString(CultureInfo.InvariantCulture)}: {gpu.Description}{(gpu.IsMeasured ? "" : $", which is not measured. To choose it: --adapter {gpu.Number.ToString(CultureInfo.InvariantCulture)}")}";
            if (gpu is { IsMeasured: true, IsSoftware: true })
            {
                yield return "WARNING: This is not a GPU. It is a driver in software, so the processor does all the work, and the numbers say nothing about a GPU.";
            }
        }
        foreach (var note in _notes)
        {
            yield return $"WARNING: {note}";
        }
    }

    /// <summary>Gets the arguments that measure all parts again in which other programs used too much.</summary>
    public string GetDisturbedParts(IEnumerable<Part> parts, MeasuredResults results)
        => string.Join(' ', parts.Where(part => results.Find(part)?.Others is { IsTooMuch: true }).Select(part => part.Argument).Distinct());

    /// <summary>Gets whether other programs used too much of the computer during the whole run. A part of a quick run is too short to say so.</summary>
    public bool IsDisturbed(IEnumerable<Part> parts, MeasuredResults results)
        => parts.GroupBy(part => part.Gpu, part => results.Find(part)?.Others).Any(uses => uses.OfType<OtherUse>().ToArray() is { Length: > 0 } known && OtherUse.Sum(known).IsTooMuch);

    /// <summary>Gets the whole file.</summary>
    public string Format(IReadOnlyList<Part> parts, MeasuredResults results)
    {
        var text = new MarkdownText();
        text.AddLine($"# {(_isOneGpu ? _gpus.First(gpu => gpu.IsMeasured).Name : _processor)}");
        text.AddLine();
        foreach (var line in Describe())
        {
            if (line.StartsWith("WARNING: ", StringComparison.Ordinal))
            {
                text.AddLine();
                text.AddWarning(line["WARNING: ".Length..]);
            }
            else
            {
                text.AddLine($"- {line}");
            }
        }
        text.AddLine();
        if (_isQuick)
        {
            text.AddWarning("This was a quick run, to see that everything works. The numbers mean nothing.");
        }
        var missing = parts.Where(part => results.Find(part) is null).ToArray();
        if (missing.Length > 0)
        {
            text.AddWarning([$"{missing.Length} of {parts.Count} parts are missing:", "", .. missing.GroupBy(part => part.Gpu).Select(group => $"- {group.Key?.Name ?? "The processor"}: {string.Join(' ', group.Select(part => part.Argument))}")]);
        }

        AddOthers();
        text.AddLine($"Written by `dotnet run -c Release -- {(ShaderStudy.IsCommand ? "shaders" : _isOneGpu ? "gpu" : "all")}` on {DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}. [This page](https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/benchmarks/readme.md) says how to read it. Where a number has a range in brackets, it is the median of several blocks, and the range of all of them.");

        text.AddSection(2, "The computer");
        foreach (var line in _computer)
        {
            text.AddLine($"- {line}");
        }

        var problems = parts.SelectMany(part => results.Find(part) is { } result ? (result.Error is null ? result.Notes : [result.Error, .. result.Notes]).Select(problem => $"{part}: {problem}") : []).ToArray();
        if (problems.Length > 0)
        {
            text.AddSection(2, "What did not run");
            foreach (var problem in problems)
            {
                text.AddLine($"- {problem.ReplaceLineEndings(" ")}");
            }
        }

        foreach (var group in parts.GroupBy(part => part.Gpu))
        {
            (Part Part, PartResult Result)[] measured = [.. group.Select(part => (part, results.Find(part)!)).Where(item => item.Item2 is { Error: null })];
            if (measured.Length == 0)
            {
                continue;
            }
            text.AddSection(2, group.Key?.Name ?? "The processor");
            if (group.Key is not null)
            {
                text.AddLine($"{group.Key.Description}.");
                GpuReport.Add(text, [.. measured.Select(item => item.Result)]);
                continue;
            }
            text.AddLine("One thread, except where a benchmark says something else.");
            foreach (var (part, result) in measured)
            {
                text.AddSection(3, part.Name);
                text.AddLine(result.Text!);
            }
        }

        text.AddSection(2, "How long it took");
        foreach (var group in parts.Where(part => results.Find(part) is not null).GroupBy(part => part.Gpu))
        {
            var times = group.Select(part => (part.Argument, results.Find(part)!.Seconds)).ToArray();
            text.AddLine(string.Create(CultureInfo.InvariantCulture, $"- **{group.Key?.Name ?? "The processor"}:** {times.Sum(time => time.Seconds) / 60:F1} minutes. In seconds: {string.Join(", ", times.Select(time => string.Create(CultureInfo.InvariantCulture, $"{time.Argument} {time.Seconds:F0}")))}"));
        }
        return RemoveNames(text.ToString());

        void AddOthers()
        {
            text.AddLine("What other programs used meanwhile:");
            text.AddLine();
            foreach (var group in parts.GroupBy(part => part.Gpu))
            {
                OtherUse[] uses = [.. group.Select(part => results.Find(part)?.Others).OfType<OtherUse>()];
                var problem = group.Select(part => results.Find(part)?.OthersProblem).FirstOrDefault(problem => problem is not null);
                var use = uses.Length == 0 ? $"not known{(problem is null ? "" : $", because of an error: {problem.ReplaceLineEndings(" ")}")}" : OtherUse.Sum(uses).ToString(hasGpu: group.Key is not null);
                text.AddLine($"- {group.Key?.Name ?? "The processor"}: {use}");
            }
            text.AddLine();
            var disturbed = parts.Where(part => results.Find(part)?.Others is { IsTooMuch: true }).ToArray();
            if (disturbed.Length > 0 && !_isQuick)
            {
                text.AddWarning(["Other programs used too much of the computer during these parts, so they must be measured again:", "", .. disturbed.Select(part => $"- {part}: {results.Find(part)!.Others!.ToString(hasGpu: part.Gpu is not null)}")]);
            }
        }
    }

    // Texts of errors can have paths, and a path can have the name of the user.
    private static string RemoveNames(string text)
    {
        foreach (var folder in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory, Path.GetTempPath(), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) })
        {
            text = folder.Length > 3 ? text.Replace(folder, "...", StringComparison.OrdinalIgnoreCase) : text;
        }
        text = FullPath().Replace(text, "...");
        foreach (var name in new[] { Environment.UserName, Environment.MachineName })
        {
            text = name.Length > 1 ? Regex.Replace(text, $@"(?<!\w){Regex.Escape(name)}(?!\w)", "...", RegexOptions.IgnoreCase) : text;
        }
        return text;
    }

    [GeneratedRegex(@"\s+[\d.]+\s*GHz.*")]
    private static partial Regex Frequency();

    // All folders of a path. The name of the file stays, because it says more than nothing.
    [GeneratedRegex("""(?<![\w.:/])(?:[A-Za-z]:|\\\\[\w.-]+)?(?:[\\/][^\\/\s"'<>|:*?`]+)+(?=[\\/][^\\/\s"'<>|:*?`]+)""")]
    private static partial Regex FullPath();

    private static (string Version, string Commit) GetVersion(Type type)
        => type.Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+') is [var version, .. var commit] ? (version, commit is [var hash, ..] ? hash : "unknown") : ("unknown", "unknown");
}
