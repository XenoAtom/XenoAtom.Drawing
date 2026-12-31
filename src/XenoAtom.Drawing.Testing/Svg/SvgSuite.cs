using System.IO.Compression;
using XenoAtom.Drawing.Svg;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Testing.Svg;

/// <summary>Draws a picture into transparent pixels.</summary>
/// <param name="picture">The picture.</param>
/// <param name="size">The number of pixels.</param>
/// <returns>The pixels, which mix the numbers of sRGB as SVG says: the numbers of sRGB, which are multiplied by their alpha.</returns>
public delegate ColorRgba8[] SvgRenderer(Picture picture, Size32 size);

/// <summary>What became of a file.</summary>
public enum SvgOutcome
{
    /// <summary>The picture is the one of resvg, except for the errors that both have at edges.</summary>
    Same,

    /// <summary>The picture differs, and <c>Suite/differences.txt</c> or <c>Suite/wpt-differences.txt</c> says why.</summary>
    Explained,

    /// <summary>The picture differs, or that list says so and it does not.</summary>
    Different,

    /// <summary>The picture differs, and the reader says what it has left out.</summary>
    NotSupported,
}

/// <summary>What became of a file of the suite.</summary>
/// <param name="Name">The name, without its extension.</param>
/// <param name="Outcome">The result.</param>
/// <param name="Text">How much differs, see <c>SvgComparison</c>, or what the reader has left out.</param>
public sealed record SvgResult(string Name, SvgOutcome Outcome, string Text)
{
    /// <summary>Gets how much differs, if the file is drawn. See <see cref="SvgComparison.Values"/>.</summary>
    public (double Pixel, double Square, double Mean) Values { get; init; }
}

/// <summary>Files of the test suite of resvg, and the pictures that resvg draws of them. <c>Suite/readme.md</c> says which.</summary>
public static class SvgSuite
{
    private const int TargetLength = 2048;

    private static readonly FontCollection s_fonts = FontCollection.FromFaces(FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)));

    /// <summary>Draws all files, many of them into each picture, and compares them.</summary>
    /// <param name="render">The renderer.</param>
    /// <param name="output">A folder for all results and for pictures of what differs, or <c>null</c>.</param>
    public static List<SvgResult> Run(SvgRenderer render, string? output)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Svg", "Suite");
        var differences = File.ReadLines(Path.Combine(folder, "differences.txt")).Where(line => !line.StartsWith('#')).Select(line => line.Split(": ", 3)).ToDictionary(parts => parts[0], parts => parts[1]);
        using var archive = ZipFile.OpenRead(Path.Combine(folder, "resvg.zip"));
        var results = new List<SvgResult>();
        var batch = new List<(string Name, Bitmap Expected, Point32 Place, string Omissions)>();
        var recorder = new PictureRecorder();
        var (x, y, rowHeight) = (0, 0, 0);
        foreach (var entry in archive.Entries.Where(entry => entry.Name.EndsWith(".svg")).OrderBy(entry => entry.FullName, StringComparer.Ordinal))
        {
            var name = entry.FullName[..^4];
            var expected = Bitmap.Decode(Read(archive.GetEntry(name + ".png")!)).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
            // The width of the picture that is expected says how large resvg has drawn the file
            var data = Read(entry);
            var scale = expected.Width / SvgPicture.Parse(data, CreateOptions(1)).Size.Width;
            var svg = SvgPicture.Parse(data, CreateOptions(scale));

            if (x + expected.Width > TargetLength)
            {
                (x, y, rowHeight) = (0, y + rowHeight, 0);
            }
            if (y + expected.Height > TargetLength)
            {
                Finish();
            }
            var place = new Point32(x, y);
            using (recorder.Clip(new RectF64(x, y, x + expected.Width, y + expected.Height)))
            using (recorder.Layer(1)) // The modes of a file never see another one
            {
                recorder.Draw(svg.Picture, Matrix3x2F64.CreateScale(scale, expected.Height / svg.Size.Height) * Matrix3x2F64.CreateTranslation(x, y));
            }
            batch.Add((name, expected, place, string.Join(", ", svg.Omissions.ToArray().Select(omission => omission.Feature))));
            (x, rowHeight) = (x + expected.Width, Math.Max(rowHeight, expected.Height));
        }
        Finish();

        results.AddRange(differences.Keys.Except(results.Select(result => result.Name)).Select(name => new SvgResult(name, SvgOutcome.Different, "in the list of differences, but not in the suite")).ToArray());
        results.Sort((left, right) => string.CompareOrdinal(left.Name, right.Name));
        if (output is not null)
        {
            File.WriteAllLines(Path.Combine(output, "results.txt"), results.Select(result => $"{result.Outcome}\t{result.Name}\t{result.Text}"));
        }
        return results;

        void Finish()
        {
            var pixels = render(recorder.Finish(), new(TargetLength, TargetLength));
            foreach (var (name, expected, place, omissions) in batch)
            {
                var comparison = new SvgComparison(expected, pixels.AsSpan(place.Y * TargetLength + place.X), TargetLength);

                // A renderer can be just inside of a limit where another one is just outside. So for a file of the list, only its numbers count.
                var result = !differences.TryGetValue(name, out var numbers) ? comparison.IsSame ? new SvgResult(name, SvgOutcome.Same, comparison.ToString())
                        : omissions == "" ? new(name, SvgOutcome.Different, comparison.ToString())
                        : new(name, SvgOutcome.NotSupported, omissions)
                    : comparison.IsAs(numbers) ? new(name, SvgOutcome.Explained, comparison.ToString())
                    : new(name, SvgOutcome.Different, $"{comparison}, but {numbers} in the list of differences");
                results.Add(result with { Values = comparison.Values });
                if (output is not null && !comparison.IsEqual)
                {
                    comparison.Save(Path.Combine(output, name.Replace('/', '_') + ".png"));
                }
            }
            batch.Clear();
            (x, y, rowHeight) = (0, 0, 0);
        }
    }

    /// <summary>Gets all files of the suite, for tests that change them.</summary>
    public static List<(string Name, byte[] Data)> ReadFiles()
    {
        using var archive = ZipFile.OpenRead(Path.Combine(AppContext.BaseDirectory, "Svg", "Suite", "resvg.zip"));
        return [.. archive.Entries.Where(entry => entry.Name.EndsWith(".svg")).OrderBy(entry => entry.FullName, StringComparer.Ordinal).Select(entry => (entry.FullName[..^4], Read(entry)))];
    }

    // The font of the tests has the same outlines and widths as the one of resvg, but fewer characters. A text without a size has the one of resvg.
    private static SvgOptions CreateOptions(double scale) => new() { Fonts = s_fonts, MediumFontSize = 12, PatternScale = scale };

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        var data = new MemoryStream();
        stream.CopyTo(data);
        return data.ToArray();
    }
}
