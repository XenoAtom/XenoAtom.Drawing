// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Compression;
using XenoAtom.Drawing.Codecs;
using XenoAtom.Drawing.Codecs.Png;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>PNG files that arrive in parts, and files that are damaged or end too early, but are shown as far as they go.</summary>
[TestClass]
public sealed class PartialPngTests
{
    // The passes of an interlaced file, as the specification of PNG shows them for the upper left 8 × 8 pixels
    private static readonly string[] s_passes = ["16462646", "77777777", "56565656", "77777777", "36463646", "77777777", "56565656", "77777777"];

    // The distance between the pixels that are known after each pass
    private static readonly (int X, int Y)[] s_grids = [(8, 8), (4, 8), (4, 4), (2, 4), (2, 2), (1, 2), (1, 1)];

    private static readonly BitmapDecodeOptions s_stored = new() { IgnoreOrientation = true };
    private static readonly BitmapDecodeOptions s_incomplete = new() { IgnoreOrientation = true, AllowIncomplete = true };

    [TestMethod]
    public void EachFileOfTheSuite_CutAtEachLength()
    {
        var count = 0;
        foreach (var path in Directory.GetFiles(TestFiles.GetPath("PngSuite"), "*.png").Order(StringComparer.Ordinal))
        {
            // Those whose names start with an x are damaged
            var name = Path.GetFileName(path);
            if (!name.StartsWith('x'))
            {
                CheckEachLength(File.ReadAllBytes(path), name);
                count++;
            }
        }
        Assert.AreEqual(162, count);
    }

    private static void CheckEachLength(byte[] file, string name)
    {
        var header = PngHeader.Read(file);
        var whole = Bitmap.Decode(file, s_stored);
        var last = file.AsSpan().LastIndexOf("IDAT"u8);
        var pixelsEnd = last + 8 + BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(last - 4));
        using var growing = BitmapCodecs.Png.CreateDecoder(s_stored);
        WritableBitmap? target = null;
        for (var length = 0; length <= file.Length; length++)
        {
            var message = $"{name}, {length} of {file.Length} bytes";
            var isComplete = length == file.Length;
            var status = growing.Update(length == 0 ? [] : file.AsSpan(length - 1, 1), isComplete);
            Assert.AreEqual(isComplete ? BitmapDecodeStatus.Complete : length < header.DataStart + 8 ? BitmapDecodeStatus.NeedsHeader : status, status, message);
            if (status == BitmapDecodeStatus.NeedsHeader)
            {
                Assert.IsNull(growing.Info, message);
                continue;
            }

            target ??= growing.CreateTarget();
            var result = growing.Decode(0, target);
            if (length % 4 != 0 && length < file.Length - 20)
            {
                continue; // The expected pixels take much longer than the next bytes, and what is wrong once stays wrong
            }
            var (expected, area) = GetArrived(file.AsSpan(0, length), header, whole, target.Alpha);
            Assert.AreEqual(area, result.Available, message);
            Assert.AreEqual(length >= pixelsEnd, result.IsFinal, message);
            var actual = target.ToBitmap();
            TestImages.AssertEqual(expected, actual, message);

            // At some lengths, also from the first byte on, and as a file that ends there
            if (length % 12 == 0 || length > file.Length - 20)
            {
                using var fresh = BitmapCodecs.Png.CreateDecoder(s_incomplete);
                fresh.Update(file.AsSpan(0, length), isFinalBlock: length % 2 == 0);
                var other = fresh.CreateTarget();
                Assert.AreEqual(area, fresh.Decode(0, other).Available, message);
                TestImages.AssertEqual(expected, other.ToBitmap(), message);

                // Here the missing part is transparent, also if the file has no alpha
                CheckIncomplete(file.AsSpan(0, length), GetArrived(file.AsSpan(0, length), header, whole, BitmapAlpha.Straight).Bitmap, area, message);
            }
        }
        Assert.IsTrue(growing.GetFrame(0).IsComplete, name);
        Assert.IsTrue(whole.Pixels.SequenceEqual(target!.ToBitmap().Pixels), name);
    }

    private static void CheckIncomplete(ReadOnlySpan<byte> file, Bitmap expected, Rect32 area, string message)
    {
        if (area.IsEmpty)
        {
            var data = file.ToArray();
            Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(data, s_incomplete), message).Error);
            return;
        }
        var bitmap = Bitmap.Decode(file, s_incomplete);
        Assert.IsTrue(expected.Pixels.SequenceEqual(bitmap.Pixels), message);
        Assert.IsTrue(area.Height == bitmap.Height || bitmap.Alpha == BitmapAlpha.Straight, message);
    }

    // What a file shows as far as it goes, straight from the definitions
    private static (Bitmap Bitmap, Rect32 Area) GetArrived(ReadOnlySpan<byte> file, PngHeader header, Bitmap whole, BitmapAlpha alpha)
    {
        var rest = GetInflatedLength(file, header.DataStart);
        var (width, height) = header.Size;
        var hasArrived = new bool[width * height];
        for (var pass = '1'; pass <= (header.IsInterlaced ? '7' : '1'); pass++)
        {
            for (var y = 0; y < height; y++)
            {
                var columns = Enumerable.Range(0, width).Where(x => !header.IsInterlaced || s_passes[y % 8][x % 8] == pass).ToArray();
                if (columns.Length > 0)
                {
                    rest -= header.GetRowLength(columns.Length) + 1;
                    Array.ForEach(columns, x => hasArrived[y * width + x] = rest >= 0);
                }
            }
        }

        // Each pixel shows the nearest one on the finest grid that has it
        var rowCount = 0;
        var pixels = new byte[whole.Pixels.Length];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                for (var i = 6; i >= (header.IsInterlaced ? 0 : 6); i--)
                {
                    var (gridX, gridY) = s_grids[i];
                    var (fromX, fromY) = (x - x % gridX, y - y % gridY);
                    if (hasArrived[fromY * width + fromX])
                    {
                        whole.GetRow(fromY).Slice(fromX * 4, 4).CopyTo(pixels.AsSpan((y * width + x) * 4));
                        rowCount = y + 1;
                        break;
                    }
                }
            }
        }
        return (new Bitmap(header.Size, whole.Format, alpha, pixels), rowCount == 0 ? Rect32.Empty : new(0, 0, width, rowCount));
    }

    // How many bytes of rows the pixels of a file give
    private static long GetInflatedLength(ReadOnlySpan<byte> file, int position)
    {
        var content = new MemoryStream();
        while (file.Length - position >= 8 && file.Slice(position + 4, 4).SequenceEqual("IDAT"u8))
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(file[position..]);
            content.Write(file.Slice(position + 8, Math.Min(length, file.Length - position - 8)));
            position = Math.Min(file.Length, position + 12 + length);
        }

        content.Position = 0;
        var result = 0L;
        try
        {
            using var stream = new ZLibStream(content, CompressionMode.Decompress);
            var buffer = new byte[1000];
            while (stream.Read(buffer) is > 0 and var count)
            {
                result += count;
            }
        }
        catch (InvalidDataException)
        {
            // It ends too early
        }
        return result;
    }

    [TestMethod]
    public void LargeFile_ChangesOnlyNewRows()
    {
        // Several batches of rows, in several chunks
        var random = new Random(3);
        var stored = TestImages.CreateSmooth(random, new(211, 503), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var file = stored.Encode(new PngEncodeOptions());
        foreach (var orientation in Enum.GetValues<BitmapOrientation>())
        {
            var turned = PngTests.InsertChunk(file, "eXIf"u8, PngTests.CreateExif((ushort)orientation, true));
            var whole = Bitmap.Decode(turned);
            using var decoder = BitmapCodecs.Png.CreateDecoder(BitmapDecodeOptions.Default);
            WritableBitmap? target = null;
            var (length, rowCount) = (0, 0);
            while (length < turned.Length)
            {
                var part = turned.AsSpan(length, Math.Min(turned.Length - length, random.Next(1, 20_000)));
                length += part.Length;
                if (decoder.Update(part, length == turned.Length) == BitmapDecodeStatus.NeedsHeader)
                {
                    continue;
                }

                target ??= decoder.CreateTarget();
                Assert.AreEqual(whole.Size, target.Size);
                var revision = target.Revision;
                var result = decoder.Decode(0, target);
                var area = result.Available;
                var after = target.ToBitmap();
                var newRowCount = area.Width * area.Height / stored.Width;
                Assert.AreEqual(GetArea(orientation, stored.Size, 0, newRowCount), area);

                // The first time, the rest is made transparent, so all of it counts as changed
                Assert.AreEqual(rowCount == 0 && newRowCount > 0 ? new Rect32(Point32.Zero, whole.Size) : GetArea(orientation, stored.Size, rowCount, newRowCount), result.Changed);
                using (var reader = target.LockRead())
                {
                    Assert.AreEqual(result.Changed, reader.GetChangesSince(revision));
                }
                rowCount = newRowCount;
                for (var y = 0; y < whole.Height; y++)
                {
                    for (var x = 0; x < whole.Width; x++)
                    {
                        var pixel = after.GetRow(y).Slice(x * 4, 4);
                        Assert.IsTrue(pixel.SequenceEqual(area.Contains(new Rect32(x, y, x + 1, y + 1)) ? whole.GetRow(y).Slice(x * 4, 4) : new byte[4]), $"{orientation}: {x}, {y}");
                    }
                }
            }
            Assert.AreEqual(stored.Height, rowCount);

            // Nothing is new
            var last = target!.Revision;
            Assert.AreEqual(new() { Available = new(Point32.Zero, whole.Size), IsFinal = true }, decoder.Decode(0, target));
            Assert.AreEqual(last, target.Revision);
        }
    }

    private static Rect32 GetArea(BitmapOrientation orientation, Size32 storedSize, int start, int end)
    {
        if (start >= end)
        {
            return Rect32.Empty;
        }
        var (firstX, firstY) = TestImages.Turn(orientation, 0, start, storedSize);
        var (lastX, lastY) = TestImages.Turn(orientation, storedSize.Width - 1, end - 1, storedSize);
        return new(Math.Min(firstX, lastX), Math.Min(firstY, lastY), Math.Max(firstX, lastX) + 1, Math.Max(firstY, lastY) + 1);
    }

    [TestMethod]
    [DataRow("basn6a08.png")]
    [DataRow("basi6a16.png")]
    [DataRow("tbbn2c16.png")]
    public void AnotherTarget_GetsAllRows(string name)
    {
        var file = TestFiles.Read("PngSuite", name);
        var whole = Bitmap.Decode(file);
        using var decoder = BitmapCodecs.Png.CreateDecoder(BitmapDecodeOptions.Default);
        decoder.Update(file.AsSpan(0, file.Length * 3 / 5), isFinalBlock: false);
        var first = decoder.CreateTarget();
        var area = decoder.Decode(0, first).Available;
        Assert.IsFalse(area.IsEmpty);

        // It had other pixels before
        var second = decoder.CreateTarget();
        Fill(second);
        Assert.AreEqual(new() { Available = area, Changed = new(Point32.Zero, whole.Size) }, decoder.Decode(0, second));
        TestImages.AssertEqual(first.ToBitmap(), second.ToBitmap());

        // Somebody writes into the target
        Fill(second);
        Assert.AreEqual(new() { Available = area, Changed = new(Point32.Zero, whole.Size) }, decoder.Decode(0, second));
        TestImages.AssertEqual(first.ToBitmap(), second.ToBitmap());

        // In turns, also after the end
        decoder.Update(file.AsSpan(file.Length * 3 / 5), isFinalBlock: true);
        foreach (var target in (WritableBitmap[])[first, second, first, second])
        {
            Fill(target);
            Assert.AreEqual(new Rect32(Point32.Zero, whole.Size), decoder.Decode(0, target).Available);
            Assert.IsTrue(whole.Pixels.SequenceEqual(target.ToBitmap().Pixels));
        }

        static void Fill(WritableBitmap bitmap)
        {
            using var writer = bitmap.LockWrite();
            for (var y = 0; y < bitmap.Height; y++)
            {
                writer.GetRow(y).Fill(77);
            }
        }
    }

    [TestMethod]
    public void EachFormat_OfTheTarget()
    {
        foreach (var name in new[] { "basn6a08.png", "basi4a08.png", "basn2c08.png", "tbbn3p08.png", "g10n2c08.png" })
        {
            var file = TestFiles.Read("PngSuite", name);
            using var decoder = BitmapCodecs.Png.CreateDecoder(BitmapDecodeOptions.Default);
            decoder.Update(file, isFinalBlock: true);
            foreach (var format in Enum.GetValues<BitmapFormat>())
            {
                var whole = Bitmap.Decode(file, new() { Format = format });
                foreach (var alpha in Enum.GetValues<BitmapAlpha>())
                {
                    if (alpha != BitmapAlpha.Opaque && !format.HasAlpha || alpha == BitmapAlpha.Opaque && format.HasAlpha && decoder.Info!.HasAlpha)
                    {
                        continue;
                    }
                    var target = new WritableBitmap(decoder.DecodedSize, format, alpha);
                    decoder.Decode(0, target);
                    var actual = target.ToBitmap();
                    if (alpha is BitmapAlpha.PremultipliedLinear or BitmapAlpha.PremultipliedEncoded)
                    {
                        // The detour over another bitmap also rounds the colors and the alpha before they are multiplied
                        AssertClose(Bitmap.Decode(file, new() { Format = BitmapFormat.RgbaF16Linear }).ConvertTo(format, alpha), actual, $"{name}, {format}");
                    }
                    else
                    {
                        Assert.IsTrue(whole.ConvertTo(format, alpha).Pixels.SequenceEqual(actual.Pixels), $"{name}, {format}, {alpha}");
                    }
                }
            }
        }

        // Neighbors among the half floats have neighboring bits
        static void AssertClose(Bitmap expected, Bitmap actual, string message)
        {
            var isHalf = expected.Format == BitmapFormat.RgbaF16Linear;
            for (var i = 0; i < expected.Pixels.Length; i += isHalf ? 2 : 1)
            {
                var difference = isHalf
                    ? BinaryPrimitives.ReadInt16LittleEndian(expected.Pixels[i..]) - BinaryPrimitives.ReadInt16LittleEndian(actual.Pixels[i..])
                    : expected.Pixels[i] - actual.Pixels[i];
                Assert.IsLessThanOrEqualTo(isHalf ? 2 : 1, Math.Abs(difference), $"{message}, byte {i}");
            }
        }
    }

    [TestMethod]
    public void DamagedPixels_EndTheImage()
    {
        var bitmap = TestImages.CreateSmooth(new Random(4), new(100, 300), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var file = bitmap.Encode(new PngEncodeOptions());
        var start = file.AsSpan().IndexOf("IDAT"u8) + 4;

        // Only the checksum is wrong: all pixels can be shown
        var damaged = file.ToArray();
        damaged[start + BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(start - 8))] ^= 1;
        AssertRefused(damaged);
        Assert.IsTrue(bitmap.Pixels.SequenceEqual(Bitmap.Decode(damaged, s_incomplete).Pixels));

        // The rows before the damage are the right ones. What comes after it, nobody knows.
        damaged = file.ToArray();
        var middle = file.Length / 2;
        damaged.AsSpan(middle, 20).Fill(0xFF);
        AssertRefused(damaged);
        var part = Bitmap.Decode(damaged, s_incomplete);
        var (_, area) = GetArrived(file.AsSpan(0, middle), PngHeader.Read(file), bitmap, BitmapAlpha.Straight);
        Assert.IsGreaterThan(50, area.Height);
        Assert.IsTrue(bitmap.Pixels[..(area.Height * bitmap.Stride)].SequenceEqual(part.Pixels[..(area.Height * bitmap.Stride)]));

        // A decoder that does not allow it says so again and again, and the target keeps the rows before the damage
        using var decoder = BitmapCodecs.Png.CreateDecoder(BitmapDecodeOptions.Default);
        decoder.Update(file.AsSpan(0, middle), isFinalBlock: false);
        var target = decoder.CreateTarget();
        Assert.AreEqual(area, decoder.Decode(0, target).Available);
        decoder.Update(damaged.AsSpan(middle), isFinalBlock: false);
        for (var i = 0; i < 2; i++)
        {
            Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => decoder.Decode(0, target)).Error);
        }
        Assert.IsTrue(bitmap.Pixels[..(area.Height * bitmap.Stride)].SequenceEqual(target.ToBitmap().Pixels[..(area.Height * bitmap.Stride)]));

        static void AssertRefused(byte[] data) => Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(data)).Error);
    }

    [TestMethod]
    public void AChunkWithAWrongLength_LosesNoRowBeforeIt()
    {
        // Each byte of the file gives many rows, so what one call decompresses ends at any place.
        var bitmap = Bitmap.Create(new(100, 1000), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(255));
        var file = bitmap.Encode(new PngEncodeOptions());
        var start = file.AsSpan().IndexOf("IDAT"u8);
        var length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(start - 4));
        var rowCounts = new HashSet<int>();
        for (var split = 1; split < length; split++)
        {
            // The first bytes in a chunk of their own, and then one with a length that no chunk can have
            byte[] first = [.. file.AsSpan(0, start - 4), .. ToBytes((uint)split), .. file.AsSpan(start, 4 + split), .. ToBytes(Crc32.Compute(file.AsSpan(start, 4 + split)))];
            byte[] rest = [.. ToBytes(0x80000000), .. file.AsSpan(start, 4), .. file.AsSpan(start + 4 + split)];

            using var decoder = BitmapCodecs.Png.CreateDecoder(s_incomplete);
            decoder.Update(first, isFinalBlock: false);
            var target = decoder.CreateTarget();
            decoder.Decode(0, target);
            decoder.Update(rest, isFinalBlock: true);
            var expected = decoder.Decode(0, target);

            using var other = BitmapCodecs.Png.CreateDecoder(s_incomplete);
            other.Update([.. first, .. rest], isFinalBlock: true);
            Assert.AreEqual(expected.Available, other.Decode(0, other.CreateTarget()).Available, $"{split} of {length} bytes");
            rowCounts.Add(expected.Available.Height);
        }
        Assert.IsGreaterThan(100, rowCounts.Count);

        static byte[] ToBytes(uint value)
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
            return bytes;
        }
    }

    [TestMethod]
    public void AStop_LosesNoRow()
    {
        var file = TestFiles.Read("PngSuite", "PngSuite.png");
        var header = PngHeader.Read(file);
        var sink = new StoppingSink(header);
        using var source = PngDecoder.CreateSource(header, BitmapDecodeOptions.Default);
        var stopCount = 0;
        while (!source.IsFinished)
        {
            using var stop = new CancellationTokenSource();
            sink.Stop = stop;
            try
            {
                source.Read(file, isComplete: true, sink, stop.Token);
            }
            catch (OperationCanceledException)
            {
                stopCount++;
            }
            Assert.IsLessThan(100, stopCount);
        }
        Assert.IsGreaterThan(0, stopCount);

        var whole = new StoppingSink(header);
        using var other = PngDecoder.CreateSource(header, BitmapDecodeOptions.Default);
        other.Read(file, isComplete: true, whole, default);
        Assert.IsTrue(whole.Rows.SequenceEqual(sink.Rows));
    }

    [TestMethod]
    public void NewRows_AllocateNothing()
    {
        var file = TestImages.CreateSmooth(new Random(5), new(300, 900), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque).Encode(new PngEncodeOptions());
        var length = file.Length / 100;
        BitmapDecoder? decoder = null;
        WritableBitmap? target = null;
        var height = 0;
        Assert.AreEqual(0, AllocatedBytes.Count(DecodeTheFirst, DecodeTheOthers));
        Assert.IsGreaterThan(700, height);
        decoder!.Dispose();

        void DecodeTheFirst()
        {
            decoder?.Dispose();
            decoder = BitmapCodecs.Png.CreateDecoder(BitmapDecodeOptions.Default);
            decoder.Update(file.AsSpan(0, length * 20), isFinalBlock: false);
            target = decoder.CreateTarget();
            height = decoder.Decode(0, target).Available.Height;
            AllocatedBytes.FillPool(2 * file.Length); // The copy of the file grows into memory that somebody else has used
        }

        void DecodeTheOthers()
        {
            for (var i = 20; i < 100; i++)
            {
                decoder!.Update(file.AsSpan(length * i, length), isFinalBlock: false);
                height = decoder.Decode(0, target!).Available.Height;
            }
        }
    }

    /// <summary>Keeps the rows, and stops the decoder in the middle.</summary>
    private sealed class StoppingSink(PngHeader header) : RowSink
    {
        private readonly int _rowLength = header.Size.Width * PngSamples.GetLayout(header).BytesPerPixel;
        private int _row;

        public byte[] Rows { get; } = new byte[header.Size.Width * PngSamples.GetLayout(header).BytesPerPixel * header.Size.Height];

        public CancellationTokenSource? Stop { get; set; }

        public override Span<byte> GetRow() => Rows.AsSpan(_row * _rowLength, _rowLength);

        public override void EndRow()
        {
            if (++_row % 100 == 0)
            {
                Stop?.Cancel();
            }
        }

        public override void Restart() => _row = 0;
    }
}
