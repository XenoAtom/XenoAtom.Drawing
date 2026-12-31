using System.Text.RegularExpressions;
using XenoAtom.Drawing.Svg;
using XenoAtom.Drawing.Text;
using XenoAtom.Drawing.Text.Words;
using XenoAtom.Drawing.Vulkan;

namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>What the website needs from its pages. See <c>site/AGENTS.md</c>.</summary>
[TestClass]
public partial class SiteTests
{
    public static IEnumerable<string> Pages => Repository.GetSitePages();

    /// <summary>Gets the types of all packages, which are the ones of the API reference.</summary>
    internal static IEnumerable<Type> PublicTypes { get; } =
        [.. new[] { typeof(Color), typeof(Picture), typeof(VulkanRenderer), typeof(Metal.MetalRenderer), typeof(TextLayout), typeof(DictionaryWordSegmenter), typeof(SvgPicture) }.SelectMany(static type => type.Assembly.GetExportedTypes())];

    /// <summary>The title is the name of the page in the browser and in the search. Without it, lunet copies the file as it is.</summary>
    [TestMethod]
    [DynamicData(nameof(Pages))]
    public void Page_HasItsTitle(string page)
    {
        var title = Title.Match(Repository.Read(page));
        Assert.IsTrue(title.Success, "The page does not begin with a front matter that has a title");
        if (page != "site/readme.md") // The front page has its own layout
        {
            Assert.AreEqual(title.Groups["title"].Value, GetHeadings(page).First(), "The first heading");
        }
    }

    /// <summary>GitHub and lunet make the address of a heading in different ways. With these characters, both give the same one. No link needs the one of a title.</summary>
    [TestMethod]
    [DynamicData(nameof(Pages))]
    public void Headings_HaveOneAddress(string page)
        => Assert.AreEqual("", string.Join('\n', GetHeadings(page).Skip(1).Where(static heading => !PlainHeading.IsMatch(heading))));

    [TestMethod]
    public void Menus_HaveAllPages()
    {
        var entries = GetEntries("site/menu.yml", "site/").Concat(GetEntries("site/docs/menu.yml", "site/docs/")).ToArray();
        var duplicates = entries.GroupBy(static entry => entry).Where(static group => group.Count() > 1).Select(static group => group.Key);
        Assert.AreEqual("site/docs/readme.md", string.Join('\n', duplicates), "Only the first page of the guide is in both menus");
        Assert.AreEqual(string.Join('\n', Pages), string.Join('\n', entries.Where(static entry => entry != "site/api/readme.md").Distinct().Order(StringComparer.Ordinal)));

        static IEnumerable<string> GetEntries(string menu, string folder) => MenuPath.Matches(Repository.Read(menu)).Select(match => folder + match.Groups["path"].Value);
    }

    /// <summary>Lunet finds the namespace of a description with the uid, and says nothing when there is none.</summary>
    [TestMethod]
    public void Namespaces_HaveADescription()
    {
        var namespaces = Repository.GetNamespacePages().Select(static page => NamespacePage.Match(Repository.Read(page)).Groups["uid"].Value);
        var expected = PublicTypes.Select(static type => type.Namespace).Distinct().Order(StringComparer.Ordinal);
        Assert.AreEqual(string.Join('\n', expected), string.Join('\n', namespaces.Order(StringComparer.Ordinal)));
    }

    /// <summary>The start page of the API reference names each package. Two of them share a namespace, so a list of namespaces would hide one.</summary>
    [TestMethod]
    public void Reference_HasAllPackages()
    {
        var packages = ReferenceProject.Matches(Repository.Read("site/config.scriban")).Select(static match => match.Groups["name"].Value);
        Assert.AreEqual(string.Join('\n', CodeTests.Libraries.Order(StringComparer.Ordinal)), string.Join('\n', packages.Order(StringComparer.Ordinal)));
    }

    private static IEnumerable<string> GetHeadings(string page)
        => LinkTests.GetTextLines(page).Select(static line => Heading.Match(line.Text)).Where(static match => match.Success).Select(static match => match.Groups["text"].Value);

    [GeneratedRegex(@"\A---\n(?:[^\n]*\n)*?title: ""?(?<title>[^""\n]+)""?\n(?:[^\n]*\n)*?---\n")]
    private static partial Regex Title { get; }

    [GeneratedRegex(@"\A---\nuid: (?<uid>\S+)\n---\n\n# Summary\n\S.*\n\n# Remarks\n\S")]
    private static partial Regex NamespacePage { get; }

    [GeneratedRegex("""\{ name: "(?<name>[^"]+)", summary: "[^"]+", path: "\.\./src/\k<name>/\k<name>\.csproj" \}""")]
    private static partial Regex ReferenceProject { get; }

    [GeneratedRegex(@"^#{1,6}\s+(?<text>.*?)\s*$")]
    private static partial Regex Heading { get; }

    [GeneratedRegex("^[a-zA-Z](?:[a-zA-Z0-9]|[, -](?=[a-zA-Z0-9])|,(?= ))*$")]
    private static partial Regex PlainHeading { get; }

    [GeneratedRegex(@"\bpath:\s*(?<path>[^\s,}]+)")]
    private static partial Regex MenuPath { get; }
}
