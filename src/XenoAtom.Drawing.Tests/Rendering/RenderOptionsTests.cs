namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests the values that <see cref="RenderOptions"/> takes.</summary>
[TestClass]
public sealed class RenderOptionsTests
{
    [TestMethod]
    public void Background_IsAColorThatCanBeDrawn()
    {
        Assert.IsNull(default(RenderOptions).Background);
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

    [TestMethod]
    public void TheDefaultValues_AreEqualToTheDefault()
    {
        // The struct stores how a value differs from its default, but only what it says counts.
        var options = new RenderOptions
        {
            Transform = Matrix3x2F64.Identity, Background = null, Area = PixelArea.Everything, BlendSpace = BlendSpace.Linear, TextWeightCorrection = 1, IsSmallTextFitted = true,
            SubpixelOrder = SubpixelOrder.None, BlurQuality = BlurQuality.Exact, IsPrecise = false,
        };
        Assert.IsTrue(options == default);
        Assert.IsFalse(options != default);
        Assert.AreEqual(default(RenderOptions).GetHashCode(), options.GetHashCode());

        // BlurQuality changes equality and normalizes unknown enum values to Exact.
        var fast = new RenderOptions { BlurQuality = BlurQuality.Fast };
        Assert.AreNotEqual(default, fast);
        Assert.AreEqual(fast, new RenderOptions { BlurQuality = BlurQuality.Fast });
        Assert.AreEqual(BlurQuality.Exact, new RenderOptions { BlurQuality = (BlurQuality)2 }.BlurQuality);
        Assert.AreEqual(BlurQuality.Exact, new LayerOptions { BlurQuality = (BlurQuality)2 }.BlurQuality);
        Assert.AreEqual(BlurQuality.Exact, new Backdrop { BlurQuality = (BlurQuality)2 }.BlurQuality);
        Assert.AreEqual(BlurQuality.Exact, new BlurFilter(4) { Quality = (BlurQuality)2 }.Quality);
        Assert.AreEqual(BlurQuality.Exact, new DropShadowFilter(default, 4, Colors.Black) { Quality = (BlurQuality)2 }.Quality);

        // A matrix with NaN is equal to itself. Otherwise a dictionary would never find it again.
        options = new() { Transform = Matrix3x2F64.CreateScale(double.NaN) };
        Assert.AreEqual(options, new RenderOptions { Transform = Matrix3x2F64.CreateScale(double.NaN) });
        Assert.AreNotEqual(default, options);
    }
}
