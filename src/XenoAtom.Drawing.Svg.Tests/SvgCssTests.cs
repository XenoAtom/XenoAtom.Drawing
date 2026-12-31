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
}
