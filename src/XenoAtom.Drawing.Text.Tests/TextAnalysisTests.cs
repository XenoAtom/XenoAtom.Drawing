using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Tests.Unicode;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests;

[TestClass]
public sealed class TextAnalysisTests
{
    private const string Mixed = "The quick (שועל \u2067abc 12\u2069 חום) fox — かな漢字、e\u0301 \U0001F600\u200D\U0001F600 ที่นี่.\nسلام 12\u2029abc";

    [TestMethod]
    [DataRow("abc אבג", TextDirection.LeftToRight)]
    [DataRow("12 אבג abc", TextDirection.RightToLeft)]
    [DataRow("\u2067אבג\u2069 abc", TextDirection.LeftToRight)] // Not in an isolate
    [DataRow("12, \u2067אבג\u2069", TextDirection.Automatic)]
    [DataRow("12\nאבג", TextDirection.Automatic)] // Another paragraph
    [DataRow("", TextDirection.Automatic)]
    public void GetDirection_IsTheOneOfTheFirstLetter(string text, TextDirection expected) => Assert.AreEqual(expected, TextAnalysis.GetDirection(text));

    [TestMethod]
    [DataRow("abc אבג 12\nאבג abc", TextDirection.Automatic, "0000 1112 22|1111 1222")]
    [DataRow("abc אבג", TextDirection.RightToLeft, "2221111")]
    [DataRow("אבג", TextDirection.LeftToRight, "111")]
    [DataRow("", TextDirection.Automatic, "")]
    public void GetLevels_TakesEachParagraphOnItsOwn(string text, TextDirection direction, string expected)
    {
        var levels = new byte[text.Length];
        TextAnalysis.GetLevels(text, direction, levels);
        var parts = text.Split('\n');
        if (parts.Length == 1)
        {
            Assert.AreEqual(expected, string.Concat(levels));
            return;
        }

        // Each paragraph alone, with its line break.
        var start = 0;
        foreach (var part in parts)
        {
            var paragraph = start + part.Length < text.Length ? part + "\n" : part;
            var alone = new byte[paragraph.Length];
            TextAnalysis.GetLevels(paragraph, direction, alone);
            CollectionAssert.AreEqual(alone, levels[start..(start + paragraph.Length)]);
            start += paragraph.Length;
        }
        Assert.AreEqual(0, levels[0]);
        Assert.AreEqual(1, levels[^12]);
    }

    [TestMethod]
    public void SpacesAtTheEndOfALine_HaveTheDirectionOfTheParagraph()
    {
        // The line ends after the space. Without the rule, the space stands on the left side of the word.
        const string Line = "a שלום ";
        var levels = new byte[Line.Length + 4];
        TextAnalysis.GetLevels(Line + "שלום", TextDirection.LeftToRight, levels);
        levels = levels[..Line.Length];
        Assert.AreEqual("0011111", string.Concat(levels));
        var order = new int[Line.Length];
        TextAnalysis.GetVisualOrder(levels, order);
        Assert.AreEqual("0 1 6 5 4 3 2", string.Join(' ', order));

        TextAnalysis.ApplyLineRules(Line, TextDirection.LeftToRight, levels);
        Assert.AreEqual("0011110", string.Concat(levels));
        TextAnalysis.GetVisualOrder(levels, order);
        Assert.AreEqual("0 1 5 4 3 2 6", string.Join(' ', order));
        Assert.AreEqual(TextDirection.RightToLeft, TextAnalysis.GetDirection(levels[3]));
        Assert.AreEqual(TextDirection.LeftToRight, TextAnalysis.GetDirection(levels[6]));
    }

    [TestMethod]
    public void GetScripts_GivesTheScriptOfTheRun()
    {
        // The brackets are both Latin, and the digits have the script of the text before them.
        const string Text = "gamma (γ) is 3\nслово 3";
        var scripts = new UnicodeScript[Text.Length];
        TextAnalysis.GetScripts(Text, scripts);
        var greek = Text.IndexOf('γ');
        var second = Text.IndexOf('\n') + 1;
        for (var i = 0; i < Text.Length; i++)
        {
            Assert.AreEqual(i == greek ? UnicodeScript.Greek : i < second ? UnicodeScript.Latin : UnicodeScript.Cyrillic, scripts[i], $"{i}");
        }
    }

    [TestMethod]
    public void GetBoundaries_FindsWhatIsAskedFor()
    {
        const string Text = "Hi you. Go!\nOk";
        Assert.AreEqual("", Find(Text, TextBoundaries.None, TextBoundaries.Word));
        Assert.AreEqual("0 1 2 3 4 5 6 7 8 9 10 11 12 13 14", Find(Text, TextBoundaries.None, TextBoundaries.Character));
        Assert.AreEqual("0 2 3 6 7 8 10 11 12 14", Find(Text, TextBoundaries.Word, TextBoundaries.Word));
        Assert.AreEqual("0 8 12 14", Find(Text, TextBoundaries.Sentence, TextBoundaries.Sentence));
        Assert.AreEqual("3 8 12 14", Find(Text, TextBoundaries.Line, TextBoundaries.Line));
        Assert.AreEqual("12 14", Find(Text, TextBoundaries.Line, TextBoundaries.MandatoryLine));
        Assert.AreEqual("3 8 12 14", Find(Text, TextBoundaries.MandatoryLine, TextBoundaries.Line), "Both kinds are found together.");
        Assert.AreEqual("", Find(Text, TextBoundaries.Line, TextBoundaries.Sentence | TextBoundaries.Word));

        // UAX #14 lets a line end between a space and a mark on it, but a reader takes both for one character.
        Assert.AreEqual("4", Find("a \u0301b", TextBoundaries.Line, TextBoundaries.Line));
    }

    [TestMethod]
    // Small kana: no browser keeps them with "normal", although the text of CSS says so.
    [DataRow("アィ", null, "2", "1 2", "1 2", "2")]
    [DataRow("カー", null, "2", "1 2", "1 2", "2")]
    // Marks that repeat a character
    [DataRow("文々", null, "2", "1 2", "2", "2")]
    // Hyphens
    [DataRow("文〜字", "ja", "2 3", "1 2 3", "1 2 3", "2 3")]
    [DataRow("文〜字", "zh-Hant", "2 3", "1 2 3", "1 2 3", "2 3")]
    [DataRow("文〜字", "en", "2 3", "2 3", "2 3", "2 3")]
    [DataRow("文\u2010字", null, "2 3", "1 2 3", "2 3", "2 3")]
    [DataRow("a\u2010b", null, "2 3", "2 3", "2 3", "2 3")]
    // An ellipsis
    [DataRow("文…", null, "2", "1 2", "2", "2")]
    [DataRow("……", null, "2", "1 2", "2", "2")]
    [DataRow("a…", null, "2", "2", "2", "2")]
    // Punctuation in the middle of a cell
    [DataRow("文・文", "ja", "2 3", "1 2 3", "2 3", "2 3")]
    [DataRow("文！文", "zh", "2 3", "1 2 3", "2 3", "2 3")]
    [DataRow("文！文", "ko", "2 3", "2 3", "2 3", "2 3")]
    // What stands before or after a number
    [DataRow("10％", "ja", "3", "2 3", "3", "3")]
    [DataRow("文％", "ja", "2", "1 2", "2", "2")]
    [DataRow("￥10", "zh", "3", "1 3", "3", "3")]
    [DataRow("10％", null, "3", "3", "3", "3")]
    // What browsers have beside the rules of Unicode
    [DataRow("!important", null, "1 10", "10", "10", "10")]
    [DataRow("23/Jan", null, "3 6", "6", "6", "6")]
    [DataRow("a|b", null, "2 3", "3", "3", "3")]
    [DataRow("ABCD-1234", null, "9", "5 9", "5 9", "5 9")]
    [DataRow("x -1", null, "2 4", "2 4", "2 4", "2 4")]
    [DataRow("、a", "ja", "1 2", "1 2", "1 2", "1 2")]
    [DataRow("A％", "ja", "2", "1 2", "2", "2")]
    [DataRow("א％", "ja", "2", "1 2", "2", "2")]
    [DataRow("ก％", "ja", "2", "1 2", "2", "2")]
    [DataRow("A％", "en", "2", "2", "2", "2")]
    [DataRow("A\u2060％", "ja", "3", "3", "3", "3")]
    [DataRow("￥ก", "ja", "2", "1 2", "2", "2")]
    public void Strictness_IsTheOneOfCss(string text, string? language, string byDefault, string loose, string normal, string strict)
    {
        string[] expected = [byDefault, loose, normal, strict];
        for (var strictness = LineBreakStrictness.Default; strictness <= LineBreakStrictness.Strict; strictness++)
        {
            Assert.AreEqual(expected[(int)strictness], FindLines(text, new() { Strictness = strictness, Language = language }), $"{strictness}");
        }
        Assert.AreEqual(byDefault, Find(text, TextBoundaries.Line, TextBoundaries.Line));
    }

    [TestMethod]
    [DataRow("a b.", "1 2 3 4")]
    [DataRow("a\u00A0b", "1 2 3")]
    [DataRow("a\nb", "2 3")]
    [DataRow("a\r\n", "3")]
    [DataRow("e\u0301\u200Db", "3 4")]
    [DataRow("\U0001F468\u200D\U0001F469x", "5 6")]
    [DataRow("(文)", "1 2 3")]
    public void Anywhere_BreaksBetweenAllCharacters(string text, string expected) =>
        Assert.AreEqual(expected, FindLines(text, new() { Strictness = LineBreakStrictness.Anywhere }));

    [TestMethod]
    [DataRow("abc", "1 2 3")]
    [DataRow("abc.", "1 2 4")]
    [DataRow("a-b", "2 3")]
    [DataRow("(ab)", "2 4")]
    [DataRow("12.5", "1 3 4")]
    [DataRow("e\u0301a", "2 3")]
    [DataRow("سلام", "1 2 3 4")]
    [DataRow("ที่นี่", "3 6")]
    [DataRow("a b", "2 3")]
    [DataRow("日本", "1 2")]
    public void BreakAll_TakesLettersForIdeographs(string text, string expected) =>
        Assert.AreEqual(expected, FindLines(text, new() { WordBreak = WordBreakMode.BreakAll }));

    [TestMethod]
    public void BreakAll_GoesBeforeTheStrictnessOfLetters()
    {
        // CSS Text takes all letters for ideographs then, and small kana and the mark that repeats a character are letters. The first text is the one of
        // word-break-break-all-031 of web-platform-tests, which has no case with another strictness.
        Assert.AreEqual("1 3 4 5", FindLines("フォ フォ", new() { Strictness = LineBreakStrictness.Normal, WordBreak = WordBreakMode.BreakAll, Language = "ja" }));
        Assert.AreEqual("2", FindLines("アィ", new() { Strictness = LineBreakStrictness.Strict }));
        Assert.AreEqual("1 2", FindLines("アィ", new() { Strictness = LineBreakStrictness.Strict, WordBreak = WordBreakMode.BreakAll }));
        Assert.AreEqual("1 2", FindLines("文々", new() { Strictness = LineBreakStrictness.Normal, WordBreak = WordBreakMode.BreakAll }));
        Assert.AreEqual("2", FindLines("文、", new() { Strictness = LineBreakStrictness.Strict, WordBreak = WordBreakMode.BreakAll }));

        // line-break-loose-hyphens-002, and the same for normal and strict
        foreach (var hyphen in "\u2010\u2013")
        {
            Assert.AreEqual("1 2 3 4", FindLines($"aa{hyphen}a", new() { Strictness = LineBreakStrictness.Loose, WordBreak = WordBreakMode.BreakAll }));
            Assert.AreEqual("1 3 4", FindLines($"aa{hyphen}a", new() { Strictness = LineBreakStrictness.Normal, WordBreak = WordBreakMode.BreakAll }));
            Assert.AreEqual("1 3 4", FindLines($"aa{hyphen}a", new() { Strictness = LineBreakStrictness.Strict, WordBreak = WordBreakMode.BreakAll }));
        }
    }

    [TestMethod]
    [DataRow("日本語", "3")]
    [DataRow("日本、語", "3 4")]
    [DataRow("日本 語", "3 4")]
    [DataRow("한국어 말", "4 5")]
    [DataRow("かな漢字", "4")]
    [DataRow("第3章", "3")]
    [DataRow("a-b", "2 3")]
    [DataRow("เกม", "2 3")] // Words of Thai are still words, and without a dictionary each character is one.
    public void KeepAll_BreaksBetweenWordsOnly(string text, string expected) =>
        Assert.AreEqual(expected, FindLines(text, new() { WordBreak = WordBreakMode.KeepAll }));

    [TestMethod]
    public void Parts_HaveTheirOwnOptions()
    {
        var breakAll = new LineBreakOptions { WordBreak = WordBreakMode.BreakAll };
        Assert.AreEqual("2 3 4 6", FindLinesOfParts("abcdef", new LineBreakPart(new(2, 4), breakAll)));
        Assert.AreEqual("6", FindLinesOfParts("abcdef", new LineBreakPart(new(2, 4), default)));
        Assert.AreEqual("1 2 3 6", FindLinesOfParts("abcdef", new(new(0, 2), breakAll), new(new(2, 3), breakAll)));

        // Letters stay together only if both want it, and a place next to "anywhere" is free.
        var keepAll = new LineBreakOptions { WordBreak = WordBreakMode.KeepAll };
        Assert.AreEqual("1 4", FindLinesOfParts("日本語字", new LineBreakPart(new(1, 4), keepAll)));
        var anywhere = new LineBreakOptions { Strictness = LineBreakStrictness.Anywhere };
        Assert.AreEqual("2 3 4", FindLinesOfParts("abcd", new LineBreakPart(new(2, 3), anywhere)));
        Assert.AreEqual("2 3", FindLinesOfParts("a\nb", new LineBreakPart(new(1, 2), anywhere)));
    }

    [TestMethod]
    [DataRow("ja", true)]
    [DataRow("JA-jp", true)]
    [DataRow("zh-Hant-TW", true)]
    [DataRow("yue", true)]
    [DataRow("zh-yue", true)]
    [DataRow("en-Jpan", true)]
    [DataRow("zh-Latn", false)]
    [DataRow("ja-Latn-JP", false)]
    [DataRow("ko", false)]
    [DataRow("jam", false)]
    [DataRow("", false)]
    public void TheWritingSystem_DecidesAboutEastAsianRules(string language, bool expected) => Assert.AreEqual(expected, TailoredLineBreaker.IsChineseOrJapanese(language));

    [TestMethod]
    public void ASegmenter_SaysWhereWordsStart()
    {
        // Two letters are a word here.
        var segmenter = new PairSegmenter();
        var options = new LineBreakOptions { Segmenter = segmenter, Language = "th" };
        // The third word is Lao, of which it knows nothing. So a line can end after each letter, as without a segmenter.
        const string Text = "กขคงจ abc \u0EA5\u0EB2\u0EA7 กข";
        Assert.AreEqual("2 4 6 10 11 12 14 16", FindLines(Text, options));
        Assert.AreEqual("0 2 4 5 6 9 10 11 12 13 14 16", Find(Text, TextBoundaries.Word, TextBoundaries.Word, new LineBreakPart(new(0, Text.Length), options)));
        CollectionAssert.AreEqual(new[] { "กขคงจ", "กข" }, segmenter.Texts.Distinct().Where(static text => text[0] < '\u0E80').ToArray());
        Assert.IsTrue(segmenter.Languages.All(static language => language == "th"));

        // Not inside of a character, whatever the segmenter says
        Assert.AreEqual("3 6", FindLines("ที่นี่", options with { Segmenter = new EachUnitSegmenter() }));

        // A line can end between all characters, but a double click still takes a word.
        var breakAll = options with { WordBreak = WordBreakMode.BreakAll };
        Assert.AreEqual("1 2 3 4", FindLines("กขคง", breakAll));
        Assert.AreEqual("0 2 4", Find("กขคง", TextBoundaries.Word, TextBoundaries.Word, new LineBreakPart(new(0, 4), breakAll)));

        // A word goes on over the border of two parts, and keep-all has the words too.
        Assert.AreEqual("2 4", FindLinesOfParts("กขคง", new(new(0, 1), options), new(new(1, 4), options)));
        Assert.AreEqual("2 4", FindLines("กขคง", options with { WordBreak = WordBreakMode.KeepAll }));
    }

    [TestMethod]
    [DataRow("\U0001F600", true)]
    [DataRow("a", false)]
    [DataRow("\u2764", false)]
    [DataRow("\u2764\uFE0F", true)]
    [DataRow("\U0001F600\uFE0E", false)]
    [DataRow("\u261D\U0001F3FD", true)]
    [DataRow("1\uFE0F\u20E3", true)]
    [DataRow("A\uFE0F", false)]
    [DataRow("A\U0001F3FD", false)]
    [DataRow("\u2764\U0001F3FD", false)] // A heart has no skin.
    [DataRow("\U0001F3FD", true)]
    [DataRow("1", false)]
    [DataRow("\uD83D", false)]
    [DataRow("", false)]
    public void IsEmoji_FollowsTheSelectors(string character, bool expected) => Assert.AreEqual(expected, TextAnalysis.IsEmoji(character));

    [TestMethod]
    public void WrongArguments_AreRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(() => TextAnalysis.GetLevels("abc", TextDirection.Automatic, new byte[2]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextAnalysis.GetLevels("abc", (TextDirection)3, new byte[3]));
        Assert.ThrowsExactly<ArgumentException>(() => TextAnalysis.GetScripts("abc", new UnicodeScript[2]));
        Assert.ThrowsExactly<ArgumentException>(() => TextAnalysis.GetVisualOrder([0, 1], new int[1]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextAnalysis.ApplyLineRules("abc", TextDirection.Automatic, new byte[3]));
        Assert.ThrowsExactly<ArgumentException>(() => TextAnalysis.ApplyLineRules("abc", TextDirection.LeftToRight, new byte[2]));

        // The place at the end is easy to forget.
        Assert.ThrowsExactly<ArgumentException>(() => TextAnalysis.GetBoundaries("abc", TextBoundaries.Line, new TextBoundaries[3]));
        LineBreakPart[][] wrong =
        [
            [new(new(0, 4), default)],
            [new(new(-1, 2), default)],
            [new(new(0, 2), default), new(new(1, 3), default)],
            [new(new(2, 1), default), new(new(0, 1), default)],
            [new(new(2, 1), default)],
            [new(new(2, 1), new() { Strictness = LineBreakStrictness.Strict })],
        ];
        foreach (var parts in wrong)
        {
            Assert.ThrowsExactly<ArgumentException>(() => TextAnalysis.GetBoundaries("abc", TextBoundaries.Line, parts, new TextBoundaries[4]));
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => TextAnalysis.GetBoundaries("abc", TextBoundaries.Line, new LineBreakOptions { Strictness = (LineBreakStrictness)9 }, new TextBoundaries[4]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => TextAnalysis.GetBoundaries("abc", TextBoundaries.Line, new LineBreakOptions { WordBreak = (WordBreakMode)(-1) }, new TextBoundaries[4]));
    }

    [TestMethod]
    public void AnyText_WithAnyOptions_KeepsTheRules()
    {
        var random = new Random(15);
        const string Units = "aB1 .,!/|-\u2010(文々ィ〜！％￥…、한ก\u0E31ลא\u05B0س\u0301\u200D\uFE0F\uD83D\uDE00\uDC00\r\n\u00A0\u200B";
        for (var round = 0; round < 20_000; round++)
        {
            var text = new string(random.GetItems<char>(Units, random.Next(1, 24)));
            var parts = new List<LineBreakPart>();
            for (var start = random.Next(3); start < text.Length; start += random.Next(3))
            {
                var end = random.Next(start, text.Length) + 1;
                parts.Add(new(new(start, end), new()
                {
                    Strictness = (LineBreakStrictness)random.Next(5), WordBreak = (WordBreakMode)random.Next(3), Language = random.Next(2) == 0 ? "ja" : null,
                    Segmenter = random.Next(2) == 0 ? new EachUnitSegmenter() : null,
                }));
                start = end;
            }
            var plain = new TextBoundaries[text.Length + 1];
            var tailored = new TextBoundaries[text.Length + 1];
            const TextBoundaries All = TextBoundaries.Word | TextBoundaries.Line | TextBoundaries.Sentence;
            TextAnalysis.GetBoundaries(text, All, plain);
            TextAnalysis.GetBoundaries(text, All, parts.ToArray(), tailored);
            for (var i = 0; i <= text.Length; i++)
            {
                const TextBoundaries Fixed = TextBoundaries.Character | TextBoundaries.MandatoryLine | TextBoundaries.Sentence;
                Assert.AreEqual(plain[i] & Fixed, tailored[i] & Fixed, "No option changes characters, sentences and line breaks.");
                Assert.IsTrue(tailored[i] == TextBoundaries.None || (tailored[i] & TextBoundaries.Character) != 0);
                Assert.IsTrue((tailored[i] & (TextBoundaries.Line | TextBoundaries.MandatoryLine)) != TextBoundaries.MandatoryLine);
            }
            Assert.AreEqual(TextBoundaries.Line, tailored[^1] & TextBoundaries.Line);
            Assert.AreEqual(TextBoundaries.None, tailored[0] & TextBoundaries.Line);
        }
    }

    [TestMethod]
    public void Options_NeedTimeForTheLengthOnly()
    {
        var text = string.Concat(Enumerable.Repeat("กข a\u0301文 ", 1 << 16));
        var boundaries = new TextBoundaries[text.Length + 1];
        var options = new LineBreakOptions { Strictness = LineBreakStrictness.Loose, WordBreak = WordBreakMode.BreakAll, Segmenter = new PairSegmenter() };
        var parts = Enumerable.Range(0, text.Length / 2).Select(i => new LineBreakPart(new(2 * i, 2 * i + 1), options)).ToArray();
        Assert.IsLessThan(5.0, LeastTime.Of(5.0, () => TextAnalysis.GetBoundaries(text, TextBoundaries.Line | TextBoundaries.Word, parts, boundaries)));
    }

    [TestMethod]
    public void Analysis_DoesNotAllocate_AfterTheFirstText()
    {
        var text = string.Concat(Enumerable.Repeat(Mixed, 20));
        var levels = new byte[text.Length];
        var scripts = new UnicodeScript[text.Length];
        var boundaries = new TextBoundaries[text.Length + 1];
        var order = new int[text.Length];
        LineBreakPart[] parts = [new(new(3, 200), new() { Strictness = LineBreakStrictness.Loose, WordBreak = WordBreakMode.BreakAll, Language = "ja", Segmenter = new EachUnitSegmenter() })];
        Assert.AreEqual(0, NewThread.Run(NewThread.LargeStack, () =>
        {
            Analyze();
            Analyze();
            var before = GC.GetAllocatedBytesForCurrentThread();
            Analyze();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }));

        void Analyze()
        {
            TextAnalysis.GetDirection(text);
            TextAnalysis.GetLevels(text, TextDirection.Automatic, levels);
            TextAnalysis.ApplyLineRules(text.AsSpan(0, 100), TextDirection.RightToLeft, levels);
            TextAnalysis.GetVisualOrder(levels, order);
            TextAnalysis.GetScripts(text, scripts);
            TextAnalysis.GetBoundaries(text, TextBoundaries.Word | TextBoundaries.Line | TextBoundaries.Sentence, boundaries);
            TextAnalysis.GetBoundaries(text, TextBoundaries.Word | TextBoundaries.Line, parts, boundaries);
            TextAnalysis.IsEmoji("\u2764\uFE0F");
        }
    }

    private static string FindLines(string text, LineBreakOptions options)
    {
        var boundaries = new TextBoundaries[text.Length + 1];
        TextAnalysis.GetBoundaries(text, TextBoundaries.Line, options, boundaries);
        var places = string.Join(' ', UnicodeTestFile.GetPlaces(boundaries, TextBoundaries.Line));

        // One part for the whole text, and one for each unit of it, are the same.
        Assert.AreEqual(places, FindLinesOfParts(text, new LineBreakPart(new(0, text.Length), options)));
        if (options.Segmenter is null)
        {
            Assert.AreEqual(places, FindLinesOfParts(text, [.. Enumerable.Range(0, text.Length).Select(i => new LineBreakPart(new(i, i + 1), options))]));
        }
        return places;
    }

    private static string FindLinesOfParts(string text, params LineBreakPart[] parts) => Find(text, TextBoundaries.Line, TextBoundaries.Line, parts);

    private static string Find(string text, TextBoundaries kinds, TextBoundaries flag, params LineBreakPart[] parts)
    {
        var boundaries = new TextBoundaries[text.Length + 1];
        TextAnalysis.GetBoundaries(text, kinds, parts, boundaries);
        return string.Join(' ', UnicodeTestFile.GetPlaces(boundaries, flag));
    }

    /// <summary>Knows Thai, where two letters are a word.</summary>
    private sealed class PairSegmenter : IWordSegmenter
    {
        public List<string> Texts { get; } = [];

        public List<string?> Languages { get; } = [];

        public bool TryFindWords(ReadOnlySpan<char> text, UnicodeScript script, string? language, Span<bool> isWordStart)
        {
            Assert.AreEqual(text.Length, isWordStart.Length);
            if (Texts.Count < 100)
            {
                Texts.Add(text.ToString());
                Languages.Add(language);
            }
            if (script != UnicodeScript.Thai)
            {
                return false;
            }
            isWordStart[..text.Length].Clear();
            for (var i = 0; i < text.Length; i += 2)
            {
                isWordStart[i] = true;
            }
            return true;
        }
    }

    /// <summary>Says that a word starts at each unit, also inside of a character.</summary>
    private sealed class EachUnitSegmenter : IWordSegmenter
    {
        public bool TryFindWords(ReadOnlySpan<char> text, UnicodeScript script, string? language, Span<bool> isWordStart)
        {
            isWordStart.Fill(true);
            return true;
        }
    }
}
