namespace XenoAtom.Drawing.Svg.Tests;

/// <summary>What browsers do and the suite of resvg does not ask for. Edge and WebKit agree on each of these files.</summary>
[TestClass]
public sealed class SvgBrowserTests
{
    [TestMethod]
    [DataRow("style='fill:red;fill:bogus'", "ff0000")]
    [DataRow("style='fill:red;fill:rgb(1 2)'", "ff0000")]
    [DataRow("fill='red' style='fill:bogus'", "ff0000")]
    [DataRow("style='fill:red!important;fill:bogus!important;fill:blue'", "ff0000")]
    [DataRow("style='FILL:red'", "ff0000")]
    [DataRow("style='fill:red ! important;fill:blue'", "ff0000")]
    [DataRow("style='fill:red;fill:initial'", "000000")]
    [DataRow("style='fill:red;fill:inherit'", "0000ff")]
    [DataRow("style='fill:red;fill:unset'", "0000ff")]
    [DataRow("fill='red' style='display:inline;display:bogus;display:none;display:bogus'", "-")]
    [DataRow("fill='hsl(120deg 100% 50%)'", "00ff00")]
    [DataRow("fill='hsl(0.5turn 100 50)'", "00ffff")]
    [DataRow("fill='rgb(100% 0 0)'", "ff0000")]
    [DataRow("fill='rgb(none 255 0 / 100%)'", "00ff00")]
    [DataRow("fill='rgb(100%, 0, 0)'", "0000ff")] // With commas, all are of one kind. So it is not valid, and the color is inherited
    [DataRow("fill='RED'", "ff0000")]
    [DataRow("fill='red' style='display:NONE'", "-")]
    [DataRow("fill='red' display='None'", "-")]
    [DataRow("style='fill:red;fill:INHERIT'", "0000ff")]
    [DataRow("fill='hsl(1e39, 50%, 0%)'", "000000")]
    [DataRow("fill='rgb(255 0 0 / 1)'", "ff0000")]
    [DataRow("fill='rgb(255 / 0 / 0)'", "0000ff")]
    [DataRow("fill='rgb(255, 0, 0 / 1)'", "0000ff")]
    [DataRow("fill='rgb(255 0 0 1)'", "0000ff")]
    [DataRow("style='font-family:\"a;b\";fill:red'", "ff0000")]
    [DataRow("style='font-family:\"/*\";fill:red'", "ff0000")]
    [DataRow("style='marker:url(a;b);fill:red'", "ff0000")]
    [DataRow("style='font-family:\"a;fill:red'", "0000ff")] // A text without an end goes on to the end of the line
    [DataRow("style='font-family:\"a&#10;b;fill:red'", "ff0000")]
    public void Values_AreReadAsInABrowser(string attributes, string color)
        => Assert.AreEqual(color, SvgFile.Draw($"<g fill='#00f'><rect width='100' height='100' {attributes}/></g>").GetHex(50, 50));

    [TestMethod]
    [DataRow("opacity(200%)")]
    [DataRow("grayscale(300%) invert(2) invert(200%) sepia(0)")]
    public void FilterFunction_IsAtMostOne(string filter)
        => Assert.AreEqual(128.0, SvgFile.Draw($"<rect width='100' height='100' fill='gray' fill-opacity='0.5' filter='{filter}'/>")[50, 50].A, 1.0);

    [TestMethod]
    [DataRow("rect { font-family: \"a}b\"; fill: red }", "ff0000")]
    [DataRow("rect[class='/*'] { fill: red }", "ff0000")]
    [DataRow("/* ' */ rect { fill: red } /* ' */", "ff0000")]
    [DataRow("@media x { a { b: '}' } } rect { fill: red }", "ff0000")]
    [DataRow("rect[class = \"/*\"] { fill: red }", "ff0000")]
    [DataRow("rect[ class ] { fill: red }", "ff0000")]
    [DataRow("rect[class='/*' i] { fill: red }", "000000")]
    [DataRow("rect[id=\"a,b]\"], g { fill: red }", "ff0000")]
    [DataRow("#b, .\U0001F600 { fill: red }", "ff0000")]
    [DataRow("> rect { fill: red }", "000000")]
    [DataRow("rect > { fill: red }", "000000")]
    [DataRow("svg > rect { fill: red }", "ff0000")]
    public void Selectors_AreReadAsInABrowser(string sheet, string color)
    {
        var classes = sheet.Contains("\U0001F600") ? "\U0001F600" : "/*";
        Assert.AreEqual(color, SvgFile.Draw($"<style>{sheet.Replace("<", "&lt;")}</style><rect id='a,b]' class='{classes}' width='100' height='100'/>").GetHex(50, 50));
    }

    [TestMethod]
    [DataRow("fill='URL(#a)'")]
    [DataRow("fill='url( \"#a\" )'")]
    [DataRow("fill='url(&apos;#b)c&apos;) blue'")]
    [DataRow("filter='URL(#f)'")]
    [DataRow("filter='Invert(0) OPACITY(1)' fill='red'")]
    public void Links_AreReadAsInABrowser(string attribute)
    {
        var svg = SvgFile.Read($"<linearGradient id='a'><stop stop-color='red'/></linearGradient><linearGradient id='b)c'><stop stop-color='red'/></linearGradient><filter id='f'><feFlood flood-color='red'/></filter><rect width='100' height='100' {attribute}/>");
        Assert.AreEqual("ff0000", SvgFile.Draw(svg).GetHex(50, 50));
        Assert.IsTrue(svg.Omissions.IsEmpty);
    }

    // What cannot be drawn leaves the color after the link. A gradient without stops is none of these: it paints nothing
    [TestMethod]
    [DataRow("<pattern id='p' width='0' height='9'><rect width='9' height='9'/></pattern>", "00ff00", "-")]
    [DataRow("<pattern id='p' width='-9' height='9' patternUnits='userSpaceOnUse'><rect width='9' height='9'/></pattern>", "00ff00", "-")]
    [DataRow("<pattern id='p' width='9' height='9'/>", "00ff00", "-")]
    [DataRow("<pattern id='p' width='9' height='9' viewBox='0 0 0 9'><rect width='9' height='9'/></pattern>", "00ff00", "-")]
    [DataRow("<pattern id='p' width='9' height='9' patternTransform='scale(0)'><rect width='9' height='9'/></pattern>", "00ff00", "-")]
    [DataRow("<linearGradient id='p' gradientTransform='scale(0)'><stop/><stop offset='1'/></linearGradient>", "00ff00", "-")]
    [DataRow("<radialGradient id='p' gradientTransform='matrix(1 1 1 1 0 0)'><stop/></radialGradient>", "00ff00", "-")]
    [DataRow("<linearGradient id='p'/>", "-", "-")]
    public void Paint_ThatCannotBeDrawn_IsTheColorAfterTheLink(string paint, string color, string without)
    {
        foreach (var shape in new[] { "stroke='none' fill", "stroke-width='200' fill='none' stroke" })
        {
            Assert.AreEqual(color, SvgFile.Draw($"{paint}<rect width='100' height='100' {shape}='url(#p) lime'/>").GetHex(50, 50));
            Assert.AreEqual(without, SvgFile.Draw($"{paint}<rect width='100' height='100' {shape}='url(#p)'/>").GetHex(50, 50));
        }
    }

    [TestMethod]
    public void Pattern_ThatDrawsItself_HasTheColorAfterTheLink()
        => Assert.AreEqual("00ff00", SvgFile.Draw("<pattern id='p' width='1' height='1'><rect width='100' height='100' fill='url(#p) lime'/></pattern><rect width='100' height='100' fill='url(#p) red'/>").GetHex(50, 50));

    // One that is wrong hides the matrix of the other element, but one without anything in it is as none
    [TestMethod]
    [DataRow("", "ff0000")]
    [DataRow(" \n", "ff0000")]
    [DataRow("none", "00ff00")]
    [DataRow("bogus", "00ff00")]
    public void EmptyTransform_IsTheOneOfTheLink(string transform, string color)
    {
        Assert.AreEqual(color, SvgFile.Draw($"""
            <linearGradient id="a" gradientTransform="translate(-1 0)"><stop stop-color="lime"/><stop offset="0.9" stop-color="lime"/><stop offset="0.9" stop-color="red"/></linearGradient>
            <linearGradient id="b" href="#a" gradientTransform="{transform}"/><rect width="100" height="100" fill="url(#b)"/>
            """).GetHex(50, 50));
        Assert.AreEqual(color, SvgFile.Draw($"""
            <pattern id="a" width="1" height="1" patternTransform="translate(50 0)"><rect width="50" height="100" fill="red"/><rect x="50" width="50" height="100" fill="lime"/></pattern>
            <pattern id="b" href="#a" patternTransform="{transform}"/><rect width="100" height="100" fill="url(#b)"/>
            """).GetHex(75, 50));
    }

    [TestMethod]
    public void Link_CanHaveSpacesAround()
        => Assert.AreEqual("ff0000", SvgFile.Draw("<defs><rect id='a' width='100' height='100' fill='red'/></defs><use href=' #a\n'/>").GetHex(50, 50));

    [TestMethod]
    [DataRow("20px / 30px")]
    [DataRow("20px/30px")]
    [DataRow("20px")]
    public void Font_WithoutAFamily_IsNotValid(string font)
    {
        var svg = SvgFile.Read($"<text y='50' font-size='30' font-family='Noto Sans' style='font:{font}'>AA</text>");
        CollectionAssert.AreEqual(SvgFile.Draw("<text y='50' font-size='30' font-family='Noto Sans'>AA</text>").Values, SvgFile.Draw(svg).Values);
        Assert.IsTrue(svg.Omissions.IsEmpty);
    }

    [TestMethod]
    [DataRow("media='print'", "000000")]
    [DataRow("media='print, screen'", "ff0000")]
    [DataRow("media=' ALL '", "ff0000")]
    [DataRow("media=''", "ff0000")]
    public void StyleSheet_IsForTheScreen(string attributes, string color)
        => Assert.AreEqual(color, SvgFile.Draw($"<style {attributes}>rect {{ fill:red }}</style><rect width='100' height='100'/>").GetHex(50, 50));

    [TestMethod]
    public void StyleSheet_WithAQuestionForTheScreen_IsLeftOut()
        => Assert.AreEqual("a style sheet for '(min-width: 1px)'", string.Join(", ", SvgFile.GetOmissions("<style media='(min-width: 1px)'>rect { fill:red }</style>")));

    [TestMethod]
    public void Selector_WithManyClasses_IsWeakerThanAnId()
    {
        var classes = string.Concat(Enumerable.Repeat(".c", 101));
        var pixels = SvgFile.Draw($"<style>#a{{fill:red}}{classes}{{fill:blue}}</style><rect class='c' id='a' width='100' height='100'/>");
        Assert.AreEqual("ff0000", pixels.GetHex(50, 50));
    }

    // The place of a `use` moves all that belongs to it, and not only what it shows
    [TestMethod]
    [DataRow("<clipPath id='c'><rect width='25' height='100'/></clipPath>", "clip-path='url(#c)'")]
    [DataRow("<mask id='c' maskUnits='userSpaceOnUse' x='0' y='0' width='25' height='100'><rect width='25' height='100' fill='#fff'/></mask>", "mask='url(#c)'")]
    [DataRow("<filter id='c' filterUnits='userSpaceOnUse' x='0' y='0' width='25' height='100'><feOffset/></filter>", "filter='url(#c)'")]
    public void Use_MovesItsEffects(string definition, string attribute)
    {
        var pixels = SvgFile.Draw($"<defs><rect id='a' width='25' height='100'/>{definition}</defs><use href='#a' x='50' {attribute}/>");
        Assert.AreEqual("- 000000 000000 -", $"{pixels.GetHex(48, 50)} {pixels.GetHex(51, 50)} {pixels.GetHex(73, 50)} {pixels.GetHex(76, 50)}");
    }

    [TestMethod]
    [DataRow("width='80' viewBox='0 0 10 5'", 80.0, 40.0)]
    [DataRow("height='80' viewBox='0 0 10 5'", 160.0, 80.0)]
    [DataRow("height='-1' width='50%' viewBox='0 0 10 5'", 5.0, 2.5)]
    [DataRow("width='80'", 80.0, 150.0)]
    public void Size_KeepsTheProportionsOfTheViewBox(string attributes, double width, double height)
        => Assert.AreEqual(new SizeF64(width, height), SvgPicture.Parse($"<svg xmlns='http://www.w3.org/2000/svg' {attributes}/>").Size);

    [TestMethod]
    public void Marker_HasPercentagesOfItsViewport()
    {
        var pixels = SvgFile.Draw("""
            <svg width="50" height="50" viewBox="0 0 10 10">
              <marker id="m" markerUnits="userSpaceOnUse" markerWidth="20%" markerHeight="20%"><rect width="20" height="20"/></marker>
              <path d="M5 5H9" marker-start="url(#m)"/>
            </svg>
            """);
        Assert.AreEqual("000000 -", $"{pixels.GetHex(33, 33)} {pixels.GetHex(37, 37)}");
    }

    // An anchor moves its part, and not the place where the next one starts
    [TestMethod]
    [DataRow("end", "", 50.0, 1.0)]
    [DataRow("middle", "", 50.0, 1.0)]
    [DataRow("start", "direction='rtl'", 50.0, -1.0)]
    public void Text_GoesOnWhereItWouldWithoutAnAnchor(string anchor, string attributes, double x, double direction)
    {
        var font = $"font-family='Noto Sans' font-size='30' text-anchor='{anchor}' {attributes}";
        var width = new Text.Font(Text.FontFace.Load(Testing.TestFonts.GetPath(Testing.TestFonts.NotoSans)), 30);
        using var builder = new Text.TextLayoutBuilder(SvgFile.Fonts);
        var next = x + direction * builder.Append("H", new Text.TextStyle(width)).Build().Width;
        var together = SvgFile.Draw($"<text x='{x}' y='35 85' {font}>HH</text>");
        var apart = SvgFile.Draw(FormattableString.Invariant($"<text x='{x}' y='35' {font}>H</text><text x='{next}' y='85' {font}>H</text>"));
        Assert.AreEqual(0, together.Values.Zip(apart.Values).Count(pair => Math.Abs(pair.First.A - pair.Second.A) > 2));
    }

    [TestMethod]
    public void Font_CanBeInitial()
    {
        var actual = SvgFile.Draw("<g font-size='30' font-weight='700'><text y='50' style='font:initial'>AA</text></g>");
        var expected = SvgFile.Draw("<text y='50'>AA</text>");
        CollectionAssert.AreEqual(expected.Values, actual.Values);
    }

    [TestMethod]
    public void ContextStroke_IsWithoutTheOpacityOfTheLine()
    {
        var pixels = SvgFile.Draw("""
            <marker id="m" markerWidth="20" markerHeight="20"><rect fill="context-stroke" width="20" height="20"/></marker>
            <path d="M50 50H90" stroke="red" stroke-opacity="0" marker-start="url(#m)"/>
            """);
        Assert.AreEqual("ff0000", pixels.GetHex(60, 60));
    }

    private const string TextStyle = "font-family='Noto Sans' font-size='40'";

    private const string TextDefinitions = """
        <clipPath id="c"><rect width="50" height="100"/></clipPath>
        <clipPath id="b" clipPathUnits="objectBoundingBox"><rect width="0.5" height="1"/></clipPath>
        <mask id="m" maskUnits="userSpaceOnUse" x="0" y="0" width="100" height="100"><rect width="50" height="100" fill="#fff"/></mask>
        <filter id="f" filterUnits="userSpaceOnUse" x="0" y="0" width="100" height="100"><feOffset dy="30"/></filter>
        <filter id="g" x="0" y="0" width="1" height="1"><feFlood flood-color="red"/></filter>
        """;

    // The letters HHH stand at 5, 35 and 65, so an effect of one of them does not touch the others
    [TestMethod]
    [DataRow("opacity='0'", "<text x='5 65' y='40'>HH</text>")]
    [DataRow("opacity='0.5'", "<text x='5 65' y='40'>HH</text><text x='35' y='40' opacity='0.5'>H</text>")]
    [DataRow("clip-path='url(#c)'", "<text x='5 65' y='40'>HH</text><text x='35' y='40' clip-path='url(#c)'>H</text>")]
    [DataRow("clip-path='url(#b)'", "<text x='5 65' y='40'>HH</text><text x='35' y='40' clip-path='url(#half)'>H</text>")]
    [DataRow("mask='url(#m)'", "<text x='5 65' y='40'>HH</text><text x='35' y='40' mask='url(#m)'>H</text>")]
    [DataRow("filter='url(#f)'", "<text x='5 65' y='40'>HH</text><text x='35' y='70'>H</text>")]
    [DataRow("transform='translate(0 30)'", "<text x='5 35 65' y='40'>HHH</text>")]
    [DataRow("transform='translate(0 30)' opacity='0'", "<text x='5 65' y='40'>HH</text>")]
    public void PartOfAText_HasEffects(string attribute, string expected)
    {
        var width = new Text.Font(Text.FontFace.Load(Testing.TestFonts.GetPath(Testing.TestFonts.NotoSans)), 40);
        using var builder = new Text.TextLayoutBuilder(SvgFile.Fonts);
        var middle = (5 + 65 + builder.Append("H", new Text.TextStyle(width)).Build().Width) / 2; // Of the whole text, and not of its part
        var definitions = TextDefinitions + FormattableString.Invariant($"<clipPath id='half'><rect width='{middle}' height='100'/></clipPath>");
        var actual = SvgFile.Read($"{definitions}<text x='5' y='40' {TextStyle}>H<tspan x='35' {attribute}>H</tspan><tspan x='65'>H</tspan></text>");
        AssertEqual(SvgFile.Draw($"{definitions}<g {TextStyle}>{expected}</g>"), SvgFile.Draw(actual));
        Assert.IsTrue(actual.Omissions.IsEmpty);
    }

    // The bounds are those of the whole text, and what comes later in the file is above
    [TestMethod]
    public void PartOfAText_IsDrawnAtItsPlaceInTheFile()
    {
        var pixels = SvgFile.Draw($"{TextDefinitions}<text x='5' y='40' {TextStyle}>H<tspan x='35' filter='url(#g)'>H</tspan><tspan x='65'>H</tspan></text>");
        Assert.AreEqual("ff0000 ff0000 000000", $"{pixels.GetHex(11, 25)} {pixels.GetHex(41, 25)} {pixels.GetHex(71, 25)}");
    }

    // Letters and lines that are over each other are one group, also if they stand at several places
    [TestMethod]
    [DataRow("<tspan opacity='0.5' x='5 10' stroke='#000' stroke-width='4'>HH</tspan>")]
    [DataRow("<tspan opacity='0.5' x='5 10'>H<tspan stroke='#000'>H</tspan></tspan>")]
    [DataRow("<tspan opacity='0.5' text-decoration='line-through' stroke='#000'>HHH</tspan>")]
    [DataRow("<a opacity='0.5' stroke='#000'>H<tspan x='10'>H</tspan></a>")]
    public void PartOfAText_IsOneGroup(string content)
    {
        var values = SvgFile.Draw($"<text x='5' y='40' {TextStyle}>{content}</text>").Values;
        Assert.AreEqual(128.0, values.Max(static value => value.A), 1.0);
    }

    [TestMethod]
    public void PartsOfAText_CanBeInEachOther()
    {
        var actual = SvgFile.Draw($"<text x='5' y='40' {TextStyle}><tspan opacity='0.5'>H<tspan x='35' opacity='0.5'>H</tspan><tspan x='65'>H</tspan></tspan></text>");
        var expected = SvgFile.Draw($"<g {TextStyle}><text x='5 65' y='40' opacity='0.5'>HH</text><text x='35' y='40' opacity='0.25'>H</text></g>");
        AssertEqual(expected, actual);
    }

    // The line of an element belongs to the letters over it
    [TestMethod]
    public void PartOfAText_HasItsPieceOfTheLineAroundIt()
    {
        var actual = SvgFile.Draw($"<text x='5' y='40' {TextStyle} text-decoration='underline'>H<tspan x='35' opacity='0'>H</tspan><tspan x='65'>H</tspan></text>");
        AssertEqual(SvgFile.Draw($"<text x='5 65' y='40' {TextStyle} text-decoration='underline'>HH</text>"), actual);
    }

    [TestMethod]
    public void PartOfAText_CanMixWithWhatIsBelow()
    {
        var pixels = SvgFile.Draw($"<rect width='100' height='100' fill='red'/><text x='5' y='40' {TextStyle}><tspan fill='#fff' style='mix-blend-mode:difference'>H</tspan></text>");
        Assert.AreEqual("00ffff", pixels.GetHex(11, 25));
    }

    // The opacity and the filter of what is in a clip do not count, as the standard says. Edge draws a clip with a part of a text as a mask, with its opacity
    [TestMethod]
    [DataRow("opacity='0.2' filter='url(#g)'", "<text x='5 35' y='40'>HH</text>")]
    [DataRow("clip-path='url(#c)'", "<text x='5' y='40'>H</text><text x='35' y='40' clip-path='url(#c)'>H</text>")]
    public void PartOfAText_InAClip(string attribute, string expected)
    {
        string Draw(string content) => $"{TextDefinitions}<clipPath id='t' {TextStyle}>{content}</clipPath><rect width='100' height='100' clip-path='url(#t)'/>";
        AssertEqual(SvgFile.Draw(Draw(expected)), SvgFile.Draw(Draw($"<text x='5' y='40'>H<tspan x='35' {attribute}>H</tspan></text>")));
    }

    // A property with its usual value makes no group, which would cut the line and be above all that is before it
    [TestMethod]
    [DataRow("mix-blend-mode:normal")]
    [DataRow("mix-blend-mode:initial")]
    [DataRow("mix-blend-mode:unset")]
    [DataRow("mix-blend-mode:bogus")]
    [DataRow("isolation:auto")]
    [DataRow("opacity:1;clip-path:none;mask:none;filter:none")]
    public void PartOfAText_WithoutAnEffect(string properties)
    {
        string Draw(string attribute) => $"""
            <text x='5' y='40' {TextStyle} text-decoration='underline'>H<tspan {attribute}>H</tspan></text>
            <text x='5' y='90' {TextStyle}><tspan text-decoration='line-through' fill='red'>H</tspan><tspan dx='-30' fill='blue' {attribute}>H</tspan></text>
            """;
        CollectionAssert.AreEqual(SvgFile.Draw(Draw("")).Values, SvgFile.Draw(Draw($"style='{properties}'")).Values);
    }

    // Letters that overlap keep their order from left to right, and a group in a group stays whole
    [TestMethod]
    [DataRow("H<tspan dx='-20' fill='red' {0}>H</tspan><tspan dx='-20'>H</tspan>")]
    [DataRow("\u05D0<tspan dx='15' fill='red' {0}>\u05D1</tspan><tspan dx='15'>\u05D2</tspan>")]
    [DataRow("<tspan fill='red' {0}>\u05D0<tspan dx='15' fill='blue' {0}>\u05D1</tspan></tspan><tspan dx='15'>\u05D2</tspan>")]
    [DataRow("A<tspan dx='-9' fill='red' {0}>\u05D0</tspan><tspan dx='9'>\u05D1</tspan>")]
    public void PartOfAText_KeepsTheOrderOfItsLetters(string content)
    {
        string Draw(string attribute) => $"<text x='20' y='50' font-family='Noto Sans, Noto Sans Hebrew' font-size='40'>{content.Replace("{0}", attribute)}</text>";
        AssertEqual(SvgFile.Draw(Draw("")), SvgFile.Draw(Draw("style='isolation:isolate'")));
    }

    // A space has no outline, but a filter can fill the text around it
    [TestMethod]
    [DataRow("H<tspan filter='url(#g)'> </tspan>H")]
    [DataRow("H<tspan filter='url(#g)'> </tspan>")]
    [DataRow("<tspan filter='url(#g)'> </tspan>")]
    public void PartOfAText_CanBeASpace(string content)
        => Assert.AreEqual("ff0000", SvgFile.Draw($"{TextDefinitions}<text x='5' y='40' {TextStyle} xml:space='preserve'>{content}</text>").GetHex(8, 25));

    // Also not the flood of a filter, or a line of the text around it
    [TestMethod]
    [DataRow("")]
    [DataRow("opacity='0.6'")]
    [DataRow("filter='url(#g)'")]
    public void HiddenPartOfAText_DrawsNothing(string attribute)
    {
        var actual = SvgFile.Draw($"{TextDefinitions}<text x='5' y='40' {TextStyle} text-decoration='underline'>H<tspan x='35' visibility='hidden' {attribute}>H</tspan><tspan x='65'>H</tspan></text>");
        AssertEqual(SvgFile.Draw($"<text x='5 65' y='40' {TextStyle} text-decoration='underline'>HH</text>"), actual);
    }

    [TestMethod]
    public void HiddenPartOfAText_CanHaveAVisiblePart()
    {
        var actual = SvgFile.Draw($"<text x='5' y='40' {TextStyle}><tspan visibility='hidden' opacity='0.5'>H<tspan x='35' visibility='visible'>H</tspan></tspan></text>");
        AssertEqual(SvgFile.Draw($"<text x='35' y='40' {TextStyle} opacity='0.5'>H</text>"), actual);
    }

    private static void AssertEqual(SvgFile.Pixels expected, SvgFile.Pixels actual)
        => Assert.AreEqual(0, expected.Values.Zip(actual.Values).Count(static pair => Math.Abs(pair.First.A - pair.Second.A) > 2 || Math.Abs(pair.First.R - pair.Second.R) > 2
            || Math.Abs(pair.First.G - pair.Second.G) > 2 || Math.Abs(pair.First.B - pair.Second.B) > 2));

    // The rest of the file is still there
    [TestMethod]
    [DataRow("data:image/svg+xml,bad")]
    [DataRow("data:image/svg+xml,%3Csvg%3E")]
    [DataRow("data:image/svg+xml,%3Chtml/%3E")]
    public void DamagedImage_IsLeftOut(string link)
    {
        var svg = SvgPicture.Parse($"<svg xmlns='http://www.w3.org/2000/svg' width='100' height='100'><rect width='100' height='100' fill='red'/>\n<image href='{link}' width='10' height='10'/></svg>", SvgFile.Options);
        Assert.AreEqual("ff0000", SvgFile.Draw(svg).GetHex(5, 5));
        Assert.AreEqual("line 2: an image with damaged data", string.Join(", ", svg.Omissions.ToArray()));
    }

    [TestMethod]
    public void Omissions_OfAnImage_HaveTheLineOfTheImage()
    {
        var svg = SvgFile.Read("\n\n<image href='data:image/svg+xml,%3Csvg xmlns=\"http://www.w3.org/2000/svg\"%3E%3Cscript/%3E%3C/svg%3E' width='10' height='10'/>");
        Assert.AreEqual("line 3: the element 'script'", string.Join(", ", svg.Omissions.ToArray()));
    }

    [TestMethod]
    [DataRow("<svg>\r<script/></svg>", 2)]
    [DataRow("<svg>\r\n\r\n<script/></svg>", 3)]
    [DataRow("<svg>\n<defs><g id='a'><script/></g></defs>\n<script/><use href='#a'/></svg>", 2)]
    public void Omissions_HaveTheFirstLine(string text, int line) => Assert.AreEqual(line, SvgPicture.Parse(text).Omissions[0].Line);

    // Where a line turns back, both sides are half way. WebKit does not always take the one of the others
    [TestMethod]
    [DataRow("M0 0L50 50L0 0", 80, 20)]
    [DataRow("M100 100L50 50L100 100", 20, 80)]
    [DataRow("M0 50H50H0", 50, 20)]
    [DataRow("M100 50H50H100", 50, 80)]
    [DataRow("M50 0V50V0", 80, 50)]
    [DataRow("M50 100V50V100", 20, 50)]
    public void Marker_WhereTheLineTurnsBack_IsOnOneSide(string path, int x, int y)
    {
        var pixels = SvgFile.Draw($"<marker id='m' orient='auto' overflow='visible' markerUnits='userSpaceOnUse' markerWidth='9' markerHeight='9'><rect y='-5' width='60' height='10' fill='lime'/></marker><path d='{path}' marker-mid='url(#m)' fill='none'/>");
        Assert.AreEqual("00ff00 -", $"{pixels.GetHex(x, y)} {pixels.GetHex(100 - x, 100 - y)}");
    }

    [TestMethod]
    [DataRow("scale(10)", 10, 10)]
    [DataRow("scale(.1)", 10, 10)]
    [DataRow("scale(3 1)", 13, 4)] // By the square root of (3² + 1²) / 2
    public void Marker_OfALineThatDoesNotScale_DoesNotScale(string transform, int width, int height)
    {
        var pixels = SvgFile.Draw($"<marker id='m' overflow='visible' markerWidth='9' markerHeight='9'><rect width='10' height='10' fill='lime'/></marker><path d='M0 0H1' marker-start='url(#m)' vector-effect='non-scaling-stroke' stroke-width='1' transform='{transform}'/>");
        Assert.AreEqual("00ff00 - -", $"{pixels.GetHex(width - 1, height - 1)} {pixels.GetHex(width + 1, height - 1)} {pixels.GetHex(width - 1, height + 1)}");
    }

    [TestMethod]
    public void Marker_ThatIsNotShown_CanBeUsed()
        => Assert.AreEqual("00ff00", SvgFile.Draw("<marker id='m' display='none' markerWidth='99' markerHeight='99'><rect width='99' height='99' fill='lime'/></marker><path d='M0 0H1' marker-start='url(#m)'/>").GetHex(50, 50));

    [TestMethod]
    [DataRow("marker-end", "marker")]
    [DataRow("mask", "mask")]
    [DataRow("filter", "filter")]
    public void Link_ToAnotherFile_IsTold(string property, string name)
        => Assert.AreEqual($"a {name} in another file", string.Join(", ", SvgFile.GetOmissions($"<path d='M0 0H9' {property}='url(other.svg#a)'/>")));

    // Chromium has both, WebKit only the one to fill, and Firefox none
    [TestMethod]
    [DataRow("<use href='#a' fill='lime' stroke='red'/>", "00ff00")]
    [DataRow("<use href='#b' fill='red' stroke='lime'/>", "00ff00")]
    [DataRow("<g fill='lime'><use href='#a'/></g>", "00ff00")]
    [DataRow("<use href='#a' fill='none'/>", "-")]
    [DataRow("<use href='#a' fill='lime' fill-opacity='0'/>", "-")] // It is inherited
    [DataRow("<g color='red'><use href='#d' fill='currentColor'/></g>", "00ff00")]
    [DataRow("<use href='#c' fill='lime' stroke='red'/>", "00ff00")]
    [DataRow("<marker id='m' overflow='visible'><use href='#a' fill='context-stroke'/></marker><path d='M0 0H1' stroke='lime' marker-end='url(#m)'/>", "00ff00")]
    public void ContextPaint_IsTheOneOfTheUse(string use, string color)
    {
        var svg = SvgFile.Read($"<defs><rect id='a' width='100' height='100' fill='context-fill' stroke='none'/><rect id='b' width='100' height='100' fill='context-stroke' stroke='none'/><use id='c' href='#b' stroke='context-fill'/><g id='d' color='lime'><rect width='100' height='100' fill='context-fill' stroke='none'/></g></defs>{use}");
        Assert.AreEqual(color, SvgFile.Draw(svg).GetHex(50, 50));
        Assert.IsTrue(svg.Omissions.IsEmpty);
    }

    [TestMethod]
    [DataRow("<rect width='9' height='9' fill='context-fill'/>", "'context-fill' outside of a marker and a 'use'")]
    [DataRow("<linearGradient id='g'><stop/></linearGradient><defs><rect id='a' width='9' height='9' fill='context-fill'/></defs><use href='#a' fill='url(#g)'/>", "'context-fill' of a gradient or a pattern")]
    public void ContextPaint_ThatIsMissing_IsTold(string content, string omission)
        => Assert.AreEqual(omission, string.Join(", ", SvgFile.GetOmissions(content)));

    // The number that is not negative still counts
    [TestMethod]
    [DataRow("-4 -4", "0 0")]
    [DataRow("4 -4", "4 0")]
    [DataRow("-4 4", "0 4")]
    [DataRow("-4", "0")]
    public void Blur_WithANegativeNumber_IsWithoutIt(string negative, string expected)
        => CollectionAssert.AreEqual(DrawBlur($"stdDeviation='{expected}'").Values, DrawBlur($"stdDeviation='{negative}'").Values);

    // Only WebKit does it, as Filter Effects 1 asks
    [TestMethod]
    [DataRow("duplicate", 255)]
    [DataRow("wrap", 255)]
    [DataRow("none", 140)] // A bit more than the half, as it is the middle of a pixel
    [DataRow("", 140)]
    public void Blur_CanGoOnAtItsEdges(string mode, int alpha)
        => Assert.AreEqual(alpha, DrawBlur($"stdDeviation='4' {(mode == "" ? "" : $"edgeMode='{mode}'")}")[20, 50].A, 3.0);

    private static SvgFile.Pixels DrawBlur(string attributes)
        => SvgFile.Draw($"<filter id='f' filterUnits='userSpaceOnUse' x='20' y='20' width='60' height='60'><feGaussianBlur {attributes}/></filter><rect x='20' y='20' width='60' height='60' filter='url(#f)'/>");

    // The region of the filter cuts the image, and does not make it smaller
    [TestMethod]
    public void StepImage_KeepsItsSize()
    {
        const string image = "data:image/svg+xml,&lt;svg xmlns=&quot;http://www.w3.org/2000/svg&quot; width=&quot;100&quot; height=&quot;100&quot;>&lt;rect width=&quot;50&quot; height=&quot;100&quot; fill=&quot;lime&quot;/>&lt;/svg>";
        var pixels = SvgFile.Draw($"<filter id='f' filterUnits='userSpaceOnUse' x='0' y='0' width='60' height='100'><feImage href='{image}' x='0' y='0' width='100' height='100'/></filter><rect width='100' height='100' filter='url(#f)'/>");
        Assert.AreEqual("00ff00 00ff00 - -", $"{pixels.GetHex(5, 50)} {pixels.GetHex(45, 50)} {pixels.GetHex(55, 50)} {pixels.GetHex(65, 50)}");
    }

    [TestMethod]
    [DataRow("a b", "<use href='#a%20b'/>")]
    [DataRow("é", "<use href='#%C3%A9'/>")]
    [DataRow("a%20b", "<use href='#a%20b'/>")]
    [DataRow("100%", "<use href='#100%'/>")]
    [DataRow("a b", "<rect width='100' height='100' fill='lime' clip-path='url(#c%20d)'/>")]
    public void Link_CanBeEncoded(string id, string content)
    {
        var pixels = SvgFile.Draw($"<defs><rect id='{id}' width='60' height='100' fill='lime'/><clipPath id='c d'><rect width='60' height='100'/></clipPath></defs>{content}");
        Assert.AreEqual("00ff00 -", $"{pixels.GetHex(50, 50)} {pixels.GetHex(70, 50)}");
    }

    [TestMethod]
    [DataRow("<?xml-stylesheet href='a.css'?>", "a style sheet in another file")]
    [DataRow("<?xml-stylesheet href='a.css' media='print'?>", "")]
    [DataRow("<?xml-stylesheet href='a.xsl' type='text/xsl'?>", "")]
    [DataRow("<?other href='a.css'?>", "")]
    public void StyleSheet_OfAnotherFile_IsTold(string instruction, string omission)
        => Assert.AreEqual(omission, string.Join(", ", SvgPicture.Parse($"<?xml version='1.0'?>{instruction}<svg xmlns='http://www.w3.org/2000/svg'/>").Omissions.ToArray().Select(item => item.Feature)));
}
