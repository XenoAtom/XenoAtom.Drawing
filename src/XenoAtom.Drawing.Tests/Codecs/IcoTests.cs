// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>Icons and cursors of which the images are written here.</summary>
[TestClass]
public sealed class IcoTests
{
    private static readonly BitmapDecodeOptions s_incomplete = new() { AllowIncomplete = true };

    [TestMethod]
    [DataRow(0, 0, 256)]
    [DataRow(1, 1, 16)]
    [DataRow(16, 16, 16)]
    [DataRow(17, 0, 32)]
    [DataRow(0, 17, 32)]
    [DataRow(48, 20, 48)]
    [DataRow(49, 1, 256)]
    [DataRow(300, 300, 256)]
    public void MinSize_ChoosesTheImage(int minWidth, int minHeight, int expected)
    {
        // A size of 256 is written as 0.
        var random = new Random(1);
        var images = ((int[])[32, 256, 16, 48]).Select(size => new Image(new(size, size), 32, CreatePng(random, new(size, size)))).ToArray();
        var file = CreateFile(1, images);
        var options = new BitmapDecodeOptions { MinSize = new(minWidth, minHeight) };
        var bitmap = Bitmap.Decode(images.Single(image => image.Size.Width == expected).Data);
        TestImages.AssertEqual(bitmap, Bitmap.Decode(file, options));
        TestImages.AssertEqual(bitmap, DecodeInParts(file, options, partLength: 1000, out _));

        // Without a wish, everything is about the largest one.
        var info = BitmapInfo.Read(file);
        Assert.AreEqual("ICO", info.Codec.Name);
        Assert.AreEqual(new Size32(256, 256), info.Size);
        Assert.IsTrue(info.HasAlpha);
        Assert.IsNull(info.HotSpot);
    }

    [TestMethod]
    public void MostColors_AreChosen()
    {
        var random = new Random(2);
        var size = new Size32(16, 16);
        var images = ((int[])[4, 32, 8]).Select(bitCount => new Image(size, bitCount, CreatePng(random, size))).ToArray();
        TestImages.AssertEqual(Bitmap.Decode(images[1].Data), Bitmap.Decode(CreateFile(1, images)));

        // The same place in a cursor is its hot spot, and the first image counts.
        var cursor = CreateFile(2, images);
        TestImages.AssertEqual(Bitmap.Decode(images[0].Data), Bitmap.Decode(cursor));
        Assert.AreEqual(new Point32(1, 4), BitmapInfo.Read(cursor).HotSpot);
        using var decoder = BitmapCodecs.Ico.CreateDecoder(BitmapDecodeOptions.Default);
        decoder.Update(cursor, isFinalBlock: true);
        Assert.AreEqual(new Point32(1, 4), decoder.Info!.HotSpot);
    }

    [TestMethod]
    public void EachBitCount_WithItsMask()
    {
        var random = new Random(3);
        foreach (var bitCount in (int[])[1, 4, 8, 16, 24, 32])
        {
            for (var i = 0; i < 30; i++)
            {
                var message = $"{bitCount} bits, file {i}";
                var size = new Size32(random.Next(2, 40), random.Next(1, 20));
                var (builder, expected) = BmpTests.Create(random, size, bitCount, headerLength: 40, isIcon: true);
                var mask = new byte[BmpBuilder.GetStride(size.Width, 1) * size.Height];
                random.NextBytes(mask);
                builder.End = mask;

                // The alpha of the pixels counts, unless all of it is 0. Then the mask does.
                var hasAlpha = false;
                if (bitCount == 32)
                {
                    foreach (ref var pixel in MemoryMarshal.Cast<byte, uint>(builder.Pixels))
                    {
                        pixel &= i % 2 == 0 ? uint.MaxValue : 0xFFFFFF;
                        hasAlpha |= pixel >> 24 != 0;
                    }
                }
                var icon = Bitmap.Create(size, expected.Format, expected.Alpha, 0, (pixels, _) =>
                {
                    expected.Pixels.CopyTo(pixels);
                    for (var y = 0; y < size.Height; y++)
                    {
                        for (var x = 0; x < size.Width; x++)
                        {
                            var row = size.Height - 1 - y;
                            var pixel = pixels.Slice((y * size.Width + x) * 4, 4);
                            if (hasAlpha)
                            {
                                pixel[3] = builder.Pixels[(row * size.Width + x) * 4 + 3];
                            }
                            else if ((mask[row * BmpBuilder.GetStride(size.Width, 1) + x / 8] >> (7 - x % 8) & 1) != 0)
                            {
                                pixel.Clear();
                            }
                        }
                    }
                });

                // Nothing is shown before the mask has arrived. What comes after the image does not matter.
                var after = CreatePng(random, new(1, 1));
                var file = CreateFile(1, [new(size, bitCount, builder.ToImage(size.Height * 2)), new(new(1, 1), 32, after)]);
                TestImages.AssertEqual(icon, ToStraight(Bitmap.Decode(file)), message);
                TestImages.AssertEqual(icon, ToStraight(DecodeInParts(file, BitmapDecodeOptions.Default, partLength: 1, out var length)), message);
                Assert.AreEqual(file.Length - after.Length, length, message);
            }
        }
    }

    [TestMethod]
    public void Mask_CanBeMissing()
    {
        var size = new Size32(2, 2);
        byte[] pixels = [1, 2, 3, 0, 4, 5, 6, 0, 7, 8, 9, 0, 10, 11, 12, 0];
        var file = CreateFile(1, [new(size, 32, new BmpBuilder(size, 32) { Pixels = pixels }.ToImage(4))]);
        const string Expected = "090807FF0C0B0AFF030201FF060504FF";
        Assert.AreEqual(Expected, Convert.ToHexString(Bitmap.Decode(file).Pixels));
        Assert.AreEqual(Expected, Convert.ToHexString(DecodeInParts(file, BitmapDecodeOptions.Default, partLength: 1, out _).Pixels));
    }

    [TestMethod]
    public void DamagedFiles_AreRefused()
    {
        var random = new Random(4);
        var size = new Size32(8, 8);
        var file = CreateFile(1, [new(size, 32, CreatePng(random, size))]);
        for (var length = 6; length < file.Length - 12; length++)
        {
            AssertRefused(file[..length], BitmapDecodeError.Damaged);
        }

        AssertRefused([0, 0, 1, 0, 0, 0], BitmapDecodeError.UnknownFormat);
        AssertRefused([0, 0, 3, 0, 1, 0], BitmapDecodeError.UnknownFormat);
        AssertRefused([0, 0, 1, 0, 255, 255], BitmapDecodeError.Damaged);
        AssertRefused(Change(8, 0), BitmapDecodeError.Damaged);
        AssertRefused(Change(8, 3), BitmapDecodeError.Damaged);
        AssertRefused(Change(8, -1), BitmapDecodeError.Damaged);
        AssertRefused(Change(12, file.Length), BitmapDecodeError.Damaged);
        AssertRefused(Change(12, int.MaxValue), BitmapDecodeError.Damaged);

        // An icon has no runs, and is never an icon itself.
        var runs = new BmpBuilder(size, 8) { Compression = 1, Palette = new byte[3], Pixels = [0, 1] }.ToImage(16);
        AssertRefused(CreateFile(1, [new(size, 8, runs)]), BitmapDecodeError.Unsupported);
        AssertRefused(CreateFile(1, [new(size, 8, file)]), BitmapDecodeError.Damaged);

        // Half of the rows, without a mask
        var part = new BmpBuilder(new(1, 2), 32) { Pixels = [1, 2, 3, 4, 5] }.ToImage(4);
        var incomplete = CreateFile(1, [new(new(1, 2), 32, part)]);
        AssertRefused(incomplete, BitmapDecodeError.Damaged);
        Assert.AreEqual("0000000003020104", Convert.ToHexString(Bitmap.Decode(incomplete, s_incomplete).Pixels));

        byte[] Change(int position, int value)
        {
            var result = file.ToArray();
            BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(6 + position), value);
            return result;
        }

        static void AssertRefused(byte[] file, BitmapDecodeError error)
        {
            Assert.AreEqual(error, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file)).Error);
            if (error != BitmapDecodeError.UnknownFormat)
            {
                Assert.AreEqual(error, Assert.ThrowsExactly<BitmapDecodeException>(() => DecodeInParts(file, BitmapDecodeOptions.Default, partLength: 7, out _)).Error);
            }
        }
    }

    /// <summary>Creates an icon with two images: a PNG file, and a larger one with pixels and a mask.</summary>
    internal static byte[] Create(Random random, int bitCount)
    {
        var size = new Size32(random.Next(10, 40), random.Next(10, 40));
        var (builder, _) = BmpTests.Create(random, size, bitCount, headerLength: 40, isIcon: true);
        builder.End = new byte[BmpBuilder.GetStride(size.Width, 1) * size.Height];
        random.NextBytes(builder.End);
        return CreateFile(1, [new(new(9, 9), 32, CreatePng(random, new(9, 9))), new(size, bitCount, builder.ToImage(size.Height * 2))]);
    }

    // Gives the file to a decoder in parts until it has the image.
    private static Bitmap DecodeInParts(byte[] file, BitmapDecodeOptions options, int partLength, out int length)
    {
        using var decoder = BitmapCodecs.Ico.CreateDecoder(options);
        WritableBitmap? target = null;
        for (length = 0; length < file.Length;)
        {
            var part = file.AsSpan(length, Math.Min(partLength, file.Length - length));
            length += part.Length;
            var status = decoder.Update(part, isFinalBlock: length == file.Length);
            if (status == BitmapDecodeStatus.NeedsHeader)
            {
                continue;
            }
            Assert.AreEqual(1, decoder.FrameCount);
            target ??= decoder.CreateTarget();
            var result = decoder.Decode(0, target);
            // The pixels of a PNG file end before the file does.
            Assert.IsTrue(result.IsFinal || status != BitmapDecodeStatus.Complete);
            if (result.IsFinal)
            {
                Assert.AreEqual(new Rect32(Point32.Zero, target.Size), result.Available);
                return target.ToBitmap();
            }
        }
        throw new InvalidOperationException("The file ends without its image.");
    }

    private static Bitmap ToStraight(Bitmap bitmap) => bitmap.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);

    private static byte[] CreatePng(Random random, Size32 size) => TestImages.CreateRandom(random, size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight).Encode(PngEncodeOptions.Default);

    private readonly record struct Image(Size32 Size, int BitCount, byte[] Data);

    // An icon is of kind 1, and a cursor of kind 2.
    private static byte[] CreateFile(byte kind, Image[] images)
    {
        List<byte> file = [0, 0, kind, 0, (byte)images.Length, 0];
        var position = 6 + images.Length * 16;
        foreach (var image in images)
        {
            // One plane, and the number of bits. A cursor has its hot spot there.
            file.AddRange([(byte)image.Size.Width, (byte)image.Size.Height, 0, 0, 1, 0, (byte)image.BitCount, 0]);
            file.AddRange(BitConverter.GetBytes(image.Data.Length));
            file.AddRange(BitConverter.GetBytes(position));
            position += image.Data.Length;
        }
        foreach (var image in images)
        {
            file.AddRange(image.Data);
        }
        return [.. file];
    }
}
