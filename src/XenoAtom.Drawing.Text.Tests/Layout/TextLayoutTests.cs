using System.Globalization;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Tests.Shaping;

namespace XenoAtom.Drawing.Text.Tests.Layout;

[TestClass]
public sealed class TextLayoutTests
{
    private const double Tolerance = 1e-9;
    private const string Shalom = "\u05E9\u05DC\u05D5\u05DD";
    private const string Salam = "\u0633\u0644\u0627\u0645";

    private static readonly FontCollection s_fonts = FontCollection.FromFaces([.. TestFonts.All.Select(ShapingCase.GetFace)]);
    private static readonly TextStyle s_latin = new(new Font(ShapingCase.GetFace(TestFonts.NotoSans), 16));
    private static readonly TextStyle s_arabic = new(new Font(ShapingCase.GetFace(TestFonts.Arabic), 16));

    // Kerning over spaces and hyphens, and ligatures at the end of a line.
    private static readonly string[] s_words = ["AV", "To", "office", "Wa.", "fi", "f", "T", "a", "V-A", "y, ", "\u201CT", "co\u00ADop", "ffi\u00ADffi", "1.5"];

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(3.0)]
    [DataRow(-1.0)]
    public void Lines_TakeAsMuchAsFits(double spacing)
    {
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        var style = s_latin with { LetterSpacing = spacing };
        var random = new Random(20261225);
        for (var i = 0; i < 1000; i++)
        {
            var text = string.Join(' ', Enumerable.Range(0, random.Next(1, 20)).Select(_ => s_words[random.Next(s_words.Length)]));
            var options = new TextLayoutOptions { MaxWidth = 60 + random.NextDouble() * 200 };
            var lines = builder.Clear().Append(text, style).Build(options).Lines.ToArray();
            foreach (var line in lines)
            {
                var message = $"{spacing}: \"{text}\", {options.MaxWidth}: {line.Range}";
                Assert.AreEqual(Measure(text[line.Range.Start..line.Range.End], isEnd: line.Range.End == text.Length), line.Width, Tolerance, message);
                if (line.Range.End < text.Length)
                {
                    var next = line.Range.End + 1;
                    while (next < text.Length && text[next - 1] is not (' ' or '-' or '\u00AD'))
                    {
                        next++;
                    }
                    Assert.IsGreaterThan(options.MaxWidth, Measure(text[line.Range.Start..next], isEnd: next == text.Length), message);
                }
            }
        }

        double Measure(string line, bool isEnd)
        {
            // At the end of a line, a soft hyphen is one that can be seen.
            var shown = !isEnd && line.EndsWith('\u00AD') ? line + "\u2010" : line;
            return builder.Clear().Append(shown, style).Build().Width;
        }
    }

    [TestMethod]
    public void OverwideLine_KeepsOnlyOneCharacter_WhenReshapingMakesItTooWide()
    {
        var style = WithLigatureCarets(1, 2);
        Assert.AreEqual(2, Build("ffi", style).GetCaret(new TextPosition(2)).Left, Tolerance);
        var layout = Build("ffi", style, new TextLayoutOptions { MaxWidth = 10 });
        AssertTexts(["f", "f", "i"], GetLines(layout));
    }

    [TestMethod]
    public void Words_AreCutOnlyWhenTheyAreLongerThanALine()
    {
        var word = Build("office", s_latin).Width;
        var options = new TextLayoutOptions { MaxWidth = word * 0.7 };
        var layout = Build("a office", s_latin, options);
        AssertTexts(["a ", "offi", "ce"], GetLines(layout));
        foreach (var line in layout.Lines)
        {
            Assert.IsLessThanOrEqualTo(options.MaxWidth, line.Width);
        }

        // The ligature ffi is cut, and the letters on both sides have glyphs of their own.
        layout = Build("office", s_latin, new TextLayoutOptions { MaxWidth = Build("of", s_latin).Width });
        AssertTexts(["of", "fi", "c", "e"], GetLines(layout));
        Assert.AreEqual(Build("of", s_latin).Width, layout.Lines[0].Width, Tolerance);
        Assert.AreEqual(Build("fi", s_latin).Width, layout.Lines[1].Width, Tolerance);

        layout = Build("a office", s_latin, options with { Wrapping = TextWrapping.WrapWholeWords });
        AssertTexts(["a ", "office"], GetLines(layout));
        Assert.AreEqual(word, layout.Width, Tolerance);

        layout = Build("a office\nb", s_latin, options with { Wrapping = TextWrapping.NoWrap });
        AssertTexts(["a office\n", "b"], GetLines(layout));
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(double.Epsilon)]
    [DataRow(1e-300)]
    public void EachLine_HasACharacter_WhenNothingFits(double width)
        => AssertTexts(["a", "e\u0301", "b ", "\U0001F468\u200D\U0001F469\u200D\U0001F467"], GetLines(Build("ae\u0301b \U0001F468\u200D\U0001F469\u200D\U0001F467", s_latin, new TextLayoutOptions { MaxWidth = width })));

    [TestMethod]
    public void JoinedLetters_KeepTheirForms_WhenAWordIsCut()
    {
        // The three letters are beh. In the word, they have the forms for the start, the middle and the end.
        const string word = "\u0628\u0628\u0628";
        var whole = Build(word, s_arabic);
        var cut = Build(word, s_arabic, new TextLayoutOptions { MaxWidth = 0 });
        Assert.AreEqual(3, cut.Lines.Length);
        CollectionAssert.AreEquivalent(GetGlyphs(whole), GetGlyphs(cut));
        Assert.AreEqual(whole.Width, cut.Lines.ToArray().Sum(line => line.Width), Tolerance);
    }

    [TestMethod]
    public void LineBreaks_StartALine()
    {
        AssertTexts(["a\n", "b\r\n", "\n", "c\u2028", "d\u2029", "e\u0085", "f\u000B", "g\r", ""], GetLines(Build("a\nb\r\n\nc\u2028d\u2029e\u0085f\u000Bg\r", s_latin)));

        var empty = Build("", s_latin);
        AssertTexts([""], GetLines(empty));
        Assert.AreEqual(0, empty.Width);
        Assert.AreEqual(s_latin.Font.Metrics.LineHeight, empty.Height, Tolerance);
        Assert.AreEqual(new RectF64(0, 0, 0, empty.Height), empty.GetCaret(default));
        Assert.AreEqual(new TextHit(default, default, false), empty.HitTest(new PointF64(5, 5)));
    }

    [TestMethod]
    [DataRow('\u001C')]
    [DataRow('\u001D')]
    [DataRow('\u001E')]
    public void ParagraphSeparators_DoNotRepeatTheRestOfTheText(char separator)
    {
        var layout = Build($"a{separator}b{separator}c", s_latin);
        AssertTexts([$"a{separator}", $"b{separator}", "c"], GetLines(layout));
        Assert.AreEqual(1, layout.GetLineIndex(new TextPosition(2) { IsAfterPrevious = true }));
    }

    [TestMethod]
    public void SpacesAtTheEnd_HangOverTheLine()
    {
        var word = Build("office", s_latin).Width;
        var layout = Build("office     office", s_latin, new TextLayoutOptions { MaxWidth = word, Alignment = TextAlignment.Right });
        AssertTexts(["office     ", "office"], GetLines(layout));
        Assert.AreEqual(0, layout.Lines[0].Left, Tolerance);
        Assert.AreEqual(word, layout.Lines[0].Width, Tolerance);
        Assert.AreEqual(6, layout.Lines[0].ContentEnd);

        // A caret can stand between them.
        Assert.IsGreaterThan(word, layout.GetCaret(new TextPosition(8)).Left);
    }

    [TestMethod]
    [DataRow("\u2069")]
    [DataRow("\u200E")]
    [DataRow("\u200F")]
    [DataRow("\u200B")]
    [DataRow("\uFE0F")]
    [DataRow("\u034F")]
    [DataRow("\U000E0001")]
    public void SpacesAtTheEnd_HangOverTheLine_AlsoWithInvisibleCharacters(string mark)
    {
        var isPartOfLetter = mark is "\uFE0F" or "\u034F";
        foreach (var word in new[] { "office", Shalom })
        {
            var width = Build(word, s_latin).Width;
            foreach (var direction in new[] { TextDirection.LeftToRight, TextDirection.RightToLeft })
            {
                foreach (var alignment in Enum.GetValues<TextAlignment>())
                {
                    var options = new TextLayoutOptions { MaxWidth = width + 1, Direction = direction, Alignment = alignment };
                    var expected = Build(word, s_latin, options);
                    foreach (var end in new[] { $" {mark}", $" {mark} ", $"{mark} ", $"  {mark}{mark}" })
                    {
                        // The end of the paragraph, of the text, and of a line
                        foreach (var next in new[] { "\n" + word, "", " " + word })
                        {
                            var layout = Build(word + end + next, s_latin, options);
                            var message = $"U+{(int)mark[0]:X4}, {word}, {options}, '{end}', '{next}'";
                            Assert.AreEqual(next.Length == 0 ? 1 : 2, layout.Lines.Length, message);
                            Assert.AreEqual(width, layout.Width, Tolerance, message);
                            Assert.AreEqual(word.Length + (isPartOfLetter && end.StartsWith(mark, StringComparison.Ordinal) ? 1 : 0), layout.Lines[0].ContentEnd, message);
                            Assert.AreEqual(expected.Lines[0].Left, layout.Lines[0].Left, Tolerance, message);
                            Assert.AreEqual(GetFirst(expected), GetFirst(layout), Tolerance, message);
                        }
                    }
                }
            }
        }

        // The place of the glyphs of the word
        static double GetFirst(TextLayout layout) => layout.Runs.ToArray().Single(static run => run.Range.Start == 0).Glyphs!.Positions[0].X;
    }

    [TestMethod]
    [DataRow(TextAlignment.Start, 0.0, 1.0)]
    [DataRow(TextAlignment.End, 1.0, 0.0)]
    [DataRow(TextAlignment.Left, 0.0, 0.0)]
    [DataRow(TextAlignment.Right, 1.0, 1.0)]
    [DataRow(TextAlignment.Center, 0.5, 0.5)]
    [DataRow(TextAlignment.Justify, 0.0, 1.0)]
    public void Alignment_DependsOnTheDirectionOfTheParagraph(TextAlignment alignment, double latin, double hebrew)
    {
        var layout = Build($"abc\n{Shalom}", s_latin, new TextLayoutOptions { MaxWidth = 200, Alignment = alignment });
        Assert.AreEqual((200 - layout.Lines[0].Width) * latin, layout.Lines[0].Left, Tolerance);
        Assert.AreEqual((200 - layout.Lines[1].Width) * hebrew, layout.Lines[1].Left, Tolerance);
        Assert.IsTrue(layout.Lines[1].IsRightToLeft);

        // Without a width, the widest line is the room.
        layout = Build($"abc\n{Shalom} {Shalom}", s_latin, new TextLayoutOptions { Alignment = alignment });
        Assert.AreEqual((layout.Width - layout.Lines[0].Width) * latin, layout.Lines[0].Left, Tolerance);
        Assert.AreEqual(0, layout.Lines[1].Left, Tolerance);
    }

    [TestMethod]
    public void Justify_MakesTheSpacesWider()
    {
        var options = new TextLayoutOptions { MaxWidth = 100, Alignment = TextAlignment.Justify };
        var layout = Build("a b c office office\nd e", s_latin, options);
        AssertTexts(["a b c office ", "office\n", "d e"], GetLines(layout));
        Assert.AreEqual(100, layout.Lines[0].Width, Tolerance);
        Assert.AreEqual(Build("office", s_latin).Width, layout.Lines[1].Width, Tolerance, "The end of a paragraph");
        var space = Build("a b", s_latin).Width - Build("a", s_latin).Width - Build("b", s_latin).Width;
        var added = (100 - Build("a b c office", s_latin).Width) / 3;
        Assert.AreEqual(space + added, layout.GetSelection(new TextRange(1, 2))[0].Width, Tolerance);
        Assert.AreEqual(space + added, layout.GetSelection(new TextRange(5, 6))[0].Width, Tolerance);

        // The last glyph stands where the caret after it says.
        var run = layout.Runs[0];
        Assert.AreEqual(100, run.Left + run.Width, Tolerance);
        Assert.AreEqual(layout.GetCaret(new TextPosition(11)).Left, run.Glyphs!.Positions[^1].X, Tolerance);

        // Text before a tab stays in its column.
        layout = Build("a b\tc d office", s_latin, options with { TabWidth = 40, MaxWidth = 90 });
        Assert.AreEqual(space, layout.GetSelection(new TextRange(1, 2))[0].Width, Tolerance);
        Assert.AreEqual(40, layout.GetCaret(new TextPosition(4)).Left, Tolerance);
        Assert.AreEqual(90, layout.Lines[0].Width, Tolerance);
    }

    [TestMethod]
    public void Tabs_GoToTheNextStop()
    {
        var options = new TextLayoutOptions { TabWidth = 50 };
        var layout = Build("a\tb\t\tc", s_latin, options);
        Assert.AreEqual(50, layout.GetCaret(new TextPosition(2)).Left, Tolerance);
        Assert.AreEqual(150, layout.GetCaret(new TextPosition(5)).Left, Tolerance);

        // From right to left, the stops count from the right side.
        layout = Build($"\u05D0\t{Shalom}", s_latin, options with { MaxWidth = 300 });
        Assert.AreEqual(250, layout.GetCaret(new TextPosition(2)).Left, Tolerance);

        // The third stop divided by the distance rounds to just below three.
        layout = Build("\t\t\t\ta", s_latin, options with { TabWidth = 15.2 });
        Assert.AreEqual(60.8, layout.GetCaret(new TextPosition(4)).Left, Tolerance);

        // Whatever the distance is, a tab goes from each stop to the next one.
        for (var width = 0.1; width < 40; width += 0.1)
        {
            layout = Build(new string('\t', 40), s_latin, options with { TabWidth = width });
            for (var i = 1; i <= 40; i++)
            {
                Assert.AreEqual(i * width, layout.GetCaret(new TextPosition(i)).Left, 1e-6, $"{width}, {i}");
            }
        }

        // Eight spaces, when nobody says it.
        Assert.AreEqual(Build("        ", s_latin).GetCaret(new TextPosition(8)).Left, Build("\t", s_latin).GetCaret(new TextPosition(1)).Left, Tolerance);
    }

    [TestMethod]
    public void Ellipsis_LeavesAsMuchTextAsFits()
    {
        const string text = "To office AV fi Wa. office and more";
        for (var width = 0.0; width < 260; width += 1.7)
        {
            foreach (var options in new TextLayoutOptions[]
            {
                new() { MaxWidth = width, Ellipsis = "\u2026", Wrapping = TextWrapping.NoWrap },
                new() { MaxWidth = width, Ellipsis = "\u2026", MaxLines = 1 },
            })
            {
                var layout = Build(text, s_latin, options);
                var line = layout.Lines[0];
                Assert.AreEqual(1, layout.Lines.Length);
                Assert.AreEqual(text.Length, line.Range.End);
                Assert.AreEqual(layout.IsTruncated, line.HasEllipsis);
                if (!line.HasEllipsis)
                {
                    Assert.AreEqual(text.Length, line.ContentEnd);
                    Assert.IsLessThanOrEqualTo(width, line.Width);
                    continue;
                }

                Assert.AreEqual(Build(text[..line.ContentEnd] + "\u2026", s_latin).Width, line.Width, 1);
                Assert.IsTrue(line.Width <= width || line.ContentEnd == 0);
                Assert.IsFalse(text[..line.ContentEnd].EndsWith(' '));
                var next = line.ContentEnd + (text[line.ContentEnd] == ' ' ? 2 : 1);
                Assert.IsGreaterThan(width - 1, Build(text[..next] + "\u2026", s_latin).Width, $"{width}: {text[..line.ContentEnd]}");

                // What is hidden has its caret before the ellipsis.
                var end = layout.GetCaret(new TextPosition(line.ContentEnd) { IsAfterPrevious = true }).Left;
                Assert.AreEqual(end, layout.GetCaret(new TextPosition(text.Length)).Left);
                Assert.AreEqual(end, layout.GetCaret(new TextPosition(line.ContentEnd + 1)).Left);
            }
        }
    }

    [TestMethod]
    public void Ellipsis_UsesTheWidthOfTheReshapedLigature()
    {
        var style = WithLigatureCarets(500, 900);
        var width = Build("ff", style).Width + Build("…", style).Width;
        var layout = Build("ffi more", style, new TextLayoutOptions { MaxLines = 1, MaxWidth = width + 0.01, Ellipsis = "…" });
        Assert.AreEqual(2, layout.Lines[0].ContentEnd);
        Assert.AreEqual(width, layout.Width, Tolerance);
    }

    [TestMethod]
    public void Ellipsis_FitsWithTheStyleOfTheLastShownCharacter()
    {
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        var large = new TextStyle(s_latin.Font.WithSize(64));
        var width = Build("W", large).Width + Build("ii", s_latin).Width + Build("…", s_latin).Width + 0.1;
        var options = new TextLayoutOptions { Ellipsis = "…", MaxWidth = width, Wrapping = TextWrapping.NoWrap };
        var layout = builder.Append("W", large).Append("iiiiiiiiii", s_latin).Build(options);
        Assert.AreEqual(3, layout.Lines[0].ContentEnd);
        Assert.AreSame(s_latin, layout.Runs[^1].Style);

        layout = builder.Clear().Append("e", s_latin).Append("\u0301", large).Append(" rest of the text", s_latin)
            .Build(options with { MaxWidth = Build("é…", s_latin).Width + 0.1 });
        Assert.AreEqual(2, layout.Lines[0].ContentEnd);
        Assert.AreSame(s_latin, layout.Runs[^1].Style);
    }

    [TestMethod]
    public void Ellipsis_StandsAtTheEndOfTheParagraph()
    {
        var options = new TextLayoutOptions { Ellipsis = "...", MaxLines = 1 };
        var layout = Build($"{Shalom} {Shalom}\nabc", s_latin, options);
        Assert.IsTrue(layout.RunArray[0].IsAdded, "On the left side");
        Assert.AreEqual(0, layout.Runs[0].Left);

        // A line break hides the next line, and the text before it fits.
        layout = Build("abc\nd", s_latin, options);
        Assert.IsTrue(layout.Lines[0].HasEllipsis);
        Assert.AreEqual(3, layout.Lines[0].ContentEnd);
        Assert.IsFalse(Build("abc\n", s_latin, options).Lines[0].HasEllipsis, "Nothing is hidden but an empty line.");

        // Without an ellipsis, the lines after the last one are just not there.
        layout = Build("abc\nd", s_latin, options with { Ellipsis = null });
        Assert.IsFalse(layout.Lines[0].HasEllipsis);
        Assert.IsTrue(layout.IsTruncated);
        Assert.AreEqual(Build("abc", s_latin).Width, layout.Width, Tolerance);
    }

    [TestMethod]
    public void SoftHyphens_AreSeenAtTheEndOfALine()
    {
        var width = Build("co\u2010", s_latin).Width;
        var layout = Build("co\u00ADop", s_latin, new TextLayoutOptions { MaxWidth = width });
        AssertTexts(["co\u00AD", "op"], GetLines(layout));
        Assert.AreEqual(width, layout.Lines[0].Width, Tolerance);
        Assert.AreEqual(Build("coop", s_latin).Width, Build("co\u00ADop", s_latin).Width, Tolerance);

        // When the hyphen does not fit, the line ends at an earlier place.
        layout = Build("a co\u00ADop", s_latin, new TextLayoutOptions { MaxWidth = Build("a co", s_latin).Width + 1 });
        Assert.AreEqual("a ", GetLines(layout)[0]);
    }

    [TestMethod]
    public void AddOutline_HasAllGlyphsAndLines()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        var struck = s_latin with { Decorations = TextDecorations.Underline | TextDecorations.Strikethrough };
        var layout = builder.Append("gHj ", struck).Append(Shalom + "\nabc", s_latin).Build();
        var path = new PathBuilder().AddRect(new(500, 500, 501, 501));
        layout.AddOutline(path);
        var outline = path.Build();
        Assert.IsTrue(outline.Contains(new PointF64(500.5, 500.5)), "What was there stays.");

        // The outline of each run on its own, or a line: something is inside of the path if it is inside of one of them. So the lines make no holes.
        var parts = layout.Runs.ToArray().Where(static run => run.Glyphs is not null).Select(static run => new PathBuilder().AddGlyphs(run.Glyphs!).Build()).ToArray();
        var random = new Random(4);
        var (inside, both) = (0, 0);
        for (var i = 0; i < 20_000; i++)
        {
            var point = new PointF64(random.NextDouble() * layout.Width, random.NextDouble() * layout.Height);
            var isInGlyph = parts.Any(part => part.Contains(point));
            var isInLine = layout.Decorations.ToArray().Any(line => line.Bounds.Contains(point));
            Assert.AreEqual(isInGlyph || isInLine, outline.Contains(point), $"{point}");
            inside += isInGlyph ? 1 : 0;
            both += isInGlyph && isInLine ? 1 : 0;
        }
        Assert.IsGreaterThan(1000, inside);
        Assert.IsGreaterThan(50, both);
        Assert.ThrowsExactly<ArgumentNullException>(() => layout.AddOutline(null!));
    }

    [TestMethod]
    public void Text_OfTheSizeZero_HasNoWidth()
    {
        // With a tab, a mark, a soft hyphen and another font, in a room without a width.
        var none = s_latin with { Font = s_latin.Font.WithSize(0), Decorations = TextDecorations.Underline };
        const string text = "of\tfice x\u0301 co\u00ADop\t\u0628\u0628";
        foreach (var options in new TextLayoutOptions[] { new(), new() { MaxWidth = 0 }, new() { MaxWidth = 50, Alignment = TextAlignment.Justify, MaxLines = 1 } })
        {
            var layout = Build(text, none, options);
            Assert.AreEqual((0.0, 0.0, 1), (layout.Width, layout.Height, layout.Lines.Length), $"{options}");
            Assert.IsTrue(GetPlaces(layout).All(place => place.IsFinite && place.Y == 0), $"{options}");
            Assert.IsTrue(layout.Runs.ToArray().All(run => run.Width == 0 && run.Glyphs is null or { Bounds.IsEmpty: true }), $"{options}");
            Assert.IsTrue(layout.GetCaret(new TextPosition(3)).IsFinite, $"{options}");
        }

        // What the caller sets stays: the space between letters and words, and the tabs.
        Assert.AreEqual(2 * 2.5, Build("abc", none with { LetterSpacing = 2.5 }).Width, Tolerance);
        Assert.AreEqual(4, Build("a b", none with { WordSpacing = 4 }).Width, Tolerance);
        Assert.AreEqual(60, Build("a\tb\tc", none, new() { TabWidth = 30 }).Width, Tolerance);

        // Beside other text, it takes no room.
        using var builder = new TextLayoutBuilder(s_fonts);
        var mixed = builder.Append("ab", s_latin).Append("office", none).Append("cd", s_latin).Build();
        var visible = builder.Clear().Append("ab", s_latin).Append("cd", s_latin with { Color = Colors.Red }).Build();
        Assert.AreEqual(visible.Height, mixed.Height, Tolerance);
        Assert.AreEqual(visible.Runs[0].Width + visible.Runs[1].Width, mixed.Width, 0.5, "Without kerning between b and c");
    }

    [TestMethod]
    public void Glyphs_HaveTheirTextIfSomebodyAsks()
    {
        var options = new TextLayoutOptions { IncludeTextInGlyphs = true };
        var layout = Build("office", s_latin);
        Assert.IsNull(layout.Runs[0].Glyphs!.Text);
        Assert.IsTrue(layout.Runs[0].Glyphs!.Clusters.IsEmpty);

        // A ligature has three letters, and a letter with two marks has three glyphs.
        layout = Build("office", s_latin, options);
        Assert.AreSame(layout.Text, layout.Runs[0].Glyphs!.Text);
        AssertClusters([new(0, 1), new(1, 4), new(4, 5), new(5, 6)], layout.Runs[0]);
        AssertClusters([new(0, 3), new(0, 3), new(0, 3), new(3, 4)], Build("x\u0301\u0323y", s_latin, options).Runs[0]);

        // From left to right, so an Arabic text goes backwards. Its letters can have several glyphs.
        var word = Build("\u0628\u0628\u0628", s_arabic, options).Runs[0].Glyphs!.Clusters.ToArray();
        CollectionAssert.AreEqual(new TextRange[] { new(2, 3), new(1, 2), new(0, 1) }, word.Distinct().ToArray());
        CollectionAssert.AreEqual(word.OrderByDescending(cluster => cluster.Start).ToArray(), word);

        // Each line has its places in the whole text. What is added at its end is not in there.
        layout = Build("co\u00ADop", s_latin, options with { MaxWidth = Build("co\u2010", s_latin).Width });
        Assert.AreEqual(3, layout.Runs.Length);
        AssertClusters([new(3, 3)], layout.Runs[1]);
        AssertClusters([new(3, 4), new(4, 5)], layout.Runs[2]);
        Assert.AreSame(layout.Text, layout.Runs[2].Glyphs!.Text);
        layout = Build("abc def", s_latin, options with { MaxLines = 1, MaxWidth = Build("abc...", s_latin).Width + 1e-6, Ellipsis = "..." });
        AssertClusters([new(0, 1), new(1, 2), new(2, 3)], layout.Runs[0]);
        AssertClusters([new(3, 3), new(3, 3), new(3, 3)], layout.Runs[1]);

        // A ligature has the color of its first letter, and also the text of the others.
        using var builder = new TextLayoutBuilder(s_fonts);
        layout = builder.Append("of", s_latin).Append("fice", s_latin with { Color = Colors.Red }).Build(options);
        AssertClusters([new(0, 1), new(1, 4)], layout.Runs[0]);
        AssertClusters([new(4, 5), new(5, 6)], layout.Runs[1]);

        static void AssertClusters(TextRange[] expected, in TextRun run) => CollectionAssert.AreEqual(expected, run.Glyphs!.Clusters.ToArray());
    }

    [TestMethod]
    public void MixedDirections_HaveTheirVisualOrder()
    {
        // In memory: abc SHALOM def. On the screen: abc MOLAHS def.
        var layout = Build($"abc {Shalom} def", s_latin);
        AssertTexts(["abc ", Shalom, " def"], GetRuns(layout));

        layout = Build($"abc {Shalom} def", s_latin, new TextLayoutOptions { Direction = TextDirection.RightToLeft });
        AssertTexts(["def", " ", Shalom, " ", "abc"], GetRuns(layout));

        // Both sides of the place between them: beside c and its space, or beside the first Hebrew letter, which is on the right.
        layout = Build($"abc{Shalom}", s_latin);
        var latin = Build("abc", s_latin).Width;
        Assert.AreEqual(latin, layout.GetCaret(new TextPosition(3) { IsAfterPrevious = true }).Left, Tolerance);
        Assert.AreEqual(layout.Width, layout.GetCaret(new TextPosition(3)).Left, Tolerance);
        Assert.AreEqual(latin, layout.GetCaret(new TextPosition(7) { IsAfterPrevious = true }).Left, Tolerance);
        Assert.AreEqual(layout.Width, layout.GetCaret(new TextPosition(7)).Left, Tolerance, "The end of the line");

        // One selection, two rectangles.
        var selection = layout.GetSelection(new TextRange(2, 5));
        Assert.AreEqual(2, selection.Length);
        Assert.AreEqual(latin, selection[0].Right, Tolerance);
        Assert.AreEqual(layout.Width, selection[1].Right, Tolerance);
        Assert.AreEqual(1, layout.GetSelection(new TextRange(0, 7)).Length);
        CollectionAssert.AreEqual(selection, layout.GetSelection(new TextRange(5, 2)));
        Assert.AreEqual(0, layout.GetSelection(new TextRange(3, 3)).Length);
    }

    [TestMethod]
    public void Range_IsNormalized()
    {
        Assert.AreEqual(new TextRange(2, 5), new TextRange(5, 2).Normalize());
        Assert.AreEqual(new TextRange(2, 5), new TextRange(2, 5).Normalize());
        Assert.AreEqual(new TextRange(3, 3), new TextRange(3, 3).Normalize());
        Assert.IsTrue(new TextRange(5, 2).Normalize().Contains(2));
    }

    [TestMethod]
    public void Caret_HasAWidth()
    {
        var layout = Build("abc\ndef", s_latin);
        var place = layout.GetCaret(new TextPosition(5));
        Assert.AreEqual(new RectF64(place.Left, layout.Lines[1].Top, place.Left, layout.Lines[1].Top + layout.Lines[1].Height), place);
        Assert.AreEqual(new RectF64(place.Left, place.Top, place.Left + 1.5, place.Bottom), layout.GetCaret(new TextPosition(5), 1.5));
    }

    [TestMethod]
    public void Selection_FitsInASpan()
    {
        // Three lines, and two pieces in the one with both directions.
        var layout = Build($"abc\nab{Shalom}\nabc", s_latin);
        var expected = layout.GetSelection(new TextRange(1, 8));
        Assert.HasCount(3, expected);

        var found = new RectF64[5];
        for (var length = 0; length <= found.Length; length++)
        {
            Array.Clear(found);
            Assert.AreEqual(3, layout.GetSelection(new TextRange(8, 1), found.AsSpan(0, length)));
            RectF64[] shown = [.. expected.Take(length), .. new RectF64[found.Length - Math.Min(length, 3)]];
            CollectionAssert.AreEqual(shown, found, $"{length}");
        }
        Assert.AreEqual(0, layout.GetSelection(new TextRange(3, 3), found));

        // More than the array one has on its stack
        layout = Build(string.Concat(Enumerable.Repeat("a\n", 40)), s_latin);
        var many = layout.GetSelection(new TextRange(0, layout.Text.Length));
        CollectionAssert.AreEqual(layout.LineArray[..40].Select(line => line.Top).ToArray(), many.Select(rect => rect.Top).ToArray());

        var before = GC.GetAllocatedBytesForCurrentThread();
        layout.GetSelection(new TextRange(0, 8), found);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    public void Styles_HaveOneCaretBetweenThem()
    {
        // Both sides of a place come from other sums, whose rounding grows with the length of the runs.
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        foreach (var (style, words) in new[] { (s_latin, "The quick brown fox jumps over the lazy dog. "), (new TextStyle(new Font(ShapingCase.GetFace(TestFonts.Hebrew), 16)), Shalom + " ") })
        {
            foreach (var alignment in new[] { TextAlignment.Left, TextAlignment.Center, TextAlignment.Right })
            {
                builder.Clear();
                var ends = new List<int>();
                for (var i = 0; i < 12; i++)
                {
                    var text = string.Concat(Enumerable.Repeat(words, 10 * i + 1));
                    builder.Append(text, style with { Font = style.Font.WithSize(11.3 + 0.7 * (i % 2)) });
                    ends.Add((ends.Count > 0 ? ends[^1] : 0) + text.Length);
                }
                var layout = builder.Build(new TextLayoutOptions { MaxWidth = 1000, Wrapping = TextWrapping.NoWrap, Alignment = alignment });
                Assert.AreEqual(1, layout.GetSelection(new TextRange(0, ends[^1])).Length);
                foreach (var end in ends[..^1])
                {
                    var left = layout.GetCaret(new TextPosition(end)).Left;
                    Assert.AreEqual(left, layout.GetCaret(new TextPosition(end) { IsAfterPrevious = true }).Left, 1e-6);
                    Assert.AreEqual(new TextPosition(end), layout.HitTest(new PointF64(left - 0.01, 1)).Position, $"{alignment}, {end}, {left}");
                    Assert.AreEqual(new TextPosition(end), layout.HitTest(new PointF64(left + 0.01, 1)).Position, $"{alignment}, {end}, {left}");
                }
            }
        }
    }

    [TestMethod]
    public void DirectionChange_KeepsBothCaretsFarFromTheOrigin()
    {
        var layout = Build("abc" + Shalom, s_latin, new TextLayoutOptions { MaxWidth = 1e12, Alignment = TextAlignment.Right });
        var before = new TextPosition(3) { IsAfterPrevious = true };
        var left = layout.GetCaret(before).Left;
        Assert.AreEqual(before, layout.HitTest(new PointF64(left - 0.1, 1)).Position);
        Assert.AreEqual(2, layout.GetSelection(new TextRange(2, 5)).Length);
    }

    [TestMethod]
    [DataRow("abc", "1 2 3")]
    [DataRow("a\u0301b \U0001F468\u200D\U0001F469\u200D\U0001F467c", "2 3 4 12 13", DisplayName = "Characters with several units")]
    [DataRow("office", "1 2 3 4 5 6", DisplayName = "Letters in one glyph")]
    [DataRow("a\u200E\u200Bb\u200F", "1 5", DisplayName = "Characters without a width")]
    [DataRow("a\tb", "1 2 3")]
    [DataRow("abc" + Shalom, "1 2 3< 6 5 4 3", DisplayName = "abc SHALOM")]
    [DataRow("abc" + Shalom + "de", "1 2 3< 6 5 4 3 8 9", DisplayName = "abc SHALOM de")]
    [DataRow("a" + Salam + "12b", "1< 6 7< 4 3 2 1 8", DisplayName = "a SALAM 12 b")]
    public void StepsToTheRight_GoOverEachVisibleCharacter(string text, string expected)
    {
        var layout = Build(text, s_latin, new TextLayoutOptions { Direction = TextDirection.LeftToRight });
        Assert.AreEqual(expected, GetSteps(layout, default, toRight: true));
    }

    [TestMethod]
    [DataRow(Shalom, "1 2 3 4", DisplayName = "SHALOM")]
    [DataRow(Shalom + " 12 " + Shalom, "1 2 3 4 5< 6 5 8 9 10 11 12", DisplayName = "SHALOM 12 SHALOM")]
    [DataRow(Shalom + " abc", "1 2 3 4 5< 7 6 5", DisplayName = "SHALOM abc")]
    public void StepsToTheLeft_GoOnInATextFromRightToLeft(string text, string expected)
    {
        var layout = Build(text, s_latin);
        Assert.IsTrue(layout.Lines[0].IsRightToLeft);
        Assert.AreEqual(expected, GetSteps(layout, default, toRight: false));
    }

    [TestMethod]
    public void Steps_GoOnAtTheSideOfALine()
    {
        // The end of the first line and the start of the second are one place in the text.
        var layout = Build("abc def", s_latin, new TextLayoutOptions { MaxWidth = Build("abc d", s_latin).Width });
        AssertTexts(["abc ", "def"], GetLines(layout));
        Assert.AreEqual("1 2 3 4 5 6 7", GetSteps(layout, default, toRight: true));
        Assert.AreEqual("6 5 4 3 2 1 0", GetSteps(layout, new TextPosition(7), toRight: false));
        Assert.AreEqual(new TextPosition(4), layout.GetPositionRightOf(new TextPosition(4) { IsAfterPrevious = true }), "From the end of the first line");
        Assert.AreEqual(new TextPosition(3), layout.GetPositionLeftOf(new TextPosition(4) { IsAfterPrevious = true }));

        layout = Build("co\u00ADop", s_latin, new TextLayoutOptions { MaxWidth = Build("co\u2010", s_latin).Width });
        AssertTexts(["co\u00AD", "op"], GetLines(layout));
        Assert.AreEqual("1 3 4 5", GetSteps(layout, default, toRight: true));
        Assert.AreEqual("4 3 1 0", GetSteps(layout, new TextPosition(5), toRight: false));

        layout = Build($"{Shalom} {Shalom}", s_latin, new TextLayoutOptions { MaxWidth = Build(Shalom, s_latin).Width });
        Assert.AreEqual(2, layout.Lines.Length);
        Assert.AreEqual("1 2 3 4 5 6 7 8 9", GetSteps(layout, default, toRight: false));
        Assert.AreEqual("8 7 6 5 4 3 2 1 0", GetSteps(layout, new TextPosition(9), toRight: true));

        // The second line starts with the last letter of its Hebrew word on the left, which is another place in the text.
        layout = Build($"abc {Shalom} d", s_latin, new TextLayoutOptions { MaxWidth = Build("abc ", s_latin).Width, Wrapping = TextWrapping.WrapWholeWords });
        AssertTexts(["abc ", Shalom + " ", "d"], GetLines(layout));
        Assert.AreEqual("1 2 3 4< 8< 7 6 5 4 9 10", GetSteps(layout, default, toRight: true));
    }

    [TestMethod]
    public void Steps_GoOnInTheNextParagraph()
    {
        var layout = Build("ab\n\r\nc\n", s_latin);
        Assert.AreEqual("1 2 3 5 6 7", GetSteps(layout, default, toRight: true));
        Assert.AreEqual("6 5 3 2 1 0", GetSteps(layout, new TextPosition(7), toRight: false));

        // In a paragraph from right to left, the right side is the start.
        layout = Build($"ab\n{Shalom}", s_latin);
        Assert.AreEqual(new TextPosition(3), layout.GetPositionRightOf(new TextPosition(2)));
        Assert.AreEqual(new TextPosition(2), layout.GetPositionRightOf(new TextPosition(3)));
        Assert.AreEqual("4 5 6 7", GetSteps(layout, new TextPosition(3), toRight: false));

        // The end of a paragraph is where a text goes on, not beside the first letter of its last word.
        layout = Build($"ab{Shalom}\nc", s_latin);
        Assert.AreEqual(new TextPosition(6), layout.GetPositionLeftOf(new TextPosition(7)));
    }

    [TestMethod]
    [DataRow(TextDirection.LeftToRight)]
    [DataRow(TextDirection.RightToLeft)]
    public void Steps_StayWhereNothingComes(TextDirection direction)
    {
        var options = new TextLayoutOptions { Direction = direction };
        foreach (var text in new[] { "", "\u200E" })
        {
            var layout = Build(text, s_latin, options);
            foreach (var position in new[] { default, new TextPosition(text.Length), new TextPosition(text.Length) { IsAfterPrevious = true } })
            {
                Assert.AreEqual(position, layout.GetPositionLeftOf(position));
                Assert.AreEqual(position, layout.GetPositionRightOf(position));
            }
        }

        // An ellipsis hides the rest of the text.
        var cut = Build("abc def", s_latin, options with { MaxLines = 1, MaxWidth = Build("abc...", s_latin).Width + 1e-6, Ellipsis = "..." });
        Assert.IsTrue(cut.IsTruncated);
        Assert.AreEqual("1 2 3", GetSteps(cut, default, toRight: true));
        foreach (var index in new[] { 3, 5, 7 })
        {
            Assert.AreEqual(new TextPosition(index), cut.GetPositionRightOf(new TextPosition(index)));
            Assert.AreEqual(new TextPosition(2), cut.GetPositionLeftOf(new TextPosition(index)));
        }
        cut = Build("abc def", s_latin, options with { MaxLines = 1, MaxWidth = 0, Ellipsis = "..." });
        Assert.AreEqual(default, cut.GetPositionRightOf(default));
        Assert.AreEqual(default, cut.GetPositionLeftOf(default));
    }

    [TestMethod]
    public void Steps_AllocateNothing()
    {
        var layout = Build($"abc {Shalom} 12 def\n{Shalom} abc", s_latin, new TextLayoutOptions { MaxWidth = 60 });
        Walk();
        var before = GC.GetAllocatedBytesForCurrentThread();
        Walk();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Walk()
        {
            for (var i = 0; i <= layout.Text.Length; i++)
            {
                layout.GetPositionLeftOf(new TextPosition(i));
                layout.GetPositionRightOf(new TextPosition(i));
            }
        }
    }

    [TestMethod]
    public void HitTest_FindsTheNearestCaret()
    {
        var layout = Build("abc def", s_latin, new TextLayoutOptions { MaxWidth = 40 });
        AssertTexts(["abc ", "def"], GetLines(layout));
        var a = layout.GetSelection(new TextRange(0, 1))[0];
        Assert.AreEqual(new TextHit(new TextPosition(0), new TextRange(0, 1), true), layout.HitTest(new PointF64(a.Width * 0.4, 1)));
        Assert.AreEqual(new TextHit(new TextPosition(1), new TextRange(0, 1), true), layout.HitTest(new PointF64(a.Width * 0.6, 1)));
        Assert.AreEqual(new TextHit(new TextPosition(0), new TextRange(0, 1), false), layout.HitTest(new PointF64(-100, -100)));

        // The end of the first line, and not the start of the second one.
        var end = layout.HitTest(new PointF64(1000, 1));
        Assert.AreEqual(new TextPosition(4) { IsAfterPrevious = true }, end.Position);
        Assert.IsFalse(end.IsInside);
        Assert.AreEqual(0, layout.GetLineIndex(end.Position));
        Assert.AreEqual(1, layout.GetLineIndex(new TextPosition(4)));
        Assert.AreEqual(new TextPosition(7), layout.HitTest(new PointF64(1000, 1000)).Position);

        // A click beside a line break stays in its line.
        Assert.AreEqual(new TextPosition(1), Build("a\nb", s_latin).HitTest(new PointF64(100, 1)).Position);

        foreach (var point in new PointF64[] { new(double.NaN, double.NaN), new(double.NegativeInfinity, 0), new(double.PositiveInfinity, double.PositiveInfinity) })
        {
            Assert.IsFalse(layout.HitTest(point).IsInside);
        }
    }

    /// <summary>Fonts that only have other measures, as with <c>ascent-override</c> of a page, are the same font for the glyphs.</summary>
    [TestMethod]
    public void OtherMeasures_ChangeTheLine_AndNotTheGlyphs()
    {
        var plain = s_latin.Font;
        var changed = new Font(plain.Face, plain.Size, new FontOptions { AscentOverrideEm = 0.5, DescentOverrideEm = 0.1, LineGapOverrideEm = 0 });
        using var builder = new TextLayoutBuilder(s_fonts);

        // A ligature and a pair of letters that stand closer go over the border.
        var expected = Build("office AV", s_latin);
        var layout = builder.Append("of", s_latin).Append("fice A", new TextStyle(changed)).Append("V", s_latin).Build();
        Assert.AreEqual(expected.Width, layout.Width, Tolerance);
        Assert.AreEqual(expected.Height, layout.Height, Tolerance);
        CollectionAssert.AreEqual(GetGlyphs(expected), GetGlyphs(layout));
        Assert.HasCount(1, layout.Lines.ToArray());

        // Each line has the measures of its own fonts, whichever font has shaped the text.
        foreach (var (first, second) in new[] { (plain, changed), (changed, plain) })
        {
            layout = builder.Clear().Append("office ", new TextStyle(first)).Append("office", new TextStyle(second)).Build(new TextLayoutOptions { MaxWidth = 60 });
            Assert.AreEqual(2, layout.Lines.Length);
            Assert.AreEqual(Build("office", new TextStyle(first)).Height, layout.Lines[0].Height, Tolerance);
            Assert.AreEqual(Build("office", new TextStyle(second)).Height, layout.Lines[1].Height, Tolerance);
            Assert.AreEqual(first, layout.Runs[0].Font);
            Assert.AreEqual(second, layout.Runs[^1].Font);
        }

        static uint[] GetGlyphs(TextLayout layout) => [.. layout.Runs.ToArray().SelectMany(static run => run.Glyphs!.Glyphs.ToArray())];
    }

    [TestMethod]
    public void CharactersAndWords_AreThoseOfUnicode()
    {
        var layout = Build("don't e\u0301te\u0301 1.5\r\n", s_latin);
        Assert.AreEqual(new TextRange(0, 5), layout.GetWord(2));
        Assert.AreEqual(new TextRange(5, 6), layout.GetWord(5));
        Assert.AreEqual(new TextRange(6, 11), layout.GetWord(11 - 1));
        Assert.AreEqual(new TextRange(6, 8), layout.GetCharacter(7));
        Assert.AreEqual(new TextRange(12, 15), layout.GetWord(13));
        Assert.AreEqual(new TextRange(15, 17), layout.GetCharacter(16));
        Assert.AreEqual(new TextRange(17, 17), layout.GetCharacter(17));
        Assert.AreEqual(new TextRange(17, 17), layout.GetWord(17));

        // A caret does not stand inside of a character, and a selection has all of it.
        Assert.AreEqual(layout.GetCaret(new TextPosition(6)), layout.GetCaret(new TextPosition(7)));
        Assert.IsEmpty(layout.GetSelection(new TextRange(7, 7)));
        CollectionAssert.AreEqual(layout.GetSelection(new TextRange(6, 8)), layout.GetSelection(new TextRange(7, 8)));
        CollectionAssert.AreEqual(layout.GetSelection(new TextRange(6, 8)), layout.GetSelection(new TextRange(6, 7)));
    }

    [TestMethod]
    public void Spacing_IsBetweenCharacters()
    {
        var plain = Build("a b", s_latin).Width;
        Assert.AreEqual(plain + 2 * 2, Build("a b", s_latin with { LetterSpacing = 2 }).Width, Tolerance);
        Assert.AreEqual(plain + 5, Build("a b", s_latin with { WordSpacing = 5 }).Width, Tolerance);

        // No ligature, unless somebody asks for it.
        Assert.AreEqual(3, GetGlyphs(Build("ffi", s_latin with { LetterSpacing = 1 })).Length);
        Assert.AreEqual(1, GetGlyphs(Build("ffi", s_latin)).Length);
        var font = new Font(s_latin.Font.Face, 16, new FontOptions { Features = [new("liga")] });
        Assert.AreEqual(1, GetGlyphs(Build("ffi", new TextStyle(font) { LetterSpacing = 1 })).Length);

        // From right to left too, with no space at the left and right side of the word.
        var layout = Build(Shalom, s_latin with { LetterSpacing = 4 });
        var (places, plainPlaces) = (GetPlaces(layout), GetPlaces(Build(Shalom, s_latin)));
        Assert.AreEqual(plainPlaces[^1].X + 3 * 4, places[^1].X, Tolerance);
        Assert.AreEqual(plainPlaces[0].X, places[0].X, Tolerance);

        // Letters that join stay together. A space between words can still be wider.
        Assert.AreEqual(Build("\u0628\u0628 \u0628", s_arabic).Width, Build("\u0628\u0628 \u0628", s_arabic with { LetterSpacing = 5 }).Width, Tolerance);
        Assert.AreEqual(Build("\u0628\u0628 \u0628", s_arabic).Width + 7, Build("\u0628\u0628 \u0628", s_arabic with { WordSpacing = 7 }).Width, Tolerance);

        // A character of several clusters of the font stays together.
        const string syllable = "\u0915\u094D\u200D\u0937";
        var devanagari = new TextStyle(new Font(ShapingCase.GetFace(TestFonts.Devanagari), 16));
        CollectionAssert.AreEqual(GetPlaces(Build(syllable, devanagari)), GetPlaces(Build(syllable, devanagari with { LetterSpacing = 9 })));
    }

    [TestMethod]
    public void Spacing_IsTheMeanOfBothNeighbors()
    {
        // The same text with nearly no space says where each character stands from left to right. "Nearly", so that both are shaped alike.
        const double None = 1e-12;
        const double Tab = 50;
        double[] spacings = [None, 3, 10, -1];
        string[] parts = ["a", "bc ", "W", "x", "T\u200B", "\u200B", "e\u0301", " ", "\t", "\u05E9\u05DC ", "\u05D5", "12", "box"];
        var random = new Random(20261226);
        using var builder = new TextLayoutBuilder(s_fonts);
        var checkedGlyphs = 0;
        for (var i = 0; i < 2000; i++)
        {
            var text = Enumerable.Range(0, random.Next(1, 9)).Select(_ => (Part: parts[random.Next(parts.Length)], Spacing: spacings[random.Next(spacings.Length)])).ToArray();
            var options = new TextLayoutOptions { TabWidth = Tab, Direction = (TextDirection)random.Next(3) };
            var plain = BuildParts(isSpaced: false);
            var layout = BuildParts(isSpaced: true);
            var message = $"Text {i}, {options.Direction}: {string.Join('|', text.Select(part => $"{LayoutFormatter.Escape(part.Part)} {part.Spacing}"))}\n{LayoutFormatter.Format(plain)}\n{LayoutFormatter.Format(layout)}";
            LayoutChecker.Check(layout, options, message);

            // From the side where the line starts, because a tab counts from there
            var line = plain.Lines[0];
            var characters = new List<(TextRange Range, double Left, double Width, bool IsTab, bool HasInk, double Spacing)>();
            for (var start = 0; start < line.ContentEnd; start = plain.GetCharacter(start).End)
            {
                var box = plain.GetSelection(plain.GetCharacter(start))[0];
                var character = plain.Text[start];
                if (box.Width > 1e-6 || character == '\t')
                {
                    var spacing = character is '\t' or '\uFFFC' ? 0 : GetSpacing(start);
                    characters.Add((plain.GetCharacter(start), box.Left, box.Width, character == '\t', character is not (' ' or '\t' or '\uFFFC'), spacing));
                }
            }
            characters.Sort((first, second) => line.IsRightToLeft ? second.Left.CompareTo(first.Left) : first.Left.CompareTo(second.Left));

            var x = 0.0;
            var places = new List<(double Plain, double Left)>();
            var sides = new List<(TextRange Range, double Start, double End)>();
            for (var j = 0; j < characters.Count; j++)
            {
                var (range, left, width, isTab, hasInk, spacing) = characters[j];
                var isFirst = j == 0 || isTab || characters[j - 1].IsTab;
                var isLast = j == characters.Count - 1 || isTab || characters[j + 1].IsTab;
                x += isFirst ? 0 : (characters[j - 1].Spacing + spacing) / 2;
                width = isTab ? (Math.Floor((x + 1e-6) / Tab) + 1) * Tab - x : width;
                sides.Add((range, x - (isFirst ? 0 : spacing / 2), x + width + (isLast ? 0 : spacing / 2)));
                // The glyph of a space can stand at the other side of its place: before a tab, it has the direction of the line, but not when it is shaped
                if (hasInk)
                {
                    places.Add((left, line.IsRightToLeft ? -x - width : x));
                }
                x += width;
            }
            Assert.AreEqual(x, layout.Width, 1e-6, message);
            foreach (var (range, start, end) in sides)
            {
                // The carets before and after a character stand there
                var box = layout.GetSelection(range)[0];
                Assert.AreEqual(line.IsRightToLeft ? x - end : start, box.Left, 1e-6, $"{message}: left side of {range}");
                Assert.AreEqual(line.IsRightToLeft ? x - start : end, box.Right, 1e-6, $"{message}: right side of {range}");
            }

            var (plainGlyphs, glyphs) = (GetPlaces(plain), GetPlaces(layout));
            Assert.HasCount(plainGlyphs.Length, glyphs, message);
            foreach (var (left, expected) in places)
            {
                // The last one, because a glyph without a width can stand at the same place
                var index = Array.FindLastIndex(plainGlyphs, place => Math.Abs(place.X - left) < 1e-6);
                if (index >= 0)
                {
                    Assert.AreEqual(expected + (line.IsRightToLeft ? x : 0), glyphs[index].X, 1e-6, $"{message}: glyph {index}");
                    checkedGlyphs++;
                }
            }

            TextLayout BuildParts(bool isSpaced)
            {
                builder.Clear();
                foreach (var (part, spacing) in text)
                {
                    var style = s_latin with { LetterSpacing = isSpaced ? spacing : None };
                    _ = part == "box" ? builder.AppendInlineBox(new SizeF64(7, 5), 5, style) : builder.Append(part, style);
                }
                return builder.Build(options);
            }

            double GetSpacing(int index)
            {
                foreach (var (part, spacing) in text)
                {
                    index -= part == "box" ? 1 : part.Length;
                    if (index < 0)
                    {
                        return spacing;
                    }
                }
                throw new ArgumentOutOfRangeException(nameof(index));
            }
        }
        Assert.IsGreaterThan(5_000, checkedGlyphs);
    }

    [TestMethod]
    [DataRow(6.0)]
    [DataRow(-2.0)]
    public void Spacing_IsNotAtTheEndOfALine(double spacing)
    {
        var style = s_latin with { LetterSpacing = spacing, Decorations = TextDecorations.Underline };
        var word = Build("word", style);
        Assert.AreEqual(Build("word", s_latin).Width + 3 * spacing, word.Width, Tolerance);

        // Two words with the width of one stand below each other, also with the spaces after them.
        var options = new TextLayoutOptions { MaxWidth = word.Width };
        AssertTexts(["word  ", "word"], GetLines(Build("word  word", style, options)));

        // The carets and the line below the text end where the letters do.
        var layout = Build("word  ", style, new TextLayoutOptions { MaxWidth = 100, Alignment = TextAlignment.Right });
        Assert.AreEqual(100 - word.Width, layout.GetCaret(new TextPosition(0)).Left, Tolerance);
        Assert.AreEqual(100, layout.GetCaret(new TextPosition(4)).Left, Tolerance);
        Assert.AreEqual(100, layout.Decorations[0].Bounds.Right, Tolerance);
        Assert.AreEqual(100 - word.Width, layout.Decorations[0].Bounds.Left, Tolerance);
        Assert.AreEqual(new TextPosition(4), Build("word", style).HitTest(new PointF64(word.Width + 50, 5)).Position);

        // Between two letters, the caret is in the middle of the space.
        Assert.AreEqual(Build("word", s_latin).GetCaret(new TextPosition(1)).Left + spacing / 2, word.GetCaret(new TextPosition(1)).Left, Tolerance);

        // A hyphen and an ellipsis are one character more.
        foreach (var (text, added) in new[] { ("wo\u00ADrd", "\u2010"), ("woooooord", "...") })
        {
            var end = Build("wo", style).Width;
            var width = end + spacing + Build(added, s_latin).Width;
            layout = Build(text, style, new TextLayoutOptions { MaxWidth = width + 1e-6, Ellipsis = "...", MaxLines = added == "..." ? 1 : 2 });
            Assert.AreEqual(width, layout.Lines[0].Width, Tolerance, added);
            Assert.AreEqual(end + spacing, layout.Runs[1].Glyphs!.Positions[0].X, Tolerance, added);
        }
    }

    [TestMethod]
    public void Spacing_UsesOnlyTheFirstStyleOfACharacter()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        var style = new TextStyle(new Font(ShapingCase.GetFace(TestFonts.Devanagari), 16)) { LetterSpacing = 3 };
        const string syllable = "\u0915\u094D\u0915";
        var whole = Build(syllable + "\u0915", style);
        Assert.AreEqual(new TextRange(0, 3), whole.GetCharacter(0));
        var split = builder.Append(syllable.AsSpan(0, 2), style).Append(syllable.AsSpan(2), style with { LetterSpacing = 30 }).Append("\u0915", style).Build();
        Assert.AreEqual(whole.Width, split.Width, Tolerance);
    }

    [TestMethod]
    public void Colors_DoNotCutTheText()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        var red = s_latin with { Color = Colors.Red };
        var layout = builder.Append("A", s_latin).Append("V", red).Append("e", s_latin).Append("\u0301", red).Build();
        CollectionAssert.AreEqual(GetGlyphs(Build("AVe\u0301", s_latin)), GetGlyphs(layout));
        Assert.AreEqual(Build("AVe\u0301", s_latin).Width, layout.Width, Tolerance, "The kerning stays.");
        AssertTexts(["A", "V", "e\u0301"], GetRuns(layout));
        Assert.AreEqual(Colors.Red, layout.Runs[1].Style.Color);
        Assert.AreEqual(Colors.Black, layout.Runs[2].Style.Color, "An accent has the color of its letter.");
    }

    [TestMethod]
    public void Runs_WithTheSameFont_ShareTheirGlyphs()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        var red = s_latin with { Color = Colors.Red };
        var layout = builder.Append("one ", s_latin).Append("two\tthree\n", red).Append("four \u65E5 five", s_latin).Build();
        AssertTexts(["one ", "two", "\t", "three", "four ", "\u65E5", " five"], GetRuns(layout));
        var runs = layout.RunArray;
        Assert.IsNull(runs[2].Glyphs);
        Assert.AreSame(runs[0].Glyphs!.Source, runs[6].Glyphs!.Source);
        Assert.AreNotSame(runs[0].Glyphs!.Source, runs[5].Glyphs!.Source);
        foreach (var other in new[] { runs[1], runs[3], runs[4] })
        {
            var distance = Unsafe.ByteOffset(in runs[0].Glyphs!.Glyphs[0], in other.Glyphs!.Glyphs[0]) / sizeof(uint);
            Assert.AreEqual(runs[1].Equals(other) ? 4 : runs[3].Equals(other) ? 7 : 12, distance);
        }

        // The glyphs stand where the text is.
        Assert.AreEqual(new PointF64(0, layout.Lines[0].Baseline), runs[0].Glyphs!.Positions[0]);
        Assert.AreEqual(new PointF64(0, layout.Lines[1].Baseline), runs[4].Glyphs!.Positions[0]);
        Assert.AreEqual(layout.GetCaret(new TextPosition(9)).Left, runs[3].Glyphs!.Positions[1].X, Tolerance);
        Assert.AreEqual(1, layout.Lines[0].RunCount - 3);
        Assert.AreEqual(4, layout.Lines[1].FirstRun);
    }

    [TestMethod]
    public void Decorations_GoOnOverOtherFonts()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        var underlined = s_latin with { Decorations = TextDecorations.Underline, Color = Colors.Blue };
        var layout = builder.Append("a ", s_latin).Append($"b \u65E5\u672C {Shalom}  ", underlined).Build();
        Assert.AreEqual(1, layout.Decorations.Length);
        var line = layout.Decorations[0];
        var metrics = s_latin.Font.Metrics;
        Assert.AreEqual(layout.GetCaret(new TextPosition(2)).Left, line.Bounds.Left, Tolerance);
        Assert.AreEqual(layout.Width, line.Bounds.Right, Tolerance, "Not below the spaces at the end");
        Assert.AreEqual(layout.Lines[0].Baseline + metrics.UnderlinePosition, line.Bounds.Top, Tolerance);
        Assert.AreEqual(metrics.UnderlineThickness, line.Bounds.Height, Tolerance);
        Assert.AreEqual(Colors.Blue, line.Color);

        var both = Build("ab", s_latin with { Decorations = TextDecorations.Underline | TextDecorations.Strikethrough });
        Assert.AreEqual(2, both.Decorations.Length);
        Assert.IsLessThan(both.Lines[0].Baseline, both.Decorations[1].Bounds.Top);
    }

    [TestMethod]
    public void Fallback_ChoosesAFontForWhatIsMissing()
    {
        var layout = Build("a\u65E5\u672Cb \U0001F468\u200D\U0001F469\u200D\U0001F467 1\uFE0F\u20E3 1", s_latin);
        AssertTexts(
            ["Noto Sans", "Noto Sans JP", "Noto Sans", "Noto Color Emoji", "Noto Sans", "Noto Color Emoji", "Noto Sans"],
            [.. layout.RunArray.Select(run => run.Font.Face.FamilyName)]);
        Assert.AreEqual("\u65E5\u672C", GetRuns(layout)[1]);

        // One letter that is missing takes its word with it, because the letters join. The other word keeps the font.
        var persian = FontFace.Load(FontBuilder.WithTable(
            File.ReadAllBytes(TestFonts.GetPath(TestFonts.Arabic)), "cmap", FontBuilder.CreateCharacters((' ', 1), (0x628, GetGlyph(0x628)), (0x633, GetGlyph(0x633)))));
        layout = Build("\u0628\u0633 \u0628\u0645\u0628 \u0633", new TextStyle(new Font(persian, 16)));
        AssertTexts([" \u0633", "\u0628\u0645\u0628", "\u0628\u0633 "], GetRuns(layout));
        Assert.AreSame(persian, layout.Runs[0].Font.Face);
        Assert.AreNotSame(persian, layout.Runs[1].Font.Face);

        // The size and the look of the line stay the same with a height for the lines.
        var options = new TextLayoutOptions { LineHeight = 20 };
        Assert.AreEqual(20, Build("a\u65E5", s_latin, options).Height, Tolerance);
        Assert.AreEqual(Build("a", s_latin, options).Lines[0].Baseline, Build("a\u65E5", s_latin, options).Lines[0].Baseline, Tolerance);
        Assert.IsGreaterThan(Build("a", s_latin).Height, Build("a\u0628", s_latin).Height);

        static int GetGlyph(int character)
        {
            using var builder = new TextLayoutBuilder(FontCollection.Empty);
            return (int)builder.Append(char.ConvertFromUtf32(character), s_arabic).Build().Runs[0].Glyphs!.Glyphs[0];
        }
    }

    [TestMethod]
    public void Fallback_ChecksEachEmojiSequence()
    {
        const string family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";
        var parts = FontFace.Load(FontBuilder.WithoutTables(File.ReadAllBytes(TestFonts.GetPath(TestFonts.EmojiLayers)), "GSUB"));
        var whole = ShapingCase.GetFace(TestFonts.EmojiBitmaps);
        using var builder = new TextLayoutBuilder(FontCollection.FromFaces(parts, whole));
        var layout = builder.Append("\U0001F468" + family, s_latin).Build();
        Assert.AreSame(parts, layout.Runs[0].Font.Face);
        Assert.AreSame(whole, layout.Runs[^1].Font.Face);
        Assert.AreEqual(2, GetGlyphs(layout).Length);

        layout = builder.Clear().Append(family, new TextStyle(new Font(parts, 16))).Build();
        Assert.AreSame(whole, layout.Runs[0].Font.Face);
    }

    [TestMethod]
    public void Fallback_DoesNotExtendIntoPrivateUse()
    {
        var icons = FontFace.Load(FontBuilder.WithTable(File.ReadAllBytes(TestFonts.GetPath(TestFonts.Thai)), "cmap",
            FontBuilder.CreateCharacters((0xE000, 5), (0xE001, 6), ('a', 7))));
        using var builder = new TextLayoutBuilder(FontCollection.FromFaces(icons));
        var layout = builder.Append("a\uE000", s_arabic).Build();
        Assert.AreSame(icons, layout.Runs[0].Font.Face);
        Assert.AreSame(s_arabic.Font.Face, layout.Runs[^1].Font.Face);
        Assert.AreEqual(0U, GetGlyphs(layout)[^1]);
    }

    [TestMethod]
    public void Fallback_ShowsWhatNoFontHas()
    {
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        var layout = builder.Append("a\u65E5b", s_latin).Build();
        Assert.AreEqual(1, GetGlyphs(layout).Count(id => id == 0));
        AssertTexts(["a\u65E5b"], GetRuns(layout));
    }

    [TestMethod]
    public void Fallback_TakesTheLanguageOfTheParagraph()
    {
        var han = File.ReadAllBytes(TestFonts.GetPath(TestFonts.Japanese));
        var fonts = FontCollection.FromFaces(
            FontFace.Load(FontBuilder.WithStyle(han, "Noto Sans SC")), FontFace.Load(FontBuilder.WithStyle(han, "Noto Sans JP")), FontFace.Load(FontBuilder.WithStyle(han, "Noto Sans TC")));
        using var builder = new TextLayoutBuilder(fonts);
        Assert.AreEqual("Noto Sans SC", GetFamily("\u6587", s_latin));
        Assert.AreEqual("Noto Sans JP", GetFamily("\u6587\u304B", s_latin));
        Assert.AreEqual("Noto Sans SC", GetFamily("\u6587\n\u304B", s_latin), "Another paragraph");
        Assert.AreEqual("Noto Sans TC", GetFamily("\u6587\u304B", s_latin with { Language = "zh-Hant" }));

        string GetFamily(string text, TextStyle style) => builder.Clear().Append(text, style).Build().Runs[0].Font.Face.FamilyName;
    }

    [TestMethod]
    public void Boxes_StandInTheLine()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        var layout = builder.Append("a", s_latin).AppendInlineBox(new SizeF64(30, 50), 40, s_latin).Append("b", s_latin).Build();
        var a = Build("a", s_latin).Width;
        Assert.AreEqual("a\uFFFCb", layout.Text);
        Assert.AreEqual(1, layout.InlineBoxes.Length);
        Assert.AreEqual(1, layout.InlineBoxes[0].Index);
        Assert.AreEqual(new RectF64(a, 0, a + 30, 50), layout.InlineBoxes[0].Bounds);
        Assert.AreEqual(40, layout.Lines[0].Baseline, Tolerance);
        Assert.AreEqual(50, layout.Height, Tolerance);
        Assert.AreEqual(new TextRange(1, 2), layout.HitTest(new PointF64(a + 1, 1)).Character);

        // The line can end on both sides of a box, and hidden boxes are not in the list.
        var options = new TextLayoutOptions { MaxWidth = 30 };
        AssertTexts(["a", "\uFFFC", "b"], GetLines(builder.Build(options)));
        Assert.AreEqual(0, builder.Build(options with { MaxLines = 1 }).InlineBoxes.Length);

        // The same character without a box is a text.
        Assert.AreEqual(0, Build("\uFFFC", s_latin).InlineBoxes.Length);
    }

    [TestMethod]
    public void LineHeight_IsTheDistanceBetweenBaselines()
    {
        var large = s_latin with { Font = s_latin.Font.WithSize(40) };
        using var builder = new TextLayoutBuilder(s_fonts);
        builder.Append("a\nb\n", s_latin).Append("c", large);
        var lines = builder.Build(new TextLayoutOptions { LineHeight = 30 }).Lines;
        Assert.AreEqual(30, lines[1].Baseline - lines[0].Baseline, Tolerance);
        Assert.AreEqual(60, lines[2].Top, Tolerance);
        Assert.AreEqual(30, lines[2].Height, Tolerance);

        lines = builder.Build().Lines;
        Assert.AreEqual(s_latin.Font.Metrics.LineHeight, lines[1].Baseline - lines[0].Baseline, Tolerance);
        Assert.AreEqual(large.Font.Metrics.LineHeight, lines[2].Height, Tolerance);
    }

    [TestMethod]
    public void LineHeight_IsNotLostAgainstMuchLargerFontMetrics()
    {
        var layout = Build("a\nb", s_latin, new TextLayoutOptions { LineHeight = 1e-18 });
        Assert.AreEqual(1e-18, layout.Lines[0].Height);
        Assert.AreEqual(2e-18, layout.Height);
    }

    [TestMethod]
    public void Direction_CanBeChosen()
    {
        Assert.IsFalse(Build("abc", s_latin).Lines[0].IsRightToLeft);
        Assert.IsTrue(Build(Shalom, s_latin).Lines[0].IsRightToLeft);
        Assert.IsFalse(Build("123", s_latin).Lines[0].IsRightToLeft);
        Assert.IsFalse(Build(Shalom, s_latin, new TextLayoutOptions { Direction = TextDirection.LeftToRight }).Lines[0].IsRightToLeft);
        Assert.IsTrue(Build("", s_latin, new TextLayoutOptions { Direction = TextDirection.RightToLeft }).Lines[0].IsRightToLeft);

        // An empty line at the end goes on like the line before.
        Assert.IsTrue(Build($"{Shalom}\n", s_latin).Lines[1].IsRightToLeft);
    }

    [TestMethod]
    public void Builder_KeepsTheTextUntilItIsCleared()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.Measure());
        builder.Append("office ", s_latin).Append("office", s_latin);
        Assert.AreEqual(13, builder.Length);
        Assert.AreEqual(1, builder.Build().Lines.Length);
        Assert.AreEqual(2, builder.Build(new TextLayoutOptions { MaxWidth = 60 }).Lines.Length);
        Assert.AreEqual("office office!", builder.Append("!", s_latin).Build().Text);
        Assert.AreEqual(0, builder.Clear().Length);
        Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());
        Assert.AreEqual("a", builder.Append("a", s_latin).Build().Text);

        var layout = builder.Build();
        builder.Dispose();
        builder.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => builder.Build());
        Assert.ThrowsExactly<ObjectDisposedException>(() => builder.Measure());
        Assert.AreEqual(new TextRange(0, 1), layout.GetWord(0), "The layout does not need the builder.");
    }

    [TestMethod]
    public void Measure_GivesTheSizeWithoutALayout()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        builder.Append("office office", s_latin);
        var line = builder.Measure();
        Assert.AreEqual(new SizeF64(Build("office office", s_latin).Width, Build("office office", s_latin).Height), line);
        Assert.AreEqual(new SizeF64(Build("office", s_latin).Width, 2 * line.Height), builder.Measure(new TextLayoutOptions { MaxWidth = 60 }));
        Assert.AreEqual(line, builder.Measure(), "The text stays.");
        Assert.AreEqual(new SizeF64(0, line.Height), builder.Clear().Append("", s_latin).Measure());
    }

    [TestMethod]
    public void Draw_GivesAllGlyphs_AndThenTheLines()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        var layout = builder.Append("One\ttwo ", s_latin with { Color = Colors.Red, Decorations = TextDecorations.Underline })
            .AppendInlineBox(new SizeF64(10, 10), 0, s_latin).Append(Shalom, s_latin with { Color = Colors.Blue, Decorations = TextDecorations.Strikethrough })
            .Build(new() { MaxWidth = 60 });
        Assert.IsGreaterThan(1, layout.Lines.Length);
        Assert.AreEqual(1, layout.InlineBoxes.Length);
        var transform = Matrix3x2F64.CreateScale(2) * Matrix3x2F64.CreateRotation(1);
        var expected = layout.RunArray.Where(run => run.Glyphs is not null).Select(run => (object)(run.Glyphs, run.Style.Color, transform))
            .Concat(layout.DecorationArray.Select(line => (object)(line.Bounds, line.Color, transform))).ToArray();
        Assert.IsNotEmpty(layout.DecorationArray);

        var target = new TextTarget();
        layout.Draw(target, transform);
        CollectionAssert.AreEqual(expected, target.Calls);

        var moved = new TextTarget();
        layout.Draw(moved, new PointF64(3, 4));
        Assert.HasCount(expected.Length, moved.Calls);
        Assert.AreEqual((layout.DecorationArray[^1].Bounds, layout.DecorationArray[^1].Color, Matrix3x2F64.CreateTranslation(3, 4)), moved.Calls[^1]);

        // A text without anything to see
        var empty = new TextTarget();
        Build("", s_latin).Draw(empty, transform);
        Assert.IsEmpty(empty.Calls);
    }

    [TestMethod]
    public void Draw_WithAColor_IgnoresThoseOfTheStyles()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        var layout = builder.Append("One\t", s_latin with { Color = Colors.Red, Decorations = TextDecorations.Underline })
            .Append(Shalom, s_latin with { Color = Colors.Blue, Decorations = TextDecorations.Strikethrough }).Build();
        Assert.HasCount(2, layout.DecorationArray);

        var target = new TextTarget();
        layout.Draw(target, Matrix3x2F64.CreateScale(2), Colors.Teal);
        CollectionAssert.AreEqual(GetCalls(Matrix3x2F64.CreateScale(2)), target.Calls);

        target.Calls.Clear();
        layout.Draw(target, new PointF64(3, 4), Colors.Teal);
        CollectionAssert.AreEqual(GetCalls(Matrix3x2F64.CreateTranslation(3, 4)), target.Calls);

        object[] GetCalls(Matrix3x2F64 transform) =>
        [
            .. layout.RunArray.Where(run => run.Glyphs is not null).Select(run => (object)(run.Glyphs, Colors.Teal, transform)),
            .. layout.DecorationArray.Select(line => (object)(line.Bounds, Colors.Teal, transform)),
        ];
    }

    [TestMethod]
    public void Create_IsTheLayoutOfABuilder()
    {
        const string Text = "Some words\nin two lines";
        var options = new TextLayoutOptions { MaxWidth = 60, Alignment = TextAlignment.Center };
        using var builder = new TextLayoutBuilder();
        builder.Append(Text, s_latin);
        AreEqual(builder.Build(), TextLayout.Create(Text, s_latin));
        AreEqual(builder.Build(options), TextLayout.Create(Text, s_latin, options));
        AreEqual(builder.Clear().Append("", s_latin).Build(), TextLayout.Create("", s_latin));
        Assert.ThrowsExactly<ArgumentNullException>(() => TextLayout.Create(Text, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => TextLayout.Create(Text, s_latin, null!));

        static void AreEqual(TextLayout expected, TextLayout actual)
        {
            Assert.AreEqual((expected.Text, expected.Width, expected.Height), (actual.Text, actual.Width, actual.Height));
            CollectionAssert.AreEqual(expected.LineArray, actual.LineArray);
            CollectionAssert.AreEqual(expected.RunArray.Select(GetPlace).ToArray(), actual.RunArray.Select(GetPlace).ToArray());
        }

        static object GetPlace(TextRun run) => (run.Range, run.Left, run.Width, run.Style, run.Glyphs?.Bounds);
    }

    [TestMethod]
    public void ASegmenter_SaysWhereLinesEnd()
    {
        const string First = "กขคง", Second = "จฉชซฌญฎฏ", Text = First + Second;
        var thai = new TextStyle(new Font(ShapingCase.GetFace(TestFonts.Thai), 16)) { Language = "th" };
        using var builder = new TextLayoutBuilder(s_fonts);
        builder.Append(First, thai).Append(Second, thai with { Color = Colors.Red });
        var segmenter = new ThreeLetters();
        var options = new TextLayoutOptions { MaxWidth = builder.Measure(TextLayoutOptions.Default).Width * 0.45, Wrapping = TextWrapping.WrapWholeWords };
        Assert.AreEqual("5 9 12", GetEnds(options));
        Assert.AreEqual("3 6 9 12", GetEnds(options with { Segmenter = segmenter }));
        Assert.AreEqual("5 9 12", GetEnds(options)); // The same text again without words
        Assert.AreEqual($"{Text} th", string.Join(", ", segmenter.Texts)); // A word goes on where the color changes.

        // Another language is another text
        segmenter.Texts.Clear();
        builder.Clear().Append("a " + First, thai).Append(Second + " b", thai with { Language = "nod" });
        builder.Build(options with { Segmenter = segmenter });
        Assert.AreEqual($"{Text[..4]} th, {Text[4..]} nod", string.Join(", ", segmenter.Texts));

        string GetEnds(TextLayoutOptions options)
        {
            var layout = builder.Build(options);
            Assert.AreEqual(new SizeF64(layout.Width, layout.Height), builder.Measure(options));
            return string.Join(' ', layout.Lines.ToArray().Select(line => line.Range.End));
        }
    }

    /// <summary>Three letters are a word.</summary>
    private sealed class ThreeLetters : IWordSegmenter
    {
        public List<string> Texts { get; } = [];

        public bool TryFindWords(ReadOnlySpan<char> text, UnicodeScript script, string? language, Span<bool> isWordStart)
        {
            Texts.Add($"{text} {language}");
            isWordStart[..text.Length].Clear();
            for (var i = 0; i < text.Length; i += 3)
            {
                isWordStart[i] = true;
            }
            return true;
        }
    }

    [TestMethod]
    public void Draw_AllocatesNothing()
    {
        var layout = Build("Some words with a line below them", s_latin with { Decorations = TextDecorations.Underline }, new() { MaxWidth = 80 });
        var recorder = new PictureRecorder();
        Draw(3);
        Assert.IsFalse(recorder.IsEmpty);

        var before = GC.GetAllocatedBytesForCurrentThread();
        Draw(100);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Draw(int count)
        {
            for (var i = 0; i < count; i++)
            {
                recorder.Clear();
                layout.Draw(recorder, new PointF64(i, 5));
                layout.Draw(recorder, new PointF64(i, 5), Colors.Red);
            }
        }
    }

    private sealed class TextTarget : ITextTarget
    {
        public List<object> Calls { get; } = [];

        public void DrawGlyphs(GlyphRun glyphs, Color color, in Matrix3x2F64 transform) => Calls.Add((glyphs, color, transform));

        public void FillRect(RectF64 rect, Color color, in Matrix3x2F64 transform) => Calls.Add((rect, color, transform));
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        Assert.ThrowsExactly<ArgumentNullException>(() => new TextLayoutBuilder(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.Append("a", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.AppendInlineBox(default, 0, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.Build(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.Measure(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new TextStyle(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.AppendInlineBox(new SizeF64(-1, 0), 0, s_latin));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.AppendInlineBox(new SizeF64(0, double.NaN), 0, s_latin));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => builder.AppendInlineBox(default, double.PositiveInfinity, s_latin));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => s_latin with { LetterSpacing = double.NaN });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => s_latin with { WordSpacing = double.PositiveInfinity });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutOptions { MaxWidth = -1 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutOptions { MaxWidth = double.NaN });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutOptions { LineHeight = double.PositiveInfinity });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutOptions { TabWidth = -1 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutOptions { MaxLines = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutOptions { Alignment = (TextAlignment)6 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutOptions { Wrapping = (TextWrapping)(-1) });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextLayoutOptions { Direction = (TextDirection)3 });

        var layout = Build("abc", s_latin);
        Assert.ThrowsExactly<ArgumentNullException>(() => layout.Draw(null!, default(PointF64)));
        Assert.ThrowsExactly<ArgumentNullException>(() => layout.Draw(null!, Matrix3x2F64.Identity));
        Assert.ThrowsExactly<ArgumentNullException>(() => layout.Draw(null!, default(PointF64), Colors.Red));
        Assert.ThrowsExactly<ArgumentNullException>(() => layout.Draw(null!, Matrix3x2F64.Identity, Colors.Red));
        foreach (var width in new[] { -1, double.NaN, double.PositiveInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetCaret(default, width));
        }
        foreach (var index in new[] { -1, 4 })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetCaret(new TextPosition(index)));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetLineIndex(new TextPosition(index)));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetPositionLeftOf(new TextPosition(index)));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetPositionRightOf(new TextPosition(index)));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetSelection(new TextRange(index, 0)));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetSelection(new TextRange(0, index)));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetSelection(new TextRange(0, index), new RectF64[1]));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetCaret(new TextPosition(index), 1));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetCharacter(index));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetWord(index));
        }
    }

    private static TextStyle WithLigatureCarets(int first, int second)
    {
        // GDEF with two caret positions for ffi (glyph 256).
        var carets = Convert.FromHexString($"0001000000000000000C000000060001000C00010001010000020006000A0001{first:X4}0001{second:X4}");
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        return new TextStyle(new Font(FontFace.Load(FontBuilder.WithTable(data, "GDEF", carets)), 1000));
    }

    [TestMethod]
    public void LinesAndRuns_HaveValueEquality()
    {
        var layout = Build("hello\nworld", s_latin);
        var line0 = layout.Lines[0];
        var line1 = layout.Lines[1];
        Assert.IsTrue(line0 == layout.Lines[0]);
        Assert.IsFalse(line0 != layout.Lines[0]);
        Assert.AreEqual(line0.GetHashCode(), layout.Lines[0].GetHashCode());
        Assert.IsTrue(line0 != line1);
        Assert.IsTrue(line0 != default);

        var run0 = layout.Runs[0];
        var run1 = layout.Runs[1];
        Assert.IsTrue(run0 == layout.Runs[0]);
        Assert.IsFalse(run0 != layout.Runs[0]);
        Assert.AreEqual(run0.GetHashCode(), layout.Runs[0].GetHashCode());
        Assert.IsTrue(run0 != run1);
        Assert.IsTrue(run0 != default);

        var withSpaces = Build("ab  \r\ncd", s_latin);
        Assert.AreEqual(2, withSpaces.Lines[0].ContentEnd);
        Assert.AreEqual(4, withSpaces.Lines[0].ShownEnd);
        Assert.AreEqual(6, withSpaces.Lines[0].Range.End);
    }

    private static void AssertTexts(string[] expected, string[] actual) =>
        Assert.AreEqual(LayoutFormatter.Escape(string.Join('|', expected)), LayoutFormatter.Escape(string.Join('|', actual)));

    private static TextLayout Build(string text, TextStyle style, TextLayoutOptions? options = null)
    {
        using var builder = new TextLayoutBuilder(s_fonts);
        return builder.Append(text, style).Build(options ?? TextLayoutOptions.Default);
    }

    /// <summary>Goes on until nothing comes any more. A place beside the character before it has a &lt;.</summary>
    private static string GetSteps(TextLayout layout, TextPosition position, bool toRight)
    {
        var steps = new List<string>();
        while (steps.Count < 100)
        {
            var next = toRight ? layout.GetPositionRightOf(position) : layout.GetPositionLeftOf(position);
            if (next == position)
            {
                break;
            }
            steps.Add(next.Index.ToString(CultureInfo.InvariantCulture) + (next.IsAfterPrevious ? "<" : ""));
            position = next;
        }
        return string.Join(' ', steps);
    }

    private static string[] GetLines(TextLayout layout) => [.. layout.Lines.ToArray().Select(line => layout.Text[line.Range.Start..line.Range.End])];

    private static uint[] GetGlyphs(TextLayout layout) => [.. layout.RunArray.SelectMany(run => run.Glyphs?.Glyphs.ToArray() ?? [])];

    private static PointF64[] GetPlaces(TextLayout layout) => [.. layout.RunArray.SelectMany(run => run.Glyphs?.Positions.ToArray() ?? [])];

    private static string[] GetRuns(TextLayout layout) => [.. layout.RunArray.Select(run => layout.Text[run.Range.Start..run.Range.End])];
}
