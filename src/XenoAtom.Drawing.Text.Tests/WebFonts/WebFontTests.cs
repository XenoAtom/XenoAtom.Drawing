using System.Buffers;
using System.Buffers.Binary;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.WebFonts;

namespace XenoAtom.Drawing.Text.Tests.WebFonts;

// Two other programs have packed the fonts, see eng/fonts/pack.py. The plan 15 says how the conformance tests of both formats were run.
[TestClass]
public sealed class WebFontTests
{
    private const string Google = "Features-google.woff2", FontTools = "Features-fonttools.woff2", Woff = "Features-fonttools.woff", Collection = "Collection-google.woff2";

    // The composed glyphs begin with this one.
    private const int ComposedGlyph = 38;

    // Where the lengths of the seven parts of the outlines are, and where the first part begins: two bytes for each glyph.
    private const int PartLengths = 8, ContourCounts = 36;

    private static readonly SortedDictionary<string, byte[]> s_features = FontBuilder.ReadTables(Read("Features.ttf"));

    [TestMethod]
    [DataRow(Google)]
    [DataRow(FontTools)]
    [DataRow(Woff)]
    public void AFont_ComesBackAsItWas(string name)
    {
        var font = WebFont.Unpack(Read(name), int.MaxValue);
        CheckSame(s_features, font);
        Assert.AreEqual(0xB1B0AFBA, GetSum(font), "The sum of a whole font is always this number");
        CheckSums(font, 0);
    }

    private static void CheckSums(byte[] font, int start)
    {
        for (var i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(start + 4)); i++)
        {
            var entry = font.AsSpan(start + 12 + 16 * i, 16);
            var table = font.AsSpan(BinaryPrimitives.ReadInt32BigEndian(entry[8..]), BinaryPrimitives.ReadInt32BigEndian(entry[12..])).ToArray();
            if (entry.StartsWith("head"u8))
            {
                table.AsSpan(8, 4).Clear(); // The sum of the font does not count here.
            }
            Assert.AreEqual(GetSum(table), BinaryPrimitives.ReadUInt32BigEndian(entry[4..]));
        }
    }

    [TestMethod]
    public void EachFont_CanBePackedAsItIs()
    {
        // With each table as it is in the font, both formats give back the same bytes. This also has bitmaps, and an outline of PostScript in the fonts of tests.
        foreach (var name in TestFonts.All)
        {
            var tables = FontBuilder.ReadTables(File.ReadAllBytes(TestFonts.GetPath(name)));
            tables["odd "] = [1, 2, 3, 4, 5]; // No known tag, and a length that is no multiple of 4
            tables["none"] = [];
            CheckSame(tables, WebFont.Unpack(WoffFile.Create(tables), int.MaxValue));
            CheckSame(tables, WebFont.Unpack(CreatePlain(tables).Write(), int.MaxValue));
        }
    }

    [TestMethod]
    public void Load_ReadsPackedFonts()
    {
        var expected = FontFace.Load(TestFonts.GetPath("Packed/Features.ttf"));
        foreach (var name in new[] { Google, FontTools, Woff })
        {
            // Nothing uses the memory or the file after that.
            var data = Read(name);
            var file = Path.GetTempFileName();
            File.WriteAllBytes(file, data);
            FontFace[] faces =
            [
                FontFace.Load(file), FontFace.Load(file, 0), FontFace.Load(file, 0, new()), FontFace.Load(new MemoryStream(data)),
                FontFace.Load(new MemoryStream(data), 0, new()), FontFace.Load(data), FontFace.Load(data, 0, FontLoadOptions.Default),
            ];
            File.Delete(file);
            Assert.IsFalse(File.Exists(file));
            data.AsSpan().Clear();
            foreach (var face in faces)
            {
                Assert.AreEqual((1, 0, expected.FullName), (face.FaceCount, face.FaceIndex, face.FullName));
                CheckGlyphs(expected, face);
            }
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FontFace.Load(Read(name), 1));
        }
    }

    [TestMethod]
    public void ACollection_HasAllItsFonts()
    {
        var data = Read(Collection);
        var features = FontFace.Load(TestFonts.GetPath("Packed/Features.ttf"));
        var expected = new[] { (features.FamilyName, features), ("Second", features), ("Noto Sans Hebrew", FontFace.Load(TestFonts.GetPath(TestFonts.Hebrew))) };
        for (var i = 0; i < expected.Length; i++)
        {
            var face = FontFace.Load(data, i);
            Assert.AreEqual((3, i, expected[i].Item1), (face.FaceCount, face.FaceIndex, face.FamilyName));
            CheckGlyphs(expected[i].Item2, face);
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FontFace.Load(data, 3));

        // The first two share their outlines.
        var file = WebFont.Unpack(data, int.MaxValue);
        Assert.IsLessThan(Read("Features.ttf").Length * 1.2 + new FileInfo(TestFonts.GetPath(TestFonts.Hebrew)).Length, file.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            CheckSums(file, GetStart(file, i));
        }
    }

    [TestMethod]
    public void ACollection_WithBothFormsOfPlaces_StartsEachGlyphAtItsPlace()
    {
        // The three places of the first font take six bytes, so the outlines of the second one do not begin at a multiple of four bytes.
        var file = CreateCollection([0, 1, 2], [3, 4, 5]);
        foreach (var hasLongOffsets in new[] { false, true })
        {
            file.Add("head", CreateHeader(hasLongOffsets));
            AddPoints(file, hasLongOffsets);
        }
        var font = WebFont.Unpack(file.Write(), int.MaxValue);
        CollectionAssert.AreEqual((byte[])[0, 0, 0, 8, 0, 16], GetTable(font, 0, "loca"), "Halves of the places");
        CollectionAssert.AreEqual((byte[])[0, 0, 0, 0, 0, 0, 0, 16, 0, 0, 0, 32], GetTable(font, 1, "loca"));
        CollectionAssert.AreEqual(GetTable(font, 0, "glyf"), GetTable(font, 1, "glyf"));
    }

    [TestMethod]
    public void ASharedTable_IsDescribedInOneWay()
    {
        // Both fonts share the outlines and the widths. The second one can have other numbers for them.
        Assert.IsNotEmpty(WebFont.Unpack(Create(false, 1), int.MaxValue));
        Assert.ThrowsExactly<InvalidDataException>(() => WebFont.Unpack(Create(true, 1), int.MaxValue));
        Assert.ThrowsExactly<InvalidDataException>(() => WebFont.Unpack(Create(false, 2), int.MaxValue));

        static byte[] Create(bool hasLongOffsets, byte widthCount)
        {
            var file = CreateCollection([0, 1, 2, 3, 4, 5], [6, 1, 2, 7, 4, 5]);
            file.Add("head", CreateHeader(hasLongOffsets: false));
            AddPoints(file, hasLongOffsets: false);
            file.Add("hhea", [.. new byte[35], 1]);
            file.Add("hmtx", [3, 1, 2], form: 1, length: 6); // One width for both glyphs
            file.Add("maxp", [0, 0, 0, 0, 0, 2]);
            file.Add("head", CreateHeader(hasLongOffsets));
            file.Add("hhea", [.. new byte[35], widthCount]);
            return file.Write();
        }
    }

    [TestMethod]
    public void ACollection_CannotHaveMoreHeadersThanAllowed()
    {
        // Each font takes few bytes in the file and many more in the unpacked one, and in the lists of the reader.
        var tables = Enumerable.Range(0, 200).Select(static i => (byte)i).ToArray();
        var file = CreateCollection([.. Enumerable.Repeat(tables, 250)]);
        foreach (var number in tables)
        {
            file.Add($"t{number:000}", []);
        }
        var data = file.Write();
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.ThrowsExactly<InvalidDataException>(() => WebFont.Unpack(data, 10_000));
        Assert.IsLessThan(50_000, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.HasCount(12 + 250 * (4 + 12 + 16 * 200), WebFont.Unpack(data, 1 << 20));
    }

    [TestMethod]
    [DataRow(1 << 12)]
    [DataRow(1 << 16)]
    [DataRow((1 << 20) - 1)]
    [DataRow(1 << 20)]
    [DataRow((1 << 20) + 1)]
    public void Content_CanFillItsMemoryExactly(int length)
    {
        // The memory for the content grows, and has a power of two bytes.
        var random = new RandomNumbers(length);
        foreach (var isRandom in new[] { false, true })
        {
            var data = new byte[length];
            for (var i = 0; i < length && isRandom; i++)
            {
                data[i] = (byte)random.NextInt(256);
            }
            var file = new Woff2File();
            file.Add("data", data);
            CollectionAssert.AreEqual(data, FontBuilder.ReadTables(WebFont.Unpack(file.Write(), int.MaxValue))["data"]);
        }
    }

    [TestMethod]
    public void Blocks_BehindTheFont_AreLeftOut()
    {
        byte[] some = [1, 2, 3, 4, 5], others = [6, 7, 8, 9];
        foreach (var (description, privateBlock) in new[] { (some, others), (others, some), (some, []), ([], some), ([], others) })
        {
            CheckSame(s_features, WebFont.Unpack(WoffFile.Create(s_features, description, privateBlock), int.MaxValue));
            var file = Woff2File.Read(Read(Google));
            file.Blocks = (description, privateBlock);
            CheckSame(s_features, WebFont.Unpack(file.Write(), int.MaxValue));
        }
    }

    [TestMethod]
    public void Woff_WhatBrowsersAccept()
    {
        // The last part without the zeros behind it. One conformance test wants an error, but no browser gives one.
        var file = WoffFile.Create(s_features, [], [1, 2, 3, 4, 5])[..^3];
        WoffFile.Add(file, 8, -3);
        CheckSame(s_features, WebFont.Unpack(file, int.MaxValue));

        // The sum of a table, which is computed again, and the version of the font for people
        file = WoffFile.Create(s_features);
        WoffFile.Add(file, WoffFile.GetEntry(file, 0) + 16, 1);
        file[21] = 7;
        Assert.AreEqual(0xB1B0AFBA, GetSum(WebFont.Unpack(file, int.MaxValue)));
    }

    [TestMethod]
    public void Woff_WhatIsDamaged()
    {
        const int headerLength = 44, place = 4, packedLength = 8, unpackedLength = 12;
        var good = WoffFile.Create(s_features);
        var tables = s_features.Values.ToArray();
        var last = tables.Length - 1;
        var firstTable = headerLength + 20 * tables.Length;
        var packed = Enumerable.Range(0, tables.Length).First(i => Get(good, i, packedLength) < tables[i].Length - 8); // One that is compressed
        var plain = Enumerable.Range(0, tables.Length).First(i => Get(good, i, packedLength) == tables[i].Length);
        Assert.IsNotEmpty(WebFont.Unpack(good, int.MaxValue));

        Check("The length", file => WoffFile.Add(file, 8, 4));
        Check("The length", file => WoffFile.Add(file, 8, -4));
        Check("The reserved number", static file => file[15] = 1);
        Check("No tables", static file => file.AsSpan(12, 2).Clear());
        Check("Too many tables", static file => file.AsSpan(12, 2).Fill(255));
        Check("The kind of the font", static file => "ttcf"u8.CopyTo(file.AsSpan(4)));
        Check("The length of the font", static file => WoffFile.Add(file, 16, 4));
        Check("The length of the font", static file => WoffFile.Add(file, 16, -4));
        CheckOther("A gap before the tables", WoffFile.Insert(good, firstTable, 4));
        CheckOther("A gap between tables", WoffFile.Insert(good, Get(good, 2, place), 4));
        CheckOther("A gap at the end", WoffFile.Insert(good, good.Length, 4));
        CheckOther("A gap before a block", WoffFile.Insert(WoffFile.Create(s_features, [1, 2, 3, 4]), good.Length, 4));
        CheckOther("The file ends too early", good[..^4]);
        CheckOther("The header ends too early", good[..40]);
        CheckOther("Only the signature", good[..4]);
        Check("Two tables at one place", file => WoffFile.Add(file, WoffFile.GetEntry(file, 1) + place, Get(file, 0, place) - Get(file, 1, place)));
        Check("A table outside of the file", file => WoffFile.Add(file, WoffFile.GetEntry(file, last) + place, file.Length));
        Check("A table that ends outside", file => ChangeLength(file, last, packedLength, 4));
        Check("A table twice", static file => file.AsSpan(WoffFile.GetEntry(file, 0), 4).CopyTo(file.AsSpan(WoffFile.GetEntry(file, 1))));
        Check("A table is longer", file => ChangeLength(file, packed, unpackedLength, 4));
        Check("A table is shorter", file => ChangeLength(file, packed, unpackedLength, -4));
        Check("A table is shorter than in the file", file => ChangeLength(file, plain, unpackedLength, -4));
        Check("A table that is not compressed", file => ChangeLength(file, plain, unpackedLength, 4));
        Check("Damaged data", file => file[Get(file, packed, place) + 9] ^= 0x55);
        Check("A damaged sum of the data", file => file[Get(file, packed, place) + Get(file, packed, packedLength) - 1] ^= 1);

        void Check(string message, Action<byte[]> change)
        {
            byte[] file = [.. good];
            change(file);
            CheckOther(message, file);
        }

        static void CheckOther(string message, byte[] file) => Assert.ThrowsExactly<InvalidDataException>(() => WebFont.Unpack(file, int.MaxValue), message);

        static int Get(byte[] file, int table, int number) => BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(WoffFile.GetEntry(file, table) + number));

        static void ChangeLength(byte[] file, int table, int number, int change)
        {
            WoffFile.Add(file, WoffFile.GetEntry(file, table) + number, change);
            if (number == unpackedLength)
            {
                WoffFile.Add(file, 16, change); // So that this is not the error
            }
        }
    }

    [TestMethod]
    public void Woff2_WhatBrowsersAccept()
    {
        // The reserved number, the length of the font, and the version of the font for people
        var data = Read(Google);
        data[15] = 1;
        data.AsSpan(16, 4).Fill(255);
        data[25] = 7;
        CheckSame(s_features, WebFont.Unpack(data, int.MaxValue));

        // The length that the outlines had is only a hint.
        var file = Woff2File.Read(data);
        file.Change("glyf", static table => table with { Length = 1 });
        CheckSame(s_features, WebFont.Unpack(file.Write(), int.MaxValue));

        // The tables in any order
        file = CreatePlain(s_features.Reverse());
        CheckSame(s_features, WebFont.Unpack(file.Write(), int.MaxValue));

        // A contour without points behind another one: it ends where that one ends.
        file = new Woff2File();
        file.Add("head", CreateHeader(hasLongOffsets: true));
        AddOutlines(file, 1, hasLongOffsets: true, [0, 2], [1, 0], [10], [0, 0], [], new byte[4], []);
        var glyph = GetTable(WebFont.Unpack(file.Write(), int.MaxValue), 0, "glyf");
        CollectionAssert.AreEqual((byte[])[0, 0, 0, 0], glyph[10..14]);
    }

    [TestMethod]
    public void Woff2_WhatIsDamaged()
    {
        var google = Read(Google);
        Check("The length", static file => WoffFile.Add(file, 8, 4));
        Check("No tables", static file => file.AsSpan(12, 2).Clear());
        Check("Too many tables", static file => file.AsSpan(12, 2).Fill(255));
        Check("The kind of the font", static file => file[4] = 1);
        Check("A collection without its fonts", static file => "ttcf"u8.CopyTo(file.AsSpan(4)));
        Check("Less data", static file => WoffFile.Add(file, 20, -4));
        Check("More data", static file => WoffFile.Add(file, 20, 4));
        CheckFile("The file ends too early", google[..^4]);
        CheckFile("The header ends too early", google[..40]);
        CheckFile("A gap at the end", WoffFile.Insert(google, google.Length, 4));
        CheckFile("A zero before a length", WithFirstLength(0x80, google[49]));
        CheckFile("A length that is too large", WithFirstLength(0x90, 0x80, 0x80, 0x80, 0));
        CheckFile("A length that has no end", WithFirstLength(0x81, 0x80, 0x80, 0x80, 0x80, 0));

        Change("Content that is too short", static file => file.Content = file.Content[..^1]);
        Change("Content that is too long", static file => file.Content = [.. file.Content, 0]);
        Change("A table twice", static file => file.Add("GDEF", [0, 0]));
        Change("Another form of a table that has none", static file => file.Change("name", static table => table with { Form = 1, TransformedLength = table.Length }));
        Change("Another form of the outlines", static file => file.Change("glyf", static table => table with { Form = 1 }));
        Change("Another form of the places", static file => file.Change("loca", static table => table with { Form = 1 }));
        Change("Another form of the widths", static file => file.Change("hmtx", static table => table with { Form = 2, TransformedLength = table.Length }));
        Change("Places with content", static file =>
        {
            file.Change("loca", static table => table with { TransformedLength = 4 });
            file.Content = [.. file.Content, 0, 0, 0, 0];
        });
        Change("A wrong number of places", static file => file.Change("loca", static table => table with { Length = table.Length + 4 }));
        Change("Places without outlines", static file => file.Change("glyf", static table => new("glyF", 0, (uint)table.ContentLength, null)));
        Change("Outlines without places", static file => file.Change("loca", static _ => new("locA", 0, 0, null)));
        Change("Only the places have another form", static file => file.Change("glyf", static table => new("glyf", 3, (uint)table.ContentLength, null)));
        Change("No header", static file => file.Change("head", static table => table with { Tag = "heaD" }));

        Change("Places in another form than the header says", static file => file.GetTable("head")[51] ^= 1);
        Change("Places in an unknown form", static file => file.GetTable("glyf")[7] = 2);
        Change("Places in a form that the header does not know", static file => file.GetTable("head")[50] = 1);
        Change("More glyphs", static file => file.GetTable("glyf")[5]++);
        Change("A part that is too long", static file => file.GetTable("glyf").Slice(PartLengths, 4).Fill(255));
        Change("A glyph of an unknown kind", static file => BinaryPrimitives.WriteInt16BigEndian(file.GetTable("glyf")[ContourCounts..], -2));
        Change("A glyph with too many contours", static file => BinaryPrimitives.WriteInt16BigEndian(file.GetTable("glyf")[ContourCounts..], short.MaxValue));
        Change("A composed glyph without a box", static file => GetBoxBits(file)[ComposedGlyph / 8] &= unchecked((byte)~(0x80 >> ComposedGlyph % 8)));
        Change("An empty glyph with a box", static file => GetBoxBits(file)[0] |= 0x80 >> 1);
        Assert.AreEqual("", GlyphTable.Describe(s_features)[1], "The space");

        var points = new Woff2File();
        points.Add("head", CreateHeader(hasLongOffsets: true));
        AddOutlines(points, 1, hasLongOffsets: true, [0, 1], [0], [], [0], [], new byte[4], []);
        CheckFile("A glyph that begins with a contour without points", points.Write());

        void Check(string message, Action<byte[]> change)
        {
            byte[] file = [.. google];
            change(file);
            CheckFile(message, file);
        }

        static void Change(string message, Action<Woff2File> change)
        {
            var file = Woff2File.Read(Read(Google));
            change(file);
            CheckFile(message, file.Write());
        }

        static void CheckFile(string message, byte[] file) => Assert.ThrowsExactly<InvalidDataException>(() => WebFont.Unpack(file, int.MaxValue), message);

        // The first table has a known tag, and a length below 128.
        byte[] WithFirstLength(params ReadOnlySpan<byte> bytes)
        {
            byte[] file = [.. google[..49], .. bytes, .. google[50..].AsSpan().TrimEnd((byte)0)];
            file = [.. file, .. new byte[-file.Length & 3]];
            WoffFile.Add(file, 8, file.Length - google.Length);
            return file;
        }

        static Span<byte> GetBoxBits(Woff2File file)
        {
            var table = file.GetTable("glyf");
            var place = ContourCounts;
            for (var part = 0; part < 5; part++)
            {
                place += BinaryPrimitives.ReadInt32BigEndian(table[(PartLengths + 4 * part)..]);
            }
            return table[place..];
        }
    }

    [TestMethod]
    public void Woff2_DamagedCollections()
    {
        // The version, the number of fonts, and for each font the number of tables, its kind and the numbers of the tables
        const int version = 0, fontCount = 4, tableCount = 5, kind = 6, firstTable = 10;
        var good = Woff2File.Read(Read(Collection));
        Assert.AreEqual(3, good.Fonts[fontCount]);
        Check("The version", static file => file.Fonts[version + 1] = 3);
        Check("No fonts", static file => file.Fonts[fontCount] = 0);
        Check("Too many fonts", static file => file.Fonts[fontCount] = 252);
        Check("A font without tables", static file => file.Fonts = [.. file.Fonts[..tableCount], 0, .. file.Fonts[kind..firstTable], .. file.Fonts[(firstTable + file.Fonts[tableCount])..]]);
        Check("Too many tables", static file => file.Fonts[tableCount] = 252);
        Check("The kind of a font", static file => file.Fonts[kind] = 9);
        Check("A table that does not exist", static file => file.Fonts[firstTable] = 200);
        Check("A table twice", static file => file.Fonts[firstTable] = file.Fonts[firstTable + 1]);

        // The first font gets the places of the third one.
        var places = Enumerable.Range(0, good.Tables.Count).Where(i => good.Tables[i].Tag == "loca").ToArray();
        Assert.HasCount(2, places);
        Check("Places of another font", file => file.Fonts[Array.IndexOf(file.Fonts, (byte)places[0], firstTable)] = (byte)places[1]);

        static void Check(string message, Action<Woff2File> change)
        {
            var file = Woff2File.Read(Read(Collection));
            change(file);
            Assert.ThrowsExactly<InvalidDataException>(() => WebFont.Unpack(file.Write(), int.MaxValue), message);
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Widths_WithoutLeftSides_GetThemFromTheOutlines(int form)
    {
        // The first glyphs have a width and a left side, the others only a left side. One flag for each group says that the sides are not there.
        var widths = s_features["hmtx"];
        var count = BinaryPrimitives.ReadUInt16BigEndian(s_features["hhea"].AsSpan(34));
        var data = new List<byte> { (byte)form };
        data.AddRange(Enumerable.Range(0, count).SelectMany(i => widths[(4 * i)..(4 * i + 2)]));
        data.AddRange((form & 1) == 0 ? Enumerable.Range(0, count).SelectMany(i => widths[(4 * i + 2)..(4 * i + 4)]) : []);
        data.AddRange((form & 2) == 0 ? widths[(4 * count)..] : []);
        Assert.IsInRange(20, 60, count);

        // The outlines can have the form of the font too.
        foreach (var hasPlainOutlines in new[] { false, true })
        {
            var source = hasPlainOutlines ? CreatePlain(s_features) : Woff2File.Read(Read(Google));
            CheckSame(s_features, WebFont.Unpack(WithWidths(source, [.. data]).Write(), int.MaxValue));
        }

        // Some fonts have zeros behind their last place. They are not one more glyph.
        var longer = new SortedDictionary<string, byte[]>(s_features, StringComparer.Ordinal) { ["loca"] = [.. s_features["loca"], 0, 0, 0, 0] };
        var unpacked = FontBuilder.ReadTables(WebFont.Unpack(WithWidths(CreatePlain(longer), [.. data]).Write(), int.MaxValue));
        CollectionAssert.AreEqual(widths, unpacked["hmtx"]);
        CollectionAssert.AreEqual(longer["loca"], unpacked["loca"]);

        foreach (var (message, damaged) in new (string, byte[])[] { ("None is left out", [0, .. data[1..]]), ("Unknown", [(byte)(form | 4), .. data[1..]]), ("Too short", [.. data[..^1]]) })
        {
            var file = WithWidths(Woff2File.Read(Read(Google)), damaged);
            Assert.ThrowsExactly<InvalidDataException>(() => WebFont.Unpack(file.Write(), int.MaxValue), message);
        }
        var wrongCount = WithWidths(Woff2File.Read(Read(Google)), [.. data]);
        wrongCount.GetTable("hhea").Slice(34, 2).Clear();
        Assert.ThrowsExactly<InvalidDataException>(() => WebFont.Unpack(wrongCount.Write(), int.MaxValue));

        static Woff2File WithWidths(Woff2File file, byte[] data)
        {
            var result = new Woff2File();
            foreach (var table in file.Tables)
            {
                if (table.Tag != "hmtx")
                {
                    result.Add(table.Tag, file.GetTable(table.Tag).ToArray(), table.Form, table.Length);
                }
            }
            result.Add("hmtx", data, form: 1, length: 1);
            return result;
        }
    }

    [TestMethod]
    public void EachFormOfAStep_IsTheOneOfTheSpecification()
    {
        // The table "Triplet Encoding" has 128 rows: how many bits both numbers have, what is added to them, and their signs. Each glyph has two points.
        List<(int BitsX, int BitsY, int AddedX, int AddedY, int SignX, int SignY)> rows = [];
        rows.AddRange(from added in (int[])[0, 256, 512, 768, 1024] from sign in (int[])[-1, 1] select (0, 8, 0, added, 0, sign));
        rows.AddRange(from added in (int[])[0, 256, 512, 768, 1024] from sign in (int[])[-1, 1] select (8, 0, added, 0, sign, 0));
        rows.AddRange(from x in (int[])[1, 17, 33, 49] from y in (int[])[1, 17, 33, 49] from signY in (int[])[-1, 1] from signX in (int[])[-1, 1] select (4, 4, x, y, signX, signY));
        rows.AddRange(from x in (int[])[1, 257, 513] from y in (int[])[1, 257, 513] from signY in (int[])[-1, 1] from signX in (int[])[-1, 1] select (8, 8, x, y, signX, signY));
        rows.AddRange(from bits in (int[])[12, 16] from signY in (int[])[-1, 1] from signX in (int[])[-1, 1] select (bits, bits, 0, 0, signX, signY));
        Assert.HasCount(128, rows);

        var random = new RandomNumbers(3);
        List<byte> flags = [], coordinates = [];
        var expected = new List<(int X, int Y, bool IsOnCurve)>();
        for (var i = 0; i < 2 * rows.Count; i++)
        {
            var row = rows[i / 2];
            var isLargest = i % 16 < 8;
            var (x, y) = (Get(row.BitsX), Get(row.BitsY));
            var isOnCurve = random.NextInt(2) == 0;
            flags.Add((byte)(i / 2 | (isOnCurve ? 0 : 128)));
            var bits = (long)x << row.BitsY | (uint)y;
            for (var shift = row.BitsX + row.BitsY - 8; shift >= 0; shift -= 8)
            {
                coordinates.Add((byte)(bits >> shift));
            }
            coordinates.AddRange(i % 2 == 1 ? [0] : []); // The number of instructions
            expected.Add((row.SignX * (x + row.AddedX), row.SignY * (y + row.AddedY), isOnCurve));

            int Get(int bitCount) => isLargest ? (1 << Math.Min(bitCount, 14)) - 1 : random.NextInt(1 << Math.Min(bitCount, 14));
        }

        byte[] contourCounts = [.. Enumerable.Repeat((byte[])[0, 1], rows.Count).SelectMany(static x => x)], pointCounts = [.. Enumerable.Repeat((byte)2, rows.Count)];
        var file = new Woff2File();
        file.Add("head", CreateHeader(hasLongOffsets: true));
        AddOutlines(file, rows.Count, hasLongOffsets: true, contourCounts, pointCounts, [.. flags], [.. coordinates], [], new byte[16], []);

        var tables = FontBuilder.ReadTables(WebFont.Unpack(file.Write(), int.MaxValue));
        for (var i = 0; i < rows.Count; i++)
        {
            var (first, step) = (expected[2 * i], expected[2 * i + 1]);
            var glyph = GlyphTable.GetGlyph(tables, i).ToArray();
            var points = GlyphTable.ReadPoints(glyph);
            CollectionAssert.AreEqual(new[] { first, (first.X + step.X, first.Y + step.Y, step.IsOnCurve) }, points, $"Code {i}");
            int[] box = [points.Min(static point => point.X), points.Min(static point => point.Y), points.Max(static point => point.X), points.Max(static point => point.Y)];
            CollectionAssert.AreEqual(box, Enumerable.Range(0, 4).Select(j => (int)BinaryPrimitives.ReadInt16BigEndian(glyph.AsSpan(2 + 2 * j))).ToArray());
        }
    }

    [TestMethod]
    public void TheLimit_IsTheSizeOfTheFont()
    {
        foreach (var name in new[] { Google, FontTools, Woff, Collection })
        {
            var data = Read(name);
            var size = WebFont.Unpack(data, int.MaxValue).Length;
            Assert.IsNotNull(FontFace.Load(data, 0, new() { MaxUnpackedBytes = size }));
            Assert.ThrowsExactly<InvalidDataException>(() => FontFace.Load(data, 0, new() { MaxUnpackedBytes = size - 1 }));
            Assert.ThrowsExactly<InvalidDataException>(() => FontFace.Load(new MemoryStream(data), 0, new() { MaxUnpackedBytes = 1 }));
            Assert.ThrowsExactly<InvalidDataException>(() => FontFace.Load(TestFonts.GetPath("Packed/" + name), 0, new() { MaxUnpackedBytes = 1000 }));
        }

        // A font that is not packed takes no memory besides.
        Assert.IsNotNull(FontFace.Load(Read("Features.ttf"), 0, new() { MaxUnpackedBytes = 1 }));
        Assert.AreEqual(128L << 20, FontLoadOptions.Default.MaxUnpackedBytes);
        Assert.AreEqual(4L << 30, new FontLoadOptions { MaxUnpackedBytes = 4L << 30 }.MaxUnpackedBytes);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new FontLoadOptions { MaxUnpackedBytes = 0 });
        Assert.ThrowsExactly<ArgumentNullException>(static () => FontFace.Load(Read(Woff), 0, null!));
        Assert.ThrowsExactly<ArgumentNullException>(static () => FontFace.Load(new MemoryStream(), 0, null!));
        Assert.ThrowsExactly<ArgumentNullException>(static () => FontFace.Load("font.woff2", 0, null!));
    }

    [TestMethod]
    public void ASmallFile_DoesNotGetMuchMemory()
    {
        // 32 MB of zeros take few bytes in both formats.
        var tables = new SortedDictionary<string, byte[]>(s_features, StringComparer.Ordinal) { ["zero"] = new byte[32 << 20] };
        byte[][] files = [WoffFile.Create(tables), CreatePlain(tables).Write()];
        foreach (var file in files)
        {
            Assert.IsLessThan(100_000, file.Length);
            Assert.IsLessThan(5L << 20, CountOfRefused(file, 1 << 20));
            Assert.AreEqual(s_features["name"].Length, FontFace.Load(file).ReadTable(new("name")).Length);
        }

        // A length that nothing proves: 1 GB
        var lie = CreatePlain(s_features);
        lie.Change("name", static table => table with { Length = 1 << 30 });
        Assert.IsLessThan(1L << 20, CountOfRefused(lie.Write(), int.MaxValue));
        var woff = WoffFile.Create(s_features);
        WoffFile.Add(woff, WoffFile.GetEntry(woff, 0) + 12, 1 << 30);
        WoffFile.Add(woff, 16, 1 << 30);
        Assert.IsLessThan(1L << 20, CountOfRefused(woff, int.MaxValue));

        static long CountOfRefused(byte[] file, int limit)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            Assert.ThrowsExactly<InvalidDataException>(() => WebFont.Unpack(file, limit));
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [TestMethod]
    public void DamagedFiles_GiveAFontOrAnException()
    {
        // The readers have no unsafe code, so what they read outside of a buffer is another exception, and fails here.
        var random = new RandomNumbers(15);
        string[] names = [Google, FontTools, Collection];
        var (fonts, errors) = (0, 0);
        for (var i = 0; i < 3000; i++)
        {
            byte[] data;
            if (i % 4 == 0)
            {
                data = Read(Woff);
                Damage(data, 44 + 20 * s_features.Count);
            }
            else
            {
                // The content is changed before it is compressed. Otherwise nearly all files would only have an error of the compression.
                var file = Woff2File.Read(Read(names[i % 4 - 1]));
                if (i % 8 < 6)
                {
                    Damage(file.Content, i % 16 < 8 ? file.Content.Length : 300);
                }
                data = file.Write();
                if (i % 8 >= 4)
                {
                    Damage(data, 48 + 3 * file.Tables.Count + file.Fonts.Length);
                }
            }

            byte[] font;
            try
            {
                font = WebFont.Unpack(data, 1 << 20);
            }
            catch (InvalidDataException)
            {
                errors++;
                continue;
            }

            // What was in the memory before does not matter.
            fonts++;
            FillPool();
            CollectionAssert.AreEqual(font, WebFont.Unpack(data, 1 << 20), $"File {i}");
            Use(font);
        }
        Assert.IsGreaterThan(700, fonts);
        Assert.IsGreaterThan(700, errors);

        void Damage(byte[] data, int length)
        {
            for (var count = random.NextInt(3) + 1; count > 0; count--)
            {
                ref var value = ref data[4 + random.NextInt(length - 4)];
                value = random.NextInt(4) switch { 0 => 0, 1 => 255, 2 => (byte)(value ^ 1 << random.NextInt(8)), _ => (byte)random.NextInt(256) };
            }
        }

        static void FillPool()
        {
            for (var size = 1024; size <= 1 << 18; size *= 2)
            {
                var array = ArrayPool<byte>.Shared.Rent(size);
                array.AsSpan().Fill(0xA5);
                ArrayPool<byte>.Shared.Return(array);
            }
        }

        // HarfBuzz has to live with everything else that is wrong in a font.
        static void Use(byte[] font)
        {
            try
            {
                var source = new Font(FontFace.Load(font), 16).GlyphSource;
                for (var glyph = 0u; glyph < 110; glyph += 11)
                {
                    source.TryGetOutline(glyph, new PathBuilder());
                }
            }
            catch (InvalidDataException)
            {
                // It has no glyphs, for example.
            }
        }
    }

    private static Woff2File CreatePlain(IEnumerable<KeyValuePair<string, byte[]>> tables)
    {
        var file = new Woff2File();
        foreach (var (tag, table) in tables)
        {
            file.Add(tag, table, tag is "glyf" or "loca" ? 3 : 0);
        }
        return file;
    }

    // A collection. Each font has the tables with these numbers.
    private static Woff2File CreateCollection(params ReadOnlySpan<byte[]> fonts)
    {
        List<byte> list = [0, 1, 0, 0, (byte)fonts.Length];
        foreach (var tables in fonts)
        {
            list.AddRange([(byte)tables.Length, 0, 1, 0, 0, .. tables]);
        }
        return new() { Version = 0x74746366, Fonts = [.. list] };
    }

    private static byte[] CreateHeader(bool hasLongOffsets)
    {
        var header = new byte[54];
        header[51] = (byte)(hasLongOffsets ? 1 : 0);
        return header;
    }

    // Two glyphs of one point, with 15 bytes each
    private static void AddPoints(Woff2File file, bool hasLongOffsets)
        => AddOutlines(file, 2, hasLongOffsets, [0, 1, 0, 1], [1, 1], [10, 10], [0, 0, 0, 0], [], new byte[4], []);

    // Adds outlines in the form of WOFF2, from its seven lists.
    private static void AddOutlines(Woff2File file, int glyphCount, bool hasLongOffsets, params ReadOnlySpan<byte[]> parts)
    {
        List<byte> table = [0, 0, 0, 0, 0, (byte)glyphCount, 0, (byte)(hasLongOffsets ? 1 : 0)];
        foreach (var part in parts)
        {
            table.AddRange([0, 0, (byte)(part.Length >> 8), (byte)part.Length]);
        }
        foreach (var part in parts)
        {
            table.AddRange(part);
        }
        file.Add("glyf", [.. table], form: 0, length: 1);
        file.Add("loca", [], form: 0, length: (uint)((glyphCount + 1) * (hasLongOffsets ? 4 : 2)));
    }

    // Gets where a font of a collection begins, and a table of it. A file that is no collection has one font.
    private static int GetStart(byte[] file, int font) => file.AsSpan().StartsWith("ttcf"u8) ? BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(12 + 4 * font)) : 0;

    private static byte[] GetTable(byte[] file, int font, string tag)
    {
        var entry = file.AsSpan(GetStart(file, font) + 12);
        while (!entry.StartsWith(System.Text.Encoding.Latin1.GetBytes(tag)))
        {
            entry = entry[16..];
        }
        return file.AsSpan(BinaryPrimitives.ReadInt32BigEndian(entry[8..]), BinaryPrimitives.ReadInt32BigEndian(entry[12..])).ToArray();
    }

    private static byte[] Read(string name) => File.ReadAllBytes(TestFonts.GetPath("Packed/" + name));

    private static uint GetSum(ReadOnlySpan<byte> data)
    {
        var sum = 0u;
        for (var i = 0; i < data.Length; i++)
        {
            sum += (uint)data[i] << 24 - 8 * (i & 3);
        }
        return sum;
    }

    // The outlines can be written in more than one way, and the table with their places has two forms. All else is the same.
    private static void CheckSame(IReadOnlyDictionary<string, byte[]> expected, byte[] font)
    {
        var actual = FontBuilder.ReadTables(font);
        CollectionAssert.AreEqual(expected.Keys.ToArray(), actual.Keys.ToArray());
        foreach (var (tag, table) in expected)
        {
            if (tag == "head")
            {
                CollectionAssert.AreEqual(GetRest(table), GetRest(actual[tag]), tag);
            }
            else if (tag is not ("glyf" or "loca"))
            {
                CollectionAssert.AreEqual(table, actual[tag], tag);
            }
        }
        if (expected.ContainsKey("glyf"))
        {
            CollectionAssert.AreEqual(GlyphTable.Describe(expected), GlyphTable.Describe(actual));
        }

        // Without the sum of the file and the form of the places. An encoder for WOFF2 also sets bit 11 of the flags: the file was written in another way.
        static byte[] GetRest(byte[] header) => [.. header[..8], .. header[12..16], (byte)(header[16] & ~8), .. header[17..50], .. header[52..]];
    }

    private static void CheckGlyphs(FontFace expected, FontFace actual)
    {
        Assert.AreEqual(expected.GlyphCount, actual.GlyphCount);
        var (first, second) = (new Font(expected, 1000).GlyphSource, new Font(actual, 1000).GlyphSource);
        for (var glyph = 0u; glyph < expected.GlyphCount; glyph++)
        {
            Assert.AreEqual(first.GetBounds(glyph), second.GetBounds(glyph));
            Assert.AreEqual(GetOutline(first, glyph), GetOutline(second, glyph));
        }

        static string GetOutline(GlyphSource source, uint glyph)
        {
            var builder = new PathBuilder();
            source.TryGetOutline(glyph, builder);
            var path = builder.Build();
            return $"{string.Join(' ', path.Verbs.ToArray())} {string.Join(' ', path.Points.ToArray())}";
        }
    }
}
