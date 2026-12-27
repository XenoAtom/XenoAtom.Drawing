using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests.Shaping;

[TestClass]
public sealed class ShapingCacheTests
{
    private static readonly Font s_latin = new(ShapingCase.GetFace(TestFonts.NotoSans), 16);
    private static readonly Font s_arabic = new(ShapingCase.GetFace(TestFonts.Arabic), 16);

    [TestMethod]
    public void LayoutBuilderUsesTheShaperBudget()
    {
        using var defaults = new TextLayoutBuilder();
        Assert.AreEqual(4L << 20, defaults.Shaper.Cache.Budget);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutBuilder(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutBuilder(FontCollection.Empty, -1));
        Assert.ThrowsExactly<ArgumentNullException>(() => new TextLayoutBuilder(null!, 0));
        foreach (var budget in new[] { 0L, 1L, 65536L })
        {
            using var system = new TextLayoutBuilder(budget);
            using var empty = new TextLayoutBuilder(FontCollection.Empty, budget);
            foreach (var builder in new[] { system, empty })
            {
                Assert.AreEqual(budget, builder.Shaper.Cache.Budget);
                builder.Append("Hello", new TextStyle(s_latin, Colors.Black)).Build();
                builder.Clear();
                Assert.IsLessThanOrEqualTo(budget, builder.Shaper.Cache.Size);
                Assert.AreEqual(budget > 1, builder.Shaper.Cache.Count > 0);
            }
        }
    }

    [TestMethod]
    public void SameText_IsFound()
    {
        using var shaper = new TextShaper();
        var shaped = shaper.ShapeGlyphs("Hello", 0, 5, s_latin, false, UnicodeScript.Latin, "en");
        Assert.AreSame(shaped, shaper.ShapeGlyphs("Hello", 0, 5, s_latin, false, UnicodeScript.Latin, "en"));
        Assert.AreSame(shaped, shaper.ShapeGlyphs("Hello", 0, 5, s_latin.WithSize(40), false, UnicodeScript.Latin, "en"), "The size does not change the glyphs.");
        Assert.AreSame(shaped, shaper.ShapeGlyphs("(Hello)", 1, 5, s_latin, false, UnicodeScript.Latin, "en"), "Letters of Latin do not join.");
        Assert.AreEqual(1, shaper.Cache.Count);
    }

    [TestMethod]
    public void EverythingThatChangesTheResult_IsInTheKey()
    {
        using var shaper = new TextShaper();
        var face = s_latin.Face;
        ShapedGlyphs[] results =
        [
            shaper.ShapeGlyphs("Hello", 0, 5, s_latin, false, UnicodeScript.Latin, null),
            shaper.ShapeGlyphs("Hello", 0, 5, s_latin, false, UnicodeScript.Latin, "ro"),
            shaper.ShapeGlyphs("Hello", 0, 5, s_latin, true, UnicodeScript.Latin, null),
            shaper.ShapeGlyphs("Hello", 0, 5, s_latin, false, UnicodeScript.Greek, null),
            shaper.ShapeGlyphs("Hello", 0, 5, s_arabic, false, UnicodeScript.Latin, null),
            shaper.ShapeGlyphs("Hello", 0, 5, new Font(face, 16, new FontOptions { Variations = [new("wght", 500)] }), false, UnicodeScript.Latin, null),
            shaper.ShapeGlyphs("Hello", 0, 5, new Font(face, 16, new FontOptions { Features = [new("liga", 0)] }), false, UnicodeScript.Latin, null),
            shaper.ShapeGlyphs("Hello", 0, 5, new Font(face, 16, new FontOptions { Features = [new("kern", 0)] }), false, UnicodeScript.Latin, null),
            shaper.ShapeGlyphs("Hello", 0, 4, s_latin, false, UnicodeScript.Latin, null),
            shaper.ShapeGlyphs("hello", 0, 5, s_latin, false, UnicodeScript.Latin, null),
            shaper.ShapeGlyphs("\u0301a", 0, 2, s_latin, false, UnicodeScript.Latin, null),
            shaper.ShapeGlyphs("b\u0301a", 1, 2, s_latin, false, UnicodeScript.Latin, null),
            shaper.ShapeGlyphs("\u0628", 0, 1, s_arabic, true, UnicodeScript.Arabic, null),
            shaper.ShapeGlyphs("\u0628\u0628", 0, 1, s_arabic, true, UnicodeScript.Arabic, null),
            shaper.ShapeGlyphs("\u0628\u0628", 1, 1, s_arabic, true, UnicodeScript.Arabic, null),
            shaper.ShapeGlyphs("\u0628\u0628", 0, 2, s_arabic, true, UnicodeScript.Arabic, null),
        ];
        Assert.AreEqual(results.Length, results.Distinct().Count());
        Assert.AreEqual(results.Length, shaper.Cache.Count);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Letters_JoinOverAnyNumberOfMarks(bool isRightToLeft)
    {
        // HarfBuzz looks at five characters around a text only.
        using var shaper = new TextShaper();
        var alone = GetWidth("\u0628", 0);
        var last = GetWidth("\u0628\u0628", 1);
        var first = GetWidth("\u0628\u0628", 0);
        Assert.AreNotEqual(alone, last);
        Assert.AreNotEqual(alone, first);
        foreach (var part in new[] { "\u064E", "\u200E", "\u200F", "\u00AD", "\u064E\u200E\u0651", "\u200F\U000E0100" })
        {
            foreach (var count in new[] { 1, 4, 5, 6, 100 })
            {
                var row = string.Concat(Enumerable.Repeat(part, count));
                var message = $"{count} times {string.Join(' ', part.Select(static unit => $"U+{(int)unit:X4}"))}";
                Check(last, first, row, "Letters join over it.");
                Check(alone, alone, $" {row}", "A space");
                Check(alone, alone, $"{row} ", "A space");

                // U+200C separates and U+200D joins, wherever they are in the row.
                Check(alone, alone, $"{row}\u200C{row}", "U+200C");
                Check(last, first, $"{row}\u200D{row}", "U+200D");
                Assert.AreEqual(last, GetWidth($" \u200D{row}\u0628", 2 + row.Length), $"{message}, U+200D instead of a letter");
                Assert.AreEqual(first, GetWidth($"\u0628{row}\u200D ", 0), $"{message}, U+200D instead of a letter");

                void Check(long expectedLast, long expectedFirst, string between, string name)
                {
                    Assert.AreEqual(expectedLast, GetWidth($"\u0628{between}\u0628", 1 + between.Length), $"{message}, {name}");
                    Assert.AreEqual(expectedFirst, GetWidth($"\u0628{between}\u0628", 0), $"{message}, {name}");
                }
            }
        }

        long GetWidth(string text, int index) => shaper.ShapeGlyphs(text, index, 1, s_arabic, isRightToLeft, UnicodeScript.Arabic, null).Width;
    }

    /// <summary>HarfBuzz has tables of its own for the letters of a text, and gets the neighbors from ours. Both must agree about every character.</summary>
    [TestMethod]
    public void TheNeighborsOfAText_JoinAsInTheText()
    {
        using var shaper = new TextShaper(0);
        var isolated = Shape("\u0628", 0, 1).Glyphs.ToArray().Single(static glyph => glyph.Advance != 0).Id;
        var wrong = new List<string>();
        var counts = new int[3];
        for (var codePoint = 1; codePoint < 0x110000; codePoint++)
        {
            var joining = UnicodeData.GetProperties(codePoint).Joining;
            if (codePoint is >= 0xD800 and < 0xE000 || joining == JoiningKind.None && codePoint > 0x3000 && codePoint % 37 != 0)
            {
                continue; // Most characters do not join, so some of them are enough.
            }
            counts[(int)joining]++;
            var text = $"\u0628{char.ConvertFromUtf32(codePoint)}\u0628";
            var whole = Shape(text, 0, text.Length);
            foreach (var index in new[] { 0, text.Length - 1 })
            {
                // A ligature is joined too, so what counts is that the letter does not look as if it were alone.
                if (IsJoined(whole.GetGlyphs(index, index + 1)) != IsJoined(Shape(text, index, 1).Glyphs))
                {
                    wrong.Add($"U+{codePoint:X4} ({joining}, {index})");
                }
            }
        }
        Assert.AreEqual("", string.Join(' ', wrong));
        Assert.IsGreaterThan(2000, counts[(int)JoiningKind.Transparent]);
        Assert.IsGreaterThan(500, counts[(int)JoiningKind.Joins]);

        ShapedGlyphs Shape(string text, int start, int length) => shaper.ShapeGlyphs(text, start, length, s_arabic, true, UnicodeScript.Arabic, null);

        bool IsJoined(ReadOnlySpan<ShapedGlyph> glyphs)
        {
            foreach (var glyph in glyphs)
            {
                if (glyph.Id == isolated)
                {
                    return false;
                }
            }
            return true;
        }
    }

    [TestMethod]
    public void AWord_IsTheSameOne_WhereverNothingJoinsIt()
    {
        using var shaper = new TextShaper();
        const string Word = "\u0633\u0644\u0627\u0645";
        var word = Shape(Word, 0);
        Assert.AreSame(word, Shape($"\u0628 {Word} \u0628", 2));
        Assert.AreSame(word, Shape($"\u0633\u0633\u0633 {Word}.", 4));
        Assert.AreSame(word, Shape($"({Word})", 1));
        Assert.AreNotSame(word, Shape($"\u0633{Word}", 1));
        Assert.AreEqual(2, shaper.Cache.Count);

        // What cannot join does not depend on its neighbors either.
        Assert.AreSame(shaper.ShapeGlyphs("\u0628 \u0628", 1, 1, s_arabic, true, UnicodeScript.Arabic, null), shaper.ShapeGlyphs(" ", 0, 1, s_arabic, true, UnicodeScript.Arabic, null));

        ShapedGlyphs Shape(string text, int start) => shaper.ShapeGlyphs(text, start, Word.Length, s_arabic, true, UnicodeScript.Arabic, null);
    }

    [TestMethod]
    public void Budget_KeepsTheTextsThatWereUsedLast()
    {
        const int budget = 50_000;
        using var shaper = new TextShaper(budget);
        var kept = Shape("The text that is used again and again");
        var first = Shape("Text 0");
        for (var i = 0; i < 1000; i++)
        {
            Shape($"Text {i}");
            Assert.AreSame(kept, Shape("The text that is used again and again"));
            Assert.IsLessThanOrEqualTo(budget, shaper.Cache.Size);
        }
        Assert.IsInRange(10, 200, shaper.Cache.Count);

        var count = shaper.Cache.Count;
        Shape("Text 999");
        Assert.AreEqual(count, shaper.Cache.Count, "It was still there.");
        Assert.AreNotSame(first, Shape("Text 0"), "It had to go.");

        ShapedGlyphs Shape(string text) => shaper.ShapeGlyphs(text, 0, text.Length, s_latin, false, UnicodeScript.Latin, null);
    }

    [TestMethod]
    public void Budget_DoesNotKeepAnIgnoredLanguage()
    {
        using var shaper = new TextShaper(1 << 14);
        var plain = shaper.ShapeGlyphs("a", 0, 1, s_latin, false, UnicodeScript.Latin, null);
        Assert.AreSame(plain, shaper.ShapeGlyphs("a", 0, 1, s_latin, false, UnicodeScript.Latin, new string('a', 20_000)));

        Assert.AreEqual(1, shaper.Cache.Count);
    }

    [TestMethod]
    public void Budget_IncludesTheFeatures()
    {
        using var shaper = new TextShaper(1 << 14);
        var features = Enumerable.Range(0, 256).Select(i => new FontFeature(FormattableString.Invariant($"s{i:D3}"))).ToArray();
        var font = new Font(s_latin.Face, 16, new FontOptions { Features = features });
        shaper.ShapeGlyphs("a", 0, 1, font, false, UnicodeScript.Latin, null);
        Assert.AreEqual(0, shaper.Cache.Count, "The features alone take an eighth of the budget.");
    }

    [TestMethod]
    public void Budget_IncludesTheInstancesOfTheFonts()
    {
        // With a table for the space between the letters, each size has an instance of its own, and a short text keeps it alive.
        const int budget = 1 << 20;
        const int sizeOfAnInstance = 1 << 13;
        using var shaper = new TextShaper(budget);
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        var face = FontFace.Load(FontBuilder.WithTable(data, "trak", FontBuilder.CreateTracking(100)));
        for (var i = 0; i < 1000; i++)
        {
            Shape("a", new Font(face, 10 + i * 0.01));
            Assert.IsLessThanOrEqualTo(budget, shaper.Cache.Size);
        }
        Assert.IsInRange(100, budget / sizeOfAnInstance, shaper.Cache.Count);

        // All texts of one size have the same one. It counts once, and no more when the last of them has gone.
        for (var i = 0; i < 1000; i++)
        {
            Shape($"Text {i}", s_latin);
        }
        Assert.IsGreaterThan(1000, shaper.Cache.Count);
        var size = shaper.Cache.Size;
        for (var i = 0; i < 10_000; i++)
        {
            Shape($"Text {i}", s_latin);
        }
        Assert.IsInRange(size, budget, shaper.Cache.Size);

        void Shape(string text, Font font) => shaper.ShapeGlyphs(text, 0, text.Length, font, false, UnicodeScript.Latin, null);
    }

    [TestMethod]
    public void Budget_OfZero_KeepsNothing()
    {
        using var shaper = new TextShaper(0);
        Assert.AreNotSame(
            shaper.ShapeGlyphs("a", 0, 1, s_latin, false, UnicodeScript.Latin, null),
            shaper.ShapeGlyphs("a", 0, 1, s_latin, false, UnicodeScript.Latin, null));
        Assert.AreEqual(0, shaper.Cache.Count);
        Assert.AreEqual(0, shaper.Cache.Size);
    }

    [TestMethod]
    public void TextInTheCache_DoesNotAllocate()
    {
        using var shaper = new TextShaper();
        ShapeAll();
        ShapeAll();

        var before = GC.GetAllocatedBytesForCurrentThread();
        ShapeAll();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void ShapeAll()
        {
            for (var i = 0; i < ShapingCase.All.Count; i++)
            {
                ShapingCase.All[i].Shape(shaper);
            }
        }
    }
}
