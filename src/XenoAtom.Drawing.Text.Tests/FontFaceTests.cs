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
        Assert.ThrowsExactly<InvalidDataException>(() => FontFace.Load(new CountingMemory(new byte[100]).Memory));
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
                    var metrics = new Font(face, 12, [new("wght", 777)], []).Metrics;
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
