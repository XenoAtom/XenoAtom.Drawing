using System.Text;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Tests.Shaping;

namespace XenoAtom.Drawing.Text.Tests.Layout;

/// <summary>Lines that are made with the public types below the layout are the same as those of <see cref="TextLayout"/>.</summary>
[TestClass]
public sealed class LineEngineTests
{
    private static readonly FontCollection s_fonts = FontCollection.FromFaces([.. TestFonts.All.Select(ShapingCase.GetFace)]);

    private static readonly string[] s_pieces =
    [
        "a", "office ", "AV", "To ", "word ", "e\u0301", "fi", "x", "1", "12.5 ", "(", ") ", "-", " ", "  ", "\u00A0", "\u200B", "\u200D", "\uFE0F", "\u0301",
        "\u0633\u0644\u0627\u0645 ", "\u0639\u0644\u064A\u0643\u0645", "\u0628", "\u0644\u0627", "\u0661\u0662 ",
        "\u05E9\u05DC\u05D5\u05DD ", "\u05D0", "\u0915\u094D\u0937", "\u0939\u093F\u0928\u094D\u0926\u0940 ", "\u0E17\u0E35\u0E48", "\u0E40\u0E01",
        "\u65E5\u672C\u8A9E", "\u3001", "\u304B\u3099", "\U0001F468\u200D\U0001F469\u200D\U0001F467", "\U0001F44D\U0001F3FD", "\U0001F1EB\U0001F1F7", "1\uFE0F\u20E3",
        "\u202E", "\u202C", "\u2067", "\u2069", "\u200F", "\u10A0", "\uD83D",
    ];

    [TestMethod]
    public void TheEngine_MakesTheLinesOfTheLayout()
    {
        var random = new Random(20261226);
        var latin = new Font(ShapingCase.GetFace(TestFonts.NotoSans), 16);
        Font[] choices = [latin, latin.WithSize(24.5), new(ShapingCase.GetFace(TestFonts.Arabic), 20), new(ShapingCase.GetFace(TestFonts.Inter), 12)];
        using var shaper = new TextShaper();
        using var builder = new TextLayoutBuilder(s_fonts);
        var lineCount = 0;
        for (var i = 0; i < 4000; i++)
        {
            // Each piece of the text has one of the fonts.
            var text = new StringBuilder();
            var fonts = new List<Font>();
            builder.Clear();
            for (var count = random.Next(1, 25); count > 0; count--)
            {
                var piece = s_pieces[random.Next(s_pieces.Length)];
                var font = fonts.Count > 0 && random.Next(4) > 0 ? fonts[^1] : choices[random.Next(choices.Length)];
                text.Append(piece);
                fonts.AddRange(Enumerable.Repeat(font, piece.Length));
                builder.Append(piece, new TextStyle(font) { Language = "ja" });
            }
            var options = new TextLayoutOptions
            {
                MaxWidth = random.Next(4) == 0 ? double.PositiveInfinity : random.NextDouble() * 300, Wrapping = TextWrapping.WrapWholeWords,
                Direction = (TextDirection)random.Next(3),
            };
            var layout = builder.Build(options);
            var engine = new LineEngine(s_fonts, shaper, text.ToString(), [.. fonts], options.Direction, "ja");
            var lines = engine.CreateLines(options.MaxWidth);
            var message = $"Text {i}: {Escape(text.ToString())} {options}";
            CollectionAssert.AreEqual(layout.Lines.ToArray().Select(line => (line.Range, line.ContentEnd)).ToArray(), lines.Select(line => (line.Range, line.ContentEnd)).ToArray(), message);
            for (var j = 0; j < lines.Count; j++)
            {
                CompareLine(layout, j, engine, lines[j], random, $"{message}, line {j}");
            }
            lineCount += lines.Count;
        }
        Assert.IsGreaterThan(8000, lineCount);
    }

    /// <summary>The engine starts each line at 0. The layout puts one from right to left at the right side.</summary>
    private static void CompareLine(TextLayout layout, int index, LineEngine engine, LineEngine.Line actual, Random random, string message)
    {
        var line = layout.Lines[index];
        Assert.AreEqual(line.IsRightToLeft, engine.IsRightToLeft, message);
        Assert.AreEqual(line.Width, actual.Width, 1e-9, message);

        // The glyphs that can be seen, one after the other. Which piece has the glyph of a character without ink can differ: a font can take two of them for one,
        // and the engine cuts between them.
        var expected = new List<(GlyphSource Source, double Size, uint Glyph, PointF64 Position)>();
        foreach (var run in layout.Runs.Slice(line.FirstRun, line.RunCount))
        {
            if (run.Glyphs is { } glyphs)
            {
                AddGlyphs(expected, glyphs);
            }
        }
        var found = new List<(GlyphSource Source, double Size, uint Glyph, PointF64 Position)>();
        var x = line.Left;
        foreach (var piece in actual.Pieces)
        {
            AddGlyphs(found, piece.Text.CreateRun(new PointF64(x, line.Baseline)));
            x += piece.Text.Advance;
        }
        Assert.AreEqual(expected.Count, found.Count, message);
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.AreSame(expected[i].Source, found[i].Source, message);
            Assert.AreEqual((expected[i].Size, expected[i].Glyph), (found[i].Size, found[i].Glyph), message);
            Assert.AreEqual(expected[i].Position.X, found[i].Position.X, 1e-9, message);
            Assert.AreEqual(expected[i].Position.Y, found[i].Position.Y, 1e-9, message);
        }

        // Each caret, also at the end of the text
        for (var place = actual.Range.Start; place <= actual.Range.End; place++)
        {
            if ((place < actual.Range.End || place == layout.Text.Length) && (place == layout.Text.Length || layout.GetCharacter(place).Start == place))
            {
                Assert.AreEqual(layout.GetCaret(new TextPosition(place)).Left, line.Left + engine.GetCaret(actual, place), 1e-9, $"{message}, caret {place}");
            }
        }

        // A selection of whole characters, without the spaces at the end
        if (actual.ContentEnd > actual.Range.Start)
        {
            var selection = new TextRange(
                layout.GetCharacter(random.Next(actual.Range.Start, actual.ContentEnd)).Start, layout.GetCharacter(random.Next(actual.Range.Start, actual.ContentEnd)).End).Normalize();
            var areas = Join(layout.GetSelection(selection).Select(static area => (area.Left, area.Right)));
            var parts = Join(LineEngine.GetSelection(actual, selection));
            Assert.AreEqual(areas.Count, parts.Count, $"{message}, {selection}");
            for (var i = 0; i < parts.Count; i++)
            {
                Assert.AreEqual(areas[i].Left, line.Left + parts[i].Left, 1e-6, $"{message}, {selection}");
                Assert.AreEqual(areas[i].Right, line.Left + parts[i].Right, 1e-6, $"{message}, {selection}");
            }
        }

        // Areas from left to right. An invisible character that is not selected can stand between two that touch.
        static List<(double Left, double Right)> Join(IEnumerable<(double Left, double Right)> areas)
        {
            var joined = new List<(double Left, double Right)>();
            foreach (var area in areas.Where(static area => area.Right - area.Left > 1e-6).OrderBy(static area => area.Left))
            {
                if (joined.Count > 0 && area.Left - joined[^1].Right < 1e-6)
                {
                    joined[^1] = (joined[^1].Left, Math.Max(joined[^1].Right, area.Right));
                }
                else
                {
                    joined.Add(area);
                }
            }
            return joined;
        }

        static void AddGlyphs(List<(GlyphSource, double, uint, PointF64)> list, GlyphRun run)
        {
            for (var i = 0; i < run.Glyphs.Length; i++)
            {
                if (run.Source.GetKind(run.Glyphs[i]) != GlyphKind.Empty)
                {
                    list.Add((run.Source, run.Size, run.Glyphs[i], run.Positions[i]));
                }
            }
        }
    }

    private static string Escape(string text) =>
        string.Concat(text.Select(unit => unit is >= ' ' and <= '~' ? unit.ToString() : $"\\u{(int)unit:X4}"));
}
