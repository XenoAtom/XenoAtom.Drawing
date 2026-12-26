using System.Buffers.Binary;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Codecs;
using XenoAtom.Drawing.Codecs.Png;
using XenoAtom.Drawing.Tests.Colors;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>
/// All files of PngSuite. The file samples.txt has what libpng decodes from them, without any conversion of colors. It was made with the program
/// png-samples.c beside it.
/// </summary>
[TestClass]
public sealed class PngSuiteTests
{
    private static readonly string[] s_lines = File.ReadAllLines(TestFiles.GetPath("PngSuite", "samples.txt"));

    [TestMethod]
    public void Samples_AreThoseOfLibpng()
    {
        Assert.HasCount(176, s_lines);
        foreach (var line in s_lines.Where(line => !line.EndsWith("refused", StringComparison.Ordinal)))
        {
            var fields = line.Split(' ');
            var data = TestFiles.Read("PngSuite", fields[0]);
            var header = PngHeader.Read(data);
            var sink = ReadSamples(data, header);
            Assert.AreEqual($"{fields[1]} {fields[2]} {fields[3]} {fields[4]}", $"{header.Size.Width} {header.Size.Height} {sink.Layout.Channels} {(sink.Layout.Is16Bit ? 16 : 8)}", fields[0]);
            Assert.AreEqual(fields[5], TestFiles.Hash(sink.Samples), fields[0]);
            Assert.AreEqual(header.Size.Height, sink.RowCount, fields[0]);
        }
    }

    [TestMethod]
    public void DamagedFiles_AreRefused()
    {
        var refused = s_lines.Where(line => line.EndsWith("refused", StringComparison.Ordinal)).Select(line => line.Split(' ')[0]).ToArray();
        Assert.HasCount(14, refused);
        foreach (var name in refused)
        {
            var data = TestFiles.Read("PngSuite", name);

            // The files whose names start with xs have a wrong signature, and so have the two with changed ends of lines.
            var isUnknown = name.StartsWith("xs", StringComparison.Ordinal) || name is "xcrn0g04.png" or "xlfn0g04.png";
            var exception = Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(data), name);
            Assert.AreEqual(isUnknown ? BitmapDecodeError.UnknownFormat : BitmapDecodeError.Damaged, exception.Error, $"{name}: {exception.Message}");
        }
    }

    [TestMethod]
    public void Bitmaps_HaveTheColorsOfTheSamples()
    {
        var (plainCount, convertedCount) = (0, 0);
        foreach (var line in s_lines.Where(line => !line.EndsWith("refused", StringComparison.Ordinal)))
        {
            var name = line.Split(' ')[0];
            var data = TestFiles.Read("PngSuite", name);
            var header = PngHeader.Read(data);
            var sink = ReadSamples(data, header);

            var options = new BitmapDecodeOptions { IgnoreOrientation = true };
            var bitmap = Bitmap.Decode(data, options);
            var expected = GetRgba8(sink);
            Assert.AreEqual(header.Size, bitmap.Size, name);
            if (GetGamma(data) is { } gamma)
            {
                // The file says what its numbers mean. No file has other primaries than sRGB.
                AssertConverted(sink, gamma, bitmap, name);
                convertedCount++;
            }
            else
            {
                Assert.IsTrue(bitmap.Pixels.SequenceEqual(expected), name);
                plainCount++;
            }
            var isOpaque = !expected.Where((_, i) => i % 4 == 3).Any(alpha => alpha != 255);
            Assert.AreEqual(isOpaque ? BitmapAlpha.Opaque : BitmapAlpha.Straight, bitmap.Alpha, name);

            var info = BitmapInfo.Read(data);
            Assert.AreEqual(header.Size, info.StoredSize, name);
            Assert.AreSame(BitmapCodecs.Png, info.Codec, name);
            Assert.IsTrue(info.HasAlpha || isOpaque, name);
            Assert.AreEqual(name[3..5] is "n0" or "i0" or "n4" or "i4" or "a4", info.IsGray && name != "PngSuite.png", name);
        }
        Assert.IsGreaterThan(10, plainCount);
        Assert.IsGreaterThan(100, convertedCount);
    }

    private static SampleSink ReadSamples(byte[] data, PngHeader header)
    {
        var sink = new SampleSink(header);
        using var source = PngDecoder.CreateSource(header, BitmapDecodeOptions.Default);
        source.Read(data, isComplete: true, sink, default);
        Assert.IsTrue(source.IsFinished);
        return sink;
    }

    // The number in the chunk gAMA, unless a chunk before it in the order of the format says more.
    private static double? GetGamma(byte[] data)
    {
        if (data.IndexOf("sRGB"u8) >= 0)
        {
            return null;
        }
        var position = data.IndexOf("gAMA"u8);
        return position < 0 ? null : BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(position + 4)) / 100_000.0;
    }

    private static void AssertConverted(SampleSink sink, double gamma, Bitmap bitmap, string name)
    {
        var channels = sink.Layout.Channels;
        var samples = sink.Layout.Is16Bit
            ? MemoryMarshal.Cast<byte, ushort>(sink.Samples).ToArray().Select(sample => sample / 65535.0).ToArray()
            : sink.Samples.Select(sample => sample / 255.0).ToArray();
        var color = new double[4];
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = samples.AsSpan((y * bitmap.Width + x) * channels, channels);
                for (var channel = 0; channel < 3; channel++)
                {
                    color[channel] = Math.Pow(pixel[channels < 3 ? 0 : channel], 1 / gamma);
                }
                color[3] = channels is 2 or 4 ? pixel[^1] : 1;
                ColorReference.AssertNearest(color, bitmap, x, y, name);
            }
        }
    }

    // One pixel at a time, straight from the definition.
    private static byte[] GetRgba8(SampleSink sink)
    {
        var channels = sink.Layout.Channels;
        var samples = sink.Layout.Is16Bit
            ? MemoryMarshal.Cast<byte, ushort>(sink.Samples).ToArray().Select(sample => (byte)Math.Round(sample / 257.0)).ToArray()
            : sink.Samples;
        var result = new byte[samples.Length / channels * 4];
        for (var i = 0; i < result.Length / 4; i++)
        {
            var pixel = samples.AsSpan(i * channels, channels);
            result[i * 4] = pixel[0];
            result[i * 4 + 1] = pixel[channels < 3 ? 0 : 1];
            result[i * 4 + 2] = pixel[channels < 3 ? 0 : 2];
            result[i * 4 + 3] = channels is 2 or 4 ? pixel[^1] : (byte)255;
        }
        return result;
    }

    /// <summary>Keeps the rows as the decoder writes them.</summary>
    private sealed class SampleSink : RowSink
    {
        private readonly int _rowLength;

        public SampleSink(PngHeader header)
        {
            Layout = PngSamples.GetLayout(header);
            _rowLength = header.Size.Width * Layout.BytesPerPixel;
            Samples = new byte[_rowLength * header.Size.Height];
        }

        public RowLayout Layout { get; }

        public byte[] Samples { get; }

        public int RowCount { get; private set; }

        public override Span<byte> GetRow() => Samples.AsSpan(RowCount * _rowLength, _rowLength);

        public override void EndRow() => RowCount++;

        public override void Restart() => RowCount = 0;
    }
}
