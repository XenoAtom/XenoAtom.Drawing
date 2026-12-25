using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Matching;

namespace XenoAtom.Drawing.Text.Tests.Matching;

[TestClass]
public sealed class StyleMatcherTests
{
    private static readonly byte[] s_font = File.ReadAllBytes(TestFonts.GetPath(TestFonts.Thai));

    // The order of CSS Fonts 4: 400 to 500 look up to 500 first, then below, then above. Less than 400 looks below first, more than 500 above.
    [TestMethod]
    [DataRow(400, "400 500 300 100 600 900")]
    [DataRow(450, "500 400 300 100 600 900")]
    [DataRow(500, "500 400 300 100 600 900")]
    [DataRow(350, "300 100 400 500 600 900")]
    [DataRow(200, "100 300 400 500 600 900")]
    [DataRow(1, "100 300 400 500 600 900")]
    [DataRow(501, "600 900 500 400 300 100")]
    [DataRow(700, "900 600 500 400 300 100")]
    [DataRow(1000, "900 600 500 400 300 100")]
    public void Find_TakesTheNearestWeight(int weight, string expected)
    {
        var fonts = new[] { 900, 100, 500, 300, 600, 400 }.Select(value => Create(value)).ToList();
        Assert.AreEqual(expected, string.Join(' ', TakeAll(fonts, new FontStyle((FontWeight)weight)).Select(font => (int)font.Style.Weight)));
    }

    // Up to the normal width, the narrower ones go first, above it the wider ones.
    [TestMethod]
    [DataRow(100.0, "100 75 50 125 200")]
    [DataRow(80.0, "75 50 100 125 200")]
    [DataRow(110.0, "125 200 100 75 50")]
    [DataRow(1e300, "200 125 100 75 50")]
    [DataRow(1e-300, "50 75 100 125 200")]
    public void Find_TakesTheNearestWidth(double width, string expected)
    {
        var fonts = new[] { 9, 1, 5, 3, 7 }.Select(widthClass => Create(400, widthClass)).ToList();
        Assert.AreEqual(expected, string.Join(' ', TakeAll(fonts, new FontStyle(FontWeight.Regular, FontSlant.Upright, width)).Select(font => (int)font.Style.Width)));
    }

    [TestMethod]
    [DataRow(FontSlant.Upright, "Upright Oblique Italic")]
    [DataRow(FontSlant.Italic, "Italic Oblique Upright")]
    [DataRow(FontSlant.Oblique, "Oblique Italic Upright")]
    public void Find_TakesTheNearestSlant(FontSlant slant, string expected)
    {
        var fonts = new[] { FontSlant.Italic, FontSlant.Upright, FontSlant.Oblique }.Select(value => Create(400, 5, value)).ToList();
        Assert.AreEqual(expected, string.Join(' ', TakeAll(fonts, new FontStyle(FontWeight.Regular, slant)).Select(font => font.Style.Slant)));
    }

    [TestMethod]
    public void Find_MatchesTheSlantRangeBeforeTheWeight()
    {
        var shallow = Create(400, axes: [("slnt", -5, 0, 0)]);
        var exact = Create(700, axes: [("slnt", -14, 0, 0)]);
        var steeper = Create(400, axes: [("slnt", -20, -18, -16)]);
        var style = new FontStyle(FontWeight.Regular, FontSlant.Oblique);
        Assert.AreSame(exact, StyleMatcher.Find([shallow, steeper, exact], style));
        Assert.AreSame(steeper, StyleMatcher.Find([shallow, steeper], style));
        var fixedAngle = Create(400, slant: FontSlant.Oblique); // 12 degrees
        Assert.AreSame(exact, StyleMatcher.Find([fixedAngle, exact], style));
    }

    [TestMethod]
    public void Find_PrefersUprightToTheOppositeSlant()
    {
        var reverse = Create(400, axes: [("slnt", 5, 10, 20)]);
        var upright = Create(700);
        var italic = Create(400, slant: FontSlant.Italic);
        Assert.AreSame(upright, StyleMatcher.Find([reverse, upright], new FontStyle(FontWeight.Regular, FontSlant.Oblique)));
        Assert.AreSame(upright, StyleMatcher.Find([reverse, upright], new FontStyle(FontWeight.Regular, FontSlant.Italic)));
        Assert.AreSame(italic, StyleMatcher.Find([reverse, italic], default));
    }

    [TestMethod]
    public void Find_MatchesVeryWideAxes()
    {
        var first = Create(400, axes: [("wdth", 900, 1000, 1100)]);
        var other = Create(400, axes: [("wdth", 1500, 1700, 2000)]);
        Assert.AreSame(other, StyleMatcher.Find([first, other], new FontStyle(FontWeight.Regular, FontSlant.Upright, 1700)));
    }

    [TestMethod]
    public void Find_LooksAtTheWidthThenTheSlantThenTheWeight()
    {
        var narrow = Create(400, 3);
        var bold = Create(700);
        var italic = Create(400, 5, FontSlant.Italic);
        Assert.AreSame(bold, StyleMatcher.Find([narrow, italic, bold], default));
        Assert.AreSame(italic, StyleMatcher.Find([narrow, italic], default));
        Assert.AreSame(narrow, StyleMatcher.Find([bold, narrow, italic], new FontStyle(FontWeight.Bold, FontSlant.Italic, 75)));
        Assert.AreSame(italic, StyleMatcher.Find([bold, italic], new FontStyle(FontWeight.Bold, FontSlant.Italic)));
        Assert.IsNull(StyleMatcher.Find([], default));
    }

    [TestMethod]
    public void Find_TakesTheFirstOfTwoEqualFonts()
    {
        var (first, second) = (Create(400), Create(400));
        Assert.AreSame(first, StyleMatcher.Find([first, second], default));
        Assert.AreSame(second, StyleMatcher.Find([second, first], new FontStyle(FontWeight.Black)));
    }

    [TestMethod]
    public void Find_KnowsTheRangesOfAVariableFont()
    {
        var variable = Create(400, axes: [("wght", 300, 400, 600), ("wdth", 75, 100, 125)]);
        var bold = Create(700);
        Assert.AreSame(variable, StyleMatcher.Find([bold, variable], new FontStyle(FontWeight.SemiBold)));
        Assert.AreSame(bold, StyleMatcher.Find([bold, variable], new FontStyle((FontWeight)650)));
        Assert.AreSame(variable, StyleMatcher.Find([bold, variable], new FontStyle(FontWeight.Bold, FontSlant.Upright, 80)));
    }

    [TestMethod]
    [DataRow("slnt", FontSlant.Upright, 0.0)]
    [DataRow("slnt", FontSlant.Oblique, -10.0)]
    [DataRow("slnt", FontSlant.Italic, -10.0)]
    [DataRow("ital", FontSlant.Upright, 0.0)]
    [DataRow("ital", FontSlant.Oblique, 1.0)]
    [DataRow("ital", FontSlant.Italic, 1.0)]
    public void GetVariations_SetsAnAxisForTheSlant(string tag, FontSlant slant, double expected)
    {
        var entry = Create(400, axes: [tag == "slnt" ? (tag, -10, 0, 0) : (tag, 0, 0, 1)]);
        var variations = entry.GetVariations(entry.GetFace()!, new FontStyle(FontWeight.Regular, slant));
        Assert.AreEqual(1, variations.Length);
        Assert.AreEqual(new FontVariation(tag, expected), variations[0]);
    }

    [TestMethod]
    public void GetVariations_DistinguishesObliqueFromAnItalicFallback()
    {
        var entry = Create(400, axes: [("slnt", -20, 0, 0)]);
        var face = entry.GetFace()!;
        Assert.AreEqual(-14, entry.GetVariations(face, new FontStyle(FontWeight.Regular, FontSlant.Oblique))[0].Value);
        Assert.AreEqual(-11, entry.GetVariations(face, new FontStyle(FontWeight.Regular, FontSlant.Italic))[0].Value);
    }

    [TestMethod]
    public void GetVariations_LeavesOtherAxesAlone()
    {
        var entry = Create(400, axes: [("GRAD", 0, 0, 100), ("wght", 300, 400, 600), ("slnt", -10, 0, 0), ("ital", 0, 0, 1)]);
        var variations = entry.GetVariations(entry.GetFace()!, new FontStyle(FontWeight.Black, FontSlant.Italic));
        CollectionAssert.AreEquivalent(
            new[] { new FontVariation("wght", 600), new FontVariation("slnt", 0), new FontVariation("ital", 1) }, variations);
    }

    private static FontEntry Create(
        int weight, int widthClass = 5, FontSlant slant = FontSlant.Upright, (string Tag, int Minimum, int Default, int Maximum)[]? axes = null)
    {
        var data = FontBuilder.WithStyle(s_font, "Test", weight, widthClass, slant);
        return new FontEntry(FontFace.Load(axes is null ? data : FontBuilder.WithTable(data, "fvar", FontBuilder.CreateAxes(axes))), path: null);
    }

    /// <summary>Takes the best font, then the best one of the rest, until there is none.</summary>
    private static IEnumerable<FontEntry> TakeAll(List<FontEntry> fonts, FontStyle style)
    {
        while (StyleMatcher.Find(fonts.ToArray(), style) is { } font)
        {
            fonts.Remove(font);
            yield return font;
        }
    }
}
