using System.Text;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Tests.Shaping;

namespace XenoAtom.Drawing.Text.Tests.Layout;

/// <summary>Compares some layouts with <c>LayoutSnapshots.txt</c>, which a person has read.</summary>
[TestClass]
public sealed class LayoutSnapshotTests
{
    private const string Mixed = "Hebrew \u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD (12) and \u0627\u0644\u0633\u0644\u0627\u0645.";

    [TestMethod]
    public void Layouts_AreTheOnesOfTheFile()
    {
        var fonts = FontCollection.FromFaces([.. TestFonts.All.Select(ShapingCase.GetFace)]);
        using var builder = new TextLayoutBuilder(fonts);
        var style = new TextStyle(new Font(ShapingCase.GetFace(TestFonts.NotoSans), 16));
        var actual = new StringBuilder();

        Add("Words and a soft hyphen", new() { MaxWidth = 90 }, ("The office of an af\u00ADfair.", style));
        Add("Justified", new() { MaxWidth = 90, Alignment = TextAlignment.Justify }, ("The office of A. V. Toy.\nEnd", style));
        Add("Mixed directions", new() { MaxWidth = 200 }, (Mixed, style));
        Add("Mixed directions, right to left", new() { MaxWidth = 200, Direction = TextDirection.RightToLeft }, (Mixed, style));
        Add("Ellipsis", new() { MaxWidth = 90, MaxLines = 2, Ellipsis = "\u2026" }, ("The office of an affair in the wood.", style));
        Add("Marks and other fonts", new(), ("x\u0323\u0302 \u0939\u093F\u0928\u094D\u0926\u0940 \u0E17\u0E35\u0E48 \u65E5\u672C \U0001F468\u200D\U0001F469\u200D\U0001F467", style));
        Add("Tabs, spacing and lines", new() { TabWidth = 50 },
            ("a\tb", style), ("cd e", style with { LetterSpacing = 2, WordSpacing = 5, Decorations = TextDecorations.Underline | TextDecorations.Strikethrough }));

        var expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Layout", "LayoutSnapshots.txt")).ReplaceLineEndings("\n");
        if (actual.ToString() != expected)
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Layout", "LayoutSnapshots.actual.txt");
            File.WriteAllText(path, actual.ToString());
            Assert.Fail($"The layouts are other ones. Compare {path} with the file of the project, and replace it if the new ones are right.\n\n{actual}");
        }

        void Add(string title, TextLayoutOptions options, params (string Text, TextStyle Style)[] parts)
        {
            builder.Clear();
            foreach (var (text, partStyle) in parts)
            {
                builder.Append(text, partStyle);
            }
            actual.Append($"# {title}\n{LayoutFormatter.Format(builder.Build(options))}\n");
        }
    }
}
