using System.Globalization;

namespace XenoAtom.Drawing.Text.Tests;

[TestClass]
public sealed class FontValueTests
{
    [TestMethod]
    public void Tag_KeepsItsCharacters()
    {
        Assert.AreEqual("wght", new OpenTypeTag("wght").ToString());
        Assert.AreEqual(0x77676874U, new OpenTypeTag("wght").Value);
        Assert.AreEqual("cv1 ", new OpenTypeTag("cv1").ToString());
        Assert.AreEqual(new OpenTypeTag("cv1 "), new OpenTypeTag("cv1"));
        Assert.AreNotEqual(new OpenTypeTag("WGHT"), new OpenTypeTag("wght"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("wghts")]
    [DataRow("w\u00E9")]
    [DataRow("a\tb")]
    public void Tag_RejectsOtherTexts(string text)
    {
        Assert.IsFalse(OpenTypeTag.TryParse(text, out var tag));
        Assert.AreEqual(default, tag);
        Assert.ThrowsExactly<ArgumentException>(() => new OpenTypeTag(text));
        Assert.ThrowsExactly<ArgumentException>(() => new FontVariation(text, 1));
        Assert.ThrowsExactly<ArgumentException>(() => new FontFeature(text));
    }

    [TestMethod]
    public void Values_RejectNumbersOutOfRange()
    {
        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontVariation("wght", value));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontStyle(FontWeight.Regular, FontSlant.Upright, value));
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontFeature("liga", -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontStyle(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontStyle((FontWeight)1001));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontStyle(FontWeight.Regular, (FontSlant)3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontStyle(FontWeight.Regular, (FontSlant)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontStyle(FontWeight.Regular, FontSlant.Upright, 0));
        foreach (var degrees in new[] { double.NaN, double.PositiveInfinity, 90.1, -91 })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FontStyle.CreateOblique(FontWeight.Regular, degrees));
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FontStyle.CreateOblique(0, 10));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FontStyle.CreateOblique(FontWeight.Regular, 10, 0));
    }

    [TestMethod]
    public void Style_HasTheAngleOfObliqueLetters()
    {
        var oblique = new FontStyle(FontWeight.Bold, FontSlant.Oblique);
        Assert.AreEqual(14, oblique.ObliqueDegrees);
        Assert.AreEqual(oblique, FontStyle.CreateOblique(FontWeight.Bold, 14));
        Assert.AreNotEqual(oblique, FontStyle.CreateOblique(FontWeight.Bold, -14));
        Assert.AreNotEqual(new FontStyle(FontWeight.Bold), FontStyle.CreateOblique(FontWeight.Bold, 0), "It has another place in the order of CSS.");
        Assert.AreEqual((FontWeight.Bold, FontSlant.Oblique, -90.0, 75.0), Get(FontStyle.CreateOblique(FontWeight.Bold, -90, 75)));
        Assert.AreEqual((FontWeight.Bold, FontSlant.Italic, 0.0, 100.0), Get(new FontStyle(FontWeight.Bold, FontSlant.Italic)));

        static (FontWeight Weight, FontSlant Slant, double Degrees, double Width) Get(FontStyle style) => (style.Weight, style.Slant, style.ObliqueDegrees, style.WidthPercent);
    }

    [TestMethod]
    public void Style_IsRegular_ByDefault()
    {
        Assert.AreEqual(new FontStyle(FontWeight.Regular, FontSlant.Upright, 100), default);
        Assert.AreEqual(FontWeight.Regular, default(FontStyle).Weight);
        Assert.AreEqual(100, default(FontStyle).WidthPercent);
        Assert.AreNotEqual(new FontStyle(FontWeight.Bold), default);
    }

    [TestMethod]
    public void Style_KeepsTheWidth()
    {
        foreach (var width in new[] { double.Epsilon, 12.3, 100 })
        {
            Assert.AreEqual(width, new FontStyle(FontWeight.Regular, FontSlant.Upright, width).WidthPercent);
        }
    }

    [TestMethod]
    public void Texts_AreTheSame_InEveryCulture()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            Assert.AreEqual("wdth=62.5", new FontVariation("wdth", 62.5).ToString());
            Assert.AreEqual("tnum=1", new FontFeature("tnum").ToString());
            Assert.AreEqual("350 Italic 87.5%", new FontStyle((FontWeight)350, FontSlant.Italic, 87.5).ToString());
            Assert.AreEqual("400 Oblique -9.5° 100%", FontStyle.CreateOblique(FontWeight.Regular, -9.5).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }
}
