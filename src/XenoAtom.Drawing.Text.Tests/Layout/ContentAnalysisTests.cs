using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Layout;
using XenoAtom.Drawing.Text.Tests.Shaping;

namespace XenoAtom.Drawing.Text.Tests.Layout;

[TestClass]
public sealed class ContentAnalysisTests
{
    /// <summary>
    /// A layout reads the properties of its text once, and calls what is below <see cref="TextAnalysis"/> with them. The results are the same.
    /// </summary>
    [TestMethod]
    public void ALayout_KnowsTheSameAsTextAnalysis()
    {
        var random = new Random(20261226);
        const string Units = "aB1 .,(-\u05D0\u05B0\u0628\u0644\u0301\u200D\uFE0F\u0915\u094D\u0E01\u0E31文、\u30AB\u1100\uD83D\uDE00\uDC00\n\r\u2029\u00A0\u00AD\u200B\u202E\u2067\u2069\u202C\t";
        var fonts = FontCollection.FromFaces([.. TestFonts.All.Select(ShapingCase.GetFace)]);
        var style = new TextStyle(new Font(ShapingCase.GetFace(TestFonts.NotoSans), 16));
        var content = new TextContent();
        using var shaper = new TextShaper();
        var analysis = new ContentAnalysis(content, fonts, shaper);
        for (var round = 0; round < 5000; round++)
        {
            var text = new string(random.GetItems<char>(Units, random.Next(40)));
            var direction = (TextDirection)random.Next(3);
            content.Clear();
            content.SetStyle(style);
            content.AddText(text);
            analysis.Analyze(direction, segmenter: null);

            var message = $"{direction}: {string.Concat(text.Select(static unit => $"\\u{(int)unit:X4}"))}";
            var levels = new byte[text.Length];
            TextAnalysis.GetLevels(text, direction, levels);
            CollectionAssert.AreEqual(levels, analysis.Levels.ToArray(), message);
            var boundaries = new TextBoundaries[text.Length + 1];
            TextAnalysis.GetBoundaries(text, TextBoundaries.Line, boundaries);
            boundaries[^1] |= TextBoundaries.MandatoryLine; // For a layout, the end of the text ends a line too.
            CollectionAssert.AreEqual(boundaries, text.Length == 0 ? boundaries : analysis.Boundaries.ToArray(), message);
            var scripts = new UnicodeScript[text.Length];
            TextAnalysis.GetScripts(text, scripts);
            foreach (var item in analysis.Items.AsSpan())
            {
                for (var i = item.Start; i < item.End && item.Kind == TextItemKind.Text; i++)
                {
                    Assert.IsTrue((boundaries[i] & TextBoundaries.Character) == 0 || scripts[i] == item.Script, $"{message}, {i}");
                }
            }
        }
    }
}
