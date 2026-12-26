using System.Diagnostics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Layout;
using XenoAtom.Drawing.Text.Tests.Shaping;

namespace XenoAtom.Drawing.Text.Tests.Layout;

/// <summary>Long texts, huge numbers and the memory that a layout needs.</summary>
[TestClass]
public sealed class TextLayoutLimitTests
{
    private static readonly FontCollection s_fonts = FontCollection.FromFaces([.. TestFonts.All.Select(ShapingCase.GetFace)]);
    private static readonly TextStyle s_latin = new(new Font(ShapingCase.GetFace(TestFonts.NotoSans), 16));

    [TestMethod]
    // Each one is a way to make a simple implementation read or shape the text again and again.
    [DataRow("a")]
    [DataRow("office ")]
    [DataRow("a b-")]
    [DataRow("a\u00AD")]
    [DataRow("AV")]
    [DataRow("\t")]
    [DataRow("a\t")]
    [DataRow(" ")]
    [DataRow("\n")]
    [DataRow("a\u00A0")]
    [DataRow("a\u0301")]
    [DataRow("\u0628")]
    [DataRow("\u0628 ")]
    [DataRow("a\u05D0")]
    [DataRow("a\u0628")]
    [DataRow("a\u65E5")]
    [DataRow("\u65E5\u0E01")]
    [DataRow("\u10A0")]
    [DataRow("\u10A0a")]
    [DataRow("\U0001F468\u200D\U0001F469\u200D\U0001F467")]
    [DataRow("\u2067a\u2069")]
    [DataRow("\u200B")]
    [DataRow("\uD83D")]
    public void Build_NeedsTimeForTheLengthOnly(string part)
    {
        const int Length = 1 << 17;
        var text = string.Concat(Enumerable.Repeat(part, Length / part.Length));
        using var builder = new TextLayoutBuilder(s_fonts);
        builder.Append(text, s_latin);
        foreach (var options in new TextLayoutOptions[]
        {
            new(),
            new() { MaxWidth = 0 },
            new() { MaxWidth = 200, Alignment = TextAlignment.Justify },
            new() { MaxWidth = 1e5 },
            new() { MaxWidth = 200, Wrapping = TextWrapping.WrapWholeWords },
            new() { MaxWidth = 200, Wrapping = TextWrapping.NoWrap, Ellipsis = "\u2026" },
            new() { MaxWidth = 5000, MaxLines = 3, Ellipsis = "\u2026" },
        })
        {
            var watch = Stopwatch.StartNew();
            builder.Build(options);
            Assert.IsLessThan(5.0, watch.Elapsed.TotalSeconds, options.ToString());
        }
    }

    [TestMethod]
    public void LargeSizes_KeepRepresentableWidthsFinite()
    {
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        var style = new TextStyle(s_latin.Font.WithSize(1e305));
        var layout = builder.Append("aaaaaa", style).Build(new TextLayoutOptions { Ellipsis = "…", MaxWidth = 2e305, MaxLines = 1 });
        Assert.IsTrue(double.IsFinite(layout.Width));
        Assert.IsGreaterThan(0, layout.Lines[0].ContentEnd);
        layout = builder.Clear().Append("a\tb", style).Build();
        Assert.IsTrue(double.IsFinite(layout.Width));
        Assert.IsGreaterThan(0, layout.Runs[1].Width);
    }

    [TestMethod]
    public void HugeAndTinyNumbers_DoNotHangOrThrow()
    {
        const string Text = "To office \u05D0\u05D1 a\tb \u65E5\u672C co\u00ADop\nAV";
        double[] numbers = [double.Epsilon, 1e-300, 1e-9, 1, 1e9, 1e300, double.MaxValue];
        using var builder = new TextLayoutBuilder(s_fonts);
        foreach (var size in numbers)
        {
            foreach (var spacing in new[] { 0, -size, 1e300, -double.MaxValue })
            {
                var style = new TextStyle(new Font(s_latin.Font.Face, size)) { LetterSpacing = spacing, WordSpacing = -spacing, Decorations = TextDecorations.Underline };
                builder.Clear().Append(Text, style).AppendInlineBox(new SizeF64(size, size), -size, style);
                foreach (var number in numbers)
                {
                    foreach (var options in new TextLayoutOptions[]
                    {
                        new() { MaxWidth = number, TabWidth = number, LineHeight = number, Alignment = TextAlignment.Justify },
                        new() { MaxWidth = 10 * size, TabWidth = number, Alignment = TextAlignment.Center, Ellipsis = "\u2026", MaxLines = 2 },
                    })
                    {
                        var layout = builder.Build(options);
                        Assert.AreEqual(Text.Length + 1, layout.Lines[^1].Range.End);
                        for (var i = 0; i <= layout.Text.Length; i++)
                        {
                            var caret = layout.GetCaret(new TextPosition(i));
                            layout.HitTest(caret.TopLeft);
                        }
                        layout.GetSelection(new TextRange(0, layout.Text.Length));
                        foreach (var run in layout.Runs)
                        {
                            _ = run.Glyphs?.Bounds;
                        }
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Build_AllocatesOnlyTheLayout()
    {
        // The shapes of the words are in the cache of the builder after the first time.
        const string Paragraph = "The quick brown fox jumps over the lazy dog, \u05E9\u05DC\u05D5\u05DD and \u65E5\u672C\u8A9E in the office.\n";
        var options = new TextLayoutOptions { MaxWidth = 300, Alignment = TextAlignment.Justify };
        using var builder = new TextLayoutBuilder(s_fonts);
        foreach (var count in new[] { 1, 10, 200 })
        {
            var text = string.Concat(Enumerable.Repeat(Paragraph, count));
            var layout = builder.Clear().Append(text, s_latin).Build(options);
            builder.Clear().Append(text, s_latin).Build(options);

            var before = GC.GetAllocatedBytesForCurrentThread();
            builder.Clear().Append(text, s_latin).Build(options);
            var all = GC.GetAllocatedBytesForCurrentThread() - before;

            // For each unit: the text, what is at its place, its space, the number of a glyph and the position of a glyph.
            var expected = text.Length * (sizeof(char) + 1 + sizeof(double) + sizeof(uint) + 2 * sizeof(double));
            Assert.IsLessThan(expected + 160 * layout.Lines.Length + 320 * layout.Runs.Length + 2000, all, $"{count} paragraphs");
        }
    }

    [TestMethod]
    public void Clear_GivesBackAllBuffersOfALongText()
    {
        // The text changes the direction and the script all the time, so every buffer gets long.
        var text = string.Concat(Enumerable.Repeat("ab \u05D0\u05D1 (c) \u2067d\u2069 ", 1 << 14));
        using var builder = new TextLayoutBuilder(s_fonts);
        builder.Append(text.AsSpan(0, 100), s_latin).Build();
        var first = Measure();
        var second = Measure();
        Assert.IsGreaterThan(first * 0.99, second, "Something was still there.");

        long Measure()
        {
            builder.Clear();
            var before = GC.GetAllocatedBytesForCurrentThread();
            builder.Append(text, s_latin).Build();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [TestMethod]
    public void LongUnitsOfText_AreNotKept()
    {
        // One letter can have any number of marks, and the number of entries does not limit them.
        var cache = new FallbackCache();
        cache.Add(new string('a', 256), s_latin.Font, null, null);
        Assert.AreEqual(1, cache.Count);
        cache.Add(new string('a', 257), s_latin.Font, null, null);
        Assert.AreEqual(1, cache.Count);
    }
}
