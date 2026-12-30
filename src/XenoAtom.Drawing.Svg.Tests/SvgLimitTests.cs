using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace XenoAtom.Drawing.Svg.Tests;

/// <summary>Files that want to hang the reader, or to use all memory or the whole stack. All tests use the limits of <see cref="SvgOptions.Default"/>.</summary>
[TestClass]
public sealed class SvgLimitTests
{
    /// <summary>A computer without SIMD that runs other tests is much slower than the two seconds that the limits allow.</summary>
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(60);

    private static string Repeat(int count, Func<int, string> create) => string.Concat(Enumerable.Range(0, count).Select(create));

    /// <summary>Gets elements where each one shows the one before it several times: 10 levels with 10 of them are 10 billion.</summary>
    private static string Grow(Func<int, string> create) => $"""<g id="e0"><rect width="1" height="1"/></g>{Repeat(12, i => create(i + 1))}""";

    private static IEnumerable<(string Name, Func<string> GetContent)> GetFiles()
    {
        yield return ("use", () => $"""<defs>{Grow(i => $"""<g id="e{i}">{Repeat(10, _ => $"""<use href="#e{i - 1}"/>""")}</g>""")}</defs><use href="#e12"/>""");
        yield return ("use of symbols", () => $"""<defs>{Grow(i => $"""<symbol id="e{i}">{Repeat(10, _ => $"""<use href="#e{i - 1}"/>""")}</symbol>""")}</defs><use href="#e12"/>""");
        yield return ("use that shows nothing", () => $"""<defs><g id="e0"/>{Repeat(12, i => $"""<g id="e{i + 1}">{Repeat(10, _ => $"""<use href="#e{i}"/>""")}</g>""")}</defs><use href="#e12"/>""");
        yield return ("patterns", () => $"""<rect id="e0" width="1" height="1"/>{Repeat(12, i => $"""<pattern id="e{i + 1}" width="{0.3 + i * 0.01}" height="0.3">{Repeat(10, j => $"""<rect width="{i + j + 1}" height="9" fill="url(#e{i})"/>""")}</pattern>""")}<rect width="99" height="99" fill="url(#e12)"/>""");
        yield return ("patterns with open tiles", () => $"""<rect id="e0" width="1" height="1"/>{Repeat(8, i => $"""<pattern id="e{i + 1}" width="5" height="5" patternUnits="userSpaceOnUse" overflow="visible"><rect width="99" height="99" fill="url(#e{i})"/></pattern>""")}<rect width="99" height="99" fill="url(#e8)"/>""");
        yield return ("markers", () => $"""{Repeat(8, i => $"""<marker id="e{i + 1}" markerWidth="9" markerHeight="9"><path d="M0 0{Repeat(100, j => $" L{j} 1")}" marker-mid="url(#e{i})" stroke="red"/></marker>""")}<path d="M0 0{Repeat(100, j => $" L{j} 1")}" marker-mid="url(#e8)"/>""");
        yield return ("masks", () => $"""{Repeat(12, i => $"""<mask id="e{i + 1}">{Repeat(10, _ => $"""<rect width="9" height="9" mask="url(#e{i})"/>""")}</mask>""")}<rect width="99" height="99" mask="url(#e12)"/>""");
        yield return ("clips", () => $"""{Repeat(12, i => $"""<clipPath id="e{i + 1}">{Repeat(10, _ => $"""<rect width="9" height="9" clip-path="url(#e{i})"/>""")}</clipPath>""")}<rect width="99" height="99" clip-path="url(#e12)"/>""");
        yield return ("images of filters", () => $"""{Repeat(12, i => $"""<g id="g{i + 1}">{Repeat(10, _ => $"""<rect width="9" height="9" filter="url(#e{i})"/>""")}</g><filter id="e{i + 1}"><feImage href="#g{i + 1}"/></filter>""")}<rect width="99" height="99" filter="url(#e12)"/>""");
        yield return ("texts", () => $"""<defs><text id="e0">{new string('a', 10_000)}</text></defs>{Repeat(100_000, _ => """<use href="#e0"/>""")}""");
        yield return ("a path many times", () => $"""<defs><path id="e0" stroke="red" pathLength="9" stroke-dasharray="1" d="M0 0{Repeat(100_000, i => $" L{i % 100} {i % 77}")}"/></defs>{Repeat(100_000, _ => """<use href="#e0"/>""")}""");
        yield return ("dashes that all shapes inherit", () => $"""<g stroke="red" stroke-dasharray="{Repeat(1_000_000, _ => "1 ")}">{Repeat(100_000, _ => """<rect width="1" height="1"/>""")}</g>""");
        yield return ("points of a text that all inherit", () => $"""<defs><text id="e0" x="{Repeat(1_000_000, _ => "1 ")}">a</text></defs>{Repeat(100_000, _ => """<use href="#e0"/>""")}""");
        yield return ("rules", () => $"""<style>{Repeat(20_000, i => $".a{i}{{fill:red}}")}</style>{Repeat(100_000, _ => """<rect class="b" width="1" height="1"/>""")}""");
        yield return ("classes", () => $"""<style>{Repeat(20_000, i => $".a{i}{{fill:red}}")}</style>{Repeat(1_000, _ => $"""<rect class="{Repeat(1_000, i => $"b{i} ")}" width="1" height="1"/>""")}""");
        yield return ("deep selectors", () => $"""<style>{string.Join(" ", Enumerable.Repeat("g", 200))} rect {"{"}fill:red{"}"}</style>{Repeat(200, _ => "<g>")}{Repeat(20_000, _ => """<rect width="1" height="1"/>""")}{Repeat(200, _ => "</g>")}""");
        yield return ("stops", () => $"""<linearGradient id="e0">{Repeat(100_000, i => $"""<stop offset="{i / 100_000.0:R}"/>""")}</linearGradient>{Repeat(100_000, _ => """<rect width="1" height="1" fill="url(#e0)"/>""")}""");
        yield return ("gradients in a chain", () => $"""{Repeat(100_000, i => $"""<linearGradient id="e{i + 1}" href="#e{i}"/>""")}<rect width="1" height="1" fill="url(#e100000)"/>""");
        yield return ("bounds of a group", () => $"""{Repeat(100, _ => """<g clip-path="url(#c)">""")}{Repeat(100_000, _ => """<rect width="1" height="1"/>""")}{Repeat(100, _ => "</g>")}<clipPath id="c" clipPathUnits="objectBoundingBox"><rect width="1" height="1"/></clipPath>""");
        yield return ("steps of a filter", () => $"""<filter id="e0">{Repeat(100_000, _ => "<feOffset dx='1'/>")}</filter>{Repeat(10_000, _ => """<rect width="1" height="1" filter="url(#e0)"/>""")}""");
        yield return ("functions of a filter", () => $"""<rect width="9" height="9" filter="{Repeat(100_000, _ => "blur(1px) ")}"/>""");
        yield return ("paint order", () => $"""<g paint-order="{Repeat(1_000_000, i => "a ")}">{Repeat(100_000, _ => """<rect width="1" height="1"/>""")}</g>""");
        yield return ("fonts", () => $"""<g font-family="{Repeat(100_000, i => $"a{i},")}">{Repeat(10_000, _ => """<text>a</text>""")}</g>""");
        yield return ("spans", () => $"""<text>{Repeat(200, _ => "<tspan text-decoration='underline'>a")}{Repeat(200, _ => "</tspan>")}</text>""");
        yield return ("groups in a text", () => $"""<text font-size="9">{Repeat(200, _ => "<tspan opacity='0.9'>a")}{Repeat(200, _ => "b</tspan>")}</text>""");
        yield return ("groups in a text many times", () => $"""<defs><text id="e0">{Repeat(200, _ => "<tspan opacity='0.9'>")}{Repeat(1_000, _ => "<tspan filter='blur(1px)'>a</tspan>")}{Repeat(200, _ => "</tspan>")}</text></defs>{Repeat(50_000, _ => """<use href="#e0"/>""")}""");
        yield return ("attributes", () => $"""<rect {Repeat(100_000, i => $"a{i}='1' ")}/>""");
        yield return ("tiles far away", () => """<pattern id="p" width="1" height="1" patternUnits="userSpaceOnUse" overflow="visible"><defs/></pattern><rect x="1e17" width="16" height="1" fill="url(#p)"/>""");
        yield return ("tiles far away in no column", () => """<pattern id="p" width="1e30" height="1" patternUnits="userSpaceOnUse" overflow="visible"><defs/></pattern><path d="M0 0V1e300" stroke-width="0" fill="url(#p)"/>""");
        yield return ("conditions", () => $$"""<style>rect{{Repeat(200_000, _ => "[a]")}}{fill:red}</style>{{Repeat(50_000, _ => """<rect a="1"/>""")}}""");
        yield return ("conditions for classes", () => $$"""<style>rect{{Repeat(200_000, _ => ".a")}}{fill:red}</style>{{Repeat(50_000, _ => """<rect class="a"/>""")}}""");
        yield return ("selectors", () => $$"""<style>{{Repeat(8_000_000, _ => "a,")}}a{}</style>""");
        yield return ("steps of a selector", () => $$"""<style>{{Repeat(215_000, _ => "#a ")}}{fill:red}</style><rect id="a"/>""");
        yield return ("empty elements", () => Repeat(7_500_000, _ => "<a/>"));
        yield return ("values that are not valid", () => $"""<g style="{Repeat(500_000, _ => "fill:x;")}">{Repeat(100_000, _ => """<rect width="1" height="1"/>""")}</g>""");
        yield return ("angles of a text", () => $"""<defs><text id="e0" rotate="{Repeat(200_000, _ => "1 ")}">a</text></defs>{Repeat(50_000, _ => """<use href="#e0"/>""")}""");
        yield return ("languages", () => $"""<defs><g id="e0" systemLanguage="{Repeat(200_000, _ => ",")}"/></defs>{Repeat(50_000, _ => """<use href="#e0"/>""")}""");
        yield return ("view box", () => $"""<defs><symbol id="e0" viewBox="{Repeat(200_000, _ => "1 ")}"/></defs>{Repeat(50_000, _ => """<use href="#e0"/>""")}""");
        yield return ("alignment", () => $"""<defs><symbol id="e0" viewBox="0 0 1 1" preserveAspectRatio="{Repeat(200_000, _ => "a ")}"/></defs>{Repeat(50_000, _ => """<use href="#e0"/>""")}""");
        yield return ("numbers of a filter", () => $"""<filter id="e0"><feColorMatrix values="{Repeat(200_000, _ => "1 ")}"/></filter>{Repeat(50_000, _ => """<rect width="1" height="1" filter="url(#e0)"/>""")}""");
        yield return ("transform of a gradient", () => $"""<linearGradient id="e0" gradientTransform="{Repeat(50_000, _ => "translate(1)")}"><stop/><stop/></linearGradient>{Repeat(50_000, _ => """<rect width="1" height="1" fill="url(#e0)"/>""")}""");
        yield return ("link", () => $"""<defs><use id="e0" href="#{new string('a', 1_000_000)}"/></defs>{Repeat(50_000, _ => """<use href="#e0"/>""")}""");
        yield return ("name of an element", () => $"""<defs><g id="e0"><{new string('a', 1_000_000)}/></g></defs>{Repeat(50_000, _ => """<use href="#e0"/>""")}""");
        yield return ("elements that show nothing", () => $"""<defs><g id="e0">{Repeat(100_000, _ => "<defs/>")}</g></defs>{Repeat(50_000, _ => """<use href="#e0"/>""")}""");
        yield return ("texts that show nothing", () => $"""<defs><a id="e0">{Repeat(100_000, _ => "a<!---->")}</a></defs>{Repeat(50_000, _ => """<use href="#e0"/>""")}""");
        yield return ("empty texts", () => $"""<defs><text id="e0">{Repeat(100_000, _ => "<![CDATA[]]>")}</text></defs>{Repeat(50_000, _ => """<use href="#e0"/>""")}""");
        yield return ("elements in a gradient", () => $"""<linearGradient id="e0">{Repeat(100_000, _ => "<a xmlns='b'/>")}</linearGradient>{Repeat(50_000, _ => """<rect width="1" height="1" fill="url(#e0)"/>""")}""");
        yield return ("groups in a clip", () => $"""<clipPath id="e0">{Repeat(100_000, _ => "<g/>")}</clipPath>{Repeat(50_000, _ => """<rect width="1" height="1" clip-path="url(#e0)"/>""")}""");
    }

    public static IEnumerable<object[]> FileNames => GetFiles().Select(file => new object[] { file.Name });

    [TestMethod]
    [DynamicData(nameof(FileNames))]
    [Timeout(5 * 60 * 1000)]
    public void FilesThatGrow_EndSoon(string name)
    {
        var file = SvgFile.Create(GetFiles().First(file => file.Name == name).GetContent());
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        var isRead = SvgPicture.TryParse(file, SvgFile.Options, out var svg, out var error);
        var time = Stopwatch.GetElapsedTime(start);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: {file.Length:N0} letters, {time.TotalMilliseconds:0} ms, {allocated / 1e6:0} MB, {(isRead ? "read" : error)}"));
        Assert.IsLessThan(s_limit, time);
        Assert.IsLessThan(4L << 30, allocated);
        if (isRead)
        {
            // What was read can be drawn, too
            start = Stopwatch.GetTimestamp();
            var recorder = new PictureRecorder();
            recorder.Draw(svg!.Picture);
            recorder.ToBitmap(new(100, 100));
            time = Stopwatch.GetElapsedTime(start);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"drawn in {time.TotalMilliseconds:0} ms"));
            Assert.IsLessThan(s_limit, time);
        }
    }

    [TestMethod]
    [DataRow("""<g id="a"><use href="#a"/></g>""")]
    [DataRow("""<g id="a"><use href="#b"/></g><g id="b"><use href="#a"/></g>""")]
    [DataRow("""<symbol id="a"><use href="#a"/></symbol><use href="#a"/>""")]
    [DataRow("""<use id="a" href="#a"/>""")]
    [DataRow("""<pattern id="a" width="1" height="1"><rect width="9" height="9" fill="url(#a)"/></pattern><rect width="9" height="9" fill="url(#a)"/>""")]
    [DataRow("""<pattern id="a" href="#b"/><pattern id="b" href="#a"/><rect width="9" height="9" fill="url(#a)"/>""")]
    [DataRow("""<linearGradient id="a" href="#b"/><linearGradient id="b" href="#a"/><rect width="9" height="9" fill="url(#a)"/>""")]
    [DataRow("""<mask id="a" mask="url(#a)"><rect width="9" height="9" mask="url(#a)"/></mask><rect width="9" height="9" mask="url(#a)"/>""")]
    [DataRow("""<clipPath id="a" clip-path="url(#a)"><rect width="9" height="9" clip-path="url(#a)"/></clipPath><rect width="9" height="9" clip-path="url(#a)"/>""")]
    [DataRow("""<marker id="a"><path d="M0 0L9 9" marker-end="url(#a)"/></marker><path d="M0 0L9 9" marker-end="url(#a)"/>""")]
    [DataRow("""<filter id="a"><feImage href="#b"/></filter><rect id="b" width="9" height="9" filter="url(#a)"/>""")]
    public void Circles_AreLeftOut(string content)
    {
        var file = SvgFile.Create(content + """<rect x="50" y="50" width="50" height="50" fill="red"/>""");
        Assert.AreEqual("ff0000", SvgFile.Draw(SvgPicture.Parse(file, SvgFile.Options)).GetHex(75, 75));
    }

    /// <summary>Everything that can be in itself, so deep that the stack of a thread would not be enough.</summary>
    [TestMethod]
    [DataRow("elements")]
    [DataRow("uses")]
    [DataRow("spans")]
    [DataRow("groups in a text")]
    [DataRow("masks")]
    [DataRow("clips")]
    [DataRow("patterns")]
    [DataRow("markers")]
    [DataRow("filters")]
    [DataRow("images")]
    public void DeepFiles_DoNotOverflowTheStack(string kind)
    {
        const int depth = 10_000;
        var content = kind switch
        {
            "elements" => Repeat(depth, _ => "<g>") + Repeat(depth, _ => "</g>"),
            "uses" => """<rect id="e0" width="9" height="9"/>""" + Repeat(depth, i => $"""<g id="e{i + 1}"><use href="#e{i}"/></g>""") + $"""<use href="#e{depth}"/>""",
            "spans" => "<text>" + Repeat(depth, _ => "<tspan>a") + Repeat(depth, _ => "</tspan>") + "</text>",
            "groups in a text" => "<text>" + Repeat(depth, _ => "<tspan opacity='0.9'>a") + Repeat(depth, _ => "</tspan>") + "</text>",
            "masks" => Repeat(depth, i => $"""<mask id="e{i + 1}"><rect width="9" height="9" mask="url(#e{i})"/></mask>""") + $"""<rect width="9" height="9" mask="url(#e{depth})"/>""",
            "clips" => Repeat(depth, i => $"""<clipPath id="e{i + 1}" clip-path="url(#e{i})"><rect width="9" height="9"/></clipPath>""") + $"""<rect width="9" height="9" clip-path="url(#e{depth})"/>""",
            "patterns" => Repeat(depth, i => $"""<pattern id="e{i + 1}" width="1" height="1"><rect width="9" height="9" fill="url(#e{i})"/></pattern>""") + $"""<rect width="9" height="9" fill="url(#e{depth})"/>""",
            "markers" => Repeat(depth, i => $"""<marker id="e{i + 1}"><path d="M0 0L9 9" marker-end="url(#e{i})"/></marker>""") + $"""<path d="M0 0L9 9" marker-end="url(#e{depth})"/>""",
            "filters" => Repeat(depth, i => $"""<filter id="e{i + 1}"><feImage href="#g{i}"/></filter><rect id="g{i + 1}" width="9" height="9" filter="url(#e{i + 1})"/>"""),
            _ => Enumerable.Range(0, 12).Aggregate("""<rect width="9" height="9"/>""", (inner, _) => $"""<image width="9" height="9" href="data:image/svg+xml;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(SvgFile.Create(inner)))}"/>"""),
        };

        foreach (var stack in (ReadOnlySpan<int>)[128 << 10, 256 << 10, 8 << 20])
        {
            string? message = null;
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    if (SvgPicture.TryParse(SvgFile.Create(content), SvgFile.Options, out var svg, out message))
                    {
                        SvgFile.Draw(svg);
                        message = "read";
                    }
                }
                catch (Exception ex)
                {
                    failure = ex; // On another thread, it would end the process
                }
            }, stack);
            thread.Start();
            thread.Join();
            Console.WriteLine($"{stack:N0}: {message}");
            Assert.IsNull(failure, $"{failure}");
            Assert.IsNotNull(message);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Load_AndParse_HaveLimitsWithoutOptions(bool isLoaded)
    {
        var file = SvgFile.Create(GetFiles().First().GetContent());
        Func<SvgPicture> read = isLoaded ? () => SvgPicture.Load(new MemoryStream(Encoding.UTF8.GetBytes(file))) : () => SvgPicture.Parse(file);
        Assert.Contains("MaxElements", Assert.ThrowsExactly<InvalidDataException>(read).Message);
        Assert.AreEqual(250_000, SvgOptions.Default.MaxElements);
    }

    // An element of the text that is drawn a hundred times counts a hundred times.
    [TestMethod]
    public void MaxElements_CountsWhatIsDrawn()
    {
        var file = SvgFile.Create($"""<g id="a">{Repeat(10, _ => """<rect width="1" height="1"/>""")}</g>{Repeat(100, _ => """<use href="#a"/>""")}""");
        SvgPicture.Parse(file, new SvgOptions { Fonts = SvgFile.Fonts, MaxElements = 20_000 });
        Assert.ThrowsExactly<InvalidDataException>(() => SvgPicture.Parse(file, new SvgOptions { Fonts = SvgFile.Fonts, MaxElements = 1_000 }));
    }

    [TestMethod]
    public void MaxLength_StopsAStreamThatDoesNotEnd()
    {
        var options = new SvgOptions { MaxLength = 1 << 20 };
        var stream = new EndlessStream();
        Assert.Contains("MaxLength", Assert.ThrowsExactly<InvalidDataException>(() => SvgPicture.Load(stream, options)).Message);
        Assert.IsLessThan(2 << 20, stream.ReadBytes);
        Assert.Contains("MaxLength", Assert.ThrowsExactly<InvalidDataException>(() => SvgPicture.Parse(new byte[(1 << 20) + 1], options)).Message);
        Assert.Contains("MaxLength", Assert.ThrowsExactly<InvalidDataException>(() => SvgPicture.Parse(new char[(1 << 20) + 1], options)).Message);
    }

    // Each entity is ten of the one before it. Older files of Illustrator have entities for the addresses of their namespaces, so the reader knows them.
    [TestMethod]
    public void Entities_CannotGrow()
    {
        var entities = Repeat(12, i => $"""<!ENTITY e{i + 1} "{Repeat(10, _ => $"&e{i};")}">""");
        string Create(int level) => $"""<!DOCTYPE svg [<!ENTITY e0 "abcdefghij">{entities}]><svg xmlns="http://www.w3.org/2000/svg"><text>&e{level};</text></svg>""";
        SvgPicture.Parse(Create(2), SvgFile.Options);
        Assert.Contains("entities", Assert.ThrowsExactly<InvalidDataException>(() => SvgPicture.Parse(Create(12), SvgFile.Options)).Message);
        Assert.ThrowsExactly<InvalidDataException>(() => SvgPicture.Parse("""<!DOCTYPE svg [<!ENTITY a "&b;"><!ENTITY b "&a;">]><svg xmlns="http://www.w3.org/2000/svg" id="&a;"/>""", SvgFile.Options));
    }

    // The header says 60,000 x 60,000 pixels, and there are far fewer.
    [TestMethod]
    public void MaxImageBytes_StopsALargeImage()
    {
        var png = CreatePng(0);
        var header = png.AsSpan(12, 17); // `IHDR`, the size, and how the pixels are stored
        BinaryPrimitives.WriteInt32BigEndian(header[4..], 60_000);
        BinaryPrimitives.WriteInt32BigEndian(header[8..], 60_000);
        var crc = uint.MaxValue;
        foreach (var value in header)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc >> 1) ^ ((crc & 1) * 0xEDB88320);
            }
        }
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(29), ~crc);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var omissions = SvgFile.GetOmissions($"""<image width="9" height="9" href="data:image/png;base64,{Convert.ToBase64String(png)}"/>""");
        Assert.IsLessThan(1 << 20, GC.GetAllocatedBytesForCurrentThread() - allocated);
        CollectionAssert.AreEqual(new[] { "an image that is too large" }, omissions);
    }

    // All images of a file share the limit, and an image that is used again counts once.
    [TestMethod]
    public void MaxImageBytes_CountsAllImages()
    {
        string CreateImage(int color) => $"data:image/png;base64,{Convert.ToBase64String(CreatePng(color))}";
        var options = new SvgOptions { Fonts = SvgFile.Fonts, MaxImageBytes = 100 * 100 * 4 * 5 / 2 };
        var one = SvgFile.Create($"""<image id="a" width="9" height="9" href="{CreateImage(1)}"/>{Repeat(20, _ => """<use href="#a"/>""")}""");
        Assert.IsTrue(SvgPicture.Parse(one, options).Omissions.IsEmpty);
        var several = SvgFile.Create(Repeat(3, i => $"""<image width="9" height="9" href="{CreateImage(i)}"/>"""));
        Assert.AreEqual("an image that is too large", SvgPicture.Parse(several, options).Omissions[0].Feature);
    }

    private static byte[] CreatePng(int color)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 100, 100), new ColorRgba8((byte)color, 0, 0, 255));
        var stream = new MemoryStream();
        recorder.ToBitmap(new(100, 100)).Save(stream, new PngEncodeOptions());
        return stream.ToArray();
    }

    [TestMethod]
    [DataRow("""<rect width="1e308" height="1e308" stroke="red" stroke-width="1e308" transform="scale(1e308)"/>""")]
    [DataRow("""<path d="M1e308 1e308L-1e308 -1e308A1e308 1e308 0 0 1 1 1" stroke="red" stroke-dasharray="1e-300" pathLength="1e-300"/>""")]
    [DataRow("""<text font-size="1e300" letter-spacing="1e308" x="1e308" dx="1e308 1e308 1e308">abc</text>""")]
    [DataRow("""<text font-size="1e-300" rotate="1e308">abc</text>""")]
    [DataRow("""<pattern id="a" width="1e-300" height="1e300" patternTransform="scale(1e200)"><rect width="1e300" height="1e300"/></pattern><rect width="99" height="99" fill="url(#a)"/>""")]
    [DataRow("""<radialGradient id="a" r="1e308" fx="-1e308" gradientTransform="scale(1e-308)"><stop/><stop offset="1"/></radialGradient><rect width="99" height="99" fill="url(#a)"/>""")]
    [DataRow("""<filter id="a" x="-1e308" width="1e308"><feGaussianBlur stdDeviation="1e308"/><feMorphology radius="1e308"/><feConvolveMatrix order="1000000000" kernelMatrix="1"/><feTurbulence baseFrequency="1e308" numOctaves="1e9"/></filter><rect width="99" height="99" filter="url(#a)"/>""")]
    [DataRow("""<svg viewBox="0 0 1e-308 1e-308" width="1e308"><circle r="1"/></svg>""")]
    [DataRow("""<marker id="a" markerWidth="1e308" markerHeight="1e308" refX="1e308"><circle r="1"/></marker><path d="M0 0L9 9" stroke-width="1e308" marker-end="url(#a)"/>""")]
    [DataRow("""<g font-size="1.7e308"><text font-size="larger">a</text><text font-size="2em">a</text></g>""")]
    [DataRow("""<pattern id="p" x="-1" y="0" width="2" height="1" patternTransform="scale(1e-100)"><rect width="1" height="1"/></pattern><rect width="1e308" height="10" fill="url(#p)"/>""")]
    [DataRow("""<pattern id="p" width="10" height="10" patternUnits="userSpaceOnUse" patternTransform="matrix(5e153,-5e153,5e153,5e153,0,0)"><rect width="1" height="1"/></pattern><g transform="matrix(1e160,0,1e160,1e160,0,0)"><rect width="1e160" height="1e160" fill="url(#p)"/></g>""")]
    [DataRow("""<rect width="NaN" height="Infinity" x="nan" transform="scale(NaN)"/>""")]
    public void HugeNumbers_DoNoHarm(string content)
    {
        var file = SvgFile.Create(content + """<rect x="50" y="50" width="50" height="50" fill="red"/>""");
        var pixels = SvgFile.Draw(SvgPicture.Parse(file, SvgFile.Options));
        Assert.AreEqual("ff0000", pixels.GetHex(75, 75), "What comes later is still drawn");
    }

    // Each link adds steps of its own to those of its filter
    [TestMethod]
    [DataRow(60)]
    [DataRow(129)]
    [DataRow(1000)]
    public void Filter_WithManyLinks_IsDrawnOrLeftOut(int count)
    {
        var links = string.Concat(Enumerable.Repeat("url(#f) ", count));
        var svg = SvgFile.Read($"""<filter id="f"><feOffset in="SourceAlpha"/></filter><rect width="100" height="100" filter="{links}"/>""");
        Assert.AreEqual("000000", SvgFile.Draw(svg).GetHex(50, 50));
        Assert.AreEqual(count > 60 ? "a filter with too many steps" : "", string.Join(", ", svg.Omissions.ToArray().Select(static omission => omission.Feature)));
    }

    [TestMethod]
    [DataRow(100, "")]
    [DataRow(260, "")]
    [DataRow(600, "a filter with too many steps")]
    public void Merge_WithManyInputs_IsDrawnOrLeftOut(int count, string expected)
    {
        var svg = SvgFile.Read($"""<filter id="f"><feMerge>{Repeat(count, _ => """<feMergeNode in="BackgroundImage"/>""")}<feMergeNode in="SourceGraphic"/></feMerge></filter><rect width="100" height="100" filter="url(#f)"/>""");
        Assert.AreEqual("000000", SvgFile.Draw(svg).GetHex(50, 50));
        Assert.AreEqual(expected == "" ? "the input 'BackgroundImage' of a filter" : expected, string.Join(", ", svg.Omissions.ToArray().Select(static omission => omission.Feature)));
    }

    // One with elements is left out each time, and that must not take as long as to read it
    [TestMethod]
    [Timeout(5 * 60 * 1000)]
    public void Entity_WithElements_IsReadOnce()
    {
        var file = $"""<!DOCTYPE svg [<!ENTITY a "{new string('x', 5_000_000)}<">]><svg xmlns="http://www.w3.org/2000/svg"><text>{Repeat(200_000, _ => "&a;")}</text></svg>""";
        var start = Stopwatch.GetTimestamp();
        Assert.AreEqual("an entity with elements", SvgPicture.Parse(file, SvgFile.Options).Omissions[0].Feature);
        Assert.IsLessThan(s_limit, Stopwatch.GetElapsedTime(start));
    }

    [TestMethod]
    [DataRow("1e308 0 1e308 100")]
    [DataRow("0 1e308 100 1e308")]
    [DataRow("-1e308 0 1.7e308 1e999")]
    public void Size_IsAlwaysFinite(string viewBox)
        => Assert.AreEqual(new SizeF64(300, 150), SvgPicture.Parse($"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="{viewBox}"/>""").Size);

    private sealed class EndlessStream : Stream
    {
        public long ReadBytes { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            buffer.AsSpan(offset, count).Fill((byte)' ');
            ReadBytes += count;
            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
