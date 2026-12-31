using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using XenoAtom.Drawing.Testing.Svg;

namespace XenoAtom.Drawing.Svg.Tests;

/// <summary>Changes the files of both suites at random. A file is read, or refused with a reason, in a short time, and what was read can be drawn.</summary>
[TestClass]
public sealed partial class SvgRandomTests
{
    /// <summary>One file can take so long, also on a slow computer without SIMD that runs other tests.</summary>
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(20);

    private static readonly string[] s_numbers =
        ["0", "-1", "1e308", "-1e308", "1e-308", "5e153", "-1e160", "1e-100", "1e17", "1e39", "4e9", "2147483648", "-2147483649", "NaN", "Infinity", "1e999", "0.000001", "100000", "1000000%", "-50%", "1e20em", "", " ", "1,2,3"];

    private static readonly string[] s_pieces =
    [
        "calc(", "min(", "clamp(", "var(--a", "var(--b", "rgb(", "oklch(", "color(xyz-d50", "circle(", "ellipse(", "inset(", "polygon(evenodd", "path('M0 0H9V9'", "translate(", "rotate3d(", "scale(", "url(#a", "(", ")", ")",
        ")", ",", ",", "/", "*", " + ", " - ", " ", "1px", "50%", "3", "-1e308px", "1e-300", "9turn", "none", "auto", "at", "round", "closest-side", "stroke-box", "currentColor", "'", "0",
    ];

    private static readonly string[] s_properties =
        ["fill", "stroke", "clip-path", "transform", "transform-box", "transform-origin", "x", "width", "r", "rx", "d", "font-size", "stroke-width", "stroke-dasharray", "opacity", "filter", "marker-end", "--a", "--a", "--b", "--b"];

    private static readonly SvgOptions s_options = new() { Fonts = SvgFile.Fonts, MaxLength = 1 << 20, MaxElements = 5_000, MaxImageBytes = 1 << 24 };

    public required TestContext TestContext { get; init; }

    [GeneratedRegex(@"[-+]?(\d*\.)?\d+(e[-+]?\d+)?", RegexOptions.IgnoreCase)]
    private static partial Regex Number { get; }

    [GeneratedRegex(@"""[^""<>]*""")]
    private static partial Regex Value { get; }

    [GeneratedRegex(@"\bid=""([^""]*)""")]
    private static partial Regex Id { get; }

    [GeneratedRegex(@"#[\w-]+")]
    private static partial Regex Link { get; }

    [GeneratedRegex(@"<[^<>!?]+>")]
    private static partial Regex Tag { get; }

    // XENOATOM_DRAWING_SVG_ROUNDS and XENOATOM_DRAWING_SVG_SEED are for a longer run.
    [TestMethod]
    [Timeout(15 * 60 * 1000)]
    public void ChangedFiles_AreReadOrRefused()
    {
        List<(string Name, byte[] Data)> files = [.. SvgSuite.ReadFiles(), .. SvgReferenceSuite.ReadFiles()];
        var rounds = int.Parse(Environment.GetEnvironmentVariable("XENOATOM_DRAWING_SVG_ROUNDS") ?? "1", CultureInfo.InvariantCulture);
        var seed = int.Parse(Environment.GetEnvironmentVariable("XENOATOM_DRAWING_SVG_SEED") ?? "1", CultureInfo.InvariantCulture);
        var (read, slowest, slowestName) = (0, TimeSpan.Zero, "");
        var gate = new Lock();
        Parallel.For(0, files.Count * rounds, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount) }, i =>
        {
            var (name, data) = files[i % files.Count];
            var random = new Random(HashCode(seed, i));
            var changed = Change(data, random);
            var start = Stopwatch.GetTimestamp();
            try
            {
                var isRead = SvgPicture.TryParse(changed, s_options, out var svg, out var error);
                Assert.AreEqual(isRead, error is null);
                if (isRead)
                {
                    var recorder = new PictureRecorder();
                    recorder.Draw(svg!.Picture, 1_000_000, Matrix3x2F64.CreateScale(Math.Min(1, 64 / Math.Max(svg.Size.Width, svg.Size.Height))));
                    recorder.ToBitmap(new(64, 64));
                    Interlocked.Increment(ref read);
                }
            }
            catch (Exception ex)
            {
                throw new AssertFailedException($"{name}, file {i} with seed {seed}: {ex}\n{Save(changed)}", ex);
            }
            var time = Stopwatch.GetElapsedTime(start);
            Assert.IsLessThan(s_limit, time, $"{name}, file {i} with seed {seed}: {Save(changed)}");
            lock (gate)
            {
                (slowest, slowestName) = time > slowest ? (time, $"{name}, file {i}") : (slowest, slowestName);
            }
        });
        TestContext.WriteLine($"{read} of {files.Count * rounds} files were read. The slowest took {slowest.TotalMilliseconds:0} ms: {slowestName}");
        Assert.IsGreaterThan(files.Count * rounds / 4, read, "Too many files are damaged so much that nothing is tested");
    }

    // The one of the runtime is another one in each process.
    private static int HashCode(int seed, int index) => unchecked(seed * 1_000_003 ^ index * 7919);

    private static string Save(byte[] data)
    {
        var path = Path.Combine(Path.GetTempPath(), $"svg-{Guid.NewGuid():N}.svg");
        File.WriteAllBytes(path, data);
        return path;
    }

    private static byte[] Change(byte[] data, Random random)
    {
        var text = Encoding.UTF8.GetString(data);
        for (var count = random.Next(1, 5); count > 0; count--)
        {
            var kind = random.Next(10);
            text = kind switch
            {
                < 3 => Replace(text, Number, _ => s_numbers[random.Next(s_numbers.Length)]),
                3 => Replace(text, Value, _ => $"\"{(random.Next(2) == 0 ? s_numbers[random.Next(s_numbers.Length)] : "none")}\""),
                4 => Replace(text, Link, _ => Id.Matches(text) is { Count: > 0 } ids ? "#" + ids[random.Next(ids.Count)].Groups[1].Value : "#"),
                5 => Replace(text, Tag, match => random.Next(3) switch { 0 => "", 1 => match.Value + match.Value, _ => match.Value.Replace("/>", ">") }),
                6 => Move(text),
                8 => Replace(text, Value, _ => $"\"{Compose()}\""),
                9 => Replace(text, Tag, match => match.Value.StartsWith("</") ? match.Value : match.Value.Insert(match.Value.EndsWith("/>") ? match.Value.Length - 2 : match.Value.Length - 1,
                    $" style=\"{string.Join(';', Enumerable.Range(0, random.Next(1, 6)).Select(_ => $"{s_properties[random.Next(s_properties.Length)]}:{Compose()}"))}\"")),
                _ => text,
            };
            if (kind == 7)
            {
                data = Encoding.UTF8.GetBytes(text);
                for (var i = random.Next(1, 6); i > 0; i--)
                {
                    data[random.Next(data.Length)] = (byte)random.Next(256);
                }
                text = Encoding.Latin1.GetString(data);
            }
        }
        return Encoding.UTF8.GetBytes(text);

        // A value of CSS, which is hardly ever valid
        string Compose() => string.Concat(Enumerable.Range(0, random.Next(1, 12)).Select(_ => s_pieces[random.Next(s_pieces.Length)]));

        string Replace(string text, Regex what, MatchEvaluator with)
        {
            var matches = what.Matches(text);
            var chosen = matches.Count == 0 ? -1 : matches[random.Next(matches.Count)].Index;
            return what.Replace(text, match => match.Index == chosen ? with(match) : match.Value);
        }

        // A part of the file stands at another place
        string Move(string text)
        {
            var start = random.Next(text.Length);
            var part = text.Substring(start, random.Next(Math.Min(200, text.Length - start)));
            return text.Insert(random.Next(text.Length), part);
        }
    }
}
