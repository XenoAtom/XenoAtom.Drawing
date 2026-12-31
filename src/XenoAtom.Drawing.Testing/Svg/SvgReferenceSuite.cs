using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using XenoAtom.Drawing.Svg;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Testing.Svg;

/// <summary>
/// Files of web-platform-tests, the tests that browsers share. Each file has a second one that says the same in a simpler way, and both must give the same picture.
/// So nobody else draws the picture that is expected. <c>Suite/readme.md</c> says which files these are.
/// </summary>
/// <remarks>It finds nothing if both files are wrong in the same way, as when a part is left out of both.</remarks>
public static partial class SvgReferenceSuite
{
    /// <summary>The window of a browser that runs these tests. A file without a size fills it.</summary>
    private static readonly Size32 s_window = new(800, 600);
    private static readonly string s_folder = Path.Combine(AppContext.BaseDirectory, "Svg", "Suite");

    /// <summary>Draws all files without a GPU, and compares each one with its reference.</summary>
    /// <param name="output">A folder for all results and for pictures of what differs, or <c>null</c>.</param>
    public static List<SvgResult> Run(string? output)
    {
        var differences = File.ReadLines(Path.Combine(s_folder, "wpt-differences.txt")).Where(line => !line.StartsWith('#')).Select(line => line.Split(": ", 3)).ToDictionary(parts => parts[0], parts => parts[1]);
        var files = ReadArchive();
        // Ahem has a square for each letter
        var fonts = FontCollection.FromFaces(FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)), FontFace.Load(files["fonts/Ahem.ttf"]));

        var tests = Encoding.UTF8.GetString(files["tests.txt"]).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split(' ')).ToArray();
        var references = new ConcurrentDictionary<string, Lazy<Drawing>>(); // Many files share one
        var results = new ConcurrentBag<SvgResult>();
        Parallel.ForEach(tests, test =>
        {
            var name = test[1][..^4];
            var actual = Draw(test[1], files, fonts);
            var expected = references.GetOrAdd(test[2], path => new(() => Draw(path, files, fonts))).Value;
            var comparison = new SvgComparison(new Bitmap(s_window, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, MemoryMarshal.AsBytes(expected.Pixels.AsSpan())), actual.Pixels, s_window.Width);
            var isRight = comparison.IsSame == (test[0] == "match");
            var omissions = string.Join(", ", actual.Omissions.Union(expected.Omissions));

            var isListed = differences.TryGetValue(name, out var numbers);
            var result = isListed ? !isRight && comparison.IsAs(numbers!) ? new SvgResult(name, SvgOutcome.Explained, comparison.ToString())
                    : new(name, SvgOutcome.Different, $"{comparison}, but {numbers} in the list of differences")
                : isRight ? new(name, SvgOutcome.Same, comparison.ToString())
                : omissions == "" ? new(name, SvgOutcome.Different, comparison.ToString())
                : new(name, SvgOutcome.NotSupported, omissions);
            results.Add(result with { Values = comparison.Values });
            if (output is not null && !isRight)
            {
                comparison.Save(Path.Combine(output, name.Replace('/', '_') + ".png"));
            }
        });

        List<SvgResult> all = [.. results, .. differences.Keys.Except(results.Select(result => result.Name)).Select(name => new SvgResult(name, SvgOutcome.Different, "in the list of differences, but not in the suite"))];
        all.Sort((left, right) => string.CompareOrdinal(left.Name, right.Name));
        if (output is not null)
        {
            File.WriteAllLines(Path.Combine(output, "results.txt"), all.Select(result => $"{result.Outcome}\t{result.Name}\t{result.Text}"));
        }
        return all;
    }

    private sealed record Drawing(ColorRgba8[] Pixels, string[] Omissions);

    /// <summary>Reads the tests and their references, for who does something else with them.</summary>
    public static List<(string Name, byte[] Data)> ReadFiles()
        => [.. ReadArchive().Where(static file => file.Key.EndsWith(".svg")).OrderBy(static file => file.Key, StringComparer.Ordinal).Select(static file => (file.Key[..^4], file.Value))];

    private static Dictionary<string, byte[]> ReadArchive()
    {
        var files = new Dictionary<string, byte[]>();
        using var archive = ZipFile.OpenRead(Path.Combine(s_folder, "wpt.zip"));
        foreach (var entry in archive.Entries)
        {
            using var stream = entry.Open();
            var data = new MemoryStream();
            stream.CopyTo(data);
            files.Add(entry.FullName, data.ToArray());
        }
        return files;
    }

    private static Drawing Draw(string path, Dictionary<string, byte[]> files, FontCollection fonts)
    {
        // The address is only there to resolve the links. Nothing opens it.
        var address = new Uri("http://wpt/" + path);
        var svg = SvgPicture.Parse(FillWindow(Encoding.UTF8.GetString(files[path])), new SvgOptions
        {
            Fonts = fonts,
            LoadImage = link => Uri.TryCreate(address, link, out var target) && !target.AbsolutePath.EndsWith(".svg") && files.TryGetValue(target.AbsolutePath[1..], out var data) ? Bitmap.Decode(data) : null,
        });
        var recorder = new PictureRecorder();
        recorder.FillRect(new RectF64(0, 0, s_window.Width, s_window.Height), Colors.White);
        recorder.Draw(svg.Picture);
        var bitmap = recorder.ToBitmap(s_window, new RenderOptions { BlendSpace = BlendSpace.EncodedSrgb }).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        return new(MemoryMarshal.Cast<byte, ColorRgba8>(bitmap.Pixels).ToArray(), [.. svg.Omissions.ToArray().Select(omission => omission.Feature)]);
    }

    /// <summary>Gives the root the size that it has in the window of a browser. A picture has no window, and takes the size of its <c>viewBox</c> instead.</summary>
    private static string FillWindow(string text)
    {
        var root = Root.Match(text);
        var tag = SetSize(SetSize(root.Value, "width", s_window.Width), "height", s_window.Height);
        return string.Concat(text.AsSpan(0, root.Index), tag, text.AsSpan(root.Index + root.Length));

        static string SetSize(string tag, string name, int whole)
        {
            var size = Regex.Match(tag, $@"\s{name}\s*=\s*[""']\s*([^""']*?)(%?)\s*[""']");
            if (size.Success && size.Groups[2].Length == 0)
            {
                return tag;
            }
            var value = size.Success ? whole * double.Parse(size.Groups[1].ValueSpan, CultureInfo.InvariantCulture) / 100 : whole;
            return (size.Success ? tag.Remove(size.Index, size.Length) : tag).Insert("<svg".Length, string.Create(CultureInfo.InvariantCulture, $" {name}=\"{value}\""));
        }
    }

    [GeneratedRegex("""<svg\b("[^"]*"|'[^']*'|[^>"'])*>""")]
    private static partial Regex Root { get; }
}
