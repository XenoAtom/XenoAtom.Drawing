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
}
