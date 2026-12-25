using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Codecs.Jpeg;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Tests.Codecs;

[TestClass]
public sealed class JpegEncoderTests
{
    // The pixels from which cjpeg has made the files.
    private static readonly Bitmap s_photo = Bitmap.Decode(TestFiles.Read("Jpeg", "photo.png"));

    [TestMethod]
    public void Files_AreThoseOfCjpeg()
    {
        Check("420.jpg", s_photo, 85, JpegSubsampling.Chroma420);
        Check("422.jpg", s_photo, 85, JpegSubsampling.Chroma422);
        Check("444.jpg", s_photo, 85, JpegSubsampling.Chroma444);
        Check("gray.jpg", ToGray(s_photo), 85, JpegSubsampling.Chroma420);
        foreach (var size in new Size32[] { new(1, 1), new(2, 2), new(3, 3), new(4, 1), new(1, 9), new(5, 17), new(16, 16), new(17, 16), new(33, 31) })
        {
            var part = new Bitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, s_photo.Pixels, s_photo.Stride);
            Check($"size-{size.Width}x{size.Height}-2x2.jpg", part, 90, JpegSubsampling.Chroma420);
            Check($"size-{size.Width}x{size.Height}-2x1.jpg", part, 90, JpegSubsampling.Chroma422);
        }

        // This file has its own codes, but the same pixels.
        TestImages.AssertEqual(Bitmap.Decode(TestFiles.Read("Jpeg", "420-q100.jpg")), Bitmap.Decode(s_photo.Encode(new JpegEncodeOptions { Quality = 100 })));

        static void Check(string name, Bitmap bitmap, int quality, JpegSubsampling subsampling)
        {
            var expected = TestFiles.Read("Jpeg", name);
            var actual = bitmap.Encode(new JpegEncodeOptions { Quality = quality, Subsampling = subsampling });
            Assert.IsTrue(expected.AsSpan().SequenceEqual(actual), $"{name}: {actual.Length} bytes instead of {expected.Length}, the same until {expected.AsSpan().CommonPrefixLength(actual)}");
        }
    }

    [TestMethod]
    public void Formats_GiveTheSameFile()
    {
        var expected = s_photo.Encode(JpegEncodeOptions.Default);
        var (bgra, rgb10) = (s_photo.Pixels.ToArray(), s_photo.Pixels.ToArray());
        PixelKernels.SwapRedBlue(bgra, bgra);
        for (var i = 0; i < rgb10.Length; i += 4)
        {
            // The nearest numbers with 10 bits come back to the same ones with 8.
            uint Widen(int channel) => (uint)Math.Round(s_photo.Pixels[i + channel] * 1023 / 255.0);
            BitConverter.TryWriteBytes(rgb10.AsSpan(i), Widen(0) | Widen(1) << 10 | Widen(2) << 20 | 3u << 30);
        }
        Assert.IsTrue(expected.AsSpan().SequenceEqual(new Bitmap(s_photo.Size, BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque, bgra).Encode(JpegEncodeOptions.Default)));
        Assert.IsTrue(expected.AsSpan().SequenceEqual(new Bitmap(s_photo.Size, BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque, rgb10).Encode(JpegEncodeOptions.Default)));
        Assert.IsTrue(expected.AsSpan().SequenceEqual(s_photo.Encode(new JpegEncodeOptions { Quality = 90, Subsampling = JpegSubsampling.Chroma420 })));
    }

    [TestMethod]
    public void Pixels_StayCloseToTheBitmap()
    {
        // Pixels without any order have all codes, also the longest ones, and need the buffer several times.
        var random = new Random(1);
        foreach (var size in new Size32[] { new(1, 1), new(7, 9), new(64, 40), new(501, 333) })
        {
            var gray = TestImages.CreateRandom(random, size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
            AssertClose(gray, Bitmap.Decode(gray.Encode(new JpegEncodeOptions { Quality = 100 }), new BitmapDecodeOptions { Format = BitmapFormat.Gray8Srgb }), 2);
            var extreme = Bitmap.Create(size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, random, static (pixels, random) =>
            {
                foreach (ref var pixel in pixels)
                {
                    pixel = random.Next(2) == 0 ? (byte)0 : (byte)255;
                }
            });
            AssertClose(extreme, Bitmap.Decode(extreme.Encode(new JpegEncodeOptions { Quality = 100 }), new BitmapDecodeOptions { Format = BitmapFormat.Gray8Srgb }), 2);

            var color = TestImages.CreateRandom(random, size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            AssertClose(color, Bitmap.Decode(color.Encode(new JpegEncodeOptions { Quality = 100, Subsampling = JpegSubsampling.Chroma444 })), 5);
        }
    }

    private static void AssertClose(Bitmap expected, Bitmap actual, int tolerance)
    {
        Assert.AreEqual(expected.Size, actual.Size);
        for (var i = 0; i < expected.Pixels.Length; i++)
        {
            Assert.IsLessThanOrEqualTo(tolerance, Math.Abs(expected.Pixels[i] - actual.Pixels[i]), $"{expected.Size}, byte {i}");
        }
    }

    [TestMethod]
    public void Quality_ChangesTheSize()
    {
        var lengths = new[] { 1, 10, 49, 50, 75, 90, 100 }.Select(quality => s_photo.Encode(new JpegEncodeOptions { Quality = quality }).Length).ToArray();
        CollectionAssert.AreEqual(lengths.Order().ToArray(), lengths);
        Assert.HasCount(lengths.Length, lengths.Distinct());
    }

    [TestMethod]
    public void Division_IsExact()
    {
        // All numbers by all factors.
        for (var first = 1; first <= 255; first += 64)
        {
            var factors = Enumerable.Range(first, 64).Select(factor => (byte)Math.Min(factor, 255)).ToArray();
            var transform = new JpegForwardTransform(factors);
            for (var i = 0; i < 64; i++)
            {
                var index = JpegReader.NaturalOrder[i];
                var divisor = factors[i] * 8;
                for (var value = -32767; value <= 32767; value++)
                {
                    var expected = Math.Sign(value) * ((Math.Abs(value) + divisor / 2) / divisor);
                    var actual = transform.Divide(Vector128.Create((short)value), index & ~7)[index & 7];
                    if (actual != expected)
                    {
                        Assert.Fail($"{value} / {divisor} is {actual} instead of {expected}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Colors_OfManyPixels()
    {
        // Against the formulas of libjpeg, for all widths up to several vectors and both orders of the colors.
        var random = new Random(2);
        for (var width = 1; width < 70; width++)
        {
            foreach (var isRedFirst in new[] { true, false })
            {
                var pixels = new byte[width * 4];
                random.NextBytes(pixels);
                if (width % 3 == 0)
                {
                    // The corners of the cube of colors are where a number could get too large.
                    pixels = Array.ConvertAll(pixels, value => value < 128 ? (byte)0 : (byte)255);
                }
                var (y, cb, cr) = (new byte[width], new byte[width], new byte[width]);
                JpegKernels.RgbxToYCbCr(pixels, isRedFirst, y, cb, cr);
                for (var x = 0; x < width; x++)
                {
                    var (r, g, b) = (pixels[x * 4 + (isRedFirst ? 0 : 2)], pixels[x * 4 + 1], pixels[x * 4 + (isRedFirst ? 2 : 0)]);
                    Assert.AreEqual((19595 * r + 38470 * g + 7471 * b + 32768) >> 16, y[x]);
                    Assert.AreEqual((-11059 * r - 21709 * g + 32768 * b + (128 << 16) + 32767) >> 16, cb[x]);
                    Assert.AreEqual((32768 * r - 27439 * g - 5329 * b + (128 << 16) + 32767) >> 16, cr[x]);
                }
            }

            var (first, second) = (new byte[2 * width], new byte[2 * width]);
            random.NextBytes(first);
            random.NextBytes(second);
            var half = new byte[width + 20];
            JpegKernels.HalveWidth(first, half);
            for (var x = 0; x < half.Length; x++)
            {
                Assert.AreEqual(x < width ? (first[2 * x] + first[2 * x + 1] + x % 2) / 2 : 0, half[x]);
            }
            Array.Clear(half);
            JpegKernels.HalveBoth(first, second, half);
            for (var x = 0; x < half.Length; x++)
            {
                Assert.AreEqual(x < width ? (first[2 * x] + first[2 * x + 1] + second[2 * x] + second[2 * x + 1] + 1 + x % 2) / 4 : 0, half[x]);
            }
        }
    }

    [TestMethod]
    public void WrongBitmapsAndOptions_AreRefused()
    {
        Assert.ThrowsExactly<NotSupportedException>(() => new Bitmap(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, [1, 2, 3, 4]).Encode(JpegEncodeOptions.Default));
        Assert.ThrowsExactly<NotSupportedException>(() => new Bitmap(new(65501, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, new byte[65501]).Encode(JpegEncodeOptions.Default));
        Assert.AreEqual(new Size32(65500, 1), Bitmap.Decode(new Bitmap(new(65500, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, new byte[65500]).Encode(JpegEncodeOptions.Default), new BitmapDecodeOptions { MaxWidth = 65500 }).Size);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new JpegEncodeOptions { Quality = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new JpegEncodeOptions { Quality = 101 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new JpegEncodeOptions { Subsampling = (JpegSubsampling)3 });

        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() => s_photo.Encode(JpegEncodeOptions.Default, source.Token));
    }

    [TestMethod]
    public void Extensions_ChooseTheCodec()
    {
        foreach (var name in new[] { "a.jpg", "a.JPEG", "b.x.jpe", "c.jfif" })
        {
            Assert.AreSame(BitmapCodecs.Jpeg, BitmapCodecs.FindEncoder(name), name);
        }
        Assert.AreSame(BitmapCodecs.Png, BitmapCodecs.FindEncoder("jpg.png"));
        Assert.IsNull(BitmapCodecs.FindEncoder("jpg"));
    }

    private static Bitmap ToGray(Bitmap bitmap)
    {
        var (y, other) = (new byte[bitmap.Width * bitmap.Height], new byte[bitmap.Width * bitmap.Height]);
        JpegKernels.RgbxToYCbCr(bitmap.Pixels, isRedFirst: true, y, other, other);
        return new Bitmap(bitmap.Size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, y);
    }
}
