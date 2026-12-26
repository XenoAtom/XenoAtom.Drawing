using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests.Shaping;

/// <summary>A text of <c>eng/fonts/shaping-cases.txt</c> with the glyphs that the tool hb-shape gives for it.</summary>
internal sealed partial class ShapingCase
{
    private static readonly Dictionary<string, FontFace> s_faces = [];

    public static IReadOnlyList<ShapingCase> All { get; } = ReadAll();

    public required string Name { get; init; }

    public required string Expected { get; init; }

    public required Font Font { get; init; }

    public required bool IsRightToLeft { get; init; }

    public required UnicodeScript Script { get; init; }

    public required string Language { get; init; }

    /// <summary>The text with what stands around it.</summary>
    public required string Paragraph { get; init; }

    public required int Start { get; init; }

    public required int Length { get; init; }

    public string Text => Paragraph.Substring(Start, Length);

    public static FontFace GetFace(string file)
    {
        lock (s_faces)
        {
            return s_faces.TryGetValue(file, out var face) ? face : s_faces[file] = FontFace.Load(TestFonts.GetPath(file));
        }
    }

    public ShapedGlyphs Shape(TextShaper shaper) => Shape(shaper, 0, Length);

    /// <summary>Shapes a piece of the text.</summary>
    public ShapedGlyphs Shape(TextShaper shaper, int start, int length) => shaper.ShapeGlyphs(Paragraph, Start + start, length, Font, IsRightToLeft, Script, Language);

    /// <summary>Writes glyphs as hb-shape does. It counts in characters, and we in UTF-16 units.</summary>
    public static string Format(ShapedGlyphs shaped, string text)
    {
        var builder = new StringBuilder("[");
        foreach (var glyph in shaped.Glyphs)
        {
            builder.Append(builder.Length > 1 ? "|" : "");
            var cluster = text.AsSpan(0, glyph.Cluster).ToString().EnumerateRunes().Count();
            builder.Append(CultureInfo.InvariantCulture, $"{glyph.Id}={cluster}");
            if (glyph.OffsetX != 0 || glyph.OffsetY != 0)
            {
                builder.Append(CultureInfo.InvariantCulture, $"@{glyph.OffsetX},{-glyph.OffsetY}");
            }
            builder.Append(CultureInfo.InvariantCulture, $"+{glyph.Advance}");
            if (glyph.Cluster > 0 && !shaped.CanCutAt(glyph.Cluster))
            {
                builder.Append("#1");
            }
        }
        return builder.Append(']').ToString();
    }

    private static List<ShapingCase> ReadAll()
    {
        var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Shaping", "ShapingResults.txt")).Where(line => line[0] != '#').ToArray();
        var scripts = Enum.GetValues<UnicodeScript>().ToDictionary(UnicodeData.GetScriptTag);
        var cases = new List<ShapingCase>();
        for (var i = 0; i < lines.Length; i += 2)
        {
            var fields = lines[i].Split(';');
            var (before, text, after) = (Unescape(fields[6]), Unescape(fields[7]), Unescape(fields[8]));
            cases.Add(new ShapingCase
            {
                Name = lines[i],
                Expected = lines[i + 1],
                Font = new Font(GetFace(fields[0].Trim() + ".ttf"), 16, new FontOptions { Variations = ReadVariations(fields[4]), Features = ReadFeatures(fields[5]) }),
                IsRightToLeft = fields[1].Trim() == "rtl",
                Script = scripts[new OpenTypeTag(fields[2].Trim()).Value],
                Language = fields[3].Trim(),
                Paragraph = before + text + after,
                Start = before.Length,
                Length = text.Length,
            });
        }
        return cases;
    }

    private static string Unescape(string field) => EscapeExpression().Replace(
        field.StartsWith(' ') ? field[1..] : field,
        match => char.ConvertFromUtf32(int.Parse(match.Groups[1].ValueSpan, NumberStyles.HexNumber, CultureInfo.InvariantCulture)));

    private static FontVariation[] ReadVariations(string field) =>
        [.. ReadPairs(field).Select(pair => new FontVariation(pair[0], double.Parse(pair[1], CultureInfo.InvariantCulture)))];

    private static FontFeature[] ReadFeatures(string field) =>
        [.. ReadPairs(field).Select(pair => new FontFeature(pair[0], int.Parse(pair[1], CultureInfo.InvariantCulture)))];

    private static IEnumerable<string[]> ReadPairs(string field) =>
        field.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(pair => pair.Split('='));

    [GeneratedRegex(@"\\u\{([0-9A-F]+)\}")]
    private static partial Regex EscapeExpression();
}
