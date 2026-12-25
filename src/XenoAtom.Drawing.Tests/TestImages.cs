using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Tests;

/// <summary>Bitmaps that tests make themselves.</summary>
internal static class TestImages
{
    /// <summary>Creates a bitmap whose bytes are all random, so that no two pixels are mixed up without a difference.</summary>
    public static Bitmap CreateRandom(Random random, Size32 size, BitmapFormat format, BitmapAlpha alpha)
        => Bitmap.Create(size, format, alpha, random, static (pixels, random) => random.NextBytes(pixels));

    /// <summary>Creates a bitmap that compresses like a photo: colors that change slowly, with some noise.</summary>
    public static Bitmap CreateSmooth(Random random, Size32 size, BitmapFormat format, BitmapAlpha alpha)
        => Bitmap.Create(size, format, alpha, (random, size, format), static (pixels, state) =>
        {
            var (random, size, format) = state;
            var channels = format.BytesPerPixel;
            var (a, b, c) = (random.NextDouble() * 0.1, random.NextDouble() * 0.1, random.NextDouble() * 6);
            for (var y = 0; y < size.Height; y++)
            {
                for (var x = 0; x < size.Width; x++)
                {
                    for (var channel = 0; channel < channels; channel++)
                    {
                        var value = 128 + 90 * Math.Sin(x * a + y * b * (channel + 1) + c) + 30 * Math.Cos(x * b - y * a) + random.Next(-3, 4);
                        pixels[(y * size.Width + x) * channels + channel] = (byte)Math.Clamp(value, 0, 255);
                    }
                }
            }
        });

    /// <summary>Gets where a stored pixel is in the upright image, straight from the definition of EXIF.</summary>
    public static (int X, int Y) Turn(BitmapOrientation orientation, int x, int y, Size32 storedSize)
    {
        var (right, bottom) = (storedSize.Width - 1 - x, storedSize.Height - 1 - y);
        return orientation switch
        {
            BitmapOrientation.Normal => (x, y),
            BitmapOrientation.MirrorHorizontal => (right, y),
            BitmapOrientation.Rotate180 => (right, bottom),
            BitmapOrientation.MirrorVertical => (x, bottom),
            BitmapOrientation.Transpose => (y, x),
            BitmapOrientation.Rotate90 => (bottom, x),
            BitmapOrientation.Transverse => (bottom, right),
            BitmapOrientation.Rotate270 => (y, right),
            _ => throw new ArgumentOutOfRangeException(nameof(orientation)),
        };
    }

    public static void AssertEqual(Bitmap expected, Bitmap actual, string message = "")
    {
        Assert.AreEqual(expected.ToString(), actual.ToString(), message);
        if (!expected.Pixels.SequenceEqual(actual.Pixels))
        {
            var index = expected.Pixels.CommonPrefixLength(actual.Pixels);
            var (y, x) = Math.DivRem(index / expected.Format.BytesPerPixel, expected.Width);
            Assert.Fail($"{message} The pixel {x}, {y} is {Describe(actual, x, y)} instead of {Describe(expected, x, y)}.");
        }

        static string Describe(Bitmap bitmap, int x, int y) => Convert.ToHexString(bitmap.GetRow(y).Slice(x * bitmap.Format.BytesPerPixel, bitmap.Format.BytesPerPixel));
    }

    public static Span<uint> AsPixels(this byte[] pixels) => MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
}
