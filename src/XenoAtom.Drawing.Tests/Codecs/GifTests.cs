// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>GIF files that a simple encoder makes. The expected frames come from a plain model of the specification.</summary>
[TestClass]
public sealed class GifTests
{
    private static readonly byte[] s_blackAndWhite = [0, 0, 0, 255, 255, 255];
    private static readonly BitmapDecodeOptions s_incomplete = new() { AllowIncomplete = true };

    [TestMethod]
    public void StillImages_OfAllPixelSizes()
    {
        var random = new Random(1);
        for (var pixelSize = 1; pixelSize <= 8; pixelSize++)
        {
            foreach (var (width, height) in ((int, int)[])[(1, 1), (7, 3), (40, 19), (300, 200)])
            {
                foreach (var isInterlaced in (bool[])[false, true])
                {
                    var palette = CreatePalette(random, 1 << pixelSize);
                    var pixels = CreatePixels(random, width * height, 1 << pixelSize);
                    var file = new GifBuilder(width, height, palette).AddFrame(new(0, 0, width, height), pixels, pixelSize, isInterlaced: isInterlaced, clears: random.Next(2) == 0).ToArray();
                    var message = $"{width} × {height}, {pixelSize} bits, {isInterlaced}";

                    var info = BitmapInfo.Read(file);
                    Assert.AreEqual("GIF", info.Codec.Name);
                    Assert.AreEqual(new Size32(width, height), info.Size);
                    var bitmap = Bitmap.Decode(file);
                    Assert.AreEqual(BitmapAlpha.Opaque, bitmap.Alpha, message);
                    Assert.IsTrue(bitmap.Pixels.SequenceEqual(ToColors(pixels, palette)), message);
                }
            }
        }
    }

    // The table of the codes fills up several times, or stays full
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LongFrames_FillTheTable(bool clears)
    {
        var random = new Random(2);
        var palette = CreatePalette(random, 256);
        byte[][] images =
        [
            CreatePixels(random, 700 * 500, 256),
            new byte[700 * 500],
            [.. Enumerable.Range(0, 700 * 500).Select(i => (byte)(i / 700))],
            [.. Enumerable.Range(0, 700 * 500).Select(i => (byte)(random.Next(100) == 0 ? random.Next(256) : i % 3))],
        ];
        foreach (var pixels in images)
        {
            var file = new GifBuilder(700, 500, palette).AddFrame(new(0, 0, 700, 500), pixels, clears: clears).ToArray();
            Assert.IsTrue(Bitmap.Decode(file).Pixels.SequenceEqual(ToColors(pixels, palette)));
        }
    }

    [TestMethod]
    public void ADecoderWithAWriterFromTheLastFrame_DoesNotChangeASnapshot()
    {
        var file = new GifBuilder(1, 1, s_blackAndWhite)
            .AddFrame(new(0, 0, 1, 1), [0], 1)
            .AddFrame(new(0, 0, 1, 1), [1], 1).ToArray();
        using var decoder = BitmapCodecs.Gif.CreateDecoder(BitmapDecodeOptions.Default);
        decoder.Update(file, isFinalBlock: true);
        var target = decoder.CreateTarget();
        decoder.Decode(0, target);
        var first = target.Snapshot();
        decoder.Decode(1, target);
        Assert.AreEqual("000000FF", Convert.ToHexString(first.Pixels));
        Assert.AreEqual("FFFFFFFF", Convert.ToHexString(target.Snapshot().Pixels));
    }

    [TestMethod]
    public void Animations_AreDrawnLikeTheModel()
    {
        var random = new Random(3);
        for (var i = 0; i < 200; i++)
        {
            var (file, frames) = CreateAnimation(random, new(random.Next(1, 30), random.Next(1, 30)), random.Next(1, 9));
            AnimationAssert.FramesInAnyOrder(BitmapCodecs.Gif, file, frames, random, $"file {i}");
            TestImages.AssertEqual(frames[0].Bitmap, Bitmap.Decode(file).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), $"file {i}");
        }
    }

    [TestMethod]
    public void AFrameThatNeedsNoOther_IsKnown()
    {
        var all = new Rect32(0, 0, 4, 4);
        var part = new Rect32(1, 1, 3, 3);
        var pixels = new byte[16];
        var file = new GifBuilder(4, 4, s_blackAndWhite)
            .AddControl(0, 0).AddFrame(all, pixels, 1)
            .AddControl(2, 0).AddFrame(part, pixels.AsSpan(4), 1)
            .AddControl(2, 0).AddFrame(all, pixels, 1)
            .AddControl(0, 0, 1).AddFrame(part, pixels.AsSpan(4), 1)
            .AddControl(0, 0, 1).AddFrame(all, pixels, 1)
            .AddControl(3, 0).AddFrame(all, pixels, 1)
            .AddControl(0, 0).AddFrame(part, pixels.AsSpan(4), 1).ToArray();
        using var decoder = BitmapCodecs.Gif.CreateDecoder(BitmapDecodeOptions.Default);
        decoder.Update(file, isFinalBlock: true);

        // The first one; a part; all of it; after one that has left nothing; with transparent pixels; two that need what comes back between them
        CollectionAssert.AreEqual((bool[])[false, true, false, false, true, true, true], Enumerable.Range(0, 7).Select(i => decoder.GetFrame(i).NeedsEarlierFrames).ToArray());
    }

    [TestMethod]
    public void FilesInParts_ShowTheFirstFrameAndThenWholeOnes()
    {
        var random = new Random(4);
        for (var i = 0; i < 40; i++)
        {
            var (file, frames) = CreateAnimation(random, new(random.Next(5, 40), random.Next(5, 40)), random.Next(1, 5));
            AnimationAssert.FilesInParts(BitmapCodecs.Gif, file, frames, $"file {i}");
        }
    }

    [TestMethod]
    public void InterlacedFrames_RepeatTheirRowsUntilTheOthersCome()
    {
        // Each row has a color of its own. The file ends after the rows 0, 8, 4, 12 and 2.
        byte[] rows = [.. Enumerable.Range(0, 16).Select(i => (byte)i)];
        byte[] palette = [.. rows.SelectMany(i => (byte[])[i, i, i])];
        var file = new GifBuilder(1, 16, palette).AddFrame(new(0, 0, 1, 16), rows, 4, isInterlaced: true, storedCount: 5).ToArray();
        var pixels = Bitmap.Decode(file, s_incomplete).Pixels.ToArray();
        CollectionAssert.AreEqual((byte[])[0, 0, 2, 2, 4, 4, 4, 4, 8, 8, 8, 8, 12, 12, 12, 12], rows.Select(y => pixels[y * 4]).ToArray());
    }

    [TestMethod]
    public void Loops_AreCountedWithTheFirstTime()
    {
        foreach (var (loops, expected) in ((int, int)[])[(0, 0), (1, 2), (3, 4), (65535, 65536)])
        {
            Assert.AreEqual(expected, GetLoopCount(new GifBuilder(1, 1, s_blackAndWhite).AddLoops(loops).AddFrame(new(0, 0, 1, 1), [0], 1).AddFrame(new(0, 0, 1, 1), [1], 1)));
        }

        // Without a number, all frames are shown once. A single frame is no animation.
        Assert.AreEqual(1, GetLoopCount(new GifBuilder(1, 1, s_blackAndWhite).AddFrame(new(0, 0, 1, 1), [0], 1).AddFrame(new(0, 0, 1, 1), [1], 1)));
        Assert.IsNull(GetLoopCount(new GifBuilder(1, 1, s_blackAndWhite).AddLoops(0).AddFrame(new(0, 0, 1, 1), [0], 1)));

        static int? GetLoopCount(GifBuilder builder)
        {
            using var decoder = BitmapCodecs.Gif.CreateDecoder(BitmapDecodeOptions.Default);
            decoder.Update(builder.ToArray(), isFinalBlock: true);
            return decoder.LoopCount;
        }
    }

    [TestMethod]
    public void UnusualFiles_AreShownAsInBrowsers()
    {
        // The size of the image is missing, or too small for the first frame
        var frame = new Rect32(1, 0, 3, 2);
        byte[] pixels = [1, 1, 1, 1];
        foreach (var (width, height) in ((int, int)[])[(0, 0), (2, 1), (3, 2)])
        {
            var bitmap = Bitmap.Decode(new GifBuilder(width, height, s_blackAndWhite).AddFrame(frame, pixels, 1).ToArray());
            Assert.AreEqual(new Size32(3, 2), bitmap.Size);
            Assert.AreEqual("00000000FFFFFFFFFFFFFFFF", Convert.ToHexString(bitmap.GetRow(1)));
        }

        // A frame without a size, one that is partly outside, one that is completely outside, and pixels without a color
        var file = new GifBuilder(2, 2, s_blackAndWhite)
            .AddFrame(new(0, 0, 2, 2), pixels, 1)
            .AddFrame(new(1, 1, 3, 3), [0, 1, 1, 1], 1)
            .AddFrame(new(5, 5, 6, 6), [0], 1)
            .AddFrame(new(0, 0, 1, 1), [200], 8)
            .AddFrame(default, pixels, 1).ToArray();
        using var decoder = BitmapCodecs.Gif.CreateDecoder(BitmapDecodeOptions.Default);
        decoder.Update(file, isFinalBlock: true);
        var target = decoder.CreateTarget();
        for (var i = 0; i < 5; i++)
        {
            decoder.Decode(i, target);
            var expected = i switch { 1 or 2 => "FFFFFFFFFFFFFFFFFFFFFFFF000000FF", 3 => "000000FFFFFFFFFFFFFFFFFF000000FF", _ => "FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF" };
            Assert.AreEqual(expected, Convert.ToHexString(target.ToBitmap().Pixels), $"frame {i}");
        }

        // No colors at all, no mark of the end, and other bytes instead of it
        Assert.AreEqual("000000FF", Convert.ToHexString(Bitmap.Decode(new GifBuilder(1, 1).AddFrame(new(0, 0, 1, 1), [1], 1).ToArray()).Pixels));
        var withoutEnd = new GifBuilder(1, 1, s_blackAndWhite).AddFrame(new(0, 0, 1, 1), [1], 1).ToArrayWithoutEnd();
        Assert.AreEqual("FFFFFFFF", Convert.ToHexString(Bitmap.Decode(withoutEnd).Pixels));
        using var other = BitmapCodecs.Gif.CreateDecoder(BitmapDecodeOptions.Default);
        Assert.AreEqual(BitmapDecodeStatus.Complete, other.Update([.. withoutEnd, 0x99, 1, 2, 3], isFinalBlock: false));
        Assert.AreEqual(1, other.FrameCount);
    }

    [TestMethod]
    public void DamagedFiles_AreRefused()
    {
        var area = new Rect32(0, 0, 4, 4);
        byte[] pixels = [1, 0, 1, 0, 1, 1, 0, 0, 1, 1, 1, 0, 0, 1, 1, 1];
        AssertDamaged([.. "GIF90a"u8, 1, 0, 1, 0, 0, 0, 0], BitmapDecodeError.UnknownFormat);
        AssertDamaged([.. "GIF89a"u8, 1, 0, 1, 0, 0, 0, 0]);
        AssertDamaged(new GifBuilder(4, 4, s_blackAndWhite).ToArray());
        AssertDamaged(new GifBuilder(0, 0, s_blackAndWhite).AddFrame(default, [], 1).ToArray());

        // Pixels that are missing, a size of pixels that does not exist, and a code that nobody knows
        byte[][] files =
        [
            new GifBuilder(4, 4, s_blackAndWhite).AddFrame(area, pixels.AsSpan(0, 9), 1).ToArray(),
            new GifBuilder(4, 4, s_blackAndWhite).Add(0x2C, 0, 0, 0, 0, 4, 0, 4, 0, 0, 12, 1, 0, 0).ToArray(),
            new GifBuilder(4, 4, s_blackAndWhite).Add(0x2C, 0, 0, 0, 0, 4, 0, 4, 0, 0, 2, 2, 0b11_000_100, 0b1, 0).ToArray(),
        ];
        foreach (var file in files)
        {
            AssertDamaged(file);
        }

        // The rows before the damage
        var part = Bitmap.Decode(files[0], s_incomplete);
        Assert.IsTrue(part.Pixels[..32].SequenceEqual(ToColors(pixels, s_blackAndWhite).AsSpan(0, 32)));
        Assert.IsFalse(part.Pixels[32..].ContainsAnyExcept((byte)0));
        Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(files[1], s_incomplete));

        // Only the frames that need the damaged one are lost
        var animation = new GifBuilder(4, 4, s_blackAndWhite).AddFrame(area, pixels, 1).AddFrame(new(0, 0, 4, 2), pixels.AsSpan(0, 5), 1).AddFrame(new(1, 1, 2, 2), [0], 1).AddFrame(area, pixels, 1).ToArray();
        using var decoder = BitmapCodecs.Gif.CreateDecoder(BitmapDecodeOptions.Default);
        decoder.Update(animation, isFinalBlock: true);
        var target = decoder.CreateTarget();
        for (var i = 0; i < 2; i++)
        {
            Assert.IsTrue(decoder.Decode(0, target).IsFinal);
            Assert.ThrowsExactly<BitmapDecodeException>(() => decoder.Decode(1, target));
            Assert.ThrowsExactly<BitmapDecodeException>(() => decoder.Decode(2, target));
            Assert.IsTrue(decoder.Decode(3, target).IsFinal);
            Assert.IsTrue(target.ToBitmap().Pixels.SequenceEqual(ToColors(pixels, s_blackAndWhite)));
        }

        var shortFirst = new GifBuilder(4, 4, s_blackAndWhite).AddFrame(area, pixels.AsSpan(0, 9), 1).AddFrame(new(1, 1, 3, 3), [0, 1, 1, 0], 1).AddFrame(new(0, 3, 2, 4), [1, 1], 1).ToArray();
        AnimationAssert.ShortFramesAreKnownInParts(BitmapCodecs.Gif, shortFirst, 3, "GIF");

        static void AssertDamaged(byte[] file, BitmapDecodeError error = BitmapDecodeError.Damaged)
            => Assert.AreEqual(error, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file)).Error);
    }

    [TestMethod]
    public void SmallFiles_CannotAskForMuchMemory()
    {
        // A large image, and a large frame in a small image, each with a few pixels
        var large = new GifBuilder(65535, 65535, s_blackAndWhite).AddFrame(new(0, 0, 65535, 65535), [0], 1).ToArray();
        var frame = new GifBuilder(1, 1, s_blackAndWhite).AddFrame(new(0, 0, 1, 1), [0], 1).AddFrame(new(0, 0, 65535, 65535), [0], 1).ToArray();
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(large)).Error);
        using (var decoder = BitmapCodecs.Gif.CreateDecoder(BitmapDecodeOptions.Default))
        {
            decoder.Update(frame, isFinalBlock: true);
            Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => decoder.Decode(1, decoder.CreateTarget())).Error);
        }
        using (var decoder = BitmapCodecs.Gif.CreateDecoder(new() { MaxBytes = long.MaxValue }))
        {
            decoder.Update(new GifBuilder(1, 1, s_blackAndWhite).AddFrame(new(0, 0, 1, 1), [0], 1).AddFrame(new(0, 0, 40_000, 40_000), [0], 1).ToArray(), isFinalBlock: true);
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => decoder.Decode(1, decoder.CreateTarget())).Error);
            Assert.IsLessThan(4_000_000, GC.GetAllocatedBytesForCurrentThread() - allocated);
        }

        // Many frames
        var builder = new GifBuilder(1, 1, s_blackAndWhite);
        for (var i = 0; i < 1000; i++)
        {
            builder.AddFrame(new(0, 0, 1, 1), [0], 1);
        }
        using var many = BitmapCodecs.Gif.CreateDecoder(new() { MaxBytes = 20_000 });
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => many.Update(builder.ToArray(), isFinalBlock: true)).Error);
    }

    [TestMethod]
    public void LargerImages_AreRefused()
        => AnimationAssert.LargerImagesAreRefused(BitmapCodecs.Gif, static size => new GifBuilder(size.Width, size.Height, s_blackAndWhite).AddFrame(new(0, 0, 1, 1), [0], 1).ToArrayWithoutEnd());

    // The limit is the same code for all formats.
    [TestMethod]
    public void PixelsOfAllFrames_HaveALimit()
    {
        var file = new GifBuilder(4, 3, s_blackAndWhite).AddFrame(new(0, 0, 4, 3), new byte[12], 1).AddFrame(new(1, 1, 3, 2), new byte[2], 1).AddFrame(new(0, 0, 4, 1), new byte[4], 1).ToArray();
        using (var decoder = BitmapCodecs.Gif.CreateDecoder(new() { MaxAnimationPixels = 18 }))
        {
            Assert.AreEqual(BitmapDecodeStatus.Complete, decoder.Update(file, isFinalBlock: true));
            Assert.AreEqual(3, decoder.FrameCount);
        }
        using (var decoder = BitmapCodecs.Gif.CreateDecoder(new() { MaxAnimationPixels = 17, AllowIncomplete = true }))
        {
            Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => decoder.Update(file, isFinalBlock: true)).Error);
        }
    }

    [TestMethod]
    public void FromFrameToFrame_NothingIsAllocated() => AnimationAssert.NothingIsAllocated(BitmapCodecs.Gif, CreateAnimation(new(6), new(100, 80), 12).File);

    private static byte[] CreatePalette(Random random, int count)
    {
        var palette = new byte[count * 3];
        random.NextBytes(palette);
        return palette;
    }

    // Noise, runs, or strings that come again
    private static byte[] CreatePixels(Random random, int count, int colorCount)
    {
        var pixels = new byte[count];
        var kind = random.Next(3);
        for (var i = 0; i < count; i++)
        {
            pixels[i] = kind switch
            {
                0 => (byte)random.Next(colorCount),
                1 => i > 0 && random.Next(10) > 0 ? pixels[i - 1] : (byte)random.Next(colorCount),
                _ => i >= 50 && random.Next(20) > 0 ? pixels[i - 50] : (byte)random.Next(colorCount),
            };
        }
        return pixels;
    }

    private static byte[] ToColors(byte[] pixels, byte[] palette) => [.. pixels.SelectMany(pixel => (byte[])[palette[pixel * 3], palette[pixel * 3 + 1], palette[pixel * 3 + 2], 255])];

    // Random frames, and what each one shows, pixel by pixel as the specification says it
    internal static (byte[] File, ExpectedFrame[] Frames) CreateAnimation(Random random, Size32 size, int frameCount)
    {
        var globalPalette = CreatePalette(random, 16);
        var builder = new GifBuilder(size.Width, size.Height, globalPalette);
        var image = new byte[size.Width * size.Height * 4];
        var frames = new ExpectedFrame[frameCount];
        for (var i = 0; i < frameCount; i++)
        {
            var isWhole = random.Next(3) == 0;
            var (left, top) = isWhole ? (0, 0) : (random.Next(size.Width), random.Next(size.Height));
            var area = isWhole ? new(Point32.Zero, size) : Rect32.FromSize(left, top, random.Next(1, size.Width - left + 1), random.Next(1, size.Height - top + 1));
            var palette = random.Next(2) == 0 ? CreatePalette(random, 16) : null;
            var pixels = CreatePixels(random, area.Width * area.Height, 16);
            var (disposal, hundredths, transparentIndex) = (random.Next(5), random.Next(2) * random.Next(65536), random.Next(3) == 0 ? -1 : random.Next(16));
            var isInterlaced = random.Next(3) == 0;
            builder.AddControl(disposal, hundredths, transparentIndex).AddFrame(area, pixels, 4, palette, isInterlaced);

            var before = image.ToArray();
            for (var j = 0; j < pixels.Length; j++)
            {
                if (pixels[j] != transparentIndex)
                {
                    var (y, x) = Math.DivRem(j, area.Width);
                    var position = ((area.Top + y) * size.Width + area.Left + x) * 4;
                    (palette ?? globalPalette).AsSpan(pixels[j] * 3, 3).CopyTo(image.AsSpan(position));
                    image[position + 3] = 255;
                }
            }
            frames[i] = new(new(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, image), TimeSpan.FromMilliseconds(hundredths * 10), isInterlaced);

            for (var y = area.Top; y < area.Bottom; y++)
            {
                for (var position = (y * size.Width + area.Left) * 4; position < (y * size.Width + area.Right) * 4; position++)
                {
                    image[position] = disposal switch { 2 => 0, 3 or 4 => before[position], _ => image[position] };
                }
            }
        }
        return (builder.ToArray(), frames);
    }
}
