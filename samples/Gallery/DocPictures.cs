using System.Globalization;
using XenoAtom.Drawing;

namespace Gallery;

/// <summary>The pictures of the pages in the docs, and the banner. They are drawn without a GPU, which gives the same pixels on each computer.</summary>
internal sealed class DocPictures
{
    /// <summary>How many pixels a unit has in a picture.</summary>
    public const double Scale = 2;

    // Two renderers, or two computers, differ by a few steps on some edges. A change of a page changes most pixels of at least one small square.
    // So the mean difference of each square counts, in steps of 255.
    private const int SquareSize = 8;

    /// <summary>The limit for the mean difference of a square, in steps of 255.</summary>
    public const double MaxDifference = 2;

    private readonly string _root;
    private readonly string _text;

    private DocPictures(string root)
    {
        _root = root;
        _text = File.ReadAllText(Path.Combine(root, "site", "gallery.md"));
    }

    /// <summary>Finds the docs in the repository that a folder is in.</summary>
    /// <param name="folder">The folder, such as the current one.</param>
    public static DocPictures Find(string folder)
    {
        for (var root = folder; root is not null; root = Path.GetDirectoryName(root))
        {
            if (File.Exists(Path.Combine(root, "site", "gallery.md")))
            {
                return new DocPictures(root);
            }
        }
        throw new DirectoryNotFoundException($"There is no site/gallery.md in {folder} or above it.");
    }

    public string GetPath(string page) => Path.Combine(_root, "site", "img", "gallery", $"{page}.png");

    public string BannerPath => Path.Combine(_root, "site", "img", "banner.png");

    /// <summary>Compares all pages and the banner with their pictures.</summary>
    /// <param name="drawer">What draws the pages.</param>
    /// <returns>What is wrong, in sentences, and the largest mean difference of a square for each page, in steps of 255.</returns>
    public (List<string> Problems, List<(string Page, double Difference)> Differences) Check(PageDrawer drawer)
    {
        var problems = new List<string>(FindOldPictures());
        var differences = new List<(string, double)>();
        foreach (var (name, create) in PageList.All)
        {
            if (FindProblem(name, drawer.Draw(create, Scale), out var difference) is { } problem)
            {
                problems.Add(problem);
            }
            differences.Add((name, difference));
        }
        if (FindChange("banner", BannerPath, Banner.Draw(drawer), out var change) is { } outdated)
        {
            problems.Add(outdated);
        }
        differences.Add(("banner", change));
        return (problems, differences);
    }

    // Returns null if the docs show the page as it is
    private string? FindProblem(string page, Bitmap drawn, out double difference)
    {
        var problem = FindChange(page, GetPath(page), drawn, out difference);
        return problem is null && !_text.Contains($"(img/gallery/{page}.png)", StringComparison.Ordinal) ? $"{page}: site/gallery.md does not show img/gallery/{page}.png." : problem;
    }

    // Returns null if the file looks like what was drawn
    private static string? FindChange(string name, string path, Bitmap drawn, out double difference)
    {
        difference = 0;
        if (!File.Exists(path))
        {
            return $"{name}: there is no picture. `Gallery docs` draws it.";
        }
        (difference, var place, var count) = Compare(Bitmap.Load(path, new BitmapDecodeOptions { Format = drawn.Format }), drawn);
        return difference <= MaxDifference ? null : string.Create(CultureInfo.InvariantCulture,
            $"{name}: it does not look like its picture any more in {count} squares of {SquareSize} pixels. The largest difference is {difference:0.0} of 255, around pixel {place}. If this is right, `Gallery docs` draws the picture again.");
    }

    /// <summary>Tells whether a picture is there and looks like what was drawn. Then it stays as it is, also if some pixels are not the same.</summary>
    public static bool IsCurrent(string path, Bitmap drawn) => File.Exists(path) && Compare(Bitmap.Load(path, new BitmapDecodeOptions { Format = drawn.Format }), drawn).Difference <= MaxDifference;

    public static void Save(string path, Bitmap drawn)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        drawn.Save(path, new PngEncodeOptions { CompressionLevel = 9 });
    }

    private IEnumerable<string> FindOldPictures()
        => from path in Directory.EnumerateFiles(Path.Combine(_root, "site", "img", "gallery"), "*.png")
           let name = Path.GetFileNameWithoutExtension(path)
           where !PageList.All.Any(page => page.Name == name)
           select $"{name}: there is a picture, but no page.";

    /// <summary>Gets the largest mean difference of a square, its place, and how many squares are above the limit.</summary>
    public static (double Difference, Point32 Place, int Count) Compare(Bitmap first, Bitmap second)
    {
        if (first.Size != second.Size)
        {
            return (255, Point32.Zero, int.MaxValue);
        }
        var format = first.Format == BitmapFormat.Rgba8DisplayP3 && second.Format == BitmapFormat.Rgba8DisplayP3 ? BitmapFormat.Rgba8DisplayP3 : BitmapFormat.Rgba8Srgb;
        first = first.ConvertTo(format);
        second = second.ConvertTo(format);
        var (largest, place, count) = (0.0, Point32.Zero, 0);
        for (var top = 0; top < first.Height; top += SquareSize)
        {
            for (var left = 0; left < first.Width; left += SquareSize)
            {
                var (sum, values) = (0, 0);
                for (var y = top; y < Math.Min(top + SquareSize, first.Height); y++)
                {
                    var length = Math.Min(SquareSize, first.Width - left) * 4;
                    var row = first.GetRow(y).Slice(left * 4, length);
                    var other = second.GetRow(y).Slice(left * 4, length);
                    for (var i = 0; i < length; i++)
                    {
                        sum += Math.Abs(row[i] - other[i]);
                    }
                    values += length / 4 * 3; // The alpha is always 255
                }
                var difference = (double)sum / values;
                if (difference > largest)
                {
                    (largest, place) = (difference, new Point32(left, top));
                }
                count += difference > MaxDifference ? 1 : 0;
            }
        }
        return (largest, place, count);
    }
}
