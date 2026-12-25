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
    public void SameText_IsFound()
    {
        using var shaper = new TextShaper();
        var shaped = shaper.Shape("Hello", 0, 5, s_latin, false, UnicodeScript.Latin, "en");
        Assert.AreSame(shaped, shaper.Shape("Hello", 0, 5, s_latin, false, UnicodeScript.Latin, "en"));
        Assert.AreSame(shaped, shaper.Shape("Hello", 0, 5, s_latin.WithSize(40), false, UnicodeScript.Latin, "en"), "The size does not change the glyphs.");
        Assert.AreSame(shaped, shaper.Shape("(Hello)", 1, 5, s_latin, false, UnicodeScript.Latin, "en"), "Letters of Latin do not join.");
        Assert.AreEqual(1, shaper.Cache.Count);
    }

    [TestMethod]
    public void EverythingThatChangesTheResult_IsInTheKey()
    {
        using var shaper = new TextShaper();
        var face = s_latin.Face;
        ShapedText[] results =
        [
            shaper.Shape("Hello", 0, 5, s_latin, false, UnicodeScript.Latin, null),
            shaper.Shape("Hello", 0, 5, s_latin, false, UnicodeScript.Latin, "ro"),
            shaper.Shape("Hello", 0, 5, s_latin, true, UnicodeScript.Latin, null),
            shaper.Shape("Hello", 0, 5, s_latin, false, UnicodeScript.Greek, null),
            shaper.Shape("Hello", 0, 5, s_arabic, false, UnicodeScript.Latin, null),
            shaper.Shape("Hello", 0, 5, new Font(face, 16, [new("wght", 500)], []), false, UnicodeScript.Latin, null),
            shaper.Shape("Hello", 0, 5, new Font(face, 16, [], [new("liga", 0)]), false, UnicodeScript.Latin, null),
            shaper.Shape("Hello", 0, 5, new Font(face, 16, [], [new("kern", 0)]), false, UnicodeScript.Latin, null),
            shaper.Shape("Hello", 0, 4, s_latin, false, UnicodeScript.Latin, null),
            shaper.Shape("hello", 0, 5, s_latin, false, UnicodeScript.Latin, null),
            shaper.Shape("\u0301a", 0, 2, s_latin, false, UnicodeScript.Latin, null),
            shaper.Shape("b\u0301a", 1, 2, s_latin, false, UnicodeScript.Latin, null),
            shaper.Shape("\u0628", 0, 1, s_arabic, true, UnicodeScript.Arabic, null),
            shaper.Shape("\u0628\u0628", 0, 1, s_arabic, true, UnicodeScript.Arabic, null),
            shaper.Shape("\u0628\u0628", 1, 1, s_arabic, true, UnicodeScript.Arabic, null),
            shaper.Shape("\u0628\u0628", 0, 2, s_arabic, true, UnicodeScript.Arabic, null),
        ];
        Assert.AreEqual(results.Length, results.Distinct().Count());
        Assert.AreEqual(results.Length, shaper.Cache.Count);
    }

    [TestMethod]
    public void Context_HasTheCharactersThatHarfBuzzReads()
    {
        // The letter joins the one before the five marks only when all of them are read. So the sixth character has no influence.
        using var shaper = new TextShaper();
        var near = "\u0628\u064E\u064E\u064E\u064E\u0628";
        var far = "\u0628\u064E\u064E\u064E\u064E\u064E\u0628";
        var alone = shaper.Shape("\u0628", 0, 1, s_arabic, true, UnicodeScript.Arabic, null).Width;
        Assert.AreNotEqual(alone, shaper.Shape(near, 5, 1, s_arabic, true, UnicodeScript.Arabic, null).Width);
        Assert.AreEqual(alone, shaper.Shape(far, 6, 1, s_arabic, true, UnicodeScript.Arabic, null).Width);
        Assert.AreNotEqual(alone, shaper.Shape(near, 0, 1, s_arabic, true, UnicodeScript.Arabic, null).Width);
        Assert.AreEqual(alone, shaper.Shape(far, 0, 1, s_arabic, true, UnicodeScript.Arabic, null).Width);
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

        ShapedText Shape(string text) => shaper.Shape(text, 0, text.Length, s_latin, false, UnicodeScript.Latin, null);
    }

    [TestMethod]
    public void Budget_DoesNotKeepAnIgnoredLanguage()
    {
        using var shaper = new TextShaper(4096);
        var plain = shaper.Shape("a", 0, 1, s_latin, false, UnicodeScript.Latin, null);
        Assert.AreSame(plain, shaper.Shape("a", 0, 1, s_latin, false, UnicodeScript.Latin, new string('a', 10_000)));

        Assert.AreEqual(1, shaper.Cache.Count);
    }

    [TestMethod]
    public void Budget_IncludesTheFeatures()
    {
        using var shaper = new TextShaper(4096);
        var features = Enumerable.Range(0, 64).Select(i => new FontFeature(FormattableString.Invariant($"ss{i:D2}"))).ToArray();
        var font = new Font(s_latin.Face, 16, [], features);
        shaper.Shape("a", 0, 1, font, false, UnicodeScript.Latin, null);
        Assert.AreEqual(0, shaper.Cache.Count, "The features alone take an eighth of the budget.");
    }

    [TestMethod]
    public void Budget_OfZero_KeepsNothing()
    {
        using var shaper = new TextShaper(0);
        Assert.AreNotSame(
            shaper.Shape("a", 0, 1, s_latin, false, UnicodeScript.Latin, null),
            shaper.Shape("a", 0, 1, s_latin, false, UnicodeScript.Latin, null));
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
