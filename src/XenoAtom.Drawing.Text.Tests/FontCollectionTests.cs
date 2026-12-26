using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Matching;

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
        Assert.ThrowsExactly<ArgumentNullException>(() => collection.GetFont(null!, 16));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => collection.GetFont("Noto Sans", 0));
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
        Assert.ThrowsExactly<ArgumentNullException>(() => collection.TryGetFont(null!, 16, out _));
        foreach (var size in new[] { 0, -1, double.NaN, double.PositiveInfinity })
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
