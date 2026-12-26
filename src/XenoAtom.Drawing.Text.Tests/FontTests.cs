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
        Assert.AreEqual(322, metrics.StrikeoutPosition, 1e-9);
        Assert.AreEqual(50, metrics.StrikeoutThickness, 1e-9);

        Assert.AreEqual(5.36, new Font(s_latin, 10).Metrics.XHeight, 1e-9);
        Assert.AreEqual(553, new Font(s_latin, 1000, new FontOptions { Variations = [new("wght", 900)] }).Metrics.XHeight, 1e-9, "A bold font has higher small letters.");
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
