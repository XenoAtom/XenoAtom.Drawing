using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Matching;
using XenoAtom.Drawing.Text.Shaping;

namespace XenoAtom.Drawing.Text.Tests;

[TestClass]
public sealed class FontCollectionTests
{
    private static readonly byte[] s_font = File.ReadAllBytes(TestFonts.GetPath(TestFonts.Thai));

    [TestMethod]
    public void TryGetFont_FindsAFamilyInAnyCaseAndLanguage()
    {
        var names = FontBuilder.CreateNames(
            (1, FontBuilder.English, "Example Gothic Light"), (16, FontBuilder.English, "Example Gothic"), (1, FontBuilder.Japanese, "\u4F8B\u30B4\u30B7\u30C3\u30AF"));
        var face = FontFace.Load(FontBuilder.WithTable(s_font, "name", names));
        var collection = FontCollection.FromFaces(face);
        foreach (var family in new[] { "Example Gothic", "EXAMPLE gothic", "Example Gothic Light", "\u4F8B\u30B4\u30B7\u30C3\u30AF" })
        {
            Assert.IsTrue(collection.TryGetFont(family, 12, out var font), family);
            Assert.AreSame(face, font.Face);
            Assert.AreEqual(12, font.Size);
        }
        Assert.IsFalse(collection.TryGetFont("Example", 12, out var missing));
        Assert.IsNull(missing);
        Assert.IsFalse(collection.TryGetFont("", 12, out _));
        CollectionAssert.AreEqual(new[] { "Example Gothic" }, collection.GetFamilyNames());
    }

    [TestMethod]
    public void GetFont_IsTheFontOfTryGetFont_OrNamesTheFamily()
    {
        var collection = FontCollection.FromFaces(FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)));
        var style = new FontStyle(FontWeight.Bold);
        Assert.IsTrue(collection.TryGetFont("Noto Sans", 16, out var regular));
        Assert.IsTrue(collection.TryGetFont("sans-serif", 16, style, out var bold));
        Assert.AreEqual(regular, collection.GetFont("Noto Sans", 16));
        Assert.AreEqual(bold, collection.GetFont("sans-serif", 16, style));
        Assert.AreNotEqual(regular, bold);

        Assert.Contains("'No Such Font'", Assert.ThrowsExactly<KeyNotFoundException>(() => collection.GetFont("No Such Font", 16)).Message);
        Assert.Contains("'serif'", Assert.ThrowsExactly<KeyNotFoundException>(() => FontCollection.Empty.GetFont("serif", 16, style)).Message);
        Assert.ThrowsExactly<ArgumentNullException>(() => collection.GetFont((string)null!, 16));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => collection.GetFont("Noto Sans", -1));
        Assert.AreEqual(0, collection.GetFont("Noto Sans", 0).Size);
    }

    [TestMethod]
    public void AListOfFamilies_GivesTheFirstOneThatIsThere()
    {
        var (own, system) = (FontCollection.FromFaces(Create("Second")), FontCollection.FromFaces(Create("First"), Create("Noto Sans")));
        var collection = FontCollection.Combine(own, system);
        var style = new FontStyle(FontWeight.Bold);
        Check("First", "First", "Second"); // The order of the names counts before the one of the collections
        Check("Second", "Missing", "SECOND", "First");
        Check("Noto Sans", "Missing", "sans-serif", "First");
        Check("First", "", "First");

        string[] missing = ["Missing", "Other"];
        Assert.IsFalse(collection.TryGetFont(missing, 16, out var font));
        Assert.IsNull(font);
        Assert.Contains("'Missing', 'Other'", Assert.ThrowsExactly<KeyNotFoundException>(() => collection.GetFont(missing, 16)).Message);
        Assert.IsFalse(collection.TryGetFont([], 16, style, out _));
        Assert.ThrowsExactly<KeyNotFoundException>(() => collection.GetFont([], 16, style));

        // Wrong arguments are found in any case
        Assert.ThrowsExactly<ArgumentNullException>(() => collection.GetFont(["First", null!], 16));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => collection.TryGetFont([], -1, out _));

        void Check(string expected, params string[] families)
        {
            Assert.AreEqual(collection.GetFont(expected, 16), collection.GetFont(families, 16));
            Assert.AreEqual(collection.GetFont(expected, 16, style), collection.GetFont(families, 16, style));
            Assert.IsTrue(collection.TryGetFont(families, 16, out var regular));
            Assert.AreEqual(expected, regular.Face.FamilyName);
            Assert.IsTrue(collection.TryGetFont(families, 16, style, out var bold));
            Assert.AreEqual(collection.GetFont(families, 16, style), bold);
        }
    }

    [TestMethod]
    [DataRow(-10.0)]
    [DataRow(0.0)]
    [DataRow(10.0)]
    [DataRow(25.0)]
    public void Fonts_KeepTheAngleOfTheirStyle(double degrees)
    {
        // The font of the text and the one that helps out have an axis for the angle.
        var data = FontBuilder.WithTable(CreateData("Example"), "fvar", FontBuilder.CreateAxes(("slnt", -20, 0, 20)));
        data = FontBuilder.WithTable(data, "CPAL", ColorTables.CreatePalettes(new ColorRgba8[] { new(255, 0, 0, 255) }, new ColorRgba8[] { new(0, 0, 255, 255) }));
        var other = FontBuilder.WithStyle(File.ReadAllBytes(TestFonts.GetPath(TestFonts.Hebrew)), "Other");
        other = FontBuilder.WithTable(other, "fvar", FontBuilder.CreateAxes(("slnt", -30, 0, 30)));
        var collection = FontCollection.FromFaces(FontFace.Load(data), FontFace.Load(other));

        var found = Math.Min(degrees, 20);
        var expected = degrees == 0 ? default : FontStyle.CreateOblique(FontWeight.Regular, found);
        var font = collection.GetFont("Example", 16, FontStyle.CreateOblique(FontWeight.Regular, degrees));
        Assert.AreEqual(new FontVariation("slnt", -found), font.Options.Variations.ToArray().Single());
        Assert.AreEqual(expected, font.Style);
        Assert.AreEqual(expected, font.WithSize(30).Style);
        Assert.AreEqual(expected, font.WithPalette(1).Style);
        Assert.AreEqual(1, font.WithPalette(1).WithSize(30).Options.Palette);

        using var shaper = new TextShaper();
        var fallback = collection.CreateFallbackFinder(shaper).Find("\u05D0", new FontRequest(font.WithPalette(1)), null);
        Assert.AreEqual("Other", fallback?.Face.FamilyName);
        Assert.AreEqual(expected, fallback!.Style);
        Assert.AreEqual(0, fallback.Options.Palette, "The palettes of another font are other ones.");
    }

    [TestMethod]
    public void TryGetFont_SetsTheAxesOfAVariableFont()
    {
        var collection = FontCollection.FromFaces(FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)), FontFace.Load(TestFonts.GetPath(TestFonts.Hebrew)));
        Assert.IsTrue(collection.TryGetFont("Noto Sans", 16, new FontStyle((FontWeight)650, FontSlant.Italic, 50), out var font));
        CollectionAssert.AreEquivalent(new[] { new FontVariation("wght", 650), new FontVariation("wdth", 62.5) }, font.Options.Variations.ToArray());

        // The font starts at the weight 100, but nobody asked for a thin one.
        Assert.IsTrue(collection.TryGetFont("Noto Sans Hebrew", 16, out font));
        Assert.AreEqual(FontWeight.Regular, font.Style.Weight);
    }

    [TestMethod]
    public void TryGetFont_TakesTheNearestStyleOfAFamily()
    {
        var regular = Create("Example");
        var bold = Create("Example", 700);
        var collection = FontCollection.FromFaces(regular, bold);
        Assert.IsTrue(collection.TryGetFont("Example", 16, new FontStyle(FontWeight.SemiBold), out var font));
        Assert.AreSame(bold, font.Face);
        Assert.IsTrue(collection.TryGetFont("Example", 16, new FontStyle(FontWeight.Medium, FontSlant.Italic), out font));
        Assert.AreSame(regular, font.Face);
    }

    [TestMethod]
    public void TryGetFont_KnowsTheKindsOfCss()
    {
        var collection = FontCollection.FromFaces(
            Create("Unknown"), Create("Liberation Mono"), Create("DejaVu Sans Mono"), Create("DejaVu Serif"), Create("Noto Sans"), Create("Noto Color Emoji"));
        foreach (var (kind, family) in new[]
        {
            ("system-ui", "Noto Sans"), ("sans-serif", "Noto Sans"), ("serif", "DejaVu Serif"), ("monospace", "DejaVu Sans Mono"), ("emoji", "Noto Color Emoji"),
        })
        {
            Assert.IsTrue(collection.TryGetFont(kind, 16, out var font), kind);
            Assert.AreEqual(family, font.Face.FamilyName);
            Assert.IsTrue(collection.TryGetFont(kind.ToUpperInvariant(), 16, out var upper));
            Assert.AreSame(font.Face, upper.Face);
        }

        // A family can have such a name.
        Assert.IsTrue(FontCollection.FromFaces(Create("Noto Serif"), Create("serif")).TryGetFont("serif", 16, out var named));
        Assert.AreEqual("serif", named.Face.FamilyName);
    }

    [TestMethod]
    public void FromFaces_SkipsFacesThatCannotBeDrawn()
    {
        var empty = FontFace.Load(FontBuilder.WithoutTables(CreateData("No glyphs"), "glyf"));
        var collection = FontCollection.FromFaces(empty, Create("Visible"));
        Assert.IsFalse(collection.TryGetFont("No glyphs", 16, out _));
        CollectionAssert.AreEqual(new[] { "Visible" }, collection.GetFamilyNames());
    }

    [TestMethod]
    public void GetFamilyNames_AreSortedWithoutHiddenOnes()
    {
        var collection = FontCollection.Combine(
            FontCollection.FromFaces(Create("beta"), Create(".Hidden"), Create("Alpha"), Create("Alpha", 700)), FontCollection.FromFaces(Create("Gamma"), Create("ALPHA")));
        var names = collection.GetFamilyNames();
        Assert.AreEqual(3, names.Length);
        Assert.IsTrue(names[0].Equals("Alpha", StringComparison.OrdinalIgnoreCase));
        CollectionAssert.AreEqual(new[] { "beta", "Gamma" }, names[1..]);
        Assert.IsTrue(collection.TryGetFont(".Hidden", 16, out _));
    }

    [TestMethod]
    public void Combine_TakesTheFirstCollectionThatHasTheFamily()
    {
        var (first, second, other) = (Create("Example"), Create("Example", 700), Create("Other"));
        var collection = FontCollection.Combine(FontCollection.Empty, FontCollection.FromFaces(first), FontCollection.FromFaces(second, other));
        Assert.IsTrue(collection.TryGetFont("Example", 16, new FontStyle(FontWeight.Bold), out var font));
        Assert.AreSame(first, font.Face);
        Assert.IsTrue(collection.TryGetFont("Other", 16, out font));
        Assert.AreSame(other, font.Face);
    }

    [TestMethod]
    public void Empty_HasNoFont()
    {
        foreach (var collection in new[] { FontCollection.Empty, FontCollection.FromFaces(), FontCollection.Combine() })
        {
            Assert.AreEqual(0, collection.GetFamilyNames().Length);
            Assert.IsFalse(collection.TryGetFont("system-ui", 16, out _));
        }
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        var collection = FontCollection.Empty;
        Assert.ThrowsExactly<ArgumentNullException>(() => collection.TryGetFont((string)null!, 16, out _));
        foreach (var size in new[] { -1, double.NaN, double.PositiveInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => collection.TryGetFont("Example", size, out _));
        }
        Assert.ThrowsExactly<ArgumentNullException>(() => FontCollection.FromFaces([null!]));
        Assert.ThrowsExactly<ArgumentNullException>(() => FontCollection.Combine([null!]));
        Assert.ThrowsExactly<ArgumentNullException>(() => FontCollection.FromFolder(null!));
        Assert.ThrowsExactly<ArgumentException>(() => FontCollection.FromFolder(""));
        Assert.ThrowsExactly<DirectoryNotFoundException>(() => FontCollection.FromFolder(Path.Combine(AppContext.BaseDirectory, "no such folder")));
    }

    [TestMethod]
    public void FromFolder_FindsTheTestFonts()
    {
        CollectionAssert.AreEqual(
            new[] { "Inter", "Noto Color Emoji", "Noto Naskh Arabic", "Noto Sans", "Noto Sans Devanagari", "Noto Sans Hebrew", "Noto Sans JP", "Noto Sans Mono", "Noto Sans Thai" },
            FontCollection.FromFolder(TestFonts.Folder).GetFamilyNames());
    }

    [TestMethod]
    public void FilesThatCannotBeRead_AreLeftOut()
    {
        // The list of the system can name a file that is gone, and a folder can have the name of a font.
        var fonts = FontSet.Load([Path.Combine(TestFonts.Folder, "no such file.ttf"), TestFonts.Folder, TestFonts.GetPath(TestFonts.Thai)]);
        CollectionAssert.AreEqual(new[] { "Noto Sans Thai" }, fonts.FamilyNames);
    }

    [TestMethod]
    public void FromFolder_LeavesOutWhatIsNoFont_AndKeepsNoFileOpen()
    {
        var folder = Directory.CreateTempSubdirectory("fonts");
        try
        {
            var collection = Load(folder.FullName);
            CollectionAssert.AreEqual(new[] { "First", "Inside", "Second", "Survivor" }, collection.GetFamilyNames());
            UseEach(collection);

            // A font of a file is only in memory while somebody uses it. Windows does not delete a file that is in use.
            Collect();
            folder.Delete(recursive: true);
            Assert.IsFalse(collection.TryGetFont("First", 16, out _));
        }
        finally
        {
            Collect();
            if (Directory.Exists(folder.FullName))
            {
                folder.Delete(recursive: true);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static FontCollection Load(string folder)
        {
            var inside = Directory.CreateDirectory(Path.Combine(folder, "a", "b")).FullName;
            File.WriteAllBytes(Path.Combine(folder, "both.TTC"), FontBuilder.CreateCollection(CreateData("First"), CreateData("Second")));
            File.WriteAllBytes(Path.Combine(folder, "damaged.ttc"), FontBuilder.CreateCollection(
                FontBuilder.WithoutTables(CreateData("Broken"), "maxp"), CreateData("Survivor")));
            File.WriteAllBytes(Path.Combine(inside, "inside.otf"), CreateData("Inside"));
            File.WriteAllBytes(Path.Combine(folder, "other.dat"), CreateData("Not the name of a font"));
            File.WriteAllBytes(Path.Combine(folder, "empty.ttf"), []);
            File.WriteAllText(Path.Combine(folder, "text.ttf"), "This is not a font.");
            File.WriteAllBytes(Path.Combine(folder, "no glyphs.ttf"), FontBuilder.WithoutTables(CreateData("No glyphs"), "glyf"));
            File.WriteAllBytes(
                Path.Combine(folder, "last.ttf"),
                FontBuilder.WithTable(s_font, "name", FontBuilder.CreateNames((1, FontBuilder.English, ".LastResort"), (6, FontBuilder.English, "LastResort"))));
            return FontCollection.FromFolder(folder);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void UseEach(FontCollection collection)
        {
            Collect();
            foreach (var family in collection.GetFamilyNames())
            {
                Assert.IsTrue(collection.TryGetFont(family, 16, out var font), family);
                Assert.AreEqual(family, font.Face.FamilyName);
            }
        }

        static void Collect()
        {
            for (var i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
    }

    // A computer can have many fonts or none. This is what holds on all of them.
    [TestMethod]
    public void System_FindsEachFamilyThatItNames()
    {
        var names = FontCollection.System.GetFamilyNames();
        foreach (var name in names)
        {
            Assert.AreNotEqual('.', name[0]);
            Assert.IsTrue(FontCollection.System.TryGetFont(name, 16, out var font), name);
            Assert.IsGreaterThan(0, font.Face.GlyphCount);
        }
        CollectionAssert.AreEqual(names, FontCollection.System.GetFamilyNames());
        Assert.IsFalse(FontCollection.System.TryGetFont(".LastResort", 16, out _));
    }

    private static FontFace Create(string family, int weight = 400) => FontFace.Load(CreateData(family, weight));

    private static byte[] CreateData(string family, int weight = 400) => FontBuilder.WithStyle(s_font, family, weight);
}
