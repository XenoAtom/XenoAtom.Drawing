using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>What all other programs used while something was measured, in seconds of a core and of the GPU.</summary>
/// <param name="Seconds">How long this took.</param>
/// <param name="Cores">The time of the processor. A program that started and ended meanwhile only counts on Windows.</param>
/// <param name="Gpu">The time of the GPU that was measured, or null if this is not known, or if there was none.</param>
/// <param name="CoresByName">The time of the processor for each program.</param>
/// <param name="GpuByName">The time of the GPU for each program.</param>
/// <param name="WindowsCores">The time of the processor for the process System of Windows, which is not in <paramref name="Cores"/>.</param>
/// <param name="WindowsGpu">The time of the GPU for this process, which is not in <paramref name="Gpu"/>.</param>
internal sealed record OtherUse(double Seconds, double Cores, double? Gpu, Dictionary<string, double> CoresByName, Dictionary<string, double> GpuByName, double WindowsCores, double WindowsGpu)
{
    // A window or two of other programs use less than this. Work on the GPU delays a frame directly, so little of it is too much.
    private const double MaxCores = 2;
    private const double MaxGpu = 0.05;

    /// <summary>Gets whether the numbers cannot be trusted.</summary>
    public bool IsTooMuch => Cores > MaxCores * Seconds || Gpu > MaxGpu * Seconds;

    public static OtherUse Sum(IReadOnlyCollection<OtherUse> uses)
    {
        return new(uses.Sum(use => use.Seconds), uses.Sum(use => use.Cores), uses.Any(use => use.Gpu is null) ? null : uses.Sum(use => use.Gpu), Add(use => use.CoresByName), Add(use => use.GpuByName),
            uses.Sum(use => use.WindowsCores), uses.Sum(use => use.WindowsGpu));

        Dictionary<string, double> Add(Func<OtherUse, Dictionary<string, double>> get)
            => uses.SelectMany(get).GroupBy(program => program.Key).ToDictionary(programs => programs.Key, programs => programs.Sum(program => program.Value));
    }

    /// <summary>Gets the numbers, with the names of the programs that used the most.</summary>
    /// <param name="hasGpu">Whether a GPU was measured.</param>
    public string ToString(bool hasGpu)
    {
        var gpu = Gpu is { } time ? string.Create(CultureInfo.InvariantCulture, $"{time / Seconds * 100:F1} % of this GPU{FormatNames(GpuByName, 100, " %")}") : "an unknown part of this GPU";
        return string.Create(CultureInfo.InvariantCulture, $"{Cores / Seconds:F1} cores of the processor{FormatNames(CoresByName, 1, "")}{(hasGpu ? $" and {gpu}" : "")}{(OperatingSystem.IsWindows() ? $". The process System of Windows used {WindowsCores / Seconds:F1} cores{(hasGpu ? $" and {WindowsGpu / Seconds * 100:F1} %" : "")}" : "")}");
    }

    // The three that used the most
    private string FormatNames(Dictionary<string, double> programs, double factor, string unit)
    {
        var names = programs.Select(program => (Name: program.Key, Value: program.Value / Seconds * factor)).Where(program => program.Value >= 0.05).OrderByDescending(program => program.Value).Take(3)
            .Select(program => string.Create(CultureInfo.InvariantCulture, $"{program.Name} {program.Value:F1}{unit}")).ToArray();
        return names.Length == 0 ? "" : $" ({string.Join(", ", names)})";
    }
}

/// <summary>Counts the time that each program has used so far. The difference of two of them is an <see cref="OtherUse"/>.</summary>
internal sealed partial class OtherPrograms
{
    // Classes in place of counters, because the names of counters are in the language of Windows. The idle time has all cores.
    private const string WindowsScript = """
        'T ' + [DateTime]::UtcNow.Ticks
        Get-CimInstance Win32_PerfRawData_PerfProc_Process | ForEach-Object { 'P {0} {1} {2}' -f $_.IDProcess, $_.PercentProcessorTime, $_.Name }
        Get-CimInstance Win32_PerfRawData_GPUPerformanceCounters_GPUEngine | ForEach-Object { 'G {0} {1}' -f $_.RunningTime, $_.Name }
        """;

    // The number of the process System of Windows is always the same. It works for the program that is measured, such as on the textures of layers.
    private const int WindowsSystem = 4;

    private readonly Dictionary<int, (string Name, double Seconds)> _programs = [];
    private readonly Dictionary<(string Gpu, int Id), double> _gpu = [];
    private readonly double _time;
    private readonly double _idle = double.NaN;

    private OtherPrograms()
    {
        _time = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        if (OperatingSystem.IsWindows())
        {
            foreach (var line in Run("powershell", "-NoProfile", "-NonInteractive", "-Command", WindowsScript))
            {
                switch (line.Split(' ', 4))
                {
                    case ["T", var ticks]:
                        _time = ToSeconds(ticks);
                        break;
                    case ["P", _, var ticks, "Idle"]:
                        _idle = ToSeconds(ticks);
                        break;
                    case ["P", _, _, "_Total"]:
                        break;
                    case ["P", var id, var ticks, var name]:
                        _programs[ToInt32(id)] = (name.Split('#')[0], ToSeconds(ticks)); // The second program with a name has #1
                        break;
                    case ["G", var ticks, var name, ..] when WindowsEngine().Match(name) is { Success: true } engine:
                        AddGpu(engine.Groups[2].Value, ToInt32(engine.Groups[1].Value), ToSeconds(ticks));
                        break;
                }
            }
        }
        else
        {
            foreach (var line in Run("ps", "-A", "-o", "pid=", "-o", "time=", "-o", "comm="))
            {
                if (line.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is [var id, var time, var name])
                {
                    var seconds = time.Replace('-', ':').Split(':').Aggregate(0.0, static (sum, part) => sum * 60 + double.Parse(part, CultureInfo.InvariantCulture));
                    _programs[ToInt32(id)] = (Path.GetFileName(name), seconds);
                }
            }
        }
        if (OperatingSystem.IsMacOS())
        {
            foreach (var client in string.Join('\n', Run("ioreg", "-r", "-l", "-w", "0", "-c", "AGXDeviceUserClient")).Split("+-o "))
            {
                if (MacClient().Match(client) is { Success: true } id)
                {
                    AddGpu("", ToInt32(id.Groups[1].Value), MacTime().Matches(client).Sum(time => double.Parse(time.Groups[1].Value, CultureInfo.InvariantCulture)) / 1e9);
                }
            }
        }

        static int ToInt32(string text) => int.Parse(text, CultureInfo.InvariantCulture);

        static double ToSeconds(string ticks) => double.Parse(ticks, CultureInfo.InvariantCulture) / TimeSpan.TicksPerSecond;

        void AddGpu(string gpu, int id, double seconds) => CollectionsMarshal.GetValueRefOrAddDefault(_gpu, (gpu, id), out _) += seconds;
    }

    /// <summary>Counts, or returns null if this fails: it must never take the result of a measurement away.</summary>
    /// <param name="problem">Why it failed.</param>
    public static OtherPrograms? TryCount(out string? problem) => Try(static () => new OtherPrograms(), out problem);

    /// <summary>Counts again, and gets what all programs except this one used in between, or null if this fails.</summary>
    /// <param name="start">The earlier count.</param>
    /// <param name="hadChildren">Whether this program has started others, which have ended. They do not count, but neither does any other program that has ended.</param>
    /// <param name="problem">Why it failed.</param>
    public static OtherUse? TryGetUseSince(OtherPrograms start, bool hadChildren, out string? problem) => Try(() => new OtherPrograms().GetUseSince(start, hadChildren), out problem);

    private OtherUse GetUseSince(OtherPrograms start, bool hadChildren)
    {
        var own = Environment.ProcessId;
        var seconds = _time - start._time;
        var (cores, windowsCores, windowsGpu) = (new Dictionary<string, double>(), 0.0, 0.0);
        foreach (var (id, (name, time)) in _programs)
        {
            // A number can come back for another program.
            Add(cores, ref windowsCores, id, name, time - (start._programs.TryGetValue(id, out var before) && before.Name == name ? before.Seconds : 0));
        }

        // The GPU that this program used the most is the one that it measured. It used none if the driver is software.
        var gpu = new Dictionary<string, double>();
        var used = _gpu.Where(use => use.Key.Id == own).Select(use => (use.Key.Gpu, Seconds: use.Value - start._gpu.GetValueOrDefault(use.Key))).OrderByDescending(use => use.Seconds).FirstOrDefault();
        foreach (var ((name, id), time) in _gpu.Where(use => use.Key.Gpu == used.Gpu))
        {
            Add(gpu, ref windowsGpu, id, _programs.TryGetValue(id, out var program) ? program.Name : "?", time - start._gpu.GetValueOrDefault((name, id)));
        }

        var ownCores = _programs.TryGetValue(own, out var now) ? now.Seconds - start._programs.GetValueOrDefault(own).Seconds : 0;
        var all = hadChildren || double.IsNaN(_idle) ? cores.Values.Sum() : Math.Max(0, seconds * Environment.ProcessorCount - (_idle - start._idle) - ownCores - windowsCores);
        return new(seconds, all, used.Gpu is null ? null : gpu.Values.Sum(), cores, gpu, windowsCores, windowsGpu);

        void Add(Dictionary<string, double> programs, ref double windows, int id, string name, double time)
        {
            if (id == own || time <= 0)
            {
                return;
            }
            if (OperatingSystem.IsWindows() && id == WindowsSystem)
            {
                windows += time;
            }
            else
            {
                CollectionsMarshal.GetValueRefOrAddDefault(programs, name, out _) += time;
            }
        }
    }

    private static T? Try<T>(Func<T> function, out string? problem) where T : class
    {
        problem = null;
        try
        {
            return function();
        }
        catch (Exception exception)
        {
            problem = exception.Message;
            return null;
        }
    }

    private static string[] Run(string program, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, UseShellExecute = false })!;
        var lines = process.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        process.WaitForExit();
        return lines;
    }

    // Such as pid_1234_luid_0x00000000_0x0000D3A5_phys_0_eng_0_engtype_3D: the program, and the GPU. The type can have spaces.
    [GeneratedRegex("^pid_([0-9]+)_luid_(0x[0-9A-Fa-f]+_0x[0-9A-Fa-f]+_phys_[0-9]+)_")]
    private static partial Regex WindowsEngine();

    [GeneratedRegex("\"IOUserClientCreator\" = \"pid ([0-9]+)")]
    private static partial Regex MacClient();

    [GeneratedRegex("\"accumulatedGPUTime\"=([0-9]+)")]
    private static partial Regex MacTime();
}
