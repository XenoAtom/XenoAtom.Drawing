using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Svg.Tests;

[TestClass]
public sealed class SvgPictureTests
{
    private const string Head = """<svg xmlns="http://www.w3.org/2000/svg" """;

    [TestMethod]
    [DataRow("""width="30" height="20" """, 30.0, 20.0, null)]
    [DataRow("""width="30" height="20" viewBox="1 2 3 4" """, 30.0, 20.0, "1 2 3 4")]
    [DataRow("""viewBox="1 2 3 4" """, 3.0, 4.0, "1 2 3 4")]
    [DataRow("""width="1in" height="50%" viewBox="0 0 10 40" """, 96.0, 20.0, "0 0 10 40")]
    [DataRow("", 300.0, 150.0, null)] // As in a browser
    [DataRow("""width="0" height="-5" """, 300.0, 150.0, null)]
    [DataRow("""width="a" height="NaN" viewBox="1 2 3" """, 300.0, 150.0, null)]
    [DataRow("""viewBox="0 0 0 0" """, 300.0, 150.0, "0 0 0 0")]
    public void Size_AndViewBox(string attributes, double width, double height, string? viewBox)
    {
        var svg = SvgPicture.Parse($"{Head}{attributes}/>", SvgFile.Options);
        Assert.AreEqual(new SizeF64(width, height), svg.Size);
        Assert.AreEqual(viewBox, svg.ViewBox is { } box ? $"{box.Left} {box.Top} {box.Width} {box.Height}" : null);
        Assert.IsTrue(svg.Picture.IsEmpty);
    }

    [TestMethod]
    public void Picture_IsCutAtTheSize()
    {
        var pixels = SvgFile.Draw(SvgPicture.Parse($"""{Head}width="10" height="10" viewBox="0 0 20 20"><rect x="-5" y="-5" width="99" height="20" fill="#123456"/></svg>""", SvgFile.Options), 2);
        Assert.AreEqual("123456", pixels.GetHex(19, 14));
        Assert.AreEqual("-", pixels.GetHex(19, 16));
        var bounds = SvgPicture.Parse($"""{Head}width="10" height="10"><rect x="-5" y="-5" width="99" height="99"/></svg>""", SvgFile.Options).Picture.Bounds;
        Assert.AreEqual(new RectF64(0, 0, 10, 10), bounds);
    }

    [TestMethod]
    [DataRow("utf-8")]
    [DataRow("utf-8 with a mark")]
    [DataRow("utf-16")]
    [DataRow("utf-16BE")]
    [DataRow("iso-8859-1")]
    public void Encodings(string name)
    {
        var encoding = name.StartsWith("utf-8", StringComparison.Ordinal) ? Encoding.UTF8 : Encoding.GetEncoding(name);
        var text = $"""<?xml version="1.0" encoding="{encoding.WebName}"?>{Head}width="9" height="9"><rect id="é" width="9" height="9" fill="red"/></svg>""";
        byte[] data = [.. name is "utf-8" or "iso-8859-1" ? [] : encoding.GetPreamble(), .. encoding.GetBytes(text)];
        Assert.AreEqual("ff0000", SvgFile.Draw(SvgPicture.Parse(data, SvgFile.Options)).GetHex(4, 4));
        Assert.AreEqual("ff0000", SvgFile.Draw(SvgPicture.Load(new MemoryStream(data), SvgFile.Options)).GetHex(4, 4));
    }

    [TestMethod]
    [DataRow("utf-32")]
    [DataRow("utf-32BE")]
    public void Encoding_ThatIsNotKnown_IsNamed(string name)
    {
        var encoding = Encoding.GetEncoding(name);
        byte[] data = [.. encoding.GetPreamble(), .. encoding.GetBytes("<svg/>")];
        Assert.Contains("utf-32", Assert.ThrowsExactly<InvalidDataException>(() => SvgPicture.Parse(data)).Message);
    }

    [TestMethod]
    public void Load_ReadsAFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.svg");
        try
        {
            File.WriteAllText(path, SvgFile.Create("""<rect width="9" height="9" fill="lime"/>"""));
            Assert.AreEqual("00ff00", SvgFile.Draw(SvgPicture.Load(path)).GetHex(4, 4));
            Assert.AreEqual("00ff00", SvgFile.Draw(SvgPicture.Load(path, SvgFile.Options)).GetHex(4, 4));
        }
        finally
        {
            File.Delete(path);
        }
        Assert.ThrowsExactly<FileNotFoundException>(() => SvgPicture.Load(path));
        Assert.ThrowsExactly<ArgumentNullException>(() => SvgPicture.Load((string)null!));
        Assert.ThrowsExactly<ArgumentException>(() => SvgPicture.Load(""));
        Assert.ThrowsExactly<ArgumentNullException>(() => SvgPicture.Load((Stream)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => SvgPicture.Load(path, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => SvgPicture.Parse("", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => SvgPicture.TryParse("", null!, out _, out _));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("hello")]
    [DataRow("<svg")]
    [DataRow("""<svg xmlns="http://www.w3.org/2000/svg"><g></svg>""")]
    [DataRow("""<svg xmlns="http://www.w3.org/2000/svg"><g a="1" a="2"/></svg>""")]
    [DataRow("""<svg xmlns="http://www.w3.org/2000/svg">&nothing;</svg>""")]
    [DataRow("""<svg xmlns="http://www.w3.org/2000/svg"/><svg/>""")]
    [DataRow("""<html xmlns="http://www.w3.org/1999/xhtml"/>""")]
    [DataRow("""<svg xmlns="http://www.example.com"/>""")]
    [DataRow("""<svg xmlns="http://www.w3.org/2000/svg" xmlns:s="http://www.w3.org/2000/svg"></s:svg>""")]
    [DataRow("<svg><title>\u0001</title></svg>")]
    [DataRow("<svg><text>&#1;</text></svg>")]
    [DataRow("""<svg xmlns:a="b" xmlns:a="c"/>""")]
    [DataRow("""<svg xmlns:a="b"><a:b:c/></svg>""")]
    [DataRow("""<svg xmlns:a="b"><a:/></svg>""")]
    public void DamagedFiles_AreRefused(string text)
    {
        Assert.IsFalse(SvgPicture.TryParse(text, SvgOptions.Default, out var picture, out var error));
        Assert.IsNull(picture);
        Assert.IsNotNull(error);
        Assert.AreEqual(error, Assert.ThrowsExactly<InvalidDataException>(() => SvgPicture.Parse(text)).Message);
        Assert.IsFalse(SvgPicture.TryParse(Encoding.UTF8.GetBytes(text), SvgOptions.Default, out picture, out error));
        Assert.IsNull(picture);
        Assert.IsNotNull(error);
    }

    [TestMethod]
    public void DamagedFile_SaysTheLine()
        => Assert.Contains("line 3", Assert.ThrowsExactly<InvalidDataException>(() => SvgPicture.Parse("<svg xmlns=\"http://www.w3.org/2000/svg\">\n<g>\n</svg>")).Message);

    [TestMethod]
    public void CompressedFile_SaysWhatToDo()
    {
        var data = new MemoryStream();
        using (var stream = new GZipStream(data, CompressionLevel.Fastest, leaveOpen: true))
        {
            stream.Write(Encoding.UTF8.GetBytes(SvgFile.Create("""<rect width="9" height="9" fill="red"/>""")));
        }
        Assert.Contains("GZipStream", Assert.ThrowsExactly<InvalidDataException>(() => SvgPicture.Parse(data.ToArray())).Message);
        data.Position = 0;
        Assert.AreEqual("ff0000", SvgFile.Draw(SvgPicture.Load(new GZipStream(data, CompressionMode.Decompress), SvgFile.Options)).GetHex(4, 4));
    }

    [TestMethod]
    public void CurrentColor_IsTheOneOfTheOptions()
    {
        var file = SvgFile.Create("""<rect width="9" height="9" fill="currentColor"/><g color="red"><rect x="20" width="9" height="9" fill="currentColor"/></g>""");
        var pixels = SvgFile.Draw(SvgPicture.Parse(file, new SvgOptions { CurrentColor = Color.Parse("#00ff80") }));
        Assert.AreEqual("00ff80", pixels.GetHex(4, 4));
        Assert.AreEqual("ff0000", pixels.GetHex(24, 4));
        Assert.AreEqual("000000", SvgFile.Draw(SvgPicture.Parse(file)).GetHex(4, 4));
    }

    // Without the function, the reader opens nothing, and says so.
    [TestMethod]
    public void LoadImage_GetsTheLinksThatAreNotInTheFile()
    {
        var links = new List<string>();
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 4, 4), Colors.Blue);
        var image = recorder.ToBitmap(new(4, 4));
        var file = SvgFile.Create("""
            <image id="a" width="9" height="9" href="a.png"/><use href="#a" x="20"/><image width="9" height="9" y="20" href="/etc/passwd"/>
            <image width="9" height="9" href="https://example.com/b.png"/>
            """);
        var svg = SvgPicture.Parse(file, new SvgOptions
        {
            LoadImage = link =>
            {
                links.Add(link);
                return link == "a.png" ? image : null;
            },
        });
        CollectionAssert.AreEqual(new[] { "a.png", "/etc/passwd", "https://example.com/b.png" }, links); // An image that is used again is asked for once
        Assert.HasCount(2, svg.Omissions.ToArray());
        var pixels = SvgFile.Draw(svg);
        Assert.AreEqual("0000ff", pixels.GetHex(4, 4));
        Assert.AreEqual("0000ff", pixels.GetHex(24, 4));

        svg = SvgPicture.Parse(file);
        Assert.AreEqual("the image 'a.png', which is not in the file", svg.Omissions[0].Feature);
        Assert.HasCount(3, svg.Omissions.ToArray());
    }

    [TestMethod]
    [DataRow("""<script>alert(1)</script>""", "the element 'script'")]
    [DataRow("""<rect width="9" height="9"><title>a</title><animate attributeName="x"/></rect>""", "the element 'animate'")]
    [DataRow("""<g><animateTransform/></g>""", "the element 'animateTransform'")]
    [DataRow("""<foreignObject/>""", "the element 'foreignObject'")]
    [DataRow("""<text>a<textPath href="#a">b</textPath></text>""", "the element 'textPath'")]
    [DataRow("""<text textLength="9">a</text>""", "the attribute 'textLength'")]
    [DataRow("""<text writing-mode="tb">a</text>""", "vertical text")]
    [DataRow("""<text font-family="Nobody, 'Knows'">a</text>""", "the font 'Nobody, 'Knows''")]
    [DataRow("""<text font-family="Nobody, 'Noto Sans'">a</text>""", "")]
    [DataRow("""<text>一</text>""", "a character that no font has")]
    [DataRow("""<rect width="9" height="9" clip-path="url(a.svg#b)"/>""", "a clip in another file")]
    [DataRow("""<rect width="9" height="9" fill="url(other.svg#a)"/>""", "a paint in another file")]
    [DataRow("""<rect width="9vw" height="9"/>""", "the unit 'vw'")]
    [DataRow("""<style>@media print { rect { fill: red } }</style>""", "the rule '@media' in a style sheet")]
    [DataRow("""<image width="9" height="9" href="data:image/png;base64,AAAA"/>""", "an image of a format that is not supported")]
    [DataRow("""<filter id="a"><feGaussianBlur in="BackgroundImage"/></filter><rect width="9" height="9" filter="url(#a)"/>""", "the input 'BackgroundImage' of a filter")]
    [DataRow("""<metadata><a xmlns="b"/></metadata><title>a</title><desc>a</desc><defs/><b xmlns="c"/>""", "")]
    public void Omissions_SayWhatIsLeftOut(string content, string expected) => Assert.AreEqual(expected, string.Join(", ", SvgFile.GetOmissions(content)));

    [TestMethod]
    public void Omissions_HaveALineAndComeOnce()
    {
        var omissions = SvgFile.Read("\n\n<script/>\n<script/>\n<foreignObject/>").Omissions;
        Assert.AreEqual(2, omissions.Length);
        Assert.AreEqual(new SvgOmission("the element 'script'", 3), omissions[0]);
        Assert.AreEqual(new SvgOmission("the element 'foreignObject'", 5), omissions[1]);
        Assert.AreEqual(100, SvgFile.Read(string.Concat(Enumerable.Range(0, 200).Select(i => $"<a{i}/>"))).Omissions.Length);
    }

    [TestMethod]
    public void Picture_IsDrawnOnSeveralThreads()
    {
        var file = SvgFile.Create("""
            <defs><pattern id="p" width="0.1" height="0.1"><circle r="4" fill="red"/></pattern><mask id="m"><rect width="99" height="70" fill="white"/></mask>
            <filter id="f"><feGaussianBlur stdDeviation="2"/></filter></defs>
            <g mask="url(#m)"><rect width="99" height="99" fill="url(#p)"/><text x="9" y="40" filter="url(#f)">Several</text></g>
            """);
        var expected = SvgFile.Draw(SvgPicture.Parse(file, SvgFile.Options)).Values;
        var svg = SvgPicture.Parse(file, SvgFile.Options);
        Parallel.For(0, 32, i =>
        {
            // Half of the threads read the same file at the same time, with the same options and fonts
            var pixels = SvgFile.Draw(i % 2 == 0 ? svg : SvgPicture.Parse(file, SvgFile.Options)).Values;
            Assert.IsTrue(expected.AsSpan().SequenceEqual(pixels));
        });
    }

    [TestMethod]
    public void DrawingAgain_AllocatesNothing()
    {
        var svg = SvgFile.Read("""
            <defs><pattern id="p" width="0.1" height="0.1"><circle r="4" fill="red"/></pattern><linearGradient id="g"><stop/><stop offset="1" stop-color="blue"/></linearGradient>
            <mask id="m"><rect width="99" height="70" fill="white"/></mask><filter id="f"><feGaussianBlur stdDeviation="2"/></filter>
            <marker id="k"><circle r="2"/></marker></defs>
            <g mask="url(#m)"><rect width="99" height="99" fill="url(#p)"/><text x="9" y="40" filter="url(#f)">Several</text><path d="M9 9L50 50" stroke="url(#g)" marker-end="url(#k)"/></g>
            """);
        Assert.IsTrue(svg.Omissions.IsEmpty);
        var size = new Size32(300, 300);
        var pixels = new byte[size.Width * size.Height * 4];
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var recorder = new PictureRecorder();
        for (var i = 0; i < 20; i++)
        {
            Draw();
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 20; i++)
        {
            Draw();
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - allocated);

        void Draw()
        {
            recorder.Clear();
            recorder.Draw(svg.Picture, Matrix3x2F64.CreateScale(3));
            renderer.Render(new BitmapSpan(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, pixels, size.Width * 4), recorder);
        }
    }

    // A tile is an image, so it needs as many pixels as it covers. One that is seen once is no image, and is sharp in each size.
    [TestMethod]
    [DataRow("""<pattern id="p" width="0.5" height="0.5"><path d="M0 0L50 50V0Z"/></pattern>""", 1.0, false)]
    [DataRow("""<pattern id="p" width="0.5" height="0.5"><path d="M0 0L50 50V0Z"/></pattern>""", 6.0, true)]
    [DataRow("""<pattern id="p" width="1" height="1"><path d="M0 0L50 50V0Z"/></pattern>""", 1.0, true)]
    public void PatternScale_GivesTheTilesTheirPixels(string pattern, double scale, bool isSharp)
    {
        var svg = SvgPicture.Parse(SvgFile.Create($"""{pattern}<rect width="100" height="100" fill="url(#p)"/>"""), new SvgOptions { PatternScale = scale });
        var direct = SvgFile.Read("""<path d="M0 0L50 50V0Z"/>""");
        var (actual, expected) = (SvgFile.Draw(svg, 6), SvgFile.Draw(direct, 6));
        var largest = 0;
        for (var y = 0; y < 290; y++)
        {
            for (var x = 0; x < 290; x++)
            {
                largest = Math.Max(largest, Math.Abs(actual[x, y].A - expected[x, y].A));
            }
        }
        Assert.AreEqual(isSharp, largest < 32, $"{largest}");
    }

    // What the docs say for a frame that mixes linear light. The tiles of a pattern are images in this image, and do not take its way to mix
    [TestMethod]
    [DataRow("""<rect width="100" height="100"/><rect width="100" height="100" fill="#fff" fill-opacity="0.5"/>""")]
    [DataRow("""<pattern id="p" width="0.1" height="0.1"><rect width="10" height="10"/><rect width="10" height="10" fill="#fff" fill-opacity="0.5"/></pattern><rect width="100" height="100" fill="url(#p)"/>""")]
    public void PictureImage_MixesAsABrowserInALinearFrame(string content)
    {
        var svg = SvgFile.Read(content);
        var recorder = new PictureRecorder();
        var bounds = new RectF64(PointF64.Zero, svg.Size);
        recorder.DrawImage(new PictureImage(svg.Picture, bounds, new Size32(100, 100)) { BlendSpace = BlendSpace.EncodedSrgb }, bounds);
        var pixels = recorder.ToBitmap(new Size32(100, 100), new RenderOptions { BlendSpace = BlendSpace.Linear }).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight).Pixels;
        Assert.AreEqual(128, pixels[(50 * 100 + 50) * 4], 1.0);
    }

    [TestMethod]
    public void Options_AreChecked()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new SvgOptions { Fonts = null! });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SvgOptions { MaxLength = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SvgOptions { MaxElements = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SvgOptions { MaxImageBytes = 0 });
        foreach (var scale in (ReadOnlySpan<double>)[0, -1, double.NaN, double.PositiveInfinity])
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SvgOptions { PatternScale = scale });
        }
        Assert.AreSame(FontCollection.System, SvgOptions.Default.Fonts);
    }

    [TestMethod]
    public void TryParse_DefaultOverloads_ParseValidAndRejectInvalid()
    {
        var text = """<svg xmlns="http://www.w3.org/2000/svg" width="10" height="20"><rect width="10" height="20"/></svg>""";
        Assert.IsTrue(SvgPicture.TryParse(text.AsSpan(), out var fromText, out var textError));
        Assert.IsNull(textError);
        Assert.AreEqual(new SizeF64(10, 20), fromText.Size);

        Assert.IsTrue(SvgPicture.TryParse(System.Text.Encoding.UTF8.GetBytes(text), out var fromBytes, out var byteError));
        Assert.IsNull(byteError);
        Assert.AreEqual(new SizeF64(10, 20), fromBytes.Size);

        Assert.IsFalse(SvgPicture.TryParse("<not-svg/>".AsSpan(), out var badText, out var badTextError));
        Assert.IsNull(badText);
        Assert.IsNotNull(badTextError);

        Assert.IsFalse(SvgPicture.TryParse("<not-svg/>"u8, out var badBytes, out var badByteError));
        Assert.IsNull(badBytes);
        Assert.IsNotNull(badByteError);

        // Overload resolution priority disambiguates default/empty literals to ReadOnlySpan<char>.
        Assert.IsFalse(SvgPicture.TryParse(default, out var defaultPicture, out var defaultError));
        Assert.IsNull(defaultPicture);
        Assert.IsNotNull(defaultError);
    }
}
