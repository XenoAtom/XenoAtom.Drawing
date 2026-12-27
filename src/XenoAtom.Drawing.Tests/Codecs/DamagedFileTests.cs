using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Tests.Bitmaps;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>
/// Random changes in files. The result is a bitmap or a <see cref="BitmapDecodeException"/>, nothing else. A file that arrives in parts gives the same
/// result as one that is there at once.
/// </summary>
[TestClass]
public sealed class DamagedFileTests
{
    // The tests are always the same. Another number in this variable gives other files and other changes, to look for faults for a longer time.
    private static readonly int s_seed = int.TryParse(Environment.GetEnvironmentVariable("XENOATOM_DRAWING_SEED"), CultureInfo.InvariantCulture, out var seed) ? seed * 100 : 0;

    // A changed size must not ask for much memory. Everything else is as usual.
    private static readonly BitmapDecodeOptions s_options = new() { MaxBytes = 4 << 20 };
    private static readonly BitmapDecodeOptions s_incomplete = new() { MaxBytes = 4 << 20, AllowIncomplete = true };

    [TestMethod]
    public void Jpeg_WithRandomChanges() => Check(ReadFiles("Jpeg", "*.jpg"), 60, static data => data);

    // With right checksums, or nothing behind them would ever see a change.
    [TestMethod]
    public void Png_WithRandomChanges() => Check(ReadFiles("PngSuite", "*.png"), 40, FixChecksums);

    [TestMethod]
    public void Bmp_WithRandomChanges() => Check(ReadFiles("Bmp", "*.bmp"), 300, static data => data);

    [TestMethod]
    public void Ico_WithRandomChanges() => Check(CreateFiles(60, static (random, i) => IcoTests.Create(random, (i % 6) switch { 0 => 1, 1 => 4, 2 => 8, 3 => 16, 4 => 24, _ => 32 })), 40, static data => data);

    [TestMethod]
    public void Gif_WithRandomChanges()
    {
        var files = CreateFiles(100, static (random, _) => GifTests.CreateAnimation(random, new(random.Next(1, 40), random.Next(1, 40)), random.Next(1, 7)).File);
        Check(files, 20, static data => data);
        CheckFrames(files, 20, static data => data);
    }

    [TestMethod]
    public void WebP_WithRandomChanges() => Check(ReadFiles("WebP", "*.webp"), 60, static data => data);

    [TestMethod]
    public void LosslessWebP_WithRandomChanges() => Check(CreateFiles(200, static (random, _) =>
    {
        var size = new Size32(random.Next(1, 60), random.Next(1, 40));
        return new WebPBuilder().AddChunk("VP8L", Vp8LBuilder.Create(random, size, Vp8LBuilder.CreatePixels(random, size), random.Next(2) == 0)).ToArray();
    }), 20, static data => data);

    [TestMethod]
    public void AnimatedWebP_WithRandomChanges()
        => CheckFrames(CreateFiles(150, static (random, _) => WebPTests.CreateAnimation(random, new(random.Next(1, 40), random.Next(1, 40)), random.Next(1, 7)).File), 20, static data => data);

    [TestMethod]
    public void AnimatedPng_WithRandomChanges()
        => CheckFrames(CreateFiles(150, static (random, _) => ApngTests.CreateAnimation(random, new(random.Next(1, 40), random.Next(1, 40)), random.Next(1, 7)).File), 20, FixChecksums);

    [TestMethod]
    public void GainMapJpeg_WithRandomChanges()
    {
        var bases = ReadFiles("Jpeg", "*.jpg")[..4];
        var grayMap = GainMapTests.EncodeGrayGradientJpeg(32, 32);
        var rgbMap = GainMapTests.EncodeSolidJpeg(32, 32, 200, 140, 60);
        var iso1 = GainMapTests.BuildIsoMetadataPayload(false, true, (0, 1), (2, 1), [(0, 1, 2, 1, 1, 1, 1, 64, 1, 64)]);
        var iso3 = GainMapTests.BuildIsoMetadataPayload(true, false, (2, 1), (1, 1),
            [(-1, 2, 3, 1, 1, 1, 1, 64, 1, 64), (0, 1, 2, 1, 1, 1, 1, 64, 1, 64), (0, 1, 1, 1, 1, 1, 0, 1, 0, 1)]);
        (string Name, byte[] File)[] files =
        [
            ("iso-1ch-mpf", GainMapTests.BuildGainMapJpeg(bases[0].File, grayMap, primaryIsoVersion: true, secondaryIsoPayload: iso1, useMpf: true)),
            ("iso-3ch-mpf", GainMapTests.BuildGainMapJpeg(bases[1].File, rgbMap, primaryIsoVersion: true, secondaryIsoPayload: iso3, useMpf: true)),
            ("xmp-gcontainer", GainMapTests.BuildGainMapJpeg(bases[2].File, grayMap, primaryIsoVersion: false, secondaryXmp: GainMapTests.MinimalXmp, useMpf: false, useGContainer: true)),
            ("iso-and-xmp", GainMapTests.BuildGainMapJpeg(bases[3].File, grayMap, primaryIsoVersion: true, secondaryIsoPayload: iso1, secondaryXmp: GainMapTests.MinimalXmp, useMpf: true, useGContainer: true)),
        ];

        // Primary JPEG decoding (whole + in parts) and GainMapImage decoding must never hang or throw anything except BitmapDecodeException.
        Check(files, 300, static data => data);

        var random = new Random(s_seed + 19);
        var (decodedCount, refusedCount) = (0, 0);
        foreach (var (name, file) in files)
        {
            for (var i = 0; i < 200; i++)
            {
                var data = Change(random, file);
                var time = Stopwatch.GetTimestamp();
                try
                {
                    _ = GainMapImage.Decode(data, s_options);
                    decodedCount++;
                }
                catch (BitmapDecodeException)
                {
                    refusedCount++;
                }
                catch (Exception e)
                {
                    Assert.Fail($"{name}, change {i}: {e}\n{Convert.ToBase64String(data)}");
                }
                try
                {
                    _ = GainMapImage.Decode(data, s_incomplete);
                }
                catch (BitmapDecodeException)
                {
                }
                catch (Exception e)
                {
                    Assert.Fail($"{name}, incomplete change {i}: {e}\n{Convert.ToBase64String(data)}");
                }
                Assert.IsLessThan(5.0, Stopwatch.GetElapsedTime(time).TotalSeconds, $"{name}, change {i}");
            }
        }
        Assert.IsGreaterThan(50, decodedCount);
        Assert.IsGreaterThan(100, refusedCount);
    }

    [TestMethod]
    public void HdrPng_WithRandomChanges()
    {
        var plain = ReadFiles("PngSuite", "*.png")[..20];
        var clli = GainMapTests.CreateClliChunk(1500.0, 400.0);
        var mdcv = GainMapTests.CreateMdcvChunk(4000.0, 0.005);
        var files = plain.Select(item => (item.Name, PngTests.InsertChunk(PngTests.InsertChunk(item.File, "mDCV"u8, mdcv), "cLLI"u8, clli))).ToArray();
        Check(files, 80, FixChecksums);
    }

    private static (string Name, byte[] File)[] ReadFiles(string folder, string pattern)
        => [.. Directory.GetFiles(TestFiles.GetPath(folder), pattern).Order(StringComparer.Ordinal).Select(path => (Path.GetFileName(path), File.ReadAllBytes(path)))];

    private static (string Name, byte[] File)[] CreateFiles(int count, Func<Random, int, byte[]> create)
    {
        var random = new Random(s_seed + 12);
        return [.. Enumerable.Range(0, count).Select(i => ($"file {i}", create(random, i)))];
    }

    private static void Check((string Name, byte[] File)[] files, int count, Func<byte[], byte[]> complete)
    {
        var random = new Random(s_seed + 11);
        var (decodedCount, refusedCount, partialCount) = (0, 0, 0);
        foreach (var (name, file) in files)
        {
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
                    Assert.Fail($"{name}, change {i}: {e}\n{Convert.ToBase64String(data)}");
                }
                Assert.IsLessThan(5.0, Stopwatch.GetElapsedTime(time).TotalSeconds, $"{name}, change {i}");
            }
        }

        // All of them have to happen often, or the changes are of no use.
        Assert.IsGreaterThan(100, decodedCount);
        Assert.IsGreaterThan(100, refusedCount);
        Assert.IsGreaterThan(100, partialCount);
    }

    // All frames of an animation are the same, whether the file came at once or in parts, and in any order.
    private static void CheckFrames((string Name, byte[] File)[] files, int count, Func<byte[], byte[]> complete)
    {
        var random = new Random(s_seed + 13);
        var (frameCount, damagedFrameCount, refusedCount) = (0, 0, 0);
        foreach (var (name, file) in files)
        {
            for (var i = 0; i < count; i++)
            {
                var data = complete(Change(random, file));
                var time = Stopwatch.GetTimestamp();
                try
                {
                    foreach (var options in (BitmapDecodeOptions[])[s_options, s_incomplete])
                    {
                        var frames = DecodeFrames(random, data, options, isInParts: false);
                        Assert.AreEqual(Describe(frames), Describe(DecodeFrames(random, data, options, isInParts: true)));
                        frameCount += frames?.Length ?? 0;
                        damagedFrameCount += frames?.Count(static frame => frame == nameof(BitmapDecodeError.Damaged)) ?? 0;
                        refusedCount += frames is null ? 1 : 0;
                    }
                }
                catch (Exception e)
                {
                    Assert.Fail($"{name}, change {i}: {e}\n{Convert.ToBase64String(data)}");
                }
                Assert.IsLessThan(5.0, Stopwatch.GetElapsedTime(time).TotalSeconds, $"{name}, change {i}");
            }
        }
        Assert.IsGreaterThan(1000, frameCount);
        Assert.IsGreaterThan(100, damagedFrameCount);
        Assert.IsGreaterThan(100, refusedCount);

        static string Describe(string[]? frames) => frames is null ? "The file is refused." : $"{frames.Length} frames: {string.Join(", ", frames)}";
    }

    // The hash of each frame, or its error. It is null if the whole file is refused.
    private static string[]? DecodeFrames(Random random, byte[] data, BitmapDecodeOptions options, bool isInParts)
    {
        if (BitmapCodecs.Find(data) is not { } codec)
        {
            return null;
        }
        using var decoder = codec.CreateDecoder(options);
        WritableBitmap? target = null;
        try
        {
            for (var length = 0; length < data.Length;)
            {
                var part = data.AsSpan(length, isInParts ? Math.Min(data.Length - length, random.Next(1, data.Length)) : data.Length);
                length += part.Length;
                if (decoder.Update(part, isFinalBlock: length == data.Length) != BitmapDecodeStatus.NeedsHeader && decoder.FrameCount > 0)
                {
                    target ??= new(decoder.DecodedSize, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
                    Decode(random.Next(decoder.FrameCount));
                }
            }
        }
        catch (BitmapDecodeException)
        {
            return null;
        }

        var frames = new string[decoder.FrameCount];
        foreach (var i in Enumerable.Range(0, frames.Length).OrderBy(_ => random.Next()).ToArray())
        {
            frames[i] = Decode(i);
        }
        return frames;

        string Decode(int index)
        {
            try
            {
                var result = decoder.Decode(index, target!);
                Assert.IsTrue(result.Available.IsEmpty || new Rect32(Point32.Zero, target!.Size).Contains(result.Available));
                return result.Available.IsEmpty ? "" : TestFiles.Hash(target!.ToBitmap().Pixels);
            }
            catch (BitmapDecodeException e)
            {
                return e.Error.ToString();
            }
        }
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
                if (decoder.Update(part, isFinalBlock: length == data.Length) == BitmapDecodeStatus.NeedsHeader || decoder.FrameCount == 0)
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
            switch (random.Next(7))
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
                case 5:
                    data = data[..position];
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
