using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>Code that a reader sees, and where it is.</summary>
/// <param name="File">The page, or the source file with the XML docs.</param>
/// <param name="Line">The number of its first line there. The first one is 1.</param>
/// <param name="Text">The code.</param>
/// <param name="SkipReason">Why it cannot compile, or <c>null</c>.</param>
internal sealed partial record CodeExample(string File, int Line, string Text, string? SkipReason)
{
    /// <summary>Gets whether the code uses the renderer for Metal, and not the one for Vulkan.</summary>
    public bool IsForMetal => File is "site/docs/metal.md"
        || File.StartsWith("src/XenoAtom.Drawing.Metal/", StringComparison.Ordinal)
        || File.StartsWith("skills/xenoatom-drawing-metal/", StringComparison.Ordinal);

    /// <summary>Gets the C# blocks of a page. A comment right above a block, <c>&lt;!-- does not compile: reason --&gt;</c>, skips it.</summary>
    public static IEnumerable<CodeExample> FromPage(string path)
        => from block in GetBlocks(path)
           where block.Language == "csharp"
           select block.Example;

    /// <summary>Gets all blocks of a page, with their languages.</summary>
    public static IEnumerable<(string Language, CodeExample Example)> GetBlocks(string path)
    {
        var lines = Repository.Read(path).Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (Fence.Match(lines[i]) is not { Success: true } fence)
            {
                continue;
            }
            var first = i + 1;
            do
            {
                i++;
            }
            while (i < lines.Length && !lines[i].TrimStart().StartsWith(fence.Groups["marks"].Value, StringComparison.Ordinal));
            var mark = first > 1 ? SkipMark.Match(lines[first - 2]) : Match.Empty;
            yield return (fence.Groups["language"].Value, new(path, first + 1, string.Join('\n', lines[first..Math.Min(i, lines.Length)]), mark.Success ? mark.Groups["reason"].Value : null));
        }
    }

    /// <summary>Gets the content of each <c>code</c> element in the XML docs of a source file.</summary>
    public static IEnumerable<CodeExample> FromXmlDocs(string path)
    {
        var text = Repository.Read(path);
        if (!text.Contains("<code", StringComparison.Ordinal))
        {
            return [];
        }
        var tree = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(documentationMode: DocumentationMode.Parse));
        return from element in tree.GetRoot().DescendantNodes(descendIntoTrivia: true).OfType<XmlElementSyntax>()
               where element.StartTag.Name.LocalName.Text == "code"
               let code = string.Concat(element.Content.OfType<XmlTextSyntax>().SelectMany(static content => content.TextTokens).Select(static token => token.ValueText))
               select new CodeExample(path, tree.GetLineSpan(element.Span).StartLinePosition.Line + 1, code, null);
    }

    public override string ToString() => $"{File}:{Line}";

    [GeneratedRegex(@"^\s*(?<marks>```+|~~~+)\s*(?<language>[^\s`]*)")]
    private static partial Regex Fence { get; }

    [GeneratedRegex(@"^\s*<!--\s*does not compile:\s*(?<reason>\S.*?)\s*-->\s*$")]
    private static partial Regex SkipMark { get; }
}
