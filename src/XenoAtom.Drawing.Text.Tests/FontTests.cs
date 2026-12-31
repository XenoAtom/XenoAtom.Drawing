using System.Buffers.Binary;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Text.Tests;

[TestClass]
public sealed class FontTests
{
    private static readonly FontFace s_latin = FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans));

    [TestMethod]
    public void Metrics_CanBeCompared()
    {
        var metrics = new Font(s_latin, 12).Metrics;
        var same = new Font(s_latin, 12).Metrics;
        Assert.IsTrue(AreEqual()); // The first comparison of the program creates an object that all others use
        var before = GC.GetAllocatedBytesForCurrentThread();
        var areEqual = AreEqual();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.IsTrue(areEqual);
        Assert.AreNotEqual(new Font(s_latin, 13).Metrics, metrics);

        bool AreEqual() => metrics.Equals(same) && metrics == same && metrics.GetHashCode() == same.GetHashCode();
    }

    [TestMethod]
    public void GlyphSource_IsSharedByAllSizes()
    {
        var font = new Font(s_latin, 12);
        Assert.AreSame(font.GlyphSource, font.WithSize(20).GlyphSource);
        Assert.AreSame(font.GlyphSource, new Font(s_latin, 12, new FontOptions { Features = [new("tnum")] }).GlyphSource);
        Assert.AreNotSame(font.GlyphSource, new Font(s_latin, 12, new FontOptions { Variations = [new("wght", 700)] }).GlyphSource);
        Assert.AreSame(font.GlyphSource, TextLayout.Create("a", new TextStyle(font)).Runs[0].Glyphs!.Source);
    }

    [TestMethod]
    public void Metrics_HaveTheUnitOfTheSize()
    {
        // From hb-info, in units of 1/1000
        var metrics = new Font(s_latin, 1000).Metrics;
        Assert.AreEqual(1069, metrics.Ascent, 1e-9);
        Assert.AreEqual(293, metrics.Descent, 1e-9);
        Assert.AreEqual(0, metrics.LineGap);
        Assert.AreEqual(1362, metrics.LineHeight, 1e-9);
        Assert.AreEqual(536, metrics.XHeight, 1e-9);
        Assert.AreEqual(714, metrics.CapHeight, 1e-9);
        Assert.AreEqual(100, metrics.UnderlinePosition, 1e-9);
        Assert.AreEqual(50, metrics.UnderlineThickness, 1e-9);
        Assert.AreEqual(322, metrics.StrikethroughPosition, 1e-9);
        Assert.AreEqual(50, metrics.StrikethroughThickness, 1e-9);
        Assert.AreEqual((600, 75, 600, 350), (metrics.SubscriptSize, metrics.SubscriptPosition, metrics.SuperscriptSize, metrics.SuperscriptPosition));

        Assert.AreEqual(5.36, new Font(s_latin, 10).Metrics.XHeight, 1e-9);
        Assert.AreEqual(553, new Font(s_latin, 1000, new FontOptions { Variations = [new("wght", 900)] }).Metrics.XHeight, 1e-9, "A bold font has higher small letters.");
    }

    [TestMethod]
    public void SubAndSuperscript_WithoutNumbers_HaveTheUsualOnes()
    {
        // The place of the four numbers in the table, which some fonts fill with zeros
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        var table = FontBuilder.ReadTables(data)["OS/2"];
        table.AsSpan(10, 16).Clear();
        foreach (var font in new[] { FontBuilder.WithTable(data, "OS/2", table), FontBuilder.WithoutTables(data, "OS/2") })
        {
            var metrics = new Font(FontFace.Load(font), 100).Metrics;
            Assert.AreEqual(65, metrics.SubscriptSize, 1e-9);
            Assert.AreEqual(15, metrics.SubscriptPosition, 1e-9);
            Assert.AreEqual(65, metrics.SuperscriptSize, 1e-9);
            Assert.AreEqual(35, metrics.SuperscriptPosition, 1e-9);
        }
    }

    [TestMethod]
    public void Overrides_ChangeTheLinesAndNotTheGlyphs()
    {
        var font = new Font(s_latin, 20);
        var changed = new Font(s_latin, 20, new FontOptions { AscentOverrideEm = 1, DescentOverrideEm = 0.5, LineGapOverrideEm = 0.25 });
        Assert.AreSame(font.GlyphSource, changed.GlyphSource);
        Assert.AreEqual((20, 10, 5, 35), (changed.Metrics.Ascent, changed.Metrics.Descent, changed.Metrics.LineGap, changed.Metrics.LineHeight));
        Assert.AreEqual(font.Metrics.XHeight, changed.Metrics.XHeight);
        Assert.AreEqual(font.VerticalMetrics, changed.VerticalMetrics);
        Assert.AreEqual(17.5, changed.WithSize(10).Metrics.LineHeight);

        // Each one alone, also with 0
        Assert.AreEqual(font.Metrics with { Ascent = 0 }, new Font(s_latin, 20, new FontOptions { AscentOverrideEm = 0 }).Metrics);
        Assert.AreEqual(font.Metrics with { Descent = 0 }, new Font(s_latin, 20, new FontOptions { DescentOverrideEm = 0 }).Metrics);
        Assert.AreEqual(font.Metrics with { LineGap = 20 }, new Font(s_latin, 20, new FontOptions { LineGapOverrideEm = 1 }).Metrics);

        var layout = TextLayout.Create("a\nb", new TextStyle(changed));
        Assert.AreEqual(70, layout.Height, 1e-9);
        Assert.AreEqual(35, layout.Lines[1].Baseline - layout.Lines[0].Baseline, 1e-9);
        Assert.AreEqual(22.5, layout.Lines[0].Baseline, 1e-9, "Half of the gap is above the line.");

        foreach (var value in new[] { -0.001, double.NaN, double.PositiveInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontOptions { AscentOverrideEm = value });
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontOptions { DescentOverrideEm = value });
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontOptions { LineGapOverrideEm = value });
        }
    }

    [TestMethod]
    public void VerticalMetrics_CountFromTheMiddleOfTheLine()
    {
        var japanese = File.ReadAllBytes(TestFonts.GetPath(TestFonts.Japanese));
        var half = new FontVerticalMetrics { Ascent = 10, Descent = 10 };
        Assert.AreEqual(half, new Font(FontFace.Load(japanese), 20).VerticalMetrics);
        Assert.AreEqual(half, new Font(FontFace.Load(FontBuilder.WithoutTables(japanese, "vhea")), 20).VerticalMetrics);
        Assert.AreEqual(half, new Font(s_latin, 20).VerticalMetrics, "A font for horizontal text has none.");
        Assert.AreEqual(20, half.LineHeight);

        // With other numbers: 600 and -300 of 1000, and a gap of 100
        var table = FontBuilder.ReadTables(japanese)["vhea"];
        BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(4), 600);
        BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(6), -300);
        BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(8), 100);
        var metrics = new Font(FontFace.Load(FontBuilder.WithTable(japanese, "vhea", table)), 1000).VerticalMetrics;
        Assert.AreEqual((600, 300, 100, 1000), (metrics.Ascent, metrics.Descent, metrics.LineGap, metrics.LineHeight));
        Assert.AreEqual(default, new Font(s_latin, 0).VerticalMetrics);
    }

    [TestMethod]
    public void GetBaseline_TakesTheNumbersOfTheFont()
    {
        // From the table BASE of the font, for all scripts: icfb -78, icft 838, ideo -120
        var font = new Font(FontFace.Load(TestFonts.GetPath(TestFonts.Japanese)), 1000);
        foreach (var script in new[] { UnicodeScript.Common, UnicodeScript.Han, UnicodeScript.Latin, UnicodeScript.Thai })
        {
            Assert.AreEqual(0, font.GetBaseline(FontBaseline.Alphabetic, script));
            Assert.AreEqual(-78, font.GetBaseline(FontBaseline.IdeographicInkBottom, script), 1e-9);
            Assert.AreEqual(838, font.GetBaseline(FontBaseline.IdeographicInkTop, script), 1e-9);
            Assert.AreEqual(-120, font.GetBaseline(FontBaseline.IdeographicBottom, script), 1e-9);
            Assert.AreEqual(880, font.GetBaseline(FontBaseline.IdeographicTop, script), 1e-9);
            Assert.AreEqual(380, font.GetBaseline(FontBaseline.IdeographicCenter, script), 1e-9);
        }
        Assert.AreEqual(-1.2, font.WithSize(10).GetBaseline(FontBaseline.IdeographicBottom, UnicodeScript.Han), 1e-9);
    }

    [TestMethod]
    public void GetBaseline_WithoutNumbers_FindsAPlace()
    {
        var font = new Font(s_latin, 100);
        foreach (var baseline in Enum.GetValues<FontBaseline>())
        {
            foreach (var script in Enum.GetValues<UnicodeScript>())
            {
                Assert.IsTrue(Math.Abs(font.GetBaseline(baseline, script)) <= 150, $"{baseline}, {script}");
            }
        }

        // The signs stand around the middle of the small letters. Without the square of a Chinese character, the edges of the line take its place, as in CSS.
        Assert.AreEqual(font.Metrics.XHeight / 2, font.GetBaseline(FontBaseline.Mathematical, UnicodeScript.Common), 10);
        var (bottom, top) = (font.GetBaseline(FontBaseline.IdeographicBottom, UnicodeScript.Common), font.GetBaseline(FontBaseline.IdeographicTop, UnicodeScript.Common));
        Assert.AreEqual((-font.Metrics.Descent, font.Metrics.Ascent), (bottom, top));
        Assert.AreEqual((bottom + top) / 2, font.GetBaseline(FontBaseline.IdeographicCenter, UnicodeScript.Common), 0.01);
        Assert.IsTrue(font.GetBaseline(FontBaseline.Hanging, UnicodeScript.Devanagari) is > 40 and < 100);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => font.GetBaseline((FontBaseline)8, UnicodeScript.Common));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => font.GetBaseline((FontBaseline)(-1), UnicodeScript.Common));
    }

    [TestMethod]
    public void Style_IsThatOfTheAxes()
    {
        Assert.AreEqual(default, new Font(s_latin, 12).Style);
        var font = new Font(s_latin, 12, new FontOptions { Variations = [new("wght", 650), new("wdth", 80)] });
        Assert.AreEqual(new FontStyle((FontWeight)650, FontSlant.Upright, 80), font.Style);
        Assert.AreEqual(font.Style, font.WithSize(30).Style);
        Assert.AreEqual(default, font.Face.Style);
    }

    [TestMethod]
    public void Fonts_WithTheSameMeaning_AreEqual()
    {
        var font = new Font(s_latin, 14, new FontOptions { Variations = [new("wght", 650), new("wdth", 80)], Features = [new("liga", 0), new("tnum")] });
        var other = new Font(s_latin, 14, new FontOptions { Variations = [new("wdth", 80), new("wght", 300), new("wght", 650)], Features = [new("tnum"), new("liga"), new("liga", 0)] });
        Assert.AreEqual(font, other);
        Assert.IsTrue(font == other);
        Assert.AreEqual(font.GetHashCode(), other.GetHashCode());
        Assert.AreSame(font.Instance, other.Instance);
        CollectionAssert.AreEqual(new FontVariation[] { new("wdth", 80), new("wght", 650) }, other.Options.Variations.ToArray());
        CollectionAssert.AreEqual(new FontFeature[] { new("liga", 0), new("tnum") }, other.Options.Features.ToArray());

        Assert.AreNotEqual(font, font.WithSize(15));
        Assert.AreEqual(font, font.WithSize(15).WithSize(14));
        Assert.AreNotEqual(font, new Font(s_latin, 14, new FontOptions { Variations = [new("wght", 650), new("wdth", 80)] }));
        Assert.AreNotEqual(font, new Font(s_latin, 14, new FontOptions { Variations = [new("wght", 600), new("wdth", 80)], Features = [new("liga", 0), new("tnum")] }));
        Assert.AreNotEqual(new Font(s_latin, 14), new Font(FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)), 14));
        Assert.IsFalse(font == null);
        Assert.AreEqual("Noto Sans Regular, 14, wdth=80, wght=650, liga=0, tnum=1", font.ToString());
    }

    [TestMethod]
    public void Options_WithTheSameMeaning_AreEqual()
    {
        var options = new FontOptions { Variations = [new("wght", 650), new("wdth", 80)], Features = [new("tnum")], Palette = 2 };
        var same = new FontOptions { Variations = [new("wdth", 80), new("wght", 1), new("wght", 650)], Features = [new("tnum")], Palette = 2 };
        Assert.IsTrue(options == same && options.GetHashCode() == same.GetHashCode());
        Assert.AreEqual("wdth=80, wght=650, tnum=1, palette 2", options.ToString());
        Assert.IsTrue(options != options with { Variations = [] });
        Assert.IsTrue(options != options with { Features = [new("tnum", 0)] });
        Assert.IsTrue(options != options with { Palette = 0 });

        Assert.AreEqual(default, options with { Variations = [], Features = [], Palette = 0 });

        options = new FontOptions
        {
            PaletteColors = [new(3, Colors.Red), new(1, Colors.Lime), new(3, Colors.Blue)], SyntheticBoldEm = 0.25, SyntheticSlantDegrees = -14, AscentOverrideEm = 1.5, DescentOverrideEm = 0, LineGapOverrideEm = 0.5,
        };
        same = new FontOptions
        {
            LineGapOverrideEm = 0.5, DescentOverrideEm = -0.0, AscentOverrideEm = 1.5, SyntheticSlantDegrees = -14, SyntheticBoldEm = 0.25, PaletteColors = [new(1, Colors.Lime), new(3, Colors.Blue)],
        };
        Assert.IsTrue(options == same && options.GetHashCode() == same.GetHashCode());
        Assert.AreEqual($"color 1: {Colors.Lime}, color 3: {Colors.Blue}, bold 0.25, slant -14, ascent 1.5, descent 0, line gap 0.5", options.ToString());
        Assert.IsTrue(options != options with { PaletteColors = [new(1, Colors.Lime)] });
        Assert.IsTrue(options != options with { DescentOverrideEm = null }, "0 is not the number of the font.");
        Assert.AreEqual(default, options with { PaletteColors = [], SyntheticBoldEm = -0.0, SyntheticSlantDegrees = -0.0, AscentOverrideEm = null, DescentOverrideEm = null, LineGapOverrideEm = null });
        Assert.AreEqual(default(FontOptions).GetHashCode(), new FontOptions { SyntheticSlantDegrees = -0.0 }.GetHashCode());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontPaletteColor(-1, Colors.Red));
        Assert.AreEqual("", default(FontOptions).ToString());
        Assert.IsTrue(default(FontOptions).Variations.IsEmpty && default(FontOptions).Features.IsEmpty);
        Assert.AreEqual(new Font(s_latin, 12), new Font(s_latin, 12, default));
        Assert.AreEqual(default, new Font(s_latin, 12).Options);
    }

    [TestMethod]
    public void Instance_IsShared_WhenItGivesTheSameGlyphs()
    {
        var instance = new Font(s_latin, 14).Instance;
        Assert.AreSame(instance, new Font(s_latin, 20).Instance, "The size does not change the glyphs.");
        Assert.AreSame(instance, new Font(s_latin, 14, new FontOptions { Variations = [new("wght", 400), new("none", 3)], Features = [new("tnum")] }).Instance);
        Assert.AreSame(new Font(s_latin, 14, new FontOptions { Variations = [new("wght", 900)] }).Instance, new Font(s_latin, 14, new FontOptions { Variations = [new("wght", 5000)] }).Instance);
        Assert.AreSame(new Font(s_latin, 14, new FontOptions { Variations = [new("wght", 100)] }).Instance, new Font(s_latin, 14, new FontOptions { Variations = [new("wght", double.MinValue)] }).Instance);
        Assert.AreNotSame(instance, new Font(s_latin, 14, new FontOptions { Variations = [new("wght", 401)] }).Instance);

        // The font has no palette, and the measures do not change the glyphs.
        Assert.AreSame(instance, new Font(s_latin, 14, new FontOptions { PaletteColors = [new(0, Colors.Red)], AscentOverrideEm = 1 }).Instance);
        Assert.AreNotSame(instance, new Font(s_latin, 14, new FontOptions { SyntheticBoldEm = 0.01 }).Instance);
        Assert.AreNotSame(instance, new Font(s_latin, 14, new FontOptions { SyntheticSlantDegrees = 1 }).Instance);
        Assert.AreSame(new Font(s_latin, 14, new FontOptions { SyntheticSlantDegrees = 80 }).Instance, new Font(s_latin, 14, new FontOptions { SyntheticSlantDegrees = 90 }).Instance);
    }

    [TestMethod]
    public void OpticalSize_FollowsTheSize_UnlessItIsChosen()
    {
        var face = FontFace.Load(TestFonts.GetPath(TestFonts.Inter));
        Assert.AreEqual("opsz", face.Axes[0].Tag.ToString());
        Assert.AreEqual(20, new Font(face, 20).Instance.Key.Coordinates[0]);
        Assert.AreEqual(32, new Font(face, 96).Instance.Key.Coordinates[0]);
        Assert.AreEqual(14, new Font(face, 8).Instance.Key.Coordinates[0]);
        Assert.AreEqual(24, new Font(face, 20).WithSize(24).Instance.Key.Coordinates[0]);
        Assert.AreEqual(16, new Font(face, 20, new FontOptions { Variations = [new("opsz", 16)] }).WithSize(24).Instance.Key.Coordinates[0]);
        Assert.AreNotEqual(new Font(face, 20), new Font(face, 20, new FontOptions { Variations = [new("opsz", 20)] }), "They differ with another size.");
    }

    [TestMethod]
    public void Size_IsFiniteAndNotNegative()
    {
        foreach (var size in new[] { -1, double.NaN, double.PositiveInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Font(s_latin, size));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Font(s_latin, 12).WithSize(size));
        }
        Assert.ThrowsExactly<ArgumentNullException>(() => new Font(null!, 12));
        Assert.IsTrue(double.IsFinite(new Font(s_latin, 1e300).Metrics.LineHeight));

        var none = new Font(s_latin, 12).WithSize(0);
        Assert.AreEqual(new FontMetrics(), none.Metrics);
        Assert.AreEqual(none, new Font(s_latin, -0.0));
        Assert.AreEqual(none.GetHashCode(), new Font(s_latin, -0.0).GetHashCode());
        Assert.EndsWith(", 0", new Font(s_latin, -0.0).ToString());
    }

    [TestMethod]
    public void Instances_ThatNobodyUses_AreRemoved()
    {
        var face = FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans));
        for (var i = 0; i < 2000; i++)
        {
            _ = new Font(face, 12, new FontOptions { Variations = [new("wght", 100 + i * 0.25)] });
            if (i % 200 == 0)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
        Assert.IsLessThan(1000, face.InstanceCount);
    }

    [TestMethod]
    public void Instances_AreTheSame_ForSeveralThreads()
    {
        var face = FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans));
        var fonts = new Font[64];
        Parallel.For(0, fonts.Length, i => fonts[i] = new Font(face, 12, new FontOptions { Variations = [new("wght", 100 + i % 4 * 100)] }));
        for (var i = 4; i < fonts.Length; i++)
        {
            Assert.AreSame(fonts[i % 4].Instance, fonts[i].Instance);
        }
    }
}
