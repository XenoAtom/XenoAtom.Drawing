namespace XenoAtom.Drawing.Tests.Paints;

[TestClass]
public sealed class ImagePaintTests
{
    private static readonly Bitmap s_opaque = CreateBitmap(BitmapAlpha.Opaque);
    private static readonly Bitmap s_other = CreateBitmap(BitmapAlpha.Straight);

    [TestMethod]
    public void Defaults_AreTheImageItself()
    {
        var paint = new ImagePaint(s_opaque);
        Assert.AreSame(s_opaque, paint.Image);
        Assert.AreEqual(Matrix3x2F64.Identity, paint.Transform);
        Assert.AreEqual((ImageTile.Clamp, ImageTile.Clamp, ImageFilter.LinearMipmap), (paint.TileX, paint.TileY, paint.Filter));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ImagePaint(null!));
    }

    [TestMethod]
    public void ValuesThatDoNotExist_AreTheDefault()
    {
        foreach (var value in new[] { -1, 4, 16, 256, int.MaxValue, int.MinValue })
        {
            var paint = new ImagePaint(s_opaque) { TileX = (ImageTile)value, TileY = (ImageTile)value, Filter = (ImageFilter)value };
            Assert.AreEqual((ImageTile.Clamp, ImageTile.Clamp, ImageFilter.LinearMipmap), (paint.TileX, paint.TileY, paint.Filter), $"{value}");
        }
        foreach (var value in Enum.GetValues<ImageTile>())
        {
            Assert.AreEqual((value, value), (new ImagePaint(s_opaque) { TileX = value }.TileX, new ImagePaint(s_opaque) { TileY = value }.TileY));
        }
        foreach (var value in Enum.GetValues<ImageFilter>())
        {
            Assert.AreEqual(value, new ImagePaint(s_opaque) { Filter = value }.Filter);
        }
    }

    [TestMethod]
    public void Opaque_IfNothingBelowCanBeSeen()
    {
        Assert.IsTrue(new ImagePaint(s_opaque).IsOpaque);
        Assert.IsTrue(new ImagePaint(s_opaque) { TileX = ImageTile.Repeat, TileY = ImageTile.Mirror }.IsOpaque);
        Assert.IsTrue(new ImagePaint(new WritableBitmap(s_opaque)).IsOpaque);
        Assert.IsFalse(new ImagePaint(s_opaque) { TileX = ImageTile.None }.IsOpaque);
        Assert.IsFalse(new ImagePaint(s_opaque) { TileY = ImageTile.None }.IsOpaque);
        Assert.IsFalse(new ImagePaint(s_other).IsOpaque);
    }

    [TestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    public void ATransformThatIsNotFinite_DrawsNothing(double value)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 10, 10), new ImagePaint(s_opaque) { Transform = new(1, 0, 0, 1, value, 0) });
        Assert.IsTrue(recorder.Bounds.IsEmpty);
        Assert.AreEqual(0, recorder.Content.Commands.Length);
        recorder.FillRect(new(0, 0, 10, 10), new ImagePaint(s_opaque));
        Assert.AreEqual(1, recorder.Content.Commands.Length);
    }

    private static Bitmap CreateBitmap(BitmapAlpha alpha) => Bitmap.Create(new(4, 3), BitmapFormat.Rgba8Srgb, alpha, 0, static (_, _) => { });
}
