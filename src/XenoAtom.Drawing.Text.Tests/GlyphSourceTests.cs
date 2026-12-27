using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Text.Tests;

[TestClass]
public sealed class GlyphSourceTests
{
    [TestMethod]
    public void TheFontGivesTheSameSource()
    {
        foreach (var name in TestFonts.All)
        {
            var face = FontFace.Load(TestFonts.GetPath(name));
            foreach (var size in (double[])[0, 0.1, 16, 72.25, 1e15])
            {
                Check(new Font(face, size));
                foreach (var slant in (double[])[-90, -13.1, 0, 0.1, 30, 79.99, 90])
                {
                    Check(new Font(face, size, new FontOptions
                    {
                        SyntheticBoldEm = 0.035,
                        SyntheticSlantDegrees = slant,
                        Variations = [new("wght", 2000), new("wdth", 72.5), new("zzzz", 123)],
                        PaletteColors = [new(0, Colors.Orange), new(1, Colors.Red)],
                        Features = [new("tnum")],
                        AscentOverrideEm = 0.8,
                    }));
                }
            }
        }

        static void Check(Font initial)
        {
            var source = initial.GlyphSource;
            Assert.IsTrue(Font.TryGetFont(source, out var font));
            Assert.AreSame(initial.Face, font.Face);
            Assert.AreSame(source, font.GlyphSource);
            Assert.AreSame(source, new Font(font.Face, font.Size, font.Options).GlyphSource);
            Assert.AreEqual(font.Face.Axes.Length, font.Options.Variations.Length);
            Assert.IsTrue(font.Options.Features.IsEmpty);
            Assert.IsNull(font.Options.AscentOverrideEm);
        }
    }

    [TestMethod]
    public void RepeatedAxisTagsKeepTheirIndividualCoordinates()
    {
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        Check(FontBuilder.CreateAxes(("wght", 100, 400, 900), ("wght", 100, 600, 900)), default);
        Check(FontBuilder.CreateAxes(("wght", 100, 400, 900), ("wght", 100, 400, 500)), new FontOptions { Variations = [new("wght", 800)] });
        Check(FontBuilder.CreateAxes(("wght", 100, 400, 500), ("wght", 700, 800, 900)), new FontOptions { Variations = [new("wght", 650)] });

        void Check(byte[] axes, FontOptions options)
        {
            var face = FontFace.Load(FontBuilder.WithTable(data, "fvar", axes));
            var source = new Font(face, 16, options).GlyphSource;
            Assert.IsTrue(Font.TryGetFont(source, out var font));
            Assert.AreSame(source, new Font(font.Face, font.Size, font.Options).GlyphSource);
        }
    }

    [TestMethod]
    public void OpticalSizeAndTrackingAreIndependentOfTheRunSize()
    {
        var bytes = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        bytes = FontBuilder.WithTable(bytes, "fvar", FontBuilder.CreateAxes(("opsz", 8, 14, 72)));
        bytes = FontBuilder.WithTable(bytes, "trak", new byte[16]);
        bytes = FontBuilder.WithTable(bytes, "CPAL", ColorTables.CreatePalettes(new ColorRgba8[] { new(0, 255, 0, 255) }, new ColorRgba8[] { new(0, 0, 255, 255) }));
        var face = FontFace.Load(bytes);
        foreach (var size in (double[])[0, 0.1, 17.45, 80, 2e8])
        {
            var source = new Font(face, size, new FontOptions { Palette = 1, PaletteColors = [new(0, Colors.Red)] }).GlyphSource;
            var run = new GlyphRun(source, 50, [1], [default]);
            Assert.IsTrue(Font.TryGetFont(run.Source, out var font));
            Assert.AreEqual((double)(float)Math.Min(size, 1 << 20), font.Size);
            Assert.AreEqual(50, run.Size);
            Assert.AreEqual(new FontVariation("opsz", (float)(size == 0 ? 14 : Math.Clamp(size, 8, 72))), font.Options.Variations[0]);
            Assert.AreEqual(1, font.Options.Palette);
            Assert.AreEqual(new FontPaletteColor(0, Colors.Red), font.Options.PaletteColors[0]);
            Assert.AreSame(source, new Font(font.Face, font.Size, font.Options).GlyphSource);
        }
    }

    [TestMethod]
    public void AForeignGlyphSourceHasNoFont()
    {
        Assert.IsFalse(Font.TryGetFont(new InventedFont(), out var font));
        Assert.IsNull(font);
        Assert.ThrowsExactly<ArgumentNullException>(() => Font.TryGetFont(null!, out _));
    }

    [TestMethod]
    public void DataContainsTheWholeFile()
    {
        var path = TestFonts.GetPath(TestFonts.NotoSans);
        var bytes = File.ReadAllBytes(path);
        Check(FontFace.Load(path), bytes, 0);
        Check(FontFace.Load(new MemoryStream(bytes)), bytes, 0);
        var collection = FontBuilder.CreateCollection(bytes, File.ReadAllBytes(TestFonts.GetPath(TestFonts.Hebrew)));
        Check(FontFace.Load(collection, 1), collection, 1);

        static void Check(FontFace face, byte[] expected, int index)
        {
            Assert.AreEqual(index, face.FaceIndex);
            Assert.AreEqual(expected.Length, face.DataLength);
            var copy = new byte[face.DataLength + 1];
            copy[^1] = 123;
            face.CopyDataTo(copy);
            Assert.IsTrue(expected.AsSpan().SequenceEqual(copy.AsSpan(0, face.DataLength)));
            Assert.AreEqual((byte)123, copy[^1]);
            Assert.ThrowsExactly<ArgumentException>(() => face.CopyDataTo(copy.AsSpan(0, face.DataLength - 1)));
            Assert.AreEqual(face.FullName, FontFace.Load(copy.AsMemory(0, face.DataLength), index).FullName);
        }
    }

    [TestMethod]
    [DataRow("Features-fonttools.woff", 0)]
    [DataRow("Features-google.woff2", 0)]
    [DataRow("Collection-google.woff2", 1)]
    public void WebFontsGiveUnpackedData(string name, int index)
    {
        var face = FontFace.Load(TestFonts.GetPath("Packed/" + name), index);
        var bytes = new byte[face.DataLength];
        face.CopyDataTo(bytes);
        Assert.IsFalse(bytes.AsSpan().StartsWith("wOFF"u8));
        Assert.IsFalse(bytes.AsSpan().StartsWith("wOF2"u8));
        var second = FontFace.Load(bytes, face.FaceIndex);
        Assert.AreEqual(face.FullName, second.FullName);
        Assert.AreEqual(face.FaceCount, second.FaceCount);
        Assert.AreEqual(face.GlyphCount, second.GlyphCount);
    }
}
