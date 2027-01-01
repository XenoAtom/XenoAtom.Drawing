using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Shaping;

namespace XenoAtom.Drawing.Text.Tests.Shaping;

/// <summary>Text whose glyphs stand below each other. The numbers of the glyphs are those of <c>hb-shape --direction=ttb</c>.</summary>
[TestClass]
public sealed class VerticalTextTests
{
    // A long vowel mark, brackets, a letter, and a full stop. The last two always stand upright.
    private const string Text = "\u30FC\u300C\uFF08\u3042\u300D\u3002";
    private const double Size = 20;

    private static readonly byte[] s_data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.Japanese));

    /// <summary>Has other glyphs for vertical text.</summary>
    private static readonly Font s_font = new(ShapingCase.GetFace(TestFonts.Japanese), Size);

    /// <summary>The same glyphs for all directions.</summary>
    private static readonly Font s_plainFont = new(FontFace.Load(FontBuilder.WithoutTables(s_data, "GSUB")), Size);

    private static readonly ShapingOptions s_vertical = new() { IsVertical = true };

    [TestMethod]
    public void AFont_WithGlyphsForVerticalText_StandsUpright()
    {
        using var shaper = new TextShaper();
        var text = shaper.Shape(Text, new(0, Text.Length), s_font, s_vertical);
        Assert.IsTrue(text.IsVertical);
        Assert.IsFalse(text.IsRightToLeft);
        Assert.IsFalse(text.HasMissingGlyphs);
        Assert.AreEqual(Text.Length * Size, text.Advance, 1e-9);

        var run = text.CreateRun(new(100, 10));
        Assert.IsTrue(run.IsVertical);
        Assert.IsTrue(run.Slice(1, 2).IsVertical);
        CollectionAssert.AreEqual(new uint[] { 555, 303, 299, 519, 304 }, run.Glyphs[..5].ToArray());
        Assert.IsTrue(run.Rotations.IsEmpty);
        for (var i = 0; i < run.Count; i++)
        {
            // The middle of the glyph is in the middle of the line, and the origin is on its baseline: 0.88 of the size below its upper end.
            Assert.AreEqual(100 - Size / 2, run.Positions[i].X, 1e-9);
            Assert.AreEqual(10 + (i + 0.88) * Size, run.Positions[i].Y, 1e-9);
        }

        // A horizontal text is another one, with other glyphs.
        var horizontal = shaper.Shape(Text, new(0, Text.Length), s_font, default);
        Assert.IsFalse(horizontal.IsVertical);
        Assert.IsFalse(horizontal.CreateRun(default).IsVertical);
        Assert.AreNotEqual(horizontal, text);
        Assert.AreEqual(text, shaper.Shape(Text, new(0, Text.Length), s_font, s_vertical));
    }

    [TestMethod]
    public void WithoutGlyphsForVerticalText_WhatCannotStandIsTurned()
    {
        using var shaper = new TextShaper();
        var run = shaper.Shape(Text, new(0, Text.Length), s_plainFont, s_vertical).CreateRun(new(100, 10));
        CollectionAssert.AreEqual(shaper.Shape(Text, new(0, Text.Length), s_plainFont, default).CreateRun(default).Glyphs.ToArray(), run.Glyphs.ToArray());
        var turn = new GlyphRotation(Math.PI / 2);
        CollectionAssert.AreEqual(new[] { turn, turn, turn, default, turn, default }, run.Rotations.ToArray());

        // The turned ones are where text is that lies on its side: the same outline, turned by 90 degrees, with the middle of the font in the middle of the line.
        var metrics = s_plainFont.Metrics;
        var toSide = Matrix3x2F64.CreateRotation(Math.PI / 2) * Matrix3x2F64.CreateTranslation(100 - (metrics.Ascent - metrics.Descent) / 2, 10);
        var sideways = new PathBuilder().AddPath(GetOutline(shaper.Shape(Text, new(0, 3), s_plainFont, default).CreateRun(default)), toSide).Build();
        AssertSame(sideways, GetOutline(run.Slice(0, 3)));

        // The letter stands upright: its middle is in the middle of the line, and its baseline is 0.88 of the size below its upper end.
        var letter = shaper.Shape(Text, new(3, 4), s_plainFont, default).CreateRun(new(100 - Size / 2, 10 + 3.88 * Size));
        AssertSame(GetOutline(letter), GetOutline(run.Slice(3, 1)));
    }

    [TestMethod]
    public void ATurnedGlyph_TakesItsHorizontalAdvance()
    {
        // The brackets of a Latin font are narrow. This one has them, but nothing for vertical text.
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        using var shaper = new TextShaper();
        var glyphs = shaper.Shape("(A)", new(0, 3), new Font(ShapingCase.GetFace(TestFonts.NotoSans), Size), default).CreateRun(default).Glyphs.ToArray();
        var fallback = FontCollection.FromFaces(
            FontFace.Load(FontBuilder.WithTable(data, "cmap", FontBuilder.CreateCharacters((0x300C, (int)glyphs[0]), (0x300D, (int)glyphs[2])))));
        Assert.IsTrue(fallback.TryGetFallback("\u300C\u300D", Size, default, null, out var font, out var length));
        Assert.AreEqual(2, length);

        var text = shaper.Shape("\u300C\u300D", new(0, 2), font, s_vertical);
        var sideways = shaper.Shape("\u300C\u300D", new(0, 2), font, default);
        Assert.IsLessThan(Size / 2, text.GetAdvance(new(0, 1)));
        Assert.AreEqual(sideways.GetAdvance(new(0, 1)), text.GetAdvance(new(0, 1)));
        Assert.AreEqual(sideways.Advance, text.Advance);
        var run = text.CreateRun(new(50, 0));
        var baseline = 50 - (font.Metrics.Ascent - font.Metrics.Descent) / 2;
        for (var i = 0; i < 2; i++)
        {
            Assert.AreEqual(baseline, run.Positions[i].X, 0.01, "The unit of the font is small enough.");
            Assert.AreEqual(sideways.CreateRun(default).Positions[i].X, run.Positions[i].Y, 1e-9);
        }
    }

    [TestMethod]
    public void AFont_WithCharactersForVerticalText_IsTurnedToo()
    {
        // HarfBuzz takes U+FE41 for U+300C if the font has it, but only without the feature for vertical text. Then the glyph stands upright.
        var data = FontBuilder.WithTable(FontBuilder.WithoutTables(s_data, "GSUB"), "cmap", FontBuilder.CreateCharacters((0x300C, 105), (0xFE41, 303)));
        using var shaper = new TextShaper();
        var face = FontFace.Load(data);
        var run = shaper.Shape("\u300C", new(0, 1), new Font(face, Size), s_vertical).CreateRun(default);
        Assert.AreEqual((105u, new GlyphRotation(Math.PI / 2)), (run.Glyphs[0], run.Rotations[0]));

        run = shaper.Shape("\u300C", new(0, 1), new Font(face, Size, new FontOptions { Features = [new("vert", 0)] }), s_vertical).CreateRun(default);
        Assert.AreEqual(303u, run.Glyphs[0]);
        Assert.IsTrue(run.Rotations.IsEmpty);
    }

    [TestMethod]
    public void WhatTheFontDoesNotHave_IsNotTurned()
    {
        using var shaper = new TextShaper();
        var text = shaper.Shape("\u300C", new(0, 1), new Font(ShapingCase.GetFace(TestFonts.NotoSans), Size), s_vertical);
        Assert.IsTrue(text.HasMissingGlyphs);
        Assert.IsTrue(text.CreateRun(default).Rotations.IsEmpty);
    }

    [TestMethod]
    public void FromRightToLeft_IsUp()
    {
        using var shaper = new TextShaper();
        foreach (var font in new[] { s_font, s_plainFont })
        {
            var text = shaper.Shape(Text, new(0, Text.Length), font, s_vertical with { Direction = TextDirection.RightToLeft });
            Assert.IsTrue(text.IsRightToLeft);
            Assert.AreEqual(text.Advance, text.GetOffset(0), 1e-9);
            Assert.AreEqual(0, text.GetOffset(Text.Length));

            // The glyphs still go from top to bottom, so the last character comes first. Its brackets change their sides, as in a horizontal text.
            var clusters = new TextRange[text.GlyphCount];
            text.CopyClusters(clusters);
            Assert.AreEqual(new TextRange(Text.Length - 1, Text.Length), clusters[0]);
            var run = text.CreateRun(default);
            for (var i = 1; i < run.Count; i++)
            {
                Assert.IsGreaterThan(run.Positions[i - 1].Y, run.Positions[i].Y);
            }
            var down = shaper.Shape("\u300C\u3042\u300D", new(0, 3), font, s_vertical).CreateRun(default);
            Assert.AreEqual(down.Glyphs[0], run.Glyphs[1], "The bracket that closes looks like the one that opens.");
            Assert.AreEqual(font == s_plainFont, !run.Rotations.IsEmpty);
        }

        // Without a direction, vertical text goes down, also with Hebrew letters.
        var hebrew = shaper.Shape("\u05E9\u05DC", new(0, 2), new Font(ShapingCase.GetFace(TestFonts.Hebrew), Size), s_vertical);
        Assert.IsFalse(hebrew.IsRightToLeft);
        Assert.AreEqual(0, hebrew.GetOffset(0));
    }

    [TestMethod]
    public void OtherAdvances_MoveTheGlyphsDown()
    {
        using var shaper = new TextShaper();
        foreach (var font in new[] { s_font, s_plainFont })
        {
            foreach (var direction in new[] { TextDirection.LeftToRight, TextDirection.RightToLeft })
            {
                var text = shaper.Shape(Text, new(0, Text.Length), font, s_vertical with { Direction = direction });
                var advances = new double[Text.Length];
                text.CopyAdvances(advances);
                var plain = text.CreateRun(new(5, 6));
                var same = text.CreateRun(new(5, 6), advances);
                advances[1] += 7;
                var spaced = text.CreateRun(new(5, 6), advances);
                Assert.IsTrue(spaced.IsVertical);
                CollectionAssert.AreEqual(plain.Rotations.ToArray(), spaced.Rotations.ToArray());
                var (first, count) = text.GetGlyphRange(new(0, 2));
                for (var i = 0; i < plain.Count; i++)
                {
                    var isMoved = text.IsRightToLeft == (i >= first && i < first + count);
                    Assert.AreEqual(plain.Positions[i].X, spaced.Positions[i].X);
                    Assert.AreEqual(plain.Positions[i].Y, same.Positions[i].Y, 1e-9);
                    Assert.AreEqual(plain.Positions[i].Y + (isMoved ? 7 : 0), spaced.Positions[i].Y, 1e-9);
                }

                // The same without a run
                var glyphs = new uint[text.GlyphCount];
                var positions = new PointF64[text.GlyphCount];
                var rotations = new GlyphRotation[text.GlyphCount];
                text.CopyGlyphs(new(5, 6), advances, glyphs, positions, rotations);
                CollectionAssert.AreEqual(spaced.Glyphs.ToArray(), glyphs);
                CollectionAssert.AreEqual(spaced.Positions.ToArray(), positions);
                CollectionAssert.AreEqual(spaced.Rotations.IsEmpty ? new GlyphRotation[text.GlyphCount] : spaced.Rotations.ToArray(), rotations);
                text.CopyGlyphs(new(5, 6), glyphs, positions, rotations);
                CollectionAssert.AreEqual(plain.Positions.ToArray(), positions);
            }
        }
    }

    [TestMethod]
    public void TheCaretsOfALigature_AreHeightsInVerticalText()
    {
        // Three times the same letter becomes one glyph, with carets at 280 and 680 of 1,000. In a vertical line, they count up from the baseline, which is
        // 880 below the start of the glyph.
        const ushort letter = 108, ligature = 555;
        var data = FontBuilder.WithTable(s_data, "GSUB", FontBuilder.CreateLayout(
            "ccmp", FontBuilder.CreateLookup(4, 0, 1, 20, 1, 8, 1, 4, ligature, 3, letter, letter, /* The coverage */ 1, 1, letter)));
        data = FontBuilder.WithTable(data, "GDEF", FontBuilder.CreateWords(
            1, 0, 0, 0, 12, 0, /* The list of the carets */ 20, 1, 6, 2, 6, 10, 1, 280, 1, 680, /* The coverage */ 1, 1, ligature));
        var font = new Font(FontFace.Load(data), Size);
        using var shaper = new TextShaper();
        const string text = "\u3042\u3042\u3042";
        Check(default, 0.28 * Size, 0.4 * Size, 0.32 * Size);
        Check(s_vertical, 0.2 * Size, 0.4 * Size, 0.4 * Size);
        Check(s_vertical with { Direction = TextDirection.RightToLeft }, 0.4 * Size, 0.4 * Size, 0.2 * Size);

        void Check(in ShapingOptions options, params double[] expected)
        {
            var shaped = shaper.Shape(text, new(0, text.Length), font, options);
            Assert.AreEqual(1, shaped.GlyphCount);
            var advances = new double[text.Length];
            shaped.CopyAdvances(advances);
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i], advances[i], 0.01, $"{options}, character {i}");
            }
        }
    }

    [TestMethod]
    [DataRow("vert")]
    [DataRow("vrt2")]
    public void AFeatureForVerticalText_DoesNotTurnItsGlyphs(string tag)
    {
        // As `font-feature-settings: "vert"` of a page, which is on in vertical text anyway
        using var shaper = new TextShaper();
        var expected = shaper.Shape(Text, new(0, Text.Length), s_font, s_vertical).CreateRun(default);
        var forAll = shaper.Shape(Text, new(0, Text.Length), new Font(s_font.Face, Size, new FontOptions { Features = [new(tag)] }), s_vertical).CreateRun(default);
        var forPart = shaper.Shape(Text, new(0, Text.Length), s_font, s_vertical, [new TextFeature(new(tag), new(0, 2))]).CreateRun(default);
        foreach (var run in new[] { forAll, forPart })
        {
            Assert.IsTrue(run.Rotations.IsEmpty);
            CollectionAssert.AreEqual(expected.Glyphs.ToArray(), run.Glyphs.ToArray());
        }

        // A font without such glyphs still needs the turn.
        var plain = shaper.Shape(Text, new(0, Text.Length), new Font(s_plainFont.Face, Size, new FontOptions { Features = [new(tag)] }), s_vertical).CreateRun(default);
        CollectionAssert.AreEqual(shaper.Shape(Text, new(0, Text.Length), s_plainFont, s_vertical).CreateRun(default).Rotations.ToArray(), plain.Rotations.ToArray());
    }

    [TestMethod]
    public void ManyFeatures_NeedMemoryOnce()
    {
        // Each character has a feature of its own, and each one is turned.
        const int count = 2000;
        var text = new string('\u30FC', count);
        var features = Enumerable.Range(0, count).Select(static i => new TextFeature(new("palt", i % 2), new(i, i + 1))).ToArray();
        using var shaper = new TextShaper();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var shaped = shaper.Shape(text, new(0, count), s_plainFont, s_vertical, features);
        Assert.IsLessThan(4L << 20, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(count, shaped.CreateRun(default).Rotations.Length);
    }

    [TestMethod]
    public void TheMethodsWithoutRotations_RefuseEachVerticalText()
    {
        // Not only one with a turned glyph: with another font, there would be one.
        using var shaper = new TextShaper();
        var text = shaper.Shape("\u3042", new(0, 1), s_font, s_vertical);
        Assert.ThrowsExactly<InvalidOperationException>(() => text.CopyGlyphs(default, new uint[1], new PointF64[1]));
        Assert.ThrowsExactly<InvalidOperationException>(() => text.CopyGlyphs(default, new double[1], new uint[1], new PointF64[1]));
        Assert.ThrowsExactly<ArgumentException>(() => text.CopyGlyphs(default, new uint[1], new PointF64[1], Array.Empty<GlyphRotation>()));

        // In a horizontal text, nothing is turned.
        var rotations = new[] { new GlyphRotation(1) };
        shaper.Shape("\u3042", new(0, 1), s_font, default).CopyGlyphs(default, new uint[1], new PointF64[1], rotations);
        Assert.AreEqual(default, rotations[0]);
    }

    [TestMethod]
    public void VerticalText_ThatIsKnown_AllocatesNothing()
    {
        using var shaper = new TextShaper();
        var glyphs = new uint[Text.Length];
        var positions = new PointF64[Text.Length];
        var rotations = new GlyphRotation[Text.Length];
        var isUpright = new bool[Text.Length];
        Draw();
        Draw();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            Draw();
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Draw()
        {
            TextAnalysis.GetUprights(Text, isUpright);
            var text = shaper.Shape(Text, new(0, Text.Length), s_plainFont, s_vertical);
            text.CopyGlyphs(default, glyphs, positions, rotations);
        }
    }

    [TestMethod]
    [DataRow("\u65E5\u672C", "11")]
    [DataRow("\u65E5a\u672C 1", "10100")]
    [DataRow("\u30FC\u300C\uFF08\u3042\u3083\u3002", "111111", DisplayName = "Brackets, the vowel mark and small letters")]
    [DataRow("(\u2026)\u2014", "0000", DisplayName = "Latin punctuation")]
    [DataRow("\u304B\u3099e\u0301", "1100", DisplayName = "Letters with marks")]
    [DataRow("1\uFE0F\u20E3a\u20DD\u0661", "111110", DisplayName = "Something in a key or in a circle is a sign")]
    [DataRow("\U0001F468\u200D\U0001F469x\U0001F1EB\U0001F1F7", "1111101111", DisplayName = "Emoji")]
    [DataRow("\u05D0\u0628\u0E01", "000")]
    [DataRow("\u1820\u1821", "00", DisplayName = "Mongolian, whose fonts lie on their side")]
    [DataRow("", "")]
    public void GetUprights_KnowsWhatStands(string text, string expected)
    {
        var isUpright = new bool[text.Length + 1];
        isUpright[^1] = true;
        TextAnalysis.GetUprights(text, isUpright);
        Assert.IsTrue(isUpright[^1], "What is after the text stays.");
        Assert.AreEqual(expected, string.Concat(isUpright.SkipLast(1).Select(static value => value ? '1' : '0')));
        if (text.Length > 0)
        {
            Assert.ThrowsExactly<ArgumentException>(() => TextAnalysis.GetUprights(text, new bool[text.Length - 1]));
        }
    }

    private static GeometryPath GetOutline(GlyphRun run) => new PathBuilder().AddGlyphs(run).Build();

    private static void AssertSame(GeometryPath expected, GeometryPath actual)
    {
        Assert.IsFalse(expected.IsEmpty);
        CollectionAssert.AreEqual(expected.Verbs.ToArray(), actual.Verbs.ToArray());
        for (var i = 0; i < expected.Points.Length; i++)
        {
            Assert.IsLessThan(0.001, (expected.Points[i] - actual.Points[i]).Length, $"Point {i}: {expected.Points[i]}, {actual.Points[i]}");
        }
    }
}
