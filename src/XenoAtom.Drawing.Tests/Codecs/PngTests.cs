using System.Buffers.Binary;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Codecs.Png;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Tests.Codecs;

[TestClass]
public sealed class PngTests
{
    private static readonly int[] s_bytesPerPixel = [1, 2, 3, 4, 6, 8];

    [TestMethod]
    public void Filters_FollowTheirDefinition()
    {
        var random = new Random(1);
        foreach (var bytesPerPixel in s_bytesPerPixel)
        {
            // Even one-byte pixels cross two 64-byte vectors and leave a tail.
            for (var count = 1; count <= 135; count++)
            {
                for (var filter = 0; filter < PngFilters.Count; filter++)
                {
                    // Extreme bytes are common, so that each comparison of the last filter meets equal distances.
                    var row = new byte[count * bytesPerPixel];
                    var above = new byte[row.Length];
                    random.NextBytes(row);
                    random.NextBytes(above);
                    for (var i = 0; i < row.Length; i++)
                    {
                        row[i] = random.Next(3) == 0 ? (byte)random.Next(-2, 3) : row[i];
                        above[i] = random.Next(3) == 0 ? (byte)random.Next(-2, 3) : above[i];
                    }

                    var expected = new byte[row.Length];
                    var expectedSum = 0L;
                    for (var i = 0; i < row.Length; i++)
                    {
                        var a = i < bytesPerPixel ? 0 : row[i - bytesPerPixel];
                        var c = i < bytesPerPixel ? 0 : above[i - bytesPerPixel];
                        expected[i] = (byte)(row[i] - Guess(filter, a, above[i], c));
                        expectedSum += Math.Abs((int)(sbyte)expected[i]);
                    }

                    var filtered = new byte[row.Length];
                    Assert.AreEqual(expectedSum, PngFilters.Apply(filter, row, above, bytesPerPixel, filtered));
                    CollectionAssert.AreEqual(expected, filtered, $"filter {filter}, {count} pixels of {bytesPerPixel} bytes");
                    Assert.IsTrue(PngFilters.TryRemove(filter, filtered, above, bytesPerPixel));
                    CollectionAssert.AreEqual(row, filtered, $"filter {filter}, {count} pixels of {bytesPerPixel} bytes");
                }
            }
        }
        Assert.IsFalse(PngFilters.TryRemove(5, new byte[4], new byte[4], 4));
    }

    [TestMethod]
    public void ThreeByteFilters_KeepTheTailAndStayInsideTheRow()
    {
        var random = new Random(2);
        // Include partial pixels around the seven-byte preload and the end of a batch of 255 vectors after the first pixel.
        foreach (var length in Enumerable.Range(0, 33).Concat([4082, 4083, 4084]))
        {
            var expected = new byte[length + 2];
            var above = new byte[length];
            random.NextBytes(expected);
            random.NextBytes(above);
            var row = expected.AsSpan(1, length);
            foreach (var filter in new[] { PngFilters.Sub, PngFilters.Average, PngFilters.Paeth })
            {
                var buffer = (byte[])expected.Clone();
                var filtered = buffer.AsSpan(1, length);
                PngFilters.Apply(filter, row, above, 3, filtered);
                // TryRemove requires whole pixels. Exercise the kernels directly for every possible tail.
                switch (filter)
                {
                    case PngFilters.Sub:
                        PngFilters.RemoveSub(filtered, 3);
                        break;
                    case PngFilters.Average:
                        PngFilters.RemoveAverage(filtered, above, 3);
                        break;
                    case PngFilters.Paeth:
                        PngFilters.RemovePaeth(filtered, above, 3);
                        break;
                }
                CollectionAssert.AreEqual(expected, buffer, $"filter {filter}, {length} bytes");
            }
        }
    }

    [TestMethod]
    public void AverageAndPaeth_AreRightForAllNeighbors()
    {
        // Two pixels of eight bytes. The second one is 0, so that the filter gives the guess, and only the guess comes back.
        Span<byte> row = stackalloc byte[16], above = stackalloc byte[16], filtered = stackalloc byte[16], expected = stackalloc byte[16];
        for (var neighbors = 0; neighbors < 65536; neighbors++)
        {
            var (up, upLeft) = (neighbors & 0xFF, neighbors >> 8);
            above[..8].Fill((byte)upLeft);
            above[8..].Fill((byte)up);
            for (var left = 0; left < 256; left += 8)
            {
                for (var filter = PngFilters.Average; filter <= PngFilters.Paeth; filter++)
                {
                    row.Clear();
                    for (var i = 0; i < 8; i++)
                    {
                        row[i] = (byte)(left + i);
                        expected[i] = (byte)(left + i - Guess(filter, 0, upLeft, 0));
                        expected[i + 8] = (byte)-Guess(filter, left + i, up, upLeft);
                    }
                    PngFilters.Apply(filter, row, above, 8, filtered);
                    Check(expected, filtered);

                    expected[..8].CopyTo(filtered);
                    filtered[8..].Clear();
                    PngFilters.TryRemove(filter, filtered, above, 8);
                    for (var i = 0; i < 8; i++)
                    {
                        row[i + 8] = (byte)-expected[i + 8];
                    }
                    Check(row, filtered);

                    void Check(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual)
                    {
                        if (!expected.SequenceEqual(actual))
                        {
                            Assert.Fail($"filter {filter}, from {left} at the left, {up} above, {upLeft} above the left: {Convert.ToHexString(actual)} instead of {Convert.ToHexString(expected)}");
                        }
                    }
                }
            }
        }
    }

    // As the specification of PNG writes it.
    private static int Guess(int filter, int a, int b, int c)
    {
        switch (filter)
        {
            case 0:
                return 0;
            case 1:
                return a;
            case 2:
                return b;
            case 3:
                return (a + b) / 2;
            default:
                var p = a + b - c;
                var (pa, pb, pc) = (Math.Abs(p - a), Math.Abs(p - b), Math.Abs(p - c));
                return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }
    }

    [TestMethod]
    public void Encode_KeepsAllPixels()
    {
        var random = new Random(2);
        (BitmapFormat Format, BitmapAlpha Alpha)[] kinds =
        [
            (BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), (BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight),
            (BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque), (BitmapFormat.Bgra8Srgb, BitmapAlpha.Straight),
            (BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque), (BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque),
        ];
        foreach (var (format, alpha) in kinds)
        {
            for (var level = 0; level <= 9; level++)
            {
                foreach (var filter in Enum.GetValues<PngFilter>())
                {
                    var size = new Size32(random.Next(1, 90), random.Next(1, 40));
                    var bitmap = TestImages.CreateSmooth(random, size, format, alpha);
                    var file = bitmap.Encode(new PngEncodeOptions { CompressionLevel = level, Filter = filter });
                    TestImages.AssertEqual(bitmap, Bitmap.Decode(file, new BitmapDecodeOptions { Format = format }), $"{format}, {alpha}, level {level}, {filter}.");
                }
            }
        }
    }

    [TestMethod]
    public void Encode_FiltersMakePhotosSmaller()
    {
        var bitmap = TestImages.CreateSmooth(new Random(3), new(256, 256), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var plain = bitmap.Encode(new PngEncodeOptions { Filter = PngFilter.None }).Length;
        var adaptive = bitmap.Encode(PngEncodeOptions.Default).Length;
        Assert.IsLessThan(plain * 3 / 4, adaptive);
        Assert.IsLessThan(256 * 256 * 3, plain);
    }

    [TestMethod]
    public void Encode_LargeImage()
    {
        // More than one chunk of pixels, and rows that are longer than a batch of the decoder.
        var random = new Random(4);
        var bitmap = TestImages.CreateRandom(random, new(20_000, 5), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        TestImages.AssertEqual(bitmap, Bitmap.Decode(bitmap.Encode(PngEncodeOptions.Default)));
        bitmap = TestImages.CreateRandom(random, new(301, 700), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        TestImages.AssertEqual(bitmap, Bitmap.Decode(bitmap.Encode(PngEncodeOptions.Default)));
    }

    [TestMethod]
    public void Encode_RefusesOptionsOfAnotherFormat()
    {
        var bitmap = new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [1]);
        Assert.ThrowsExactly<ArgumentException>(() => bitmap.Encode(new WrongOptions(BitmapCodecs.Png)));
        Assert.ThrowsExactly<ArgumentException>(() => bitmap.Encode(new WrongOptions(BitmapCodecs.Jpeg)));
        Assert.ThrowsExactly<ArgumentNullException>(() => bitmap.Encode(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PngEncodeOptions { CompressionLevel = 10 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PngEncodeOptions { CompressionLevel = -1 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PngEncodeOptions { Filter = (PngFilter)6 });
    }

    private sealed class WrongOptions(IBitmapCodec codec) : BitmapEncodeOptions
    {
        public override IBitmapCodec Codec => codec;
    }

    [TestMethod]
    public void Orientation_ComesFromExif()
    {
        var random = new Random(5);
        var bitmap = TestImages.CreateRandom(random, new(37, 21), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var file = bitmap.Encode(PngEncodeOptions.Default);
        foreach (var orientation in Enum.GetValues<BitmapOrientation>())
        {
            foreach (var isLittleEndian in new[] { true, false })
            {
                var turned = InsertChunk(file, "eXIf"u8, CreateExif((ushort)orientation, isLittleEndian));
                var info = BitmapInfo.Read(turned);
                Assert.AreEqual(orientation, info.Orientation);
                Assert.AreEqual(bitmap.Size, info.StoredSize);
                TestImages.AssertEqual(bitmap, Bitmap.Decode(turned, new BitmapDecodeOptions { IgnoreOrientation = true }));

                var result = Bitmap.Decode(turned);
                Assert.AreEqual(info.Size, result.Size);
                for (var y = 0; y < bitmap.Height; y++)
                {
                    for (var x = 0; x < bitmap.Width; x++)
                    {
                        var (toX, toY) = TestImages.Turn(orientation, x, y, bitmap.Size);
                        Assert.IsTrue(bitmap.GetRow(y).Slice(x * 4, 4).SequenceEqual(result.GetRow(toY).Slice(toX * 4, 4)), $"{orientation}: {x}, {y}");
                    }
                }
            }
        }

        // An orientation that does not exist changes nothing.
        Assert.AreEqual(BitmapOrientation.Normal, BitmapInfo.Read(InsertChunk(file, "eXIf"u8, CreateExif(9, true))).Orientation);
        Assert.AreEqual(BitmapOrientation.Normal, BitmapInfo.Read(InsertChunk(file, "eXIf"u8, CreateExif(6, true).AsSpan(0, 15))).Orientation);
        Assert.AreEqual(BitmapOrientation.Normal, BitmapInfo.Read(InsertChunk(file, "eXIf"u8, [])).Orientation);
    }

    [TestMethod]
    public void EveryPrefix_IsRefused()
    {
        foreach (var name in new[] { "basn6a08.png", "basi3p04.png", "oi9n2c16.png", "tbbn2c16.png" })
        {
            var data = TestFiles.Read("PngSuite", name);
            var whole = Bitmap.Decode(data);
            var isKnown = false;
            for (var length = 0; length < data.Length - 12; length++)
            {
                var exception = Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(data.AsSpan(0, length)), $"{name}, {length} bytes");
                Assert.AreEqual(length < 8 ? BitmapDecodeError.UnknownFormat : BitmapDecodeError.Damaged, exception.Error);
                if (length >= 8)
                {
                    var hasInfo = BitmapCodecs.Png.TryReadInfo(data.AsSpan(0, length), out var info);
                    Assert.IsTrue(hasInfo || !isKnown);
                    Assert.AreEqual(hasInfo, info is not null);
                    isKnown = hasInfo;
                }
            }

            // The type of the first chunk with pixels is enough.
            var start = data.AsSpan().IndexOf("IDAT"u8) + 4;
            Assert.IsTrue(BitmapCodecs.Png.TryReadInfo(data.AsSpan(0, start), out _));
            Assert.IsFalse(BitmapCodecs.Png.TryReadInfo(data.AsSpan(0, start - 1), out _));

            // The last chunk has nothing in it.
            TestImages.AssertEqual(whole, Bitmap.Decode(data.AsSpan(0, data.Length - 12)));
        }
    }

    [TestMethod]
    public void Chunks_ThatAreUnknownOrDamaged()
    {
        var bitmap = TestImages.CreateSmooth(new Random(6), new(20, 20), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var file = bitmap.Encode(PngEncodeOptions.Default);

        // A chunk that is not needed for the pixels can be unknown or damaged. One that is needed cannot.
        var unknown = InsertChunk(file, "teSt"u8, [1, 2, 3]);
        TestImages.AssertEqual(bitmap, Bitmap.Decode(unknown));
        unknown[33 + 8] ^= 1;
        TestImages.AssertEqual(bitmap, Bitmap.Decode(unknown));
        Assert.AreEqual(BitmapDecodeError.Unsupported, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(InsertChunk(file, "TeSt"u8, []))).Error);
        Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(InsertChunk(file, "IHDR"u8, file.AsSpan(16, 13)))).Error);
    }

    [TestMethod]
    public void Pixels_ThatEndInTheMiddleOfAChunk()
    {
        // The first chunk with pixels is complete, the second one promises more bytes than there are.
        var file = TestFiles.Read("PngSuite", "oi2n2c16.png");
        var second = file.AsSpan().LastIndexOf("IDAT"u8);
        Assert.IsGreaterThan(file.AsSpan().IndexOf("IDAT"u8), second);
        foreach (var length in new uint[] { (uint)file.Length, int.MaxValue, uint.MaxValue })
        {
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(second - 4), length);
            Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file)).Error);
        }
    }

    [TestMethod]
    public void Pixels_ThatNeedADictionary()
    {
        // zlib can start with a dictionary that both sides know. PNG has none.
        var file = TestImages.CreateSmooth(new Random(8), new(9, 9), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight).Encode(PngEncodeOptions.Default);
        var start = file.AsSpan().IndexOf("IDAT"u8);
        var length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(start - 4));
        Assert.AreEqual(0x78, file[start + 4]);
        file[start + 5] = 0xBB;
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(start + 4 + length), Crc32.Compute(file.AsSpan(start, length + 4)));
        Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file)).Error);
    }

    [TestMethod]
    public void Checksums_AreChecked()
    {
        // One wrong bit anywhere in the header or in the compressed pixels is found, and so is a wrong checksum of the pixels themselves.
        var file = TestImages.CreateSmooth(new Random(7), new(9, 9), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight).Encode(PngEncodeOptions.Default);
        var start = file.AsSpan().IndexOf("IDAT"u8) - 4;
        var length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(start));
        for (var i = 12; i < start + 12 + length; i++)
        {
            if (i is >= 33 and < 46)
            {
                continue;
            }
            var damaged = file.ToArray();
            damaged[i] ^= 4;
            Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(damaged), $"byte {i}");
        }

        var wrongAdler = file.ToArray();
        wrongAdler[start + 8 + length - 1] ^= 1;
        BinaryPrimitives.WriteUInt32BigEndian(wrongAdler.AsSpan(start + 8 + length), Crc32.Compute(wrongAdler.AsSpan(start + 4, length + 4)));
        Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(wrongAdler)).Error);
    }

    [TestMethod]
    public void Pixels_InChunksOfAnyLength()
    {
        // The compressed bytes can be split at each place, also inside of the first two and of the checksum. Bytes after the end do no harm.
        var random = new Random(14);
        foreach (var size in new Size32[] { new(1, 1), new(30, 20), new(300, 400) })
        {
            var bitmap = TestImages.CreateSmooth(random, size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
            var file = bitmap.Encode(PngEncodeOptions.Default);
            var start = file.AsSpan().IndexOf("IDAT"u8) - 4;
            var content = new List<byte>();
            for (var position = start; file.AsSpan(position + 4, 4).SequenceEqual("IDAT"u8);)
            {
                var length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(position));
                content.AddRange(file.AsSpan(position + 8, length));
                position += length + 12;
            }
            content.AddRange([1, 2, 3, 4, 5]);
            foreach (var maxLength in new[] { 1, 7, 1000, 100_000 })
            {
                var chunks = new List<byte>();
                for (var position = 0; position < content.Count;)
                {
                    // Empty chunks are allowed.
                    var length = Math.Min(random.Next(maxLength + 1), content.Count - position);
                    chunks.AddRange(CreateChunk("IDAT"u8, CollectionsMarshal.AsSpan(content).Slice(position, length)));
                    position += length;
                }
                TestImages.AssertEqual(bitmap, Bitmap.Decode([.. file.AsSpan(0, start), .. chunks, .. CreateChunk("IEND"u8, [])]), $"{size}, {maxLength}");
            }
        }
    }

    [TestMethod]
    public void Pixels_WithMoreRowsThanTheImage()
    {
        // The image gets two rows less than were compressed. libpng ignores the rest too.
        var bitmap = TestImages.CreateSmooth(new Random(15), new(12, 10), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var file = bitmap.Encode(PngEncodeOptions.Default);
        file[23] = 8;
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(29), Crc32.Compute(file.AsSpan(12, 17)));
        TestImages.AssertEqual(new Bitmap(new(12, 8), bitmap.Format, bitmap.Alpha, bitmap.Pixels[..(12 * 8 * 4)]), Bitmap.Decode(file));
    }

    [TestMethod]
    public void Adler_OfKnownBytes()
    {
        Assert.AreEqual(0x11E60398u, Adler32.Append(Adler32.Start, "Wikipedia"u8));
        Assert.AreEqual(1u, Adler32.Append(Adler32.Start, []));
    }

    [TestMethod]
    [DataRow(Adler32.Start)]
    [DataRow(0xFFF0FFF0u)] // Both sums are one less than the modulus.
    [DataRow(uint.MaxValue)] // Neither sum has been reduced.
    public void Adler_AllPathsMatchDefinition(uint checksum)
    {
        // The largest sums come from 255. Also test unaligned spans and splits inside a block.
        var random = new Random(16);
        var full = new byte[70_000];
        full.AsSpan().Fill(255);
        var other = new byte[70_000];
        random.NextBytes(other);
        int[] edgeLengths = [4095, 4096, 4097, 5503, 5504, 5505, 5535, 5536, 5537, 5551, 5552, 5553, 5567, 11_104, 65_536];
        var offset = checksum == Adler32.Start ? 0 : 1;
        foreach (var bytes in new[] { full, other })
        {
            var randomLengths = Enumerable.Range(0, 200).Select(_ => random.Next(bytes.Length - offset + 1));
            foreach (var length in Enumerable.Range(0, 129).Concat(edgeLengths).Concat(randomLengths))
            {
                var part = random.Next(length + 1);
                var slice = bytes.AsSpan(offset, length);
                var (s1, s2) = (checksum & 0xFFFF, checksum >> 16);
                foreach (var value in slice)
                {
                    s1 = (s1 + value) % 65521;
                    s2 = (s2 + s1) % 65521;
                }
                var expected = s2 << 16 | s1;
                Assert.AreEqual(expected, Adler32.Append(checksum, slice), $"Append {length}");
                Assert.AreEqual(expected, Adler32.AppendScalar(checksum, slice), $"Scalar {length}");
                Assert.AreEqual(expected, Adler32.Append(Adler32.Append(checksum, slice[..part]), slice[part..]), $"{part} of {length}");
                Assert.AreEqual(expected, Adler32.AppendVector128(checksum, slice), $"Vector128 {length}");
                if (System.Runtime.Intrinsics.X86.Ssse3.IsSupported)
                {
                    Assert.AreEqual(expected, Adler32.AppendSsse3(checksum, slice), $"SSSE3 {length}");
                }
                if (System.Runtime.Intrinsics.X86.Avx2.IsSupported)
                {
                    Assert.AreEqual(expected, Adler32.AppendAvx2(checksum, slice), $"AVX2 {length}");
                }
                if (System.Runtime.Intrinsics.X86.Avx512BW.IsSupported)
                {
                    Assert.AreEqual(expected, Adler32.AppendAvx512(checksum, slice), $"AVX512 {length}");
                }
                if (System.Runtime.Intrinsics.Arm.Dp.IsSupported)
                {
                    Assert.AreEqual(expected, Adler32.AppendArm64DotProd(checksum, slice), $"Arm64DotProd {length}");
                }
            }
        }
    }

    [TestMethod]
    public void Checksum_OfKnownBytes()
    {
        Assert.AreEqual(0xCBF43926, Crc32.Compute("123456789"u8));
        Assert.AreEqual(0u, Crc32.Compute([]));
        Assert.AreEqual(0xAE426082, Crc32.Compute("IEND"u8));
    }

    [TestMethod]
    [DataRow(0u)]
    [DataRow(0x89ABCDEFu)]
    [DataRow(uint.MaxValue)]
    public void Crc_AllPathsMatchTables(uint crc)
    {
        var random = new Random(8);
        var bytes = new byte[10_001];
        random.NextBytes(bytes);
        // Every tail after the first and second 256-byte fold, then the ARM64 three-stream boundaries.
        int[] extraLengths = [767, 768, 769, 1024, 3071, 3072, 3073, 3839, 3840, 3841, 4096, 6144, 9999, 10_000];
        foreach (var length in Enumerable.Range(0, 512 + 64).Concat(extraLengths))
        {
            var part = random.Next(length + 1);
            var slice = bytes.AsSpan(crc == 0 ? 0 : 1, length);
            var expected = Crc32.AppendTables(crc, slice);
            Assert.AreEqual(expected, Crc32.Append(crc, slice), $"Append {length}");
            Assert.AreEqual(expected, Crc32.Append(Crc32.Append(crc, slice[..part]), slice[part..]), $"split {part}/{length}");
            if (BitConverter.IsLittleEndian && System.Runtime.Intrinsics.Arm.Crc32.Arm64.IsSupported)
            {
                Assert.AreEqual(expected, Crc32.AppendArm64(crc, slice), $"Arm64 {length}");
            }
            if (System.Runtime.Intrinsics.X86.Pclmulqdq.IsSupported && length >= Crc32.MinVectorLength)
            {
                Assert.AreEqual(expected, Crc32.AppendX64(crc, slice), $"X64 {length}");
            }
            if (System.Runtime.Intrinsics.X86.Avx2.IsSupported && System.Runtime.Intrinsics.X86.Pclmulqdq.V256.IsSupported && length >= Crc32.MinVector256Length)
            {
                Assert.AreEqual(expected, Crc32.AppendX64V256(crc, slice), $"X64V256 {length}");
            }
            if (System.Runtime.Intrinsics.X86.Avx512F.IsSupported && System.Runtime.Intrinsics.X86.Pclmulqdq.V512.IsSupported && length >= Crc32.MinVector512Length)
            {
                Assert.AreEqual(expected, Crc32.AppendX64V512(crc, slice), $"X64V512 {length}");
            }
        }
    }

    // Adds a chunk after the header.
    internal static byte[] InsertChunk(ReadOnlySpan<byte> file, ReadOnlySpan<byte> type, ReadOnlySpan<byte> content)
        => [.. file[..33], .. CreateChunk(type, content), .. file[33..]];

    private static byte[] CreateChunk(ReadOnlySpan<byte> type, ReadOnlySpan<byte> content)
    {
        var chunk = new byte[content.Length + 12];
        BinaryPrimitives.WriteInt32BigEndian(chunk, content.Length);
        type.CopyTo(chunk.AsSpan(4));
        content.CopyTo(chunk.AsSpan(8));
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(content.Length + 8), Crc32.Compute(chunk.AsSpan(4, content.Length + 4)));
        return chunk;
    }

    // One directory with another number before the orientation.
    internal static byte[] CreateExif(ushort orientation, bool isLittleEndian)
    {
        var exif = new byte[8 + 2 + 2 * 12 + 4];
        (isLittleEndian ? "II"u8 : "MM"u8).CopyTo(exif);
        Write16(2, 42);
        Write32(4, 8);
        Write16(8, 2);
        Write16(10, 0x0100);
        Write16(12, 4);
        Write32(14, 1);
        Write32(18, 640);
        Write16(22, 0x0112);
        Write16(24, 3);
        Write32(26, 1);
        Write16(30, orientation);
        return exif;

        void Write16(int position, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(exif.AsSpan(position), isLittleEndian ? value : BinaryPrimitives.ReverseEndianness(value));
        void Write32(int position, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(exif.AsSpan(position), isLittleEndian ? value : BinaryPrimitives.ReverseEndianness(value));
    }
}
