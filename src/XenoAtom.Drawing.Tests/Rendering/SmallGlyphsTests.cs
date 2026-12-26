namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>
/// Checks where small glyphs are, with numbers that are written here. All renderers follow these rules, so a change of one moves the text of every program.
/// </summary>
[TestClass]
public sealed class SmallGlyphsTests
{
    private static readonly Matrix3x2F64 s_upright = Matrix3x2F64.CreateScale(12);
    private static readonly Matrix3x2F64 s_turned = new(0, 12, -12, 0, 0, 0);

    [TestMethod]
    [DataRow(12, 0, 0, 12, true)]
    [DataRow(12, 0, 0, -12, true)] // A font has its y axis to the top
    [DataRow(0, 12, -12, 0, true)] // A quarter of a turn
    [DataRow(64, 0, 0, 64, true)]
    [DataRow(64.001, 0, 0, 12, false)]
    [DataRow(12, 0, 0, 64.001, false)]
    [DataRow(12, 0, 3, 12, false)] // Slanted
    [DataRow(double.NaN, 0, 0, 12, false)]
    public void SmallGlyphs_AreUprightOrTurnedByAQuarter(double m11, double m12, double m21, double m22, bool expected)
        => Assert.AreEqual(expected, SmallGlyphs.AreSmall(new(m11, m12, m21, m22, 5, 6)));

    [TestMethod]
    [DataRow(10.0, 20.0, 10.0, 20.0)]
    [DataRow(10.12, 20.49, 10.0, 20.0)]
    [DataRow(10.125, 20.5, 10.25, 21.0)] // The middle goes to the right, and down
    [DataRow(10.37, 20.51, 10.25, 21.0)]
    [DataRow(10.375, 20.99, 10.5, 21.0)]
    [DataRow(10.874, 20.0, 10.75, 20.0)]
    [DataRow(10.875, 20.0, 11.0, 20.0)]
    [DataRow(-0.125, -0.5, 0.0, 0.0)]
    [DataRow(-0.126, -0.51, -0.25, -1.0)]
    [DataRow(-3.6, -7.4, -3.5, -7.0)]
    public void Position_HasFourPlacesAlongTheLine_AndOneAcross(double x, double y, double expectedX, double expectedY)
    {
        Assert.AreEqual(new PointF64(expectedX, expectedY), SmallGlyphs.RoundPosition(new(x, y), GlyphPlaces.AlongX));
        Assert.AreEqual(new PointF64(expectedY, expectedX), SmallGlyphs.RoundPosition(new(y, x), GlyphPlaces.AlongY));
    }

    [TestMethod]
    [DataRow(10.0, 10.0)]
    [DataRow(10.03, 10.0)]
    [DataRow(10.03125, 10.0625)] // The middle goes to the right, and down
    [DataRow(10.98, 11.0)]
    [DataRow(-0.03125, 0.0)]
    [DataRow(-0.04, -0.0625)]
    public void ExactPosition_HasSixteenPlacesInBothDirections(double value, double expected)
    {
        var position = SmallGlyphs.RoundPosition(new(value, value + 3), GlyphPlaces.Exact);
        Assert.AreEqual(new PointF64(expected, expected + 3), position);

        // The key of an image has a place for each of them.
        var fraction = SmallGlyphs.GetFraction(position, out var pixel);
        Assert.AreEqual(position, SmallGlyphs.GetMatrix(s_upright, fraction).Transform(new PointF64(0, 0)) + new SizeF64(pixel.X, pixel.Y));
    }

    [TestMethod]
    public void Places_FollowTheLineOnTheScreen()
    {
        var exact = new GlyphOptions { IsExact = true };
        foreach (var options in (GlyphOptions[])[default, new() { IsGray = true }])
        {
            Assert.AreEqual(GlyphPlaces.AlongX, SmallGlyphs.GetPlaces(s_upright, options, isVertical: false));
            Assert.AreEqual(GlyphPlaces.AlongY, SmallGlyphs.GetPlaces(s_turned, options, isVertical: false));
            Assert.AreEqual(GlyphPlaces.AlongY, SmallGlyphs.GetPlaces(s_upright, options, isVertical: true));
            Assert.AreEqual(GlyphPlaces.AlongX, SmallGlyphs.GetPlaces(s_turned, options, isVertical: true));
        }
        Assert.AreEqual(GlyphPlaces.Exact, SmallGlyphs.GetPlaces(s_upright, exact, isVertical: false));
        Assert.AreEqual(GlyphPlaces.Exact, SmallGlyphs.GetPlaces(s_turned, exact, isVertical: true));
    }

    [TestMethod]
    [DataRow(10.0, 20.0, 10, 20, 0x00u)]
    [DataRow(10.25, 20.0, 10, 20, 0x04u)]
    [DataRow(10.75, 20.0, 10, 20, 0x0Cu)]
    [DataRow(10.0, 20.5, 10, 20, 0x80u)]
    [DataRow(-0.25, -3.0, -1, -3, 0x0Cu)]
    [DataRow(-7.0, -3.75, -7, -4, 0x40u)]
    public void Fraction_CountsFromTheWholePixel(double x, double y, int pixelX, int pixelY, uint expected)
    {
        Assert.AreEqual(expected, SmallGlyphs.GetFraction(new(x, y), out var pixel));
        Assert.AreEqual(new Point32(pixelX, pixelY), pixel);
        var matrix = SmallGlyphs.GetMatrix(s_upright, expected);
        Assert.AreEqual(new PointF64(x - pixelX, y - pixelY), matrix.Transform(new PointF64(0, 0)));
        Assert.AreEqual(12, matrix.M11);
    }

    [TestMethod]
    [DataRow(100.0, -30.0, 100, -30, 0.0, 0.0)]
    [DataRow(100.3, -30.3, 100, -31, 0.300048828125, 0.699951171875)] // In 1/4096: 1229 and 2867
    [DataRow(0.99999, 0.0001, 1, 0, 0.0, 0.0)]
    [DataRow(536870912.0, 0.5, 536870912, 0, 0.0, 0.5)]
    public void Origin_IsAWholePixel_AndTheRestIsRounded(double x, double y, int originX, int originY, double restX, double restY)
    {
        var matrix = SmallGlyphs.GetMatrixFromOrigin(new(1.5, 0, 0, 2, x, y), out var origin, out var isNear);
        Assert.IsTrue(isNear);
        Assert.AreEqual(new Size32(originX, originY), origin);
        Assert.AreEqual(new Matrix3x2F64(1.5, 0, 0, 2, restX, restY), matrix);
    }

    [TestMethod]
    [DataRow(536870913.0, 0.5)]
    [DataRow(0.5, -1e300)]
    public void DistantOrigin_StaysInTheMatrix(double x, double y)
    {
        var matrix = SmallGlyphs.GetMatrixFromOrigin(new(1, 0, 0, 1, x, y), out var origin, out var isNear);
        Assert.IsFalse(isNear);
        Assert.AreEqual(default, origin);
        Assert.AreEqual(new PointF64(x, y), matrix.Transform(new PointF64(0, 0)));
    }

    [TestMethod]
    public void Look_IsForUprightTextOfItsSizes()
    {
        var look = new GlyphLook(SubpixelOrder.Rgb, true);
        Assert.AreEqual(look, GetLook(look, s_upright));
        Assert.AreEqual(default, GetLook(look, s_turned));
        Assert.AreEqual(look with { IsFitted = false }, GetLook(look, Matrix3x2F64.CreateScale(4)));
        Assert.AreEqual(look, GetLook(look, Matrix3x2F64.CreateScale(4.01)));
        Assert.AreEqual(look, GetLook(look, Matrix3x2F64.CreateScale(19.99)));
        Assert.AreEqual(look with { IsFitted = false }, GetLook(look, Matrix3x2F64.CreateScale(20)));
        Assert.AreEqual(look with { IsFitted = false }, GetLook(look, new(12, 0, 0, -12, 0, 0)));
        Assert.AreEqual(default, GetLook(default, s_upright));

        // A run can only take something away.
        Assert.AreEqual(look with { Order = SubpixelOrder.None }, GetLook(look, s_upright, new() { IsGray = true }));
        Assert.AreEqual(look with { IsFitted = false }, GetLook(look, s_upright, new() { IsExact = true }));
        Assert.AreEqual(look with { IsFitted = false }, GetLook(look, s_upright, isVertical: true), "No baseline is on a whole pixel");
        Assert.AreEqual(default, GetLook(look, s_turned, isVertical: true));
        Assert.AreEqual(default, GetLook(default, s_upright, new() { IsGray = true, IsExact = true }));

        static GlyphLook GetLook(GlyphLook look, Matrix3x2F64 matrix, GlyphOptions options = default, bool isVertical = false)
            => SmallGlyphs.GetLook(look, matrix, options, SmallGlyphs.GetPlaces(matrix, options, isVertical));
    }

    [TestMethod]
    public void Image_HasAllPixelsThatTheGlyphTouches()
    {
        Check(new(0.5, -8.25, 6.5, 0.25), new(0, -9, 7, 1), new(0, -9, 7, 1));
        Check(new(0.25, -8, 6.75, 0), new(0, -8, 7, 0), new(-1, -8, 8, 0)); // A third of a pixel more at both sides
        Check(new(0, 0, 255, 96), new(0, 0, 255, 96), null);
        Check(new(0.5, 0.5, 254.5, 95.5), new(0, 0, 255, 96), new(0, 0, 255, 96));
        Check(new(0, 0, 255.1, 96), null, null);
        Check(new(0, 0, 255, 96.1), null, null);
        Check(new(-1024, 1024, -1023, 1025), new(-1024, 1024, -1023, 1025), null);
        Check(new(-1024.1, 0, -1023, 1), null, null);
        Check(new(0, 1025, 1, 1026), null, null);
        Check(new(-1e300, 0, 1e300, 1), null, null);

        static void Check(RectF64 bounds, Rect32? expected, Rect32? expectedWithColors)
        {
            foreach (var order in (SubpixelOrder[])[SubpixelOrder.None, SubpixelOrder.Rgb, SubpixelOrder.Bgr])
            {
                var hasImage = SmallGlyphs.TryGetPixels(bounds, order, out var pixels);
                Assert.AreEqual(order == SubpixelOrder.None ? expected : expectedWithColors, hasImage ? pixels : (Rect32?)null, $"{bounds}, {order}");
            }
        }
    }

    [TestMethod]
    public void EachColor_IsAThirdOfAPixelBesideTheNext()
    {
        Assert.AreEqual((1, 3, 3), (SmallGlyphs.GetPartCount(SubpixelOrder.None), SmallGlyphs.GetPartCount(SubpixelOrder.Rgb), SmallGlyphs.GetPartCount(SubpixelOrder.Bgr)));
        Assert.AreEqual(0, SmallGlyphs.GetShift(SubpixelOrder.None, 0));

        // The red light of an RGB screen is on the left, so the glyph moves to the right for it.
        CollectionAssert.AreEqual((double[])[1 / 3.0, 0, -1 / 3.0], Enumerable.Range(0, 3).Select(part => SmallGlyphs.GetShift(SubpixelOrder.Rgb, part)).ToArray());
        CollectionAssert.AreEqual((double[])[-1 / 3.0, 0, 1 / 3.0], Enumerable.Range(0, 3).Select(part => SmallGlyphs.GetShift(SubpixelOrder.Bgr, part)).ToArray());
    }

    [TestMethod]
    public void NoImage_ReachesFartherThanTheReach()
    {
        // From the position of a glyph, which is up to a pixel beside the whole one.
        Assert.IsTrue(SmallGlyphs.TryGetPixels(new(1024, 1024, 1279, 1120), SubpixelOrder.None, out var pixels));
        Assert.IsLessThan(SmallGlyphs.Reach, Math.Max(pixels.Right, pixels.Bottom) + 1);
    }
}
