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
        Assert.IsTrue(Exists("readme.md", "doc/paints.md#no-bands"));
        Assert.IsTrue(Exists("doc/images.md", "vulkan.md#textures-of-the-application"));
        Assert.IsTrue(Exists("doc/images.md", "#pictures-with-a-writablebitmap"));
        Assert.IsTrue(Exists("doc/images.md", "https://github.com/XenoAtom/XenoAtom.Drawing/blob/main/doc/text.md"));
        Assert.IsFalse(Exists("doc/images.md", "#pictures"));
        Assert.IsFalse(Exists("doc/images.md", "Paints.md"));
        Assert.IsFalse(Exists("doc/images.md", "text.md#no:heading"));
        Assert.IsFalse(Exists("doc/images.md", "https://raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing/main/img/none.png"));
    }

    private static bool Exists(string page, string target)
    {
        // The readme is also on nuget.org, where a link needs the whole address
        var isInRepository = OwnAddress.Match(target) is { Success: true };
        if (isInRepository)
        {
            (page, target) = ("readme.md", OwnAddress.Replace(target, ""));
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

    private static IEnumerable<(int Line, string Target)> GetLinks(string page)
        => from line in GetTextLines(page)
           let text = InlineCode.Replace(line.Text, "")
           from match in Link.Matches(text).Concat(HtmlLink.Matches(text)).Concat(LinkDefinition.Matches(text))
           select (line.Number, match.Groups["target"].Value);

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
    private static IEnumerable<(int Number, string Text)> GetTextLines(string page)
    {
        var code = CodeExample.GetBlocks(page).SelectMany(static block => Enumerable.Range(block.Example.Line, block.Example.Text.Count('\n') + 1)).ToHashSet();
        return Repository.Read(page).Split('\n').Index().Select(static line => (line.Index + 1, line.Item)).Where(line => !code.Contains(line.Item1));
    }

    [GeneratedRegex(@"\[(?<text>(?:[^\[\]]|\[[^\]]*\])*)\]\((?<target>(?:[^()\s]|\([^()\s]*\))+)(?:\s+""[^""]*"")?\)")]
    private static partial Regex Link { get; }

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

    [GeneratedRegex("^https://(?:github.com/XenoAtom/XenoAtom.Drawing/(?:blob|tree|raw)|raw.githubusercontent.com/XenoAtom/XenoAtom.Drawing)/main/")]
    private static partial Regex OwnAddress { get; }
}
