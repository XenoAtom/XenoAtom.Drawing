using System.Diagnostics.CodeAnalysis;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>Runs the engine of <c>site/docs/text-lines.md</c>, because whoever copies it gets its mistakes too. The font changes at the places 5 and 21.</summary>
[TestClass]
public class TextLinesTests
{
    private static readonly Font s_font = new(Load(TestFonts.NotoSans), 16);
    private static readonly FontCollection s_fonts = FontCollection.FromFaces(Load(TestFonts.Hebrew), Load(TestFonts.EmojiLayers));

    private static string s_code = "";

    private static FontFace Load(string name) => FontFace.Load(TestFonts.GetPath(name));

    [ClassInitialize]
    public static void ReadPage(TestContext context)
    {
        s_code = CodeExample.FromPage("site/docs/text-lines.md").Single(static example => example.Text.Contains("int FindEnd(")).Text;
        Replace("string text = \"Some words are larger, and some are Hebrew: שלום עולם.\";", "string text = Input;");
        Replace("FontCollection.System", "Fonts");
        Replace("(maximum, lineHeight) = (200.0,", "(maximum, lineHeight) = (Maximum,");
        Replace("    TextAnalysis.GetVisualOrder(lineLevels, order);\n", "    TextAnalysis.GetVisualOrder(lineLevels, order);\n    AddLine(start, end, order.Select(index => line[index]));\n");
        Replace("recorder.FillRect(RectF64.FromSize(caretX, top, 1, lineHeight), Colors.Black);", "Carets.Add(caretX);");

        static void Replace(string old, string value)
        {
            Assert.HasCount(2, s_code.Split(old), $"The page has no longer one time: {old}");
            s_code = s_code.Replace(old, value);
        }
    }

    /// <summary>What the code of the page uses, and what it finds.</summary>
    public abstract class Engine : Surroundings
    {
        protected Engine() => (recorder, font) = (new PictureRecorder(), s_font);

        public string Input { get; set; } = "";

        public double Maximum { get; set; } = 200;

        public List<string> Lines { get; } = [];

        public List<double> Widths { get; } = [];

        public List<double> Carets { get; } = [];

        protected static FontCollection Fonts => s_fonts;

        public abstract void Run();

        /// <summary>Adds a line as text: its range, and its pieces from left to right.</summary>
        protected void AddLine(int start, int end, IEnumerable<ShapedText> pieces)
        {
            var all = pieces.ToArray();
            Assert.IsFalse(all.Any(static piece => piece.HasMissingGlyphs));
            Lines.Add($"{start}..{end}: {string.Join(", ", all.Select(static piece => $"{piece.Range.Start}..{piece.Range.End}"))}");
            Widths.Add(all.Sum(static piece => piece.Advance));
        }

        protected override void DrawFrame(PictureRecorder recorder) => throw new NotSupportedException();

        protected override void DrawScene(CommandBuffer commands, Framebuffer framebuffer) => throw new NotSupportedException();

        protected override int AcquireImage() => throw new NotSupportedException();

        protected override RenderResult DrawAndPresent(PictureRecorder recorder, RenderOptions options, PixelArea area) => throw new NotSupportedException();

        protected override bool TryReadInfo(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BitmapInfo? info) => throw new NotSupportedException();

        protected override byte[] DecodePixels(ReadOnlySpan<byte> data, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    [TestMethod]
    [DataRow("abcd\U0001F600", "0..6: 0..4, 4..6", DisplayName = "The style changes inside of an emoji")]
    [DataRow("abcde\u0301f", "0..7: 0..6, 6..7", DisplayName = "The style changes inside of a letter with an accent")]
    [DataRow("a\u2028b", "0..2: 0..1 | 2..3: 2..3", DisplayName = "A line must end")]
    [DataRow("\u2067\u05D0\u05D1 \u2069", "0..5: 0..1, 1..3", DisplayName = "A space before the end of an isolate")]
    [DataRow("a \u05D0\u05D1 ", "0..5: 0..2, 2..4", DisplayName = "A space after Hebrew")]
    public void TheEngine_IsRightWhereEnginesGoWrong(string text, string lines)
    {
        var engine = Run(text, 200);
        Assert.AreEqual(lines, string.Join(" | ", engine.Lines));

        // The caret at the end of the text is behind all of the last line, also behind the spaces that need no room.
        using var shaper = new TextShaper();
        var space = text[^1] is ' ' or '\u2069' ? shaper.Shape(" ", new(0, 1), s_font, default).Advance : 0;
        Assert.AreEqual(engine.Widths[^1] + space, engine.Carets.Single(), 1e-9);
    }

    [TestMethod]
    public void TheEngine_FillsTheLines()
    {
        var text = "Some words are larger, and some are Hebrew: \u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD.";
        var previousCount = int.MaxValue;
        foreach (var maximum in new[] { 100, 200, 400, 1000 })
        {
            var engine = Run(text, maximum);
            Assert.IsTrue(engine.Widths.All(width => width <= maximum), $"{maximum}: {string.Join(", ", engine.Widths)}");
            Assert.IsLessThan(previousCount, engine.Lines.Count);
            previousCount = engine.Lines.Count;
        }
        Assert.AreEqual(1, previousCount);
    }

    private static Engine Run(string text, double maximum)
    {
        var engine = CodeCompiler.Create<Engine>(s_code);
        (engine.Input, engine.Maximum) = (text, maximum);
        engine.Run();
        return engine;
    }
}
