using System.Globalization;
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
        Assert.AreEqual(expected, string.Join(' ', TakeAll(fonts, new FontStyle(FontWeight.Regular, FontSlant.Upright, width)).Select(font => (int)font.Style.WidthPercent)));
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

    // The order of CSS Fonts 4. I stands for the italic font. Letters that lean to the left are found as in a mirror, so the italic font is the last one.
    [TestMethod]
    [DataRow(90.0, "20 8 I 0 -8 -20")]
    [DataRow(14.0, "20 8 I 0 -8 -20")]
    [DataRow(11.0, "20 8 I 0 -8 -20")]
    [DataRow(10.9, "8 20 I 0 -8 -20")]
    [DataRow(8.0, "8 20 I 0 -8 -20")]
    [DataRow(5.0, "8 20 I 0 -8 -20")]
    [DataRow(0.0, "0 8 20 I -8 -20")]
    [DataRow(-5.0, "-8 -20 0 8 20 I")]
    [DataRow(-10.9, "-8 -20 0 8 20 I")]
    [DataRow(-11.0, "-20 -8 0 8 20 I")]
    [DataRow(-90.0, "-20 -8 0 8 20 I")]
    public void Find_TakesTheNearestAngle(double degrees, string expected)
        => Assert.AreEqual(expected, TakeAllAngles(FontStyle.CreateOblique(FontWeight.Regular, degrees)));

    [TestMethod]
    [DataRow(FontSlant.Upright, "0 8 20 I -8 -20")]
    [DataRow(FontSlant.Italic, "I 20 8 0 -8 -20")]
    [DataRow(FontSlant.Oblique, "20 8 I 0 -8 -20")]
    public void Find_TakesTheNearestAngle_ForASlant(FontSlant slant, string expected)
        => Assert.AreEqual(expected, TakeAllAngles(new FontStyle(FontWeight.Regular, slant)));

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
    public void FindBest_TakesAnyWidth()
    {
        Assert.AreEqual(1, Find(40_000, 32_768, 40_000));
        Assert.AreEqual(1, Find(1e300, 1000, 40_000), "The widest one is the nearest.");
        Assert.AreEqual(0, Find(1e299, 1e300, 1e301), "A wide one goes to a wider one first.");
        Assert.AreEqual(1, Find(1e-300, 60, 50), "The narrowest one is the nearest.");

        static int Find(double wanted, params double[] widths) =>
            FontStyleRange.FindBest([.. widths.Select(static width => new FontStyleRange(new FontStyle(FontWeight.Regular, FontSlant.Upright, width)))],
                new FontStyle(FontWeight.Regular, FontSlant.Upright, wanted));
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
        var variations = entry.GetFace()!.GetVariations(new FontStyle(FontWeight.Regular, slant));
        Assert.AreEqual(1, variations.Length);
        Assert.AreEqual(new FontVariation(tag, expected), variations[0]);
    }

    [TestMethod]
    public void GetVariations_DistinguishesObliqueFromAnItalicFallback()
    {
        var entry = Create(400, axes: [("slnt", -20, 0, 0)]);
        var face = entry.GetFace()!;
        Assert.AreEqual(-14, face.GetVariations(new FontStyle(FontWeight.Regular, FontSlant.Oblique))[0].Value);
        Assert.AreEqual(-11, face.GetVariations(new FontStyle(FontWeight.Regular, FontSlant.Italic))[0].Value);
    }

    // The axis counts the other way round: -20 leans to the right.
    [TestMethod]
    [DataRow(-20, 20, -10.0, 10.0)]
    [DataRow(-20, 20, 10.0, -10.0)]
    [DataRow(-20, 20, 0.0, 0.0)]
    [DataRow(-20, 20, 60.0, -20.0)]
    [DataRow(-20, 0, -10.0, 0.0)]
    [DataRow(5, 20, 14.0, 5.0)] // Only letters that lean to the left
    [DataRow(5, 20, 0.0, 5.0)]
    [DataRow(5, 20, -14.0, 14.0)]
    [DataRow(5, 20, -30.0, 20.0)]
    public void GetVariations_SetsTheAngle(int minimum, int maximum, double degrees, double expected)
    {
        foreach (var hasItalic in new[] { false, true })
        {
            var axis = ("slnt", minimum, minimum, maximum);
            var entry = Create(400, axes: hasItalic ? [axis, ("ital", 0, 0, 1)] : [axis]);
            var style = FontStyle.CreateOblique(FontWeight.Regular, degrees);
            var isItalic = hasItalic && minimum == 5 && degrees >= 0; // Before letters that lean the other way
            var variations = entry.GetFace()!.GetVariations(style).ToDictionary(variation => variation.Tag.ToString(), variation => variation.Value);
            Assert.AreEqual(isItalic ? 1 : 0, variations.GetValueOrDefault("ital"), $"{hasItalic}");
            if (!isItalic)
            {
                Assert.AreEqual(expected, variations["slnt"], $"{hasItalic}");
                Assert.AreEqual(-expected, new Font(entry.GetFace()!, 16, new FontOptions { Variations = [new("slnt", expected)] }).Style.ObliqueDegrees);
            }
        }
    }

    [TestMethod]
    public void GetVariations_LeavesOtherAxesAlone()
    {
        var entry = Create(400, axes: [("GRAD", 0, 0, 100), ("wght", 300, 400, 600), ("slnt", -10, 0, 0), ("ital", 0, 0, 1)]);
        var variations = entry.GetFace()!.GetVariations(new FontStyle(FontWeight.Black, FontSlant.Italic));
        CollectionAssert.AreEquivalent(
            new[] { new FontVariation("wght", 600), new FontVariation("slnt", 0), new FontVariation("ital", 1) }, variations);
    }

    [TestMethod]
    public void FindBest_WorksWithoutFiles()
    {
        // As a page gives them: a variable font, an italic one, and one for the condensed styles
        FontStyleRange[] styles =
        [
            new(new FontStyle(FontWeight.Black), new FontStyle(FontWeight.Thin)),
            new(new FontStyle(FontWeight.Regular, FontSlant.Italic)),
            new(new FontStyle(FontWeight.Regular, FontSlant.Upright, 75)),
        ];
        Assert.AreEqual(new FontStyle(FontWeight.Thin), styles[0].From, "The order of the two ends does not matter.");
        Assert.AreEqual(new FontStyle(FontWeight.Black), styles[0].To);
        Assert.AreEqual(0, FontStyleRange.FindBest(styles, new FontStyle(FontWeight.Bold)));
        Assert.AreEqual(1, FontStyleRange.FindBest(styles, new FontStyle(FontWeight.Bold, FontSlant.Italic)));
        Assert.AreEqual(2, FontStyleRange.FindBest(styles, new FontStyle(FontWeight.Bold, FontSlant.Italic, 60)));
        Assert.AreEqual(-1, FontStyleRange.FindBest([], default));
        Assert.AreEqual(0, FontStyleRange.FindBest([default, default], default));
    }

    [TestMethod]
    public void StyleRange_IsTheOneOfTheAxes()
    {
        Assert.AreEqual(default, new FontStyleRange(default));
        Assert.AreEqual("400 Upright 100%", default(FontStyleRange).ToString());
        Assert.AreEqual(new FontStyleRange(new FontStyle(FontWeight.Bold, FontSlant.Italic)), Create(700, slant: FontSlant.Italic).StyleRange);

        var variable = Create(400, axes: [("wght", 300, 400, 600), ("wdth", 75, 100, 125), ("slnt", -10, 0, 0)]).StyleRange;
        Assert.AreEqual(new FontStyleRange(new FontStyle((FontWeight)300, FontSlant.Upright, 75), FontStyle.CreateOblique((FontWeight)600, 10, 125)), variable);
        Assert.AreEqual("300 Upright 75% to 600 Oblique 10° 125%", variable.ToString());

        // Italic letters beside others
        var both = Create(400, axes: [("ital", 0, 0, 1)]).StyleRange;
        Assert.AreEqual(new FontStyleRange(new FontStyle(FontWeight.Regular, FontSlant.Italic), default), both);
        Assert.IsTrue(both.HasItalic);
        Assert.AreEqual(default, both.From);
        Assert.AreEqual(default, both.To);
        Assert.AreNotEqual(default, both);

        // Numbers that no style has
        var damaged = Create(400, axes: [("wght", -5, 400, 5000), ("wdth", -100, 0, 0), ("slnt", -500, 0, 500)]).StyleRange;
        Assert.AreEqual((1, 1000), ((int)damaged.From.Weight, (int)damaged.To.Weight));
        Assert.IsGreaterThan(0, damaged.From.WidthPercent);
        Assert.AreEqual((-90.0, 90.0), (damaged.From.ObliqueDegrees, damaged.To.ObliqueDegrees));
    }

    private static string TakeAllAngles(FontStyle style)
    {
        var fonts = new[] { 8, -20, 0, 20, -8 }.Select(degrees => Create(400, slant: degrees == 0 ? FontSlant.Upright : FontSlant.Oblique, degrees: degrees)).ToList();
        fonts.Insert(1, Create(400, slant: FontSlant.Italic));
        return string.Join(' ', TakeAll(fonts, style).Select(font => font.Style.Slant == FontSlant.Italic ? "I" : font.Style.ObliqueDegrees.ToString(CultureInfo.InvariantCulture)));
    }

    private static FontEntry Create(
        int weight, int widthClass = 5, FontSlant slant = FontSlant.Upright, (string Tag, int Minimum, int Default, int Maximum)[]? axes = null, double degrees = 12)
    {
        var data = FontBuilder.WithStyle(s_font, "Test", weight, widthClass, slant, degrees);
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
