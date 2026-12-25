using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Benchmarks;

// Times paths, tiles, colors and files, in one process and in turns. The JIT then has a profile of all kinds of paths, as in a program that
// draws, and not of a single one. From the folder `src`:
//
// dotnet run -c Release --project XenoAtom.Drawing.Benchmarks.Native                       the JIT with a profile
// DOTNET_TieredPGO=0 dotnet run -c Release --project XenoAtom.Drawing.Benchmarks.Native    the JIT without one
// dotnet publish -c Release --project XenoAtom.Drawing.Benchmarks.Native -p:PublishAot=true --use-current-runtime    a program of NativeAOT
//
// The number of rounds can follow, then parts of names: only the cases that contain one of them run.
var roundCount = 40;
if (args is [var first, .. var names] && int.TryParse(first, CultureInfo.InvariantCulture, out var number))
{
    roundCount = Math.Max(1, number);
    args = names;
}
var shortestRound = TimeSpan.FromMilliseconds(1);
// The JIT waits for a tenth of a second without new methods before it makes the final code. NativeAOT has it from the start.
var warmUp = TimeSpan.FromSeconds(RuntimeFeature.IsDynamicCodeCompiled ? 1.5 : 0.1);

var cases = Cases.Create().Concat(DrawingCases.Create()).Where(c => args.Length == 0 || args.Any(a => c.Name.Contains(a, StringComparison.OrdinalIgnoreCase))).ToArray();
var sum = 0.0;
for (var start = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(start) < warmUp;)
{
    foreach (var (_, run) in cases)
    {
        sum += run();
    }
}

var counts = Array.ConvertAll(cases, c => GetCount(c.Run));
var times = Array.ConvertAll(cases, _ => new double[roundCount]);
for (var round = 0; round < roundCount; round++)
{
    for (var i = 0; i < cases.Length; i++)
    {
        times[i][round] = Time(cases[i].Run, counts[i]).TotalNanoseconds / counts[i];
    }
}

Console.WriteLine($"{(RuntimeFeature.IsDynamicCodeCompiled ? "JIT" : "NativeAOT")}, nanoseconds: the median of {roundCount} rounds, and the fastest one");
for (var i = 0; i < cases.Length; i++)
{
    Array.Sort(times[i]);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{cases[i].Name,-28}{times[i][roundCount / 2],14:0.0}{times[i][0],14:0.0}"));
}
return double.IsNaN(sum) ? 1 : 0;

// How many calls a round needs.
int GetCount(Func<double> run)
{
    for (var count = 1; ; count *= 2)
    {
        if (Time(run, count) >= shortestRound)
        {
            return count;
        }
    }
}

TimeSpan Time(Func<double> run, int count)
{
    var start = Stopwatch.GetTimestamp();
    for (var i = 0; i < count; i++)
    {
        sum += run();
    }
    return Stopwatch.GetElapsedTime(start);
}
