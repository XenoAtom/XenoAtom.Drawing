using System.Buffers.Binary;
using System.Diagnostics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>
/// Random changes in files. The result is a bitmap or a <see cref="BitmapDecodeException"/>, nothing else. A file that arrives in parts gives the same
/// result as one that is there at once.
/// </summary>
[TestClass]
public sealed class DamagedFileTests
{
    // A changed size must not ask for much memory. Everything else is as usual.
    private static readonly BitmapDecodeOptions s_options = new() { MaxMemory = 4 << 20 };
    private static readonly BitmapDecodeOptions s_incomplete = new() { MaxMemory = 4 << 20, AllowIncomplete = true };

    [TestMethod]
    public void Jpeg_WithRandomChanges() => Check("Jpeg", "*.jpg", 60, static data => data);

    // With right checksums, or nothing behind them would ever see a change.
    [TestMethod]
    public void Png_WithRandomChanges() => Check("PngSuite", "*.png", 40, FixChecksums);

    private static void Check(string folder, string pattern, int count, Func<byte[], byte[]> complete)
    {
        var random = new Random(11);
        var (decodedCount, refusedCount, partialCount) = (0, 0, 0);
        foreach (var path in Directory.GetFiles(TestFiles.GetPath(folder), pattern).Order(StringComparer.Ordinal))
        {
            var file = File.ReadAllBytes(path);
            for (var i = 0; i < count; i++)
            {
                var data = complete(Change(random, file));
                var time = Stopwatch.GetTimestamp();
                try
                {
                    var (bitmap, error) = Decode(data, s_options);
                    var (inParts, errorInParts) = DecodeInParts(random, data, s_options);
                    Assert.AreEqual(error, errorInParts);
                    AssertSame(bitmap, inParts);

                    var (incomplete, _) = Decode(data, s_incomplete);
                    AssertSame(incomplete, DecodeInParts(random, data, s_incomplete).Bitmap);
                    if (bitmap is not null)
                    {
                        AssertSame(bitmap, incomplete);
                        decodedCount++;
                    }
                    else
                    {
                        refusedCount++;
                        partialCount += incomplete is not null ? 1 : 0;
                    }
                }
                catch (Exception e)
                {
                    Assert.Fail($"{Path.GetFileName(path)}, change {i}: {e}\n{Convert.ToBase64String(data)}");
                }
                Assert.IsLessThan(5.0, Stopwatch.GetElapsedTime(time).TotalSeconds, $"{Path.GetFileName(path)}, change {i}");
            }
        }

        // All of them have to happen often, or the changes are of no use.
        Assert.IsGreaterThan(100, decodedCount);
        Assert.IsGreaterThan(100, refusedCount);
        Assert.IsGreaterThan(100, partialCount);
    }

    private static void AssertSame(Bitmap? expected, Bitmap? actual)
    {
        Assert.AreEqual(expected?.Size, actual?.Size);
        Assert.IsTrue(expected is null || expected.Pixels.SequenceEqual(actual!.Pixels));
    }

    private static (Bitmap? Bitmap, BitmapDecodeError? Error) Decode(byte[] data, BitmapDecodeOptions options)
    {
        try
        {
            return (Bitmap.Decode(data, options), null);
        }
        catch (BitmapDecodeException e)
        {
            return (null, e.Error);
        }
    }

    private static (Bitmap? Bitmap, BitmapDecodeError? Error) DecodeInParts(Random random, byte[] data, BitmapDecodeOptions options)
    {
        // The first bytes choose the codec
        if (BitmapCodecs.Find(data) is not { } codec)
        {
            return (null, BitmapDecodeError.UnknownFormat);
        }
        using var decoder = codec.CreateDecoder(options);
        try
        {
            WritableBitmap? target = null;
            var available = Rect32.Empty;
            for (var length = 0; length < data.Length;)
            {
                var part = data.AsSpan(length, Math.Min(data.Length - length, random.Next(1, data.Length)));
                length += part.Length;
                if (decoder.Update(part, isComplete: length == data.Length) == BitmapDecodeStatus.NeedsHeader)
                {
                    continue;
                }
                target ??= new(decoder.DecodedSize, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
                var result = decoder.Decode(0, target);
                Assert.IsTrue(result.Available.IsEmpty || new Rect32(Point32.Zero, target.Size).Contains(result.Available));
                Assert.IsTrue(result.IsFinal || length < data.Length);
                available = result.Available;
            }
            return available.IsEmpty ? (null, BitmapDecodeError.Damaged) : (target!.ToBitmap(), null);
        }
        catch (BitmapDecodeException e)
        {
            return (null, e.Error);
        }
    }

    private static byte[] Change(Random random, byte[] file)
    {
        var data = file.ToArray();
        for (var i = random.Next(1, 4); i > 0; i--)
        {
            var position = random.Next(random.Next(2) == 0 ? Math.Min(data.Length, 700) : data.Length);
            var length = random.Next(1, Math.Min(20, data.Length - position + 1));
            switch (random.Next(6))
            {
                case 0:
                    data[position] = (byte)random.Next(256);
                    break;
                case 1:
                    data[position] ^= (byte)(1 << random.Next(8));
                    break;
                case 2:
                    data[position] = random.Next(2) == 0 ? (byte)0 : (byte)255;
                    break;
                case 3:
                    data = [.. data.AsSpan(0, position), .. data.AsSpan(position + length)];
                    break;
                case 4:
                    data = [.. data.AsSpan(0, position), .. data.AsSpan(position, length), .. data.AsSpan(position)];
                    break;
                default:
                    random.NextBytes(data.AsSpan(position, length));
                    break;
            }
            if (data.Length < 2)
            {
                break;
            }
        }
        return data;
    }

    private static byte[] FixChecksums(byte[] data)
    {
        for (var position = 8; position + 12 <= data.Length;)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(position));
            if (length > data.Length - position - 12)
            {
                break;
            }
            BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(position + 8 + (int)length), Crc32.Compute(data.AsSpan(position + 4, (int)length + 4)));
            position += 12 + (int)length;
        }
        return data;
    }
}
