// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using XenoAtom.Drawing.Codecs;
using XenoAtom.Drawing.Codecs.WebP;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>
/// WebP files of the encoder of libwebp, whose decoder has given the expected pixels, and others that a random encoder makes. The expected frames of an
/// animation come from a plain model of the specification.
/// </summary>
[TestClass]
public sealed class WebPTests
{
    private static readonly BitmapDecodeOptions s_incomplete = new() { AllowIncomplete = true };

    private static IEnumerable<(string Name, Size32 Size, string Hash)> Samples
        => File.ReadLines(TestFiles.GetPath("WebP", "samples.txt")).Select(static line => line.Split(' ')).Select(static parts =>
        {
            var size = parts[1].Split('x');
            return (parts[0], new Size32(int.Parse(size[0], CultureInfo.InvariantCulture), int.Parse(size[1], CultureInfo.InvariantCulture)), parts[2]);
        });

    [TestMethod]
    public void FilesOfLibwebp_GiveItsPixels()
    {
        var count = 0;
        foreach (var (name, size, hash) in Samples)
        {
            var file = TestFiles.Read("WebP", name);
            var info = BitmapInfo.Read(file);
            Assert.AreEqual("WebP", info.Codec.Name, name);
            Assert.AreEqual(size, info.Size, name);
            Assert.AreEqual(name.Contains("alpha", StringComparison.Ordinal), info.HasAlpha, name);

            // A bitmap forgets that it could be transparent if it is not. The numbers stay the same.
            var bitmap = Bitmap.Decode(file);
            Assert.AreEqual(BitmapFormat.Rgba8Srgb, bitmap.Format, name);
            Assert.AreEqual(hash, TestFiles.Hash(bitmap.Pixels), name);
            count++;
        }
        Assert.AreEqual(60, count);
    }

    // Each file arrives byte by byte. Its rows come from top to bottom, and never change again.
    [TestMethod]
    public void FilesOfLibwebp_CutAtEachLength()
    {
        foreach (var (name, _, _) in Samples)
        {
            var file = TestFiles.Read("WebP", name);
            var whole = Bitmap.Decode(file);
            var end = file.Length;
            using var decoder = BitmapCodecs.WebP.CreateDecoder(BitmapDecodeOptions.Default);
            WritableBitmap? target = null;
            var rowCount = 0;
            for (var length = 1; length <= end; length++)
            {
                var message = $"{name}, {length} of {end} bytes";
                var status = decoder.Update(file.AsSpan(length - 1, 1), isFinalBlock: length == end);
                if (status == BitmapDecodeStatus.NeedsHeader)
                {
                    Assert.IsNull(decoder.Info, message);
                    continue;
                }
                target ??= new(whole.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
                var result = decoder.Decode(0, target);
                Assert.IsGreaterThanOrEqualTo(rowCount, result.Available.Height, message);

                // The first rows also clear those that are missing.
                var changedEnd = rowCount == 0 ? whole.Height : result.Available.Height;
                Assert.AreEqual(result.Available.Height == rowCount ? Rect32.Empty : new(0, rowCount, whole.Width, changedEnd), result.Changed, message);
                rowCount = result.Available.Height;
                Assert.AreEqual(rowCount == whole.Height, result.IsFinal, message);
                var bitmap = target.ToBitmap();
                Assert.IsTrue(whole.Pixels[..(rowCount * whole.Stride)].SequenceEqual(bitmap.Pixels[..(rowCount * whole.Stride)]), message);
                Assert.IsFalse(bitmap.Pixels[(rowCount * whole.Stride)..].ContainsAnyExcept((byte)0), message);

                // The file ends here
                if (length % 53 == 0)
                {
                    CheckEnd(file.AsSpan(0, length), whole, rowCount, message);
                }
            }
            Assert.AreEqual(whole.Height, rowCount, name);
        }

        static void CheckEnd(ReadOnlySpan<byte> file, Bitmap whole, int rowCount, string message)
        {
            // The last bytes can be missing if no pixel needs them.
            var data = file.ToArray();
            try
            {
                Assert.IsTrue(whole.Pixels.SequenceEqual(Bitmap.Decode(data).Pixels), message);
            }
            catch (BitmapDecodeException e)
            {
                Assert.AreEqual(BitmapDecodeError.Damaged, e.Error, message);
                Assert.IsLessThan(whole.Height, rowCount, message);
            }
            using var decoder = BitmapCodecs.WebP.CreateDecoder(s_incomplete);
            Assert.AreEqual(BitmapDecodeStatus.Complete, decoder.Update(data, isFinalBlock: true), message);
            var target = decoder.CreateTarget();
            var result = decoder.Decode(0, target);
            Assert.IsTrue(result.IsFinal, message);

            // At the end of the file, the last bits do not wait for others.
            Assert.IsGreaterThanOrEqualTo(rowCount, result.Available.Height, message);
            var available = result.Available.Height * whole.Stride;
            Assert.IsTrue(whole.Pixels[..available].SequenceEqual(target.ToBitmap().Pixels[..available]), message);
        }
    }

    [TestMethod]
    public void LosslessLiterals_WithConstantAlpha()
    {
        var random = new Random(17);
        foreach (var alpha in new byte[] { 0, 127, 255 })
        {
            var pixels = new uint[257];
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = (uint)alpha << 24 | (uint)random.Next(1 << 24);
            }
            var content = Vp8LBuilder.CreateWithConstantAlpha(pixels);
            var file = new WebPBuilder().AddChunk("VP8L", content).ToArray();
            Assert.IsTrue(ToRgba(pixels, hasAlpha: true).AsSpan().SequenceEqual(Bitmap.Decode(file).Pixels));

            // Alpha needs no bits, but blue still needs all eight.
            var shortFile = new WebPBuilder().AddChunk("VP8L", content.AsSpan(0, content.Length - 1)).ToArray();
            Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(shortFile)).Error);
        }
    }

    [TestMethod]
    public void LosslessImages_OfARandomEncoder()
    {
        var random = new Random(1);
        for (var i = 0; i < 1500; i++)
        {
            var size = new Size32(random.Next(1, 70), random.Next(1, 40));
            var pixels = Vp8LBuilder.CreatePixels(random, size);
            var hasAlpha = random.Next(2) == 0;
            var file = new WebPBuilder().AddChunk("VP8L", Vp8LBuilder.Create(random, size, pixels, hasAlpha)).ToArray();
            var message = $"file {i}, {size}, alpha {hasAlpha}";
            var expected = ToRgba(pixels, hasAlpha);
            Assert.AreEqual(hasAlpha, BitmapInfo.Read(file).HasAlpha, message);
            Assert.IsTrue(expected.AsSpan().SequenceEqual(Bitmap.Decode(file).Pixels), message);

            using var decoder = BitmapCodecs.WebP.CreateDecoder(BitmapDecodeOptions.Default);
            var target = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
            for (var length = 0; length < file.Length;)
            {
                var part = file.AsSpan(length, Math.Min(file.Length - length, random.Next(1, 100)));
                length += part.Length;
                if (decoder.Update(part, isFinalBlock: length == file.Length) != BitmapDecodeStatus.NeedsHeader)
                {
                    var available = decoder.Decode(0, target).Available.Height * size.Width * 4;
                    Assert.IsTrue(expected.AsSpan(0, available).SequenceEqual(target.ToBitmap().Pixels[..available]), message);
                    Assert.IsTrue(length < file.Length || available == expected.Length, message);
                }
            }
        }
    }

    [TestMethod]
    public void LosslessImages_StoppedAfterSomeRows_GoOnWithMoreOfTheFile()
    {
        // Pixels of one color can need no bits at all. So the decoder can stop with all the bits that its reader can have, and get more of the file later.
        var (random, stopCount) = (new Random(9), 0);
        using var decoder = new Vp8LDecoder();
        for (var i = 0; i < 90; i++)
        {
            var size = new Size32(random.Next(1, 8), random.Next(17, 60));
            var pixels = Vp8LBuilder.CreatePixels(random, size);
            if (i % 3 != 0)
            {
                pixels.AsSpan().Fill(pixels[0]);
            }
            var data = Vp8LBuilder.Create(random, size, pixels, hasAlpha: true);
            var end = data.Length;
            data = [.. data, .. new byte[20]]; // Something can follow the pixels
            random.NextBytes(data.AsSpan(end));
            for (var length = Vp8LDecoder.HeaderLength; length < data.Length; length += end < 100 || length > end - 10 ? 1 : 40)
            {
                using var stop = new CancellationTokenSource();
                var sink = new StoppingSink(size, stop, random.Next(1, size.Height));
                decoder.Start(size, Vp8LDecoder.HeaderLength, hasAlpha: true, long.MaxValue);
                try
                {
                    decoder.Read(data.AsSpan(0, length), isComplete: false, sink, stop.Token);
                }
                catch (OperationCanceledException)
                {
                    stopCount++;
                }
                Assert.IsTrue(decoder.Read(data, isComplete: true, sink, CancellationToken.None), $"image {i}, {length} of {end} bytes");
                Assert.IsTrue(ToRgba(pixels, hasAlpha: true).AsSpan().SequenceEqual(sink.Rows), $"image {i}, {length} of {end} bytes");
            }
        }
        Assert.IsGreaterThan(300, stopCount);
    }

    /// <summary>The same for the reader alone: with any number of used bits, it was filled at the end of the data so far as often as a decoder stops there.</summary>
    [TestMethod]
    public void BitsAtTheEndOfTheData_StayTheSameWithMoreOfIt()
    {
        var data = new byte[40];
        new Random(5).NextBytes(data);
        for (var length = 0; length <= 24; length++)
        {
            for (var used = 0; used <= length * 8; used++)
            {
                for (var fillCount = 0; fillCount < 4; fillCount++)
                {
                    var reader = new Vp8LBitReader(0);
                    Check(ref reader, data.AsSpan(0, length), 0, used);
                    for (var i = 0; i < fillCount; i++)
                    {
                        reader.Fill(data.AsSpan(0, length));
                    }
                    reader.Fill(data);
                    Check(ref reader, data, used, data.Length * 8);
                    Assert.IsFalse(reader.IsExhausted);
                    reader.Read(data, 1);
                    Assert.IsTrue(reader.IsExhausted);
                }
            }
        }

        static void Check(ref Vp8LBitReader reader, ReadOnlySpan<byte> data, int start, int end)
        {
            for (var i = start; i < end; i++)
            {
                if (reader.Read(data, 1) != (data[i >> 3] >> (i & 7) & 1))
                {
                    Assert.Fail($"bit {i} of {start} to {end}, {data.Length} bytes");
                }
            }
        }
    }

    // The memory has only the last million of pixels
    [TestMethod]
    public void LargeLosslessImages_CopyFromFarAway()
    {
        var random = new Random(2);
        var size = new Size32(3001, 1200);
        var pixels = new uint[size.Width * size.Height];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = i < 5000 ? (uint)random.Next() | 0xFF000000 : pixels[i - 5000];
        }
        var file = new WebPBuilder().AddChunk("VP8L", Vp8LBuilder.Create(random, size, pixels, hasAlpha: true)).ToArray();
        Assert.IsTrue(ToRgba(pixels, hasAlpha: true).AsSpan().SequenceEqual(Bitmap.Decode(file).Pixels));
    }

    [TestMethod]
    public void Alpha_OfEachKind()
    {
        var random = new Random(3);
        var image = TestFiles.Read("WebP", "lossy.webp");
        var opaque = Bitmap.Decode(image);
        var values = new byte[opaque.Width * opaque.Height];
        for (var i = 0; i < 60; i++)
        {
            for (var j = 0; j < values.Length; j++)
            {
                values[j] = (byte)(i % 3 == 0 ? random.Next(256) : i % 3 == 1 ? j / 50 : j % 7 * 20);
            }

            // Each value is the difference to a prediction
            var filter = i / 2 % 4;
            var differences = new byte[values.Length];
            for (var j = 0; j < values.Length; j++)
            {
                var (y, x) = Math.DivRem(j, opaque.Width);
                var left = x > 0 ? values[j - 1] : y > 0 ? values[j - opaque.Width] : 0;
                var above = y > 0 ? values[j - opaque.Width] : left;
                var corner = x > 0 && y > 0 ? values[j - opaque.Width - 1] : left;
                differences[j] = (byte)(values[j] - filter switch { 0 => 0, 1 => left, 2 => above, _ => Math.Clamp(y == 0 ? left : x == 0 ? above : left + above - corner, 0, 255) });
            }

            var isRaw = i % 2 == 0;
            byte[] chunk = [(byte)((isRaw ? 0 : 1) | filter << 2 | random.Next(2) << 4), .. isRaw ? differences : Vp8LBuilder.CreateAlpha(random, opaque.Size, differences)];
            var file = new WebPBuilder(opaque.Size, flags: 0x10).AddChunk("ALPH", chunk).AddChunk("VP8 ", GetContent(image)).ToArray();
            var pixels = opaque.Pixels.ToArray();
            for (var j = 0; j < values.Length; j++)
            {
                pixels[j * 4 + 3] = values[j];
            }
            Assert.IsTrue(BitmapInfo.Read(file).HasAlpha);
            Assert.IsTrue(pixels.AsSpan().SequenceEqual(Bitmap.Decode(file).Pixels), $"file {i}, filter {filter}");
        }

        // An alpha that is missing or damaged makes the image opaque, if it can be incomplete.
        foreach (var chunk in (byte[][])[[0], [0, 1, 2, 3], [1, 255, 255, 255, 255, 255], [2, 0]])
        {
            var file = new WebPBuilder(opaque.Size, flags: 0x10).AddChunk("ALPH", chunk).AddChunk("VP8 ", GetContent(image)).ToArray();
            Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file)).Error);
            Assert.IsTrue(opaque.Pixels.SequenceEqual(Bitmap.Decode(file, s_incomplete).Pixels));
        }
    }

    [TestMethod]
    public void Animations_AreDrawnLikeTheModel()
    {
        var random = new Random(4);
        for (var i = 0; i < 300; i++)
        {
            var (file, frames) = CreateAnimation(random, new(random.Next(1, 30), random.Next(1, 30)), random.Next(1, 9));
            AnimationAssert.FramesInAnyOrder(BitmapCodecs.WebP, file, frames, random, $"file {i}");
            AnimationAssert.AssertSame(frames[0].Bitmap, Bitmap.Decode(file).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), $"file {i}");
        }
    }

    [TestMethod]
    public void FilesInParts_ShowTheFirstFrameAndThenWholeOnes()
    {
        var random = new Random(5);
        for (var i = 0; i < 50; i++)
        {
            var (file, frames) = CreateAnimation(random, new(random.Next(5, 30), random.Next(5, 30)), random.Next(1, 5));
            AnimationAssert.FilesInParts(BitmapCodecs.WebP, file, frames, $"file {i}");
        }
    }

    [TestMethod]
    public void AnimationsWithAllFormats()
    {
        // The frames have 33 × 31 pixels, with loss, with loss and alpha, and without loss.
        string[] names = ["size-33x31.webp", "size-33x31-alpha.webp", "size-33x31-lossless.webp"];
        var images = names.Select(static name => TestFiles.Read("WebP", name)).ToArray();
        var area = Rect32.FromSize(2, 4, 33, 31);
        var builder = new WebPBuilder(new(40, 40), flags: 0x12).AddLoops(3);
        foreach (var image in images)
        {
            builder.AddFrame(area, WebPBuilder.GetImageChunks(image), replaces: true, clears: true);
        }
        using var decoder = BitmapCodecs.WebP.CreateDecoder(BitmapDecodeOptions.Default);
        Assert.AreEqual(BitmapDecodeStatus.Complete, decoder.Update(builder.ToArray(), isFinalBlock: true));
        Assert.AreEqual(3, decoder.LoopCount);
        var target = decoder.CreateTarget();
        for (var i = 0; i < images.Length; i++)
        {
            Assert.IsTrue(decoder.Decode(i, target).IsFinal);
            var expected = Bitmap.Decode(images[i]);
            var bitmap = target.ToBitmap();
            for (var y = 0; y < area.Height; y++)
            {
                Assert.IsTrue(expected.GetRow(y).SequenceEqual(bitmap.GetRow(area.Top + y).Slice(area.Left * 4, area.Width * 4)), names[i]);
            }
        }
    }

    [TestMethod]
    public void Loops_AreReadFromTheFile()
    {
        foreach (var count in (int[])[0, 1, 5, 65535])
        {
            Assert.AreEqual(count, GetLoopCount(new WebPBuilder(new(1, 1), flags: 2).AddLoops(count), 2));
        }

        // Without a number, all frames are shown once. A single frame is no animation.
        Assert.AreEqual(1, GetLoopCount(new WebPBuilder(new(1, 1), flags: 2), 2));
        Assert.IsNull(GetLoopCount(new WebPBuilder(new(1, 1), flags: 2).AddLoops(0), 1));

        static int? GetLoopCount(WebPBuilder builder, int frameCount)
        {
            var pixel = WebPBuilder.CreateChunk("VP8L", Vp8LBuilder.Create(new(1), new(1, 1), [0xFF123456], hasAlpha: false));
            for (var i = 0; i < frameCount; i++)
            {
                builder.AddFrame(new(0, 0, 1, 1), pixel);
            }
            using var decoder = BitmapCodecs.WebP.CreateDecoder(BitmapDecodeOptions.Default);
            decoder.Update(builder.ToArray(), isFinalBlock: true);
            Assert.AreEqual(frameCount, decoder.FrameCount);
            return decoder.LoopCount;
        }
    }

    [TestMethod]
    public void OtherChunks_AreSkipped()
    {
        var image = TestFiles.Read("WebP", "lossy.webp");
        var expected = Bitmap.Decode(image);
        var file = new WebPBuilder(expected.Size).AddChunk("ABCD", 1, 2, 3).AddChunk("EXIF", new byte[100]).AddChunk("VP8 ", GetContent(image)).AddChunk("XMP ", 1).ToArray();
        Assert.IsTrue(expected.Pixels.SequenceEqual(Bitmap.Decode(file).Pixels));

        // Bytes after the file, and a length of the file that is too small
        Assert.IsTrue(expected.Pixels.SequenceEqual(Bitmap.Decode([.. file, 1, 2, 3, 4, 5, 6, 7, 8, 9]).Pixels));
        file[4] = file[5] = 0;
        Assert.IsTrue(expected.Pixels.SequenceEqual(Bitmap.Decode(file).Pixels));

        // The end of the file ends an animation, whatever follows
        var pixel = WebPBuilder.CreateChunk("VP8L", Vp8LBuilder.Create(new(1), new(1, 1), [0xFF123456], hasAlpha: false));
        file = [.. new WebPBuilder(new(1, 1), flags: 2).AddFrame(new(0, 0, 1, 1), pixel).AddChunk("ABCD", 1).AddFrame(new(0, 0, 1, 1), pixel).ToArray(), .. pixel];
        using var decoder = BitmapCodecs.WebP.CreateDecoder(BitmapDecodeOptions.Default);
        Assert.AreEqual(BitmapDecodeStatus.Complete, decoder.Update(file, isFinalBlock: false));
        Assert.AreEqual(2, decoder.FrameCount);
    }

    [TestMethod]
    public void Profiles_AreUsed()
    {
        var image = TestFiles.Read("WebP", "lossy.webp");
        var size = BitmapInfo.Read(image).Size;
        var file = new WebPBuilder(size, flags: 0x20).AddChunk("ICCP", 1, 2, 3).AddChunk("VP8 ", GetContent(image)).ToArray();
        Assert.IsFalse(BitmapInfo.Read(file).Profile.IsSupported);
        Assert.AreEqual(BitmapDecodeError.Unsupported, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file)).Error);
        Assert.IsTrue(Bitmap.Decode(image).Pixels.SequenceEqual(Bitmap.Decode(file, new() { IgnoreUnsupportedProfile = true }).Pixels));
    }

    [TestMethod]
    public void DamagedFiles_AreRefused()
    {
        var image = TestFiles.Read("WebP", "lossy.webp");
        var size = BitmapInfo.Read(image).Size;
        var content = GetContent(image);
        var pixel = WebPBuilder.CreateChunk("VP8L", Vp8LBuilder.Create(new(1), new(1, 1), [0xFF123456], hasAlpha: false));
        byte[][] files =
        [
            // Another size, a video that needs other frames, a wrong start, no size, and nothing after it
            new WebPBuilder(new(size.Width + 1, size.Height)).AddChunk("VP8 ", content).ToArray(),
            new WebPBuilder().AddChunk("VP8 ", [(byte)(content[0] | 1), .. content.AsSpan(1)]).ToArray(),
            new WebPBuilder().AddChunk("VP8 ", [.. content.AsSpan(0, 3), 1, .. content.AsSpan(4)]).ToArray(),
            new WebPBuilder().AddChunk("VP8 ", [.. content.AsSpan(0, 6), 0, 0, .. content.AsSpan(8)]).ToArray(),
            new WebPBuilder().AddChunk("VP8 ", content.AsSpan(0, 10)).ToArray(),
            new WebPBuilder().AddChunk("VP8 ", content.AsSpan(0, 5)).ToArray(),

            // The same without loss
            new WebPBuilder().AddChunk("VP8L", 0x2E, 0, 0, 0, 0, 0, 0).ToArray(),
            new WebPBuilder().AddChunk("VP8L", 0x2F, 0, 0, 0, 0xE0, 0, 0).ToArray(),
            new WebPBuilder().AddChunk("VP8L", 0x2F, 0, 0).ToArray(),
            new WebPBuilder().AddChunk("VP8L", 0x2F, 255, 255, 255, 0).ToArray(),

            // Frames that are not inside, have another size or no pixels, and a file without frames
            new WebPBuilder(new(3, 3), flags: 2).AddFrame(new(4, 0, 5, 1), pixel).ToArray(),
            new WebPBuilder(new(3, 3), flags: 2).AddFrame(new(0, 0, 2, 1), pixel).ToArray(),
            new WebPBuilder(new(3, 3), flags: 2).AddFrame(new(0, 0, 1, 1), []).ToArray(),
            new WebPBuilder(new(3, 3), flags: 2).AddFrame(new(0, 0, 1, 1), WebPBuilder.CreateChunk("ABCD", [1, 2])).ToArray(),
            new WebPBuilder(new(3, 3), flags: 2).AddChunk("ANMF", 1, 2, 3).ToArray(),
        ];
        for (var i = 0; i < files.Length; i++)
        {
            var file = files[i];
            Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file), $"file {i}").Error, $"file {i}");
            Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file, s_incomplete), $"file {i}");
        }
        Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(new WebPBuilder(new(3, 3), flags: 2).ToArray()));

        // Without its alpha, an image can still be shown.
        var noAlpha = new WebPBuilder(size, flags: 0x10).AddChunk("ALPH").AddChunk("VP8 ", content).ToArray();
        Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(noAlpha)).Error);
        Assert.IsTrue(Bitmap.Decode(image).Pixels.SequenceEqual(Bitmap.Decode(noAlpha, s_incomplete).Pixels));

        // The frames before a damaged one can be shown.
        var animation = new WebPBuilder(new(3, 3), flags: 2).AddFrame(new(0, 0, 1, 1), pixel).AddFrame(new(0, 0, 2, 1), pixel).ToArray();
        using var decoder = BitmapCodecs.WebP.CreateDecoder(BitmapDecodeOptions.Default);
        Assert.ThrowsExactly<BitmapDecodeException>(() => decoder.Update(animation, isFinalBlock: true));
        using var other = BitmapCodecs.WebP.CreateDecoder(s_incomplete);
        Assert.AreEqual(BitmapDecodeStatus.Complete, other.Update(animation, isFinalBlock: true));
        Assert.AreEqual(1, other.FrameCount);

        // A frame with too few bytes, with and without loss, below others that are right
        var random = new Random(1);
        var lossless = Vp8LBuilder.Create(random, new(20, 10), Vp8LBuilder.CreatePixels(random, new(20, 10)), hasAlpha: false);
        foreach (var (type, frameSize, bytes) in ((string, Size32, byte[])[])[("VP8 ", size, content), ("VP8L", new(20, 10), lossless)])
        {
            var chunk = WebPBuilder.CreateChunk(type, bytes.AsSpan(0, bytes.Length * 2 / 3));
            var file = new WebPBuilder(frameSize, flags: 2).AddFrame(new(Point32.Zero, frameSize), chunk).AddFrame(new(2, 2, 3, 3), pixel).AddFrame(new(4, 2, 5, 3), pixel).ToArray();
            AnimationAssert.ShortFramesAreKnownInParts(BitmapCodecs.WebP, file, 3, type);
        }
    }

    // The image says that it has one row less, so a long copy at its end goes beyond it.
    [TestMethod]
    public void DamagedLosslessImages_ShowTheRowsBefore()
    {
        var random = new Random(8);
        var size = new Size32(5, 12);
        var damagedCount = 0;
        for (var i = 0; i < 100; i++)
        {
            var pixels = new uint[size.Width * size.Height];
            for (var j = 0; j < pixels.Length; j++)
            {
                pixels[j] = j < 3 * size.Width ? (uint)random.Next() : 0xFF00FF00;
            }
            var content = Vp8LBuilder.Create(random, size, pixels, hasAlpha: true);
            BinaryPrimitives.WriteUInt32LittleEndian(content.AsSpan(1), BinaryPrimitives.ReadUInt32LittleEndian(content.AsSpan(1)) - (1 << 14));
            var file = new WebPBuilder().AddChunk("VP8L", content).ToArray();
            try
            {
                Bitmap.Decode(file);
            }
            catch (BitmapDecodeException e)
            {
                Assert.AreEqual(BitmapDecodeError.Damaged, e.Error);
                damagedCount++;
            }

            var whole = Bitmap.Decode(file, s_incomplete);
            for (var length = 1 + i % 25; length < file.Length; length += i % 25 == 0 ? 1 : 97) // Each length only for a few files
            {
                using var decoder = BitmapCodecs.WebP.CreateDecoder(s_incomplete);
                var target = new WritableBitmap(whole.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
                if (decoder.Update(file.AsSpan(0, length), isFinalBlock: false) != BitmapDecodeStatus.NeedsHeader)
                {
                    decoder.Decode(0, target);
                }
                decoder.Update(file.AsSpan(length), isFinalBlock: true);
                var result = decoder.Decode(0, target);
                Assert.IsTrue(result.IsFinal);
                Assert.IsGreaterThanOrEqualTo(3, result.Available.Height);
                Assert.IsTrue(whole.Pixels.SequenceEqual(target.ToBitmap().Pixels), $"file {i}, {length} of {file.Length} bytes");
                Assert.IsTrue(ToRgba(pixels, hasAlpha: true).AsSpan(0, result.Available.Height * whole.Stride).SequenceEqual(whole.Pixels[..(result.Available.Height * whole.Stride)]));
            }
        }
        Assert.IsGreaterThan(20, damagedCount);
    }

    [TestMethod]
    public void DistancesThatDoNotExist_AreLeftOut()
    {
        // Four pixels of one color. Their code for distances has two symbols, of which there are only 40. dwebp 1.6.0 gives the same pixels.
        foreach (var file in (string[])["524946461a000000574542505650384c0d0000002f014000102859659ad1ff410600", "524946461a000000574542505650384c0e0000002f014000102859659ad1ff230f00"])
        {
            var bitmap = Bitmap.Decode(Convert.FromHexString(file));
            Assert.AreEqual(new Size32(2, 2), bitmap.Size);
            Assert.IsTrue(bitmap.Pixels.SequenceEqual((byte[])[50, 100, 25, 255, 50, 100, 25, 255, 50, 100, 25, 255, 50, 100, 25, 255]));
        }

        // The only symbol does not exist.
        var none = Convert.FromHexString("524946461a000000574542505650384c0d0000002f014000102859659ad1ff220300");
        Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(none)).Error);
    }

    [TestMethod]
    public void Limits_HoldBeforeMemoryIsAllocated()
    {
        // 16383 × 16383 pixels in some bytes. A small part of the first one can never have so many blocks.
        var lossy = new WebPBuilder().AddChunk("VP8 ", [0x10, 0x02, 0, 0x9D, 0x01, 0x2A, 0xFF, 0x3F, 0xFF, 0x3F, .. new byte[200]]).ToArray();
        var lossless = new WebPBuilder().AddChunk("VP8L", 0x2F, 0xFF, 0xFF, 0xFF, 0x0F, 0x88, 0x88, 0x08, 0, 0).ToArray();
        var animation = new WebPBuilder(new(1 << 24, 1 << 24), flags: 2).AddFrame(new(0, 0, 1, 1), []).ToArray();
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(lossy, new() { MaxBytes = long.MaxValue })).Error);
        foreach (var file in (byte[][])[lossless, animation])
        {
            Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file)).Error);
        }
        Assert.IsLessThan(200_000, GC.GetAllocatedBytesForCurrentThread() - allocated);

        // One pixel can have many groups of prefix codes.
        var groups = new WebPBuilder().AddChunk("VP8L", Vp8LBuilder.CreateGroups(1 << 16)).ToArray();
        Assert.AreEqual(new Size32(1, 1), Bitmap.Decode(groups).Size);
        allocated = GC.GetAllocatedBytesForCurrentThread();
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(groups, new() { MaxBytes = 2 << 20 })).Error);
        Assert.IsLessThan(200_000, GC.GetAllocatedBytesForCurrentThread() - allocated);

        // Their tables have 2.5 million bytes here, and need more while they grow.
        var pixels = Vp8LBuilder.CreateTables(600);
        var tables = new WebPBuilder().AddChunk("VP8L", pixels).ToArray();
        Assert.IsLessThan(4 << 20, AllocatedBytes.Count(
            () => Assert.IsFalse(Bitmap.Decode(tables).Pixels[..(2400 * 4)].ContainsAnyExcept((byte)0, (byte)255)),
            () => Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(tables, new() { MaxBytes = 3 << 20 })).Error)));

        // The rest of the image counts too.
        var large = new WebPBuilder(new(2400, 400), flags: 2).AddLoops(1).AddFrame(new(0, 0, 2400, 1), WebPBuilder.CreateChunk("VP8L", pixels)).ToArray();
        Assert.IsTrue(WebPHeader.TryRead(large, out var header));
        var memory = RowWriter.GetMemory(header.Size, BitmapFormat.Rgba8Srgb) + WebPSource.GetMemory(header);
        Assert.AreEqual(new Size32(2400, 400), Bitmap.Decode(large, new() { MaxBytes = memory + (8 << 20) }).Size);
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(large, new() { MaxBytes = memory + (3 << 20) })).Error);
    }

    [TestMethod]
    public void LargerImages_AreRefused()
        => AnimationAssert.LargerImagesAreRefused(BitmapCodecs.WebP, static size => new WebPBuilder(size, flags: 0x02).AddLoops(1).AddChunk("ANMF", new byte[40]).ToArray()[..^30]);

    [TestMethod]
    public void FromFrameToFrame_NothingIsAllocated() => AnimationAssert.NothingIsAllocated(BitmapCodecs.WebP, CreateAnimation(new(6), new(100, 80), 12).File);

    // Random frames, and what each one shows, pixel by pixel as the specification says it
    internal static (byte[] File, ExpectedFrame[] Frames) CreateAnimation(Random random, Size32 size, int frameCount)
    {
        var builder = new WebPBuilder(size, flags: 0x12).AddLoops(random.Next(10));
        var image = new byte[size.Width * size.Height * 4];
        var frames = new ExpectedFrame[frameCount];
        for (var i = 0; i < frameCount; i++)
        {
            var isWhole = random.Next(3) == 0;
            var (left, top) = isWhole ? (0, 0) : (random.Next(size.Width) & ~1, random.Next(size.Height) & ~1);
            var area = isWhole ? new(Point32.Zero, size) : Rect32.FromSize(left, top, random.Next(1, size.Width - left + 1), random.Next(1, size.Height - top + 1));
            var pixels = Vp8LBuilder.CreatePixels(random, area.Size);
            for (var j = 0; j < pixels.Length; j++)
            {
                pixels[j] = random.Next(3) switch { 0 => pixels[j] & 0xFFFFFF, 1 => pixels[j] | 0xFF000000, _ => pixels[j] };
            }
            var (milliseconds, replaces, clears, hasAlpha) = (random.Next(2) * random.Next(1 << 24), random.Next(2) == 0, random.Next(3) == 0, random.Next(4) > 0);
            builder.AddFrame(area, WebPBuilder.CreateChunk("VP8L", Vp8LBuilder.Create(random, area.Size, pixels, hasAlpha)), milliseconds, replaces, clears);

            var rows = ToRgba(pixels, hasAlpha);
            for (var y = 0; y < area.Height; y++)
            {
                var row = rows.AsSpan(y * area.Width * 4, area.Width * 4);
                var target = image.AsSpan(((area.Top + y) * size.Width + area.Left) * 4, row.Length);
                if (replaces)
                {
                    row.CopyTo(target);
                }
                else
                {
                    AnimationAssert.DrawOver(row, target);
                }
            }
            frames[i] = new(new(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, image), TimeSpan.FromMilliseconds(milliseconds), IsInterlaced: false);

            for (var y = area.Top; clears && y < area.Bottom; y++)
            {
                image.AsSpan((y * size.Width + area.Left) * 4, area.Width * 4).Clear();
            }
        }
        return (builder.ToArray(), frames);
    }

    private static byte[] ToRgba(uint[] pixels, bool hasAlpha)
        => [.. pixels.SelectMany(pixel => (byte[])[(byte)(pixel >> 16), (byte)(pixel >> 8), (byte)pixel, hasAlpha ? (byte)(pixel >> 24) : (byte)255])];

    // The content of the only chunk of a file, without a byte that fills it up
    private static byte[] GetContent(byte[] file) => file[20..(20 + BitConverter.ToInt32(file, 16))];

    /// <summary>Keeps the rows, and stops the decoder after some of them.</summary>
    private sealed class StoppingSink(Size32 size, CancellationTokenSource stop, int stopRow) : RowSink
    {
        private int _row;

        public byte[] Rows { get; } = new byte[size.Width * size.Height * 4];

        public override Span<byte> GetRow() => Rows.AsSpan(_row * size.Width * 4, size.Width * 4);

        public override void EndRow()
        {
            if (++_row == stopRow)
            {
                stop.Cancel();
            }
        }

        public override void Restart() => throw new InvalidOperationException();
    }
}
