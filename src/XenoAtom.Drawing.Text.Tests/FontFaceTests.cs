using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Text.Tests;

// The expected values come from the tool hb-info of HarfBuzz.
[TestClass]
public sealed class FontFaceTests
{
    [TestMethod]
    [DataRow(TestFonts.NotoSans, "Noto Sans", "Regular", "Noto Sans Regular", "NotoSans-Regular", 1000, 456)]
    [DataRow(TestFonts.Inter, "Inter", "Regular", "Inter Regular", "Inter-Regular", 2048, 129)]
    [DataRow(TestFonts.Hebrew, "Noto Sans Hebrew", "Thin", "Noto Sans Hebrew Thin", "NotoSansHebrew-Thin", 1000, 73)]
    [DataRow(TestFonts.Japanese, "Noto Sans JP", "Thin", "Noto Sans JP Thin", "NotoSansJP-Thin", 1000, 566)]
    [DataRow(TestFonts.EmojiLayers, "Noto Color Emoji", "Regular", "Noto Color Emoji", "NotoColorEmoji", 1024, 256)]
    [DataRow(TestFonts.EmojiBitmaps, "Noto Color Emoji", "Regular", "Noto Color Emoji", "NotoColorEmoji", 2048, 74)]
    public void Load_ReadsTheNames(string font, string family, string style, string fullName, string postScriptName, int unitsPerEm, int glyphCount)
    {
        var face = FontFace.Load(TestFonts.GetPath(font));
        Assert.AreEqual(family, face.FamilyName);
        Assert.AreEqual(style, face.StyleName);
        Assert.AreEqual(fullName, face.FullName);
        Assert.AreEqual(postScriptName, face.PostScriptName);
        Assert.AreEqual(unitsPerEm, face.UnitsPerEm);
        Assert.AreEqual(glyphCount, face.GlyphCount);
        Assert.AreEqual(0, face.FaceIndex);
        Assert.AreEqual(1, face.FaceCount);
    }

    [TestMethod]
    public void Style_IsTheOneOfTheDefaultPlace()
    {
        Assert.AreEqual(default, FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)).Style);
        Assert.AreEqual(new FontStyle(FontWeight.Thin), FontFace.Load(TestFonts.GetPath(TestFonts.Hebrew)).Style);

        // The angle has the sign of CSS. The font counts the other way round, and a damaged one can have any number.
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.Thai));
        foreach (var (degrees, expected) in new[] { (9.5, 9.5), (-9.5, -9.5), (200.0, 90.0), (-32768.0, -90.0) })
        {
            var face = FontFace.Load(FontBuilder.WithStyle(data, "Example", slant: FontSlant.Oblique, degrees: degrees));
            Assert.AreEqual(FontStyle.CreateOblique(FontWeight.Regular, expected), face.Style);
        }
    }

    [TestMethod]
    public void Axes_AreThoseOfTheFont()
    {
        var axes = FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)).Axes;
        Assert.AreEqual(2, axes.Length);
        Assert.AreEqual("wght: 100..900", axes[0].ToString());
        Assert.AreEqual("Weight", axes[0].Name);
        Assert.AreEqual(400, axes[0].Default);
        Assert.IsFalse(axes[0].IsHidden);
        Assert.AreEqual("wdth: 62.5..100", axes[1].ToString());

        Assert.AreEqual(0, FontFace.Load(TestFonts.GetPath(TestFonts.Japanese)).Axes.Length);
    }

    [TestMethod]
    public void HasCharacter_KnowsTheCharactersOfTheFont()
    {
        var latin = FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans));
        Assert.IsTrue(latin.HasCharacter('A'));
        Assert.IsTrue(latin.HasCharacter(0xE9));
        Assert.IsFalse(latin.HasCharacter(0x5D0));
        Assert.IsFalse(latin.HasCharacter(-1));
        Assert.IsFalse(latin.HasCharacter(0xD800));
        Assert.IsFalse(latin.HasCharacter(int.MaxValue));
        Assert.IsTrue(FontFace.Load(TestFonts.GetPath(TestFonts.EmojiLayers)).HasCharacter(0x1F600));
    }

    [TestMethod]
    [DataRow(0xD800, 1)]
    [DataRow(0x110000, 1)]
    [DataRow(0x41, 456)] // One past the last glyph
    public void HasCharacter_RejectsInvalidMappings(int codePoint, int glyph)
    {
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        var face = FontFace.Load(FontBuilder.WithTable(data, "cmap", FontBuilder.CreateCharacters((codePoint, glyph))));
        Assert.IsFalse(face.HasCharacter(codePoint));
    }

    [TestMethod]
    public void HasCharacter_KnowsTheFormsOfASelector()
    {
        // A form of its own, one that is the usual one, and one that the font does not have
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        var face = FontFace.Load(FontBuilder.WithTable(data, "cmap", FontBuilder.CreateCharactersWithForms([('a', 5), ('b', 6)], (0xFE0E, 'a', 7), (0xFE0E, 'b', 0), (0xE0100, 'a', 456))));
        Assert.IsTrue(face.HasCharacter('a', 0xFE0E));
        Assert.IsTrue(face.HasCharacter('b', 0xFE0E), "The form is the one without the selector.");
        Assert.IsFalse(face.HasCharacter('c', 0xFE0E));
        Assert.IsFalse(face.HasCharacter('a', 0xFE0F));
        Assert.IsFalse(face.HasCharacter('a', 0xE0100), "The font does not have so many glyphs.");
        Assert.IsFalse(face.HasCharacter('a', -1));
        Assert.IsFalse(face.HasCharacter(-1, 0xFE0E));
        Assert.IsFalse(face.HasCharacter('a', 'b'));
        Assert.IsFalse(FontFace.Load(data).HasCharacter('a', 0xFE0E));
    }

    [TestMethod]
    public void ReadTable_CopiesTheBytes()
    {
        var data = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        byte[] table = [1, 2, 3, 4, 5];
        var face = FontFace.Load(FontBuilder.WithTable(data, "MATH", table));
        var copy = face.ReadTable(new OpenTypeTag("MATH"));
        CollectionAssert.AreEqual(table, copy);
        copy[0] = 9;
        CollectionAssert.AreEqual(table, face.ReadTable(new OpenTypeTag("MATH")));
        Assert.IsEmpty(face.ReadTable(new OpenTypeTag("math")));
        Assert.IsEmpty(FontFace.Load(data).ReadTable(new OpenTypeTag("MATH")));
    }

    [TestMethod]
    public void HasColorGlyphs_IsTrueForEmoji()
    {
        Assert.IsTrue(FontFace.Load(TestFonts.GetPath(TestFonts.EmojiLayers)).HasColorGlyphs);
        Assert.IsTrue(FontFace.Load(TestFonts.GetPath(TestFonts.EmojiBitmaps)).HasColorGlyphs);
        Assert.IsFalse(FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)).HasColorGlyphs);
    }

    [TestMethod]
    public void Load_GivesTheSameFont_FromAFileAStreamAndMemory()
    {
        var path = TestFonts.GetPath(TestFonts.Thai);
        var data = File.ReadAllBytes(path);
        using var stream = new MemoryStream([1, 2, 3, .. data]);
        stream.Position = 3;
        foreach (var face in new[] { FontFace.Load(path), FontFace.Load(stream), FontFace.Load(data) })
        {
            Assert.AreEqual("NotoSansThai-Regular", face.PostScriptName);
            Assert.AreEqual(125, face.GlyphCount);
        }
        Assert.IsTrue(stream.CanRead, "The stream stays open.");
    }

    [TestMethod]
    public void Load_TakesAFontOfACollection()
    {
        var collection = FontBuilder.CreateCollection(
            File.ReadAllBytes(TestFonts.GetPath(TestFonts.Hebrew)),
            File.ReadAllBytes(TestFonts.GetPath(TestFonts.Thai)));

        var first = FontFace.Load(collection);
        Assert.AreEqual(2, first.FaceCount);
        Assert.AreEqual("Noto Sans Hebrew", first.FamilyName);

        var second = FontFace.Load(collection, 1);
        Assert.AreEqual(1, second.FaceIndex);
        Assert.AreEqual("Noto Sans Thai", second.FamilyName);
        Assert.IsTrue(second.HasCharacter(0xE01));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FontFace.Load(collection, 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FontFace.Load(collection, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FontFace.Load(collection, 0x10000), "The upper bits have a meaning in HarfBuzz.");
    }

    [TestMethod]
    public void Load_RejectsACollectionWithMoreThanSixteenBitsOfIndices()
    {
        // All offsets but the last point to the same face. Index 65536 must not select face 0.
        var fonts = Enumerable.Repeat(new byte[8], 65_537).ToArray();
        fonts[0] = File.ReadAllBytes(TestFonts.GetPath(TestFonts.Hebrew));
        fonts[^1] = File.ReadAllBytes(TestFonts.GetPath(TestFonts.Thai));
        var collection = FontBuilder.CreateCollection(fonts);
        for (var i = 1; i < fonts.Length - 1; i++)
        {
            collection.AsSpan(12, 4).CopyTo(collection.AsSpan(12 + i * 4));
        }
        Assert.ThrowsExactly<InvalidDataException>(() => FontFace.Load(collection, 65_536));
    }

    [TestMethod]
    public void Load_RejectsWhatIsNoFont()
    {
        Assert.ThrowsExactly<InvalidDataException>(() => FontFace.Load(ReadOnlyMemory<byte>.Empty));
        Assert.ThrowsExactly<InvalidDataException>(() => FontFace.Load(Stream.Null));
        Assert.ThrowsExactly<InvalidDataException>(() => FontFace.Load("This is a text and not a font."u8.ToArray()));
        Assert.ThrowsExactly<InvalidDataException>(() => FontFace.Load(new byte[4096]));
        Assert.ThrowsExactly<InvalidDataException>(() => FontFace.Load(File.ReadAllBytes(TestFonts.GetPath(TestFonts.Thai)).AsMemory(0, 100)));
        Assert.ThrowsExactly<ArgumentNullException>(() => FontFace.Load((string)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => FontFace.Load((Stream)null!));
        Assert.ThrowsExactly<ArgumentException>(() => FontFace.Load(""));
        Assert.ThrowsExactly<FileNotFoundException>(() => FontFace.Load(TestFonts.GetPath("none.ttf")));

        var empty = Path.GetTempFileName();
        try
        {
            Assert.ThrowsExactly<InvalidDataException>(() => FontFace.Load(empty));
        }
        finally
        {
            File.Delete(empty);
        }
    }

    [TestMethod]
    public void Load_KeepsAnAlreadyPinnedArrayAlive()
    {
        var face = Load(out var array);
        GC.Collect();
        Assert.IsTrue(array.IsAlive);
        GC.KeepAlive(face);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static FontFace Load(out WeakReference array)
        {
            var bytes = File.ReadAllBytes(TestFonts.GetPath(TestFonts.Hebrew));
            var pinned = GC.AllocateArray<byte>(bytes.Length, pinned: true);
            bytes.CopyTo(pinned, 0);
            array = new WeakReference(pinned);
            return FontFace.Load(MemoryMarshal.CreateFromPinnedArray(pinned, 0, pinned.Length));
        }
    }

    [TestMethod]
    public void Load_ReleasesTheMemory_WhenNobodyUsesTheFont()
    {
        var memory = new CountingMemory(File.ReadAllBytes(TestFonts.GetPath(TestFonts.Hebrew)));
        var font = LoadAndDrop(memory);
        Collect();
        Assert.AreEqual(1, memory.PinCount, "A font keeps its face.");
        Assert.AreEqual("Noto Sans Hebrew", font.Face.FamilyName);
        GC.KeepAlive(font);

        font = null;
        Collect();
        Assert.AreEqual(0, memory.PinCount);

        // A failure releases it at once.
        var noGlyphs = new CountingMemory(FontBuilder.WithTable(File.ReadAllBytes(TestFonts.GetPath(TestFonts.Hebrew)), "maxp", []));
        Assert.ThrowsExactly<InvalidDataException>(() => FontFace.Load(noGlyphs.Memory));
        Assert.AreEqual(0, noGlyphs.PinCount);
        var invalid = new CountingMemory(new byte[100]);
        Assert.ThrowsExactly<InvalidDataException>(() => FontFace.Load(invalid.Memory));
        Assert.AreEqual(0, invalid.PinCount);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static Font LoadAndDrop(CountingMemory memory) => new(FontFace.Load(memory.Memory), 12);

        static void Collect()
        {
            for (var i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
    }

    [TestMethod]
    public void DamagedFonts_NeverCrash()
    {
        var random = new Random(1);
        var loadedCount = 0;
        foreach (var name in TestFonts.All)
        {
            var font = File.ReadAllBytes(TestFonts.GetPath(name));
            for (var i = 0; i < 100; i++)
            {
                var data = Damage(font, random);
                try
                {
                    var face = FontFace.Load(data);
                    _ = face.FamilyName + face.StyleName + face.FullName + face.PostScriptName;
                    _ = face.Style;
                    _ = face.HasCharacter('A');
                    foreach (var axis in face.Axes)
                    {
                        Assert.IsTrue(axis.Minimum <= axis.Default && axis.Default <= axis.Maximum);
                    }
                    var metrics = new Font(face, 12, new FontOptions { Variations = [new("wght", 777)] }).Metrics;
                    Assert.IsTrue(double.IsFinite(metrics.LineHeight));
                    loadedCount++;
                }
                catch (InvalidDataException)
                {
                    // Nothing is left of the font.
                }
            }
        }
        Assert.IsInRange(TestFonts.All.Count * 50, TestFonts.All.Count * 99, loadedCount, "Most fonts can still be loaded, but not all.");
    }

    [TestMethod]
    public void TryLoad_ReturnsFalseForBadDataAndThrowsForCallerErrors()
    {
        var bytes = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
        Assert.IsTrue(FontFace.TryLoad(bytes, 0, FontLoadOptions.Default, out var face));
        Assert.IsNotNull(face);
        Assert.AreEqual("Noto Sans", face.FamilyName);

        Assert.IsFalse(FontFace.TryLoad(ReadOnlyMemory<byte>.Empty, 0, FontLoadOptions.Default, out face));
        Assert.IsNull(face);
        Assert.IsFalse(FontFace.TryLoad("not a font"u8.ToArray(), 0, FontLoadOptions.Default, out face));
        Assert.IsNull(face);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FontFace.TryLoad(bytes, 99, FontLoadOptions.Default, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FontFace.TryLoad(bytes, -1, FontLoadOptions.Default, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => FontFace.TryLoad(bytes, 0, null!, out _));
    }

    /// <summary>Changes some bytes, most of them near the start of a table, where the numbers and the offsets are, and sometimes cuts the end off.</summary>
    internal static byte[] Damage(byte[] font, Random random)
    {
        var data = font.AsSpan(0, random.Next(8) == 0 ? random.Next(font.Length) : font.Length).ToArray();
        var tableCount = font[4] << 8 | font[5];
        for (var i = random.Next(1, 20); i > 0; i--)
        {
            var record = 12 + 16 * random.Next(tableCount);
            var table = BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(record + 8));
            var place = random.Next(10) == 0 ? record + random.Next(4, 16) : table + (int)Math.Pow(2, random.NextDouble() * 12);
            if (place < data.Length)
            {
                data[place] = (byte)(random.Next(3) switch { 0 => 0xFF, 1 => 0, _ => random.Next(256) });
            }
        }
        return data;
    }

    /// <summary>Memory that knows how often it is pinned.</summary>
    private sealed unsafe class CountingMemory(byte[] data) : MemoryManager<byte>
    {
        public int PinCount;

        public override Span<byte> GetSpan() => data;

        public override MemoryHandle Pin(int elementIndex = 0)
        {
            Interlocked.Increment(ref PinCount);
            var handle = GCHandle.Alloc(data, GCHandleType.Pinned);
            return new MemoryHandle((byte*)handle.AddrOfPinnedObject() + elementIndex, handle, this);
        }

        public override void Unpin() => Interlocked.Decrement(ref PinCount);

        protected override void Dispose(bool disposing)
        {
        }
    }
}
