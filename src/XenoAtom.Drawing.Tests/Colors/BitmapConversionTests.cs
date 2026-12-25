using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Tests.Colors;

/// <summary><see cref="Bitmap.ConvertTo(BitmapFormat, BitmapAlpha)"/> against the formulas.</summary>
[TestClass]
public sealed class BitmapConversionTests
{
    private static readonly (BitmapFormat Format, BitmapAlpha Alpha)[] s_kinds =
    [
        .. from format in Enum.GetValues<BitmapFormat>()
           from alpha in Enum.GetValues<BitmapAlpha>()
           where format.HasAlpha || alpha == BitmapAlpha.Opaque
           select (format, alpha),
    ];

    [TestMethod]
    public void ConvertTo_BetweenAllFormats()
    {
        Assert.HasCount(11, s_kinds);
        var random = new Random(5);
        foreach (var (format, alpha) in s_kinds)
        {
            var source = CreatePixels(random, new(67, 40), format, alpha);
            foreach (var (toFormat, toAlpha) in s_kinds)
            {
                var name = $"{format}, {alpha} to {toFormat}, {toAlpha}";
                var result = source.ConvertTo(toFormat, toAlpha);
                Assert.AreEqual((source.Size, toFormat, toAlpha), (result.Size, result.Format, result.Alpha), name);
                if ((format, alpha) == (toFormat, toAlpha))
                {
                    Assert.AreSame(source, result, name);
                    continue;
                }
                for (var y = 0; y < source.Height; y++)
                {
                    for (var x = 0; x < source.Width; x++)
                    {
                        ColorReference.AssertNearest(ColorReference.Read(source, x, y), result, x, y, name);
                    }
                }
            }
        }
    }

    [TestMethod]
    public void ConvertTo_AndBack()
    {
        // All 8-bit numbers survive the way through a format with more of them.
        var source = Bitmap.Create(new Size32(256, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, 0, static (pixels, _) =>
        {
            for (var i = 0; i < 256; i++)
            {
                (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = ((byte)i, (byte)(255 - i), (byte)(i ^ 85), (byte)i);
            }
        });
        TestImages.AssertEqual(source, source.ConvertTo(BitmapFormat.RgbaF16Linear).ConvertTo(BitmapFormat.Rgba8Srgb));
        TestImages.AssertEqual(source, source.ConvertTo(BitmapFormat.Bgra8Srgb).ConvertTo(BitmapFormat.Rgba8Srgb));

        // Without alpha, the color of a pixel that was transparent appears again.
        var opaque = source.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        Assert.AreEqual(0xFF55FF00u, MemoryMarshal.Read<uint>(opaque.GetRow(0)));
        TestImages.AssertEqual(opaque, opaque.ConvertTo(BitmapFormat.Rgb10Srgb).ConvertTo(BitmapFormat.Rgba8Srgb));
        TestImages.AssertEqual(opaque, opaque.ConvertTo(BitmapFormat.Rgb10Srgb).ConvertTo(BitmapFormat.Bgra8Srgb).ConvertTo(BitmapFormat.Rgba8Srgb));
        TestImages.AssertEqual(opaque.ConvertTo(BitmapFormat.Bgra8Srgb), source.ConvertTo(BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque));
    }

    [TestMethod]
    public void ConvertTo_ColorsOutsideOfTheFormat()
    {
        Half[] values = [(Half)(-0.5), (Half)1.5, Half.NaN, (Half)1, Half.PositiveInfinity, Half.NegativeInfinity, (Half)0.25, (Half)2];
        var source = new Bitmap(new(2, 1), BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight, MemoryMarshal.AsBytes(values.AsSpan()));
        CollectionAssert.AreEqual((byte[])[0, 255, 0, 255, 255, 0, 137, 255], source.ConvertTo(BitmapFormat.Rgba8Srgb).Pixels.ToArray());
        var packed = MemoryMarshal.Cast<byte, uint>(source.ConvertTo(BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque).Pixels).ToArray();
        CollectionAssert.AreEqual((uint[])[0xC0000000 | 1023 << 10, 0xC0000000 | 1023 | 549 << 20], packed);

        // They are still there in the same format.
        CollectionAssert.AreEqual(values[..2], MemoryMarshal.Cast<byte, Half>(source.ConvertTo(BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque).Pixels)[..2].ToArray());
    }

    [TestMethod]
    public void ConvertTo_ChecksItsArguments()
    {
        var bitmap = TestImages.CreateRandom(new Random(1), new(3, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        Assert.ThrowsExactly<ArgumentException>(() => bitmap.ConvertTo(BitmapFormat.Gray8Srgb));
        Assert.ThrowsExactly<ArgumentException>(() => bitmap.ConvertTo(BitmapFormat.Rgb10Srgb, BitmapAlpha.Premultiplied));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => bitmap.ConvertTo((BitmapFormat)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => bitmap.ConvertTo(BitmapFormat.Rgba8Srgb, (BitmapAlpha)99));

        // Opaque pixels are the same for all kinds of alpha, so the memory is shared.
        var opaque = bitmap.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        Assert.IsTrue(opaque.Pixels == opaque.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Premultiplied).Pixels);
        Assert.AreEqual(BitmapFormat.Gray8Srgb, opaque.ConvertTo(BitmapFormat.Gray8Srgb).Format);
    }

    // Any bits, except for halves: there, numbers around those that a color has. Multiplied colors are not larger than the alpha.
    private static Bitmap CreatePixels(Random random, Size32 size, BitmapFormat format, BitmapAlpha alpha) => Bitmap.Create(size, format, alpha, (random, format, alpha), static (pixels, state) =>
    {
        var (random, format, alpha) = state;
        if (format != BitmapFormat.RgbaF16Linear)
        {
            random.NextBytes(pixels);
            if (alpha == BitmapAlpha.Premultiplied)
            {
                // Without any alpha, there is no color either.
                foreach (ref var pixel in MemoryMarshal.Cast<byte, uint>(pixels))
                {
                    pixel = pixel >> 24 == 0 ? 0 : pixel;
                }
            }
            return;
        }
        var values = MemoryMarshal.Cast<byte, Half>(pixels);
        for (var i = 0; i < values.Length; i += 4)
        {
            var opacity = random.Next(5) switch { 0 => 0.0, 1 => 1.0, _ => random.NextDouble() };
            for (var channel = 0; channel < 3; channel++)
            {
                values[i + channel] = (Half)((Math.Pow(random.NextDouble(), 3) * 1.4 - 0.1) * (alpha == BitmapAlpha.Premultiplied ? opacity : 1));
            }
            values[i + 3] = (Half)opacity;
        }
    });
}
