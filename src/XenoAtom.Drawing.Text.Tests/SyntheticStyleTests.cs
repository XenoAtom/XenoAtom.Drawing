using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Matching;
using XenoAtom.Drawing.Text.Tests.Shaping;

namespace XenoAtom.Drawing.Text.Tests;

/// <summary>Fonts that are made bold or slanted, because their family has no such font.</summary>
[TestClass]
public sealed class SyntheticStyleTests
{
    private const double Bold = 1.0 / 26;
    private const double Tolerance = 1e-4; // HarfBuzz rounds the points of an outline to parts of a unit.

    private static readonly Font s_latin = new(ShapingCase.GetFace(TestFonts.NotoSans), 20);

    [TestMethod]
    [DataRow(Bold)]
    [DataRow(0.1)]
    [DataRow(1.0)]
    public void Bold_GrowsToBothSidesAndUp(double value)
    {
        // The letter l is a box that stands on the baseline.
        var font = Change(s_latin, new FontOptions { SyntheticBoldEm = value });
        var glyph = Shape(s_latin, "l").Glyphs[0];
        var (box, bold) = (GetOutline(s_latin, glyph).Bounds, GetOutline(font, glyph).Bounds);
        Assert.AreEqual(0, box.Bottom);
        Assert.AreEqual(box.Left - value / 2, bold.Left, Tolerance);
        Assert.AreEqual(box.Right + value / 2, bold.Right, Tolerance);
        Assert.AreEqual(box.Top - value, bold.Top, Tolerance);
        Assert.AreEqual(0, bold.Bottom, Tolerance);
    }

    [TestMethod]
    public void Slant_MovesWhatIsAboveTheBaseline()
    {
        foreach (var (degrees, expected) in new[] { (14.0, 14.0), (-20, -20), (80, 80), (81, 80), (90, 80), (-90, -80), (1e-3, 1e-3) })
        {
            var font = Change(s_latin, new FontOptions { SyntheticSlantDegrees = degrees });
            var slant = new Matrix3x2F64(1, 0, -Math.Tan(expected * Math.PI / 180), 1, 0, 0);
            foreach (var glyph in Shape(s_latin, "Hogy&").Glyphs)
            {
                var (upright, slanted) = (GetOutline(s_latin, glyph).Transform(slant), GetOutline(font, glyph));
                CollectionAssert.AreEqual(upright.Verbs.ToArray(), slanted.Verbs.ToArray());
                for (var i = 0; i < upright.Points.Length; i++)
                {
                    Assert.IsLessThan(Tolerance * 10, (upright.Points[i] - slanted.Points[i]).Length, $"{degrees} degrees, glyph {glyph}, point {i}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(TestFonts.NotoSans, "Office, AVA e\u0301x\u0323 \u0301")]
    [DataRow(TestFonts.Arabic, "\u0628\u0650\u0633\u0652\u0645\u0650 \u0627\u0644\u0644\u0651\u064E\u0647")]
    [DataRow(TestFonts.Devanagari, "\u0939\u093F\u0928\u094D\u0926\u0940 \u0915\u094D\u0937")]
    [DataRow(TestFonts.Japanese, "\u65E5\u672C\u8A9E\u30FC\u300C\u304B\u3099")]
    public void AText_KeepsItsLengthAndItsMarks(string name, string text)
    {
        using var shaper = new TextShaper();
        var font = new Font(ShapingCase.GetFace(name), 20);
        foreach (var options in new[] { default, new ShapingOptions { IsVertical = true }, new ShapingOptions { Direction = TextDirection.RightToLeft } })
        {
            var expected = shaper.Shape(text, new(0, text.Length), font, options);
            var run = expected.CreateRun(default);

            var bold = shaper.Shape(text, new(0, text.Length), Change(font, new FontOptions { SyntheticBoldEm = 0.1 }), options);
            Assert.AreEqual(expected.Advance, bold.Advance, $"{options}");
            var changed = bold.CreateRun(default);
            CollectionAssert.AreEqual(run.Glyphs.ToArray(), changed.Glyphs.ToArray());
            CollectionAssert.AreEqual(run.Positions.ToArray(), changed.Positions.ToArray(), $"{options}");
            CollectionAssert.AreEqual(run.Rotations.ToArray(), changed.Rotations.ToArray());

            var slanted = shaper.Shape(text, new(0, text.Length), Change(font, new FontOptions { SyntheticSlantDegrees = 14 }), options);
            Assert.AreEqual(expected.Advance, slanted.Advance, $"{options}");
            changed = slanted.CreateRun(default);
            CollectionAssert.AreEqual(run.Glyphs.ToArray(), changed.Glyphs.ToArray());
            if (!options.IsVertical)
            {
                // A mark above a letter moves with it: the whole line is slanted.
                var slant = new Matrix3x2F64(1, 0, -Math.Tan(14 * Math.PI / 180), 1, 0, 0);
                var (line, slantedLine) = (new PathBuilder().AddGlyphs(run).Build().Transform(slant), new PathBuilder().AddGlyphs(changed).Build());
                Assert.AreEqual(line.Points.Length, slantedLine.Points.Length);
                for (var i = 0; i < line.Points.Length; i++)
                {
                    Assert.IsLessThan(0.02, (line.Points[i] - slantedLine.Points[i]).Length, $"{options}, point {i}");
                }
            }
        }
    }

    [TestMethod]
    public void Bounds_HaveTheWholeOutline()
    {
        foreach (var name in new[] { TestFonts.NotoSans, TestFonts.Arabic, TestFonts.Japanese })
        {
            var font = new Font(ShapingCase.GetFace(name), 20, new FontOptions { SyntheticBoldEm = 0.1, SyntheticSlantDegrees = 14 });
            var plain = new Font(font.Face, 20);
            for (var glyph = 0u; glyph < font.Face.GlyphCount; glyph++)
            {
                Assert.AreEqual(plain.GlyphSource.GetKind(glyph), font.GlyphSource.GetKind(glyph));
                if (font.GlyphSource.GetKind(glyph) == GlyphKind.Outline)
                {
                    var path = GetOutline(font, glyph);
                    Assert.IsTrue(path.IsFinite);
                    Assert.IsTrue(font.GlyphSource.GetBounds(glyph).Contains(path.Bounds) || path.Bounds.IsEmpty, $"{name}, glyph {glyph}");
                }
            }
        }
        Assert.AreEqual(GlyphKind.Empty, Change(s_latin, new FontOptions { SyntheticBoldEm = 1 }).GlyphSource.GetKind(Shape(s_latin, " ").Glyphs[0]), "A space stays empty.");
    }

    [TestMethod]
    public void Measures_AreTheOnesOfTheFont()
    {
        foreach (var name in new[] { TestFonts.NotoSans, TestFonts.Japanese })
        {
            var font = new Font(ShapingCase.GetFace(name), 20);
            var changed = Change(font, new FontOptions { SyntheticBoldEm = 0.1, SyntheticSlantDegrees = 14 });
            Assert.AreEqual(font.Metrics, changed.Metrics, "A bold word does not move the lines.");
            Assert.AreEqual(font.VerticalMetrics, changed.VerticalMetrics);
            foreach (var baseline in Enum.GetValues<FontBaseline>())
            {
                Assert.AreEqual(font.GetBaseline(baseline, UnicodeScript.Common), changed.GetBaseline(baseline, UnicodeScript.Common), $"{name}, {baseline}");
            }
        }
    }

    [TestMethod]
    public void Style_SaysWhatTheGlyphsHave()
    {
        Assert.AreEqual(new FontStyle(FontWeight.Bold), Change(s_latin, new FontOptions { SyntheticBoldEm = Bold }).Style);
        Assert.AreEqual(new FontStyle(FontWeight.Regular, FontSlant.Oblique), Change(s_latin, new FontOptions { SyntheticSlantDegrees = 14 }).Style);
        Assert.AreEqual(FontStyle.CreateOblique(FontWeight.Bold, -20.5), Change(s_latin, new FontOptions { SyntheticSlantDegrees = -20.5, SyntheticBoldEm = Bold }).Style);
        Assert.AreEqual(new FontStyle(FontWeight.Black), Change(s_latin, new FontOptions { Variations = [new("wght", 900)], SyntheticBoldEm = Bold }).Style);
        Assert.AreEqual(default, s_latin.Face.Style);
    }

    [TestMethod]
    public void AValueOutsideOfTheRange_Throws()
    {
        foreach (var value in new[] { -1e-9, 1.001, double.NaN, double.PositiveInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontOptions { SyntheticBoldEm = value });
        }
        foreach (var value in new[] { -90.001, 90.001, double.NaN, double.NegativeInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontOptions { SyntheticSlantDegrees = value });
        }
    }

    [TestMethod]
    public void GetSynthesis_ChangesOnlyWhatTheFontLacks()
    {
        var (regular, bold, italic) = (new FontStyle(FontWeight.Regular), new FontStyle(FontWeight.Bold), new FontStyle(FontWeight.Regular, FontSlant.Italic));
        var boldItalic = new FontStyle(FontWeight.Bold, FontSlant.Italic);
        var onlyRegular = new FontStyleRange(regular);
        Check(onlyRegular, regular, 0, 0);
        Check(onlyRegular, bold, Bold, 0);
        Check(onlyRegular, italic, 0, 14);
        Check(onlyRegular, boldItalic, Bold, 14);
        Check(onlyRegular, FontStyle.CreateOblique(FontWeight.Regular, -8), 0, -8);

        // The weight 600 is the first bold one, of the text and of the font.
        Check(onlyRegular, new FontStyle((FontWeight)599), 0, 0);
        Check(onlyRegular, new FontStyle((FontWeight)600), Bold, 0);
        Check(new(new FontStyle((FontWeight)599)), new FontStyle(FontWeight.Black), Bold, 0);
        Check(new(new FontStyle((FontWeight)600)), new FontStyle(FontWeight.Black), 0, 0);
        Check(new(new FontStyle(FontWeight.Thin), new FontStyle(FontWeight.Black)), bold, 0, 0);

        // A font that leans already, or can do it, is not slanted once more.
        Check(new(italic), boldItalic, Bold, 0);
        Check(new(italic), FontStyle.CreateOblique(FontWeight.Regular, 20), 0, 0);
        Check(new(new FontStyle(FontWeight.Regular, FontSlant.Oblique)), italic, 0, 0);
        Check(new(regular, FontStyle.CreateOblique(FontWeight.Regular, 10)), FontStyle.CreateOblique(FontWeight.Regular, 20), 0, 0);
        Check(new(regular, italic), italic, 0, 0);

        // Nothing makes a font lighter or upright.
        Check(new(boldItalic), regular, 0, 0);

        static void Check(FontStyleRange range, FontStyle wanted, double bold, double slant)
        {
            var result = range.GetSynthesis(wanted);
            Assert.AreEqual((bold, slant), (result.BoldEm, result.SlantDegrees), $"{wanted} from {range}");
        }
    }

    [TestMethod]
    public void AFallback_IsChangedOnlyIfItNeedsIt()
    {
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.Hebrew));
        var latin = FontFace.Load(FontBuilder.WithStyle(File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans)), "Latin"));
        var features = new FontOptions { Features = [new("kern", 0)] };
        var font = new Font(latin, 16, features with
        {
            SyntheticBoldEm = 0.05, SyntheticSlantDegrees = 14, AscentOverrideEm = 2, DescentOverrideEm = 1, LineGapOverrideEm = 1, PaletteColors = [new(0, Colors.Red)],
        });

        // What belongs to the first font stays there: its measures and its colors.
        Assert.AreEqual(features with { SyntheticBoldEm = 0.05, SyntheticSlantDegrees = 14 }, FindOptions(FontFace.Load(FontBuilder.WithStyle(data, "Regular"))));
        Assert.AreEqual(features with { SyntheticSlantDegrees = 14 }, FindOptions(FontFace.Load(FontBuilder.WithStyle(data, "Bold", weight: 700))));
        Assert.AreEqual(features with { SyntheticBoldEm = 0.05 }, FindOptions(FontFace.Load(FontBuilder.WithStyle(data, "Italic", slant: FontSlant.Italic))));
        Assert.AreEqual(features, FindOptions(FontFace.Load(FontBuilder.WithStyle(data, "Both", weight: 700, slant: FontSlant.Italic))));
        Assert.AreEqual(features with { SyntheticSlantDegrees = 14, Variations = [new("wght", 700), new("wdth", 100)] }, FindOptions(FontFace.Load(data)));

        // Nobody asked for it.
        font = new Font(ShapingCase.GetFace(TestFonts.NotoSans), 16, features with { Variations = [new("wght", 700)] });
        Assert.AreEqual(features, FindOptions(FontFace.Load(FontBuilder.WithStyle(data, "Regular"))));

        FontOptions FindOptions(FontFace other)
        {
            using var shaper = new TextShaper();
            var fallback = FontCollection.FromFaces(other).CreateFallbackFinder(shaper).Find("\u05D0", new FontRequest(font), null);
            Assert.AreSame(other, fallback?.Face);
            return fallback!.Options;
        }
    }

    [TestMethod]
    public void ALayout_KeepsTheStyle()
    {
        var font = Change(s_latin, new FontOptions { SyntheticBoldEm = Bold, SyntheticSlantDegrees = 14 });
        var expected = TextLayout.Create("Office", new TextStyle(s_latin));
        var layout = TextLayout.Create("Office", new TextStyle(font));
        Assert.AreEqual(expected.Width, layout.Width);
        Assert.AreEqual(expected.Height, layout.Height);
        Assert.AreSame(font.GlyphSource, layout.Runs[0].Glyphs!.Source);
        Assert.AreNotSame(s_latin.GlyphSource, font.GlyphSource);

        // Letter spacing turns ligatures off, which takes a font of its own.
        layout = TextLayout.Create("Office", new TextStyle(font) { LetterSpacing = 1 });
        Assert.AreSame(font.GlyphSource, layout.Runs[0].Glyphs!.Source);
    }

    private static Font Change(Font font, FontOptions options) => new(font.Face, font.Size, options);

    private static GlyphRun Shape(Font font, string text)
    {
        using var shaper = new TextShaper();
        return shaper.Shape(text, new(0, text.Length), font, default).CreateRun(default);
    }

    private static GeometryPath GetOutline(Font font, uint glyph)
    {
        var builder = new PathBuilder();
        Assert.IsTrue(font.GlyphSource.TryGetOutline(glyph, builder));
        return builder.Build();
    }
}
