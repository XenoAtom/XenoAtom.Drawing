namespace XenoAtom.Drawing.Tests.Paints;

[TestClass]
public sealed class ImagePatternTests
{
    private static readonly Bitmap s_opaque = CreateBitmap(BitmapAlpha.Opaque);
    private static readonly Bitmap s_other = CreateBitmap(BitmapAlpha.Straight);

    [TestMethod]
    public void Defaults_AreTheImageItself()
    {
        var pattern = new ImagePattern(s_opaque);
        Assert.AreSame(s_opaque, pattern.Image);
        Assert.AreEqual(Matrix3x2F64.Identity, pattern.Transform);
        Assert.IsNull(pattern.Source);
        Assert.AreEqual(new RectF64(0, 0, 4, 3), pattern.Part);
        Assert.AreEqual((ImageTile.Clamp, ImageTile.Clamp, ImageFilter.LinearMipmap), (pattern.TileX, pattern.TileY, pattern.Filter));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ImagePattern(null!));
    }

    [TestMethod]
    public void ValuesThatDoNotExist_AreTheDefault()
    {
        foreach (var value in new[] { -1, 5, 16, 256, int.MaxValue, int.MinValue })
        {
            var pattern = new ImagePattern(s_opaque) { TileX = (ImageTile)value, TileY = (ImageTile)value, Filter = (ImageFilter)value };
            Assert.AreEqual((ImageTile.Clamp, ImageTile.Clamp, ImageFilter.LinearMipmap), (pattern.TileX, pattern.TileY, pattern.Filter), $"{value}");
        }
        foreach (var value in Enum.GetValues<ImageTile>())
        {
            Assert.AreEqual((value, value), (new ImagePattern(s_opaque) { TileX = value }.TileX, new ImagePattern(s_opaque) { TileY = value }.TileY));
        }
        foreach (var value in Enum.GetValues<ImageFilter>())
        {
            Assert.AreEqual(value, new ImagePattern(s_opaque) { Filter = value }.Filter);
        }
    }

    [TestMethod]
    public void Opaque_IfNothingBelowCanBeSeen()
    {
        Assert.IsTrue(new ImagePattern(s_opaque).IsOpaque);
        Assert.IsTrue(new ImagePattern(s_opaque) { TileX = ImageTile.Repeat, TileY = ImageTile.Mirror }.IsOpaque);
        Assert.IsTrue(new ImagePattern(new WritableBitmap(s_opaque)).IsOpaque);
        Assert.IsFalse(new ImagePattern(s_opaque) { TileX = ImageTile.None }.IsOpaque);
        Assert.IsFalse(new ImagePattern(s_opaque) { TileY = ImageTile.None }.IsOpaque);
        Assert.IsFalse(new ImagePattern(s_other).IsOpaque);
    }

    [TestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    public void ATransformThatIsNotFinite_DrawsNothing(double value)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 10, 10), new ImagePattern(s_opaque) { Transform = new(1, 0, 0, 1, value, 0) });
        Assert.IsTrue(recorder.Bounds.IsEmpty);
        Assert.AreEqual(0, recorder.Content.Commands.Length);
        recorder.FillRect(new(0, 0, 10, 10), new ImagePattern(s_opaque));
        Assert.AreEqual(1, recorder.Content.Commands.Length);
    }

    [TestMethod]
    public void OnlyThePartInTheImage_Counts()
    {
        Assert.AreEqual(new RectF64(1, 0, 4, 2.5), new ImagePattern(s_opaque) { Source = new RectF64(1, -5, 100, 2.5) }.Part);
        RectF64[] parts = [default, new(3, 1, 2, 2), new(4, 0, 8, 3), new(-3, 0, 0, 3), new(double.NaN, 0, 4, 3), new(0, double.NaN, 4, 3), new(0, 0, double.NaN, 3), new(0, 0, 4, double.NaN)];
        foreach (var part in parts)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, 10, 10), new ImagePattern(s_opaque) { Source = part, TileX = ImageTile.Repeat, TileY = ImageTile.Repeat });
            Assert.AreEqual(0, recorder.Content.Commands.Length, $"{part}");
        }

        // An infinite part has the whole image.
        var all = new RectF64(double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(new RectF64(0, 0, 4, 3), new ImagePattern(s_opaque) { Source = all }.Part);
        Assert.IsTrue(new ImagePattern(s_opaque) { Source = new RectF64(1, 1, 2, 2) }.IsOpaque);
    }

    private static Bitmap CreateBitmap(BitmapAlpha alpha) => Bitmap.Create(new(4, 3), BitmapFormat.Rgba8Srgb, alpha, 0, static (_, _) => { });
}
