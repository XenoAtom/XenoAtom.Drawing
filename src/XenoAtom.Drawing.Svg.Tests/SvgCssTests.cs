namespace XenoAtom.Drawing.Svg.Tests;

/// <summary>What CSS adds to the values of SVG 1.1. Chromium, Firefox and WebKit agree on each of these files, if nothing else is said.</summary>
[TestClass]
public sealed class SvgCssTests
{
    private const string Lime = "00ff00";
    private const string None = "-";

    /// <summary>Draws a file, and reads three pixels from the left to the right.</summary>
    private static void AssertRow(string expected, string content)
    {
        var svg = SvgFile.Read(content);
        var pixels = SvgFile.Draw(svg);
        Assert.AreEqual(expected, $"{pixels.GetHex(10, 50)} {pixels.GetHex(50, 50)} {pixels.GetHex(90, 50)}", content);
        Assert.AreEqual("", string.Join(", ", svg.Omissions.ToArray().Select(omission => omission.Feature)), content);
    }

    [TestMethod]
    [DataRow("calc(50px + 10px)", true)]
    [DataRow("calc(100% - 40px)", true)]
    [DataRow("calc(2 * (10px + 20px))", true)]
    [DataRow("calc((1px + 9px) * 12 / 2)", true)]
    [DataRow("CALC( 60px )", true)]
    [DataRow("calc(calc(30px) + calc(30px))", true)]
    [DataRow("min(60px, 300px)", true)]
    [DataRow("max(1px, 60%, 2em - 90px)", true)]
    [DataRow("clamp(1px, 60px, 200px)", true)]
    [DataRow("clamp(60px, 1px, 20px)", true)]
    [DataRow("calc(-1 * -60px)", true)]
    [DataRow("calc(50px+10px)", false)]
    [DataRow("calc(50px +10px)", false)]
    [DataRow("calc(50 + 10px)", false)]
    [DataRow("calc(6px * 10px)", false)]
    [DataRow("calc(60 / 1px)", false)]
    [DataRow("calc(60px / 0)", false)]
    [DataRow("calc(60)", false)] // Not in Chromium
    [DataRow("calc()", false)]
    [DataRow("calc(60px))", false)]
    [DataRow("clamp(1px, 60px)", false)]
    [DataRow("(60px)", false)]
    public void Length_CanBeCalculated(string length, bool isValid)
    {
        var expected = isValid ? $"{Lime} {Lime} {None}" : $"{None} {None} {None}";
        AssertRow(expected, $"<rect width='{length}' height='100' fill='lime'/>");
    }

    [TestMethod]
    public void Gradient_CanBeCalculated()
        => AssertRow($"{Lime} {Lime} {None}", "<linearGradient id='a' x1='calc(50% + 10%)' x2='calc(60% + .01%)'><stop stop-color='lime'/><stop offset='1' stop-opacity='0'/></linearGradient><rect width='100' height='100' fill='url(#a)'/>");

    [TestMethod]
    [DataRow("stroke-width='calc(10px * 12)'", Lime)]
    [DataRow("stroke-width='calc(10 * 12)'", Lime)] // Not in Firefox
    [DataRow("style='stroke-width:120;opacity:calc(1 - 100%)'", None)]
    [DataRow("stroke-width='120' stroke-dasharray='calc(0px + 4px), calc(100px + 1%)'", None)]
    [DataRow("stroke-width='120' stroke-dasharray='calc(1px + 1px) calc(1px + 1px)' stroke-dashoffset='calc(-1px * 48.5)'", Lime)]
    [DataRow("stroke-width='7.5rem'", Lime)]
    public void Line_CanBeCalculated(string attributes, string color)
        => Assert.AreEqual(color, SvgFile.Draw($"<svg width='100' height='100' font-size='100'><g font-size='1'><line x2='100' y1='50' y2='50' stroke='lime' {attributes}/></g></svg>").GetHex(50, 50));

    [TestMethod]
    public void Rem_IsTheFontOfTheRoot()
    {
        var svg = SvgPicture.Parse("<svg xmlns='http://www.w3.org/2000/svg' width='100' height='100' font-size='60'><g font-size='5'><rect width='1rem' height='100' fill='lime'/></g></svg>");
        Assert.AreEqual($"{Lime} {None}", $"{SvgFile.Draw(svg).GetHex(50, 50)} {SvgFile.Draw(svg).GetHex(70, 50)}");
        Assert.IsTrue(svg.Omissions.IsEmpty);

        // In the root itself, it is the usual size
        AssertRow($"{Lime} {Lime} {None}", "<style>svg { font-size: 1rem }</style><rect width='3.75em' height='100' fill='lime'/>");
    }

    [TestMethod]
    public void Function_ThatIsNotKnown_IsTold()
        => Assert.AreEqual("the function 'hypot'", string.Join(", ", SvgFile.GetOmissions("<rect width='hypot(30px, 40px)' height='100'/>")));

    [TestMethod]
    public void Calculation_CanBeVeryDeep()
        => AssertRow($"{None} {None} {None}", $"<rect width='{string.Concat(Enumerable.Repeat("calc(", 10_000))}60px{new string(')', 10_000)}' height='100'/>");

    // The group is blue
    [TestMethod]
    [DataRow("style='--a:lime;fill:var(--a)'", Lime)]
    [DataRow("style='--a:lime;fill:VAR( --a )'", Lime)]
    [DataRow("style='--A:lime;--a:red;fill:var(--A)'", Lime)]
    [DataRow("fill='var(--around)'", Lime)]
    [DataRow("style='fill:var(--none, lime)'", Lime)]
    [DataRow("style='fill:var(--none, var(--around))'", Lime)]
    [DataRow("style='fill:var(--none,inherit)'", "0000ff")]
    [DataRow("fill='red' style='fill:var(--none)'", "0000ff")] // It is too late for the attribute
    [DataRow("fill='red' style='--a:12;fill:var(--a)'", "0000ff")]
    [DataRow("style='--a:var(--b);--b:var(--a);fill:var(--a, lime)'", Lime)]
    [DataRow("style='--a:var(--a, red);fill:var(--a)'", "0000ff")]
    [DataRow("style='--around:var(--none);fill:var(--around, lime)'", Lime)]
    [DataRow("style='--around:initial;fill:var(--around, lime)'", Lime)]
    [DataRow("style='--around:inherit;fill:var(--around)'", Lime)]
    [DataRow("style='--a:;fill:var(--a) lime'", Lime)]
    [DataRow("style='--a:255;fill:rgb(0 var(--a) 0)'", Lime)]
    [DataRow("style='--a:url(#Ab);fill:var(--a)'", Lime)]
    [DataRow("style='--a:red;--a:lime!important;--a:red;fill:var(--a)'", Lime)]
    [DataRow("style='fill:var(around, lime)'", "0000ff")]
    [DataRow("style='fill:xvar(--around)'", "0000ff")]
    [DataRow("style='--a:0.5;fill:lime;opacity:calc(var(--a) - 50%)'", None)]
    public void Variable_IsReplaced(string attributes, string color)
        => Assert.AreEqual(color, SvgFile.Draw($"<linearGradient id='Ab'><stop stop-color='lime'/></linearGradient><g fill='blue' style='--around:lime'><rect width='100' height='100' {attributes}/></g>").GetHex(50, 50));

    [TestMethod]
    [DataRow("<rect width='var(--a)' height='100' fill='lime'/>")]
    [DataRow("<rect width='calc(var(--a) + 0px)' height='100' fill='lime'/>")]
    [DataRow("<circle cx='0' cy='50' r='var(--a)' fill='lime'/>")]
    public void Variable_CanBeInTheSizeOfAShape(string shape) => AssertRow($"{Lime} {Lime} {None}", $"<g style='--a:60px'>{shape}</g>");

    // Neither in Firefox nor in WebKit
    [TestMethod]
    public void Variable_CannotBeInAnotherAttribute()
        => AssertRow($"{None} {None} {None}", "<g style='--a:60px'><line x2='var(--a)' y1='50' y2='50' stroke='lime' stroke-width='100'/></g>");

    // Each of these would be longer than any memory, or take longer than anybody waits
    [TestMethod]
    [DataRow("a")]
    [DataRow("")]
    public void Variables_ThatGrow_AreNotValid(string start)
    {
        var variables = string.Concat(Enumerable.Range(1, 60).Select(i => $"--v{i}:var(--v{i - 1})var(--v{i - 1});"));
        try
        {
            Assert.AreEqual("0000ff", SvgFile.Draw($"<g fill='blue'><rect width='100' height='100' fill='red' style='--v0:{start};{variables}fill:var(--v60)'/></g>").GetHex(50, 50));
        }
        catch (InvalidDataException exception)
        {
            StringAssert.Contains(exception.Message, nameof(SvgOptions.MaxElements));
        }
    }

    [TestMethod]
    public void Font_WithAVariable_IsTold()
        => Assert.AreEqual("the property 'font' with a variable", string.Join(", ", SvgFile.GetOmissions("<text style='font:var(--a)'>a</text>")));

    [TestMethod]
    [DataRow("<rect style='width:60px;height:100%'/>")]
    [DataRow("<rect width='9' height='9' style='width:60px;height:100px'/>")]
    [DataRow("<rect width='9' height='100' style='width:calc(50% + 10px)'/>")]
    [DataRow("<rect width='60' height='100' style='width:-5px'/>")]
    [DataRow("<rect width='60' height='100' style='width:bogus'/>")]
    [DataRow("<rect width='60' height='100' x='9' style='x:0;cx:50px'/>")]
    [DataRow("<rect width='160' height='100' x='9' style='x:-100px'/>")]
    [DataRow("<circle cy='50' r='9' style='r:60px'/>")]
    [DataRow("<ellipse style='cy:50px;rx:60px;ry:auto'/>")]
    [DataRow("<svg width='60' height='100' style='width:9px;x:50px'><rect width='100' height='100'/></svg>")]
    [DataRow("<style>rect { width: 60px; height: 100px }</style><rect width='9'/>")]
    [DataRow("<style>rect { width: 50 }</style><rect width='60' height='100'/>")]
    [DataRow("<g style='width:20px'><rect width='60' height='100'/></g>")]
    [DataRow("<path style='d:path(\"M0 0H60V100H0\")'/>")]
    [DataRow("<path d='M0 0H9' style='d:path( \"M0 0H60V100H0\" )'/>")]
    [DataRow("<path d='M0 0H60V100H0' style='d:M0 0H9'/>")]
    public void Size_CanBeInAStyle(string shape) => AssertRow($"{Lime} {Lime} {None}", $"<g fill='lime'>{shape}</g>");

    [TestMethod]
    [DataRow("<rect width='100' height='100' style='width:auto'/>")]
    [DataRow("<rect width='100' height='100' style='width:initial'/>")]
    [DataRow("<path d='M0 0H100V100H0' style='d:none'/>")]
    [DataRow("<path d='path(\"M0 0H100V100H0\")'/>")]
    [DataRow("<symbol id='a'><rect width='100' height='100'/></symbol><use href='#a' width='0' height='100' style='width:60px'/>")]
    public void Size_OfAStyle_CanBeNothing(string shape) => AssertRow($"{None} {None} {None}", shape);

    [TestMethod]
    public void Root_HasTheSizeOfItsStyle()
        => Assert.AreEqual(new SizeF64(60, 30), SvgPicture.Parse("<svg xmlns='http://www.w3.org/2000/svg' style='width:60px' viewBox='0 0 20 10'/>").Size);

    [TestMethod]
    public void Use_HasThePlaceOfItsStyle() // Not in WebKit
        => AssertRow($"{None} {Lime} {Lime}", "<defs><rect id='a' width='100' height='100' fill='lime'/></defs><use href='#a' style='x:40px'/>");

    // In a style sheet, and in `font`, a length needs a unit. Chromium and WebKit let the attribute `style` go without
    [TestMethod]
    [DataRow("<style>g g { font-size: 5 }</style><g>", 60)]
    [DataRow("<style>g g { font-size: 0 }</style><g>", 0)]
    [DataRow("<g style='font: 5 serif'>", 60)]
    [DataRow("<g style='font-size: 50'>", 50)]
    [DataRow("<g font-size='50'>", 50)]
    public void Length_OfAStyleSheet_NeedsAUnit(string group, int size)
        => AssertRow(string.Join(' ', new[] { 10, 50, 90 }.Select(x => x < size ? Lime : None)), $"<g font-size='60'>{group}<rect width='1em' height='100' fill='lime'/></g></g>");

    [TestMethod]
    [DataRow("-webkit-clip-path:url(#c)")]
    [DataRow("-webkit-mask:url(#m)")]
    [DataRow("-webkit-transform:scale(.6,1)")]
    public void Prefix_IsLeftOut(string style)
        => AssertRow($"{Lime} {Lime} {None}", $"<clipPath id='c'><rect width='60' height='100'/></clipPath><mask id='m'><rect width='60' height='100' fill='#fff'/></mask><rect width='100' height='100' fill='lime' style='{style}'/>");

    [TestMethod]
    [DataRow("translate(40px)")]
    [DataRow("TRANSLATE(40px, 0)")]
    [DataRow("translate(40%, 0px)")]
    [DataRow("translate(calc(10% + 30px))")]
    [DataRow("translateX(40px)")]
    [DataRow("translate3d(40px, 0, 0)")]
    [DataRow("translateY(100%) translate(40px, -100px)")]
    [DataRow("translate(40px) scale(1, 1) rotate(0)")]
    [DataRow("translate(40px) scaleX(2) scaleX(.5) scaleY(100%)")]
    [DataRow("translate(140px, 100px) rotate(180deg)")]
    [DataRow("translate(100px) rotate(.25turn) translate(0, -40px)")]
    [DataRow("translate(100px) rotateZ(calc(45deg * 2)) translateY(-40px)")]
    [DataRow("translate(40px) skew(45deg) skewX(-45deg)")]
    [DataRow("matrix(1, 0, 0, 1, 40, 0)")]
    public void Transform_CanHaveUnits(string transform)
        => AssertRow($"{None} {Lime} {Lime}", $"<rect width='100' height='100' fill='lime' style='transform:{transform}'/>");

    // An attribute has the syntax of SVG 1.1, and a style the one of CSS
    [TestMethod]
    [DataRow("transform='translate(40px, 0px)'")]
    [DataRow("transform='translateX(40)'")]
    [DataRow("transform='rotate(180deg)'")]
    [DataRow("style='transform:translate(40, 0)'")]
    [DataRow("style='transform:translate(40px 0px)'")]
    [DataRow("style='transform:rotate(180)'")]
    [DataRow("style='transform:rotate(180deg, 50px, 50px)'")]
    [DataRow("style='transform:scale(1px)'")]
    [DataRow("transform='translate(40 0)' style='transform:none'")]
    [DataRow("transform='translate(40 0)' style='transform:initial'")]
    public void Transform_ThatIsNotValid_ChangesNothing(string attributes)
        => AssertRow($"{Lime} {Lime} {None}", $"<rect width='60' height='100' fill='lime' {attributes}/>");

    [TestMethod]
    [DataRow("transform='translate(40 0)' style='transform:translate(9)'")]
    [DataRow("transform='translate(40 0)' style='transform-origin:9 9'")]
    public void Transform_OfTheAttribute_IsTheWeakerOne(string attributes)
        => AssertRow($"{None} {Lime} {Lime}", $"<rect width='100' height='100' fill='lime' {attributes}/>");

    [TestMethod]
    public void Transform_InThreeDimensions_IsTold()
        => Assert.AreEqual("the transform 'rotateY'", string.Join(", ", SvgFile.GetOmissions("<rect width='9' height='9' style='transform:rotateY(9deg)'/>")));

    // Turned around its own middle, each shape stays where it is. Around the one of the picture, it goes to the other side
    [TestMethod]
    [DataRow("<rect width='30' height='100' {0}/>")]
    [DataRow("<g {0}><rect width='10' height='10'/><rect x='20' width='10' height='100'/><rect width='30' height='100'/></g>")]
    [DataRow("<use href='#a' x='-50' {0}/>")]
    public void TransformBox_CanBeTheOneOfTheShape(string shape)
    {
        const string turned = "transform:rotate(180deg);transform-origin:center";
        var content = $"<defs><rect id='a' x='50' width='30' height='100'/></defs><g fill='lime'>{shape}</g>";
        AssertRow($"{Lime} {None} {None}", string.Format(null, content, $"style='{turned};transform-box:fill-box'"));
        AssertRow($"{Lime} {None} {None}", string.Format(null, content, $"style='{turned};transform-box:content-box'"));
        AssertRow($"{None} {None} {Lime}", string.Format(null, content, $"style='{turned};transform-box:view-box'"));
        AssertRow($"{None} {None} {Lime}", string.Format(null, content, $"style='{turned}'"));
    }

    [TestMethod]
    [DataRow(5, "transform:translate(100%, 0)")]
    [DataRow(75, "transform:translateX(-100%)")]
    [DataRow(5, "transform-origin:100% 0;transform:scale(-1, 1)")]
    [DataRow(5, "transform-origin:right;transform:rotate(180deg)")]
    [DataRow(65, "transform:rotate(180deg) translateY(-100%)")] // Its origin is at the corner of the shape
    public void TransformBox_IsWhatAPercentageCounts(int x, string style)
        => AssertRow($"{None} {Lime} {None}", $"<rect x='{x}' width='30' height='100' fill='lime' style='transform-box:fill-box;{style}'/>");

    [TestMethod]
    public void TransformBox_CanBeTheOneOfTheLine()
        => AssertRow($"{None} {Lime} {None}", "<rect x='20' y='-20' width='10' height='140' fill='lime' stroke='lime' stroke-width='10' style='transform-box:stroke-box;transform:translate(150%)'/>");

    // The group is blue, which is what a color that is not valid leaves
    [TestMethod]
    [DataRow("hwb(120 0% 0%)", "00ff00")]
    [DataRow("hwb(120 0 0)", "00ff00")]
    [DataRow("HWB(120deg 80% 80%)", "808080")]
    [DataRow("lab(50% 50% -50%)", "b043e4")]
    [DataRow("lab(50 62.5 -62.5)", "b043e4")]
    [DataRow("lab(150 0 0)", "ffffff")]
    [DataRow("lch(50% 20% 0.25turn)", "847643")]
    [DataRow("lch(50 -20 90)", "777777")]
    [DataRow("oklab(50% 25% -25%)", "81459a")]
    [DataRow("oklch(50% 25% 90)", "796006")]
    [DataRow("oklch(0.5 none none)", "636363")]
    [DataRow("oklch(0.7 0.4 150)", "00d600")]
    [DataRow("color(display-p3 0 1 0)", "00ff00")]
    [DataRow("color(srgb 50% 100% 0%)", "80ff00")]
    [DataRow("color(srgb 2 -1 0.5)", "ff0080")]
    [DataRow("color(srgb none 1 none)", "00ff00")]
    [DataRow("COLOR(SRGB 0 1 0 / 1)", "00ff00")]
    [DataRow("color(srgb-linear 0 0.5 0)", "00bc00")]
    [DataRow("color(a98-rgb 0.3616266 0.5722774 0.4687185)", "339377")]
    [DataRow("color(prophoto-rgb 0.3353498 0.4775274 0.4028578)", "339377")]
    [DataRow("color(rec2020 0.4203502 0.5829114 0.5022449)", "339377")]
    [DataRow("color(xyz 0.1515153 0.2298175 0.2108785)", "339377")]
    [DataRow("color(xyz-d65 0.1515153 0.2298175 0.2108785)", "339377")]
    [DataRow("color(xyz-d50 0.1534665 0.2285077 0.1606136)", "339377")]
    [DataRow("rgb(calc(100 + 100) 0 0)", "c80000")]
    [DataRow("rgb(calc(100 + 100), 0, min(3, 100))", "c80003")]
    [DataRow("rgb(calc(50% + 10%) 0% 0%)", "990000")]
    [DataRow("hsl(calc(60deg * 2) 100% calc(25% * 2))", "00ff00")]
    [DataRow("hwb(120, 0%, 0%)", "0000ff")]
    [DataRow("hwb(120 0%)", "0000ff")]
    [DataRow("hwb(50% 0% 0%)", "0000ff")]
    [DataRow("lab(50deg 0 0)", "0000ff")]
    [DataRow("color(srgb 1)", "0000ff")]
    [DataRow("color(srgb, 1, 1, 1)", "0000ff")]
    [DataRow("color(srgb 1 1 1 1)", "0000ff")]
    [DataRow("color(foo 0 1 0)", "0000ff")]
    [DataRow("color(srgb 0 1 0 /)", "0000ff")]
    public void Color_IsTheOneOfABrowser(string color, string expected)
    {
        var svg = SvgFile.Read($"<g fill='blue'><rect width='100' height='100' fill='{color}'/></g>");
        var actual = SvgFile.Draw(svg)[50, 50];
        var pixel = ColorRgba8.Parse("#" + expected);
        Assert.IsTrue(Math.Abs(actual.R - pixel.R) <= 1 && Math.Abs(actual.G - pixel.G) <= 1 && Math.Abs(actual.B - pixel.B) <= 1 && actual.A == 255, $"{actual}, but {pixel}");
        Assert.IsTrue(svg.Omissions.IsEmpty);
    }

    [TestMethod]
    public void Color_CanHaveAnAlpha()
        => Assert.AreEqual(128.0, SvgFile.Draw("<rect width='100' height='100' fill='oklch(0.5 0.1 90 / 50%)'/>")[50, 50].A, 1.0);

    [TestMethod]
    [DataRow("color-mix(in srgb, red, lime)", "a color as 'color-mix'")]
    [DataRow("rgb(from lime r g b)", "a color that is made from another one")]
    public void Color_ThatIsNotKnown_IsTold(string color, string omission)
        => Assert.AreEqual(omission, string.Join(", ", SvgFile.GetOmissions($"<rect width='9' height='9' fill='{color}'/>")));

    // The first and the last pixels of the shape, as all browsers have them
    [TestMethod]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:circle()'/>", "30,20,69,59")]
    [DataRow("<rect x='30' y='30' width='40' height='20' fill='lime' stroke='lime' stroke-width='20' style='clip-path:circle()'/>", "30,20,69,59")]
    [DataRow("<rect x='30' y='30' width='40' height='20' fill='lime' stroke='lime' stroke-width='20' style='clip-path:circle() fill-box'/>", "40,30,59,49")]
    [DataRow("<rect x='30' y='30' width='40' height='20' fill='lime' stroke='lime' stroke-width='20' style='clip-path:fill-box circle()'/>", "40,30,59,49")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:circle(50%) view-box'/>", "20,20,79,59")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:circle(farthest-side at 30px 20px)'/>", "20,20,79,59")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:circle(25% at 0 0)'/>", "20,20,32,32")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:circle(10px at right 20px bottom 10px)'/>", "50,40,69,59")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:circle(10px at left)'/>", "20,30,29,49")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:circle(10px at top left)'/>", "20,20,29,29")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:circle(-1px)'/>", "20,20,79,59")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:circle(10)'/>", "20,20,79,59")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:circle(closest-side at 0 -20px)'/>", "-")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:ellipse(20px 10px)'/>", "30,30,69,49")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:ellipse(20px)'/>", "20,20,79,59")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:ellipse(farthest-side closest-side at 10px 30px)'/>", "20,40,79,59")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:inset(5px)'/>", "25,25,74,54")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:inset(5px 10px)'/>", "30,25,69,54")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:inset(1px 2px 3px 4px)'/>", "24,21,77,56")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:inset(10% 25%)'/>", "35,24,64,55")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:inset(100px)'/>", "-")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:polygon(0 0, 100% 0, 100% 50%, 0 50%)'/>", "20,20,79,39")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:polygon(10px 10px,30px 10px,10px 30px)'/>", "30,30,49,49")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:polygon(0 0, 10px)'/>", "20,20,79,59")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:path(\"M10 10H30V30H10Z\")'/>", "30,30,49,49")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:path(evenodd, \"M10 10H30V30H10Z\")'/>", "30,30,49,49")]
    [DataRow("<rect x='30' y='30' width='40' height='20' fill='lime' stroke='lime' stroke-width='20' style='clip-path:fill-box'/>", "30,30,69,49")]
    [DataRow("<rect x='30' y='30' width='40' height='20' fill='lime' stroke='lime' stroke-width='20' style='clip-path:stroke-box'/>", "20,20,79,59")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:xywh(5px 5px 10px 10px)'/>", "25,25,34,34")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:rect(5px 30px 20px 5px)'/>", "25,25,49,39")]
    [DataRow("<g style='clip-path:inset(10px)'><rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:none'/></g>", "30,30,69,49")]
    [DataRow("<defs><rect id='a' width='40' height='40' fill='lime'/></defs><use href='#a' x='30' y='30' style='clip-path:inset(10px)'/>", "40,40,59,59")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' clip-path='inset(10px)'/>", "30,30,69,49")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:bogus(3px)'/>", "20,20,79,59")]
    [DataRow("<rect x='20' y='20' width='60' height='40' fill='lime' clip-path='inset(10px)' style='clip-path:circle(-3px)'/>", "30,30,69,49")]
    [DataRow("<path d='M20 50H80' stroke='lime' stroke-width='20' style='clip-path:inset(5px)'/>", "25,45,74,54")]
    public void ClipPath_CanBeAShape(string content, string expected)
    {
        var svg = SvgFile.Read(content);
        var pixels = SvgFile.Draw(svg);
        var inside = Enumerable.Range(0, 100 * 100).Where(i => pixels.Values[i].A >= 128).Select(i => (X: i % 100, Y: i / 100)).ToArray();
        var actual = inside.Length == 0 ? "-" : $"{inside.Min(pixel => pixel.X)},{inside.Min(pixel => pixel.Y)},{inside.Max(pixel => pixel.X)},{inside.Max(pixel => pixel.Y)}";
        Assert.AreEqual(expected, actual);
        Assert.IsTrue(svg.Omissions.IsEmpty);
    }

    [TestMethod]
    [DataRow("inset(0 round 20px)", "- -")]
    [DataRow("inset(0 round 5px)", "00ff00 00ff00")]
    [DataRow("inset(0 round 100px)", "- -")]
    [DataRow("inset(0 round 0 0 20px 0)", "00ff00 -")]
    [DataRow("inset(0 round 20px 0 20px 20px / 0 0 0 0)", "00ff00 00ff00")]
    [DataRow("polygon(evenodd, 0 0, 100% 0, 100% 100%, 0 100%, 0 0, 5px 0, 5px 5px, 0 5px)", "- 00ff00")]
    public void ClipPath_CanHaveCorners(string clip, string expected)
    {
        var pixels = SvgFile.Draw($"<rect x='20' y='20' width='60' height='40' fill='lime' style='clip-path:{clip}'/>");
        Assert.AreEqual(expected, $"{pixels.GetHex(23, 22)} {pixels.GetHex(77, 57)}");
    }

    [TestMethod]
    [DataRow("clip-path:shape(from 0 0, line to 9px 9px)", "a clip as 'shape'")]
    [DataRow("clip-path:url(a.svg#b)", "a clip in another file")]
    [DataRow("clip-path:circle();stroke:red", "'stroke-box' of a path")]
    [DataRow("transform-box:stroke-box;transform:scale(2);stroke:red", "'stroke-box' of a path")]
    public void ClipPath_ThatIsNotKnown_IsTold(string style, string omission)
        => Assert.AreEqual(omission, string.Join(", ", SvgFile.GetOmissions($"<path d='M0 0L9 9H0' style='{style}'/>")));
}
