using System.Reflection;
using System.Runtime.Intrinsics.X86;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Exporters;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Loggers;
using BenchmarkDotNet.Running;
using BenchmarkDotNet.Toolchains.InProcess.Emit;
using Perfolizer.Horology;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>Marks benchmarks of loops that use the wider vectors of x64. There, <see cref="AllStudy"/> also runs them without these vectors.</summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class WideVectorsAttribute : Attribute;

/// <summary>Runs the benchmarks of one class for <see cref="AllStudy"/>.</summary>
internal static class BenchmarkStudy
{
    /// <summary>Gets all classes with benchmarks.</summary>
    public static Type[] GetAll()
        => [.. typeof(BenchmarkStudy).Assembly.GetTypes().Where(type => type.GetMethods().Any(method => method.IsDefined(typeof(BenchmarkAttribute)))).OrderBy(type => type.Name, StringComparer.Ordinal)];

    /// <summary>Gets the name of the part with these benchmarks.</summary>
    public static string GetName(Type type) => type.Name.Replace("Benchmarks", "");

    /// <summary>
    /// Creates the settings of all benchmarks: short runs, for a machine that has other work. Without the delay, the methods reach their highest
    /// tier during the warm-up. With it, some are still in a lower one when the measurement starts.
    /// </summary>
    public static Job CreateJob()
        => Job.Default.WithLaunchCount(1).WithWarmupCount(3).WithIterationCount(10).WithIterationTime(TimeInterval.FromMilliseconds(100)).WithEnvironmentVariable("DOTNET_TC_CallCountingDelayMs", "0");

    /// <summary>Runs all benchmarks of a class.</summary>
    /// <param name="type">The class.</param>
    /// <param name="isQuick">Whether each one runs only once, to see that it does.</param>
    /// <param name="notes">Gets a sentence about benchmarks that failed, if others did not.</param>
    /// <returns>A table in Markdown.</returns>
    /// <exception cref="InvalidOperationException">All of them failed.</exception>
    public static string Run(Type type, bool isQuick, List<string> notes)
    {
        var folder = Directory.CreateTempSubdirectory("xenoatom-drawing-").FullName;
        try
        {
            var logger = new AccumulationLogger();
            var isWide = type.IsDefined(typeof(WideVectorsAttribute));

            // The build of a program for each class takes far longer than a quick run. The variables need one, and so test this way too.
            var job = !isQuick ? CreateJob() : isWide ? Job.Dry : Job.Dry.WithToolchain(InProcessEmitToolchain.Default);
            var config = ManualConfig.CreateEmpty().AddColumnProvider(DefaultColumnProviders.Instance).AddExporter(MarkdownExporter.GitHub).AddLogger(logger).WithArtifactsPath(folder).AddJob(isWide ? job.WithId("All vectors") : job).HideColumns("EnvironmentVariables");
            if (isWide && Avx512F.IsSupported)
            {
                config.AddJob(job.WithEnvironmentVariable("DOTNET_EnableAVX512", "0").WithId("No AVX-512"));
            }
            if (isWide && Avx2.IsSupported)
            {
                config.AddJob(job.WithEnvironmentVariable("DOTNET_EnableAVX2", "0").WithId("No AVX2"));
            }

            var summary = BenchmarkRunner.Run(type, config);
            var failed = summary.BenchmarksCases.Where(benchmark => summary[benchmark] is not { Success: true }).Select(benchmark => benchmark.DisplayInfo).ToArray();
            if (failed.Length == summary.BenchmarksCases.Length)
            {
                // The errors of a build and of a benchmark are only in the log
                var lines = logger.GetLog().Split('\n').Where(line => line.Contains("error", StringComparison.OrdinalIgnoreCase) || line.Contains("exception", StringComparison.OrdinalIgnoreCase));
                throw new InvalidOperationException($"No benchmark ran. {string.Join(" ", summary.ValidationErrors.Select(error => error.Message).Concat(lines).Select(line => line.Trim()).Distinct().Take(3))}");
            }
            if (failed.Length > 0)
            {
                notes.Add($"These benchmarks failed: {string.Join(", ", failed)}");
            }

            // The file begins with the computer, which is the same for all parts, and with the instructions that each job can use.
            var text = File.ReadAllText(Directory.GetFiles(folder, "*-report-github.md", SearchOption.AllDirectories).Single()).ReplaceLineEndings("\n");
            var table = text[text.IndexOf("\n|", StringComparison.Ordinal)..].Trim();
            var jobs = text.Split("```")[1].Split('\n').SkipWhile(line => !line.Contains("[Host]", StringComparison.Ordinal)).Skip(1).Where(line => line.Contains(" : ", StringComparison.Ordinal)).Select(line => $"- {line.Trim()}");
            return config.GetJobs().Count() > 1 ? $"{table}\n\n{string.Join('\n', jobs)}" : table;
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
