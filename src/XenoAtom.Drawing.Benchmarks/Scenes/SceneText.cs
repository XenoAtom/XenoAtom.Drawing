using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>What the scenes with text show, and how a layout is drawn.</summary>
internal static class SceneText
{
    public static readonly SceneFont Regular = new("NotoSans.ttf");
    public static readonly SceneFont Mono = new("NotoSansMono.ttf");

    /// <summary>Some lines of code, which the scene of an editor repeats.</summary>
    public static readonly string[] Code =
    [
        "// Sorts the lines of an outline into tiles of 16 x 16 pixels.",
        "internal sealed class TileBuilder(int maxEdgesPerTile)",
        "{",
        "    public const int TileSize = 16;",
        "    private const int UnitShift = 11;",
        "    private readonly List<TileRun> _runs = new(64);",
        "",
        "    public void Begin(int columns, int rows, bool isClipped)",
        "    {",
        "        if (columns <= 0 || rows <= 0)",
        "        {",
        "            throw new ArgumentOutOfRangeException(nameof(columns), \"A view needs a tile.\");",
        "        }",
        "        // A border at the left, for everything beyond the view.",
        "        _stride = columns + 2;",
        "        _words = (_stride + 63) >> 6;",
        "        for (var row = 0; row <= rows; row++)",
        "        {",
        "            var (winding, column) = (0, 0);",
        "            foreach (ref readonly var run in _runs.AsSpan())",
        "            {",
        "                winding += run.Delta * (isClipped ? 1 : 0);",
        "                column = Math.Max(column, run.Column);",
        "            }",
        "            Console.WriteLine($\"Row {row}: winding {winding}, column {column}\");",
        "        }",
        "    }",
        "",
        "    private static bool IsInView(PointF64 point) => point is { X: >= 0, Y: >= 0 };",
        "}",
    ];

    private static readonly string[] s_words =
        ("the light of a lamp falls on the page and every letter is a small shape with an edge that somebody drew by hand long ago because reading "
         + "is easy when the forms are even and the distance between two of them follows a rhythm which nobody sees until it breaks so a good type "
         + "designer looks at the white as much as at the black and measures nothing that the eye can judge better").Split(' ');

    /// <summary>Makes sentences, the same ones for the same seed.</summary>
    public static string CreateText(int seed, int wordCount)
    {
        var random = new Random(seed);
        var words = new string[wordCount];
        var isStart = true;
        for (var i = 0; i < wordCount; i++)
        {
            var word = s_words[random.Next(s_words.Length)];
            word = isStart ? char.ToUpperInvariant(word[0]) + word[1..] : word;
            isStart = i == wordCount - 1 || random.Next(14) == 0;
            words[i] = word + (isStart ? "." : random.Next(12) == 0 ? "," : "");
        }
        return string.Join(' ', words);
    }

    /// <summary>Draws a layout, each run with the color of its style.</summary>
    public static void Draw(SceneCanvas canvas, TextLayout layout, SceneFont font, Func<TextStyle, SceneColor> getColor, in Matrix3x2F64 matrix)
    {
        foreach (var run in layout.Runs)
        {
            if (run.Glyphs is { } glyphs)
            {
                canvas.DrawGlyphs(glyphs, font, getColor(run.Style), matrix);
            }
        }
    }
}
