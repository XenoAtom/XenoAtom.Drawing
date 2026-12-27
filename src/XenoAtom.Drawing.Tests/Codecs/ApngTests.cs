// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using XenoAtom.Drawing.Codecs;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>Animated PNG files that a simple encoder makes. The expected frames come from a plain model of the specification.</summary>
[TestClass]
public sealed class ApngTests
{
    private static readonly BitmapDecodeOptions s_incomplete = new() { AllowIncomplete = true };

    // What a pixel has, and the number of bits of a sample
    private static readonly (int ColorType, int BitDepth)[] s_formats = [(6, 8), (6, 8), (6, 16), (4, 8), (4, 16), (2, 8), (2, 16), (3, 4), (3, 8), (0, 1), (0, 8), (0, 16)];

    [TestMethod]
    public void Animations_AreDrawnLikeTheModel()
    {
        var random = new Random(1);
        for (var i = 0; i < 300; i++)
        {
            var (file, frames, image) = CreateAnimation(random, new(random.Next(1, 30), random.Next(1, 30)), random.Next(1, 9));
            AnimationAssert.FramesInAnyOrder(BitmapCodecs.Png, file, frames, random, $"file {i}");

            // This knows no animations, and shows the image that need not be a frame.
            var bitmap = Bitmap.Decode(file).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
            Assert.IsTrue(image.AsSpan().SequenceEqual(bitmap.Pixels), $"file {i}");
        }
    }

    [TestMethod]
    public void FilesInParts_ShowTheFirstFrameAndThenWholeOnes()
    {
        var random = new Random(2);
        for (var i = 0; i < 60; i++)
        {
            var (file, frames, _) = CreateAnimation(random, new(random.Next(5, 30), random.Next(5, 30)), random.Next(1, 5));
            AnimationAssert.FilesInParts(BitmapCodecs.Png, file, frames, $"file {i}");
        }
    }

    [TestMethod]
    public void EachOrientation_TurnsAllFrames()
    {
        var random = new Random(3);
        for (var orientation = BitmapOrientation.Normal; orientation <= BitmapOrientation.Rotate270; orientation++)
        {
            for (var i = 0; i < 10; i++)
            {
                var size = new Size32(random.Next(1, 50), random.Next(1, 50));
                byte[] exif = [.. "MM"u8, 0, 42, 0, 0, 0, 8, 0, 1, 1, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)orientation, 0, 0, 0, 0, 0, 0];
                var (file, frames, _) = CreateAnimation(random, size, 5, exif);
                AnimationAssert.FramesInAnyOrder(BitmapCodecs.Png, file, Array.ConvertAll(frames, frame => frame with { Bitmap = Turn(frame.Bitmap, orientation) }), random, $"{orientation}, file {i}");
            }
        }
    }

    [TestMethod]
    public void Loops_AreThoseOfTheFile()
    {
        var size = new Size32(1, 1);
        foreach (var (playCount, frameCount, expected) in ((int, int, int?)[])[(0, 2, 0), (1, 2, 1), (7, 2, 7), (0, 1, null)])
        {
            var builder = new ApngBuilder(size).AddAnimation(frameCount, playCount);
            for (var i = 0; i < frameCount; i++)
            {
                builder.AddControl(new(Point32.Zero, size)).AddPixels(size, new byte[4], isFrame: i > 0);
            }
            using var decoder = BitmapCodecs.Png.CreateDecoder(BitmapDecodeOptions.Default);
            decoder.Update(builder.ToArray(), isFinalBlock: true);
            Assert.AreEqual(expected, decoder.LoopCount);
        }
    }

    [TestMethod]
    public void WithoutFrames_TheFileHasItsImage()
    {
        // Only the promise, only the frame, and a promise that is not valid
        var size = new Size32(2, 1);
        var all = new Rect32(Point32.Zero, size);
        byte[] pixels = [1, 2, 3, 4, 5, 6, 7, 8];
        byte[][] files =
        [
            new ApngBuilder(size).AddAnimation(2).AddPixels(size, pixels, isFrame: false).ToArray(),
            new ApngBuilder(size).AddControl(all).AddPixels(size, pixels, isFrame: false).AddControl(all).AddPixels(size, new byte[8], isFrame: true).ToArray(),
            new ApngBuilder(size).AddAnimation(0).AddControl(all).AddPixels(size, pixels, isFrame: false).ToArray(),
            new ApngBuilder(size).AddChunk("acTL", 0, 0, 0, 1).AddControl(all).AddPixels(size, pixels, isFrame: false).ToArray(),
        ];
        foreach (var file in files)
        {
            using var decoder = BitmapCodecs.Png.CreateDecoder(BitmapDecodeOptions.Default);
            Assert.AreEqual(BitmapDecodeStatus.Complete, decoder.Update(file, isFinalBlock: false));
            Assert.AreEqual(1, decoder.FrameCount);
            Assert.IsNull(decoder.LoopCount);
            Assert.AreEqual(new BitmapFrameInfo { IsComplete = true }, decoder.GetFrame(0));
            var target = decoder.CreateTarget();
            Assert.IsTrue(decoder.Decode(0, target).IsFinal);
            Assert.IsTrue(target.ToBitmap().Pixels.SequenceEqual(pixels));
        }
    }

    [TestMethod]
    public void DamagedFrames_AreRefusedOrLeftOut()
    {
        var size = new Size32(3, 2);
        var all = new Rect32(Point32.Zero, size);
        var pixels = new byte[24];
        var wrongChecksum = Start().AddControl(all).AddPixels(size, pixels, isFrame: true).ToArray();
        wrongChecksum[wrongChecksum.AsSpan().LastIndexOf("fcTL"u8) + 30] ^= 1;

        // The first frame is right. Then follows something that is not.
        var files = new (string Name, byte[] File, int FrameCount)[]
        {
            ("checksum", wrongChecksum, 1),
            ("number", WithNumber(Start(), 7).AddControl(all).AddPixels(size, pixels, isFrame: true).ToArray(), 1),
            ("number of the pixels", WithNumber(Start().AddControl(all), 1).AddPixels(size, pixels, isFrame: true).ToArray(), 2),
            ("too wide", Start().AddControl(new(1, 0, 4, 2)).AddPixels(size, pixels, isFrame: true).ToArray(), 1),
            ("too far", Start().AddControl(Rect32.FromSize(0, int.MaxValue, 3, 2)).AddPixels(size, pixels, isFrame: true).ToArray(), 1),
            ("empty", Start().AddControl(new(1, 1, 1, 2)).AddPixels(size, pixels, isFrame: true).ToArray(), 1),
            ("disposal", Start().AddControl(all, disposal: 3).AddPixels(size, pixels, isFrame: true).ToArray(), 1),
            ("blending", Start().AddControl(all, blending: 2).AddPixels(size, pixels, isFrame: true).ToArray(), 1),
            ("no frame", Start().AddPixels(size, pixels, isFrame: true).ToArray(), 1),
            ("short", Start().AddChunk("fcTL", 0, 0, 0, 1).ToArray(), 1),
            ("no number", Start().AddControl(all).AddChunk("fdAT", 0, 0).ToArray(), 2),
        };
        foreach (var (name, file, frameCount) in files)
        {
            using var strict = BitmapCodecs.Png.CreateDecoder(BitmapDecodeOptions.Default);
            Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => strict.Update(file, isFinalBlock: true), name).Error);
            using var decoder = BitmapCodecs.Png.CreateDecoder(s_incomplete);
            Assert.AreEqual(BitmapDecodeStatus.Complete, decoder.Update(file, isFinalBlock: false), name);
            Assert.AreEqual(frameCount, decoder.FrameCount, name);
            var target = decoder.CreateTarget();
            for (var i = 0; i < frameCount; i++)
            {
                Assert.IsTrue(decoder.Decode(i, target).IsFinal, name);
            }

            // The image comes before the damage
            Assert.AreEqual(size, Bitmap.Decode(file).Size);
        }

        // The frame has no pixels, or too few. The one after it needs none of it.
        foreach (var second in (ApngBuilder[])[Start().AddControl(all), Start().AddControl(all).AddPixels(new(3, 1), pixels, isFrame: true)])
        {
            using var decoder = BitmapCodecs.Png.CreateDecoder(BitmapDecodeOptions.Default);
            decoder.Update(second.AddControl(all).AddPixels(size, pixels, isFrame: true).ToArray(), isFinalBlock: true);
            var target = decoder.CreateTarget();
            Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => decoder.Decode(1, target)).Error);
            Assert.IsTrue(decoder.Decode(2, target).IsFinal);
            Assert.IsTrue(decoder.Decode(0, target).IsFinal);
        }

        ApngBuilder Start() => new ApngBuilder(size).AddAnimation(3).AddControl(all).AddPixels(size, pixels, isFrame: false);

        static ApngBuilder WithNumber(ApngBuilder builder, int number)
        {
            builder.Number = number;
            return builder;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ShortFrames_AreKnownInParts(bool isInterlaced)
    {
        // The compressed pixels have a right end, but the last rows are not in them. No byte is above 4, because one that is in a wrong place names a filter.
        var random = new Random(1);
        var size = new Size32(9, 7);
        var pixels = new byte[size.Width * size.Height * 4];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)random.Next(5);
        }
        var file = new ApngBuilder(size, isInterlaced: isInterlaced).AddAnimation(3)
            .AddControl(new(Point32.Zero, size)).AddPixels(new(size.Width, 5), pixels, isFrame: false)
            .AddControl(new(1, 1, 3, 4)).AddPixels(new(2, 3), pixels, isFrame: true)
            .AddControl(new(5, 2, 8, 6), blending: 1).AddPixels(new(3, 4), pixels, isFrame: true).ToArray();
        AnimationAssert.ShortFramesAreKnownInParts(BitmapCodecs.Png, file, 3, "APNG");
    }

    [TestMethod]
    public void AChunkWithAWrongNumber_EndsItsFrame()
    {
        // The image of the file is no frame here, so the first frame is one with numbers, and is shown while it arrives.
        var random = new Random(2);
        var size = new Size32(8, 40);
        var pixels = new byte[size.Width * size.Height * 4];
        random.NextBytes(pixels);
        var file = new ApngBuilder(size).AddAnimation(1).AddPixels(size, pixels, isFrame: false).AddControl(new(Point32.Zero, size)).AddPixels(size, pixels, isFrame: true).ToArray();
        var chunk = 0;
        for (var i = 0; i < 12; i++)
        {
            chunk += 4 + file.AsSpan(chunk + 4).IndexOf("fdAT"u8);
        }
        chunk -= 4;
        file[chunk + 8] ^= 1;

        // The same as if the file had ended in front of it
        var expected = Decode(chunk, chunk, out var rowCount);
        Assert.IsGreaterThan(5, rowCount);
        Assert.IsLessThan(35, rowCount);
        for (var length = 1; length <= file.Length; length++)
        {
            AnimationAssert.AssertSame(expected, Decode(length, file.Length, out var count), $"{length} of {file.Length} bytes");
            Assert.AreEqual(rowCount, count);
        }

        Bitmap Decode(int firstLength, int length, out int rowCount)
        {
            using var decoder = BitmapCodecs.Png.CreateDecoder(s_incomplete);
            var target = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
            decoder.Update(file.AsSpan(0, firstLength), isFinalBlock: false);
            if (decoder.FrameCount > 0)
            {
                decoder.Decode(0, target);
            }
            Assert.AreEqual(BitmapDecodeStatus.Complete, decoder.Update(file.AsSpan(firstLength, length - firstLength), isFinalBlock: true));
            var result = decoder.Decode(0, target);
            Assert.IsTrue(result.IsFinal);
            rowCount = result.Available.Height;
            return target.ToBitmap();
        }
    }

    [TestMethod]
    public void LargerImages_AreRefused()
        => AnimationAssert.LargerImagesAreRefused(BitmapCodecs.Png, static size => new ApngBuilder(size, colorType: 0).AddAnimation(1).AddControl(new(0, 0, size.Width, size.Height)).AddPixels(new(1, 1), [0], isFrame: false).ToArray()[..^12]);

    [TestMethod]
    public void FromFrameToFrame_NothingIsAllocated()
    {
        var random = new Random(4);
        for (var i = 0; i < 12; i++)
        {
            AnimationAssert.NothingIsAllocated(BitmapCodecs.Png, CreateAnimation(random, new(70, 40), 6).File);
        }
    }

    [TestMethod]
    public void DrawOver_GivesTheExactResult()
    {
        var random = new Random(5);
        for (var length = 0; length < 60; length++)
        {
            for (var i = 0; i < 200; i++)
            {
                var (source, target) = (CreatePixels(random, length, 4), CreatePixels(random, length, 4));
                var expected = target.ToArray();
                AnimationAssert.DrawOver(source, expected);
                BlendKernels.DrawOver(source, target);
                CollectionAssert.AreEqual(expected, target);
            }
        }
    }

    // Random numbers, whose last channel is the alpha: 0, 255 or anything, for some pixels in a row.
    private static byte[] CreatePixels(Random random, int count, int bytesPerPixel, int alphaBytes = 1)
    {
        var pixels = new byte[count * bytesPerPixel];
        random.NextBytes(pixels);
        for (var i = 0; i < count;)
        {
            var kind = random.Next(3);
            for (var end = Math.Min(count, i + random.Next(1, 12)); i < end; i++)
            {
                if (kind < 2)
                {
                    pixels.AsSpan((i + 1) * bytesPerPixel - alphaBytes, alphaBytes).Fill(kind == 0 ? (byte)0 : (byte)255);
                }
            }
        }
        return pixels;
    }

    private static Bitmap Turn(Bitmap bitmap, BitmapOrientation orientation)
    {
        var size = orientation.Turn(bitmap.Size);
        var pixels = new byte[bitmap.Pixels.Length];
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var (toX, toY) = TestImages.Turn(orientation, x, y, bitmap.Size);
                bitmap.GetRow(y).Slice(x * 4, 4).CopyTo(pixels.AsSpan((toY * size.Width + toX) * 4));
            }
        }
        return new(size, bitmap.Format, bitmap.Alpha, pixels);
    }

    // Random frames, and what each one shows, pixel by pixel as the specification says it. The image is what programs show that know no animations.
    internal static (byte[] File, ExpectedFrame[] Frames, byte[] Image) CreateAnimation(Random random, Size32 size, int frameCount, byte[]? exif = null)
    {
        var (colorType, bitDepth) = s_formats[random.Next(s_formats.Length)];
        var isInterlaced = random.Next(4) == 0;
        var builder = new ApngBuilder(size, colorType, bitDepth, isInterlaced).AddAnimation(frameCount);
        if (exif is not null)
        {
            builder.AddChunk("eXIf", exif);
        }
        var palette = CreatePixels(random, 1 << Math.Min(bitDepth, 8), 4);
        if (colorType == 3)
        {
            builder.AddChunk("PLTE", [.. palette.Where((_, i) => i % 4 < 3)]).AddChunk("tRNS", [.. palette.Where((_, i) => i % 4 == 3)]);
        }

        byte[]? image = null;
        if (random.Next(2) == 0)
        {
            var pixels = CreateRows(size);
            builder.AddPixels(size, pixels, isFrame: false);
            image = ToRgba(pixels, size);
        }

        var canvas = new byte[size.Width * size.Height * 4];
        var frames = new ExpectedFrame[frameCount];
        for (var i = 0; i < frameCount; i++)
        {
            var isImage = i == 0 && image is null;
            var isWhole = isImage || random.Next(3) == 0;
            var (left, top) = isWhole ? (0, 0) : (random.Next(size.Width), random.Next(size.Height));
            var area = isWhole ? new(Point32.Zero, size) : Rect32.FromSize(left, top, random.Next(1, size.Width - left + 1), random.Next(1, size.Height - top + 1));
            var (above, below, disposal, blending) = (random.Next(65536), random.Next(3) * random.Next(1000), random.Next(3), random.Next(2));
            var rows = CreateRows(area.Size);
            builder.AddControl(area, above, below, disposal, blending).AddPixels(area.Size, rows, isFrame: !isImage, partLength: random.Next(1, 300));
            var pixels = ToRgba(rows, area.Size);
            image ??= pixels;

            var before = canvas.ToArray();
            for (var y = 0; y < area.Height; y++)
            {
                var row = pixels.AsSpan(y * area.Width * 4, area.Width * 4);
                var target = canvas.AsSpan(((area.Top + y) * size.Width + area.Left) * 4, row.Length);
                if (blending == 0)
                {
                    row.CopyTo(target);
                }
                else
                {
                    AnimationAssert.DrawOver(row, target);
                }
            }
            var duration = TimeSpan.FromTicks(above * TimeSpan.TicksPerSecond / (below == 0 ? 100 : below));
            frames[i] = new(new(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, canvas), duration, isInterlaced);

            for (var y = area.Top; y < area.Bottom; y++)
            {
                for (var position = (y * size.Width + area.Left) * 4; position < (y * size.Width + area.Right) * 4; position++)
                {
                    canvas[position] = disposal switch { 1 => 0, 2 => before[position], _ => canvas[position] };
                }
            }
        }
        return (builder.ToArray(), frames, image!);

        byte[] CreateRows(Size32 size)
        {
            if (colorType is 4 or 6)
            {
                return CreatePixels(random, size.Width * size.Height, (colorType == 4 ? 2 : 4) * bitDepth / 8, bitDepth / 8);
            }
            var rows = new byte[(size.Width * bitDepth * (colorType == 2 ? 3 : 1) + 7) / 8 * size.Height];
            random.NextBytes(rows);
            return rows;
        }

        // The definition of each kind of pixel
        byte[] ToRgba(byte[] rows, Size32 size)
        {
            var channels = colorType switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 };
            var stride = (size.Width * bitDepth * channels + 7) / 8;
            var result = new byte[size.Width * size.Height * 4];
            for (var i = 0; i < size.Width * size.Height; i++)
            {
                var (y, x) = Math.DivRem(i, size.Width);
                var pixel = result.AsSpan(i * 4, 4);
                switch (colorType)
                {
                    case 3:
                        palette.AsSpan(GetSample(0) * 4, 4).CopyTo(pixel);
                        break;
                    case 0 or 4:
                        pixel[..3].Fill(Get8(0));
                        pixel[3] = colorType == 4 ? Get8(1) : (byte)255;
                        break;
                    default:
                        (pixel[0], pixel[1], pixel[2], pixel[3]) = (Get8(0), Get8(1), Get8(2), colorType == 6 ? Get8(3) : (byte)255);
                        break;
                }

                byte Get8(int channel) => (byte)Math.Round(GetSample(channel) * 255.0 / ((1 << bitDepth) - 1), MidpointRounding.AwayFromZero);

                int GetSample(int channel)
                {
                    var bit = (x * channels + channel) * bitDepth;
                    var row = rows.AsSpan(y * stride, stride);
                    return bitDepth == 16 ? BinaryPrimitives.ReadUInt16BigEndian(row[(bit / 8)..]) : row[bit / 8] >> (8 - bitDepth - bit % 8) & (1 << bitDepth) - 1;
                }
            }
            return result;
        }
    }
}
