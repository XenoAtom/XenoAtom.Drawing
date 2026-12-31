using System.Buffers;
using System.Buffers.Binary;
using XenoAtom.Drawing.Codecs.Jpeg;

namespace XenoAtom.Drawing.Tests.Codecs;

[TestClass]
public sealed class JpegTests
{
    [TestMethod]
    public void Colors_OfAllValues()
    {
        // All 2^24 colors against the formula of JFIF with 16 bits behind the point, which is the one of libjpeg.
        var y = Enumerable.Range(0, 256).Select(value => (byte)value).ToArray();
        var (cb, cr) = (new byte[256], new byte[256]);
        var (expected, actual) = (new byte[1024], new byte[1024]);
        for (var blue = 0; blue < 256; blue++)
        {
            for (var red = 0; red < 256; red++)
            {
                for (var i = 0; i < 256; i++)
                {
                    // Permute the two chroma ranges for each Y. Swapping lanes must change the result.
                    cb[i] = (byte)(blue ^ i);
                    cr[i] = (byte)(red ^ (255 - i));
                    WriteExpectedColor(y[i], cb[i], cr[i], expected.AsSpan(i * 4));
                }
                JpegKernels.YCbCrToRgbx(y, cb, cr, actual);
                if (!expected.AsSpan().SequenceEqual(actual))
                {
                    var i = expected.AsSpan().CommonPrefixLength(actual) / 4;
                    Assert.Fail($"Cb {cb[i]}, Cr {cr[i]}, Y {i}");
                }
            }
        }
    }

    private static void WriteExpectedColor(byte y, byte cb, byte cr, Span<byte> pixel)
    {
        var r = (91881 * (cr - 128) + 32768) >> 16;
        var g = (-22554 * (cb - 128) - 46802 * (cr - 128) + 32768) >> 16;
        var b = (116130 * (cb - 128) + 32768) >> 16;
        pixel[0] = (byte)Math.Clamp(y + r, 0, 255);
        pixel[1] = (byte)Math.Clamp(y + g, 0, 255);
        pixel[2] = (byte)Math.Clamp(y + b, 0, 255);
        pixel[3] = 255;
    }

    [TestMethod]
    public void Colors_UnalignedRowsAndTails()
    {
        var random = new Random(2);
        for (var width = 0; width <= 135; width++)
        {
            var y = new byte[width + 1].AsSpan(1);
            var cb = new byte[width + 3].AsSpan(3);
            var cr = new byte[width + 5].AsSpan(5);
            random.NextBytes(y);
            random.NextBytes(cb);
            random.NextBytes(cr);
            var actual = new byte[65 + 4 * width + 64];
            Array.Fill(actual, (byte)77);
            var expected = actual.ToArray();
            for (var x = 0; x < width; x++)
            {
                WriteExpectedColor(y[x], cb[x], cr[x], expected.AsSpan(65 + x * 4));
            }
            JpegKernels.YCbCrToRgbx(y, cb, cr, actual.AsSpan(65, 4 * width));
            CollectionAssert.AreEqual(expected, actual, $"width {width}");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Rows_AreMixedByTheirFormulas(bool repeatEdges)
    {
        var random = new Random(1);
        for (var width = 0; width <= 135; width++)
        {
            // Unaligned rows with one extra sample at each end, either independent or copied as in JpegPlane.
            var near = new byte[width + 3].AsMemory(1);
            var far = new byte[width + 5].AsMemory(3);
            random.NextBytes(near.Span);
            random.NextBytes(far.Span);
            if (repeatEdges && width != 0)
            {
                near.Span[1] = far.Span[1] = 0;
                near.Span[^2] = far.Span[^2] = 255;
                near.Span[0] = far.Span[0] = near.Span[1];
                near.Span[^1] = far.Span[^1] = near.Span[^2];
            }
            int Near(int x) => near.Span[x + 1];
            int Sum(int x) => 3 * Near(x) + far.Span[x + 1];

            Check(2, target => JpegKernels.DoubleWidth(near.Span, target), x => x % 2 == 0 ? (3 * Near(x / 2) + Near(x / 2 - 1) + 1) >> 2 : (3 * Near(x / 2) + Near(x / 2 + 1) + 2) >> 2);
            Check(2, target => JpegKernels.DoubleBoth(near.Span, far.Span, target), x => x % 2 == 0 ? (3 * Sum(x / 2) + Sum(x / 2 - 1) + 8) >> 4 : (3 * Sum(x / 2) + Sum(x / 2 + 1) + 7) >> 4);
            Check(1, target => JpegKernels.DoubleHeight(near.Span, far.Span, true, target), x => (Sum(x) + 1) >> 2);
            Check(1, target => JpegKernels.DoubleHeight(near.Span, far.Span, false, target), x => (Sum(x) + 2) >> 2);
            Check(4, target => JpegKernels.Repeat(near.Span, 4, target), x => Near(x / 4));
            Check(4, target => JpegKernels.RgbToRgbx(near.Span[..width], far.Span[..width], near.Span.Slice(1, width), target[..(4 * width)]),
                x => (x % 4) switch { 0 => near.Span[x / 4], 1 => far.Span[x / 4], 2 => Near(x / 4), _ => 255 });

            void Check(int factor, Kernel kernel, Func<int, int> expected)
            {
                var length = factor * width;
                var target = new byte[65 + length + 64];
                Array.Fill(target, (byte)77);
                kernel(repeatEdges ? target.AsSpan(65, length) : target.AsSpan(65));
                Assert.IsFalse(target.AsSpan(0, 65).ContainsAnyExcept((byte)77), $"before width {width}");
                Assert.IsFalse(target.AsSpan(65 + length).ContainsAnyExcept((byte)77), $"after width {width}");
                for (var x = 0; x < length; x++)
                {
                    Assert.AreEqual(expected(x), target[65 + x], $"width {width}, sample {x}");
                }
            }
        }
    }

    private delegate void Kernel(Span<byte> target);

    [TestMethod]
    public void Rows_RejectShortTargetsBeforeWriting()
    {
        const int Width = 65;
        var row = new byte[Width + 2];
        var target = new byte[4 * Width];
        Array.Fill(target, (byte)77);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => JpegKernels.DoubleWidth(row, target.AsSpan(0, 2 * Width - 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => JpegKernels.DoubleBoth(row, row, target.AsSpan(0, 2 * Width - 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => JpegKernels.DoubleHeight(row, row, true, target.AsSpan(0, Width - 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => JpegKernels.YCbCrToRgbx(row.AsSpan(1, Width), row, row, target.AsSpan(1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => JpegKernels.RgbToRgbx(row.AsSpan(1, Width), row, row, target.AsSpan(1)));
        Assert.IsFalse(target.AsSpan().ContainsAnyExcept((byte)77));
    }

    [TestMethod]
    public void Rows_AllocateNothing()
    {
        const int Width = 127; // Full vectors of each size and a scalar tail.
        var row = new byte[Width + 2];
        var target = new byte[4 * Width];
        Run();
        var before = GC.GetAllocatedBytesForCurrentThread();
        Run();
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);

        void Run()
        {
            JpegKernels.DoubleWidth(row, target);
            JpegKernels.DoubleBoth(row, row, target);
            JpegKernels.DoubleHeight(row, row, true, target);
            JpegKernels.YCbCrToRgbx(row.AsSpan(1, Width), row, row, target);
        }
    }

    [TestMethod]
    public void Ink_IsMultipliedExactly()
    {
        var black = Enumerable.Range(0, 256).Select(value => (byte)value).ToArray();
        var pixels = new byte[1024];
        for (var color = 0; color < 256; color++)
        {
            foreach (var isInverted in new[] { true, false })
            {
                Array.Fill(pixels, (byte)color);
                JpegKernels.MultiplyByBlack(black, isInverted, pixels);
                for (var i = 0; i < 256; i++)
                {
                    var expected = (byte)Math.Round((isInverted ? 255 - color : color) * i / 255.0);
                    Assert.IsTrue(pixels.AsSpan(i * 4, 4).SequenceEqual((byte[])[expected, expected, expected, (byte)color]), $"{color} × {i}");
                }
            }
        }
    }

    [TestMethod]
    public void InverseTransform_IsCloseToTheDefinition()
    {
        var random = new Random(2);
        var (coefficients, factors, samples) = (new short[64], new short[64], new byte[8 * 11]);
        double sum = 0, squares = 0;
        const int count = 3000;
        for (var i = 0; i < count; i++)
        {
            // The coefficients of samples that exist, rounded to multiples of the factors.
            var original = new double[64];
            var (level, contrast) = (random.Next(256), random.Next(1, 200));
            for (var j = 0; j < 64; j++)
            {
                original[j] = Math.Clamp(level + (random.NextDouble() - 0.5) * contrast, 0, 255) - 128;
                factors[j] = (short)random.Next(1, 20);
            }
            var last = 0;
            for (var k = 0; k < 64; k++)
            {
                var j = JpegReader.NaturalOrder[k];
                coefficients[j] = k <= i % 64 ? (short)Math.Round(Transform(original, j) / factors[j]) : (short)0;
                last = coefficients[j] != 0 ? k : last;
            }

            JpegInverseTransform.Transform(coefficients, factors, last, 8, samples, 11);
            for (var y = 0; y < 8; y++)
            {
                for (var x = 0; x < 8; x++)
                {
                    var exact = Math.Clamp(InverseTransform(coefficients, factors, x, y) + 128, 0, 255);
                    var error = samples[y * 11 + x] - exact;
                    Assert.IsLessThan(1.0, Math.Abs(error), $"block {i}, sample {x}, {y}");
                    sum += error;
                    squares += error * error;
                }
            }

            // The shorter ways give the same as the long one.
            var others = new byte[8 * 11];
            JpegInverseTransform.Transform(coefficients, factors, 63, 8, others, 11);
            Assert.IsTrue(samples.AsSpan().SequenceEqual(others), $"block {i}");
        }

        // Rounding alone has a variance of 1/12.
        Assert.IsLessThan(0.01, Math.Abs(sum / (count * 64)));
        Assert.IsLessThan(1 / 12.0 + 0.01, squares / (count * 64));

        static double Cosine(int x, int u) => Math.Cos((2 * x + 1) * u * Math.PI / 16) * (u == 0 ? Math.Sqrt(0.125) : 0.5);

        static double Transform(double[] samples, int index)
        {
            var result = 0.0;
            for (var i = 0; i < 64; i++)
            {
                result += samples[i] * Cosine(i % 8, index % 8) * Cosine(i / 8, index / 8);
            }
            return result;
        }

        static double InverseTransform(short[] coefficients, short[] factors, int x, int y)
        {
            var result = 0.0;
            for (var i = 0; i < 64; i++)
            {
                result += coefficients[i] == 0 ? 0 : coefficients[i] * factors[i] * Cosine(x, i % 8) * Cosine(y, i / 8);
            }
            return result;
        }
    }

    [TestMethod]
    public void InverseTransform_HasTheBitsOfLibjpeg()
    {
        // The factors of the coefficients 0 to 7 for the first four results. The last four have the other sign for the odd ones.
        int[][] constants =
        [
            [8192, 11363, 10703, 9633, 8192, 6437, 4433, 2260],
            [8192, 9633, 4433, -2259, -8192, -11362, -10704, -6436],
            [8192, 6437, -4433, -11362, -8192, 2261, 10704, 9633],
            [8192, 2260, -10703, -6436, 8192, 9633, -4433, -11363],
        ];
        var random = new Random(7);
        var samples = new byte[64];
        for (var i = 0; i < 20_000; i++)
        {
            // Usual sizes, any numbers, and the largest ones with the signs that give the largest sums.
            var (isLow, kind, target) = (i % 2 == 0, i / 2 % 3, random.Next(64));
            var coefficients = new short[64];
            var factors = new short[64];
            for (var j = 0; j < 64; j++)
            {
                var (row, column) = (j / 8, j % 8);
                factors[j] = (short)(kind == 0 ? random.Next(1, 100) : 1);
                if (!isLow || (row < 4 && column < 4))
                {
                    coefficients[j] = kind switch
                    {
                        0 => (short)random.Next(-20, 21),
                        1 => (short)random.Next(short.MinValue, short.MaxValue + 1),
                        _ => Get(target / 8, row) * Get(target % 8, column) > 0 ? short.MaxValue : short.MinValue,
                    };
                }
            }

            JpegInverseTransform.Transform(coefficients, factors, isLow ? 9 : 63, 8, samples, 8);

            var columns = new long[64];
            for (var j = 0; j < 64; j++)
            {
                var sum = 0L;
                for (var k = 0; k < 8; k++)
                {
                    sum += (long)Get(j / 8, k) * (short)(coefficients[k * 8 + j % 8] * factors[k * 8 + j % 8]);
                }
                columns[j] = Math.Clamp((sum + (1 << 10)) >> 11, short.MinValue, short.MaxValue);
            }
            for (var j = 0; j < 64; j++)
            {
                var sum = 0L;
                for (var k = 0; k < 8; k++)
                {
                    sum += Get(j % 8, k) * columns[j / 8 * 8 + k];
                }
                Assert.AreEqual(Math.Clamp(((sum + (1 << 17)) >> 18) + 128, 0, 255), samples[j], $"Block {i}, sample {j}");
            }
        }

        int Get(int result, int coefficient) => result < 4 ? constants[result][coefficient] : constants[7 - result][coefficient] * (coefficient % 2 == 0 ? 1 : -1);
    }

    [TestMethod]
    public void InverseTransformToTwoRows_HasTheBitsOfLibjpeg()
    {
        // Only these coefficients of a row and of a column are used. The second result has the other sign for all but the first one.
        (int Index, int Factor)[] used = [(0, 1 << 15), (1, 29692), (3, -10426), (5, 6967), (7, -5906)];
        var random = new Random(8);
        var samples = new byte[4];
        for (var i = 0; i < 20_000; i++)
        {
            // Usual sizes, any numbers, and only the largest ones.
            var kind = i % 3;
            var coefficients = new short[64];
            var factors = new short[64];
            for (var j = 0; j < 64; j++)
            {
                factors[j] = (short)(kind == 0 ? random.Next(1, 100) : 1);
                coefficients[j] = kind switch
                {
                    0 => (short)random.Next(-20, 21),
                    1 => (short)random.Next(short.MinValue, short.MaxValue + 1),
                    _ => random.Next(2) == 0 ? short.MinValue : short.MaxValue,
                };
            }
            JpegInverseTransform.Transform(coefficients, factors, 63, 2, samples, 2);

            for (var y = 0; y < 2; y++)
            {
                for (var x = 0; x < 2; x++)
                {
                    // As in libjpeg, sums that are too large for 32 bits lose their upper bits.
                    var sum = 0;
                    foreach (var (column, factor) in used)
                    {
                        var value = 0;
                        foreach (var (row, rowFactor) in used)
                        {
                            value += (row > 0 && y == 1 ? -rowFactor : rowFactor) * (short)(coefficients[row * 8 + column] * factors[row * 8 + column]);
                        }
                        var rounded = Math.Clamp((value + (1 << 12)) >> 13, short.MinValue, short.MaxValue);
                        sum += (column > 0 && x == 1 ? -factor : factor) * rounded;
                    }
                    Assert.AreEqual(Math.Clamp(((sum + (1 << 19)) >> 20) + 128, 0, 255), samples[y * 2 + x], $"Block {i}, sample {x}, {y}");
                }
            }
        }
    }

    [TestMethod]
    public void InverseTransform_StaysInItsArea()
    {
        // Any numbers, also those that no encoder writes. The bytes between the rows stay.
        var random = new Random(3);
        var (coefficients, factors) = (new short[64], new short[64]);
        for (var i = 0; i < 2000; i++)
        {
            for (var j = 0; j < 64; j++)
            {
                coefficients[j] = (short)random.Next(-32768, 32768);
                factors[j] = (short)random.Next(-32768, 32768);
            }
            foreach (var size in new[] { 1, 2, 4, 8 })
            {
                var samples = new byte[size * 13];
                Array.Fill(samples, (byte)77);
                JpegInverseTransform.Transform(coefficients, factors, random.Next(64), size, samples.AsSpan(0, (size - 1) * 13 + size), 13);
                for (var j = 0; j < samples.Length; j++)
                {
                    Assert.IsTrue(j % 13 < size || samples[j] == 77);
                }
            }
        }
    }

    [TestMethod]
    public void InverseTransform_RequiresSpaceForEightRows()
    {
        var block = new short[64];
        var samples = new byte[128];
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => JpegInverseTransform.TransformTwo(block, block, block, 9, 10, samples, 15));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => JpegInverseTransform.Transform(block, block, 9, 8, samples, 7));
        Assert.ThrowsExactly<ArgumentException>(() => JpegInverseTransform.TransformTwo(block, block, block, 0, 10, samples.AsSpan(0, 127), 16));

        // Seven strides would wrap back into the span if the length were checked in 32 bits.
        const int stride = (int)((1L << 32) / 7 + 1);
        Assert.ThrowsExactly<ArgumentException>(() => JpegInverseTransform.TransformTwo(block, block, block, 9, 10, samples, stride));
        Assert.ThrowsExactly<ArgumentException>(() => JpegInverseTransform.Transform(block, block, 10, 8, samples, stride));
    }

    [TestMethod]
    public void InverseTransformTwo_MatchesSingleAndStaysInItsArea()
    {
        var random = new Random(19);
        var (first, second, factors) = (new short[64], new short[64], new short[64]);
        ReadOnlySpan<int> indices = [0, 9, 10, 63];
        ReadOnlySpan<int> strides = [16, 17, 23, 64];
        for (var i = 0; i < 4000; i++)
        {
            var kind = i % 3;
            var lastFirst = indices[i % 4];
            var lastSecond = indices[i / 4 % 4];
            for (var j = 0; j < 64; j++)
            {
                factors[j] = kind switch
                {
                    0 => (short)random.Next(1, 100),
                    1 => (short)random.Next(short.MinValue, short.MaxValue + 1),
                    _ => 1,
                };
            }
            Fill(first, lastFirst);
            Fill(second, lastSecond);

            // Exactly enough space from an unaligned start, with guards before and after the slice.
            var stride = strides[i / 16 % 4];
            var length = 7 * stride + 16;
            var expected = new byte[1 + length + 16];
            var actual = new byte[expected.Length];
            Array.Fill(expected, (byte)77);
            Array.Fill(actual, (byte)77);
            JpegInverseTransform.Transform(first, factors, lastFirst, 8, expected.AsSpan(1, length - 8), stride);
            JpegInverseTransform.Transform(second, factors, lastSecond, 8, expected.AsSpan(9, length - 8), stride);
            JpegInverseTransform.TransformTwo(first, second, factors, lastFirst, lastSecond, actual.AsSpan(1, length), stride);
            CollectionAssert.AreEqual(expected, actual, $"pair {i}, stride {stride}, last ({lastFirst}, {lastSecond})");

            void Fill(short[] block, int last)
            {
                Array.Clear(block);
                // FindLast in a multi-scan file returns 9 for the whole upper left quarter.
                var count = last == 9 ? 16 : last + 1;
                for (var k = 0; k < count; k++)
                {
                    var j = last == 9 ? k / 4 * 8 + k % 4 : JpegReader.NaturalOrder[k];
                    block[j] = kind switch
                    {
                        0 => (short)random.Next(-20, 21),
                        1 => (short)random.Next(short.MinValue, short.MaxValue + 1),
                        _ => random.Next(2) == 0 ? short.MinValue : short.MaxValue,
                    };
                }
            }
        }
    }

    [TestMethod]
    public void ThreeBlocksPerUnit_MatchSeparateScansWithAnOddWidth()
    {
        // Five visible Y blocks in two units of three. Separate scans omit the sixth block.
        var data = TestFiles.Read("Jpeg", "411.jpg");
        var frame = data.AsSpan().IndexOf((byte[])[0xFF, 0xC0]);
        var scan = data.AsSpan().IndexOf((byte[])[0xFF, 0xDA]);
        data[frame + 6] = 8;
        data[frame + 8] = 39;
        data[frame + 11] = 0x31;
        var header = data.AsSpan(0, scan);
        byte[] interleaved = [.. header, .. data.AsSpan(scan, 14), .. WriteBlocks(true), 0xFF, 0xD9];
        // Two neutral blocks per chroma scan: the standard DC zero and end-of-block codes are both 00.
        byte[] separate = [.. header,
            0xFF, 0xDA, 0, 8, 1, 1, 0, 0, 63, 0, .. WriteBlocks(false),
            0xFF, 0xDA, 0, 8, 1, 2, 0x11, 0, 63, 0, 0,
            0xFF, 0xDA, 0, 8, 1, 3, 0x11, 0, 63, 0, 0,
            0xFF, 0xD9];
        TestImages.AssertEqual(Bitmap.Decode(separate), Bitmap.Decode(interleaved));

        static byte[] WriteBlocks(bool interleaved)
        {
            var buffer = new ArrayBufferWriter<byte>();
            var bits = new JpegBitWriter(buffer);
            var y = JpegStandardTables.Luminance;
            var chroma = JpegStandardTables.Chrominance;
            var block = new short[64];
            int previous = 0, neutral = 0;
            // Each scratch block must lose the coefficient at index 24 or 32 before its next use.
            ReadOnlySpan<int> indices = [24, 32, 1, 1, 1, 0];
            for (var i = 0; i < (interleaved ? 6 : 5); i++)
            {
                block[indices[i]] = (short)(5 + i);
                bits.WriteBlock(block, ref previous, y.DcCodes, y.AcCodes);
                Array.Clear(block);
                if (interleaved && i % 3 == 2)
                {
                    bits.WriteBlock(block, ref neutral, chroma.DcCodes, chroma.AcCodes);
                    bits.WriteBlock(block, ref neutral, chroma.DcCodes, chroma.AcCodes);
                }
            }
            bits.Complete();
            return buffer.WrittenSpan.ToArray();
        }
    }

    [TestMethod]
    public void Info_IsReadFromTheHeader()
    {
        foreach (var (name, isGray) in new[] { ("420.jpg", false), ("gray.jpg", true), ("progressive-420.jpg", false), ("cmyk.jpg", false) })
        {
            var data = TestFiles.Read("Jpeg", name);
            var info = BitmapInfo.Read(data);
            Assert.AreSame(BitmapCodecs.Jpeg, info.Codec, name);
            Assert.AreEqual(new Size32(123, 85), info.Size, name);
            Assert.AreEqual(BitmapOrientation.Normal, info.Orientation, name);
            Assert.AreEqual(isGray, info.IsGray, name);
            Assert.AreEqual(8, info.BitsPerColor, name);
            Assert.IsFalse(info.HasAlpha, name);
        }
    }

    [TestMethod]
    public void Formats_OfTheBitmap()
    {
        var color = TestFiles.Read("Jpeg", "420.jpg");
        var gray = TestFiles.Read("Jpeg", "gray.jpg");
        var rgba = Bitmap.Decode(color);
        var bgra = Bitmap.Decode(color, new BitmapDecodeOptions { Format = BitmapFormat.Bgra8Srgb });
        var rgb10 = Bitmap.Decode(color, new BitmapDecodeOptions { Format = BitmapFormat.Rgb10Srgb });
        var gray8 = Bitmap.Decode(gray, new BitmapDecodeOptions { Format = BitmapFormat.Gray8Srgb });
        var grayRgba = Bitmap.Decode(gray);
        for (var y = 0; y < rgba.Height; y++)
        {
            for (var x = 0; x < rgba.Width; x++)
            {
                var pixel = rgba.GetRow(y).Slice(x * 4, 4);
                Assert.IsTrue(bgra.GetRow(y).Slice(x * 4, 4).SequenceEqual((byte[])[pixel[2], pixel[1], pixel[0], 255]));
                var bits = BinaryPrimitives.ReadUInt32LittleEndian(rgb10.GetRow(y)[(x * 4)..]);
                Assert.AreEqual((uint)Math.Round(pixel[0] * 1023 / 255.0) | (uint)Math.Round(pixel[1] * 1023 / 255.0) << 10 | (uint)Math.Round(pixel[2] * 1023 / 255.0) << 20 | 3u << 30, bits);
                var sample = gray8.GetRow(y)[x];
                Assert.IsTrue(grayRgba.GetRow(y).Slice(x * 4, 4).SequenceEqual((byte[])[sample, sample, sample, 255]));
            }
        }
    }

    [TestMethod]
    public void MinSize_ChoosesTheScale()
    {
        // 123 × 85 pixels, or 62 × 43, 31 × 22 and 16 × 11.
        var data = TestFiles.Read("Jpeg", "420.jpg");
        foreach (var (minimum, expected) in new[]
        {
            (new Size32(1, 1), new Size32(16, 11)), (new(16, 11), new(16, 11)), (new(17, 0), new(31, 22)), (new(0, 12), new(31, 22)), (new(31, 22), new(31, 22)),
            (new(32, 22), new(62, 43)), (new(62, 43), new(62, 43)), (new(62, 44), new(123, 85)), (new(0, 0), new(123, 85)), (new(1000, 1), new(123, 85)),
        })
        {
            Assert.AreEqual(expected, Bitmap.Decode(data, new BitmapDecodeOptions { MinSize = minimum }).Size, minimum.ToString());
        }

        // The size is the one of the upright image.
        var turned = InsertExif(data, BitmapOrientation.Rotate90);
        Assert.AreEqual(new Size32(22, 31), Bitmap.Decode(turned, new BitmapDecodeOptions { MinSize = new(17, 0) }).Size);
        Assert.AreEqual(new Size32(11, 16), Bitmap.Decode(turned, new BitmapDecodeOptions { MinSize = new(0, 16) }).Size);
        Assert.AreEqual(new Size32(31, 22), Bitmap.Decode(turned, new BitmapDecodeOptions { MinSize = new(17, 0), IgnoreOrientation = true }).Size);
    }

    [TestMethod]
    [DataRow("422.jpg", 0, 123, 85)]
    [DataRow("progressive-420.jpg", 1, 16, 11)]
    [DataRow("progressive-420.jpg", 12, 31, 22)]
    [DataRow("progressive-420.jpg", 23, 62, 43)]
    public void Orientation_ComesFromExif(string name, int minimum, int width, int height)
    {
        var data = TestFiles.Read("Jpeg", name);
        var options = new BitmapDecodeOptions { MinSize = new(minimum, minimum) };
        var stored = Bitmap.Decode(data, options);
        Assert.AreEqual(new Size32(width, height), stored.Size);
        foreach (var orientation in Enum.GetValues<BitmapOrientation>())
        {
            var file = InsertExif(data, orientation);
            var info = BitmapInfo.Read(file);
            Assert.AreEqual(orientation, info.Orientation);
            var swapsAxes = (int)orientation >= 5;
            Assert.AreEqual(new Size32(123, 85), info.StoredSize);
            Assert.AreEqual(swapsAxes ? new Size32(85, 123) : info.StoredSize, info.Size);
            var bitmap = Bitmap.Decode(file, options);
            Assert.AreEqual(swapsAxes ? new Size32(height, width) : stored.Size, bitmap.Size);
            for (var y = 0; y < stored.Height; y++)
            {
                for (var x = 0; x < stored.Width; x++)
                {
                    var (toX, toY) = TestImages.Turn(orientation, x, y, stored.Size);
                    Assert.IsTrue(stored.GetRow(y).Slice(x * 4, 4).SequenceEqual(bitmap.GetRow(toY).Slice(toX * 4, 4)), $"{orientation}: {x}, {y}");
                }
            }
        }
    }

    [TestMethod]
    public void EveryPrefix_IsRefused()
    {
        foreach (var name in new[] { "420.jpg", "422-restart-rows.jpg", "planar-420.jpg", "progressive-steps.jpg", "size-1x1-2x2.jpg" })
        {
            var data = TestFiles.Read("Jpeg", name);
            var whole = Bitmap.Decode(data);
            var scan = data.AsSpan().IndexOf((byte[])[0xFF, 0xDA]);
            var pixels = scan + 2 + BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(scan + 2));
            for (var length = 0; length < data.Length; length++)
            {
                if (length >= 3)
                {
                    Assert.AreEqual(length >= pixels, BitmapCodecs.Jpeg.TryReadInfo(data.AsSpan(0, length), out _), $"{name}, {length} bytes");
                }

                // The mark of the end is not needed when the pixels are complete. The last byte can have nothing but bits that fill it up.
                if (length >= data.Length - 4)
                {
                    try
                    {
                        TestImages.AssertEqual(whole, Bitmap.Decode(data.AsSpan(0, length)), $"{name}, {length} bytes");
                        continue;
                    }
                    catch (BitmapDecodeException) when (length < data.Length - 2)
                    {
                    }
                }
                var exception = Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(data.AsSpan(0, length)), $"{name}, {length} bytes");
                Assert.AreEqual(length < 3 ? BitmapDecodeError.UnknownFormat : BitmapDecodeError.Damaged, exception.Error);
            }
        }
    }

    [TestMethod]
    public void BytesBetweenSegments_AreSkipped()
    {
        var data = TestFiles.Read("Jpeg", "420.jpg");
        var bitmap = Bitmap.Decode(data);
        TestImages.AssertEqual(bitmap, Bitmap.Decode((byte[])[.. data, 1, 2, 3]));
        TestImages.AssertEqual(bitmap, Bitmap.Decode((byte[])[0xFF, 0xD8, 0xFF, 0xFF, 0xFF, .. data.AsSpan(3)]));
        TestImages.AssertEqual(bitmap, Bitmap.Decode((byte[])[.. data.AsSpan(0, 2), 0xFF, 0xFE, 0, 4, 65, 66, 1, 2, .. data.AsSpan(2)]));
    }

    [TestMethod]
    public void BitReader_MissingCodesKeepTheUnreadBits()
    {
        var table = Codes(1, 0);
        var block = new short[64];
        var dc = 0;
        byte[] data = [0x81, 2, 3, 4, 5, 6, 7, 8];
        var reader = new JpegBitReader(data, 0);
        Assert.IsFalse(reader.ReadDcFirst(ref block[0], ref dc, table, 0));
        Check(reader, 0x81, 0);

        reader = new JpegBitReader(data, 0);
        Assert.AreEqual(-1, reader.ReadBlock(block, ref dc, table, table));
        Check(reader, 0x81, 0);

        reader = new JpegBitReader(data, 0);
        Assert.IsFalse(reader.ReadAcFirst(block, table, 1, 64, 0));
        Check(reader, 0x81, 0);

        data[0] = 0x41; // A valid DC code, then a missing AC code.
        reader = new JpegBitReader(data, 0);
        Assert.AreEqual(-1, reader.ReadBlock(block, ref dc, table, table));
        Check(reader, 0x82, 1);

        static void Check(JpegBitReader reader, int next, int consumed)
        {
            Assert.IsTrue(reader.IsAtEndOfData);
            Assert.IsFalse(reader.IsExhausted);
            var state = reader.Save();
            Assert.AreEqual(state.Position * 8 - consumed, state.Count);
            Assert.AreEqual(next, (int)(state.Bits >> 56));
        }
    }

    [TestMethod]
    public void BitReader_EndCheckDoesNotOverflow()
    {
        // Check the position after the last byte of a maximum-length span without allocating one.
        var reader = new JpegBitReader([], int.MaxValue);
        Assert.IsTrue(reader.IsAtEndOfData);
    }

    [TestMethod]
    public void BitReader_LongCodesRefillBeforeTheirNumbers()
    {
        var block = new short[64];
        var dc = 0;
        var zero = Codes(1, 0);
        var reader = new JpegBitReader([0x92, 0x34], new JpegBitReader.State(0, 0, 16));
        Assert.AreEqual(0, reader.ReadBlock(block, ref dc, Codes(16, 15), zero));
        Assert.AreEqual(0x491A, dc);
        Assert.IsFalse(reader.IsExhausted);
        Assert.AreEqual(0, reader.Save().Count);
        Array.Clear(block);
        Assert.AreEqual(0, reader.ReadBlock(block, ref dc, zero, zero));
        Assert.IsTrue(reader.IsExhausted);

        // A 16-bit AC code, a negative 15-bit number and a 16-bit EOB. One bit is left.
        var ac = Codes(16, 15, 0);
        Array.Clear(block);
        reader = new JpegBitReader([0x7F, 0xFE, 0, 3], new JpegBitReader.State(0, 0, 17));
        Assert.AreEqual(1, reader.ReadBlock(block, ref dc, zero, ac));
        Assert.AreEqual((short)-16384, block[1]);
        Assert.AreEqual(new JpegBitReader.State(4, 1UL << 63, 1), reader.Save());

        Array.Clear(block);
        reader = new JpegBitReader([0x7F, 0xFE, 0, 3], new JpegBitReader.State(0, 0, 16));
        Assert.IsTrue(reader.ReadAcFirst(block, ac, 1, 64, 0));
        Assert.AreEqual((short)-16384, block[1]);
        Assert.AreEqual(new JpegBitReader.State(4, 1UL << 63, 1), reader.Save());
    }

    [TestMethod]
    public void BitReader_AllAcSymbolsConsumeExactlyTheirBits()
    {
        var zero = Codes(1, 0);
        var block = new short[64];
        var dc = 0;
        for (var length = 1; length <= 16; length++)
        {
            for (var symbol = 0; symbol <= 255; symbol++)
            {
                // DC 0, then code 0 with all number bits zero. After a number or ZRL comes code 1 (EOB).
                var size = symbol & 15;
                var hasEob = size != 0 || symbol == 0xF0;
                var count = 1 + length + size + (hasEob ? length : 0);
                var bits = hasEob ? 1UL << (64 - count) : 0;
                var reader = new JpegBitReader([], new JpegBitReader.State(0, bits, count));
                var last = size == 0 ? 0 : 1 + (symbol >> 4);
                Array.Clear(block);
                Assert.AreEqual(last, reader.ReadBlock(block, ref dc, zero, Codes(length, (byte)symbol, 0)));
                Assert.AreEqual((short)(1 - (1 << size)), block[JpegReader.NaturalOrder[last]]);
                Assert.IsFalse(reader.IsExhausted);
                Assert.AreEqual(0, reader.Save().Count);
            }
        }
    }

    [TestMethod]
    public void BitReader_ProgressiveRunRefillsBeforeItsExtraBits()
    {
        var block = new short[64];
        var reader = new JpegBitReader([0x80, 0x05], new JpegBitReader.State(0, 0, 16));
        var run = Codes(16, 0xE0);
        var one = Codes(1, 1);
        Assert.IsTrue(reader.ReadAcFirst(block, run, 1, 2, 0));
        // The 14 extra bits are 0x2001. The last two bits (01) are the next coefficient.
        for (var i = 1; i < 0x4000 + 0x2001; i++)
        {
            Assert.IsTrue(reader.ReadAcFirst(block, one, 1, 2, 0));
        }
        Assert.AreEqual((short)0, block[1]);
        Assert.IsTrue(reader.ReadAcFirst(block, one, 1, 2, 0));
        Assert.AreEqual((short)1, block[1]);
        Assert.IsFalse(reader.IsExhausted);
    }

    [TestMethod]
    public void BitReader_SeesMarkersAndStuffedBytesInEveryLane()
    {
        // With no codes the reader fills once without consuming anything.
        var empty = Codes(1);
        var block = new short[64];
        for (var lane = 0; lane < 8; lane++)
        {
            foreach (var next in new byte[] { 0xFF, 0xFE, 0x00 })
            {
                var data = new byte[10];
                data.AsSpan().Fill(0xFF);
                data.AsSpan(0, lane).Fill(0xFE);
                data[lane + 1] = next;
                var reader = new JpegBitReader(data, 0);
                Assert.IsFalse(reader.ReadAcFirst(block, empty, 1, 64, 0));
                var expected = new byte[8];
                data.AsSpan(0, lane).CopyTo(expected);
                if (next == 0)
                {
                    expected[lane] = 0xFF;
                }
                var count = (lane + (next == 0 ? 1 : 0)) * 8;
                var position = lane + (next == 0 ? 2 : 0);
                Assert.AreEqual(new JpegBitReader.State(position, BinaryPrimitives.ReadUInt64BigEndian(expected), count), reader.Save());
            }
        }
    }

    private static JpegHuffmanTable Codes(int length, params ReadOnlySpan<byte> symbols)
    {
        var counts = new byte[16];
        counts[length - 1] = (byte)symbols.Length;
        return JpegHuffmanTable.TryCreate(counts, symbols) ?? throw new AssertFailedException();
    }

    [TestMethod]
    public void Restarts_AreChecked()
    {
        var data = TestFiles.Read("Jpeg", "420-restart-units.jpg");
        var first = data.AsSpan().IndexOf((byte[])[0xFF, 0xD0]);
        var second = data.AsSpan().IndexOf((byte[])[0xFF, 0xD1]);
        Assert.IsGreaterThan(first, second);

        // A mark with a wrong number, one that is missing, and a part that is missing.
        var wrong = data.ToArray();
        wrong[first + 1] = 0xD1;
        AssertDamaged(wrong);
        AssertDamaged([.. data.AsSpan(0, first), .. data.AsSpan(first + 2)]);
        AssertDamaged([.. data.AsSpan(0, first), .. data.AsSpan(second)]);
        AssertDamaged([.. data.AsSpan(0, first + 5), .. data.AsSpan(second)]);
    }

    [TestMethod]
    public void OtherKinds_AreNotSupported()
    {
        var data = TestFiles.Read("Jpeg", "420.jpg");
        var frame = data.AsSpan().IndexOf((byte[])[0xFF, 0xC0]);
        foreach (var marker in new byte[] { 0xC3, 0xC5, 0xC6, 0xC7, 0xC9, 0xCA, 0xCB, 0xCD, 0xCE, 0xCF })
        {
            AssertError(BitmapDecodeError.Unsupported, Change(1, marker));
        }
        AssertError(BitmapDecodeError.Unsupported, Change(4, 12));
        AssertError(BitmapDecodeError.Unsupported, Change(5, 0, 0));
        AssertError(BitmapDecodeError.Unsupported, Change(11, 0x32, 0, 2, 0x21));
        AssertDamaged(Change(7, 0, 0));
        AssertDamaged(Change(11, 0x52));
        AssertDamaged(Change(11, 0x20));
        AssertDamaged(Change(12, 4));
        AssertDamaged(Change(12, 3));

        byte[] Change(int offset, params ReadOnlySpan<byte> bytes)
        {
            var changed = data.ToArray();
            bytes.CopyTo(changed.AsSpan(frame + offset));
            return changed;
        }
    }

    [TestMethod]
    public void Scans_HaveToFitTogether()
    {
        // The same scan twice, a scan that is missing, and one that comes before those that it needs.
        var data = TestFiles.Read("Jpeg", "progressive-steps.jpg");
        var scans = GetScans(data);
        Assert.HasCount(17, scans);
        TestImages.AssertEqual(Bitmap.Decode(data), Bitmap.Decode(Join(scans)));
        AssertDamaged(Join([.. scans[..5], scans[4], .. scans[5..]]));
        AssertDamaged(Join([.. scans[..7], .. scans[8..]]));
        AssertDamaged(Join([scans[0], .. scans[2..]]));

        // An image can end before its last details, but not without the average of each block, or without a mark of its end.
        Assert.AreEqual(new Size32(123, 85), Bitmap.Decode(Join([.. scans[..8], scans[^1][^2..]])).Size);
        AssertDamaged(Join(scans[..8]));
        AssertDamaged(Join([scans[0], scans[^1][^2..]]));

        static byte[] Join(byte[][] parts) => parts.SelectMany(part => part).ToArray();
    }

    // The part before the first scan, and then each scan with its tables.
    internal static byte[][] GetScans(byte[] data)
    {
        var parts = new List<byte[]>();
        var start = 0;
        var position = 2;
        while (position < data.Length)
        {
            var marker = data[position + 1];
            if (marker == 0xD9)
            {
                break;
            }
            var next = position + 2 + BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(position + 2));
            if (marker == 0xDA)
            {
                // A mark of a new start belongs to the scan.
                while (data[next] != 0xFF || data[next + 1] is 0 or >= 0xD0 and <= 0xD7)
                {
                    next++;
                }
            }
            if (marker is 0xDA or 0xC2)
            {
                parts.Add(data[start..next]);
                start = next;
            }
            position = next;
        }
        parts[^1] = [.. parts[^1], .. data[start..]];
        return [.. parts];
    }

    [TestMethod]
    public void SmallFiles_CannotAskForMuchMemory()
    {
        foreach (var name in new[] { "420.jpg", "progressive-420.jpg" })
        {
            var data = TestFiles.Read("Jpeg", name);
            var frame = data.AsSpan().IndexOf((byte[])(name[0] == 'p' ? [0xFF, 0xC2] : [0xFF, 0xC0]));
            BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(frame + 5), 0x4000_4000);
            AssertError(BitmapDecodeError.LimitExceeded, data);
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            var exception = Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(data, new BitmapDecodeOptions { MaxWidth = 100_000, MaxHeight = 100_000, MaxBytes = long.MaxValue }));
            Assert.AreEqual(BitmapDecodeError.Damaged, exception.Error, name);
            Assert.IsLessThan(200_000, GC.GetAllocatedBytesForCurrentThread() - allocated, name);
        }

        // The coefficients of a progressive file count.
        var progressive = TestFiles.Read("Jpeg", "progressive-420.jpg");
        const int memory = 123 * 85 * 4 + 123 * 48 + (16 * 12 + 2 * 8 * 6) * 64 * 2;
        Assert.AreEqual(new Size32(123, 85), Bitmap.Decode(progressive, new BitmapDecodeOptions { MaxBytes = memory }).Size);
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(progressive, new BitmapDecodeOptions { MaxBytes = memory - 1 })).Error);
    }

    [TestMethod]
    public void Decode_CanBeStopped()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        foreach (var name in new[] { "420.jpg", "progressive-420.jpg" })
        {
            var data = TestFiles.Read("Jpeg", name);
            Assert.ThrowsExactly<OperationCanceledException>(() => BitmapCodecs.Jpeg.Decode(data, BitmapDecodeOptions.Default, source.Token), name);
        }
    }

    private static void AssertDamaged(byte[] data) => AssertError(BitmapDecodeError.Damaged, data);

    private static void AssertError(BitmapDecodeError error, byte[] data)
    {
        var exception = Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(data));
        Assert.AreEqual(error, exception.Error, exception.Message);
    }

    internal static byte[] InsertExif(byte[] data, BitmapOrientation orientation)
    {
        var exif = PngTests.CreateExif((ushort)orientation, isLittleEndian: false);
        var length = (ushort)(8 + exif.Length);
        return [0xFF, 0xD8, 0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. "Exif\0\0"u8, .. exif, .. data.AsSpan(2)];
    }
}
