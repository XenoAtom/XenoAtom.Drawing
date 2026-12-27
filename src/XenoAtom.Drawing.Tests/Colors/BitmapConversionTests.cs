using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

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
    public void LinearHalves_KeepTheSameProductWithEitherAlpha()
    {
        // At zero alpha there is no straight color to divide out. The red still adds light.
        Half[] values = [(Half)0.5f, (Half)0, (Half)0, (Half)0];
        var bitmap = new Bitmap(new(1, 1), BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, MemoryMarshal.AsBytes(values.AsSpan()));
        var encoded = bitmap.ConvertTo(bitmap.Format, BitmapAlpha.PremultipliedEncoded);
        Assert.AreEqual(BitmapAlpha.PremultipliedEncoded, encoded.Alpha);
        Assert.IsTrue(bitmap.Pixels.SequenceEqual(encoded.Pixels));
        Assert.IsTrue(bitmap.Pixels.SequenceEqual(encoded.ConvertTo(bitmap.Format, bitmap.Alpha).Pixels));
    }

    [TestMethod]
    public void AlmostOpaque_StillMultipliesBeforeRounding()
    {
        // These are 16-bit samples of a PNG. The product is just below 200.5 even though the alpha rounds to 255.
        Color[] colors = [Color.FromLinear(51529f / 65535, 0, 0, 65534f / 65535)];
        var pixels = new byte[4];
        ColorKernels.WriteEncoded(colors, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded, pixels);
        CollectionAssert.AreEqual(new byte[] { 200, 0, 0, 255 }, pixels);
    }

    [TestMethod]
    public void ConvertTo_BetweenAllFormats()
    {
        Assert.HasCount(18, s_kinds);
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
        var wide = new Bitmap(source.Size, BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Straight, source.Pixels);
        TestImages.AssertEqual(wide, wide.ConvertTo(BitmapFormat.RgbaF16Linear).ConvertTo(BitmapFormat.Rgba8DisplayP3));

        // Without alpha, the color of a pixel that was transparent appears again.
        var opaque = source.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        Assert.AreEqual(0xFF55FF00u, MemoryMarshal.Read<uint>(opaque.GetRow(0)));
        TestImages.AssertEqual(opaque, opaque.ConvertTo(BitmapFormat.Rgb10Srgb).ConvertTo(BitmapFormat.Rgba8Srgb));
        TestImages.AssertEqual(opaque, opaque.ConvertTo(BitmapFormat.Rgb10Srgb).ConvertTo(BitmapFormat.Bgra8Srgb).ConvertTo(BitmapFormat.Rgba8Srgb));
        TestImages.AssertEqual(opaque.ConvertTo(BitmapFormat.Bgra8Srgb), source.ConvertTo(BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque));
    }

    [TestMethod]
    public void PremultipliedEncoded_HasTheBytesOfOtherLibraries()
    {
        // All colors with all alphas, as whole numbers. Between two bytes, there is no middle that a product or a quotient can have.
        var straight = Bitmap.Create(new Size32(256, 256), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, 0, static (pixels, _) =>
        {
            for (var i = 0; i < 65536; i++)
            {
                (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = ((byte)i, (byte)(255 - i), (byte)(i ^ 85), (byte)(i >> 8));
            }
        });
        foreach (var format in (BitmapFormat[])[BitmapFormat.Rgba8Srgb, BitmapFormat.Bgra8Srgb, BitmapFormat.Rgba8DisplayP3])
        {
            var source = format == BitmapFormat.Rgba8DisplayP3 ? new Bitmap(straight.Size, format, BitmapAlpha.Straight, straight.Pixels) : straight.ConvertTo(format);
            var multiplied = source.ConvertTo(format, BitmapAlpha.PremultipliedEncoded);
            var divided = multiplied.ConvertTo(format, BitmapAlpha.Straight);
            Color[] numbers = new Color[65536], light = new Color[65536];
            ColorKernels.ReadEncoded(source.Pixels, format, BitmapAlpha.Straight, numbers);
            var encoded = new byte[multiplied.Pixels.Length];
            ColorKernels.WriteEncoded(numbers, format, BitmapAlpha.PremultipliedEncoded, encoded);
            for (var i = 0; i < multiplied.Pixels.Length; i++)
            {
                var alpha = source.Pixels[i | 3];
                var product = (i & 3) == 3 ? alpha : (source.Pixels[i] * alpha + 127) / 255;
                Assert.AreEqual(product, multiplied.Pixels[i], $"{format}: {source.Pixels[i]} with the alpha {alpha}");
                Assert.AreEqual(product, encoded[i], $"{format}: {source.Pixels[i]} with the alpha {alpha}, from numbers");
                var quotient = (i & 3) == 3 ? alpha : alpha == 0 ? 0 : (product * 255 + alpha / 2) / alpha;
                Assert.AreEqual(quotient, divided.Pixels[i], alpha % 2 == 0 ? 1 : 0, $"{format}: {product} without the alpha {alpha}");
            }
        }

        // Half transparent white is the example of the docs. A color that is larger than its alpha counts as the alpha.
        CollectionAssert.AreEqual((byte[])[128, 128, 128, 128], new Bitmap(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, [255, 255, 255, 128]).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded).Pixels.ToArray());
        CollectionAssert.AreEqual((byte[])[255, 153, 0, 100, 0, 0, 0, 0], new Bitmap(new(2, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded, [200, 60, 0, 100, 9, 0, 0, 0]).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight).Pixels.ToArray());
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
    public void ConvertTo_NumbersThatAreTooLarge_BecomeTheLargestOne()
    {
        // Without the alpha they are 4 times as large. Three pixels, because the last one takes another way.
        Half[] values = [(Half)60000, (Half)(-60000), (Half)16376, (Half)0.25];
        var source = new Bitmap(new(3, 1), BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, MemoryMarshal.AsBytes<Half>([.. values, .. values, .. values]));
        var result = MemoryMarshal.Cast<byte, Half>(source.ConvertTo(BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight).Pixels).ToArray();
        Half[] expected = [Half.MaxValue, Half.MinValue, Half.MaxValue, (Half)0.25];
        CollectionAssert.AreEqual((Half[])[.. expected, .. expected, .. expected], result);
    }

    [TestMethod]
    public void ConvertTo_GrayIgnoresStraightAlpha()
    {
        Half[] values = [Half.One, Half.One, Half.One, Half.NaN, Half.One, Half.One, Half.One, Half.PositiveInfinity];
        var source = new Bitmap(new(2, 1), BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight, MemoryMarshal.AsBytes(values.AsSpan()));
        CollectionAssert.AreEqual((byte[])[255, 255], source.ConvertTo(BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque).Pixels.ToArray());
    }

    [TestMethod]
    public void ConvertTo_Rgb10RoundsAfterDividingByAlpha()
    {
        // Both numbers are exact in a Half. Dividing by the alpha gives a float just below the middle of 668 and 669.
        Half[] values = [(Half)0.2012939453125, Half.Zero, Half.Zero, (Half)0.5234375];
        var source = new Bitmap(new(1, 1), BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, MemoryMarshal.AsBytes(values.AsSpan()));
        var packed = source.ConvertTo(BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque);
        Assert.AreEqual(668u, MemoryMarshal.Read<uint>(packed.Pixels) & 1023);
    }

    [TestMethod]
    public void Encode10_RoundsAtTheMiddles()
    {
        for (var i = 1u; i < 1024; i++)
        {
            // The neighbors of the middle between two numbers, and the number itself.
            var middle = ColorReference.Decode((i - 0.5) / 1023);
            var nearest = (float)middle;
            Assert.AreEqual(nearest < middle ? i - 1 : i, ColorKernels.Encode10(nearest), $"nearest to the middle before {i}");
            Assert.AreEqual(i - 1, ColorKernels.Encode10(float.BitDecrement(nearest)), $"below {i}");
            Assert.AreEqual(i, ColorKernels.Encode10(float.BitIncrement(nearest)), $"above {i}");
            Assert.AreEqual(i, ColorKernels.Encode10((float)ColorReference.Decode(i / 1023.0)), $"at {i}");
        }

        // It never goes down, also not from one group to the next.
        var last = 0u;
        for (var bits = BitConverter.SingleToInt32Bits(1e-6f); bits < BitConverter.SingleToInt32Bits(1.1f); bits += 61)
        {
            var value = ColorKernels.Encode10(BitConverter.Int32BitsToSingle(bits));
            Assert.IsTrue(value == last || value == last + 1, $"{BitConverter.Int32BitsToSingle(bits)}: {value} after {last}");
            last = value;
        }
        Assert.AreEqual(1023u, last);
        CollectionAssert.AreEqual((uint[])[0, 0, 0, 0, 0, 0, 1023, 1023, 1023],
            new[] { float.NaN, float.NegativeInfinity, -1, -0.0f, 0, float.Epsilon, 1, 2, float.PositiveInfinity }.Select(ColorKernels.Encode10).ToArray());
    }

    [TestMethod]
    public void ConvertTo_ChecksItsArguments()
    {
        var bitmap = TestImages.CreateRandom(new Random(1), new(3, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        Assert.ThrowsExactly<ArgumentException>(() => bitmap.ConvertTo(BitmapFormat.Gray8Srgb));
        Assert.ThrowsExactly<ArgumentException>(() => bitmap.ConvertTo(BitmapFormat.Rgb10Srgb, BitmapAlpha.PremultipliedLinear));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => bitmap.ConvertTo((BitmapFormat)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => bitmap.ConvertTo(BitmapFormat.Rgba8Srgb, (BitmapAlpha)99));

        // Opaque pixels are the same for all kinds of alpha, so the memory is shared.
        var opaque = bitmap.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        Assert.IsTrue(opaque.Pixels == opaque.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear).Pixels);
        Assert.AreEqual(BitmapFormat.Gray8Srgb, opaque.ConvertTo(BitmapFormat.Gray8Srgb).Format);
    }

    [TestMethod]
    public void NumbersOfSrgb_AreTheOnesOfTheBytes()
    {
        var bytes = Enumerable.Range(0, 1024).Select(i => (byte)(i * 37 + i / 256)).ToArray();
        foreach (var format in (BitmapFormat[])[BitmapFormat.Rgba8Srgb, BitmapFormat.Bgra8Srgb])
        {
            var numbers = new Color[256];
            ColorKernels.ReadEncoded(bytes, format, BitmapAlpha.Straight, numbers);
            for (var i = 0; i < bytes.Length; i++)
            {
                var channel = format == BitmapFormat.Bgra8Srgb && i % 4 != 3 ? 2 - i % 4 : i % 4;
                Assert.AreEqual(bytes[i] / 255f, numbers[i / 4].ToLinear()[channel], $"{format}, byte {i}");
            }
            var result = new byte[1024];
            ColorKernels.WriteEncoded(numbers, format, BitmapAlpha.Straight, result);
            CollectionAssert.AreEqual(bytes, result);
        }
    }

    [TestMethod]
    public void NumbersOfSrgb_GoToTheNearestStep()
    {
        // All lengths, because the last colors go another way than four at once.
        var random = new Random(9);
        float[] special = [float.NaN, float.NegativeInfinity, -0.1f, 1.1f, float.PositiveInfinity, float.Epsilon];
        for (var length = 1; length <= 21; length++)
        {
            var colors = Enumerable.Range(0, length).Select(_ => Color.FromLinear(Next(), Next(), Next(), Next())).ToArray();
            foreach (var format in (BitmapFormat[])[BitmapFormat.Rgba8Srgb, BitmapFormat.Bgra8Srgb])
            {
                foreach (var alpha in (BitmapAlpha[])[BitmapAlpha.Straight, BitmapAlpha.Opaque, BitmapAlpha.PremultipliedEncoded])
                {
                    var row = new byte[length * 4];
                    ColorKernels.WriteEncoded(colors.ToArray(), format, alpha, row);
                    for (var i = 0; i < row.Length; i++)
                    {
                        var channel = format == BitmapFormat.Bgra8Srgb && i % 4 != 3 ? 2 - i % 4 : i % 4;
                        var number = channel == 3 && alpha == BitmapAlpha.Opaque ? 1 : colors[i / 4].ToLinear()[channel];
                        var opacity = channel == 3 || alpha != BitmapAlpha.PremultipliedEncoded ? 1 : Clip(colors[i / 4].A);
                        Assert.AreEqual(Clip(number) * opacity * 255, row[i], 0.5001, $"{format}, {alpha}, byte {i} of {row.Length}, {number}");
                    }
                }
            }
        }

        float Next() => random.Next(6) == 0 ? special[random.Next(special.Length)] : random.NextSingle();

        static double Clip(float number) => float.IsNaN(number) ? 0 : Math.Clamp(number, 0.0, 1);
    }

    [TestMethod]
    public void LightAsNumbersOfSrgb_HasTheSameBytes()
    {
        // The lines are not exact, so beside the middle of two bytes they can give the other one. These are the floats around each middle, and some of all others.
        const int count = 6000;
        var random = new Random(5);
        var light = new Vector4[count];
        var numbers = new Color[count];
        byte[] actual = new byte[count * 4], expected = new byte[count * 4];
        var differences = 0;
        for (var value = 0; value <= 255; value++)
        {
            var middle = BitConverter.SingleToInt32Bits((float)ColorReference.Decode((value - 0.5) / 255));
            for (var i = 0; i < count; i++)
            {
                // Two levels of an opaque image that are mixed can give an alpha beside 1.
                var number = value == 0 ? random.NextSingle() * (i % 2 == 0 ? 1 : 0.001f) : BitConverter.Int32BitsToSingle(middle + i - count / 2);
                light[i] = new(number, number * 0.5f, 1 - number, (i % 3) switch { 0 => 1, 1 => MathF.BitDecrement(1), _ => MathF.BitIncrement(1) });
                var alpha = light[i].W;
                numbers[i] = Color.FromLinear((SrgbLines.Encode((light[i] / alpha).AsVector128(), ref SrgbLines.Reference).AsVector4() * alpha) with { W = 1 });
            }
            var format = value % 2 == 0 ? BitmapFormat.Rgba8Srgb : BitmapFormat.Bgra8Srgb;
            ColorKernels.WriteLightAsEncoded(light, format, actual);
            ColorKernels.WriteEncoded(numbers, format, BitmapAlpha.Opaque, expected);
            var first = actual.AsSpan().CommonPrefixLength(expected);
            Assert.AreEqual(expected.Length, first, $"{value}: byte {first % 4} of {light[Math.Min(first / 4, count - 1)]}");

            // The exact bytes are other ones, or this would test nothing.
            for (var i = 0; i < count; i++)
            {
                differences += expected[i * 4 + (format == BitmapFormat.Rgba8Srgb ? 0 : 2)] != ((ColorRgba8)Color.FromLinear(light[i])).R ? 1 : 0;
            }
        }
        Assert.IsGreaterThan(100, differences);
    }

    [TestMethod]
    public void NumbersOfSrgb_AreMultipliedAsLight()
    {
        var random = new Random(4);
        for (var i = 0; i < 20_000; i++)
        {
            // A blend can leave an opaque pixel with an alpha a little below 1. It keeps its numbers.
            var alpha = random.Next(4) switch { 0 => 1, 1 => 1 - 1e-6f, _ => random.NextSingle() };
            var numbers = new System.Numerics.Vector4(random.NextSingle(), random.NextSingle(), random.Next(5) == 0 ? float.NaN : random.NextSingle(), alpha);
            var bytes = new byte[4];
            ColorKernels.WriteEncoded([Color.FromLinear(numbers)], BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear, bytes);
            for (var channel = 0; channel < 4; channel++)
            {
                double number = float.IsNaN(numbers[channel]) ? 0 : numbers[channel];
                var light = (number <= 0.04045 ? number / 12.92 : Math.Pow((number + 0.055) / 1.055, 2.4)) * alpha;
                var expected = channel == 3 || alpha > 0.99999 ? number : light <= 0.0031308 ? light * 12.92 : 1.055 * Math.Pow(light, 1 / 2.4) - 0.055;
                Assert.AreEqual(expected * 255, bytes[channel], 0.502, $"{numbers}, channel {channel}");
            }
        }
    }

    [TestMethod]
    public void NumbersOfSrgb_InAllFormats()
    {
        // The other formats go through linear light, and so does a color that is multiplied by its alpha there.
        foreach (var (format, alpha) in s_kinds)
        {
            var bitmap = CreatePixels(new Random(6), new(16, 1), format, alpha);
            Color[] numbers = new Color[16], light = new Color[16];
            ColorKernels.ReadEncoded(bitmap.Pixels, format, alpha, numbers);
            ColorKernels.Read(bitmap.Pixels, format, alpha, light);
            for (var i = 0; i < 16; i++)
            {
                var (red, green, blue) = light[i].ToEncodedSrgb();
                var difference = numbers[i].ToLinear() - new System.Numerics.Vector4(red, green, blue, light[i].A);
                Assert.IsLessThan(1e-5f, difference.Length(), $"{format}, {alpha}, pixel {i}");
            }
            byte[] expected = new byte[bitmap.Pixels.Length], result = new byte[expected.Length];
            ColorKernels.Write(light, format, alpha, expected);
            ColorKernels.WriteEncoded(numbers, format, alpha, result);
            CollectionAssert.AreEqual(GetBytes(expected), GetBytes(result), $"{format}, {alpha}");

            byte[] GetBytes(byte[] pixels) => new Bitmap(new(16, 1), format, alpha, pixels).ConvertTo(BitmapFormat.Rgba8Srgb, alpha).Pixels.ToArray();
        }
    }

    // Any bits, except for halves: there, numbers around those that a color has. Multiplied colors are not larger than the alpha.
    private static Bitmap CreatePixels(Random random, Size32 size, BitmapFormat format, BitmapAlpha alpha) => Bitmap.Create(size, format, alpha, (random, format, alpha), static (pixels, state) =>
    {
        var (random, format, alpha) = state;
        if (format != BitmapFormat.RgbaF16Linear)
        {
            random.NextBytes(pixels);
            if (alpha == BitmapAlpha.PremultipliedLinear)
            {
                // Without any alpha, there is no color either.
                foreach (ref var pixel in MemoryMarshal.Cast<byte, uint>(pixels))
                {
                    pixel = pixel >> 24 == 0 ? 0 : pixel;
                }
            }
            for (var i = 0; i < pixels.Length && alpha == BitmapAlpha.PremultipliedEncoded; i++)
            {
                pixels[i] = Math.Min(pixels[i], pixels[i | 3]);
            }
            return;
        }
        var values = MemoryMarshal.Cast<byte, Half>(pixels);
        for (var i = 0; i < values.Length; i += 4)
        {
            var opacity = random.Next(5) switch { 0 => 0.0, 1 => 1.0, _ => random.NextDouble() };
            for (var channel = 0; channel < 3; channel++)
            {
                values[i + channel] = (Half)((Math.Pow(random.NextDouble(), 3) * 1.4 - 0.1) * (alpha is BitmapAlpha.PremultipliedLinear or BitmapAlpha.PremultipliedEncoded ? opacity : 1));
            }
            values[i + 3] = (Half)opacity;
        }
    });
}
