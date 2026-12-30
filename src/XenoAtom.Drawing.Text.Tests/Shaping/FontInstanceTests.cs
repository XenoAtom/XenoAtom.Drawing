using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests.Shaping;

[TestClass]
public sealed class FontInstanceTests
{
    /// <summary>0 and -0 are equal, and so are all NaN.</summary>
    [TestMethod]
    public void EqualKeys_HaveTheSameHash()
    {
        var otherNaN = BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(float.NaN) ^ 0x12345);
        foreach (var (number, other) in (ReadOnlySpan<(float, float)>)[(0f, -0f), (float.NaN, otherNaN)])
        {
            Assert.AreNotEqual(BitConverter.SingleToInt32Bits(number), BitConverter.SingleToInt32Bits(other));
            var (key, otherKey) = (new FontInstanceKey([400, number], 12, 1, [], 0, 0), new FontInstanceKey([400, other], 12, 1, [], 0, 0));
            Assert.AreEqual(key, otherKey);
            Assert.AreEqual(key.GetHashCode(), otherKey.GetHashCode(), $"{number}");
        }
    }

    [TestMethod]
    public void Outline_HasTheSpaceOfAGlyph()
    {
        // The letter H of Noto Sans has 12 corners, and stands on the baseline.
        var font = new Font(ShapingCase.GetFace(TestFonts.NotoSans), 16);
        var source = (GlyphSource)font.Instance;
        var glyph = GetGlyph(font, "H");
        Assert.AreEqual(GlyphKind.Outline, source.GetKind(glyph));
        var bounds = source.GetBounds(glyph);
        Assert.AreEqual(0, bounds.Bottom);
        Assert.AreEqual(-font.Metrics.CapHeight / font.Size, bounds.Top, 1e-9);
        Assert.IsTrue(bounds.Left is > 0 and < 0.2 && bounds.Right is > 0.5 and < 0.8);

        var builder = new PathBuilder().MoveTo(new(5, 5)).LineTo(new(6, 6));
        Assert.IsTrue(source.TryGetOutline(glyph, builder));
        var path = builder.Build();
        Assert.AreEqual(2, path.Verbs.ToArray().Count(verb => verb == PathVerb.Move), "What was in the path stays.");
        Assert.AreEqual(1, path.Verbs.ToArray().Count(verb => verb == PathVerb.Close));
        Assert.AreEqual(12, path.Points[2..].ToArray().Distinct().Count());
        Assert.AreEqual(bounds, RectF64.FromPoints(path.Points[2..]));
    }

    [TestMethod]
    public void Bounds_HaveTheWholeOutline()
    {
        foreach (var name in TestFonts.All)
        {
            var face = ShapingCase.GetFace(name);
            var source = new Font(face, 10).Instance;
            var builder = new PathBuilder();
            var outlines = 0;
            for (var glyph = 0u; glyph < face.GlyphCount; glyph++)
            {
                var hasOutline = source.TryGetOutline(glyph, builder.Clear());
                Assert.AreEqual(!hasOutline, builder.IsEmpty);
                if (source.GetKind(glyph) == GlyphKind.Painting)
                {
                    continue; // Its bounds are those of what it paints.
                }
                Assert.AreEqual(hasOutline ? GlyphKind.Outline : GlyphKind.Empty, source.GetKind(glyph));
                if (!hasOutline)
                {
                    Assert.AreEqual(default, source.GetBounds(glyph));
                    continue;
                }

                outlines++;
                var path = builder.Build();
                Assert.IsTrue(path.IsFinite);
                Assert.IsTrue(source.GetBounds(glyph).Contains(path.Bounds) || path.Bounds.IsEmpty, $"{name}, glyph {glyph}");
                Assert.AreEqual(PathVerb.Close, path.Verbs[^1]);
            }
            Assert.IsTrue(outlines > 0 || face.HasColorGlyphs, name);
        }
    }

    [TestMethod]
    public void GlyphsThatAreNotThere_AreEmpty()
    {
        var font = new Font(ShapingCase.GetFace(TestFonts.NotoSans), 16);
        var builder = new PathBuilder();
        foreach (var glyph in new[] { GetGlyph(font, " "), (uint)font.Face.GlyphCount, 65_536u, uint.MaxValue })
        {
            Assert.AreEqual(GlyphKind.Empty, font.Instance.GetKind(glyph));
            Assert.AreEqual(default, font.Instance.GetBounds(glyph));
            Assert.IsFalse(font.Instance.TryGetOutline(glyph, builder));
        }
        Assert.IsTrue(builder.IsEmpty);
        Assert.AreEqual(GlyphKind.Outline, font.Instance.GetKind(0), "The box for a missing character is a glyph.");
        Assert.ThrowsExactly<ArgumentNullException>(() => font.Instance.TryGetOutline(0, null!));
    }

    [TestMethod]
    public void Axes_ChangeTheOutline()
    {
        var face = ShapingCase.GetFace(TestFonts.Inter);
        var thin = new Font(face, 16, new FontOptions { Variations = [new("wght", 100)] });
        var black = new Font(face, 16, new FontOptions { Variations = [new("wght", 900)] });
        var glyph = GetGlyph(thin, "l");
        Assert.IsGreaterThan(2 * thin.Instance.GetBounds(glyph).Width, black.Instance.GetBounds(glyph).Width);
        Assert.AreSame(thin.Instance, new Font(face, 16, new FontOptions { Variations = [new("wght", 100)] }).Instance);
    }

    [TestMethod]
    public void Heights_AreThoseOfTheLetters()
    {
        foreach (var name in TestFonts.All)
        {
            var font = new Font(ShapingCase.GetFace(name), 16);
            Assert.AreEqual(GetHeight(font, "x"), font.Instance.XHeightEm, 1e-9, name);
            Assert.AreEqual(GetHeight(font, "H"), font.Instance.CapHeightEm, 1e-9, name);
        }

        // From the table of the font: 536 and 714 of 1000.
        var source = new Font(ShapingCase.GetFace(TestFonts.NotoSans), 16).Instance;
        Assert.AreEqual(0.536, source.XHeightEm, 1e-9);
        Assert.AreEqual(0.714, source.CapHeightEm, 1e-9);

        static double GetHeight(Font font, string letter)
            => font.Face.HasCharacter(letter[0]) && font.Instance.GetKind(GetGlyph(font, letter)) == GlyphKind.Outline ? -font.Instance.GetBounds(GetGlyph(font, letter)).Top : 0;
    }

    [TestMethod]
    public void CapHeight_IsTheOneOfFlatLetters_IfHGoesALittleBeyond()
    {
        // The glyphs of other letters make an H that is as high as an O, an l or a T.
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        var font = new Font(FontFace.Load(data), 16);
        double round = GetTop('O'), flat = GetTop('T'), tall = GetTop('l');
        Assert.IsInRange(0.004, 0.022, round - flat);
        Assert.IsGreaterThan(0.022, tall - flat);

        Assert.AreEqual(flat, GetCapHeight(('E', 'E'), ('H', 'O'), ('T', 'T')), 1e-9); // A font with round ends
        Assert.AreEqual(round, GetCapHeight(('E', 'x'), ('H', 'O'), ('T', 'T')), 1e-9); // One where each letter has a height of its own
        Assert.AreEqual(tall, GetCapHeight(('E', 'E'), ('H', 'l'), ('T', 'T')), 1e-9);
        Assert.AreEqual(flat, GetCapHeight(('E', 'O'), ('H', 'T'), ('T', 'O')), 1e-9);
        Assert.AreEqual(round, GetCapHeight(('H', 'O')), 1e-9);
        Assert.AreEqual(round, GetCapHeight(('H', 'O'), ('T', 'T')), 1e-9);
        Assert.AreEqual(0, GetCapHeight(('E', 'E'), ('T', 'T')));

        double GetTop(char letter) => -font.Instance.GetBounds(GetGlyph(font, letter.ToString())).Top;

        double GetCapHeight(params (char Letter, char Glyph)[] letters) => new Font(FontFace.Load(FontBuilder.WithTable(data, "cmap",
            FontBuilder.CreateCharacters([.. letters.Select(letter => ((int)letter.Letter, (int)GetGlyph(font, letter.Glyph.ToString())))]))), 16).Instance.CapHeightEm;
    }

    [TestMethod]
    public void Threads_CanAskAtTheSameTime()
    {
        var expected = Read(FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)));
        for (var round = 0; round < 20; round++)
        {
            var face = FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans));
            Parallel.For(0, 8, _ => CollectionAssert.AreEqual(expected, Read(face)));
        }

        static (GlyphKind, RectF64)[] Read(FontFace face)
        {
            var source = new Font(face, 10).Instance;
            return [.. Enumerable.Range(0, face.GlyphCount).Select(glyph => (source.GetKind((uint)glyph), source.GetBounds((uint)glyph)))];
        }
    }

    [TestMethod]
    public void Outline_DoesNotAllocate_WhenThePathHasRoom()
    {
        var font = new Font(ShapingCase.GetFace(TestFonts.NotoSans), 16);
        var glyph = GetGlyph(font, "g");
        var builder = new PathBuilder();
        for (var i = 0; i < 100; i++)
        {
            Read();
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            Read();
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Read()
        {
            font.Instance.TryGetOutline(glyph, builder.Clear());
            font.Instance.GetBounds(glyph);
        }
    }

    [TestMethod]
    public void DamagedOutlines_AreEmptyOrFinite()
    {
        var bytes = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        var random = new Random(20261225);
        var builder = new PathBuilder();
        for (var round = 0; round < 200; round++)
        {
            var damaged = (byte[])bytes.Clone();
            for (var i = random.Next(1, 200); i > 0; i--)
            {
                damaged[random.Next(200, damaged.Length)] = (byte)random.Next(256);
            }

            FontFace face;
            try
            {
                face = FontFace.Load(damaged);
            }
            catch (InvalidDataException)
            {
                continue;
            }
            var source = new Font(face, 10).Instance;
            for (var glyph = 0u; glyph < face.GlyphCount; glyph++)
            {
                if (source.TryGetOutline(glyph, builder.Clear()))
                {
                    Assert.IsTrue(builder.Build().IsFinite);
                }
            }
        }
    }

    private static uint GetGlyph(Font font, string text)
    {
        using var shaper = new TextShaper();
        return shaper.ShapeGlyphs(text, 0, text.Length, font, isRightToLeft: false, UnicodeScript.Latin, null).Glyphs[0].Id;
    }
}
