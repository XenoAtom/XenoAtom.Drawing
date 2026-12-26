using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Tests.Bitmaps;

[TestClass]
public sealed class BitmapTests
{
    [TestMethod]
    public void Pixels_AreCopied()
    {
        byte[] pixels = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24];
        var bitmap = new Bitmap(new(3, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, pixels);
        Assert.AreEqual(new Size32(3, 2), bitmap.Size);
        Assert.AreEqual(3, bitmap.Width);
        Assert.AreEqual(2, bitmap.Height);
        Assert.AreEqual(12, bitmap.Stride);
        Assert.AreEqual(BitmapFormat.Rgba8Srgb, bitmap.Format);
        Assert.AreEqual(BitmapAlpha.Straight, bitmap.Alpha);
        Assert.AreEqual("Bitmap 3 × 2, Rgba8Srgb, Straight", bitmap.ToString());
        pixels[0] = 100;
        CollectionAssert.AreEqual(Enumerable.Range(1, 24).Select(i => (byte)i).ToArray(), bitmap.Pixels.ToArray());
        CollectionAssert.AreEqual(new byte[] { 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24 }, bitmap.GetRow(1).ToArray());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => bitmap.GetRow(2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => bitmap.GetRow(-1));
    }

    [TestMethod]
    public void Pixels_WithAGapBetweenRows()
    {
        // The last row does not need a gap.
        byte[] pixels = [1, 2, 0, 0, 3, 4, 0, 0, 5, 6];
        var bitmap = new Bitmap(new(2, 3), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, pixels, 4);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5, 6 }, bitmap.Pixels.ToArray());
        Assert.AreEqual("pixels", Assert.ThrowsExactly<ArgumentException>(() => new Bitmap(new(2, 3), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, pixels.AsSpan(0, 9), 4)).ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Bitmap(new(2, 3), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, pixels, 1));
        Assert.ThrowsExactly<ArgumentException>(() => new Bitmap(new(2, 3), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, pixels, int.MaxValue));
    }

    [TestMethod]
    public void OpaquePixels_GetTheFullAlpha()
    {
        // At every place, so that vectors and what is left after them do it.
        for (var width = 1; width < 20; width++)
        {
            var size = new Size32(width, 1);
            var bytes = new Bitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, new byte[width * 4]).Pixels.ToArray();
            CollectionAssert.AreEqual(Enumerable.Range(0, width).SelectMany(_ => new byte[] { 0, 0, 0, 255 }).ToArray(), bytes);
            bytes = new Bitmap(size, BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque, new byte[width * 4]).Pixels.ToArray();
            CollectionAssert.AreEqual(Enumerable.Range(0, width).SelectMany(_ => new byte[] { 0, 0, 0, 255 }).ToArray(), bytes);

            var halves = MemoryMarshal.Cast<byte, Half>(new Bitmap(size, BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, new byte[width * 8]).Pixels).ToArray();
            CollectionAssert.AreEqual(Enumerable.Range(0, width).SelectMany(_ => new[] { Half.Zero, Half.Zero, Half.Zero, Half.One }).ToArray(), halves);

            var numbers = MemoryMarshal.Cast<byte, uint>(new Bitmap(size, BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque, new byte[width * 4]).Pixels).ToArray();
            CollectionAssert.AreEqual(Enumerable.Repeat(0xC0000000u, width).ToArray(), numbers);
        }

        // With an alpha, all bytes stay.
        CollectionAssert.AreEqual(new byte[4], new Bitmap(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear, new byte[4]).Pixels.ToArray());
    }

    [TestMethod]
    public void Create_LetsAMethodWrite()
    {
        ReadOnlySpan<byte> values = [7, 8];
        var bitmap = Bitmap.Create(new(2, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, values, static (pixels, values) =>
        {
            Assert.AreEqual(8, pixels.Length);
            Assert.IsFalse(pixels.ContainsAnyExcept((byte)0));
            pixels[0] = values[0];
            pixels[4] = values[1];
        });
        CollectionAssert.AreEqual(new byte[] { 7, 0, 0, 255, 8, 0, 0, 255 }, bitmap.Pixels.ToArray());
        Assert.ThrowsExactly<ArgumentNullException>(() => Bitmap.Create(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, null!));
    }

    [TestMethod]
    public void WrongArguments_AreRefused()
    {
        var pixels = new byte[64];
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Bitmap(new(0, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, pixels));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Bitmap(new(1, 0), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, pixels));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Bitmap(new(-1, -1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, pixels));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Bitmap(new(1, 1), (BitmapFormat)6, BitmapAlpha.Opaque, pixels));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Bitmap(new(1, 1), (BitmapFormat)(-1), BitmapAlpha.Opaque, pixels));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Bitmap(new(1, 1), BitmapFormat.Rgba8Srgb, (BitmapAlpha)3, pixels));
        Assert.ThrowsExactly<ArgumentException>(() => new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Straight, pixels));
        Assert.ThrowsExactly<ArgumentException>(() => new Bitmap(new(1, 1), BitmapFormat.Rgb10Srgb, BitmapAlpha.PremultipliedLinear, pixels));
        Assert.ThrowsExactly<ArgumentException>(() => new Bitmap(new(5, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, pixels));

        // The number of bytes overflows an int, and even a long, without a harm.
        Assert.ThrowsExactly<ArgumentException>(() => new Bitmap(new(65536, 65536), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, pixels));
        Assert.ThrowsExactly<ArgumentException>(() => new Bitmap(new(int.MaxValue, int.MaxValue), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, pixels));
        Assert.ThrowsExactly<ArgumentException>(() => new WritableBitmap(new(int.MaxValue, 2), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque));
    }

    [TestMethod]
    public void Formats_SayWhatTheyAre()
    {
        (BitmapFormat Format, int BytesPerPixel, bool HasAlpha, bool IsLinear)[] expected =
        [
            (BitmapFormat.Rgba8Srgb, 4, true, false),
            (BitmapFormat.Bgra8Srgb, 4, true, false),
            (BitmapFormat.Gray8Srgb, 1, false, false),
            (BitmapFormat.Rgb10Srgb, 4, false, false),
            (BitmapFormat.RgbaF16Linear, 8, true, true),
            (BitmapFormat.Rgba8DisplayP3, 4, true, false),
        ];
        CollectionAssert.AreEqual(expected, Enum.GetValues<BitmapFormat>().Select(format => (format, format.BytesPerPixel, format.HasAlpha, format.IsLinear)).ToArray());
    }
}
