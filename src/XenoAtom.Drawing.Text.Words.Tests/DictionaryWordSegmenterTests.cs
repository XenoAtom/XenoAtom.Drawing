using System.Globalization;
using System.Text;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Text.Words.Tests;

[TestClass]
public sealed class DictionaryWordSegmenterTests
{
    private const UnicodeScript Burmese = UnicodeScript.Myanmar;

    [TestMethod]
    [DataRow(UnicodeScript.Thai, "เรา|ต้องการ|ซื้อ|ตั๋ว|ไป|กรุงเทพ")]
    [DataRow(UnicodeScript.Thai, "นายก|ว่า")] // And not "นาย|กว่า", which has as many words
    [DataRow(UnicodeScript.Lao, "ຂ້ອຍ|ຢາກກິນ|ເຂົ້າ")]
    [DataRow(UnicodeScript.Khmer, "ខ្ញុំ|ចង់ទៅ|ផ្សារ")]
    [DataRow(Burmese, "ကျွန်တော်|ရန်|ကုန်|သို့|သွား|မည်")] // The list does not have Yangon
    public void Words_AreFound(UnicodeScript script, string text) => Assert.AreEqual(text, Divide(script, text.Replace("|", "")));

    [TestMethod]
    [DataRow(UnicodeScript.Thai, "ไปๆ|มาๆ")] // Again
    [DataRow(UnicodeScript.Thai, "กรุงเทพฯ|และ")] // Shortened
    [DataRow(UnicodeScript.Thai, "แมว|ฯลฯ")] // And so on: a word that starts with the sign
    [DataRow(UnicodeScript.Lao, "ອື່ນໆ|ອີກ")]
    [DataRow(UnicodeScript.Khmer, "ផ្សេងៗ|ទៀត")]
    public void ASign_BelongsToTheWordBeforeIt(UnicodeScript script, string text) => Assert.AreEqual(text, Divide(script, text.Replace("|", "")));

    [TestMethod]
    [DataRow(UnicodeScript.Thai, "เฮย์")] // The last letter is silent.
    [DataRow(UnicodeScript.Lao, "ຊົນເຜົ່າ|ບຣູ")]
    [DataRow(Burmese, "ဖြင\u103A\u1037")] // With the two marks in the order of most texts
    [DataRow(Burmese, "ဖြင\u1037\u103A")] // And in the one of the list
    [DataRow(Burmese, "အခွင့်အရေး")]
    public void ASyllable_IsNotCut(UnicodeScript script, string text) => Assert.AreEqual(text, Divide(script, text.Replace("|", "")));

    [TestMethod]
    public void UpTo12UnknownLetters_AreAWord_AndMoreAreAnotherLanguage()
    {
        const string Known = "แมว";
        for (var count = 1; count <= 30; count++)
        {
            var unknown = new string('ฃ', count);
            var expected = count switch { 1 => $"{Known}{unknown}", <= 12 => $"{Known}|{unknown}", _ => $"{Known}|{string.Join('|', unknown.ToCharArray())}" };
            Assert.AreEqual($"{expected}|{Known}", Divide(UnicodeScript.Thai, Known + unknown + Known));
        }
    }

    [TestMethod]
    public void WordsAtTheEnd_AreTheSameAfterALongText()
    {
        // Each part of the row can be divided in two ways, and only its end decides which one is better.
        var row = string.Concat(Enumerable.Repeat("กน", 60));
        var expected = Divide(UnicodeScript.Thai, row);
        foreach (var length in new[] { 13, 200, 900, 939, 940, 1000, 5000 })
        {
            Assert.AreEqual($"{string.Join('|', Enumerable.Repeat('ฃ', length))}|{expected}", Divide(UnicodeScript.Thai, new string('ฃ', length) + row), $"{length}");
        }
    }

    [TestMethod]
    public void OtherScripts_AreNotKnown()
    {
        var starts = new bool[4];
        Assert.IsFalse(DictionaryWordSegmenter.Shared.TryFindWords("word", UnicodeScript.Latin, "en", starts));
        Assert.IsFalse(DictionaryWordSegmenter.Shared.TryFindWords("日本", UnicodeScript.Han, "ja", starts));
        Assert.IsTrue(DictionaryWordSegmenter.Shared.TryFindWords("", UnicodeScript.Thai, null, []));
        CollectionAssert.AreEqual(new bool[4], starts);
    }

    [TestMethod]
    public void TooFewValues_Throw()
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(() => DictionaryWordSegmenter.Shared.TryFindWords("แมว", UnicodeScript.Thai, null, new bool[2]));
        Assert.AreEqual("isWordStart", exception.ParamName);
    }

    [TestMethod]
    public void DirtyBuffer_IsCleared_AndTailStays()
    {
        const string first = "แมวกินปลา";
        const string second = "แมว";
        var buffer = new bool[first.Length + 3];
        buffer.AsSpan().Fill(true);
        buffer[^2] = false;

        var expectedFirst = new bool[first.Length];
        Assert.IsTrue(DictionaryWordSegmenter.Shared.TryFindWords(first, UnicodeScript.Thai, null, expectedFirst));
        Assert.IsTrue(DictionaryWordSegmenter.Shared.TryFindWords(first, UnicodeScript.Thai, null, buffer));
        CollectionAssert.AreEqual(expectedFirst, buffer[..first.Length]);
        CollectionAssert.AreEqual(new[] { true, false, true }, buffer[first.Length..]);

        var expectedSecond = new bool[second.Length];
        Assert.IsTrue(DictionaryWordSegmenter.Shared.TryFindWords(second, UnicodeScript.Thai, null, expectedSecond));
        var tailBefore = buffer[second.Length..].ToArray();
        Assert.IsTrue(DictionaryWordSegmenter.Shared.TryFindWords(second, UnicodeScript.Thai, null, buffer));
        CollectionAssert.AreEqual(expectedSecond, buffer[..second.Length]);
        CollectionAssert.AreEqual(tailBefore, buffer[second.Length..]);
    }

    /// <summary>The library goes through a graph. Here are sets of words.</summary>
    [TestMethod]
    public void RandomTexts_AreDividedAsBySets()
    {
        var random = new Random(15);
        foreach (var (script, name, firstLetter, _) in WordData.Lists)
        {
            var words = WordData.Get(script).Words;
            var reference = new Reference(words);
            for (var i = 0; i < 400; i++)
            {
                var text = CreateText(random, words, firstLetter, length: i % 20 == 0 ? random.Next(1000, 5000) : random.Next(1, 200));
                Assert.AreEqual(reference.Divide(text), Divide(script, text), $"{name}, text {i}");
            }
        }
    }

    [TestMethod]
    public void AnyText_IsDivided()
    {
        // Letters of other scripts, halves of pairs, and marks without a letter
        var random = new Random(16);
        for (var i = 0; i < 2000; i++)
        {
            var text = new char[random.Next(0, 300)];
            foreach (ref var letter in text.AsSpan())
            {
                letter = random.Next(4) switch { 0 => (char)random.Next(0x10000), 1 => (char)random.Next(0x0E00, 0x0F00), 2 => (char)random.Next(0x1000, 0x10A0), _ => (char)random.Next(0x1780, 0x1800) };
            }
            foreach (var (script, _, _, _) in WordData.Lists)
            {
                Assert.IsTrue(DictionaryWordSegmenter.Shared.TryFindWords(text, script, null, new bool[text.Length]));
            }
        }
    }

    [TestMethod]
    public void ALongText_TakesTimeByItsLength()
    {
        const double MaximumTime = 2; // Seconds. It takes about 0.05.

        // One letter, one word, and one letter with very many marks
        foreach (var text in new[] { new string('ก', 1 << 20), string.Concat(Enumerable.Repeat("กรรมการ", 1 << 17)), "ก" + new string('\u0E48', 1 << 20) })
        {
            var starts = new bool[text.Length];
            var time = LeastTime.Of(MaximumTime, () => DictionaryWordSegmenter.Shared.TryFindWords(text, UnicodeScript.Thai, null, starts));
            Assert.IsLessThan(MaximumTime, time, $"{text[..7]}: {time} s");
        }
    }

    [TestMethod]
    public void FindingWords_AllocatesNothing() => NewThread.Run(static () =>
    {
        var text = string.Concat(Enumerable.Repeat("เราต้องการซื้อตั๋วไปกรุงเทพ", 100));
        var starts = new bool[text.Length];
        DictionaryWordSegmenter.Shared.TryFindWords(text, UnicodeScript.Thai, null, starts);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10; i++)
        {
            DictionaryWordSegmenter.Shared.TryFindWords(text, UnicodeScript.Thai, "th", starts);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    });

    [TestMethod]
    public void GetWordOfALayout_FindsTheSameWords()
    {
        const string Text = "one \u0E40\u0E23\u0E32|\u0E15\u0E49\u0E2D\u0E07\u0E01\u0E32\u0E23|\u0E0B\u0E37\u0E49\u0E2D two\n\u0E15\u0E31\u0E4B\u0E27|\u0E44\u0E1B, e\u0301te\u0301";
        var text = Text.Replace("|", "");
        var style = new TextStyle(new Font(FontFace.Load(TestFonts.GetPath(TestFonts.Thai)), 16));
        var layout = TextLayout.Create(text, style, new TextLayoutOptions { MaxWidth = 20, Segmenter = DictionaryWordSegmenter.Shared });
        var words = new TextBoundaries[text.Length + 1];
        TextAnalysis.GetBoundaries(text, TextBoundaries.Word, new LineBreakOptions { Segmenter = DictionaryWordSegmenter.Shared }, words);
        for (int start = 0, end; start < text.Length; start = end)
        {
            end = start + 1;
            while ((words[end] & TextBoundaries.Word) == 0)
            {
                end++;
            }
            for (var i = start; i < end; i++)
            {
                Assert.AreEqual(new TextRange(start, end), layout.GetWord(i), $"{i}");
            }
        }
        Assert.AreEqual("\u0E15\u0E49\u0E2D\u0E07\u0E01\u0E32\u0E23", text[layout.GetWord(9).Start..layout.GetWord(9).End]);
        Assert.AreEqual(new TextRange(9, 10), TextLayout.Create(text, style, TextLayoutOptions.Default).GetWord(9), "Without the dictionary, a letter is a word.");
    }

    [TestMethod]
    public void LinesOfALayout_EndBetweenWords()
    {
        const string Text = "เรา|ต้องการ|ซื้อ|ตั๋ว|ไป|กรุงเทพ|และ|กิน|อาหาร|ไทย";
        var places = GetPlaces(Text);
        using var builder = new TextLayoutBuilder();
        var style = new TextStyle(new Font(FontFace.Load(TestFonts.GetPath(TestFonts.Thai)), 16), Colors.Black);
        foreach (var width in new[] { 40.0, 60, 90, 130 })
        {
            var layout = builder.Clear().Append(Text.Replace("|", ""), style).Build(new TextLayoutOptions { MaxWidth = width, Wrapping = TextWrapping.WrapWholeWords, Segmenter = DictionaryWordSegmenter.Shared });
            Assert.IsGreaterThan(1, layout.Lines.Length);
            foreach (var line in layout.Lines)
            {
                Assert.IsTrue(line.Range.End == Text.Replace("|", "").Length || places.Contains(line.Range.End), $"{width}: {line.Range}");
            }
        }
    }

    private static HashSet<int> GetPlaces(string words) => words.Split('|').Aggregate((Places: new HashSet<int>(), End: 0), (sum, word) => (sum.Places.Append(sum.End + word.Length).ToHashSet(), sum.End + word.Length)).Places;

    private static string CreateText(Random random, List<string> words, char firstLetter, int length)
    {
        var text = new StringBuilder();
        while (text.Length < length)
        {
            switch (random.Next(12))
            {
                case 0:
                    text.Append((char)(firstLetter + random.Next(0x80)));
                    break;
                case 1:
                    var word = words[random.Next(words.Count)];
                    text.Append(word.AsSpan(0, random.Next(word.Length)));
                    break;
                default:
                    text.Append(words[random.Next(words.Count)]);
                    break;
            }
        }
        return text.ToString();
    }

    private static string Divide(UnicodeScript script, string text)
    {
        var starts = new bool[text.Length];
        Assert.IsTrue(DictionaryWordSegmenter.Shared.TryFindWords(text, script, null, starts));
        return Join(text, starts);
    }

    private static string Join(string text, bool[] starts)
    {
        var result = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            result.Append(i > 0 && starts[i] ? "|" : "").Append(text[i]);
        }
        return result.ToString();
    }

    /// <summary>The same rules without any care for speed.</summary>
    private sealed class Reference(List<string> words)
    {
        private readonly HashSet<string> _words = [.. words];
        private readonly int _longest = words.Max(word => word.Length);

        public string Divide(string text)
        {
            var length = text.Length;
            var canStart = new bool[length + 1];
            canStart[0] = canStart[length] = true;
            for (var i = 1; i < length; i++)
            {
                canStart[i] = CanStart(text, i);
            }

            // The number of unknown letters and of words from each place to the end
            var best = new (int Unknown, int Words, int Next, bool IsWord)[length + 1];
            var sorted = text.Replace("\u103A\u1037", "\u1037\u103A");
            for (var start = length - 1; start >= 0; start--)
            {
                if (!canStart[start])
                {
                    continue;
                }
                var next = Array.IndexOf(canStart, true, start + 1);
                best[start] = (best[next].Unknown + 1, best[next].Words, next, false);
                for (var end = start + 1; end <= Math.Min(length, start + _longest); end++)
                {
                    if (canStart[end] && _words.Contains(sorted[start..end]) && (best[end].Unknown, best[end].Words + 1).CompareTo((best[start].Unknown, best[start].Words)) <= 0)
                    {
                        best[start] = (best[end].Unknown, best[end].Words + 1, end, true);
                    }
                }
            }

            var starts = new bool[length];
            var unknown = new List<int>();
            for (var place = 0; place < length; place = best[place].Next)
            {
                if (best[place].IsWord || "ฯๆຯໆៗ".Contains(text[place]))
                {
                    AddUnknown();
                    starts[place] = best[place].IsWord;
                }
                else
                {
                    unknown.Add(place);
                }
            }
            AddUnknown();
            return Join(text, starts);

            void AddUnknown()
            {
                foreach (var place in unknown.Count switch { 1 => [], <= 12 => unknown.Take(1), _ => unknown })
                {
                    starts[place] = true;
                }
                unknown.Clear();
            }
        }

        private static bool CanStart(string text, int index)
        {
            var rest = text[(index + 1)..];
            return char.GetUnicodeCategory(text[index]) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.Format)
                && !"ะาำๅະາຳ\u0EC5".Contains(text[index]) && !"เแโใไເແໂໃໄ\u17D2\u1039".Contains(text[index - 1])
                && !(rest.StartsWith('\u0E4C') || rest.StartsWith('\u0ECC') || rest.StartsWith('\u1039') || rest.StartsWith('\u103A') || rest.StartsWith("\u1037\u103A", StringComparison.Ordinal));
        }
    }
}
