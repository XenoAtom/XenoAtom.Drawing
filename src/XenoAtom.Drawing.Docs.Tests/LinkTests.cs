using System.Text;
using System.Text.RegularExpressions;

namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>The links of the pages lead to files and headings that exist.</summary>
[TestClass]
public partial class LinkTests
{
    public static IEnumerable<string> Pages => Repository.GetPages();

    [TestMethod]
    [DynamicData(nameof(Pages))]
    public void Links_Exist(string page)
    {
        var broken = from link in GetLinks(page)
                     where !Exists(page, link.Target)
                     select $"{page}:{link.Line}: {link.Target}";
        Assert.AreEqual("", string.Join('\n', broken));
    }

    [TestMethod]
    public void Headings_HaveTheNamesOfGitHub()
    {
        Assert.IsTrue(Exists("readme.md", "site/docs/paints.md#gradients"));
        Assert.IsTrue(Exists("site/docs/images.md", "paints.md#gradients"));
        Assert.IsTrue(Exists("site/docs/paints.md", "#gradients"));
        Assert.IsTrue(Exists("site/docs/images.md", "https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/site/docs/text.md"));
        Assert.IsFalse(Exists("site/docs/paints.md", "#gradient"));
        Assert.IsFalse(Exists("site/docs/images.md", "Paints.md"));
        Assert.IsFalse(Exists("site/docs/images.md", "paints.md#no:heading"));
        Assert.IsFalse(Exists("site/docs/images.md", "https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/img/none.png"));
    }

    [TestMethod]
    public void AddressesOfTheWebsite_AreItsPages()
    {
        Assert.IsTrue(Exists("readme.md", "https://xenoatom.github.io/drawing/"));
        Assert.IsTrue(Exists("readme.md", "https://xenoatom.github.io/drawing/docs/"));
        Assert.IsTrue(Exists("readme.md", "https://xenoatom.github.io/drawing/docs/paints/#gradients"));
        Assert.IsTrue(Exists("site/readme.md", "{{site.basepath}}/gallery/"));
        Assert.IsTrue(Exists("site/readme.md", "{{site.basepath}}/img/gallery/poster.png"));
        Assert.IsTrue(Exists("site/readme.md", "{{site.basepath}}/api/")); // Only lunet makes these pages
        Assert.IsFalse(Exists("readme.md", "https://xenoatom.github.io/drawing/paints/"));
        Assert.IsFalse(Exists("readme.md", "https://xenoatom.github.io/drawing/docs/paints/#gradient"));
        Assert.IsFalse(Exists("site/readme.md", "{{site.basepath}}/img/none.png"));
        Assert.Contains("{{ site.basepath }}/docs/effects/", GetLinks("site/readme.md").Select(static link => link.Target));
    }

    [TestMethod]
    public void LinksToTheApi_ArePublicTypes()
    {
        const string Page = "src/XenoAtom.Drawing.Primitives/apidocs/XenoAtom.Drawing.md";
        Assert.Contains("xref:XenoAtom.Drawing.PictureRecorder", GetLinks(Page).Select(static link => link.Target));
        Assert.IsTrue(Exists(Page, "xref:XenoAtom.Drawing.Color"));
        Assert.IsTrue(Exists(Page, "xref:XenoAtom.Drawing.Vulkan.VulkanRenderer"));
        Assert.IsFalse(Exists(Page, "xref:XenoAtom.Drawing.Colour"));
    }

    private static bool Exists(string page, string target)
    {
        if (target.StartsWith(ApiScheme, StringComparison.Ordinal))
        {
            return SiteTests.PublicTypes.Any(type => type.FullName == target[ApiScheme.Length..]);
        }

        // The readme is also on nuget.org, where a link needs the whole address
        var isInRepository = OwnAddress.Match(target) is { Success: true };
        if (isInRepository)
        {
            (page, target) = ("readme.md", OwnAddress.Replace(target, ""));
        }
        else if (Website.Match(target) is { Success: true } website)
        {
            if (website.Groups["path"].Value is var address && address.StartsWith("api/", StringComparison.Ordinal))
            {
                return true;
            }
            (page, target) = ("site/readme.md", GetFile(address));
        }
        else if (Scheme.IsMatch(target))
        {
            return true; // Another site
        }

        var parts = target.Split('#', 2);
        var root = new Uri("file:///");
        var path = parts[0].Length == 0 ? page : Uri.UnescapeDataString(new Uri(new Uri(root, page), parts[0]).AbsolutePath).TrimStart('/');
        return Repository.Exists(path) && (parts.Length == 1 || !path.EndsWith(".md", StringComparison.Ordinal) || GetHeadings(path).Contains(parts[1]));
    }

    // docs/paints/#gradients is site/docs/paints.md#gradients, and docs/ is site/docs/readme.md
    private static string GetFile(string address)
    {
        var parts = address.Split('#', 2);
        var isPage = parts[0].Length == 0 || parts[0].EndsWith('/');
        var path = !isPage ? parts[0] : Repository.Exists($"site/{parts[0]}readme.md") ? $"{parts[0]}readme.md" : $"{parts[0].TrimEnd('/')}.md";
        return parts.Length == 1 ? path : $"{path}#{parts[1]}";
    }

    internal static IEnumerable<(int Line, string Target)> GetLinks(string page)
    {
        // The front page is a template that gives names to the starts of its links, as in: docs = site.basepath + "/docs/"
        var starts = LinkStart.Matches(Repository.Read(page)).ToDictionary(static match => match.Groups["name"].Value, static match => $"{{{{ {match.Groups["site"].Value} }}}}{match.Groups["path"].Value}");
        return from line in GetTextLines(page)
               let text = Variable.Replace(InlineCode.Replace(line.Text, ""), match => starts.GetValueOrDefault(match.Groups["name"].Value, match.Value))
               from match in Link.Matches(text).Concat(HtmlLink.Matches(text)).Concat(LinkDefinition.Matches(text)).Concat(ApiLink.Matches(text))
               let target = match.Groups["target"].Value.Replace("{{ site.github_repo_url }}", "https://github.com/XenoAtom/XenoAtom.Drawing", StringComparison.Ordinal)
               where target.LastIndexOf("{{", StringComparison.Ordinal) <= 0 // A loop of the template makes the others
               select (line.Number, target);
    }

    /// <summary>Gets the name of each heading in an address, as GitHub makes them: lower case, hyphens for spaces, and no other punctuation.</summary>
    private static HashSet<string> GetHeadings(string page)
    {
        var headings = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (_, text) in GetTextLines(page))
        {
            if (Heading.Match(text) is not { Success: true } heading)
            {
                continue;
            }
            var name = new StringBuilder();
            foreach (var c in Link.Replace(heading.Groups["text"].Value, "${text}"))
            {
                if (char.IsLetterOrDigit(c) || c is '-' or '_')
                {
                    name.Append(char.ToLowerInvariant(c));
                }
                else if (c == ' ')
                {
                    name.Append('-');
                }
            }
            var first = name.ToString();
            for (var i = 1; !headings.Add(name.ToString()); i++)
            {
                name.Clear().Append(first).Append('-').Append(i);
            }
        }
        return headings;
    }

    /// <summary>Gets the lines of a page that are not in a block of code.</summary>
    internal static IEnumerable<(int Number, string Text)> GetTextLines(string page)
    {
        var code = CodeExample.GetBlocks(page).SelectMany(static block => Enumerable.Range(block.Example.Line, block.Example.Text.Count('\n') + 1)).ToHashSet();
        return Repository.Read(page).Split('\n').Index().Select(static line => (line.Index + 1, line.Item)).Where(line => !code.Contains(line.Item1));
    }

    // Lunet makes a link to the page of the type, with its name
    private const string ApiScheme = "xref:";

    [GeneratedRegex($"<(?<target>{ApiScheme}[^>]+)>")]
    private static partial Regex ApiLink { get; }

    [GeneratedRegex(@"\[(?<text>(?:[^\[\]]|\[[^\]]*\])*)\]\((?<target>(?:[^()\s]|\([^()\s]*\))+)(?:\s+""[^""]*"")?\)")]
    private static partial Regex Link { get; }

    [GeneratedRegex(@"^\s*(?<name>\w+) = (?<site>site\.\w+) \+ ""(?<path>[^""]*)""\s*$", RegexOptions.Multiline)]
    private static partial Regex LinkStart { get; }

    [GeneratedRegex(@"\{\{ (?<name>\w+) \}\}")]
    private static partial Regex Variable { get; }

    [GeneratedRegex(@"\b(?:src|href)=""(?<target>[^""]+)""")]
    private static partial Regex HtmlLink { get; }

    [GeneratedRegex(@"^\s{0,3}\[[^\]]+\]:\s*(?<target>\S+)")]
    private static partial Regex LinkDefinition { get; }

    [GeneratedRegex("^[a-zA-Z][a-zA-Z0-9+.-]*:")]
    private static partial Regex Scheme { get; }

    [GeneratedRegex("`[^`]*`")]
    private static partial Regex InlineCode { get; }

    [GeneratedRegex(@"^#{1,6}\s+(?<text>.*?)\s*$")]
    private static partial Regex Heading { get; }

    [GeneratedRegex(@"^(?:https://xenoatom\.github\.io/drawing|\{\{\s*site\.basepath\s*\}\})/(?<path>.*)$")]
    private static partial Regex Website { get; }

    [GeneratedRegex("^https://(?:github.com/XenoAtom/XenoAtom.Drawing/(?:blob|tree|raw)|raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing)/main/")]
    private static partial Regex OwnAddress { get; }
}
