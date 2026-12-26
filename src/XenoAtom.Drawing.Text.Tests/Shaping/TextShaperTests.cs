using System.Buffers.Binary;
using System.Text;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests.Shaping;

[TestClass]
public sealed class TextShaperTests
{
    private const int PartsPerUnit = 64;

    private static readonly Font s_latin = new(ShapingCase.GetFace(TestFonts.NotoSans), 16);

    [TestMethod]
    public void Shape_GivesTheGlyphsOfHarfBuzz()
    {
        using var shaper = new TextShaper();
        Assert.IsGreaterThan(50, ShapingCase.All.Count);
        foreach (var isCached in new[] { false, true })
        {
            foreach (var test in ShapingCase.All)
            {
                // Inter has an axis for the optical size. The tool does not set it, so the font here has its lowest value then.
                var font = test.Font.Options.Variations.ToArray().Any(variation => variation.Tag == new OpenTypeTag("opsz")) ? test.Font : test.Font.WithSize(14);
                var shaped = shaper.ShapeGlyphs(test.Paragraph, test.Start, test.Length, font, test.IsRightToLeft, test.Script, test.Language);
                var (expected, actual) = (test.Expected, ShapingCase.Format(shaped, test.Text));
                if (test.IsRightToLeft != (test.Script is UnicodeScript.Arabic or UnicodeScript.Hebrew) && !test.Text.All(char.IsDigit))
                {
                    // Against the direction of its script. HarfBuzz is wrong about where to cut such a text, so each cut shapes it again.
                    (expected, actual) = (expected.Replace("#1", ""), actual.Replace("#1", ""));
                }
                Assert.AreEqual(expected, actual, $"{test.Name}, cached: {isCached}");
            }
        }
    }

    [TestMethod]
    public void Shape_DescribesTheWholeText()
    {
        using var shaper = new TextShaper();
        foreach (var test in ShapingCase.All)
        {
            var shaped = test.Shape(shaper);
            Assert.AreEqual(test.Length, shaped.Length, test.Name);
            Assert.AreEqual(shaped.Glyphs.ToArray().Sum(glyph => (long)glyph.Advance), shaped.Width, test.Name);
            Assert.AreEqual(shaped.Advances.ToArray().Sum(), shaped.Width, test.Name);
            Assert.AreEqual(shaped.Glyphs.ToArray().Any(glyph => glyph.Id == 0), shaped.HasMissingGlyphs, test.Name);

            // Only what a reader takes for the start of a character has an advance, or the start of a cluster of the font.
            var properties = new CharacterProperties[test.Length];
            var boundaries = new TextBoundaries[test.Length + 1];
            UnicodeData.GetProperties(test.Text, properties);
            ClusterBreaker.Find(properties, boundaries);
            for (var i = 0; i < test.Length; i++)
            {
                if (shaped.Advances[i] != 0)
                {
                    Assert.IsTrue((boundaries[i] & TextBoundaries.Character) != 0 || shaped.Glyphs.ToArray().Any(glyph => glyph.Cluster == i), test.Name);
                }
            }
        }
    }

    [TestMethod]
    public void Cut_AtASafePlace_KeepsTheGlyphsOfBothSides()
    {
        using var shaper = new TextShaper(0);
        var cutCount = 0;
        foreach (var test in ShapingCase.All)
        {
            var whole = test.Shape(shaper);
            for (var i = 1; i < test.Length; i++)
            {
                if (whole.CanCutAt(i))
                {
                    CheckCut(test, whole, i);
                    cutCount++;
                }
            }
        }
        Assert.IsGreaterThan(200, cutCount);

        // Random texts of the same letters. Some have more than 15 syllables, or half a flag before a variation selector: HarfBuzz 15 says of
        // both that places are safe which are not, and the shaper knows it.
        var random = new Random(3);
        foreach (var test in ShapingCase.All)
        {
            var runes = test.Text.EnumerateRunes().ToArray();
            for (var count = 0; count < 100; count++)
            {
                var text = string.Concat(random.GetItems(runes, count % 2 == 0 ? 14 : 40).Select(rune => rune.ToString()));
                var mixed = new ShapingCase
                {
                    Name = $"Mixed {test.Name}", Expected = "", Font = test.Font, IsRightToLeft = test.IsRightToLeft, Script = test.Script,
                    Language = test.Language, Paragraph = text, Start = 0, Length = text.Length,
                };
                var whole = mixed.Shape(shaper);
                for (var i = 1; i < text.Length; i++)
                {
                    if (whole.CanCutAt(i))
                    {
                        CheckCut(mixed, whole, i);
                    }
                }
            }
        }

        void CheckCut(ShapingCase test, ShapedGlyphs whole, int place)
        {
            var before = test.Shape(shaper, 0, place);
            var after = test.Shape(shaper, place, test.Length - place);
            var message = $"{test.Name} cut at {place}: {Escape(test.Text)}";
            Assert.AreEqual(whole.Width, before.Width + after.Width, message);
            CollectionAssert.AreEqual(whole.Advances.ToArray(), (long[])[.. before.Advances, .. after.Advances], message);
            CompareGlyphs(whole.GetGlyphs(0, place), before.Glyphs, 0, message);
            CompareGlyphs(whole.GetGlyphs(place, test.Length), after.Glyphs, place, message);
            Assert.AreEqual(whole.Glyphs.Length, before.Glyphs.Length + after.Glyphs.Length, message);
        }

        static void CompareGlyphs(ReadOnlySpan<ShapedGlyph> expected, ReadOnlySpan<ShapedGlyph> actual, int start, string message)
        {
            Assert.AreEqual(expected.Length, actual.Length, message);
            for (var i = 0; i < expected.Length; i++)
            {
                var glyph = actual[i];
                Assert.IsTrue(expected[i].Equals(new ShapedGlyph(glyph.Id, glyph.Cluster + start, glyph.Advance, glyph.OffsetX, glyph.OffsetY)), $"{message}, glyph {i}");
            }
        }
    }

    [TestMethod]
    public void Ligature_HasTheCaretsOfTheFont()
    {
        using var shaper = new TextShaper();

        // The table GDEF of the font has 315 and 631 for ffi, and 301 for ff.
        var ligature = shaper.ShapeGlyphs("ffi", 0, 3, s_latin, false, UnicodeScript.Latin, null);
        Assert.AreEqual(1, ligature.Glyphs.Length);
        CollectionAssert.AreEqual(new[] { 315 * PartsPerUnit, (631 - 315) * PartsPerUnit, ligature.Width - 631 * PartsPerUnit }, ligature.Advances.ToArray());
        Assert.IsFalse(ligature.CanCutAt(1));

        // Marks do not change that. They have no advance of their own.
        var withMark = shaper.ShapeGlyphs("f\u0327fi\u0323", 0, 5, s_latin, false, UnicodeScript.Latin, null);
        Assert.AreEqual(withMark.Width, withMark.Advances[0] + withMark.Advances[2] + withMark.Advances[3]);

        var fromRight = shaper.ShapeGlyphs("ff", 0, 2, s_latin, true, UnicodeScript.Latin, null);
        Assert.AreEqual(1, fromRight.Glyphs.Length);
        CollectionAssert.AreEqual(new[] { fromRight.Width - 301 * PartsPerUnit, 301 * PartsPerUnit }, fromRight.Advances.ToArray());
    }

    [TestMethod]
    public void Ligature_CaretsMoveWithTheGlyph()
    {
        // GPOS: the kern feature has one lookup, moving ffi (glyph 256) by 50 units to the right.
        var positioning = Convert.FromHexString(
            "00010000000A001E002C" + "000144464C540008000400000000FFFF00010000" +
            "00016B65726E0008000000010000" + "0001000400010000000100080001000800010032000100010100");
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        var font = new Font(FontFace.Load(FontBuilder.WithTable(data, "GPOS", positioning)), 16);
        using var shaper = new TextShaper();
        var ffi = shaper.ShapeGlyphs("ffi", 0, 3, font, false, UnicodeScript.Latin, null);
        Assert.AreEqual(50 * PartsPerUnit, ffi.Glyphs[0].OffsetX);
        Assert.AreEqual((315 + 50) * PartsPerUnit, ffi.Advances[0]);
    }

    [TestMethod]
    public void Ligature_WithoutCarets_IsDividedEvenly()
    {
        using var shaper = new TextShaper();
        var font = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        var face = FontFace.Load(FontBuilder.WithTable(font, "GDEF", []));
        var ligature = shaper.ShapeGlyphs("ffi", 0, 3, new Font(face, 16), false, UnicodeScript.Latin, null);
        Assert.AreEqual(1, ligature.Glyphs.Length);
        var width = ligature.Width;
        CollectionAssert.AreEqual(new[] { width / 3, width * 2 / 3 - width / 3, width - width * 2 / 3 }, ligature.Advances.ToArray());
    }

    [TestMethod]
    public void MissingCharacters_AreKnown()
    {
        using var shaper = new TextShaper();
        var shaped = shaper.ShapeGlyphs("a\u05D0\U0001F600b", 0, 5, s_latin, false, UnicodeScript.Latin, null);
        Assert.IsTrue(shaped.HasMissingGlyphs);
        Assert.AreEqual(new TextRange(1, 4), shaped.FindMissing(0));
        Assert.AreEqual(new TextRange(1, 4), shaped.FindMissing(3), "The place is inside of what is missing.");
        Assert.AreEqual(default, shaped.FindMissing(4));
        Assert.IsFalse(shaper.ShapeGlyphs("ab", 0, 2, s_latin, false, UnicodeScript.Latin, null).HasMissingGlyphs);
    }

    [TestMethod]
    public void InvalidGlyphNumbers_AreMissing()
    {
        using var shaper = new TextShaper();
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        var face = FontFace.Load(FontBuilder.WithTable(data, "cmap", FontBuilder.CreateCharacters(('A', -1))));
        var shaped = shaper.ShapeGlyphs("A", 0, 1, new Font(face, 16), false, UnicodeScript.Latin, null);
        Assert.AreEqual(0U, shaped.Glyphs[0].Id);
        Assert.AreEqual(new TextRange(0, 1), shaped.FindMissing(0));
    }

    [TestMethod]
    public void Shape_TakesAnyText()
    {
        using var shaper = new TextShaper();
        var empty = shaper.ShapeGlyphs("", 0, 0, s_latin, false, UnicodeScript.Common, null);
        Assert.AreEqual(0, empty.Length);
        Assert.AreEqual(0, empty.Width);
        Assert.IsTrue(empty.CanCutAt(0));
        Assert.AreEqual(0, shaper.ShapeGlyphs("abc", 3, 0, s_latin, false, UnicodeScript.Latin, null).Glyphs.Length);

        var random = new Random(4);
        for (var i = 0; i < 300; i++)
        {
            // Units of all kinds, also halves of surrogate pairs and characters that nobody has assigned
            var text = string.Create(random.Next(1, 40), random, static (text, random) =>
            {
                foreach (ref var unit in text)
                {
                    unit = random.Next(3) switch
                    {
                        0 => (char)random.Next(0x10000),
                        1 => (char)random.Next(0xD800, 0xE000),
                        _ => "a\u0301\u200D\uFE0F\u0644\u0627\u0915\u094D"[random.Next(8)],
                    };
                }
            });
            var test = ShapingCase.All[random.Next(ShapingCase.All.Count)];
            var script = (UnicodeScript)random.Next(Enum.GetValues<UnicodeScript>().Length);
            var shaped = shaper.ShapeGlyphs(text, 0, text.Length, test.Font, random.Next(2) == 0, script, null);
            Assert.AreEqual(text.Length, shaped.Length);
            Assert.AreEqual(shaped.Glyphs.ToArray().Sum(glyph => (long)glyph.Advance), shaped.Width);
        }
    }

    [TestMethod]
    public void Shape_ChecksItsArguments()
    {
        var shaper = new TextShaper();
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shaper.ShapeGlyphs("abc", -1, 1, s_latin, false, UnicodeScript.Latin, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shaper.ShapeGlyphs("abc", 4, 0, s_latin, false, UnicodeScript.Latin, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shaper.ShapeGlyphs("abc", 2, 2, s_latin, false, UnicodeScript.Latin, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shaper.ShapeGlyphs("abc", 2, -1, s_latin, false, UnicodeScript.Latin, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextShaper(-1));
        shaper.Dispose();
        shaper.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => shaper.ShapeGlyphs("abc", 0, 3, s_latin, false, UnicodeScript.Latin, null));
    }

    [TestMethod]
    public void Language_ThatIsNoTag_IsIgnored()
    {
        using var shaper = new TextShaper();
        var expected = ShapingCase.Format(shaper.ShapeGlyphs("\u015F", 0, 1, s_latin, false, UnicodeScript.Latin, null), "\u015F");
        foreach (var language in new[] { "", "r\u00F4", "ro ro", "ro-", "ro--XX", "ro-abcdefghi", new string('a', 10_000), "\0" })
        {
            Assert.AreEqual(expected, ShapingCase.Format(shaper.ShapeGlyphs("\u015F", 0, 1, s_latin, false, UnicodeScript.Latin, language), "\u015F"));
        }
        foreach (var language in new[] { "ro", "RO", "ro-RO", "ro-Latn-MD", "ro-RO-x-abcdefgh-abcdefgh-abcdefgh-abcdefgh" })
        {
            Assert.AreNotEqual(expected, ShapingCase.Format(shaper.ShapeGlyphs("\u015F", 0, 1, s_latin, false, UnicodeScript.Latin, language), "\u015F"), language);
        }
    }

    [TestMethod]
    public void LongText_IsShapedAsAWhole()
    {
        using var shaper = new TextShaper();
        var text = string.Concat(Enumerable.Repeat("office AV ", 20_000));
        var shaped = shaper.ShapeGlyphs(text, 0, text.Length, s_latin, false, UnicodeScript.Latin, null);
        var once = shaper.ShapeGlyphs("office AV ", 0, 10, s_latin, false, UnicodeScript.Latin, null);
        Assert.AreEqual(once.Width * 20_000, shaped.Width);
        Assert.IsGreaterThan(int.MaxValue / 2, shaped.Width);
        Assert.AreEqual(1, shaper.Cache.Count, "The long text is not in the cache.");
    }

    [TestMethod]
    public void OneCluster_CanBeWiderThanAnInt()
    {
        using var shaper = new TextShaper();
        var text = "a" + new string('\u20DD', 60_000);
        var shaped = shaper.ShapeGlyphs(text, 0, text.Length, s_latin, false, UnicodeScript.Latin, null);
        var width = shaped.Glyphs.ToArray().Sum(glyph => (long)glyph.Advance);
        Assert.IsGreaterThan(int.MaxValue, width);
        Assert.AreEqual(width, shaped.Width);
        Assert.AreEqual(width, shaped.Advances[0]);
    }

    [TestMethod]
    public void Tracking_DependsOnTheSize()
    {
        using var shaper = new TextShaper();
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        var face = FontFace.Load(FontBuilder.WithTable(data, "trak", FontBuilder.CreateTracking(100)));
        Assert.AreNotSame(new Font(face, 10).Instance, new Font(face, 20).Instance);
        var width = shaper.ShapeGlyphs("abc", 0, 3, s_latin, false, UnicodeScript.Latin, null).Width;
        Assert.AreEqual(width, shaper.ShapeGlyphs("abc", 0, 3, new Font(face, 20), false, UnicodeScript.Latin, null).Width);
        Assert.AreEqual(width + 3 * 50 * PartsPerUnit, shaper.ShapeGlyphs("abc", 0, 3, new Font(face, 15), false, UnicodeScript.Latin, null).Width);
        Assert.AreEqual(width + 3 * 100 * PartsPerUnit, shaper.ShapeGlyphs("abc", 0, 3, new Font(face, 10), false, UnicodeScript.Latin, null).Width);
    }

    [TestMethod]
    public void HostileFont_CannotFillTheMemory()
    {
        // Each of the 24 lookups makes two letters of one: 16 millions for a single a.
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        using var shaper = new TextShaper();
        var letter = (ushort)shaper.ShapeGlyphs("a", 0, 1, s_latin, false, UnicodeScript.Latin, null).Glyphs[0].Id;
        var face = FontFace.Load(FontBuilder.WithTable(data, "GSUB", CreateDoublingLookups(letter, 24)));
        var font = new Font(face, 16);
        var shaped = shaper.ShapeGlyphs("ab\U0001F600", 0, 4, font, false, UnicodeScript.Latin, null);
        Assert.IsLessThan(100_000, shaped.Glyphs.Length);
        Assert.AreEqual(4, shaped.Length);
        Assert.AreEqual(new TextRange(0, 4), shaped.FindMissing(1));
        Assert.IsFalse(shaper.ShapeGlyphs("b", 0, 1, font, false, UnicodeScript.Latin, null).HasMissingGlyphs);
        Assert.IsFalse(shaped.CanCutAt(1), "The suffix shapes normally on its own.");

        // The shaper goes on with other fonts.
        Assert.AreEqual(2, shaper.ShapeGlyphs("ab", 0, 2, s_latin, false, UnicodeScript.Latin, null).Glyphs.Length);
    }

    [TestMethod]
    [DataRow(6, 64)]
    [DataRow(7, 0)]
    [DataRow(16, 0)]
    public void ACharacter_HasAtMost64Glyphs(int lookupCount, int glyphCount)
    {
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        using var shaper = new TextShaper();
        var letter = (ushort)shaper.ShapeGlyphs("a", 0, 1, s_latin, false, UnicodeScript.Latin, null).Glyphs[0].Id;
        var font = new Font(FontFace.Load(FontBuilder.WithTable(data, "GSUB", CreateDoublingLookups(letter, lookupCount))), 16);
        foreach (var direction in new[] { TextDirection.LeftToRight, TextDirection.RightToLeft })
        {
            // It does not matter how much other text there is, so a part of the text has the same glyphs as the text alone.
            var text = new string('b', 500) + "a" + new string('b', 500);
            var options = new ShapingOptions { Direction = direction };
            var whole = shaper.Shape(text, new(0, text.Length), font, options);
            foreach (var part in new TextRange[] { new(500, 501), new(499, 502), new(0, text.Length) })
            {
                foreach (var shaped in new[] { shaper.Shape(text, part, font, options), shaper.Cut(whole, part) })
                {
                    Assert.AreEqual(glyphCount == 0, shaped.HasMissingGlyphs);
                    Assert.AreEqual(glyphCount == 0 ? part.Length : part.Length - 1 + glyphCount, shaped.GlyphCount);
                }
            }
            Assert.IsFalse(shaper.Cut(whole, new(0, 500)).HasMissingGlyphs, "The other letters are as in any font.");
        }
    }

    [TestMethod]
    public void DamagedFonts_NeverCrash()
    {
        var random = new Random(2);
        using var shaper = new TextShaper(0);
        foreach (var group in ShapingCase.All.GroupBy(test => test.Font.Face))
        {
            var tests = group.ToArray();
            var data = File.ReadAllBytes(TestFonts.GetPath(tests[0].Name.Split(';')[0] + ".ttf"));
            for (var i = 0; i < 60; i++)
            {
                try
                {
                    var face = FontFace.Load(FontFaceTests.Damage(data, random));
                    foreach (var test in tests)
                    {
                        var shaped = shaper.ShapeGlyphs(test.Paragraph, test.Start, test.Length, new Font(face, 16, new FontOptions { Variations = test.Font.Options.Variations }), test.IsRightToLeft, test.Script, null);
                        Assert.AreEqual(test.Length, shaped.Length);
                    }
                }
                catch (InvalidDataException)
                {
                    // Nothing is left of the font.
                }
            }
        }
    }

    /// <summary>Creates a table <c>GSUB</c> with lookups that each make two of a glyph.</summary>
    internal static byte[] CreateDoublingLookups(ushort glyph, int count)
    {
        var data = new List<byte>();
        const int scriptOffset = 10;
        const int featureOffset = scriptOffset + 20;
        var lookupOffset = featureOffset + 12 + 2 * count;
        Write(1, 0, scriptOffset, featureOffset, (ushort)lookupOffset); // The version and the offsets
        Write(1); // One script
        data.AddRange("DFLT"u8);
        Write(8, 4, 0); // Its offset, the offset of its default language, no other languages
        Write(0, 0xFFFF, 1, 0); // The language: one feature, the first one
        Write(1); // One feature
        data.AddRange("ccmp"u8);
        Write(8, 0, (ushort)count);
        Write([.. Enumerable.Range(0, count).Select(i => (ushort)i)]);
        Assert.AreEqual(lookupOffset, data.Count);

        const int lookupSize = 8 + 22;
        Write((ushort)count);
        Write([.. Enumerable.Range(0, count).Select(i => (ushort)(2 + 2 * count + lookupSize * i))]);
        for (var i = 0; i < count; i++)
        {
            Write(2, 0, 1, 8); // One glyph becomes several ones. One table, 8 bytes further
            Write(1, 8, 1, 14); // The table: coverage at 8, one sequence at 14
            Write(1, 1, glyph); // The coverage
            Write(2, glyph, glyph); // The sequence
            Write(0);
        }
        return [.. data];

        void Write(params ReadOnlySpan<ushort> values)
        {
            Span<byte> bytes = stackalloc byte[2];
            foreach (var value in values)
            {
                BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
                data.AddRange(bytes);
            }
        }
    }

    private static string Escape(string text) =>
        string.Concat(text.Select(unit => unit is >= ' ' and <= '~' ? unit.ToString() : $"\\u{(int)unit:X4}"));
}
