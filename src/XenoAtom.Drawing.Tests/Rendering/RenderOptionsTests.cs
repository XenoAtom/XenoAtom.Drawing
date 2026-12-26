namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests the values that <see cref="RenderOptions"/> takes.</summary>
[TestClass]
public sealed class RenderOptionsTests
{
    [TestMethod]
    public void Background_IsAColorThatCanBeDrawn()
    {
        Assert.IsNull(RenderOptions.Default.Background);
        Assert.IsNull(new RenderOptions { Background = null }.Background);
        Assert.AreEqual(Colors.Teal, new RenderOptions { Background = Colors.Teal }.Background);
        Assert.AreEqual(default(Color), new RenderOptions { Background = default(Color) }.Background);
        Assert.AreEqual(Colors.Teal, new RenderOptions { Background = Colors.Teal.WithAlpha(2) }.Background);
        Assert.AreEqual(Colors.Teal.WithAlpha(0), new RenderOptions { Background = Colors.Teal.WithAlpha(-1) }.Background);
        foreach (var wrong in (float[])[float.NaN, float.PositiveInfinity, float.NegativeInfinity])
        {
            Assert.AreEqual(default(Color), new RenderOptions { Background = Color.FromLinear(wrong, 0, 0) }.Background);
            Assert.AreEqual(default(Color), new RenderOptions { Background = Colors.Teal.WithAlpha(wrong) }.Background);
        }
    }
}
