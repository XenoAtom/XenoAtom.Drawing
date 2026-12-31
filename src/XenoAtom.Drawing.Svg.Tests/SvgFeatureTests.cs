using System.Text;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Svg.Tests;

/// <summary>What the suite of resvg does not show, because it needs another font, or because resvg does it in another way.</summary>
[TestClass]
public sealed class SvgFeatureTests
{
    private const string Letters = "font-family='Noto Sans' font-size='20'";

    /// <summary>Asserts that two files have the same picture, up to the rounding of a pixel.</summary>
    private static void AssertSame(string expected, string actual, int tolerance = 2)
    {
        var (first, second) = (SvgFile.Read(expected), SvgFile.Read(actual));
        Assert.AreEqual("", string.Join(", ", second.Omissions.ToArray()));
        var (firstPixels, secondPixels) = (SvgFile.Draw(first, 3), SvgFile.Draw(second, 3));
        Assert.IsTrue(firstPixels.Values.Any(pixel => pixel.A > 0), "The expected picture is empty");
        for (var i = 0; i < firstPixels.Values.Length; i++)
        {
            var (a, b) = (firstPixels.Values[i], secondPixels.Values[i]);
            if (Math.Abs(a.A - b.A) > tolerance || (a.A > 8 && (Math.Abs(a.R - b.R) > tolerance || Math.Abs(a.G - b.G) > tolerance || Math.Abs(a.B - b.B) > tolerance)))
            {
                Assert.Fail($"{i % firstPixels.Width}, {i / firstPixels.Width}: {a} and {b}");
            }
        }
    }

    [TestMethod]
    [DataRow("<text x='5 30 60' y='30 40'>abc</text>", "<text x='5' y='30'>a</text><text x='30' y='40'>b</text><text x='60' y='40'>c</text>")]
    [DataRow("<text x='5' y='30' dx='0 10' dy='0 5 -5'>a<tspan dx='9'>b</tspan></text>", "<text x='5' y='30'>a<tspan dx='9' dy='5'>b</tspan></text>")]
    [DataRow("<text x='5 40' y='50' rotate='90 45'>ab</text>", "<text transform='translate(5 50) rotate(90)'>a</text><text transform='translate(40 50) rotate(45)'>b</text>")]
    [DataRow("<text x='5' y='30' rotate='0'>abc</text>", "<text x='5' y='30'>abc</text>")]
    [DataRow("<text x='95' y='30' direction='rtl'>ab</text>", "<text x='95' y='30' text-anchor='end'>ab</text>")]
    [DataRow("<text x='5' y='30' style='font: 20px/30px \"Noto Sans\"'>ab</text>", "<text x='5' y='30'>ab</text>")]
    [DataRow("<text x='5' y='30' xml:space='preserve'>a  b</text>", "<text x='5' y='30'>a&#160;&#160;b</text>")]
    [DataRow("<text x='5' y='30'>a\n   b </text>", "<text x='5' y='30'>a b</text>")]
    [DataRow("<text x='5' y='30'><![CDATA[a<b]]><!-- c --></text>", "<text x='5' y='30'>a&lt;b</text>")]
    [DataRow("<text x='5' y='30'>a&#x2028;b</text>", "<text x='5' y='30'>a b</text>")]
    [DataRow("<text x='5' y='30' word-spacing='10'>a b</text>", "<text x='5' y='30'>a <tspan dx='10'>b</tspan></text>")]
    [DataRow("<text x='5' y='30'>a<tspan baseline-shift='5'>b</tspan></text>", "<text x='5' y='30'>a<tspan dy='-5'>b</tspan></text>")]
    [DataRow("<text x='5' y='30'>a<tspan baseline-shift='25%'>b<tspan baseline-shift='-5'>c</tspan></tspan></text>", "<text x='5' y='30'>a<tspan dy='-5'>b</tspan><tspan dy='5'>c</tspan></text>")]
    public void Text_IsLaidOut(string text, string same) => AssertSame($"<g {Letters}>{same}</g>", $"<g {Letters}>{text}</g>");

    [TestMethod]
    [DataRow("text-before-edge")]
    [DataRow("middle")]
    [DataRow("central")]
    [DataRow("hanging")]
    [DataRow("text-after-edge")]
    public void Text_StandsOnABaseline(string baseline)
    {
        var font = new Font(FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)), 20);
        var down = baseline switch
        {
            "text-before-edge" => font.Metrics.Ascent,
            "middle" => font.Metrics.XHeight / 2,
            "central" => font.GetBaseline(FontBaseline.IdeographicCenter, UnicodeScript.Common),
            "hanging" => font.GetBaseline(FontBaseline.Hanging, UnicodeScript.Common),
            _ => -font.Metrics.Descent,
        };
        var expected = $"<text {Letters} x='5' y='{FormattableString.Invariant($"{50 + down}")}'>ab</text>";
        AssertSame(expected, $"<text {Letters} x='5' y='50' dominant-baseline='{baseline}'>ab</text>");
        AssertSame(expected, $"<text {Letters} x='5' y='50'><tspan alignment-baseline='{baseline}'>ab</tspan></text>");
    }

    [TestMethod]
    [DataRow("underline")]
    [DataRow("overline")]
    [DataRow("line-through")]
    public void Text_HasLines(string line)
    {
        var metrics = new Font(FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)), 20).Metrics;
        var (top, thickness) = line switch
        {
            "underline" => (metrics.UnderlinePosition, metrics.UnderlineThickness),
            "overline" => (-metrics.Ascent, metrics.UnderlineThickness),
            _ => (-metrics.StrikethroughPosition, metrics.StrikethroughThickness),
        };

        // The line has the paint of the element that asks for it, and goes through all elements in it
        var pixels = SvgFile.Draw(SvgFile.Read($"<g fill='red' text-decoration='{line}'><text {Letters} x='5' y='50'>.  .<tspan fill='blue'>.  .</tspan></text></g>".Replace("  ", "&#160;&#160;")), 4);
        var row = (int)((50 + top + thickness / 2) * 4);
        var first = Enumerable.Range(0, pixels.Width).First(x => pixels[x, row].A > 200);
        var last = Enumerable.Range(0, pixels.Width).Last(x => pixels[x, row].A > 200);
        Assert.IsGreaterThan(100, last - first);
        for (var x = first + 1; x < last; x++) // The ends are not at whole pixels
        {
            Assert.AreEqual("ff0000", pixels.GetHex(x, row), $"{x}");
            Assert.AreEqual(255, pixels[x, row].A, $"There is a gap at {x}");
        }
    }

    [TestMethod]
    public void Text_IsBoldAndSlanted_WithoutSuchAFont()
    {
        int Count(string attributes) => SvgFile.Draw(SvgFile.Read($"<text font-family='Noto Sans' font-size='60' x='5' y='70' {attributes}>l</text>"), 2).Values.Sum(pixel => pixel.A) / 255;
        var fonts = new[] { "", "font-weight='bold'", "font-weight='700'", "style='font: bold 60px \"Noto Sans\"'" }.Select(Count).ToArray();
        Assert.IsGreaterThan(fonts[0] * 1.15, fonts[1]);
        Assert.AreEqual(fonts[1], fonts[2]);
        Assert.AreEqual(fonts[1], fonts[3]);

        string FindTop(string attributes) => string.Join(",", Enumerable.Range(0, 100).Where(x => SvgFile.Draw($"<text font-family='Noto Sans' font-size='60' x='5' y='70' {attributes}>l</text>")[x, 30].A > 128));
        Assert.AreNotEqual(FindTop(""), FindTop("font-style='italic'"));
    }

    [TestMethod]
    public void Text_HasTheColorsOfItsFont()
    {
        var fonts = FontCollection.FromFaces(FontFace.Load(TestFonts.GetPath(TestFonts.EmojiLayers)), FontFace.Load(TestFonts.GetPath(TestFonts.EmojiBitmaps)));
        foreach (var family in fonts.GetFamilyNames())
        {
            var svg = SvgPicture.Parse(SvgFile.Create($"<text font-family='{family}' font-size='80' y='80'>\U0001F600</text>"), new SvgOptions { Fonts = fonts });
            Assert.IsTrue(svg.Omissions.IsEmpty, $"{svg.Omissions.ToArray().FirstOrDefault()}");
            Assert.IsGreaterThan(200, SvgFile.Draw(svg).Values.Count(pixel => pixel is { A: 255, R: > 200, G: > 120, B: < 100 }), family);
        }
    }

    [TestMethod]
    public void Marker_HasTheColorsOfItsPath()
    {
        const string marker = "<marker id='a' markerUnits='userSpaceOnUse' markerWidth='20' markerHeight='20' refX='10' refY='10'><path d='M0 0H20V10H0Z' fill='context-stroke'/><path d='M0 10H20V20H0Z' fill='context-fill'/></marker>";
        var pixels = SvgFile.Draw($"{marker}<path d='M50 50H90' stroke='red' fill='blue' marker-start='url(#a)'/>");
        Assert.AreEqual("ff0000", pixels.GetHex(45, 45));
        Assert.AreEqual("0000ff", pixels.GetHex(45, 55));
        CollectionAssert.AreEqual(new[] { "'context-stroke' of a gradient or a pattern" },
            SvgFile.GetOmissions($"{marker}<linearGradient id='g'><stop/><stop offset='1'/></linearGradient><path d='M50 50L90 90' stroke='url(#g)' marker-start='url(#a)'/>"));
    }

    // An arc is several curves, and the file has no point between them.
    [TestMethod]
    [DataRow("M10 50A40 40 0 1 1 90 50", 2)]
    [DataRow("M10 50A40 40 0 1 1 90 50Z", 3)]
    [DataRow("M10 50a40 40 0 1 1 80 0a40 40 0 1 1 -80 0", 3)]
    [DataRow("M10 50h9v9zh9", 5)]
    [DataRow("M10 50h9M20 20M30 30h9", 4)]
    [DataRow("M10 50A0 40 0 1 1 90 50", 2)]
    public void Vertices_AreThoseOfTheFile(string path, int count)
    {
        var builder = new PathBuilder();
        var verbs = new List<int>();
        Assert.IsTrue(new Helpers.SvgPathReader(path, builder) { InnerVerbs = verbs }.TryRead());
        Assert.HasCount(count, new SvgShape(builder.Build(), verbs).Vertices);
    }

    [TestMethod]
    public void NonScalingStroke_KeepsItsWidth()
        => AssertSame("<path d='M20 0V100' stroke='red' stroke-width='4'/>", "<path d='M2 0V10' stroke='red' stroke-width='4' vector-effect='non-scaling-stroke' transform='scale(10)'/>");

    [TestMethod]
    public void Image_IsAnotherFile()
    {
        string Embed(string file, bool isBase64) => isBase64 ? $"data:image/svg+xml;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(file))}" : $"data:image/svg+xml,{Uri.EscapeDataString(file)}";
        var inner = "<svg xmlns='http://www.w3.org/2000/svg' width='10' height='10'><script/><rect id='r' width='10' height='5' fill='currentColor'/></svg>";
        foreach (var isBase64 in (ReadOnlySpan<bool>)[true, false])
        {
            var svg = SvgPicture.Parse(SvgFile.Create($"<image x='20' y='20' width='40' height='40' href='{Embed(inner, isBase64)}'/><use href='#r'/>"), new SvgOptions { CurrentColor = Colors.Red });
            Assert.AreEqual("the element 'script'", svg.Omissions[0].Feature);
            var pixels = SvgFile.Draw(svg);
            Assert.AreEqual("000000", pixels.GetHex(40, 30), "The color of the options is not the one of the file inside");
            Assert.AreEqual("-", pixels.GetHex(40, 50));
            Assert.AreEqual("-", pixels.GetHex(5, 2), "The names of the file inside are its own");
        }
    }

    // A gray mask is the same, whichever numbers the frame mixes.
    [TestMethod]
    [DataRow(BlendSpace.EncodedSrgb)]
    [DataRow(BlendSpace.Linear)]
    public void MaskInLinearLight_DoesNotFollowTheFrame(BlendSpace space)
    {
        var svg = SvgFile.Read("<mask id='a' color-interpolation='linearRGB'><rect width='99' height='99' fill='#bcbcbc'/></mask><rect width='99' height='99' mask='url(#a)'/>");
        var recorder = new PictureRecorder();
        recorder.Draw(svg.Picture);
        var pixels = recorder.ToBitmap(new(100, 100), new RenderOptions { BlendSpace = space }).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight).Pixels;
        Assert.AreEqual(128, pixels[(50 * 100 + 50) * 4 + 3], 2);
    }

    [TestMethod]
    [DataRow("rect { fill: red }", "")]
    [DataRow(".a { fill: red } rect { fill: blue }", "class='b a'")]
    [DataRow("g > .a { fill: red } .a { fill: blue }", "class='a'")]
    [DataRow("svg #r[width='99'] { fill: red } #r { fill: blue }", "")]
    [DataRow("rect { fill: red !important }", "style='fill: blue'")]
    [DataRow("/* a } */ rect { fill: blue; fill: red; }", "fill='green'")]
    [DataRow("@media print { rect { fill: blue } } rect, circle { fill: red }", "")]
    [DataRow("rect:hover { fill: blue } rect { fill: red }", "")]
    [DataRow("rect { fill: blue", "style='fill: red'")]
    public void StyleSheet_SetsTheColor(string sheet, string attributes)
        => Assert.AreEqual("ff0000", SvgFile.Draw($"<style>{sheet.Replace(">", "&gt;")}</style><g><rect id='r' width='99' height='99' {attributes}/></g>").GetHex(50, 50));
}
