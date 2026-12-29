using System.Text;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Tests.Shaping;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests.Layout;

[TestClass]
public sealed class TextLayoutRandomTests
{
    internal static readonly FontCollection s_fonts = FontCollection.FromFaces([.. TestFonts.All.Select(ShapingCase.GetFace)]);

    private static readonly string[] s_pieces =
    [
        "a", "office ", "AV", "To ", "word ", "e\u0301", "fi", "x", "1", "12.5 ", "(", ") ", "-", " ", "  ", "\u00A0", "\t", "\n", "\r\n", "\u2028", "\u2029", "\u000B", "\r", "\u001C",
        "\u00AD", "co\u00ADop", "\u200B", "\u200D", "\uFE0F", "\u0301",
        "\u0633\u0644\u0627\u0645 ", "\u0639\u0644\u064A\u0643\u0645", "\u0628", "\u0644\u0627", "\u0661\u0662 ",
        "\u05E9\u05DC\u05D5\u05DD ", "\u05D0", "\u0915\u094D\u0937", "\u0939\u093F\u0928\u094D\u0926\u0940 ", "\u0E17\u0E35\u0E48", "\u0E40\u0E01",
        "\u65E5\u672C\u8A9E", "\u3001", "\u304B\u3099", "\U0001F468\u200D\U0001F469\u200D\U0001F467", "\U0001F44D\U0001F3FD", "\U0001F1EB\U0001F1F7", "1\uFE0F\u20E3",
        "\u202E", "\u202C", "\u2067", "\u2069", "\u200F", "\u10A0", "\uD83D", "\uFFFC",
    ];

    [TestMethod]
    public void Build_KeepsTheRules()
    {
        var random = new Random(20261225);
        using var builder = new TextLayoutBuilder(s_fonts);
        for (var i = 0; i < 3000; i++)
        {
            var description = AddText(builder, random);
            for (var j = 0; j < 3; j++)
            {
                var options = CreateOptions(random) with { IncludeTextInGlyphs = j > 0 };
                var layout = builder.Build(options);
                LayoutChecker.Check(layout, options, $"Text {i}.{j}: {description} {options}");
            }
        }
    }

    [TestMethod]
    public void Build_GivesTheSameLines_WithTheWidthOfTheLayout()
    {
        // An interface measures a text first, and gives it the room that it asked for.
        var random = new Random(4711);
        using var builder = new TextLayoutBuilder(s_fonts);
        for (var i = 0; i < 2000; i++)
        {
            var description = AddText(builder, random);
            var options = new TextLayoutOptions { MaxWidth = random.Next(1, 200), Wrapping = random.Next(3) == 0 ? TextWrapping.WrapWholeWords : TextWrapping.Wrap };
            var first = builder.Build(options);
            if (first.Width > options.MaxWidth)
            {
                continue; // Something is wider than it should be. With this width, more text fits into the other lines.
            }
            var second = builder.Build(options with { MaxWidth = first.Width });
            CollectionAssert.AreEqual(GetRanges(first), GetRanges(second), $"Text {i}: {description} {options}\n{LayoutFormatter.Format(first)}\n{LayoutFormatter.Format(second)}");
        }

        static TextRange[] GetRanges(TextLayout layout) => layout.Lines.ToArray().Select(line => line.Range).ToArray();
    }

    [TestMethod]
    public void Measure_GivesTheSizeOfTheLayout()
    {
        var random = new Random(20261226);
        using var builder = new TextLayoutBuilder(s_fonts);
        using var other = new TextLayoutBuilder(s_fonts);
        for (var i = 0; i < 3000; i++)
        {
            var seed = random.Next();
            var description = AddText(builder, new Random(seed));
            AddText(other, new Random(seed));
            for (var j = 0; j < 3; j++)
            {
                var options = CreateOptions(random);
                var size = builder.Measure(options);
                var before = GC.GetAllocatedBytesForCurrentThread();
                var again = builder.Measure(options);
                var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

                var message = $"Text {i}.{j}: {description} {options}";
                var layout = other.Build(options);
                Assert.AreEqual(new SizeF64(layout.Width, layout.Height), size, message);
                Assert.AreEqual(size, again, message);
                Assert.AreEqual(0, allocated, message);
                if (j == 2)
                {
                    Assert.AreEqual(LayoutFormatter.Format(layout), LayoutFormatter.Format(builder.Build(options)), message);
                }
            }
        }
    }

    [TestMethod]
    public void Build_DoesNotDependOnEarlierTexts()
    {
        var random = new Random(99);
        using var builder = new TextLayoutBuilder(s_fonts);
        for (var i = 0; i < 300; i++)
        {
            var seed = random.Next();
            var options = CreateOptions(random);
            AddText(builder, new Random(seed));
            using var other = new TextLayoutBuilder(s_fonts);
            AddText(other, new Random(seed));
            other.Build(CreateOptions(random));
            Assert.AreEqual(LayoutFormatter.Format(other.Build(options)), LayoutFormatter.Format(builder.Build(options)));
        }
    }

    [TestMethod]
    public void GetWord_FindsTheWordsOfTheWholeText()
    {
        // GetWord looks only at a part of the text.
        var random = new Random(1234);
        using var builder = new TextLayoutBuilder(s_fonts);
        for (var i = 0; i < 1000; i++)
        {
            var description = AddText(builder, random);
            var layout = builder.Build();
            var properties = new CharacterProperties[layout.Text.Length];
            var words = new TextBoundaries[layout.Text.Length + 1];
            UnicodeData.GetProperties(layout.Text, properties);
            WordBreaker.Find(properties, words);
            for (var (start, end) = (0, 1); start < layout.Text.Length; start = end++)
            {
                while ((words[end] & TextBoundaries.Word) == 0)
                {
                    end++;
                }
                for (var place = start; place < end; place++)
                {
                    Assert.AreEqual(new TextRange(start, end), layout.GetWord(place), $"Text {i}: {description}, {place}");
                }
            }
        }
    }

    /// <summary>Gives the builder a random text.</summary>
    /// <returns>A description of the text.</returns>
    internal static string AddText(TextLayoutBuilder builder, Random random)
    {
        var latin = new Font(ShapingCase.GetFace(TestFonts.NotoSans), 16);
        TextStyle[] styles =
        [
            new(latin),
            new(latin, Colors.Red) { Decorations = TextDecorations.Underline },
            new(latin.WithSize(24.5)) { LetterSpacing = 1.5, WordSpacing = 3 },
            new(new Font(ShapingCase.GetFace(TestFonts.Arabic), 20)) { Decorations = TextDecorations.Underline | TextDecorations.Strikethrough },
            new(new Font(ShapingCase.GetFace(TestFonts.Inter), 12)) { Language = "ja", LetterSpacing = -0.5 },
        ];

        builder.Clear();
        var description = new StringBuilder();
        var style = styles[random.Next(styles.Length)];
        builder.Append("", style);
        for (var count = random.Next(25); count > 0; count--)
        {
            if (random.Next(5) == 0)
            {
                style = styles[random.Next(styles.Length)];
                description.Append($"[{Array.IndexOf(styles, style)}]");
            }
            if (random.Next(20) == 0)
            {
                builder.AppendInlineBox(new SizeF64(random.Next(30), random.Next(40)), random.Next(-5, 40), style);
                description.Append("[box]");
                continue;
            }
            var piece = s_pieces[random.Next(s_pieces.Length)];
            builder.Append(piece, style);
            foreach (var unit in piece)
            {
                description.Append(unit is > ' ' and < '\u007F' or ' ' ? unit.ToString() : $"\\u{(int)unit:X4}");
            }
        }
        return description.ToString();
    }

    internal static TextLayoutOptions CreateOptions(Random random) => new()
    {
        MaxWidth = random.Next(4) switch { 0 => double.PositiveInfinity, 1 => random.Next(30), _ => random.NextDouble() * 300 },
        Alignment = (TextAlignment)random.Next(6),
        Wrapping = (TextWrapping)Math.Max(0, random.Next(-2, 3)),
        Direction = (TextDirection)random.Next(3),
        LineHeight = random.Next(3) == 0 ? random.Next(1, 40) : 0,
        TabWidth = random.Next(2) * 25,
        MaxLines = random.Next(3) == 0 ? random.Next(1, 4) : int.MaxValue,
        Ellipsis = random.Next(3) switch { 0 => "\u2026", 1 => "...", _ => null },
    };
}
