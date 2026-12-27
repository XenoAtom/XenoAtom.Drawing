// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>What a frame has to show.</summary>
/// <param name="Bitmap">All pixels, with straight alpha.</param>
/// <param name="Duration">What the file says.</param>
/// <param name="IsInterlaced">Whether its rows do not come from top to bottom.</param>
internal sealed record ExpectedFrame(Bitmap Bitmap, TimeSpan Duration, bool IsInterlaced);

/// <summary>The checks that are the same for the animations of all formats.</summary>
internal static class AnimationAssert
{
    private static readonly BitmapDecodeOptions s_incomplete = new() { AllowIncomplete = true };

    /// <summary>Decodes the frames of a complete file from the first to the last one, back again, and then in any order, with several targets.</summary>
    public static void FramesInAnyOrder(IBitmapCodec codec, byte[] file, ExpectedFrame[] frames, Random random, string name)
    {
        using var decoder = codec.CreateDecoder(BitmapDecodeOptions.Default);
        Assert.AreEqual(BitmapDecodeStatus.Complete, decoder.Update(file, isFinalBlock: false), name);
        Assert.AreEqual(frames.Length, decoder.FrameCount, name);

        int[] order = [.. Enumerable.Range(0, frames.Length), .. Enumerable.Range(0, frames.Length).Reverse(), .. Enumerable.Range(0, 10).Select(_ => random.Next(frames.Length))];
        var targets = Enumerable.Range(0, 4).Select(_ => decoder.CreateTarget()).ToArray();
        foreach (var index in order)
        {
            var message = $"{name}, frame {index} of {frames.Length}";
            Assert.AreEqual(frames[index].Duration, decoder.GetFrame(index).Duration, message);
            Assert.IsTrue(decoder.GetFrame(index).IsComplete, message);
            var target = targets[random.Next(random.Next(1, 5))];
            var before = target.ToBitmap();
            var result = decoder.Decode(index, target);
            Assert.IsTrue(result.IsFinal, message);
            Assert.AreEqual(new Rect32(Point32.Zero, target.Size), result.Available, message);
            var after = target.ToBitmap();
            AssertSame(frames[index].Bitmap, after, message);
            for (var y = 0; y < after.Height; y++)
            {
                for (var x = 0; x < after.Width; x++)
                {
                    Assert.IsTrue(result.Changed.Contains(new Point32(x, y)) || before.GetRow(y).Slice(x * 4, 4).SequenceEqual(after.GetRow(y).Slice(x * 4, 4)), message);
                }
            }
        }

        // Pixels as other libraries have them
        var multiplied = new WritableBitmap(targets[0].Size, BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded);
        for (var index = 0; index < frames.Length; index++)
        {
            decoder.Decode(index, multiplied);
            var (expected, actual) = (frames[index].Bitmap.ConvertTo(multiplied.Format, multiplied.Alpha), multiplied.ToBitmap());
            for (var i = 0; i < expected.Pixels.Length; i++)
            {
                Assert.IsLessThanOrEqualTo(1, Math.Abs(expected.Pixels[i] - actual.Pixels[i]), $"{name}, frame {index}, byte {i}");
            }
        }
    }

    /// <summary>Gives the file to a decoder byte by byte. The first frame is shown as far as it has arrived, and all others when they are complete.</summary>
    public static void FilesInParts(IBitmapCodec codec, byte[] file, ExpectedFrame[] frames, string name)
    {
        using var decoder = codec.CreateDecoder(BitmapDecodeOptions.Default);
        WritableBitmap? target = null;
        var (frameCount, rowCount) = (0, 0);
        for (var length = 1; length <= file.Length; length++)
        {
            var message = $"{name}, {length} of {file.Length} bytes";
            if (decoder.Update(file.AsSpan(length - 1, 1), isFinalBlock: false) == BitmapDecodeStatus.NeedsHeader || decoder.FrameCount == 0)
            {
                Assert.AreEqual(0, frameCount, message);
                continue;
            }

            Assert.IsGreaterThanOrEqualTo(frameCount, decoder.FrameCount, message);
            target ??= decoder.CreateTarget();
            frameCount = decoder.FrameCount;
            var last = decoder.GetFrame(frameCount - 1);
            var result = decoder.Decode(frameCount - 1, target);
            if (last.IsComplete)
            {
                AssertSame(frames[frameCount - 1].Bitmap, target.ToBitmap(), message);
                Assert.IsTrue(result.IsFinal, message);
            }
            else if (frameCount == 1)
            {
                Assert.IsGreaterThanOrEqualTo(rowCount, result.Available.Height, message);
                rowCount = result.Available.Height;
                Assert.AreEqual(rowCount == 0 ? Rect32.Empty : new(0, 0, target.Width, rowCount), result.Available, message);
                var bitmap = ClearTransparent(target.ToBitmap());
                var available = rowCount * bitmap.Stride;
                Assert.IsTrue(frames[0].IsInterlaced || ClearTransparent(frames[0].Bitmap).Pixels[..available].SequenceEqual(bitmap.Pixels[..available]), message);
                Assert.IsFalse(bitmap.Pixels[available..].ContainsAnyExcept((byte)0), message);
            }
            else
            {
                Assert.AreEqual(default, result, message);
            }

            // The file ends here
            if (length % 17 == 0)
            {
                using var other = codec.CreateDecoder(s_incomplete);
                Assert.AreEqual(BitmapDecodeStatus.Complete, other.Update(file.AsSpan(0, length), isFinalBlock: true), message);
                var end = other.CreateTarget();
                for (var index = 0; index < other.FrameCount; index++)
                {
                    Assert.IsTrue(other.Decode(index, end).IsFinal, message);
                    if (index < other.FrameCount - 1)
                    {
                        AssertSame(frames[index].Bitmap, end.ToBitmap(), message);
                    }
                }
            }
        }
        Assert.AreEqual(frames.Length, frameCount, name);
    }

    /// <summary>
    /// Gives a file to a decoder byte by byte. Its first frame ends before its last pixels, and is below all others. This is known as soon as the frame is
    /// complete, and not only at the end of the file.
    /// </summary>
    public static void ShortFramesAreKnownInParts(IBitmapCodec codec, byte[] file, int frameCount, string name)
    {
        using var whole = codec.CreateDecoder(s_incomplete);
        Assert.AreEqual(BitmapDecodeStatus.Complete, whole.Update(file, isFinalBlock: true), name);
        Assert.AreEqual(frameCount, whole.FrameCount, name);
        var expected = new Bitmap[frameCount];
        for (var index = 0; index < frameCount; index++)
        {
            var target = whole.CreateTarget(); // A frame without one row leaves the target as it is
            Assert.IsTrue(whole.Decode(index, target).IsFinal, name);
            expected[index] = target.ToBitmap();
        }

        using var strict = codec.CreateDecoder(BitmapDecodeOptions.Default);
        using var decoder = codec.CreateDecoder(s_incomplete);
        var completeCount = 0;
        for (var length = 1; length <= file.Length; length++)
        {
            var message = $"{name}, {length} of {file.Length} bytes";
            strict.Update(file.AsSpan(length - 1, 1), isFinalBlock: false);
            if (decoder.Update(file.AsSpan(length - 1, 1), isFinalBlock: false) == BitmapDecodeStatus.NeedsHeader || decoder.FrameCount == 0)
            {
                continue;
            }

            decoder.Decode(0, decoder.CreateTarget()); // What has arrived of the first frame
            for (completeCount = 0; completeCount < decoder.FrameCount && decoder.GetFrame(completeCount).IsComplete; completeCount++)
            {
                var target = decoder.CreateTarget();
                Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => strict.Decode(completeCount, target), message).Error, message);
                Assert.IsTrue(decoder.Decode(completeCount, target).IsFinal, message);
                AssertSame(expected[completeCount], target.ToBitmap(), message);
            }
        }
        Assert.AreEqual(frameCount, completeCount, name);
    }

    /// <summary>
    /// Finds the largest image. The frames always have 4 bytes for a pixel, so the limit of the bitmap, which can have fewer, is not enough.
    /// </summary>
    /// <param name="codec">The codec.</param>
    /// <param name="create">Creates the start of a file with a size.</param>
    public static void LargerImagesAreRefused(IBitmapCodec codec, Func<Size32, byte[]> create)
    {
        var options = new BitmapDecodeOptions { Format = BitmapFormat.Gray8Srgb, MaxBytes = long.MaxValue };
        using (var decoder = codec.CreateDecoder(options))
        {
            Assert.AreEqual(BitmapDecodeStatus.NeedsData, decoder.Update(create(new(23_170, 23_170)), isFinalBlock: false));
        }
        foreach (var size in (Size32[])[new(23_171, 23_170), new(30_000, 30_000), new(32_768, 32_768)])
        {
            using var decoder = codec.CreateDecoder(options);
            Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => decoder.Update(create(size), isFinalBlock: false)).Error, size.ToString());
        }
    }

    /// <summary>Plays an animation several times.</summary>
    public static void NothingIsAllocated(IBitmapCodec codec, byte[] file)
    {
        foreach (var (format, alpha) in ((BitmapFormat, BitmapAlpha)[])[(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), (BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedLinear), (BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded)])
        {
            using var decoder = codec.CreateDecoder(BitmapDecodeOptions.Default);
            decoder.Update(file, isFinalBlock: true);
            var targets = Enumerable.Range(0, 2).Select(_ => new WritableBitmap(decoder.DecodedSize, format, alpha)).ToArray();
            var allocated = 0L;
            for (var i = 0; i < 5 * decoder.FrameCount; i++)
            {
                if (i == 2 * decoder.FrameCount)
                {
                    allocated = GC.GetAllocatedBytesForCurrentThread();
                }
                decoder.Decode(i % decoder.FrameCount, targets[i % 2]);
            }
            Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - allocated);
        }
    }

    /// <summary>Draws pixels with straight alpha over others, straight from the definition.</summary>
    public static void DrawOver(ReadOnlySpan<byte> source, Span<byte> target)
    {
        for (var i = 0; i < source.Length; i += 4)
        {
            int topShare = source[i + 3] * 255, belowShare = target[i + 3] * (255 - source[i + 3]), sum = topShare + belowShare;
            if (source[i + 3] == 0)
            {
                continue;
            }
            for (var channel = 0; channel < 3; channel++)
            {
                target[i + channel] = (byte)Math.Round((source[i + channel] * topShare + target[i + channel] * belowShare) / (double)sum, MidpointRounding.AwayFromZero);
            }
            target[i + 3] = (byte)Math.Round(sum / 255.0, MidpointRounding.AwayFromZero);
        }
    }

    // The color of a transparent pixel is nothing that anybody can see.
    public static void AssertSame(Bitmap expected, Bitmap actual, string message) => TestImages.AssertEqual(ClearTransparent(expected), ClearTransparent(actual), message);

    private static Bitmap ClearTransparent(Bitmap bitmap)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(bitmap.Pixels).ToArray();
        foreach (ref var pixel in pixels.AsSpan())
        {
            pixel = pixel >> 24 == 0 ? 0 : pixel;
        }
        return new(bitmap.Size, bitmap.Format, bitmap.Alpha, MemoryMarshal.AsBytes(pixels.AsSpan()));
    }
}
