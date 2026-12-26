using System.Text;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests.Unicode;

/// <summary>Clusters, words and sentences (UAX #29), and lines (UAX #14).</summary>
[TestClass]
public sealed class BoundaryTests
{
    [TestMethod]
    [DataRow("GraphemeBreakTest.txt", 853)]
    [DataRow("WordBreakTest.txt", 1944)]
    [DataRow("SentenceBreakTest.txt", 512)]
    [DataRow("LineBreakTest.txt", 19346)]
    public void Boundaries_AreThoseOfUnicode(string file, int expectedCount)
    {
        var count = 0;
        var failures = new List<string>();
        foreach (var (line, text, expected) in UnicodeTestFile.ReadBoundaryTests(file))
        {
            count++;
            var boundaries = Find(text, breakBetweenClusters: false);
            var actual = UnicodeTestFile.GetPlaces(boundaries, file[0] switch { 'G' => TextBoundaries.Character, 'W' => TextBoundaries.Word, 'S' => TextBoundaries.Sentence, _ => TextBoundaries.Line });
            if (!expected.SequenceEqual(actual))
            {
                failures.Add($"{line} but found {string.Join(' ', actual)}");
            }
        }
        Assert.IsEmpty(failures, string.Join('\n', failures.Take(20)));
        Assert.AreEqual(expectedCount, count);
    }

    [TestMethod]
    public void Lines_EndAtTheSamePlaces_WhenPlainTextIsLonger()
    {
        // Plain text has a loop of its own, but the texts of Unicode are too short for it. With more letters, ideographs and spaces in a row,
        // the rules give the same places, and one more between two ideographs.
        var random = new Random(1);
        var failures = new List<string>();
        foreach (var (line, text, expected) in UnicodeTestFile.ReadBoundaryTests("LineBreakTest.txt"))
        {
            var longer = new StringBuilder();
            var places = new List<int>();
            for (var i = 0; i < text.Length;)
            {
                if (expected.Contains(i))
                {
                    places.Add(longer.Length);
                }
                var character = text.Substring(i, char.IsSurrogatePair(text, i) ? 2 : 1);
                var lineBreak = UnicodeTestFile.GetProperties(character)[0].LineBreak;
                var count = lineBreak is LineBreakClass.AL or LineBreakClass.HL or LineBreakClass.ID or LineBreakClass.SP ? random.Next(1, 12) : 1;
                for (var copy = 0; copy < count; copy++)
                {
                    if (copy > 0 && lineBreak == LineBreakClass.ID)
                    {
                        places.Add(longer.Length);
                    }
                    longer.Append(character);
                }
                i += character.Length;
            }
            places.Add(longer.Length);

            var actual = UnicodeTestFile.GetPlaces(Find(longer.ToString(), breakBetweenClusters: false), TextBoundaries.Line);
            if (!places.SequenceEqual(actual))
            {
                failures.Add($"{line} as {longer}: expected {string.Join(' ', places)} but found {string.Join(' ', actual)}");
            }
        }
        Assert.IsEmpty(failures, string.Join('\n', failures.Take(20)));
    }

    [TestMethod]
    // A number goes on over periods, but not over letters or ideographs.
    [DataRow("1.......%", "9")]
    [DataRow("1.漢漢漢漢漢漢.%", "2 3 4 5 6 7 9 10")]
    // A period after a space belongs to the number that follows, or else to what is before the space.
    [DataRow("letters .5", "8 10")]
    [DataRow("letters . letters", "10 17")]
    [DataRow("letters , letters", "10 17")]
    // What is before or after the plain text keeps its rules.
    [DataRow("(letters and) letters", "9 14 21")]
    [DataRow("letters (and letters)", "8 13 21")]
    [DataRow("漢漢漢漢漢\u0308漢", "1 2 3 4 6 7")]
    [DataRow("letters \u0308letters", "8 16")]
    [DataRow("אאאאאא-a", "8")]
    public void Lines_EndAroundPlainText(string text, string expected) =>
        Assert.AreEqual(expected, string.Join(' ', UnicodeTestFile.GetPlaces(Find(text), TextBoundaries.Line)));

    [TestMethod]
    [DataRow("a\nb", 2)]
    [DataRow("a\r\nb", 3)]
    [DataRow("a\u2028b", 2)]
    [DataRow("a\u2029b", 2)]
    [DataRow("a\u0085b", 2)]
    [DataRow("a\u000Bb", 2)]
    [DataRow("a\u000Cb", 2)]
    public void Lines_EndAfterNewLines(string text, int expected) =>
        CollectionAssert.AreEqual(new[] { expected, text.Length }, UnicodeTestFile.GetPlaces(Find(text), TextBoundaries.MandatoryLine));

    [TestMethod]
    // Thai: a line can end between the clusters, but not after a vowel that is written before its consonant, and not before a mark
    [DataRow("กขค", "1 2 3")]
    [DataRow("เกม", "2 3")]
    [DataRow("ที่นี่", "3 6")]
    [DataRow("น้ำ", "3")]
    [DataRow("กaข", "3")]
    [DataRow("ก\u200Dข", "3")]
    [DataRow("ก ข", "2 3")]
    // Khmer: the sign coeng joins two consonants to one cluster
    [DataRow("ខ្មែរ", "4 5")]
    public void Lines_EndBetweenClusters_WithoutDictionary(string text, string expected)
    {
        Assert.AreEqual(expected, string.Join(' ', UnicodeTestFile.GetPlaces(Find(text), TextBoundaries.Line)));
        var spaces = text.Contains(' ') ? expected : $"{text.Length}";
        Assert.AreEqual(spaces, string.Join(' ', UnicodeTestFile.GetPlaces(Find(text, breakBetweenClusters: false), TextBoundaries.Line)));
    }

    [TestMethod]
    public void EmptyText_HasNoBoundary() => Assert.AreEqual(TextBoundaries.None, Find("").Single());

    [TestMethod]
    public void Boundaries_AreNeverInsideOfASurrogatePair()
    {
        // The same classes in pairs of units: the tests of Unicode have few of them.
        var text = string.Concat(Enumerable.Repeat("\U0001F1E6\U0001F1E7\U0001F600\U0001F3FD\U000E0001\U00010000\U0001D7CE\U0001D167\U00020000\U00011133", 3));
        var random = new Random(1);
        for (var round = 0; round < 2000; round++)
        {
            var runes = text.EnumerateRunes().ToArray();
            random.Shuffle(runes);
            var shuffled = string.Concat(runes);
            var boundaries = Find(shuffled);
            for (var i = 1; i < shuffled.Length; i += 2)
            {
                Assert.AreEqual(TextBoundaries.None, boundaries[i], shuffled);
            }
        }
    }

    [TestMethod]
    // Rules look ahead over marks, spaces and punctuation: a long row of them must not be read again for each character.
    [DataRow("a\u0300")]
    [DataRow("\u0300")]
    [DataRow("a'\u00AD")]
    [DataRow("\u05D0\"\u0300")]
    [DataRow("1,\u0300")]
    [DataRow("\u201D\u0300")]
    [DataRow("\u200B ")]
    [DataRow("\U0001F1E6")]
    [DataRow("$(")]
    [DataRow("\u200D\U0001F600")]
    [DataRow(".) ")]
    public void Boundaries_NeedTimeForTheLengthOnly(string part)
    {
        const int Length = 1 << 20;
        var texts = new[] { string.Concat(Enumerable.Repeat(part, Length / part.Length)), part + new string(part[^1], Length) };
        foreach (var text in texts)
        {
            Assert.IsLessThan(5.0, LeastTime.Of(5.0, () => Find(text)));
        }
    }

    private static TextBoundaries[] Find(string text, bool breakBetweenClusters = true)
    {
        var properties = UnicodeTestFile.GetProperties(text);
        var boundaries = new TextBoundaries[text.Length + 1];
        ClusterBreaker.Find(properties, boundaries);
        WordBreaker.Find(properties, boundaries);
        SentenceBreaker.Find(properties, boundaries);
        LineBreaker.Find(properties, boundaries, breakBetweenClusters);
        return boundaries;
    }
}
