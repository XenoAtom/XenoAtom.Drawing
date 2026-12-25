using System.Diagnostics;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests.Unicode;

/// <summary>Clusters and words (UAX #29), and lines (UAX #14).</summary>
[TestClass]
public sealed class BoundaryTests
{
    [TestMethod]
    [DataRow("GraphemeBreakTest.txt", 853)]
    [DataRow("WordBreakTest.txt", 1944)]
    [DataRow("LineBreakTest.txt", 19346)]
    public void Boundaries_AreThoseOfUnicode(string file, int expectedCount)
    {
        var count = 0;
        var failures = new List<string>();
        foreach (var (line, text, expected) in UnicodeTestFile.ReadBoundaryTests(file))
        {
            count++;
            var boundaries = Find(text, breakBetweenClusters: false);
            var actual = UnicodeTestFile.GetPlaces(boundaries, file[0] switch { 'G' => TextBoundaries.Cluster, 'W' => TextBoundaries.Word, _ => TextBoundaries.Line });
            if (!expected.SequenceEqual(actual))
            {
                failures.Add($"{line} but found {string.Join(' ', actual)}");
            }
        }
        Assert.IsEmpty(failures, string.Join('\n', failures.Take(20)));
        Assert.AreEqual(expectedCount, count);
    }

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
    public void Boundaries_NeedTimeForTheLengthOnly(string part)
    {
        const int Length = 1 << 20;
        var texts = new[] { string.Concat(Enumerable.Repeat(part, Length / part.Length)), part + new string(part[^1], Length) };
        foreach (var text in texts)
        {
            var watch = Stopwatch.StartNew();
            Find(text);
            Assert.IsLessThan(5.0, watch.Elapsed.TotalSeconds);
        }
    }

    private static TextBoundaries[] Find(string text, bool breakBetweenClusters = true)
    {
        var properties = UnicodeTestFile.GetProperties(text);
        var boundaries = new TextBoundaries[text.Length + 1];
        ClusterBreaker.Find(properties, boundaries);
        WordBreaker.Find(properties, boundaries);
        LineBreaker.Find(properties, boundaries, breakBetweenClusters);
        return boundaries;
    }
}
