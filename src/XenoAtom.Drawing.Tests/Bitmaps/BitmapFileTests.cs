using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests.Codecs;

namespace XenoAtom.Drawing.Tests.Bitmaps;

[TestClass]
public sealed class BitmapFileTests
{
    private static readonly Bitmap s_bitmap = TestImages.CreateSmooth(new Random(1), new(120, 80), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Files_KeepThePixels()
    {
        var folder = Directory.CreateTempSubdirectory("XenoAtom.Drawing.Tests").FullName;
        try
        {
            var path = Path.Combine(folder, "image.PNG");
            s_bitmap.Save(path);
            TestImages.AssertEqual(s_bitmap, Bitmap.Load(path));
            Assert.AreEqual(s_bitmap.Size, BitmapInfo.Read(path).Size);

            // The name does not matter for loading, nor for saving with options.
            var other = Path.Combine(folder, "image.txt");
            s_bitmap.Save(other, new PngEncodeOptions { CompressionLevel = 1 });
            TestImages.AssertEqual(s_bitmap, await Bitmap.LoadAsync(other, TestContext.CancellationToken));
            await s_bitmap.SaveAsync(path, TestContext.CancellationToken);
            TestImages.AssertEqual(s_bitmap, await Bitmap.LoadAsync(path, new BitmapDecodeOptions(), TestContext.CancellationToken));
            await s_bitmap.SaveAsync(other, PngEncodeOptions.Default, TestContext.CancellationToken);
            TestImages.AssertEqual(s_bitmap, Bitmap.Load(other, new BitmapDecodeOptions()));

            // When the format cannot be written, an existing file stays.
            var before = File.ReadAllBytes(other);
            Assert.ThrowsExactly<NotSupportedException>(() => s_bitmap.Save(other));
            await Assert.ThrowsExactlyAsync<NotSupportedException>(() => s_bitmap.SaveAsync(other, TestContext.CancellationToken));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(other));

            Assert.ThrowsExactly<FileNotFoundException>(() => Bitmap.Load(Path.Combine(folder, "missing.png")));
            await Assert.ThrowsExactlyAsync<FileNotFoundException>(() => Bitmap.LoadAsync(Path.Combine(folder, "missing.png"), TestContext.CancellationToken));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [TestMethod]
    public void AWritableBitmap_SavesItsPixelsOfTheMoment()
    {
        var bitmap = new WritableBitmap(s_bitmap);
        var folder = Directory.CreateTempSubdirectory("XenoAtom.Drawing.Tests").FullName;
        try
        {
            var (path, other) = (Path.Combine(folder, "image.png"), Path.Combine(folder, "image.txt"));
            var stream = new MemoryStream();
            bitmap.Save(path);
            bitmap.Save(other, new PngEncodeOptions { CompressionLevel = 1 });
            bitmap.Save(stream, PngEncodeOptions.Default);

            // The bitmap can change afterwards, and the next file has the change
            using (var writer = bitmap.LockWrite())
            {
                writer.GetRow(0).Clear();
            }
            TestImages.AssertEqual(s_bitmap, Bitmap.Load(path));
            TestImages.AssertEqual(s_bitmap, Bitmap.Load(other));
            CollectionAssert.AreEqual(s_bitmap.Encode(PngEncodeOptions.Default), stream.ToArray());
            bitmap.Save(path);
            TestImages.AssertEqual(bitmap.ToBitmap(), Bitmap.Load(path));

            Assert.ThrowsExactly<NotSupportedException>(() => bitmap.Save(other));
            Assert.ThrowsExactly<ArgumentNullException>(() => bitmap.Save(null!));
            Assert.ThrowsExactly<ArgumentNullException>(() => bitmap.Save(path, null!));
            Assert.ThrowsExactly<ArgumentNullException>(() => bitmap.Save((Stream)null!, PngEncodeOptions.Default));
            using var reader = bitmap.LockRead();
            Assert.ThrowsExactly<InvalidOperationException>(() => bitmap.Save(path));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [TestMethod]
    public void TheFormatOfAFile_KeepsItsColors()
    {
        var (rec2020, pq, unknown) = (ColorProfile.FromCicp(9, 1), ColorProfile.FromCicp(1, 16), ColorProfile.FromCicp(2, 2));
        Check(BitmapFormat.Rgba8Srgb, ColorProfile.Srgb);
        Check(BitmapFormat.Rgba8Srgb, ColorProfile.FromCicp(6, 6), hasAlpha: true);
        Check(BitmapFormat.Rgba8Srgb, unknown);
        Check(BitmapFormat.Rgba8DisplayP3, ColorProfile.DisplayP3);
        Check(BitmapFormat.Rgba8DisplayP3, ColorProfile.DisplayP3, hasAlpha: true);
        Check(BitmapFormat.RgbaF16Linear, rec2020);
        Check(BitmapFormat.RgbaF16Linear, pq);
        Check(BitmapFormat.RgbaF16Linear, ColorProfile.Srgb, bits: 16);
        Check(BitmapFormat.RgbaF16Linear, ColorProfile.DisplayP3, bits: 16);

        // Gray has no primaries.
        Check(BitmapFormat.Gray8Srgb, ColorProfile.Srgb, isGray: true);
        Check(BitmapFormat.Gray8Srgb, rec2020, isGray: true);
        Check(BitmapFormat.Rgba8Srgb, ColorProfile.DisplayP3, isGray: true, hasAlpha: true);
        Check(BitmapFormat.RgbaF16Linear, pq, isGray: true);
        Check(BitmapFormat.RgbaF16Linear, ColorProfile.Srgb, isGray: true, bits: 16);

        // A file whose format has all of its pixels
        foreach (var format in new[] { BitmapFormat.Rgba8Srgb, BitmapFormat.Rgba8DisplayP3, BitmapFormat.Gray8Srgb })
        {
            var bitmap = TestImages.CreateSmooth(new Random(2), new(23, 9), format, format == BitmapFormat.Gray8Srgb ? BitmapAlpha.Opaque : BitmapAlpha.Straight);
            var stream = new MemoryStream();
            bitmap.Save(stream, PngEncodeOptions.Default);
            var file = stream.ToArray();
            Assert.AreEqual(format, BitmapInfo.Read(file).BitmapFormat);
            TestImages.AssertEqual(bitmap, Bitmap.Decode(file, new BitmapDecodeOptions { Format = format }));
        }

        static void Check(BitmapFormat expected, ColorProfile profile, bool isGray = false, bool hasAlpha = false, int bits = 8)
            => Assert.AreEqual(expected, new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new(1, 1), Profile = profile, IsGray = isGray, HasAlpha = hasAlpha, BitsPerColor = bits }.BitmapFormat, profile.Name);
    }

    [TestMethod]
    public async Task Streams_StartAtTheirPosition()
    {
        var stream = new MemoryStream();
        stream.WriteByte(42);
        s_bitmap.Save(stream, PngEncodeOptions.Default);
        stream.Position = 1;
        TestImages.AssertEqual(s_bitmap, Bitmap.Load(stream));
        Assert.AreEqual(stream.Length, stream.Position);
        stream.Position = 1;
        Assert.AreEqual(s_bitmap.Size, BitmapInfo.Read(stream).Size);

        // One without a length, that gives a few bytes at a time.
        var data = stream.ToArray()[1..];
        TestImages.AssertEqual(s_bitmap, Bitmap.Load(new SlowStream(data, 7)));
        TestImages.AssertEqual(s_bitmap, await Bitmap.LoadAsync(new SlowStream(data, 1000), TestContext.CancellationToken));
        Assert.AreEqual(s_bitmap.Size, BitmapInfo.Read(new SlowStream(data, 5)).Size);

        var copy = new MemoryStream();
        await s_bitmap.SaveAsync(copy, PngEncodeOptions.Default, TestContext.CancellationToken);
        CollectionAssert.AreEqual(data, copy.ToArray());
        CollectionAssert.AreEqual(data, s_bitmap.Encode(PngEncodeOptions.Default));

        // The header reader may have read ahead. Start the next image at its known offset.
        var first = new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [1]).Encode(PngEncodeOptions.Default);
        var pair = new MemoryStream([.. first, .. data]);
        Assert.AreEqual(new Size32(1, 1), BitmapInfo.Read(pair).Size);
        pair.Position = first.Length;
        TestImages.AssertEqual(s_bitmap, Bitmap.Load(pair));
    }

    [TestMethod]
    public void Info_NeedsOnlyTheStart()
    {
        // A large chunk before the pixels, such as a profile, is read. What comes after it is not.
        var file = PngTests.InsertChunk(s_bitmap.Encode(PngEncodeOptions.Default), "teSt"u8, new byte[100_000]);
        var stream = new MemoryStream([.. file, .. new byte[1_000_000]]);
        Assert.AreEqual(s_bitmap.Size, BitmapInfo.Read(stream).Size);
        Assert.IsLessThan(400_000, stream.Position);
        Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => BitmapInfo.Read(new MemoryStream(file, 0, 90_000))).Error);
        Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => BitmapInfo.Read(file.AsSpan(0, 90_000))).Error);
    }

    [TestMethod]
    public void UnknownFiles_AreRefused()
    {
        foreach (var data in new byte[][] { [], [1], [.. "Hello, this is no image."u8] })
        {
            Assert.AreEqual(BitmapDecodeError.UnknownFormat, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(data)).Error);
            Assert.AreEqual(BitmapDecodeError.UnknownFormat, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Load(new MemoryStream(data))).Error);
            Assert.AreEqual(BitmapDecodeError.UnknownFormat, Assert.ThrowsExactly<BitmapDecodeException>(() => BitmapInfo.Read(data)).Error);
        }
    }

    [TestMethod]
    public void Limits_RefuseBeforeMemoryIsAllocated()
    {
        var file = s_bitmap.Encode(PngEncodeOptions.Default);

        // The pixels, and 48 bytes for each column: the rows in work.
        const int memory = 120 * 80 * 4 + 120 * 48;
        TestImages.AssertEqual(s_bitmap, Bitmap.Decode(file, new BitmapDecodeOptions { MaxWidth = 120, MaxHeight = 80, MaxBytes = memory }));
        foreach (var options in new BitmapDecodeOptions[] { new() { MaxWidth = 119 }, new() { MaxHeight = 79 }, new() { MaxBytes = memory - 1 } })
        {
            Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file, options)).Error);
        }

        // The size of the file counts too. An endless stream ends there.
        var endless = new SlowStream(null, 5000);
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Load(endless, new BitmapDecodeOptions { MaxBytes = 100_000 })).Error);
        Assert.IsLessThan(120_000, endless.Count);
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Load(new MemoryStream(file), new BitmapDecodeOptions { MaxBytes = file.Length - 1 })).Error);
        Assert.AreEqual(BitmapDecodeError.UnknownFormat, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Load(new SlowStream(new byte[1000], 1000), new BitmapDecodeOptions { MaxBytes = 1000 })).Error);

        // A small file that says it has many pixels.
        var bomb = file.ToArray();
        bomb[16] = 0;
        bomb[17] = 0;
        bomb[18] = 0x40;
        bomb[22] = 0x40;
        PngTests.InsertChunk(bomb.AsSpan(0, 33), "IHDR"u8, bomb.AsSpan(16, 13)).AsSpan(33, 25).CopyTo(bomb.AsSpan(8));
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var exception = Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(bomb, new BitmapDecodeOptions { MaxBytes = long.MaxValue }));
        Assert.AreEqual(BitmapDecodeError.Damaged, exception.Error, exception.Message);
        Assert.IsLessThan(1_000_000, GC.GetAllocatedBytesForCurrentThread() - allocated);
    }

    [TestMethod]
    public void Limits_OfVeryWideImages()
    {
        // One row with 16 bits. The length of the widest ones does not fit into 32 bits, and must not start again at 0.
        var file = new Bitmap(new(1, 1), BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight, new byte[8]).Encode(PngEncodeOptions.Default);
        foreach (var width in new[] { (1 << 25) + 1, 1 << 28, 1 << 29, (1 << 29) + 1, int.MaxValue })
        {
            BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(16), width);
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(29), Crc32.Compute(file.AsSpan(12, 17)));
            var options = new BitmapDecodeOptions { Format = BitmapFormat.Gray8Srgb, MaxWidth = int.MaxValue, MaxBytes = long.MaxValue };
            Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file, options)).Error, $"{width}");
        }

        // A width that is allowed needs a file that can have so many pixels.
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(16), 1 << 25);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(29), Crc32.Compute(file.AsSpan(12, 17)));
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file, new BitmapDecodeOptions { Format = BitmapFormat.Gray8Srgb, MaxWidth = int.MaxValue })).Error);
        Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file, new BitmapDecodeOptions { MaxWidth = int.MaxValue, MaxBytes = long.MaxValue })).Error);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Codecs_RefuseNullDecodeOptions(bool jpeg)
    {
        var bitmap = s_bitmap.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var file = bitmap.Encode(jpeg ? JpegEncodeOptions.Default : PngEncodeOptions.Default);
        var codec = jpeg ? BitmapCodecs.Jpeg : BitmapCodecs.Png;
        var error = Assert.ThrowsExactly<ArgumentNullException>(() => codec.Decode(file, null!, default));
        Assert.AreEqual("options", error.ParamName);
    }

    [TestMethod]
    public void Options_RefuseWrongValues()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BitmapDecodeOptions { Format = (BitmapFormat)99 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BitmapDecodeOptions { MaxWidth = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BitmapDecodeOptions { MaxHeight = -1 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BitmapDecodeOptions { MaxBytes = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BitmapDecodeOptions { MaxAnimationPixels = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BitmapDecodeOptions { MinSize = new(-1, 1) });
        Assert.ThrowsExactly<ArgumentNullException>(() => Bitmap.Decode([], null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => Bitmap.Load((string)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => Bitmap.Load((Stream)null!));
    }

    [TestMethod]
    public async Task Cancellation_StopsTheWork()
    {
        var file = s_bitmap.Encode(PngEncodeOptions.Default);
        var canceled = new CancellationToken(canceled: true);
        Assert.ThrowsExactly<OperationCanceledException>(() => Bitmap.Decode(file, BitmapDecodeOptions.Default, canceled));
        Assert.ThrowsExactly<OperationCanceledException>(() => s_bitmap.Encode(PngEncodeOptions.Default, canceled));
        await Assert.ThrowsAsync<OperationCanceledException>(() => Bitmap.LoadAsync(new MemoryStream(file), canceled));

        // The codecs look at it themselves while they work.
        Assert.ThrowsExactly<OperationCanceledException>(() => BitmapCodecs.Png.Decode(file, BitmapDecodeOptions.Default, canceled));
        Assert.ThrowsExactly<OperationCanceledException>(() => BitmapCodecs.Png.Encode(s_bitmap, null, new ArrayBufferWriter<byte>(), canceled));
    }

    [TestMethod]
    public void Codecs_CanBeAdded()
    {
        byte[] file = [.. "TEST"u8, 3, 1, 10, 20, 30];
        Assert.IsNull(BitmapCodecs.Find(file));
        var codec = new TestCodec();
        var before = BitmapCodecs.All;
        Parallel.For(0, 16, _ =>
        {
            BitmapCodecs.Register(codec);
            Assert.AreSame(codec, BitmapCodecs.Find(file));
        });
        Assert.IsFalse(before.Contains(codec));
        Assert.AreEqual(1, BitmapCodecs.All.Count(other => other == codec));
        Assert.AreSame(codec, BitmapCodecs.All[0]);
        Assert.AreSame(codec, BitmapCodecs.Find(file));
        Assert.AreEqual(new Size32(3, 1), BitmapInfo.Read(file).Size);
        Assert.IsFalse(BitmapInfo.TryRead("TEST\x03"u8, out var partialInfo));
        Assert.IsNull(partialInfo);
        CollectionAssert.AreEqual(new byte[] { 10, 20, 30 }, Bitmap.Decode(file, new BitmapDecodeOptions { Format = BitmapFormat.Gray8Srgb }).Pixels.ToArray());

        // It cannot write, and says so.
        Assert.IsNull(BitmapCodecs.FindEncoder("image.test"));
        Assert.AreSame(BitmapCodecs.Png, BitmapCodecs.FindEncoder("folder.test/image.Png"));
        Assert.IsNull(BitmapCodecs.FindEncoder("png"));
        Assert.ThrowsExactly<NotSupportedException>(() => ((IBitmapCodec)codec).Encode(s_bitmap, null, new ArrayBufferWriter<byte>(), default));
        Assert.ThrowsExactly<ArgumentNullException>(() => BitmapCodecs.Register(null!));

        // Default-options TryDecode overloads
        var encodedPng = s_bitmap.Encode(PngEncodeOptions.Default);
        Assert.IsTrue(Bitmap.TryDecode(encodedPng, out var decodedBitmap, out var decodeError));
        Assert.IsNull(decodeError);
        Assert.AreEqual(s_bitmap.Size, decodedBitmap.Size);
        Assert.IsFalse(Bitmap.TryDecode("not an image"u8, out var missingBitmap, out var missingError));
        Assert.IsNull(missingBitmap);
        Assert.AreEqual(BitmapDecodeError.UnknownFormat, missingError);

        Assert.IsFalse(GainMapImage.TryDecode(encodedPng, out var missingGainMap, out var gainMapError));
        Assert.IsNull(missingGainMap);
        Assert.AreEqual(BitmapDecodeError.Unsupported, gainMapError);
    }

    /// <summary>A format with a width, a height and gray pixels.</summary>
    private sealed class TestCodec : IBitmapCodec
    {
        public string Name => "Test";

        public IReadOnlyList<string> FileExtensions => [".test"];

        public bool CanDecode(ReadOnlySpan<byte> header) => header.StartsWith("TEST"u8);

        public bool TryReadInfo(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BitmapInfo? info)
        {
            if (data.Length < 6)
            {
                // Populate a partial info on length 5 to verify BitmapInfo.TryRead clears it when returning false.
                info = data.Length == 5 ? new() { Codec = this, StoredSize = new(data[4], 1) } : null;
                return false;
            }
            info = new() { Codec = this, StoredSize = new(data[4], data[5]) };
            return true;
        }

        public Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
            => new(new(data[4], data[5]), options.Format, BitmapAlpha.Opaque, data[6..]);
    }

    /// <summary>A stream that gives few bytes at a time, and does not know its length. Without data, it never ends.</summary>
    private sealed class SlowStream(byte[]? data, int step) : Stream
    {
        public int Count { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            count = Math.Min(Math.Min(count, step), data is null ? int.MaxValue : data.Length - Count);
            data?.AsSpan(Count, count).CopyTo(buffer.AsSpan(offset));
            Count += count;
            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [TestMethod]
    public void Decode_AllocatesLittleBesideThePixels()
    {
        // Everything that grows with the image comes from the shared pool, also when colors are converted.
        const long maxBytes = 64 * 1024;
        var bitmap = TestImages.CreateSmooth(new Random(3), new(1000, 700), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var png = bitmap.Encode(PngEncodeOptions.Default);
        var jpeg = bitmap.Encode(JpegEncodeOptions.Default);
        foreach (var (name, file) in new[] { ("PNG", png), ("PNG with Rec. 2020", PngTests.InsertChunk(png, "cICP"u8, [9, 14, 0, 1])), ("JPEG", jpeg) })
        {
            foreach (var format in new[] { BitmapFormat.Rgba8Srgb, BitmapFormat.RgbaF16Linear })
            {
                var options = new BitmapDecodeOptions { Format = format };
                Bitmap? result = null;
                var allocated = CountBesideThePixels();
                if (allocated >= maxBytes)
                {
                    // The table of the casts in .NET can have grown. AllocatedBytes only knows it by its size, so not when there are other bytes too.
                    allocated = CountBesideThePixels();
                }
                Assert.IsLessThan(maxBytes, allocated, $"{name}, {format}");

                long CountBesideThePixels()
                {
                    var bytes = AllocatedBytes.Count(Decode, Decode);
                    return bytes - result!.Pixels.Length;
                }

                void Decode() => result = Bitmap.Decode(file, options);
            }
        }
    }

    [TestMethod]
    public void ThrowIfTooLarge_ChecksCombinedSizeAndOverflow()
    {
        var options = new BitmapDecodeOptions { MaxBytes = 300 };
        options.ThrowIfTooLarge(new(4, 4), new(4, 4), 44); // 4*4*4 pixels + 4*48 row buffers + 44 = 300
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => options.ThrowIfTooLarge(new(4, 4), new(4, 4), 45)).Error);
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => options.ThrowIfTooLarge(new(4, 4), new(4, 4), long.MaxValue)).Error);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => options.ThrowIfTooLarge(new(4, 4), new(4, 4), -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => options.ThrowIfTooLarge(new(4, 4), -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => options.ThrowIfTooLarge(new(-1, 4), new(4, 4), 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => options.ThrowIfTooLarge(new(4, 4), new(4, -1), 0));
    }

    [TestMethod]
    public void ThrowIfTooLarge_DoesNotOverflowOnHugeDimensions()
    {
        var huge = new Size32(1_073_741_824, 2_147_483_647);
        foreach (var format in (BitmapFormat[])[BitmapFormat.Rgba8Srgb, BitmapFormat.RgbaF16Linear])
        {
            foreach (var options in new[]
                     {
                         new BitmapDecodeOptions { Format = format },
                         new BitmapDecodeOptions { Format = format, MaxBytes = long.MaxValue },
                         new BitmapDecodeOptions { Format = format, MaxWidth = int.MaxValue, MaxHeight = int.MaxValue, MaxBytes = long.MaxValue },
                     })
            {
                Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => options.ThrowIfTooLarge(huge, huge, 0)).Error);
            }
        }

        // Valid PNG signature + IHDR with 1_073_741_824 x 2_147_483_647
        var png = s_bitmap.Encode(PngEncodeOptions.Default);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16, 4), huge.Width);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20, 4), huge.Height);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(29, 4), Crc32.Compute(png.AsSpan(12, 17)));

        // Valid interlaced 16-bit RGBA PNG header with 2^30 x 2^30 (where width * height * 8 wraps signed long to long.MinValue)
        var interlacedPng = s_bitmap.Encode(PngEncodeOptions.Default);
        BinaryPrimitives.WriteInt32BigEndian(interlacedPng.AsSpan(16, 4), 1 << 30);
        BinaryPrimitives.WriteInt32BigEndian(interlacedPng.AsSpan(20, 4), 1 << 30);
        interlacedPng[24] = 16; // bit depth
        interlacedPng[25] = 6;  // RGBA
        interlacedPng[28] = 1;  // Adam7 interlaced
        BinaryPrimitives.WriteUInt32BigEndian(interlacedPng.AsSpan(29, 4), Crc32.Compute(interlacedPng.AsSpan(12, 17)));

        // Valid BMP header (BITMAPINFOHEADER) with 1_073_741_824 x 2_147_483_647
        var bmp = new byte[54];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(2, 4), bmp.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(10, 4), 54);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(14, 4), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18, 4), huge.Width);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22, 4), huge.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(bmp.AsSpan(26, 2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bmp.AsSpan(28, 2), 24);

        var hugeInfo = new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = huge };
        foreach (var format in (BitmapFormat[])[BitmapFormat.Rgba8Srgb, BitmapFormat.RgbaF16Linear])
        {
            var options = new BitmapDecodeOptions { Format = format, MaxBytes = long.MaxValue };
            Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => options.CreateBitmap(hugeInfo, huge, ReadOnlySpan<byte>.Empty, 0)).Error);
        }

        foreach (var (codec, file) in new (IBitmapCodec, byte[])[] { (BitmapCodecs.Png, png), (BitmapCodecs.Png, interlacedPng), (BitmapCodecs.Bmp, bmp) })
        {
            foreach (var format in (BitmapFormat[])[BitmapFormat.Rgba8Srgb, BitmapFormat.RgbaF16Linear])
            {
                var options = new BitmapDecodeOptions { Format = format, MaxBytes = long.MaxValue };
                Assert.IsFalse(Bitmap.TryDecode(file, options, out var bitmap, out var error));
                Assert.IsNull(bitmap);
                Assert.AreEqual(BitmapDecodeError.LimitExceeded, error);

                using var decoder = codec.CreateDecoder(options);
                Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => decoder.Update(file, isFinalBlock: true)).Error);
            }
        }
    }

    [TestMethod]
    public void TryReadAndTryDecode_ReturnFalseForFileErrorsAndThrowForCallerErrors()
    {
        var png = s_bitmap.Encode(PngEncodeOptions.Default);

        Assert.IsTrue(BitmapInfo.TryRead(png, out var info));
        Assert.IsNotNull(info);
        Assert.AreEqual(s_bitmap.Size, info.Size);
        Assert.IsFalse(BitmapInfo.TryRead([], out info));
        Assert.IsNull(info);
        Assert.IsFalse(BitmapInfo.TryRead("not an image"u8, out info));
        Assert.IsNull(info);
        Assert.IsFalse(BitmapInfo.TryRead(png.AsSpan(0, 12), out info));
        Assert.IsNull(info);

        Assert.IsTrue(Bitmap.TryDecode(png, BitmapDecodeOptions.Default, out var bitmap, out var error));
        Assert.IsNotNull(bitmap);
        Assert.IsNull(error);
        TestImages.AssertEqual(s_bitmap, bitmap);

        Assert.IsFalse(Bitmap.TryDecode("not an image"u8, BitmapDecodeOptions.Default, out bitmap, out error));
        Assert.IsNull(bitmap);
        Assert.AreEqual(BitmapDecodeError.UnknownFormat, error);

        Assert.IsFalse(Bitmap.TryDecode(png.AsSpan(0, 20), BitmapDecodeOptions.Default, out bitmap, out error));
        Assert.IsNull(bitmap);
        Assert.AreEqual(BitmapDecodeError.Damaged, error);

        Assert.IsFalse(Bitmap.TryDecode(png, new BitmapDecodeOptions { MaxWidth = 1 }, out bitmap, out error));
        Assert.IsNull(bitmap);
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, error);

        Assert.ThrowsExactly<ArgumentNullException>(() => Bitmap.TryDecode(png, null!, out _, out _));
        Assert.ThrowsExactly<OperationCanceledException>(() => Bitmap.TryDecode(png, BitmapDecodeOptions.Default, out _, out _, new CancellationToken(canceled: true)));
    }
}
