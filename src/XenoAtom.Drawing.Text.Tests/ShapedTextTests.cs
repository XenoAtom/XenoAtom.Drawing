using System.Text;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Tests.Shaping;

namespace XenoAtom.Drawing.Text.Tests;

/// <summary>The public side of shaping. What HarfBuzz gives is in <see cref="TextShaperTests"/>.</summary>
[TestClass]
public sealed class ShapedTextTests
{
    private const string Arabic = "\u0627\u0644\u0633\u0644\u0627\u0645 \u0639\u0644\u064A\u0643\u0645";

    private static readonly Font s_latin = new(ShapingCase.GetFace(TestFonts.NotoSans), 16);
    private static readonly Font s_arabic = new(ShapingCase.GetFace(TestFonts.Arabic), 20);

    [TestMethod]
    public void Shape_HasThePlacesOfTheParagraph()
    {
        using var shaper = new TextShaper();
        var text = shaper.Shape("Say hello!", new TextRange(4, 9), s_latin, default);
        Assert.AreEqual(new TextRange(4, 9), text.Range);
        Assert.AreSame(s_latin, text.Font);
        Assert.AreEqual(5, text.GlyphCount);
        Assert.IsFalse(text.IsRightToLeft);
        Assert.IsFalse(text.HasMissingGlyphs);
        Assert.AreEqual(0, text.GetOffset(4));
        Assert.AreEqual(text.Advance, text.GetOffset(9));
        Assert.AreEqual(text.Advance, text.GetAdvance(new(4, 6)) + text.GetAdvance(new(6, 9)), 1e-12);
        Assert.AreEqual(text.GetAdvance(new(4, 6)), text.GetOffset(6));

        // The size changes the lengths only.
        var large = shaper.Shape("Say hello!", new TextRange(4, 9), s_latin.WithSize(32), default);
        Assert.AreEqual(2 * text.Advance, large.Advance, 1e-12);
        Assert.AreEqual(1, shaper.Cache.Count);

        var clusters = new TextRange[5];
        text.CopyClusters(clusters);
        CollectionAssert.AreEqual(Enumerable.Range(4, 5).Select(i => new TextRange(i, i + 1)).ToArray(), clusters);
        Assert.AreEqual("4..9, 5 glyphs, " + s_latin, text.ToString());
    }

    [TestMethod]
    public void AText_FromRightToLeft_HasItsStartOnTheRight()
    {
        using var shaper = new TextShaper();
        var text = shaper.Shape(Arabic, new TextRange(0, Arabic.Length), s_arabic, default);
        Assert.IsTrue(text.IsRightToLeft);
        Assert.AreEqual(text.Advance, text.GetOffset(0));
        Assert.AreEqual(0, text.GetOffset(Arabic.Length));
        for (var i = 1; i <= Arabic.Length; i++)
        {
            Assert.IsTrue(text.GetOffset(i) <= text.GetOffset(i - 1));
        }

        // The glyphs go from left to right, so the last letter has the first glyph.
        Assert.AreEqual(0, text.GetGlyphRange(new(Arabic.Length - 1, Arabic.Length)).Start);
        var (start, count) = text.GetGlyphRange(new(0, 1));
        Assert.AreEqual(text.GlyphCount, start + count);
    }

    [TestMethod]
    public void TheDefaultOptions_FindDirectionAndScript()
    {
        using var shaper = new TextShaper();
        foreach (var (text, font, script, direction) in new[]
        {
            (Arabic, s_arabic, UnicodeScript.Arabic, TextDirection.RightToLeft), ("12 office", s_latin, UnicodeScript.Latin, TextDirection.LeftToRight),
            ("\u0939\u093F\u0928\u094D\u0926\u0940", new Font(ShapingCase.GetFace(TestFonts.Devanagari), 16), UnicodeScript.Devanagari, TextDirection.LeftToRight),
            ("12", s_latin, UnicodeScript.Common, TextDirection.LeftToRight),
        })
        {
            var range = new TextRange(0, text.Length);
            Assert.AreEqual(shaper.Shape(text, range, font, new() { Script = script, Direction = direction }), shaper.Shape(text, range, font, default));
        }
    }

    [TestMethod]
    public void Default_IsAnEmptyText()
    {
        var text = default(ShapedText);
        Assert.AreEqual(new TextRange(0, 0), text.Range);
        Assert.AreEqual(0, text.GlyphCount);
        Assert.AreEqual(0, text.Advance);
        Assert.AreEqual(0, text.GetOffset(0));
        Assert.AreEqual((0, 0), text.GetGlyphRange(default));
        Assert.IsTrue(text.CanCutAt(0));
        Assert.IsFalse(text.HasMissingGlyphs);
        Assert.IsFalse(text.TryFindMissing(0, out _));
        text.CopyAdvances([]);
        text.CopyGlyphs(default, [], []);
        text.CopyGlyphs(default, Array.Empty<double>(), [], []);
        text.CopyGlyphs(default, Array.Empty<uint>(), [], []);
        Assert.IsFalse(text.IsVertical);
        text.CopyClusters([]);
        Assert.AreEqual(default, text);
        Assert.AreEqual(default(ShapedText).GetHashCode(), text.GetHashCode());
        Assert.AreEqual("0..0, 0 glyphs", text.ToString());
        using var shaper = new TextShaper();
        Assert.AreEqual(default, shaper.Cut(text, default));

        // It cannot be drawn, because nobody knows with which font.
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => text.CreateRun(default)).Message, "default");
        Assert.ThrowsExactly<InvalidOperationException>(() => text.CreateRun(default, []));
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = text.Font);

        // An empty part of a text has a font, and a run without glyphs.
        Assert.AreEqual(0, shaper.Shape("abc", new(1, 1), s_latin, default).CreateRun(default).Glyphs.Length);
    }

    [TestMethod]
    public void GetGlyphs_GivesEachGlyphToOnePart()
    {
        using var shaper = new TextShaper();
        var text = shaper.Shape("office", new(0, 6), s_latin, default);
        Assert.AreEqual(4, text.GlyphCount, "ffi is one glyph.");
        Assert.AreEqual((0, 2), text.GetGlyphRange(new(0, 2)), "The ligature belongs to the part where it starts.");
        Assert.AreEqual((2, 2), text.GetGlyphRange(new(2, 6)));
        Assert.AreEqual((2, 0), text.GetGlyphRange(new(2, 3)));

        // Two colors: the glyphs stay at their places.
        var run = text.CreateRun(new(10, 20));
        var (start, count) = text.GetGlyphRange(new(2, 6));
        CollectionAssert.AreEqual(run.Positions[2..].ToArray(), run.Slice(start, count).Positions.ToArray());

        var random = new Random(8);
        foreach (var test in ShapingCase.All)
        {
            var shaped = Shape(shaper, test);
            for (var round = 0; round < 10; round++)
            {
                // Three parts of the text, and also of a part that is cut out of it
                var places = new[] { 0, random.Next(test.Length + 1), random.Next(test.Length + 1), test.Length }.Order().Select(place => place + test.Start).ToArray();
                var parts = Enumerable.Range(0, 3).Select(i => shaped.GetGlyphRange(new(places[i], places[i + 1]))).ToArray();
                parts = shaped.IsRightToLeft ? [.. parts.Reverse()] : parts;
                Assert.AreEqual(0, parts[0].Start);
                Assert.AreEqual(parts[1].Start, parts[0].Count);
                Assert.AreEqual(parts[2].Start, parts[1].Start + parts[1].Count);
                Assert.AreEqual(shaped.GlyphCount, parts[2].Start + parts[2].Count);

                var cut = shaper.Cut(shaped, new(places[1], places[2]));
                Assert.AreEqual((0, cut.GlyphCount), cut.GetGlyphRange(cut.Range));
            }
        }
    }

    [TestMethod]
    [DataRow(TestFonts.Arabic, UnicodeScript.Arabic, "\u0628 1\u064E", 0, 2, 4)] // HarfBuzz does not turn a text with digits and without letters around.
    [DataRow(TestFonts.Inter, UnicodeScript.Arabic, "1   ->   a", 0, 0, 6)]
    [DataRow(TestFonts.Devanagari, UnicodeScript.Devanagari, "\u0661\u093F \u093F", 1, 1, 2)] // Turned around, the two marks are one syllable.
    public void Cut_AgainstTheDirectionOfTheScript_ShapesAgain(string file, UnicodeScript script, string text, int start, int from, int to)
    {
        var font = new Font(ShapingCase.GetFace(file), 16);
        var options = new ShapingOptions { Direction = script == UnicodeScript.Arabic ? TextDirection.LeftToRight : TextDirection.RightToLeft, Script = script };
        using var shaper = new TextShaper();
        var part = new TextRange(from, to);
        var expected = shaper.Shape(text, part, font, options).CreateRun(default);
        var actual = shaper.Cut(shaper.Shape(text, new(start, text.Length), font, options), part).CreateRun(default);
        CollectionAssert.AreEqual(expected.Glyphs.ToArray(), actual.Glyphs.ToArray());
        CollectionAssert.AreEqual(expected.Positions.ToArray(), actual.Positions.ToArray());
    }

    [TestMethod]
    public void AMark_AtTheStartOfAParagraph_KeepsItsCircle_AgainstTheDirectionOfTheScript()
    {
        // The letter that is cut away joins the one before it. HarfBuzz gets it as the text before the part, and puts no circle there on its own.
        const string Text = "\u064E\u0627\u0628";
        var font = new Font(ShapingCase.GetFace(TestFonts.Arabic), 16);
        using var shaper = new TextShaper();
        var whole = shaper.Shape(Text, new(0, 3), font, new() { Direction = TextDirection.LeftToRight, Script = UnicodeScript.Arabic });
        var part = new TextRange(0, 2);
        var (start, count) = whole.GetGlyphRange(part);
        Assert.AreEqual(3, count, "The circle, the mark and a letter");
        CollectionAssert.AreEqual(whole.CreateRun(default).Slice(start, count).Glyphs.ToArray(), shaper.Cut(whole, part).CreateRun(default).Glyphs.ToArray());
    }

    [TestMethod]
    public void Cut_OfAWordWithAMissingLetter_KnowsWhatIsMissing()
    {
        // The font has the first letter and not the second one. A word needs one font, so both are missing as long as they are together.
        const string Text = "\u0627\u06A4";
        using var shaper = new TextShaper();
        var word = shaper.Shape(Text, new(0, 2), new Font(ShapingCase.GetFace(TestFonts.Arabic), 16), default);
        Assert.IsTrue(word.TryFindMissing(0, out var missing));
        Assert.AreEqual(new TextRange(0, 2), missing);
        Assert.IsFalse(shaper.Cut(word, new(0, 1)).HasMissingGlyphs);
        Assert.IsTrue(shaper.Cut(word, new(1, 2)).HasMissingGlyphs);
    }

    [TestMethod]
    public void Cut_GivesTheGlyphsOfThePartAlone()
    {
        // The reference shapes the part itself, with the whole paragraph around it, and has no cache.
        using var shaper = new TextShaper();
        using var reference = new TextShaper(0);
        var random = new Random(20261226);
        var shapedAgain = 0;
        foreach (var test in ShapingCase.All)
        {
            Rune[] runes = [.. test.Text.EnumerateRunes(), new('1'), new(0x661), new(' '), new(0x1F1EB), new(0x300C), new(0x30FC)];
            for (var round = 0; round < 60; round++)
            {
                var paragraph = round == 0 ? test.Paragraph : string.Concat(random.GetItems(runes, random.Next(2, 40)).Select(rune => rune.ToString()));
                var whole = round == 0 ? new TextRange(test.Start, test.Start + test.Length) : new TextRange(0, paragraph.Length);

                // Sometimes against the direction of the script, as numbers in an Arabic text and what stands behind U+202D.
                var isRightToLeft = test.IsRightToLeft != (random.Next(3) == 0);
                var options = new ShapingOptions
                {
                    Direction = isRightToLeft ? TextDirection.RightToLeft : TextDirection.LeftToRight, Script = test.Script, Language = test.Language,
                    IsVertical = random.Next(4) == 0,
                };
                TextFeature[] features = random.Next(3) > 0 ? [] :
                [
                    new(new FontFeature("liga", 0), RandomRange()), new(new FontFeature("kern", random.Next(2)), RandomRange()), new(new FontFeature("smcp", 1), RandomRange()),
                ];
                var shaped = shaper.Shape(paragraph, whole, test.Font, options, features);
                var part = RandomRange();
                var cut = shaper.Cut(shaped, part);
                shapedAgain += shaped.CanCutAt(part.Start) && shaped.CanCutAt(part.End) ? 0 : 1;
                var name = $"{test.Name}, {string.Join(' ', paragraph.Select(static unit => $"{(int)unit:X4}"))}, {string.Join(", ", features)}, {options}, {whole}, {part}";
                Compare(reference.Shape(paragraph, part, test.Font, options, features), cut, name);

                // A part of the part
                var inner = new[] { random.Next(part.Length + 1), random.Next(part.Length + 1) }.Order().Select(place => place + part.Start).ToArray();
                var innerPart = new TextRange(inner[0], inner[1]);
                Compare(reference.Shape(paragraph, innerPart, test.Font, options, features), shaper.Cut(cut, innerPart), $"{name}, {innerPart}");

                TextRange RandomRange()
                {
                    var places = new[] { RandomPlace(), RandomPlace() }.Order().ToArray();
                    return new(places[0], places[1]);
                }

                // Not inside of a surrogate pair: half of one is another text.
                int RandomPlace()
                {
                    var place = random.Next(whole.Start, whole.End + 1);
                    return place > whole.Start && place < whole.End && char.IsLowSurrogate(paragraph[place]) ? place - 1 : place;
                }
            }
        }
        Assert.IsGreaterThan(500, shapedAgain);

        static void Compare(ShapedText expected, ShapedText actual, string message)
        {
            Assert.AreEqual(expected.Range, actual.Range, message);
            Assert.AreEqual(expected.Advance, actual.Advance, 1e-9, message);
            Assert.AreEqual(expected.GlyphCount, actual.GlyphCount, message);
            var (expectedRun, actualRun) = (expected.CreateRun(new(3, 4)), actual.CreateRun(new(3, 4)));
            CollectionAssert.AreEqual(expectedRun.Glyphs.ToArray(), actualRun.Glyphs.ToArray(), message);
            for (var i = 0; i < expectedRun.Glyphs.Length; i++)
            {
                Assert.AreEqual(expectedRun.Positions[i].X, actualRun.Positions[i].X, 1e-9, message);
                Assert.AreEqual(expectedRun.Positions[i].Y, actualRun.Positions[i].Y, 1e-9, message);
            }
            CollectionAssert.AreEqual(expectedRun.Rotations.ToArray(), actualRun.Rotations.ToArray(), message);
            var (expectedAdvances, actualAdvances) = (new double[expected.Range.Length], new double[expected.Range.Length]);
            expected.CopyAdvances(expectedAdvances);
            actual.CopyAdvances(actualAdvances);
            CollectionAssert.AreEqual(expectedAdvances, actualAdvances, message);
            var (expectedClusters, actualClusters) = (new TextRange[expected.GlyphCount], new TextRange[expected.GlyphCount]);
            expected.CopyClusters(expectedClusters);
            actual.CopyClusters(actualClusters);
            CollectionAssert.AreEqual(expectedClusters, actualClusters, message);
        }
    }

    /// <summary>HarfBuzz puts a dotted circle before a mark at the start of a paragraph. A piece after other marks is not there.</summary>
    [TestMethod]
    public void AMark_AfterOtherMarks_HasNoCircle()
    {
        using var shaper = new TextShaper();
        using var reference = new TextShaper(0);
        var circleCount = 0;
        foreach (var name in TestFonts.All)
        {
            var font = new Font(ShapingCase.GetFace(name), 16);
            foreach (var (mark, letter) in new[] { ('\u0301', 'a'), ('\u064E', '\u0628'), ('\u05B0', '\u05D0'), ('\u0E35', '\u0E17'), ('\u093F', '\u0915') })
            {
                if (!font.Face.HasCharacter(mark) || !font.Face.HasCharacter(letter))
                {
                    continue;
                }
                var text = new string(mark, 3) + letter;
                var options = new ShapingOptions { Direction = TextAnalysis.GetDirection(text), Script = TextShaper.FindScript(text) };
                var whole = shaper.Shape(text, new(0, text.Length), font, options);
                var hasCircle = HasCircle(whole);
                circleCount += hasCircle ? 1 : 0;
                for (var start = 0; start < text.Length; start++)
                {
                    for (var end = start + 1; end <= text.Length; end++)
                    {
                        var part = reference.Shape(text, new(start, end), font, options);
                        var message = $"{name}, U+{(int)mark:X4}, {start}..{end}";
                        Assert.AreEqual(GetGlyphs(part), GetGlyphs(shaper.Cut(whole, new(start, end))), message);
                        if (mark < '\u0900')
                        {
                            Assert.AreEqual(hasCircle && start == 0, HasCircle(part), message);
                        }
                    }
                }

                bool HasCircle(ShapedText shaped) =>
                    font.Face.HasCharacter(0x25CC) && shaped.CreateRun(default).Glyphs.Contains(reference.Shape("\u25CC", new(0, 1), font, default).CreateRun(default).Glyphs[0]);
            }
        }
        Assert.IsGreaterThan(0, circleCount);

        static string GetGlyphs(ShapedText text)
        {
            var run = text.CreateRun(default);
            return $"{string.Join(' ', run.Glyphs.ToArray())}, {string.Join(' ', run.Positions.ToArray())}";
        }
    }

    [TestMethod]
    public void ALongRowOfMarks_TakesTimeForItsLengthOnly()
    {
        // If each piece searched the letters at both ends of the row, this would take minutes.
        const int Count = 200_000;
        var text = $"\u0628{new string('\u064E', Count)}\u0628";
        using var shaper = new TextShaper();
        var options = new ShapingOptions { Direction = TextDirection.RightToLeft, Script = UnicodeScript.Arabic };
        var whole = shaper.Shape(text, new(0, text.Length), s_arabic, options);
        Assert.IsLessThan(10.0, LeastTime.Of(10.0, () =>
        {
            for (var i = 0; i < text.Length; i++)
            {
                var part = new TextRange(i, i + 1);
                Assert.AreEqual(shaper.Shape(text, part, s_arabic, options).Advance, shaper.Cut(whole, part).Advance);
            }
        }));

        // The letters at both ends still join.
        Assert.AreEqual(shaper.Shape("\u0628\u0628", new(0, 1), s_arabic, options), shaper.Shape(text, new(0, 1), s_arabic, options));
        Assert.AreEqual(
            shaper.Shape("\u0628\u0628", new(1, 2), s_arabic, options).Advance, shaper.Shape(text, new(text.Length - 1, text.Length), s_arabic, options).Advance);
    }

    [TestMethod]
    public void Cut_InsideOfAnArabicWord_KeepsTheJoinedForms()
    {
        // word-break: break-all lets a line end after each letter. This font draws a letter and its dots as two glyphs.
        const string Word = "\u0628\u0628\u0628";
        var places = new TextBoundaries[Word.Length + 1];
        TextAnalysis.GetBoundaries(Word, TextBoundaries.Line, new LineBreakOptions { WordBreak = WordBreakMode.BreakAll }, places);
        Assert.IsTrue(places.Skip(1).All(place => (place & TextBoundaries.Line) != 0));

        using var shaper = new TextShaper();
        var word = shaper.Shape(Word, new(0, 3), s_arabic, default);
        var forms = new HashSet<string> { GetGlyphs(shaper.Shape("\u0628", new(0, 1), s_arabic, default)) };
        for (var i = 0; i < 3; i++)
        {
            var (start, count) = word.GetGlyphRange(new(i, i + 1));
            var form = string.Join(' ', word.CreateRun(default).Slice(start, count).Glyphs.ToArray());
            Assert.AreEqual(form, GetGlyphs(shaper.Cut(word, new(i, i + 1))));
            forms.Add(form);
        }
        Assert.HasCount(4, forms, "A letter alone, the first, the middle and the last one look different.");

        static string GetGlyphs(ShapedText text) => string.Join(' ', text.CreateRun(default).Glyphs.ToArray());
    }

    [TestMethod]
    public void ALigature_ThatIsCut_BecomesLetters()
    {
        using var shaper = new TextShaper();
        var text = shaper.Shape("office", new(0, 6), s_latin, default);
        Assert.IsFalse(text.CanCutAt(2));
        var before = shaper.Cut(text, new(0, 2));
        Assert.AreEqual(2, before.GlyphCount);
        Assert.AreEqual(shaper.Shape("of", new(0, 2), s_latin, default).Advance, before.Advance);
        Assert.AreNotEqual(text.GetAdvance(new(0, 2)), before.Advance, "This is inside of the ligature.");
    }

    [TestMethod]
    public void FeaturesOfAPart_WorkInThePartOnly()
    {
        using var shaper = new TextShaper();
        const string Text = "fi fi fi";
        var none = shaper.Shape(Text, new(0, 8), s_latin, default);
        Assert.AreEqual(5, none.GlyphCount);
        TextFeature off = new(new FontFeature("liga", 0), new(3, 5));
        var some = shaper.Shape(Text, new(0, 8), s_latin, default, [off]);
        Assert.AreEqual(6, some.GlyphCount);
        Assert.AreEqual((2, 2), some.GetGlyphRange(new(3, 5)));
        Assert.AreNotEqual(none, some);

        // The last one counts, and one of the font counts less.
        TextFeature on = new(new FontFeature("liga", 1), new(3, 5));
        Assert.AreEqual(5, shaper.Shape(Text, new(0, 8), s_latin, default, [off, on]).GlyphCount);
        Assert.AreEqual(6, shaper.Shape(Text, new(0, 8), s_latin, default, [on, off]).GlyphCount);
        var separate = new Font(s_latin.Face, 16, new FontOptions { Features = [new("liga", 0)] });
        Assert.AreEqual(8, shaper.Shape(Text, new(0, 8), separate, default).GlyphCount);
        Assert.AreEqual(7, shaper.Shape(Text, new(0, 8), separate, default, [on]).GlyphCount);

        // The places are those of the paragraph, and what is outside of the text has no effect.
        Assert.AreEqual(2, shaper.Shape(Text, new(3, 5), s_latin, default, [off]).GlyphCount);
        Assert.AreEqual(shaper.Shape(Text, new(6, 8), s_latin, default), shaper.Shape(Text, new(6, 8), s_latin, default, [off]));
        Assert.AreEqual(shaper.Shape(Text, new(6, 8), s_latin, default), shaper.Shape(Text, new(6, 8), s_latin, default, [new(new FontFeature("liga", 0), new(-100, 6))]));
        Assert.AreEqual(2, shaper.Shape(Text, new(6, 8), s_latin, default, [new(new FontFeature("liga", 0), new(int.MinValue, int.MaxValue))]).GlyphCount);

        // A cut keeps them.
        Assert.AreEqual(2, shaper.Cut(shaper.Cut(some, new(2, 5)), new(3, 5)).GlyphCount);
    }

    [TestMethod]
    public void OtherAdvances_MoveTheGlyphs()
    {
        using var shaper = new TextShaper();
        foreach (var (paragraph, font) in new[] { ("AVoffice", s_latin), (Arabic, s_arabic) })
        {
            var text = shaper.Shape(paragraph, new(0, paragraph.Length), font, default);
            var advances = new double[paragraph.Length];
            text.CopyAdvances(advances);
            var plain = text.CreateRun(new(5, 6));
            var same = text.CreateRun(new(5, 6), advances);
            CollectionAssert.AreEqual(plain.Glyphs.ToArray(), same.Glyphs.ToArray());
            for (var i = 0; i < plain.Glyphs.Length; i++)
            {
                Assert.AreEqual(plain.Positions[i].X, same.Positions[i].X, 1e-9);
                Assert.AreEqual(plain.Positions[i].Y, same.Positions[i].Y);
            }

            // Space after the second letter: the letters after it move, to the right or to the left of it.
            advances[1] += 7;
            var spaced = text.CreateRun(new(5, 6), advances);
            var (first, count) = text.GetGlyphRange(new(0, 2));
            for (var i = 0; i < plain.Glyphs.Length; i++)
            {
                var isMoved = text.IsRightToLeft == (i >= first && i < first + count);
                Assert.AreEqual(plain.Positions[i].X + (isMoved ? 7 : 0), spaced.Positions[i].X, 1e-9, $"{paragraph}, glyph {i}");
            }

            // The same without a run
            var glyphs = new uint[text.GlyphCount];
            var positions = new PointF64[text.GlyphCount];
            text.CopyGlyphs(new(5, 6), advances, glyphs, positions);
            CollectionAssert.AreEqual(spaced.Glyphs.ToArray(), glyphs);
            CollectionAssert.AreEqual(spaced.Positions.ToArray(), positions);
            text.CopyGlyphs(new(5, 6), glyphs, positions);
            CollectionAssert.AreEqual(plain.Glyphs.ToArray(), glyphs);
            CollectionAssert.AreEqual(plain.Positions.ToArray(), positions);
        }
    }

    [TestMethod]
    public void MissingParts_HaveTheirPlacesInTheParagraph()
    {
        using var shaper = new TextShaper();
        const string Text = "ab\u05D0\u05D1c\uE000\uE001\u05D2";
        var shaped = shaper.Shape("..." + Text, new(3, 3 + Text.Length), s_latin, new() { Direction = TextDirection.LeftToRight });
        Assert.IsTrue(shaped.HasMissingGlyphs);
        var parts = new List<TextRange>();
        for (var start = shaped.Range.Start; shaped.TryFindMissing(start, out var missing); start = missing.End)
        {
            parts.Add(missing);
        }
        CollectionAssert.AreEqual(new TextRange[] { new(5, 7), new(8, 10), new(10, 11) }, parts, "Private characters are on their own.");
        Assert.IsTrue(shaped.TryFindMissing(6, out var same));
        Assert.AreEqual(new TextRange(5, 7), same);

        // A part of the text has only what is in it.
        var part = shaper.Cut(shaped, new(3, 5));
        Assert.IsFalse(part.HasMissingGlyphs);
        Assert.IsFalse(part.TryFindMissing(3, out _));
        Assert.IsFalse(part.TryFindMissing(5, out _));
        Assert.IsTrue(shaper.Cut(shaped, new(3, 6)).TryFindMissing(3, out var cut));
        Assert.AreEqual(new TextRange(5, 6), cut);

        // Where letters join, a whole word is missing.
        var word = shaper.Shape("a\u0628\u067E\u0628 b", new(0, 6), new Font(FontFace.Load(FontBuilder.WithTable(
            File.ReadAllBytes(TestFonts.GetPath(TestFonts.Arabic)), "cmap", FontBuilder.CreateCharacters(('a', 5), ('b', 6), (' ', 7), (0x628, 8)))), 16), new() { Script = UnicodeScript.Arabic });
        Assert.IsTrue(word.TryFindMissing(0, out var whole));
        Assert.AreEqual(new TextRange(1, 4), whole);
    }

    [TestMethod]
    public void AText_StaysValid_WithoutItsShaper()
    {
        var shaper = new TextShaper();
        var text = shaper.Shape("office", new(0, 6), s_latin, default);
        var expected = text.CreateRun(default).Positions.ToArray();
        shaper.Clear();
        Assert.AreEqual(0, shaper.Cache.Count);
        CollectionAssert.AreEqual(expected, text.CreateRun(default).Positions.ToArray());
        Assert.AreEqual(text, shaper.Shape("office", new(0, 6), s_latin, default), "Shaped again, it is the same.");
        shaper.Dispose();
        shaper.Dispose();
        CollectionAssert.AreEqual(expected, text.CreateRun(default).Positions.ToArray());
        Assert.ThrowsExactly<ObjectDisposedException>(() => shaper.Cut(text, new(0, 2)));
        Assert.ThrowsExactly<ObjectDisposedException>(() => shaper.Cut(text, new(0, 6)));
        Assert.ThrowsExactly<ObjectDisposedException>(() => shaper.Shape("a", new(0, 1), s_latin, default));

        // Another shaper can cut it.
        using var other = new TextShaper();
        Assert.AreEqual(2, other.Cut(text, new(0, 2)).GlyphCount);
    }

    [TestMethod]
    public void WrongArguments_AreRefused()
    {
        using var shaper = new TextShaper();
        Assert.ThrowsExactly<ArgumentNullException>(() => shaper.Shape("abc", new(0, 3), null!, default));
        foreach (var range in new TextRange[] { new(-1, 2), new(0, 4), new(2, 1), new(4, 4) })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shaper.Shape("abc", range, s_latin, default));
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shaper.Shape("abc", new(0, 3), s_latin, new() { Direction = (TextDirection)3 }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shaper.Shape("abc", new(0, 3), s_latin, new() { Script = (UnicodeScript)255 }));

        var text = shaper.Shape("abcdef", new(1, 5), s_latin, default);
        foreach (var part in new TextRange[] { new(0, 2), new(1, 6), new(3, 2) })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shaper.Cut(text, part));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.GetAdvance(part));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.GetGlyphRange(part));
        }
        foreach (var place in new[] { 0, 6 })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.GetOffset(place));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.CanCutAt(place));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.TryFindMissing(place, out _));
        }
        Assert.ThrowsExactly<ArgumentException>(() => text.CopyAdvances(new double[3]));
        Assert.ThrowsExactly<ArgumentException>(() => text.CopyClusters(new TextRange[3]));
        Assert.ThrowsExactly<ArgumentException>(() => text.CopyGlyphs(default, new uint[3], new PointF64[4]));
        Assert.ThrowsExactly<ArgumentException>(() => text.CopyGlyphs(default, new uint[4], new PointF64[3]));
        Assert.ThrowsExactly<ArgumentException>(() => text.CreateRun(default, new double[3]));
        Assert.ThrowsExactly<ArgumentException>(() => text.CreateRun(default, new double[5]), "The values are for another text.");
    }

    [TestMethod]
    public void AKnownText_IsShapedAndMeasured_WithoutAllocations()
    {
        using var shaper = new TextShaper();
        var advances = new double[64];
        var glyphs = new uint[64];
        var positions = new PointF64[64];
        var clusters = new TextRange[64];
        TextFeature[] features = [new(new FontFeature("liga", 0), new(0, 3))];
        Font[] fonts = [s_latin, s_latin.WithSize(20)];
        Assert.AreEqual(0, NewThread.Run(NewThread.LargeStack, () =>
        {
            Use();
            Use();
            var before = GC.GetAllocatedBytesForCurrentThread();
            Use();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }));

        void Use()
        {
            foreach (var font in fonts)
            {
                UseText(shaper.Shape("office AV \u05D0", new(0, 11), font, default));
                UseText(shaper.Shape("office AV", new(0, 9), font, new() { Language = "en" }, features));
                UseText(shaper.Shape(Arabic, new(2, 9), s_arabic, default));
            }
        }

        void UseText(ShapedText text)
        {
            var (start, end) = text.Range;
            text.CopyAdvances(advances);
            text.CopyGlyphs(default, glyphs, positions);
            text.CopyGlyphs(default, advances.AsSpan(0, end - start), glyphs, positions);
            text.CopyClusters(clusters);
            text.TryFindMissing(start, out _);
            for (var i = start; i <= end; i++)
            {
                text.GetOffset(i);
                text.CanCutAt(i);
                text.GetGlyphRange(new(start, i));
                shaper.Cut(text, new(start, i));
                shaper.Cut(text, new(i, end));
            }
        }
    }

    private static ShapedText Shape(TextShaper shaper, ShapingCase test) => shaper.Shape(
        test.Paragraph, new(test.Start, test.Start + test.Length), test.Font,
        new() { Direction = test.IsRightToLeft ? TextDirection.RightToLeft : TextDirection.LeftToRight, Script = test.Script, Language = test.Language });
}
