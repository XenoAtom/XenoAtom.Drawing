using System.Runtime.InteropServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Tests.Bitmaps;

/// <summary>Loops over many pixels against the same written for one pixel. The CI runs these tests with vectors and without.</summary>
[TestClass]
public sealed class PixelKernelTests
{
    // Every loop (including Vector512 paths up to 64 pixels per step) meets multiple iterations and every tail length.
    private const int MaxCount = 135;

    private delegate void Kernel(ReadOnlySpan<byte> source, Span<byte> destination);

    private static void Check(string name, int sourceSize, int resultSize, Kernel kernel, Func<byte[], byte[]> pixel)
    {
        var random = new Random(1);
        for (var count = 0; count <= MaxCount; count++)
        {
            var source = new byte[count * sourceSize];
            random.NextBytes(source);
            var result = new byte[count * resultSize + 32];
            Array.Fill(result, (byte)0xAB);
            kernel(source, result);
            for (var i = 0; i < count; i++)
            {
                CollectionAssert.AreEqual(pixel(source[(i * sourceSize)..((i + 1) * sourceSize)]), result[(i * resultSize)..((i + 1) * resultSize)], $"{name}: {i} of {count}");
            }

            // The space after the result stays as it is.
            Assert.IsFalse(result.AsSpan(count * resultSize).ContainsAnyExcept((byte)0xAB), $"{name}: {count}");

            // And a result that is too short is refused, not overwritten.
            if (count > 0)
            {
                Assert.Throws<ArgumentException>(() => kernel(source, new byte[count * resultSize - 1]), $"{name}: {count}");
            }
        }
    }

    [TestMethod]
    public void TheLastPixel_UsesTheSameRoundingAsFourAtATime()
    {
        var row = new byte[256 * 4];
        var result = new byte[row.Length];
        var single = new byte[4];
        const BitmapAlpha product = BitmapAlpha.PremultipliedEncoded;
        foreach (var (input, output) in new[] { (BitmapAlpha.Straight, product), (product, BitmapAlpha.Straight), (product, product) })
        {
            for (var a = 0; a <= 255; a++)
            {
                for (var i = 0; i < 256; i++)
                {
                    row[4 * i] = (byte)i;
                    row[4 * i + 1] = (byte)(255 - i);
                    row[4 * i + 2] = (byte)(i ^ 87);
                    row[4 * i + 3] = (byte)a;
                }
                PixelKernels.ConvertProducts(row, result, input, output);
                for (var i = 0; i < row.Length; i += 4)
                {
                    PixelKernels.ConvertProducts(row.AsSpan(i, 4), single, input, output);
                    Assert.IsTrue(result.AsSpan(i, 4).SequenceEqual(single));
                }
            }
        }
    }

    [TestMethod]
    public void Conversions_OfManyPixels()
    {
        Check("swap", 4, 4, PixelKernels.SwapRedBlue, p => [p[2], p[1], p[0], p[3]]);
        Check("gray", 1, 4, PixelKernels.Gray8ToRgba8, p => [p[0], p[0], p[0], 255]);
        Check("gray and alpha", 2, 4, PixelKernels.GrayAlpha8ToRgba8, p => [p[0], p[0], p[0], p[1]]);
        Check("add alpha", 3, 4, PixelKernels.Rgb8ToRgba8, p => [p[0], p[1], p[2], 255]);
        Check("drop alpha", 4, 3, (source, result) => PixelKernels.Rgba8ToRgb8(source, result, isRedFirst: true), p => [p[0], p[1], p[2]]);
        Check("drop alpha and swap", 4, 3, (source, result) => PixelKernels.Rgba8ToRgb8(source, result, isRedFirst: false), p => [p[2], p[1], p[0]]);
        Check("16 to 8 bits", 2, 1, (source, result) => PixelKernels.Narrow16To8(MemoryMarshal.Cast<byte, ushort>(source), result),
            p => [(byte)Math.Round(MemoryMarshal.Read<ushort>(p) / 257.0)]);
        Check("8 to 10 bits", 4, 4, PixelKernels.Rgba8ToRgb10, p => Pack(p[0] / 255.0, p[1] / 255.0, p[2] / 255.0));
        Check("16 to 10 bits", 8, 4, (source, result) => PixelKernels.Color16ToRgb10(MemoryMarshal.Cast<byte, ushort>(source), 4, result), Pack16);
        Check("16 to 10 bits, no alpha", 6, 4, (source, result) => PixelKernels.Color16ToRgb10(MemoryMarshal.Cast<byte, ushort>(source), 3, result), Pack16);

        static byte[] Pack16(byte[] p)
        {
            var samples = MemoryMarshal.Cast<byte, ushort>(p);
            return Pack(samples[0] / 65535.0, samples[1] / 65535.0, samples[2] / 65535.0);
        }

        static byte[] Pack(double red, double green, double blue)
            => BitConverter.GetBytes(0xC0000000 | (uint)Math.Round(red * 1023) | (uint)Math.Round(green * 1023) << 10 | (uint)Math.Round(blue * 1023) << 20);
    }

    [TestMethod]
    public void Narrow_RoundsAllNumbers()
    {
        var all = Enumerable.Range(0, 65536).Select(i => (ushort)i).ToArray();
        var result = new byte[65536];
        PixelKernels.Narrow16To8(all, result);
        CollectionAssert.AreEqual(all.Select(value => (byte)Math.Round(value * 255 / 65535.0)).ToArray(), result);
        CollectionAssert.AreEqual(all.Select(PixelKernels.Narrow).ToArray(), result);
    }

    [TestMethod]
    public void SwapRedBlueAndFillAlpha_ChangeOnlyTheirChannelsInPlace()
    {
        var random = new Random(2);
        for (var count = 0; count <= MaxCount; count++)
        {
            var buffer = new byte[count * 4 + 2];
            random.NextBytes(buffer);
            var expected = (byte[])buffer.Clone();
            var row = buffer.AsSpan(1, count * 4);
            for (var i = 1; i < buffer.Length - 1; i += 4)
            {
                (expected[i], expected[i + 2]) = (expected[i + 2], expected[i]);
            }
            PixelKernels.SwapRedBlue(row, row);
            CollectionAssert.AreEqual(expected, buffer, $"swap: {count}");

            for (var i = 4; i < buffer.Length - 1; i += 4)
            {
                expected[i] = 255;
            }
            PixelKernels.FillAlpha(row, BitmapFormat.Rgba8Srgb);
            CollectionAssert.AreEqual(expected, buffer, $"alpha: {count}");
        }
    }

    [TestMethod]
    public void IsOpaque_FindsEachPixel()
    {
        for (var count = 1; count <= MaxCount; count++)
        {
            var pixels = new byte[count * 4];
            PixelKernels.FillAlpha(pixels, BitmapFormat.Rgba8Srgb);
            Assert.IsTrue(PixelKernels.IsOpaque8(pixels));
            for (var i = 0; i < count; i++)
            {
                pixels[i * 4 + 3] = 254;
                Assert.IsFalse(PixelKernels.IsOpaque8(pixels), $"{i} of {count}");
                pixels[i * 4 + 3] = 255;
            }
        }
    }
}
