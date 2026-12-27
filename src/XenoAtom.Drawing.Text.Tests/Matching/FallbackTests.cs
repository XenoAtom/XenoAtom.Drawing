using System.Text;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Matching;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Tests.Shaping;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests.Matching;

[TestClass]
public sealed class FallbackTests
{
    private const string Family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";

    private static readonly FontFace[] s_faces = [.. TestFonts.All.Select(GetFace)];
    private static readonly FontCollection s_all = FontCollection.FromFaces(s_faces);

    [TestMethod]
    [DataRow("\u0633\u0644\u0627\u0645", TestFonts.Arabic)]
    [DataRow("\u0628\u0650", TestFonts.Arabic)]
    [DataRow("\u05E9\u05C1\u05B8", TestFonts.Hebrew)]
    [DataRow("\u0915\u094D\u0937", TestFonts.Devanagari)]
    [DataRow("\u0E17\u0E35\u0E48", TestFonts.Thai)]
    [DataRow("\u65E5\u672C\u8A9E", TestFonts.Japanese)]
    [DataRow("\u304B\u3099", TestFonts.Japanese)]
    [DataRow(Family, TestFonts.EmojiLayers)]
    [DataRow("\U0001F44D\U0001F3FB", TestFonts.EmojiLayers)]
    [DataRow("\U0001F1EB\U0001F1F7", TestFonts.EmojiLayers)]
    [DataRow("e\u0301", TestFonts.NotoSans)]
    [DataRow("\u0301", TestFonts.NotoSans)]
    public void Find_GivesAFontThatHasTheWholeText(string text, string expected)
    {
        // No font has all of them, so the one that asks is one without the text.
        var asking = expected == TestFonts.NotoSans ? TestFonts.Thai : TestFonts.NotoSans;
        var font = Find(s_all, text, new Font(GetFace(asking), 16));
        Assert.IsNotNull(font);
        Assert.AreSame(GetFace(expected), font.Face);
    }

    [TestMethod]
    public void Find_KeepsTheSizeTheFeaturesAndTheStyle()
    {
        var font = new Font(GetFace(TestFonts.NotoSans), 21.5, new FontOptions { Variations = [new("wght", 650)], Features = [new("kern", 0)] });
        var found = Find(s_all, "\u0633\u0644\u0627\u0645", font);
        Assert.IsNotNull(found);
        Assert.AreEqual(21.5, found.Size);
        Assert.AreEqual(new FontFeature("kern", 0), found.Options.Features.ToArray().Single());
        Assert.AreEqual((FontWeight)650, found.Style.Weight);
    }

    [TestMethod]
    public void Find_TakesADigitFromAFontForText_AndAKeycapFromAFontForEmoji()
    {
        var collection = FontCollection.FromFaces(GetFace(TestFonts.EmojiLayers), GetFace(TestFonts.NotoSans));
        var font = new Font(FontFace.Load(FontBuilder.WithoutTables(ReadFont(TestFonts.Hebrew), "cmap")), 16);
        Assert.AreSame(GetFace(TestFonts.NotoSans), Find(collection, "1", font)?.Face);
        Assert.AreSame(GetFace(TestFonts.EmojiLayers), Find(collection, "1\uFE0F\u20E3", font)?.Face);
    }

    [TestMethod]
    public void Find_LetsTheShaperDecideAboutASequence()
    {
        // Without its table GSUB, the font has a man, a woman and a girl, but not the family.
        var parts = FontFace.Load(FontBuilder.WithoutTables(ReadFont(TestFonts.EmojiLayers), "GSUB"));
        var whole = GetFace(TestFonts.EmojiBitmaps);
        var font = new Font(GetFace(TestFonts.NotoSans), 16);
        Assert.AreSame(whole, Find(FontCollection.FromFaces(parts, whole), Family, font)?.Face);
        Assert.AreSame(whole, Find(FontCollection.Combine(FontCollection.FromFaces(parts), FontCollection.FromFaces(whole)), Family, font)?.Face);

        // The parts are better than nothing, and right for a single one.
        Assert.AreSame(parts, Find(FontCollection.FromFaces(parts), Family, font)?.Face);
        Assert.AreSame(parts, Find(FontCollection.FromFaces(parts, whole), "\U0001F468", font)?.Face);
    }

    [TestMethod]
    [DataRow("ja", "Noto Sans JP")]
    [DataRow("ja-JP", "Noto Sans JP")]
    [DataRow("ko", "Noto Sans KR")]
    [DataRow("zh", "Noto Sans SC")]
    [DataRow("zh-Hans-HK", "Noto Sans SC")]
    [DataRow("zh-CN-x-HK", "Noto Sans SC")]
    [DataRow("zh-TW-x-Hans", "Noto Sans TC")]
    [DataRow("zh-Hant", "Noto Sans TC")]
    [DataRow("zh-tw", "Noto Sans TC")]
    [DataRow("zh-HK", "Noto Sans HK")]
    [DataRow("zh-Hant-HK", "Noto Sans HK")]
    [DataRow("yue", "Noto Sans HK")]
    [DataRow("jam", "Noto Sans SC")]
    [DataRow("en", "Noto Sans SC")]
    [DataRow("", "Noto Sans SC")]
    [DataRow(null, "Noto Sans SC")]
    public void Find_ChoosesTheFontForHanWithTheLanguage(string? language, string expected)
    {
        var han = ReadFont(TestFonts.Japanese);
        string[] families = ["Another Font", "Noto Sans HK", "Noto Sans KR", "Noto Sans TC", "Noto Sans JP", "Noto Sans SC"];
        var collection = FontCollection.FromFaces([.. families.Select(family => FontFace.Load(FontBuilder.WithStyle(han, family)))]);
        Assert.AreEqual(expected, Find(collection, "\u6587\u5B57", new Font(GetFace(TestFonts.NotoSans), 16), language)?.Face.FamilyName);
    }

    [TestMethod]
    public void Find_TakesTheNearestStyle_WhenNoFamilyIsKnown()
    {
        var thai = ReadFont(TestFonts.Thai);
        var light = FontFace.Load(FontBuilder.WithStyle(thai, "First", 300));
        var bold = FontFace.Load(FontBuilder.WithStyle(thai, "Second", 700));
        var collection = FontCollection.FromFaces(light, bold);
        var face = GetFace(TestFonts.NotoSans);
        Assert.AreSame(light, Find(collection, "\u0E17", new Font(face, 16))?.Face);
        Assert.AreSame(bold, Find(collection, "\u0E17", new Font(face, 16, new FontOptions { Variations = [new("wght", 800)] }))?.Face);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("\u200D\uFE0F")]
    [DataRow("\n")]
    [DataRow("\u10A0")]
    [DataRow("\U0010FFFF")]
    [DataRow("\u05D0\u0E17")]
    public void Find_GivesNothing_WhenNoFontHasTheText(string text)
        => Assert.IsNull(Find(s_all, text, new Font(GetFace(TestFonts.NotoSans), 16)));

    [TestMethod]
    public void Find_ShowsHalfOfAPairAsTheReplacementCharacter()
    {
        var font = new Font(GetFace(TestFonts.Thai), 16);
        Assert.IsFalse(font.Face.HasCharacter(0xFFFD));
        foreach (var half in new[] { '\uD83D', '\uDC68' })
        {
            Assert.AreSame(GetFace(TestFonts.NotoSans), Find(s_all, half.ToString(), font)?.Face);
        }
    }

    [TestMethod]
    [DataRow(0xE000)]
    [DataRow(0xF8FF)]
    [DataRow(0xF0000)]
    [DataRow(0x10FFFD)]
    public void Find_GivesNothingForPrivateUse(int character)
    {
        var icons = FontFace.Load(FontBuilder.WithTable(ReadFont(TestFonts.Thai), "cmap", FontBuilder.CreateCharacters((character, 5), ('a', 6))));
        Assert.IsTrue(icons.HasCharacter(character));
        var font = new Font(GetFace(TestFonts.Hebrew), 16);
        Assert.AreSame(icons, Find(FontCollection.FromFaces(icons), "a", font)?.Face);
        Assert.IsNull(Find(FontCollection.FromFaces(icons), char.ConvertFromUtf32(character), font));
    }

    [TestMethod]
    public void Find_DoesNotDependOnEarlierQuestions()
    {
        string[] texts = [Family, "\u0633", "1", "\u05D0", "\u0E17", "\u65E5", "\u10A0", "\U0001F1EB", "\u0915\u094D\u0937"];
        var font = new Font(GetFace(TestFonts.NotoSans), 16);
        var forward = texts.Select(text => Find(FontCollection.FromFaces(s_faces), text, font)?.Face).ToArray();
        var shared = FontCollection.FromFaces(s_faces);
        var backward = texts.Reverse().Select(text => Find(shared, text, font)?.Face).Reverse().ToArray();
        CollectionAssert.AreEqual(forward, backward);
    }

    [TestMethod]
    public void Find_TakesAnyText()
    {
        var random = new Random(20261225);
        string[] pieces = ["a", "\u0301", "\u200D", "\uFE0F", "\uFE0E", "\U0001F468", "\U0001F3FB", "\U0001F1EB", "\uD83D", "\uDC68", "\u0633", "\u65E5", "\r\n", "\0"];
        var font = new Font(GetFace(TestFonts.Thai), 16);
        using var shaper = new TextShaper();
        var finder = s_all.CreateFallbackFinder(shaper);
        for (var i = 0; i < 2000; i++)
        {
            var text = new StringBuilder();
            for (var length = random.Next(1, i % 100 == 0 ? 100 : 8); length > 0; length--)
            {
                text.Append(pieces[random.Next(pieces.Length)]);
            }

            var found = finder.Find(text.ToString(), new FontRequest(font), null);
            if (found is not null)
            {
                Assert.IsFalse(shaper.ShapeGlyphs(text.ToString(), 0, text.Length, found, false, UnicodeScript.Common, null).HasMissingGlyphs, text.ToString());
            }
        }
    }

    [TestMethod]
    public void AFont_WithThePartsOfACharacter_HasIt()
    {
        // Noto Sans of the tests has A and the line over it, but not both as one character.
        var parts = GetFace(TestFonts.NotoSans);
        Assert.IsFalse(parts.HasCharacter(0x100));
        foreach (var text in new[] { "\u0100", "\u0100\u0323", "\u0100\u0100" })
        {
            Assert.IsTrue(FontCollection.FromFaces(parts).TryGetFallback(text, 16, default, null, out var font, out var length), text);
            Assert.AreEqual((parts, text.Length), (font.Face, length));
            using var shaper = new TextShaper();
            Assert.IsFalse(shaper.Shape(text, new(0, length), font, default).HasMissingGlyphs, text);
        }

        // A font that has the character itself is better, also if it comes later.
        var data = ReadFont(TestFonts.NotoSans);
        var whole = FontFace.Load(FontBuilder.WithStyle(CreateFont(data, [0x100]), "Whole"));
        Assert.IsTrue(FontCollection.FromFaces(parts, whole).TryGetFallback("\u0100", 16, default, null, out var better, out _));
        Assert.AreEqual(whole, better.Face);

        // Neither of these two can show it alone.
        var letter = FontFace.Load(FontBuilder.WithStyle(CreateFont(data, ['A']), "Letter"));
        var mark = FontFace.Load(FontBuilder.WithStyle(CreateFont(data, [0x304]), "Mark"));
        Assert.IsFalse(FontCollection.FromFaces(letter, mark).TryGetFallback("\u0100", 16, default, null, out _, out _));
    }

    [TestMethod]
    public void AFont_MustHaveWhatTheShaperMakesOfACharacter()
    {
        // The shaper takes the vowel am apart. The first font has the vowel, but not its parts. No family is a known one for Thai, which would go first.
        var data = ReadFont(TestFonts.Thai);
        var some = FontFace.Load(FontBuilder.WithStyle(CreateFont(data, [0xE01, 0xE33]), "Some"));
        var all = FontFace.Load(FontBuilder.WithStyle(data, "All"));
        foreach (var (text, face) in new[] { ("\u0E01\u0E33", all), ("\u0E33", all), ("\u0E01", some) })
        {
            Assert.IsTrue(FontCollection.FromFaces(some, all).TryGetFallback(text, 16, default, null, out var font, out var length), text);
            Assert.AreEqual((face, text.Length), (font.Face, length), text);
        }
    }

    [TestMethod]
    public void HalfOfAPair_IsNoPrivateCharacter()
    {
        // The first one would start a private character. Both are shown as U+FFFD, so they have the same answer, whichever is asked first.
        foreach (var halves in new[] { new[] { "\uDB80", "\uD83D", "\uDC00" }, ["\uDC00", "\uD83D", "\uDB80"] })
        {
            var collection = FontCollection.FromFaces(GetFace(TestFonts.NotoSans));
            foreach (var half in halves)
            {
                Assert.IsTrue(collection.TryGetFallback(half, 16, default, null, out _, out var length));
                Assert.AreEqual(1, length);
            }
            Assert.IsFalse(collection.TryGetFallback("\uDB80\uDC00", 16, default, null, out _, out _));
        }
    }

    [TestMethod]
    public void ManyKindsOfText_AllocateNothing_TheSecondTime()
    {
        // More scripts, languages and looks than a finder keeps
        string[] texts = ["\u0644", "\u05D0", "\u0915", "\u0E01", "\u65E5", "\u3042", "\u10D0", "\u0531", "\u0995", "\uAC00", "a", "1", "\u0301", "\U0001F44D", "\u0644\u0627\u0645"];
        string?[] languages = [null, "ja", "ur"];

        // The first runs can allocate: the code that .NET brings for IndexOfAnyInRange puts characters into objects, until the JIT compiles it again after some
        // calls. A program compiled with NativeAOT does not do it.
        var allocatesNothing = NewThread.Run(NewThread.LargeStack, () =>
            SpinWait.SpinUntil(() => AllocatedBytes.Count(FindAll, FindAll) == 0, TimeSpan.FromSeconds(30)));
        Assert.IsTrue(allocatesNothing, "Each run allocates, also after 30 seconds.");

        void FindAll()
        {
            foreach (var language in languages)
            {
                foreach (var text in texts)
                {
                    s_all.TryGetFallback(text, 16, default, language, out _, out _);
                }
            }
        }
    }

    [TestMethod]
    public void ManyCharacters_AreFoundWithoutASearch_TheSecondTime()
    {
        // A page in Chinese, in a font without Chinese characters. The first of the two fonts has every third one.
        const int First = 0x4E00;
        const int Count = 10_000;
        var data = ReadFont(TestFonts.Japanese);
        var some = FontFace.Load(FontBuilder.WithStyle(CreateFont(data, Enumerable.Range(First, Count).Where(static character => character % 3 == 0)), "Some"));
        var all = FontFace.Load(FontBuilder.WithStyle(CreateFont(data, Enumerable.Range(First, Count)), "All"));
        var collection = FontCollection.FromFaces(some, all);
        var characters = Enumerable.Range(First, Count).Select(static character => ((char)character).ToString()).ToArray();
        new Random(1).Shuffle(characters);
        var text = string.Concat(characters);

        Assert.IsTrue(collection.TryGetFallback(characters[0], 16, default, "zh", out _, out _));
        FindAll(16);
        var searchCount = collection.FallbackSearchCount;
        Assert.IsLessThan(8, searchCount, "The order of the fonts depends on the script, the language and the style only.");
        var (wrong, allocated) = NewThread.Run(NewThread.LargeStack, () =>
        {
            FindAll(16);
            var errors = 0;
            var before = GC.GetAllocatedBytesForCurrentThread();
            foreach (var character in characters)
            {
                errors += collection.TryGetFallback(character, 16, default, "zh", out var font, out _) && font.Face == (character[0] % 3 == 0 ? some : all) ? 0 : 1;
            }
            for (int start = 0, length; start < text.Length; start += length)
            {
                errors += collection.TryGetFallback(text.AsSpan(start), 16, default, "zh", out var font, out length) && font.Face == (text[start] % 3 == 0 ? some : all) ? 0 : 1;
            }
            return (errors, GC.GetAllocatedBytesForCurrentThread() - before);
        });
        Assert.AreEqual((0, 0L), (wrong, allocated));

        // Text that zooms has another size in each frame. The styles are new questions.
        for (var size = 10; size < 40; size++)
        {
            FindAll(size);
        }
        Assert.AreEqual(searchCount, collection.FallbackSearchCount);
        Assert.IsTrue(collection.TryGetFallback(characters[0], 16, new FontStyle(FontWeight.Bold), "zh", out _, out _));
        Assert.IsGreaterThan(searchCount, collection.FallbackSearchCount);

        void FindAll(double size)
        {
            foreach (var character in characters)
            {
                Assert.IsTrue(collection.TryGetFallback(character, size, default, "zh", out var font, out var length));
                Assert.AreEqual(1, length);
                Assert.AreEqual(size, font.Size);
                Assert.AreSame(character[0] % 3 == 0 ? some : all, font.Face);
            }
            for (int start = 0, length; start < text.Length; start += length)
            {
                Assert.IsTrue(collection.TryGetFallback(text.AsSpan(start), size, default, "zh", out var font, out length));
                Assert.AreSame(text[start] % 3 == 0 ? some : all, font.Face);
            }
        }
    }

    /// <summary>Creates a font that has some characters only. Their glyphs are any ones.</summary>
    private static byte[] CreateFont(byte[] data, IEnumerable<int> characters) =>
        FontBuilder.WithTable(data, "cmap", FontBuilder.CreateCharacters([.. characters.Select(static character => (character, 1 + character % 50))]));

    [TestMethod]
    public void TryGetFallback_SaysHowMuchTheFontHas()
    {
        // Whole characters, and whole words where letters join
        Check("\u65E5\u672C\u0E17", TestFonts.Japanese, 2);
        Check("\u65E5\u672Ca", TestFonts.Japanese, 3); // This font has Latin letters too
        Check("\u0E17\u0E35\u0E48\u65E5", TestFonts.Thai, 3);
        Check("\u0633\u0644\u0627\u0645\u65E5", TestFonts.Arabic, 4);
        Check("\u0633\u0644\u0627\u0645\u05D0", TestFonts.Arabic, 4);
        Check("\u0633\u30FC", TestFonts.Arabic, 1); // A letter for several scripts, but it does not join
        Check("\u30FC\u0633", TestFonts.Japanese, 1);
        Check("\u0633\u0640\u0644\u0627\u0645 \u0633\u0644\u0627\u0645\u05D0", TestFonts.Arabic, 10);
        Check(string.Concat(Enumerable.Repeat("\u65E5", 1000)) + "\u0E17", TestFonts.Japanese, 1000);
        Check(string.Concat(Enumerable.Repeat("\u0633", 1000)) + "\u65E5", TestFonts.Arabic, 1000);
        Check(Family + Family + "a", TestFonts.EmojiLayers, 2 * Family.Length);
        Check("a" + Family, TestFonts.NotoSans, 1);
        Check("ab\uE000", TestFonts.NotoSans, 2);

        // Without a font, it is what no font has.
        Check("\uE000\uE001ab", null, 2);
        Check("\u10A0\u10A1\u65E5", null, 2);
        Check("\u10A0", null, 1);
        Check("", null, 0);

        static void Check(string text, string? expected, int expectedLength)
        {
            Assert.AreEqual(expected is not null, s_all.TryGetFallback(text, 16, default, null, out var font, out var length), text);
            Assert.AreSame(expected is null ? null : GetFace(expected), font?.Face, text);
            Assert.AreEqual(expectedLength, length, text);
        }
    }

    /// <summary>A loop over a text adds the length each time, so it ends only if the length is never 0.</summary>
    [TestMethod]
    public void TryGetFallback_AlwaysGoesOn_ByWholeCharacters()
    {
        var random = new Random(20261226);
        var latin = ReadFont(TestFonts.NotoSans);
        var hostile = FontFace.Load(FontBuilder.WithTable(latin, "GSUB", TextShaperTests.CreateDoublingLookups(GetGlyph('a'), 24)));
        var wrongGlyphs = FontFace.Load(FontBuilder.WithTable(latin, "cmap", FontBuilder.CreateCharacters(('a', -1), ('b', 100_000), (0x633, 0), (0x65E5, 5), (0x1F468, 456))));
        string[] pieces =
        [
            "a", "b", "e\u0301", "\u0301", "\u200D", "\uFE0F", Family, "\U0001F44D\U0001F3FB", "\U0001F1EB", "\uD83D", "\uDC68", "\u0633\u0644\u0627\u0645", "\u0628\u0650", "\u65E5", "\u304B\u3099",
            "\u0915\u094D\u0937", "\u0E17\u0E35\u0E48", "\u10A0", "\uE000", "\U000F0000", "\r\n", "\n", "\0", " ", new string('\u0301', 100), new string('\u0633', 100),
        ];
        for (var round = 0; round < 150; round++)
        {
            // Most fonts are damaged. In the first round there is nothing else, and in the second one no font at all.
            var faces = new List<FontFace> { hostile, wrongGlyphs };
            foreach (var name in round == 0 ? [] : TestFonts.All)
            {
                try
                {
                    faces.Add(random.Next(4) == 0 ? GetFace(name) : FontFace.Load(FontFaceTests.Damage(ReadFont(name), random)));
                }
                catch (InvalidDataException)
                {
                    // Nothing is left of the font.
                }
            }
            var collection = round == 1 ? FontCollection.FromFaces() : FontCollection.FromFaces([.. random.GetItems(faces.ToArray(), random.Next(1, faces.Count + 1)).Distinct()]);

            for (var i = 0; i < 20; i++)
            {
                var text = string.Concat(random.GetItems(pieces, random.Next(1, 12)));
                var places = new TextBoundaries[text.Length + 1];
                TextAnalysis.GetBoundaries(text, TextBoundaries.None, places);
                var look = (EmojiLook)random.Next(3);
                for (int start = 0, length; start < text.Length; start += length)
                {
                    collection.TryGetFallback(text.AsSpan(start), 16, default, random.Next(2) == 0 ? "ja" : null, look, out _, out length);
                    var message = $"Round {round}, {length} units at {start} of {string.Concat(text.Select(static unit => $"\\u{(int)unit:X4}"))}";
                    Assert.IsGreaterThan(0, length, message);
                    Assert.IsLessThanOrEqualTo(text.Length - start, length, message);
                    Assert.IsTrue((places[start + length] & TextBoundaries.Character) != 0, message);
                }
            }
        }

        static ushort GetGlyph(char character)
        {
            using var shaper = new TextShaper();
            return (ushort)shaper.Shape(character.ToString(), new(0, 1), new Font(GetFace(TestFonts.NotoSans), 16), default).CreateRun(default).Glyphs[0];
        }
    }

    [TestMethod]
    public void TryGetFallback_FollowsTheLook()
    {
        // Fonts for emoji have digits, as parts of the keycaps.
        var collection = FontCollection.FromFaces(GetFace(TestFonts.EmojiLayers), GetFace(TestFonts.NotoSans));
        Assert.IsTrue(collection.TryGetFallback("1", 16, default, null, EmojiLook.Automatic, out var text, out _));
        Assert.AreSame(GetFace(TestFonts.NotoSans), text.Face);
        if (GetFace(TestFonts.EmojiLayers).HasCharacter('1'))
        {
            Assert.IsTrue(collection.TryGetFallback("1", 16, default, null, EmojiLook.Emoji, out var emoji, out _));
            Assert.AreSame(GetFace(TestFonts.EmojiLayers), emoji.Face);
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => collection.TryGetFallback("1", 16, default, null, (EmojiLook)3, out _, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => collection.TryGetFallback("1", -1, default, null, out _, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => collection.TryGetFallback("1", double.NaN, default, null, out _, out _));
    }

    [TestMethod]
    public void TryGetFallback_WorksInManyThreads()
    {
        string[] texts = [Family, "\u0633\u0644", "\u05D0", "\u0E17", "\u65E5", "\u10A0", "\U0001F1EB\U0001F1F7", "\u0915\u094D\u0937"];
        var expected = texts.Select(static text => s_all.TryGetFallback(text, 16, default, null, out var font, out _) ? font.Face : null).ToArray();
        for (var round = 0; round < 20; round++)
        {
            var collection = FontCollection.FromFaces(s_faces);
            Parallel.For(0, 200, i =>
            {
                collection.TryGetFallback(texts[i % texts.Length], 10 + i % 7, default, null, out var font, out _);
                Assert.AreSame(expected[i % texts.Length], font?.Face);
            });
        }
    }

    [TestMethod]
    public void Coverage_HasTheCharactersOfTheFont()
    {
        foreach (var name in TestFonts.All)
        {
            var face = GetFace(name);
            var coverage = new FontEntry(face, null).Coverage;
            for (var character = 0; character < 0x110000; character++)
            {
                Assert.AreEqual(face.HasCharacter(character), coverage.Contains(character), $"{name}, U+{character:X4}");
            }
        }
    }

    [TestMethod]
    public void KnownFamilies_HaveAListForEachScript()
    {
        foreach (var script in Enum.GetValues<UnicodeScript>())
        {
            foreach (var family in KnownFamilies.GetScript(script, null))
            {
                Assert.AreNotEqual("", family.Trim(), script.ToString());
            }
        }
        CollectionAssert.Contains(KnownFamilies.GetScript(UnicodeScript.OldItalic, null).ToArray(), "Noto Sans Old Italic");
        CollectionAssert.Contains(KnownFamilies.GetScript(UnicodeScript.PhagsPa, null).ToArray(), "Noto Sans PhagsPa");
    }

    private static Font? Find(FontCollection collection, string text, Font font, string? language = null)
    {
        using var shaper = new TextShaper();
        return collection.CreateFallbackFinder(shaper).Find(text, new FontRequest(font), language);
    }

    private static FontFace GetFace(string font) => ShapingCase.GetFace(font);

    private static byte[] ReadFont(string font) => File.ReadAllBytes(TestFonts.GetPath(font));
}
