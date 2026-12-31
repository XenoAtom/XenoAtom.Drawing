// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>JPEG files that arrive in parts, and files that are damaged or end too early, but are shown as far as they go.</summary>
[TestClass]
public sealed class PartialJpegTests
{
    private static readonly BitmapDecodeOptions s_incomplete = new() { AllowIncomplete = true };

    [TestMethod]
    public void EachFile_CutAtEachLength()
    {
        var (rowFileCount, scanFileCount) = (0, 0);
        foreach (var path in Directory.GetFiles(TestFiles.GetPath("Jpeg"), "*.jpg").Order(StringComparer.Ordinal))
        {
            var file = File.ReadAllBytes(path);
            var name = Path.GetFileName(path);
            if (name.StartsWith("progressive", StringComparison.Ordinal) || name.StartsWith("planar", StringComparison.Ordinal))
            {
                CheckScans(file, name);
                scanFileCount++;
            }
            else
            {
                CheckRows(file, name);
                rowFileCount++;
            }
        }
        Assert.AreEqual((44, 6), (rowFileCount, scanFileCount));
    }

    // All pixels are in one scan, so a row appears once and stays.
    private static void CheckRows(byte[] file, string name)
    {
        var whole = Bitmap.Decode(file);
        var header = GetPixels(file);

        // The header of the frame. A file with divisors of 16 bits has the second mark.
        var frame = Math.Max(file.AsSpan().IndexOf((byte[])[0xFF, 0xC0]), file.AsSpan().IndexOf((byte[])[0xFF, 0xC1]));
        var unitHeight = Enumerable.Range(0, file[frame + 9]).Max(i => file[frame + 11 + i * 3] & 15) * 8;
        if (file[frame + 9] == 1)
        {
            unitHeight = 8;
        }

        using var decoder = BitmapCodecs.Jpeg.CreateDecoder(BitmapDecodeOptions.Default);
        WritableBitmap? target = null;
        var (unitRowCount, rowCount) = (0, 0);
        for (var length = 1; length <= file.Length; length++)
        {
            // The mark of the end tells that the file is complete, also if the caller does not. So does the last row.
            var message = $"{name}, {length} of {file.Length} bytes";
            var status = decoder.Update(file.AsSpan(length - 1, 1), isFinalBlock: false);
            var isComplete = rowCount == whole.Height || length == file.Length;
            Assert.AreEqual(length < header ? BitmapDecodeStatus.NeedsHeader : isComplete ? BitmapDecodeStatus.Complete : BitmapDecodeStatus.NeedsData, status, message);
            if (length < header)
            {
                continue;
            }

            target ??= decoder.CreateTarget();
            var result = decoder.Decode(0, target);
            var newRowCount = result.Available.Height;
            Assert.AreEqual(newRowCount == 0 ? Rect32.Empty : new(0, 0, whole.Width, newRowCount), result.Available, message);
            Assert.AreEqual(newRowCount == rowCount ? Rect32.Empty : rowCount == 0 ? new(Point32.Zero, whole.Size) : new(0, rowCount, whole.Width, newRowCount), result.Changed, message);
            Assert.AreEqual(newRowCount == whole.Height, result.IsFinal, message);
            Assert.IsGreaterThanOrEqualTo(rowCount, newRowCount, message);
            if (newRowCount != rowCount)
            {
                AssertRows(whole, target.ToBitmap(), newRowCount, message);
            }
            rowCount = newRowCount;

            // The same bytes are a complete file with fewer rows if the header says so. Then the usual way decodes them too.
            if (length % 20 == 0 || length > file.Length - 10)
            {
                while (unitRowCount * unitHeight < whole.Height && HasUnitRows(unitRowCount + 1))
                {
                    unitRowCount++;
                }

                // The last row can wait for the ones below, which are mixed with it
                var expected = Math.Min(unitRowCount * unitHeight, whole.Height);
                Assert.IsTrue(rowCount == expected || expected < whole.Height && rowCount == expected - 1, $"{message}: {rowCount} rows instead of {expected}");
            }

            bool HasUnitRows(int count)
            {
                byte[] part = [.. file.AsSpan(0, length), 0xFF, 0xD9];
                BinaryPrimitives.WriteUInt16BigEndian(part.AsSpan(frame + 5), (ushort)Math.Min(whole.Height, count * unitHeight));
                try
                {
                    Bitmap.Decode(part);
                    return true;
                }
                catch (BitmapDecodeException)
                {
                    return false;
                }
            }

            // From the first byte on, and as a file that ends there
            if (length % 100 == 0)
            {
                CheckEnd(file.AsSpan(0, length), whole, rowCount, message);
            }
        }
    }

    private static void CheckEnd(ReadOnlySpan<byte> file, Bitmap whole, int rowCount, string message)
    {
        using var decoder = BitmapCodecs.Jpeg.CreateDecoder(s_incomplete);
        decoder.Update(file, isFinalBlock: true);
        var target = decoder.CreateTarget();
        var result = decoder.Decode(0, target);
        Assert.AreEqual(rowCount, result.Available.Height, message);
        Assert.IsTrue(result.IsFinal, message);
        if (rowCount == 0)
        {
            var data = file.ToArray();
            Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(data, s_incomplete), message).Error);
            return;
        }
        AssertRows(whole, target.ToBitmap(), rowCount, message);
        var bitmap = Bitmap.Decode(file, s_incomplete);
        Assert.IsTrue(whole.Pixels[..(rowCount * whole.Stride)].SequenceEqual(bitmap.Pixels[..(rowCount * whole.Stride)]), message);
        Assert.IsFalse(bitmap.Pixels[(rowCount * whole.Stride)..].ContainsAnyExcept((byte)0), message);
    }

    // The target has no alpha, so the rest is black
    private static void AssertRows(Bitmap whole, Bitmap actual, int rowCount, string message)
    {
        var length = rowCount * whole.Stride;
        Assert.IsTrue(whole.Pixels[..length].SequenceEqual(actual.Pixels[..length]), message);
        for (; length < whole.Pixels.Length; length += 4)
        {
            Assert.AreEqual(0xFF000000, BinaryPrimitives.ReadUInt32LittleEndian(actual.Pixels[length..]), message);
        }
    }

    // The first scan of each component gives all pixels, and each further one more details.
    private static void CheckScans(byte[] file, string name)
    {
        var whole = Bitmap.Decode(file);
        var all = new Rect32(Point32.Zero, whole.Size);
        var header = GetPixels(file);
        using var decoder = BitmapCodecs.Jpeg.CreateDecoder(BitmapDecodeOptions.Default);
        WritableBitmap? target = null;
        var (changeCount, lastError) = (0, double.PositiveInfinity);
        for (var length = 1; length <= file.Length; length++)
        {
            var message = $"{name}, {length} of {file.Length} bytes";
            var status = decoder.Update(file.AsSpan(length - 1, 1), isFinalBlock: false);
            Assert.AreEqual(length < header ? BitmapDecodeStatus.NeedsHeader : length < file.Length ? BitmapDecodeStatus.NeedsData : BitmapDecodeStatus.Complete, status, message);
            if (length < header)
            {
                continue;
            }

            target ??= decoder.CreateTarget();
            var result = decoder.Decode(0, target);
            Assert.AreEqual(changeCount > 0 || !result.Changed.IsEmpty ? all : Rect32.Empty, result.Available, message);
            Assert.AreEqual(length == file.Length, result.IsFinal, message);
            if (result.Changed.IsEmpty)
            {
                continue;
            }

            // The mark after the scan has arrived. With the mark of the end instead, it is a file that leaves out the other details.
            changeCount++;
            Assert.AreEqual(all, result.Changed, message);
            byte[] part = [.. file.AsSpan(0, length - 2), 0xFF, 0xD9];
            var preview = target.ToBitmap();
            TestImages.AssertEqual(Bitmap.Decode(part), preview, message);
            var error = GetError(preview, whole);
            Assert.IsLessThanOrEqualTo(lastError, error, message);
            lastError = error;

            // The file as far as it goes, also with half of the next scan
            using var other = BitmapCodecs.Jpeg.CreateDecoder(s_incomplete);
            other.Update(file.AsSpan(0, Math.Min(file.Length, length + 100)), isFinalBlock: true);
            var last = other.CreateTarget();
            Assert.AreEqual(new() { Available = all, Changed = all, IsFinal = true }, other.Decode(0, last), message);
        }
        Assert.AreEqual(0, lastError, name);
        var scanCount = JpegTests.GetScans(file).Length - 1;
        Assert.AreEqual(name.StartsWith("planar", StringComparison.Ordinal) ? 1 : scanCount, changeCount, name);
    }

    private static double GetError(Bitmap first, Bitmap second)
    {
        var sum = 0.0;
        for (var i = 0; i < first.Pixels.Length; i++)
        {
            sum += Math.Pow(first.Pixels[i] - second.Pixels[i], 2);
        }
        return sum;
    }

    // Where the bits of the first scan start
    private static int GetPixels(ReadOnlySpan<byte> file)
    {
        var scan = file.IndexOf((byte[])[0xFF, 0xDA]);
        return scan + 2 + BinaryPrimitives.ReadUInt16BigEndian(file[(scan + 2)..]);
    }

    [TestMethod]
    [DataRow("420.jpg")]
    [DataRow("progressive-420.jpg")]
    [DataRow("gray-restart.jpg")]
    public void SmallerAndTurned_IsTheSameAsAtOnce(string name)
    {
        var random = new Random(7);
        foreach (var orientation in Enum.GetValues<BitmapOrientation>())
        {
            var file = JpegTests.InsertExif(TestFiles.Read("Jpeg", name), orientation);
            foreach (var size in (Size32[])[default, new(60, 0), new(0, 30), new(1, 1)])
            {
                var options = new BitmapDecodeOptions { MinSize = size, Format = BitmapFormat.Bgra8Srgb };
                var whole = Bitmap.Decode(file, options);
                using var decoder = BitmapCodecs.Jpeg.CreateDecoder(options);
                WritableBitmap? target = null;
                var result = default(BitmapDecodeResult);
                for (var length = 0; length < file.Length;)
                {
                    var part = file.AsSpan(length, Math.Min(file.Length - length, random.Next(1, 500)));
                    length += part.Length;
                    if (decoder.Update(part, isFinalBlock: length == file.Length) != BitmapDecodeStatus.NeedsHeader)
                    {
                        target ??= decoder.CreateTarget();
                        result = decoder.Decode(0, target);
                    }
                }
                Assert.IsTrue(result.IsFinal);
                TestImages.AssertEqual(whole, target!.ToBitmap(), $"{orientation}, {size}");
            }
        }
    }

    [TestMethod]
    [DataRow("422-restart-rows.jpg")]
    [DataRow("progressive-steps.jpg")]
    public void AnotherTarget_GetsAllRows(string name)
    {
        var file = TestFiles.Read("Jpeg", name);
        var whole = Bitmap.Decode(file);
        using var decoder = BitmapCodecs.Jpeg.CreateDecoder(BitmapDecodeOptions.Default);
        decoder.Update(file.AsSpan(0, file.Length * 3 / 5), isFinalBlock: false);
        var (first, second) = (decoder.CreateTarget(), decoder.CreateTarget());
        var area = decoder.Decode(0, first).Available;
        Assert.IsFalse(area.IsEmpty);
        Assert.AreEqual(new() { Available = area, Changed = new(Point32.Zero, whole.Size) }, decoder.Decode(0, second));
        TestImages.AssertEqual(first.ToBitmap(), second.ToBitmap());

        decoder.Update(file.AsSpan(file.Length * 3 / 5), isFinalBlock: true);
        foreach (var target in (WritableBitmap[])[first, second, first, second])
        {
            using (var writer = target.LockWrite())
            {
                writer.GetRow(3).Fill(77);
            }
            Assert.AreEqual(new() { Available = new(Point32.Zero, whole.Size), Changed = new(Point32.Zero, whole.Size), IsFinal = true }, decoder.Decode(0, target));
            TestImages.AssertEqual(whole, target.ToBitmap());
        }
    }

    [TestMethod]
    [DataRow("420-restart-units.jpg")]
    [DataRow("progressive-444-restart.jpg")]
    public async Task AStop_LosesNothing(string name)
    {
        var file = TestFiles.Read("Jpeg", name);
        var whole = Bitmap.Decode(file);
        for (var i = 0; i < 100; i++)
        {
            using var decoder = BitmapCodecs.Jpeg.CreateDecoder(BitmapDecodeOptions.Default);
            decoder.Update(file, isFinalBlock: true);
            var target = decoder.CreateTarget();
            using var stop = new CancellationTokenSource();
            var other = Task.Run(() =>
            {
                Thread.SpinWait(i * 20);
                stop.Cancel();
            });
            try
            {
                decoder.Decode(0, target, stop.Token);
            }
            catch (OperationCanceledException)
            {
            }
            await other;
            Assert.IsTrue(decoder.Decode(0, target).IsFinal);
            TestImages.AssertEqual(whole, target.ToBitmap());
        }
    }

    [TestMethod]
    public void DamagedBlock_InEitherHalfOfAPair_DiscardsTheRow()
    {
        var file = TestFiles.Read("Jpeg", "422-restart-rows.jpg");
        var whole = Bitmap.Decode(file);
        var start = file.AsSpan().IndexOf((byte[])[0xFF, 0xD0]) + 2;
        // After the restart, give either no block or one flat Y block (00 1010), then an invalid all-ones DC code.
        foreach (var prefix in new byte[][] { [], [0x2B] })
        {
            byte[] damaged = [.. file.AsSpan(0, start), .. prefix, 0xFF, 0, 0xFF, 0, 0xFF, 0xD9];
            Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(damaged)).Error);
            CheckEnd(damaged, whole, 8, prefix.Length == 0 ? "first block" : "second block");
        }
    }

    [TestMethod]
    public void DamagedPixels_EndTheImage()
    {
        // The second mark of a new start is missing, so nobody knows where the units after it belong
        var file = TestFiles.Read("Jpeg", "422-restart-rows.jpg");
        var whole = Bitmap.Decode(file);
        var mark = file.AsSpan().IndexOf((byte[])[0xFF, 0xD3]);
        byte[] damaged = [.. file.AsSpan(0, mark), .. file.AsSpan(mark + 2)];
        Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(damaged)).Error);
        var part = Bitmap.Decode(damaged, s_incomplete);
        Assert.AreEqual(BitmapAlpha.Straight, part.Alpha);
        var length = 4 * 8 * whole.Stride;
        Assert.IsTrue(whole.Pixels[..length].SequenceEqual(part.Pixels[..length]));
        Assert.IsFalse(part.Pixels[length..].ContainsAnyExcept((byte)0));

        // The damage is known as soon as it arrives, and the target keeps the rows before it
        using var decoder = BitmapCodecs.Jpeg.CreateDecoder(BitmapDecodeOptions.Default);
        decoder.Update(damaged.AsSpan(0, damaged.Length - 10), isFinalBlock: false);
        var target = decoder.CreateTarget();
        for (var i = 0; i < 2; i++)
        {
            Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => decoder.Decode(0, target)).Error);
        }
        AssertRows(whole, target.ToBitmap(), 32, "");
    }

    [TestMethod]
    public void DamagedDetails_LeaveTheOthers()
    {
        // A scan that is there twice
        var scans = JpegTests.GetScans(TestFiles.Read("Jpeg", "progressive-steps.jpg"));
        byte[] damaged = [.. scans[..7].Concat(scans[6..]).SelectMany(part => part)];
        byte[] shorter = [.. scans[..7].SelectMany(part => part), 0xFF, 0xD9];
        Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(damaged)).Error);
        TestImages.AssertEqual(Bitmap.Decode(shorter), Bitmap.Decode(damaged, s_incomplete));
    }

    [TestMethod]
    public void NewRows_AllocateNothing()
    {
        var file = TestImages.CreateSmooth(new Random(5), new(300, 900), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque).Encode(new JpegEncodeOptions());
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
            decoder = BitmapCodecs.Jpeg.CreateDecoder(BitmapDecodeOptions.Default);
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
}
