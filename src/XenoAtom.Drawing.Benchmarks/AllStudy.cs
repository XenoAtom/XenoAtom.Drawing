using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using XenoAtom.Drawing.Benchmarks.Rendering;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>
/// Measures all that decides something, and writes one file, so that two computers can be compared: the benchmarks of the processor, and for each
/// GPU all scenes with all renderers. It finds all of them by itself, so a new one needs no change here. Each part runs in a process of its own,
/// because the JIT makes the code of a part for what it has seen before, and because a driver that ends the process then only costs one part.
/// </summary>
internal static class AllStudy
{
    private const string ProcessorGroup = "Processor";
    private const string GpuGroup = "GPU";

    private static readonly TimeSpan s_maxTime = TimeSpan.FromMinutes(20);
    private static readonly JsonSerializerOptions s_json = new() { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    /// <summary>Runs the command.</summary>
    /// <param name="arguments">A file, names of parts, and options.</param>
    /// <param name="onlyBestGpu">Whether only the parts of one GPU are wanted.</param>
    /// <returns>The exit code of the process: 0 if every part has a result.</returns>
    public static int Run(string[] arguments, bool onlyBestGpu)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; // For the numbers in the texts of other libraries
        if (!Options.TryParse(arguments, out var options, out var error))
        {
            Console.Error.WriteLine(error);
            return 1;
        }

        List<string> notes = [];
        List<MeasuredGpu> gpus = [];
        if (onlyBestGpu || options.HasGroup(GpuGroup))
        {
            try
            {
                using var manager = GraphicsManager.Create();
                gpus = FindGpus(manager, options.Adapter, onlyBestGpu);
            }
            catch (Exception exception) when (!onlyBestGpu && options.Adapter is null)
            {
                notes.Add($"No GPU can be used with Vulkan: {exception.GetBaseException().Message}");
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception.GetBaseException().Message);
                return 1;
            }
        }

        List<Part> parts = [];
        if (!onlyBestGpu && options.HasGroup(ProcessorGroup))
        {
            parts.AddRange(BenchmarkStudy.GetAll().Select(type => new Part(BenchmarkStudy.GetName(type), null)));
        }
        parts.AddRange(gpus.Where(gpu => gpu.IsMeasured).SelectMany(gpu => GpuStudy.GetParts().Select(name => new Part(name, gpu))));

        var report = new AllReport(gpus, notes, options.IsQuick, onlyBestGpu);
        var file = Path.GetFullPath(options.File ?? report.DefaultFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var partsFile = Path.ChangeExtension(file, ".parts.json");
        if (MeasuredResults.Load(partsFile, options.IsQuick) is not { } results)
        {
            Console.Error.WriteLine($"{file} has the numbers of a full run, and this run cannot go on with them, because it is {(options.IsQuick ? "a quick run" : "another build of this program")}. Choose another file, or delete {partsFile}.");
            return 1;
        }

        // Without names, all that is missing. With names, these parts, and what they need from others.
        var isNamed = (Part part) => options.Names.Contains(part.Name, StringComparer.OrdinalIgnoreCase);
        Part[] missing = [.. parts.Where(part => results.Find(part) is not { Error: null })];
        Part[] wanted = options.Names.Count == 0 ? missing : [.. parts.Where(part => isNamed(part) || missing.Contains(part) && part.IsNeededByOthers && parts.Any(other => other.Gpu == part.Gpu && isNamed(other)))];

        foreach (var line in report.Describe())
        {
            Console.WriteLine(line);
        }
        Console.WriteLine($"Writes {file}");
        if (missing.Length < parts.Count)
        {
            Console.WriteLine($"{parts.Count - missing.Length} of {parts.Count} parts are in this file already.");
        }
        foreach (var group in wanted.GroupBy(part => part.Gpu))
        {
            Console.WriteLine($"Parts for {group.Key?.Name ?? "the processor"}: {string.Join(' ', group.Select(part => part.Argument))}");
        }

        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < wanted.Length; i++)
        {
            var part = wanted[i];
            Console.Write($"{i + 1} of {wanted.Length}, {part}: ");
            var result = Measure(part, options, results);
            results.Set(part, result);
            Console.WriteLine(result.Error is null ? string.Create(CultureInfo.InvariantCulture, $"{result.Seconds:F0} s") : $"FAILED. {result.Error}");
            Write(); // After each part, so that nothing is lost if the run is stopped
        }
        Write();

        var failed = parts.Count(part => results.Find(part) is { Error: not null });
        if (failed > 0)
        {
            Console.WriteLine($"WARNING: {failed} parts failed. The file says why. The same command tries them again.");
        }
        if (options.IsQuick)
        {
            if (report.IsDisturbed(parts, results))
            {
                Console.WriteLine("WARNING: Other programs used too much of the computer. The file names them. Close them before the full run.");
            }
        }
        else if (report.GetDisturbedParts(parts, results) is { Length: > 0 } disturbed)
        {
            Console.WriteLine($"WARNING: Other programs used too much of the computer during these parts. Close them, and add these names to the same command to measure the parts again: {disturbed}");
        }
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Done after {Stopwatch.GetElapsedTime(start).TotalMinutes:F1} minutes: {file}"));
        return failed == 0 ? 0 : 1;

        void Write()
        {
            results.Save();
            File.WriteAllText(file, report.Format(parts, results));
        }
    }

    /// <summary>Measures one part, in the process that <see cref="Run"/> has started for it.</summary>
    /// <param name="requestFile">The file with the <see cref="PartRequest"/>.</param>
    /// <returns>The exit code of the process.</returns>
    public static int RunPart(string requestFile)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var request = JsonSerializer.Deserialize<PartRequest>(File.ReadAllText(requestFile), s_json)!;
        var result = new PartResult();
        try
        {
            var start = OtherPrograms.TryCount(out var problem);
            if (request.IsGpu)
            {
                GpuStudy.Measure(request, result);
            }
            else
            {
                Console.SetOut(TextWriter.Null); // Some benchmarks write what they have prepared
                result.Text = BenchmarkStudy.Run(BenchmarkStudy.GetAll().Single(type => BenchmarkStudy.GetName(type) == request.Name), request.IsQuick, result.Notes);
            }
            result.Others = start is null ? null : OtherPrograms.TryGetUseSince(start, hadChildren: !request.IsGpu || request.Name == NewPipelineStudy.Part, out problem);
            result.OthersProblem = problem;
        }
        catch (Exception exception)
        {
            result.Error = exception.GetBaseException().Message;
        }
        File.WriteAllText(request.ResultFile, JsonSerializer.Serialize(result, s_json));
        return 0;
    }

    // The ones to measure are the best one or the one of the option, and otherwise all that are no software.
    private static List<MeasuredGpu> FindGpus(GraphicsManager manager, string? name, bool onlyBest)
    {
        var adapters = manager.Adapters.ToArray();
        var chosen = name is not null ? GpuChoice.Find(manager, name) : onlyBest || adapters.All(adapter => !adapter.IsSupported || adapter.Kind == GraphicsAdapterKind.Cpu) ? Array.IndexOf(adapters, GpuChoice.GetAdapter(manager)) : -1;
        return [.. adapters.Select((adapter, i) => new MeasuredGpu(i, adapter.DeviceName, GpuReport.Describe(adapter), adapter.Kind == GraphicsAdapterKind.Cpu, chosen >= 0 ? i == chosen : adapter.IsSupported && adapter.Kind != GraphicsAdapterKind.Cpu))];
    }

    private static PartResult Measure(Part part, Options options, MeasuredResults results)
    {
        var request = new PartRequest(part.Name) { IsGpu = part.Gpu is not null, IsQuick = options.IsQuick, IsDebug = options.IsDebug, Images = options.Images };
        if (part.Gpu is null)
        {
            return Start(part, request);
        }

        // All parts of a GPU get the load that its clock needs, and only the renderers that run
        request = request with
        {
            Load = results.Find(new(GpuStudy.ClockPart, part.Gpu))?.Clock?.Layers ?? request.Load,
            Without = [.. GpuStudy.OtherRenderers.Where(name => results.Find(new(name, part.Gpu)) is { Error: not null })],
        };
        var result = Start(part, request);
        if (result.Error is not null && !part.IsNeededByOthers && request.Without.Length < GpuStudy.OtherRenderers.Length)
        {
            Console.Write($"FAILED. {result.Error} Again with only one renderer: ");
            var problem = result.Error;
            result = Start(part, request with { Without = GpuStudy.OtherRenderers });
            result.Notes.Add($"This has only the numbers of our renderer, because the first try with all of them failed: {problem}");
        }
        return result;
    }

    private static PartResult Start(Part part, PartRequest request)
    {
        var folder = Directory.CreateTempSubdirectory("xenoatom-drawing-").FullName;
        var start = Stopwatch.GetTimestamp();
        PartResult? result = null;
        string? problem;
        try
        {
            request = request with { ResultFile = Path.Combine(folder, "result.json") };
            var requestFile = Path.Combine(folder, "request.json");
            File.WriteAllText(requestFile, JsonSerializer.Serialize(request, s_json));
            var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            if (Path.GetFileNameWithoutExtension(info.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            {
                info.ArgumentList.Add(typeof(AllStudy).Assembly.Location); // Started with "dotnet <file>.dll"
            }
            info.ArgumentList.Add("part");
            info.ArgumentList.Add(requestFile);
            info.Environment[GpuChoice.Variable] = part.Gpu?.Number.ToString(CultureInfo.InvariantCulture);
            using var process = Process.Start(info)!;
            if (process.WaitForExit(s_maxTime))
            {
                result = File.Exists(request.ResultFile) ? JsonSerializer.Deserialize<PartResult>(File.ReadAllText(request.ResultFile), s_json) : null;
                problem = $"The process ended with the code 0x{process.ExitCode:X8}.";
            }
            else
            {
                process.Kill(entireProcessTree: true);
                problem = string.Create(CultureInfo.InvariantCulture, $"It was not done after {s_maxTime.TotalMinutes} minutes.");
            }
        }
        catch (Exception exception) // A part never ends the run
        {
            problem = exception.GetBaseException().Message;
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        result ??= new() { Error = problem };
        if (result.Error is null && part.Gpu is not null && result.Gpu != part.Gpu.Description)
        {
            result = new() { Error = $"It ran on another GPU: {result.Gpu}" };
        }
        result.Seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
        return result;
    }

    private sealed record Options
    {
        /// <summary>Gets the file to write.</summary>
        public string? File { get; init; }

        /// <summary>Gets a part of the name of a GPU, or its number.</summary>
        public string? Adapter { get; init; }

        /// <summary>Gets the folder for the pictures of the scenes.</summary>
        public string? Images { get; init; }

        /// <summary>Gets the parts to measure again, or none for all that are missing.</summary>
        public IReadOnlyList<string> Names { get; init; } = [];

        /// <summary>Gets the groups to measure, or none for all.</summary>
        public IReadOnlyList<string> Groups { get; init; } = [];

        /// <summary>Gets whether everything runs only a few times, to see that it does.</summary>
        public bool IsQuick { get; init; }

        /// <summary>Gets whether the validation layer of Vulkan is on.</summary>
        public bool IsDebug { get; init; }

        public bool HasGroup(string name) => Groups.Count == 0 || Groups.Contains(name);

        public static bool TryParse(string[] arguments, out Options options, out string error)
        {
            options = new();
            error = "";
            string[] groups = [ProcessorGroup, GpuGroup];
            string[] names = [.. BenchmarkStudy.GetAll().Select(BenchmarkStudy.GetName), .. GpuStudy.GetParts()];
            for (var i = 0; i < arguments.Length; i++)
            {
                var argument = arguments[i];
                if (argument is "--adapter" or "--images" && i == arguments.Length - 1)
                {
                    error = $"A value is missing after {argument}.";
                    return false;
                }
                if (argument.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                {
                    options = options with { File = argument };
                }
                else if (groups.FirstOrDefault(name => name.Equals(argument, StringComparison.OrdinalIgnoreCase)) is { } group)
                {
                    options = options with { Groups = [.. options.Groups, group] };
                }
                else if (names.Contains(argument, StringComparer.OrdinalIgnoreCase))
                {
                    options = options with { Names = [.. options.Names, argument] };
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
                        default:
                            error = $"'{argument}' is neither a file that ends with .md, nor one of the groups {string.Join(" and ", groups)}, nor one of the parts {string.Join(' ', names.Select(name => new Part(name, null).Argument))}. The options are --adapter <name or number>, --images <folder>, --quick and --debug.";
                            return false;
                    }
                }
            }
            return true;
        }
    }
}

/// <summary>A GPU of this computer.</summary>
/// <param name="Number">What chooses it.</param>
/// <param name="Name">Its name.</param>
/// <param name="Description">Its name, kind and driver.</param>
/// <param name="IsSoftware">Whether the processor does its work.</param>
/// <param name="IsMeasured">Whether this run measures it.</param>
internal sealed record MeasuredGpu(int Number, string Name, string Description, bool IsSoftware, bool IsMeasured);

/// <summary>What one process measures.</summary>
/// <param name="Name">The name, which can follow the command.</param>
/// <param name="Gpu">The GPU, or null for benchmarks of the processor.</param>
internal sealed record Part(string Name, MeasuredGpu? Gpu)
{
    /// <summary>Gets whether the other parts of the GPU need its result.</summary>
    public bool IsNeededByOthers => Gpu is not null && (Name == GpuStudy.ClockPart || GpuStudy.OtherRenderers.Contains(Name));

    /// <summary>Gets the name in the file with the results. With another driver, a part must run again.</summary>
    public string Key => Gpu is null ? Name : string.Create(CultureInfo.InvariantCulture, $"{Gpu.Number}: {Gpu.Description}: {Name}");

    /// <summary>Gets the name as it follows the command.</summary>
    public string Argument => Name.Contains(' ') ? $"\"{Name}\"" : Name;

    public override string ToString() => Gpu is null ? Name : $"{Name} on {Gpu.Name}";
}

/// <summary>What the process for a part has to do.</summary>
/// <param name="Name">The name of the part.</param>
internal sealed record PartRequest(string Name)
{
    /// <summary>Gets whether it is a part of <see cref="GpuStudy"/>. The variable of <see cref="GpuChoice"/> names the GPU.</summary>
    public bool IsGpu { get; init; }

    /// <summary>Gets whether everything runs only a few times.</summary>
    public bool IsQuick { get; init; }

    /// <summary>Gets whether the validation layer of Vulkan is on.</summary>
    public bool IsDebug { get; init; }

    /// <summary>Gets the folder for the pictures, or null.</summary>
    public string? Images { get; init; }

    /// <summary>Gets the value for <see cref="GpuLoad.Layers"/>.</summary>
    public int Load { get; init; } = 100;

    /// <summary>Gets the names of the renderers that do not run here.</summary>
    public string[] Without { get; init; } = [];

    /// <summary>Gets where to write the <see cref="PartResult"/>.</summary>
    public string ResultFile { get; init; } = "";
}

/// <summary>What the process for one part has measured.</summary>
internal sealed class PartResult
{
    /// <summary>Gets or sets why there are no numbers.</summary>
    public string? Error { get; set; }

    /// <summary>Gets or sets how long the whole process took.</summary>
    public double Seconds { get; set; }

    /// <summary>Gets or sets what other programs used meanwhile, or null if this is not known.</summary>
    public OtherUse? Others { get; set; }

    /// <summary>Gets or sets why it is not known.</summary>
    public string? OthersProblem { get; set; }

    /// <summary>Gets sentences about what did not run.</summary>
    public List<string> Notes { get; init; } = [];

    /// <summary>Gets or sets a result that is finished Markdown.</summary>
    public string? Text { get; set; }

    /// <summary>Gets or sets the title of <see cref="Text"/>, for a part of a GPU.</summary>
    public string? Title { get; set; }

    /// <summary>Gets or sets the GPU that the process used.</summary>
    public string? Gpu { get; set; }

    /// <summary>Gets or sets whether the clock was steady, from the part that checks it.</summary>
    public ClockCheck? Clock { get; set; }

    public List<LayerTime> Layers { get; init; } = [];

    public List<SceneTime> Scenes { get; init; } = [];

    public List<PictureDifference> Pictures { get; init; } = [];
}

/// <summary>The results of all parts, in a file beside the one with the tables. So a run can go on after it was stopped, and a part can be measured again.</summary>
internal sealed class MeasuredResults
{
    private static readonly JsonSerializerOptions s_json = new() { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    private string _file = "";

    /// <summary>Gets what tells one build of the program from another one: their numbers must not be in one file.</summary>
    public string Program { get; init; } = GetProgram();

    /// <summary>Gets whether these are the numbers of a quick run.</summary>
    public bool IsQuick { get; init; }

    /// <summary>Gets the results by <see cref="Part.Key"/>.</summary>
    public Dictionary<string, PartResult> Parts { get; init; } = [];

    /// <summary>Reads the results of an earlier run, or starts with none.</summary>
    /// <returns>The results, or null if the file has the ones of a full run that this one cannot go on with. They took long, so they are not replaced.</returns>
    public static MeasuredResults? Load(string file, bool isQuick)
    {
        MeasuredResults? results = null;
        if (File.Exists(file))
        {
            try
            {
                results = JsonSerializer.Deserialize<MeasuredResults>(File.ReadAllText(file), s_json);
            }
            catch (JsonException) // Another build wrote it
            {
                return null;
            }
            if (results is not null && (results.Program != GetProgram() || results.IsQuick != isQuick))
            {
                if (!results.IsQuick)
                {
                    return null;
                }
                results = null;
            }
        }
        results ??= new() { IsQuick = isQuick };
        results._file = file;
        return results;
    }

    public void Save()
    {
        // If the run is stopped here, the file is the old one or the new one.
        var newFile = _file + ".new";
        File.WriteAllText(newFile, JsonSerializer.Serialize(this, s_json));
        File.Move(newFile, _file, overwrite: true);
    }

    public PartResult? Find(Part part) => Parts.GetValueOrDefault(part.Key);

    public void Set(Part part, PartResult result) => Parts[part.Key] = result;

    // The commit is not enough, because a change may not be committed yet.
    private static string GetProgram()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in Directory.GetFiles(AppContext.BaseDirectory, "XenoAtom.Drawing*.dll").Order(StringComparer.Ordinal))
        {
            hash.AppendData(File.ReadAllBytes(file));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
