// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Codecs.WebP;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>The colors of WebP with loss, beside the formulas of libwebp for one pixel.</summary>
[TestClass]
public sealed class Vp8ColorsTests
{
    [TestMethod]
    public void EachBrightness_WithEachDifference()
    {
        const int Width = 256;
        var (y, u, v) = (new byte[Width], new byte[Width / 2 + 2], new byte[Width / 2 + 2]);
        var (expected, actual) = (new byte[Width * 4], new byte[Width * 4]);
        for (var x = 0; x < Width; x++)
        {
            y[x] = (byte)x;
        }

        // Each value of one difference with some of the other, the smallest and the largest among them
        for (var pair = 0; pair < 0x10000; pair++)
        {
            var (first, second) = ((byte)pair, (byte)(pair >> 8));
            if (first % 15 != 0 && second % 15 != 0)
            {
                continue;
            }
            u.AsSpan().Fill(first);
            v.AsSpan().Fill(second);
            for (var x = 0; x < Width; x++)
            {
                WriteColor(expected.AsSpan(x * 4), x, first, second, 255);
            }
            Vp8Colors.Convert(y, u, u, v, v, default, actual);
            Assert.IsTrue(expected.AsSpan().SequenceEqual(actual), $"differences {first} and {second}");
        }
    }

    [TestMethod]
    public void RandomRows_OfEachWidth()
    {
        var random = new Random(1);
        for (var width = 1; width <= 70; width++)
        {
            var roundedWidth = (width + Vp8Colors.BlockWidth - 1) & -Vp8Colors.BlockWidth;
            for (var i = 0; i < 20; i++)
            {
                var y = CreateSamples(roundedWidth);
                var (nearU, farU) = (CreateSamples(roundedWidth / 2 + 2), CreateSamples(roundedWidth / 2 + 2));
                var (nearV, farV) = (CreateSamples(roundedWidth / 2 + 2), CreateSamples(roundedWidth / 2 + 2));
                var alpha = i % 2 == 0 ? CreateSamples(width) : [];
                var expected = new byte[width * 4];
                for (var x = 0; x < width; x++)
                {
                    WriteColor(expected.AsSpan(x * 4), y[x], Enlarge(nearU, farU, x), Enlarge(nearV, farV, x), alpha.Length == 0 ? 255 : alpha[x]);
                }
                var actual = new byte[width * 4];
                Vp8Colors.Convert(y, nearU, farU, nearV, farV, alpha, actual);
                CollectionAssert.AreEqual(expected, actual, $"width {width}, row {i}");
            }
        }

        // Many samples are the smallest or the largest one, because sums overflow there.
        byte[] CreateSamples(int count)
        {
            var samples = new byte[count];
            random.NextBytes(samples);
            foreach (ref var sample in samples.AsSpan())
            {
                sample = random.Next(4) switch { 0 => 0, 1 => 255, _ => sample };
            }
            return samples;
        }

        // The sample i is at i + 1. The even one of the two pixels of a sample is nearer to the sample before.
        static int Enlarge(byte[] near, byte[] far, int x)
        {
            var center = x / 2 + 1;
            var next = x % 2 == 0 ? center - 1 : center + 1;
            return (9 * near[center] + 3 * near[next] + 3 * far[center] + far[next] + 8) >> 4;
        }
    }

    private static void WriteColor(Span<byte> target, int y, int u, int v, int alpha)
    {
        var brightness = 19077 * y >> 8;
        target[0] = ToByte(brightness + (26149 * v >> 8) - 14234);
        target[1] = ToByte(brightness - (6419 * u >> 8) - (13320 * v >> 8) + 8708);
        target[2] = ToByte(brightness + (33050 * u >> 8) - 17685);
        target[3] = (byte)alpha;

        static byte ToByte(int value) => (byte)Math.Clamp(value >> 6, 0, 255);
    }
}
