using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Matching;
using XenoAtom.Drawing.Text.Tests.Shaping;

namespace XenoAtom.Drawing.Text.Tests.Matching;

[TestClass]
public sealed class SystemFontsTests
{
    [TestMethod]
    [OSCondition(OperatingSystems.Windows | OperatingSystems.OSX)]
    public void System_HasTheFamiliesOfWindowsAndMacOS()
    {
        // Each Windows and each macOS has these. A Linux can be without any font.
        string[] families = OperatingSystem.IsWindows() ? ["Arial", "Courier New", "Segoe UI", "Times New Roman"] : ["Courier New", "Helvetica", "Menlo", "Times"];
        CollectionAssert.IsSubsetOf(families, FontCollection.System.GetFamilyNames());
        foreach (var family in families)
        {
            Assert.IsTrue(FontCollection.System.TryGetFont(family, 16, out var font), family);
            Assert.AreEqual(family, font.Face.FamilyName);
            Assert.IsTrue(font.Face.HasCharacter('a'), family);
        }
        foreach (var kind in new[] { "sans-serif", "serif", "monospace", "system-ui" })
        {
            Assert.IsTrue(FontCollection.System.TryGetFont(kind, 16, out var font), kind);
            Assert.IsTrue(font.Face.HasCharacter('a'), kind);
        }
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows | OperatingSystems.OSX)]
    public void System_HasAFontForWhatAnotherOneDoesNotHave()
    {
        var latin = new Font(ShapingCase.GetFace(TestFonts.NotoSans), 16);
        using var builder = new TextLayoutBuilder();
        var layout = builder.Append("a\u05D0", new TextStyle(latin)).Build();
        Assert.AreEqual(2, layout.Runs.Length);
        Assert.IsTrue(layout.Runs[1].Font.Face.HasCharacter('\u05D0'));
        Assert.AreNotEqual(0u, layout.Runs[1].Glyphs!.Glyphs[0]);
    }

    // Windows needs a right for links, and has a colon in its paths.
    [TestMethod]
    [OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
    public void FreeDesktopFiles_AreThoseOfAllFolders()
    {
        using var folder = new TemporaryFolder();
        var home = folder.Create("home");
        string[] expected =
        [
            folder.AddFont("data 1/fonts/first.ttf"),
            folder.AddFont("data 1/fonts/truetype/noto/inside.TTF"),
            folder.AddFont("data 2/fonts/second.otf"),
            folder.AddFont("home/.fonts/old.ttf"),
            folder.AddFont("user/fonts/own.ttc"),
        ];
        folder.AddFont("data 1/not a folder for fonts.ttf");
        folder.AddFont("home/.local/share/fonts/not used.ttf");
        folder.AddFont("data 1/fonts/truetype/fonts.dir");

        // Links that lead back, to the folder itself and to one above it.
        Directory.CreateSymbolicLink(Path.Combine(folder.Root, "data 1/fonts/truetype/back"), Path.Combine(folder.Root, "data 1/fonts"));
        Directory.CreateSymbolicLink(Path.Combine(folder.Root, "data 1/fonts/truetype/noto/up"), "..");

        var data = $"{folder.Root}/data 1:{folder.Root}/no such folder::{folder.Root}/data 2";
        CollectionAssert.AreEqual(expected, SystemFonts.GetFreeDesktopFiles(home, $"{folder.Root}/user", data));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
    public void FreeDesktopFiles_FollowLinks()
    {
        // Some systems have nothing but links in their folders.
        using var folder = new TemporaryFolder();
        var file = folder.AddFont("store/one/file.ttf");
        folder.AddFont("store/two/deep/other.ttf");
        var fonts = folder.Create("data/fonts");
        File.CreateSymbolicLink(Path.Combine(fonts, "link.ttf"), file);
        Directory.CreateSymbolicLink(Path.Combine(fonts, "folder"), Path.Combine(folder.Root, "store/two"));
        CollectionAssert.AreEqual(
            new[] { Path.Combine(fonts, "folder/deep/other.ttf"), Path.Combine(fonts, "link.ttf") },
            SystemFonts.GetFreeDesktopFiles(folder.Create("home"), null, $"{folder.Root}/data"));
        CollectionAssert.AreEqual(new[] { "Noto Sans Thai" }, FontCollection.FromFolder(fonts).GetFamilyNames());
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
    public void FreeDesktopFiles_HaveFoldersWithoutVariables()
    {
        using var folder = new TemporaryFolder();
        var home = folder.Create("home");
        string[] expected = [folder.AddFont("home/.fonts/old.ttf"), folder.AddFont("home/.local/share/fonts/own.ttf")];
        foreach (var empty in new[] { null, "" })
        {
            CollectionAssert.AreEqual(expected, SystemFonts.GetFreeDesktopFiles(home, empty, $"{folder.Root}/none"));
            CollectionAssert.IsSubsetOf(expected, SystemFonts.GetFreeDesktopFiles(home, empty, empty));
        }
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
    public void FreeDesktopFolders_HaveADefault_WhenAVariableHasNoAbsolutePath()
    {
        string[] user = ["/home/me/.local/share/fonts", "/home/me/.fonts"];
        string[] system = ["/usr/local/share/fonts", "/usr/share/fonts"];
        foreach (var nothing in new[] { null, "", "share", "./share", "../share" })
        {
            CollectionAssert.AreEqual((string[])[.. user, .. system], SystemFonts.GetFreeDesktopFolders("/home/me", nothing, nothing), nothing);
        }
        CollectionAssert.AreEqual((string[])[.. user, .. system], SystemFonts.GetFreeDesktopFolders("/home/me", null, ":one:./two::"));

        // One absolute path is enough for a variable to count.
        CollectionAssert.AreEqual((string[])[.. user, "/data/fonts"], SystemFonts.GetFreeDesktopFolders("/home/me", null, "one:/data:two"));
        CollectionAssert.AreEqual((string[])["/own/fonts", "/home/me/.fonts", .. system], SystemFonts.GetFreeDesktopFolders("/home/me", "/own", null));

        // A user without a home.
        CollectionAssert.AreEqual(system, SystemFonts.GetFreeDesktopFolders("", null, null));
        CollectionAssert.AreEqual((string[])["/own/fonts", .. system], SystemFonts.GetFreeDesktopFolders("", "/own", null));
    }

    /// <summary>A folder with fonts, which is deleted at the end.</summary>
    private sealed class TemporaryFolder : IDisposable
    {
        public string Root { get; } = Directory.CreateTempSubdirectory("fonts").FullName;

        public string Create(string name) => Directory.CreateDirectory(Path.Combine(Root, name)).FullName;

        public string AddFont(string name)
        {
            var file = Path.Combine(Root, name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.Copy(TestFonts.GetPath(TestFonts.Thai), file);
            return file;
        }

        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}
