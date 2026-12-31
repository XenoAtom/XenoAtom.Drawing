using System.Text.RegularExpressions;

namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>All C# that a reader sees compiles.</summary>
[TestClass]
public partial class CodeTests
{
    // One that is new is a word for this list, and not an example that nobody compiles
    private static readonly string[] s_otherLanguages = ["console", "mermaid", "powershell", "sh", "text", "xml"];

    public static IEnumerable<string> Pages => Repository.GetPages();

    public static IEnumerable<string> Libraries => ["XenoAtom.Drawing.Primitives", "XenoAtom.Drawing", "XenoAtom.Drawing.Text", "XenoAtom.Drawing.Text.Words", "XenoAtom.Drawing.Svg", "XenoAtom.Drawing.Metal", "XenoAtom.Drawing.Vulkan"];

    // Each backend compiles the files of the last one, whose examples are right for both
    public static IEnumerable<string> Sources => [.. Libraries, "XenoAtom.Drawing.Gpu"];

    [TestMethod]
    [DynamicData(nameof(Pages))]
    public void Page_Compiles(string page)
    {
        var examples = CodeExample.FromPage(page).ToArray();
        Assert.HasCount(CSharpFence.Count(Repository.Read(page)), examples, "A block is at a place where the search does not find it");
        Check(examples);
    }

    [TestMethod]
    [DynamicData(nameof(Sources))]
    public void XmlDocs_Compile(string library)
    {
        var files = Repository.GetFiles($"src/{library}", "*.cs").ToArray();
        var examples = files.SelectMany(CodeExample.FromXmlDocs).ToArray();
        Assert.HasCount(files.Sum(static file => CodeTag.Count(Repository.Read(file))), examples, "An example is at a place where the search does not find it, such as in an #if");
        Assert.AreEqual("", string.Join('\n', examples.Where(static example => string.IsNullOrWhiteSpace(example.Text))), "Examples without a text");
        Check(examples);
    }

    [TestMethod]
    [DynamicData(nameof(Pages))]
    public void Blocks_SayTheirLanguage(string page)
    {
        var wrong = from block in CodeExample.GetBlocks(page)
                    where block.Language != "csharp" && !s_otherLanguages.Contains(block.Language)
                    select $"{block.Example}: '{block.Language}'";
        Assert.AreEqual("", string.Join('\n', wrong));
    }

    [TestMethod]
    public void Examples_AreFound()
    {
        // Without this, a change of the search could leave all other tests without anything to do
        Assert.IsGreaterThan(5, CodeExample.FromPage("site/docs/paints.md").Count());
        var example = CodeExample.FromXmlDocs("src/XenoAtom.Drawing.Primitives/Stroke.cs").First();
        Assert.Contains("var thin = new Stroke(1);", example.Text);
    }

    [TestMethod]
    public void Errors_HaveTheirPlace()
    {
        CodeExample[] examples =
        [
            new("a.md", 10, "var rect = new RectF64(0, 0, 1, 1);\nrect.Missing();", null),
            new("b.md", 20, "recorder.FillRect(card, Colors.Teal);", null),
            new("c.md", 30, "class Shape { }\n\nvar shape = new Shape();\nint number = shape;", null),
            new("d.md", 40, "recorder.Clear();\n}", null),
            new("e.md", 50, "using XenoAtom.Drawing;\n\nrecorder.Clear();", null), // A complete program has no surroundings
            new("f.md", 60, "using XenoAtom.Drawing;\n\nvar recorder = new PictureRecorder();\nrecorder.Clear();", null),
        ];
        var errors = CodeCompiler.Compile(examples).ToArray();
        Assert.HasCount(4, errors, string.Join('\n', errors));
        Assert.StartsWith("a.md:11: CS1061", errors[0]);
        Assert.StartsWith("c.md:33: CS0029", errors[1]);
        Assert.StartsWith("d.md:41: CS1022", errors[2]);
        Assert.StartsWith("e.md:52: CS0103", errors[3]);
    }

    private static void Check(CodeExample[] all)
    {
        foreach (var example in all.Where(static example => example.SkipReason is not null))
        {
            Console.WriteLine($"{example} does not compile: {example.SkipReason}");
        }
        Assert.AreEqual("", string.Join('\n', CodeCompiler.Compile(all.Where(static example => example.SkipReason is null))));
    }

    // Also in a quote or a list, where the search does not look
    [GeneratedRegex(@"(?:```|~~~)[ \t]*(?:csharp|cs|c#)\b", RegexOptions.IgnoreCase)]
    private static partial Regex CSharpFence { get; }

    [GeneratedRegex(@"///.*<code[ >]")]
    private static partial Regex CodeTag { get; }
}
