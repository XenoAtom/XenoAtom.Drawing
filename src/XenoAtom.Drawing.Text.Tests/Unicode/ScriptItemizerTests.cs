using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests.Unicode;

/// <summary>Runs of one script (UAX #24).</summary>
[TestClass]
public sealed class ScriptItemizerTests
{
    [TestMethod]
    [DataRow("abc", "Latin:abc")]
    [DataRow("", "")]
    [DataRow("12, 3!", "Common:12, 3!")]
    // Characters without a script join the text before them, or the first script
    [DataRow("abc 12 где", "Latin:abc 12 |Cyrillic:где")]
    [DataRow("«12 где", "Cyrillic:«12 где")]
    [DataRow("a\uE000b", "Latin:a\uE000b")]
    // The example of the report: both brackets are Latin
    [DataRow("gamma (γ) is", "Latin:gamma (|Greek:γ|Latin:) is")]
    [DataRow("a [γ (г) γ] b", "Latin:a [|Greek:γ (|Cyrillic:г|Greek:) γ|Latin:] b")]
    [DataRow("(γ) a", "Greek:(γ) |Latin:a")]
    [DataRow("a γ) b", "Latin:a |Greek:γ) |Latin:b")]
    [DataRow("a (γ] b", "Latin:a (|Greek:γ] |Latin:b")]
    // A cluster is never cut, whatever its marks are
    [DataRow("a\u05B0b", "Latin:a\u05B0b")]
    [DataRow("\u25CC\u05B0", "Hebrew:\u25CC\u05B0")]
    [DataRow("e\u0301é", "Latin:e\u0301é")]
    // Characters of several scripts stay with each one of them, and with no other
    [DataRow("カー", "Katakana:カー")]
    [DataRow("ひー", "Hiragana:ひー")]
    [DataRow("aー", "Latin:a|Hiragana:ー")]
    [DataRow("漢字カー、ひ。", "Han:漢字|Katakana:カー、|Hiragana:ひ。")]
    [DataRow("क।", "Devanagari:क।")]
    [DataRow("ক।", "Bengali:ক।")]
    [DataRow("क। ক।", "Devanagari:क। |Bengali:ক।")]
    [DataRow("،ا", "Arabic:،ا")]
    // A digit of Devanagari is used by other scripts too, but alone it is Devanagari
    [DataRow("१२", "Devanagari:१२")]
    [DataRow("\U0001F600\U0001F3FD a", "Latin:\U0001F600\U0001F3FD a")]
    [DataRow("\U00010000\U0001F600\U00010380", "LinearB:\U00010000\U0001F600|Ugaritic:\U00010380")]
    public void Runs_HaveOneScript(string text, string expected) =>
        Assert.AreEqual(expected, string.Join('|', Find(text).Select(run => $"{run.Script}:{text[run.Start..run.End]}")));

    [TestMethod]
    public void Runs_CoverTheText()
    {
        var random = new Random(1);
        for (var round = 0; round < 20_000; round++)
        {
            var characters = random.GetItems<char>("aбγ1 (()[]ーカ漢،ا।क\u0301\u05B0\uD800\uDC00\uDF80\u200D", random.Next(1, 30));
            var position = 0;
            foreach (var run in Find(new string(characters)))
            {
                Assert.AreEqual(position, run.Start);
                Assert.IsGreaterThan(run.Start, run.End);
                position = run.End;
            }
            Assert.AreEqual(characters.Length, position);
        }
    }

    [TestMethod]
    [DataRow("(")]
    [DataRow("(a[б")]
    [DataRow("a\u0301")]
    [DataRow("aб")]
    [DataRow("।")]
    public void Runs_NeedTimeForTheLengthOnly(string part)
    {
        var text = string.Concat(Enumerable.Repeat(part, 1 << 20)) + new string(')', 1 << 20);
        Assert.IsLessThan(5.0, LeastTime.Of(5.0, () => Find(text)));
    }

    private static List<(int Start, int End, UnicodeScript Script)> Find(string text)
    {
        var properties = UnicodeTestFile.GetProperties(text);
        var boundaries = new TextBoundaries[text.Length + 1];
        ClusterBreaker.Find(properties, boundaries);
        var scripts = new UnicodeScript[text.Length];
        ScriptItemizer.Find(text, properties, boundaries, scripts);
        var runs = new List<(int Start, int End, UnicodeScript Script)>();
        for (int start = 0, end; start < text.Length; start = end)
        {
            var length = scripts.AsSpan(start).IndexOfAnyExcept(scripts[start]);
            end = length < 0 ? text.Length : start + length;
            runs.Add((start, end, scripts[start]));
        }
        return runs;
    }
}
