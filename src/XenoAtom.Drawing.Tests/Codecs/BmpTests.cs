// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>BMP files that a simple encoder makes. The expected pixels come from the definitions of the format.</summary>
[TestClass]
public sealed class BmpTests
{
    private static readonly BitmapDecodeOptions s_incomplete = new() { AllowIncomplete = true };

    [TestMethod]
    public void EachBitCount_WithEachHeader()
    {
        var random = new Random(1);
        foreach (var headerLength in (int[])[12, 16, 40, 52, 56, 64, 108, 124])
        {
            foreach (var bitCount in (int[])[1, 2, 4, 8, 16, 24, 32])
            {
                for (var i = 0; i < 20; i++)
                {
                    var (builder, expected) = Create(random, new(random.Next(1, 40), random.Next(1, 20)), bitCount, headerLength);
                    var file = builder.ToArray();
                    var message = $"{bitCount} bits, header of {headerLength} bytes, file {i}";
                    var info = BitmapInfo.Read(file);
                    Assert.AreEqual("BMP", info.Codec.Name, message);
                    Assert.AreEqual(expected.Size, info.Size, message);
                    Assert.AreEqual(BitmapOrientation.Normal, info.Orientation, message);
                    AssertSame(expected, Bitmap.Decode(file), message);
                    CheckParts(file, expected, builder.IsTopDown, message);
                }
            }
        }
    }

    // Any bits that are side by side can be a color. The other ones mean nothing.
    [TestMethod]
    public void EachMask_GivesItsColor()
    {
        var random = new Random(2);
        for (var i = 0; i < 400; i++)
        {
            var bitCount = random.Next(2) == 0 ? 16 : 32;
            var hasAlpha = random.Next(2) == 0;
            var masks = CreateMasks(random, bitCount, hasAlpha);
            var size = new Size32(random.Next(1, 20), random.Next(1, 5));
            var pixels = CreatePixels(random, size, bitCount);

            // The alpha can be in a long header, or after a short one
            var (headerLength, compression) = hasAlpha ? random.Next(3) switch { 0 => (56, 3), 1 => (124, 3), _ => (40, 6) } : random.Next(3) switch { 0 => (40, 3), 1 => (52, 3), _ => (108, 3) };
            var file = new BmpBuilder(size, bitCount) { HeaderLength = headerLength, Compression = compression, Masks = hasAlpha || headerLength == 108 ? masks : masks[..3], Pixels = pixels, IsTopDown = true }.ToArray();
            var message = $"file {i}, {bitCount} bits, {string.Join(' ', masks.Select(mask => mask.ToString("X8", CultureInfo.InvariantCulture)))}";
            var bitmap = Bitmap.Decode(file).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
            Assert.AreEqual(hasAlpha, BitmapInfo.Read(file).HasAlpha, message);
            for (var y = 0; y < size.Height; y++)
            {
                for (var x = 0; x < size.Width; x++)
                {
                    var row = pixels.AsSpan(y * BmpBuilder.GetStride(size.Width, bitCount));
                    var pixel = bitCount == 16 ? BinaryPrimitives.ReadUInt16LittleEndian(row[(x * 2)..]) : BinaryPrimitives.ReadUInt32LittleEndian(row[(x * 4)..]);
                    var actual = bitmap.GetRow(y).Slice(x * 4, 4);
                    for (var channel = 0; channel < 4; channel++)
                    {
                        Assert.AreEqual(channel == 3 && !hasAlpha ? 255 : GetSample(pixel, masks[channel]), actual[channel], message);
                    }
                }
            }
        }

        // Rounded to 8 bits. Of more, only the highest ones count.
        static int GetSample(uint pixel, uint mask)
        {
            var count = BitOperations.PopCount(mask);
            var sample = mask == 0 ? 0 : (pixel & mask) >> BitOperations.TrailingZeroCount(mask);
            return count == 0 ? 0 : count > 8 ? (int)(sample >> (count - 8)) : (int)Math.Round(sample * 255.0 / ((1 << count) - 1), MidpointRounding.AwayFromZero);
        }
    }

    [TestMethod]
    public void Runs_AreDrawnLikeTheModel()
    {
        var random = new Random(3);
        for (var i = 0; i < 400; i++)
        {
            var bitCount = random.Next(3) switch { 0 => 4, 1 => 8, _ => 24 };
            var size = new Size32(random.Next(1, 40), random.Next(1, 12));
            var palette = CreatePalette(random, bitCount == 24 ? 0 : 1 << bitCount);
            var (runs, pixels) = CreateRuns(random, size, bitCount, palette);
            var file = new BmpBuilder(size, bitCount) { HeaderLength = bitCount == 24 ? 64 : 40, Compression = bitCount switch { 4 => 2, 8 => 1, _ => 4 }, Palette = palette, Pixels = runs }.ToArray();
            var expected = new Bitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, pixels);
            AssertSame(expected, Bitmap.Decode(file), $"file {i}, {bitCount} bits");
            CheckParts(file, expected, isTopDown: false, $"file {i}, {bitCount} bits");
        }
    }

    // The rows of the file as they arrive, usually from the bottom to the top
    private static void CheckParts(byte[] file, Bitmap expected, bool isTopDown, string name)
    {
        using var decoder = BitmapCodecs.Bmp.CreateDecoder(BitmapDecodeOptions.Default);
        WritableBitmap? target = null;
        var rowCount = 0;
        for (var length = 1; length <= file.Length; length++)
        {
            var message = $"{name}, {length} of {file.Length} bytes";
            var status = decoder.Update(file.AsSpan(length - 1, 1), isFinalBlock: length == file.Length);
            if (status == BitmapDecodeStatus.NeedsHeader)
            {
                continue;
            }
            target ??= new(expected.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
            var result = decoder.Decode(0, target);
            var newRowCount = result.Available.Height;
            Assert.IsGreaterThanOrEqualTo(rowCount, newRowCount, message);
            rowCount = newRowCount;
            var (top, bottom) = isTopDown ? (0, rowCount) : (expected.Height - rowCount, expected.Height);
            Assert.AreEqual(rowCount == 0 ? Rect32.Empty : new(0, top, expected.Width, bottom), result.Available, message);
            Assert.IsTrue(result.IsFinal || length < file.Length, message);
            var bitmap = target.ToBitmap();
            for (var y = 0; y < expected.Height; y++)
            {
                var row = bitmap.GetRow(y);
                Assert.IsTrue(y >= top && y < bottom ? row.SequenceEqual(expected.GetRow(y)) : !row.ContainsAnyExcept((byte)0), message);
            }
        }
        Assert.AreEqual(expected.Height, rowCount, name);
    }

    [TestMethod]
    public void UnusualHeaders_AreUnderstood()
    {
        byte[] palette = [1, 2, 3, 4, 5, 6];
        byte[] pixels = [0, 1, 2, 3];
        var size = new Size32(4, 1);

        // Colors that the file does not have are black. The number of colors, and the place of the pixels, can be wrong.
        const string Expected = "010203FF040506FF000000FF000000FF";
        var usual = new BmpBuilder(size, 8) { Palette = palette, Pixels = pixels }.ToArray();
        var tooManyColors = usual.ToArray();
        tooManyColors[14 + 32] = 200;
        var withoutPlace = new BmpBuilder(size, 8) { Palette = [.. palette, .. new byte[254 * 3]], Pixels = pixels }.ToArray();
        withoutPlace.AsSpan(10, 4).Clear();
        var withGap = new BmpBuilder(size, 8) { Palette = palette, Pixels = pixels, GapLength = 7 }.ToArray();
        foreach (var file in (byte[][])[usual, tooManyColors, withoutPlace, withGap])
        {
            Assert.AreEqual(Expected, Convert.ToHexString(Bitmap.Decode(file).Pixels));
        }

        // The bytes that only fill up the last row can be missing
        var short24 = new BmpBuilder(new(1, 2), 24) { Pixels = [1, 2, 3, 0, 4, 5, 6] }.ToArray();
        Assert.AreEqual("060504FF030201FF", Convert.ToHexString(Bitmap.Decode(short24).Pixels));

        var density = BitmapInfo.Read(new BmpBuilder(size, 8) { Palette = palette, Pixels = pixels, Density = (10000, 5000) }.ToArray()).Density;
        Assert.AreEqual(new SizeF64(254, 127), density);
        Assert.IsNull(BitmapInfo.Read(usual).Density);
    }

    [TestMethod]
    public void Profiles_AreRead()
    {
        var size = new Size32(1, 1);
        byte[] pixels = [30, 60, 90, 255];
        uint[] masks = [0xFF0000, 0xFF00, 0xFF, 0xFF000000];

        // The places of sRGB, with their brightness and without, and a gamma of 1: linear light
        foreach (var places in (double[][])[[0.4124, 0.2126, 0.0193, 0.3576, 0.7152, 0.1192, 0.1805, 0.0722, 0.9505], [0.64, 0.33, 0.03, 0.3, 0.6, 0.1, 0.15, 0.06, 0.79]])
        {
            int[] numbers = [0, .. places.Select(value => (int)(value * (1 << 30))), 65536, 65536, 65536];
            var linear = Decode(108, numbers.SelectMany(BitConverter.GetBytes).ToArray(), []);
            var expected = new Bitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, [.. ((double[])[90, 60, 30]).Select(value => Encode(value / 255)), 255]);
            TestImages.AssertEqual(expected, linear);
        }

        // Without sense, or with the name of sRGB, the numbers are those of sRGB.
        Assert.AreEqual("5A3C1EFF", Convert.ToHexString(Decode(108, new byte[52], []).Pixels));
        Assert.AreEqual("5A3C1EFF", Convert.ToHexString(Decode(108, [.. "BGRs"u8], []).Pixels));

        // A profile that is somewhere else, and one that is damaged. The file waits for them.
        byte[] outside = [.. "DEBM"u8, .. new byte[52], .. BitConverter.GetBytes(1000), .. BitConverter.GetBytes(500)];
        var file = Create(124, outside, []);
        Assert.IsFalse(BitmapCodecs.Bmp.TryReadInfo(file, out _));
        Assert.AreEqual(BitmapDecodeError.Unsupported, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file)).Error);
        Assert.AreEqual("5A3C1EFF", Convert.ToHexString(Bitmap.Decode(file, new BitmapDecodeOptions { IgnoreUnsupportedProfile = true }).Pixels));

        byte[] Create(int headerLength, byte[] colorSpace, byte[] end)
            => new BmpBuilder(size, 32) { HeaderLength = headerLength, Compression = 3, Masks = masks, ColorSpace = colorSpace, Pixels = pixels, End = end }.ToArray();

        Bitmap Decode(int headerLength, byte[] colorSpace, byte[] end) => Bitmap.Decode(Create(headerLength, colorSpace, end)).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);

        static byte Encode(double value) => (byte)Math.Round(255 * (value <= 0.0031308 ? value * 12.92 : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055));
    }

    [TestMethod]
    public void DamagedFiles_AreRefused()
    {
        var size = new Size32(4, 4);
        var pixels = new byte[64];
        AssertRefused([.. "BM"u8, .. new byte[12], 13, 0, 0, 0], BitmapDecodeError.UnknownFormat);
        AssertRefused(new BmpBuilder(size, 32) { Pixels = pixels }.ToArray()[..40]);
        AssertRefused(new BmpBuilder(size, 32) { Pixels = pixels[..63] }.ToArray());
        AssertRefused(new BmpBuilder(new(0, 4), 32) { Pixels = pixels }.ToArray());
        AssertRefused(new BmpBuilder(new(-4, 4), 32) { Pixels = pixels }.ToArray());
        AssertRefused(new BmpBuilder(new(4, 0), 32) { Pixels = pixels }.ToArray());
        AssertRefused(new BmpBuilder(new(4, int.MinValue), 32) { Pixels = pixels }.ToArray());
        AssertRefused(new BmpBuilder(size, 32) { Compression = 3, Masks = [0xFF, 0xFF00, 0x1FF00], Pixels = pixels }.ToArray());
        AssertRefused(new BmpBuilder(size, 32) { Compression = 3, Masks = [0xF0F, 0xF000, 0xF0000], Pixels = pixels }.ToArray());
        AssertRefused(new BmpBuilder(size, 8) { Compression = 1, Palette = new byte[3], Pixels = [4, 0, 0, 0, 4, 0] }.ToArray());
        AssertRefused(new BmpBuilder(size, 3) { Pixels = pixels }.ToArray(), BitmapDecodeError.Unsupported);
        AssertRefused(new BmpBuilder(size, 8) { Compression = 2, Pixels = pixels }.ToArray(), BitmapDecodeError.Unsupported);
        AssertRefused(new BmpBuilder(size, 24) { Compression = 5, Pixels = pixels }.ToArray(), BitmapDecodeError.Unsupported);
        AssertRefused(new BmpBuilder(new(30_000, 30_000), 32).ToArray(), BitmapDecodeError.LimitExceeded);
        AssertRefused(new BmpBuilder(new(10_000, 10_000), 32).ToArray());

        // Rows that are there
        var part = Bitmap.Decode(new BmpBuilder(new(1, 3), 32) { Pixels = [1, 2, 3, 4, 5, 6, 7, 8, 9] }.ToArray(), s_incomplete);
        Assert.AreEqual("00000000070605FF030201FF", Convert.ToHexString(part.Pixels));

        static void AssertRefused(byte[] file, BitmapDecodeError error = BitmapDecodeError.Damaged)
            => Assert.AreEqual(error, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file)).Error);
    }

    private static void AssertSame(Bitmap expected, Bitmap actual, string message) => TestImages.AssertEqual(expected, actual.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), message);

    private static byte[] CreatePalette(Random random, int count)
    {
        var palette = new byte[count * 3];
        random.NextBytes(palette);
        return palette;
    }

    private static byte[] CreatePixels(Random random, Size32 size, int bitCount)
    {
        var pixels = new byte[BmpBuilder.GetStride(size.Width, bitCount) * size.Height];
        random.NextBytes(pixels);
        return pixels;
    }

    private static uint[] CreateMasks(Random random, int bitCount, bool hasAlpha)
    {
        // From the lowest bit up, in any order, with gaps
        var masks = new uint[4];
        var bit = 0;
        foreach (var channel in Enumerable.Range(0, hasAlpha ? 4 : 3).OrderBy(_ => random.Next()).ToArray())
        {
            bit += random.Next(2);
            var count = Math.Min(random.Next(1, bitCount == 16 ? 6 : 12), bitCount - bit);
            if (count > 0)
            {
                masks[channel] = (uint)((1L << count) - 1) << bit;
                bit += count;
            }
        }
        if (hasAlpha && masks[3] == 0)
        {
            return CreateMasks(random, bitCount, hasAlpha);
        }
        return masks;
    }

    // The suite has reference images. All with 8 bits show the same one, and so does the one with runs of 24 bits.
    [TestMethod]
    [DataRow("pal1.bmp", "54483daf3c817e923ab0c4fa54f15b81e8d515522319e616be5477542ad9ae8a")]
    [DataRow("pal4.bmp", "2b322fe79adba0175a70554025496bcb2140a63a08121e977c6027a1ef2161d6")]
    [DataRow("pal4rle.bmp", "2b322fe79adba0175a70554025496bcb2140a63a08121e977c6027a1ef2161d6")]
    [DataRow("pal8.bmp", "9f33d52c158d285928d5c27e5b59b84aaa26a53ab5d204383d72889c6f6d9051")]
    [DataRow("pal8os2.bmp", "9f33d52c158d285928d5c27e5b59b84aaa26a53ab5d204383d72889c6f6d9051")]
    [DataRow("pal8rle.bmp", "9f33d52c158d285928d5c27e5b59b84aaa26a53ab5d204383d72889c6f6d9051")]
    [DataRow("pal8topdown.bmp", "9f33d52c158d285928d5c27e5b59b84aaa26a53ab5d204383d72889c6f6d9051")]
    [DataRow("rgb24rle24.bmp", "9f33d52c158d285928d5c27e5b59b84aaa26a53ab5d204383d72889c6f6d9051")]
    [DataRow("rgba16-4444.bmp", "9b5afa2c715bbf9c666d00fd14b9c067b6209eb1f6b33c05e0925fbd5110f6ad")]
    public void FilesOfASuite_ShowTheirReference(string name, string hash)
    {
        var bitmap = Bitmap.Decode(TestFiles.Read("Bmp", name)).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        Assert.AreEqual(new Size32(127, 64), bitmap.Size);

        // The references have no color where nothing is visible.
        var pixels = bitmap.Pixels.ToArray();
        foreach (ref var pixel in MemoryMarshal.Cast<byte, uint>(pixels.AsSpan()))
        {
            pixel = pixel >> 24 == 0 ? 0 : pixel;
        }
        Assert.AreEqual(hash, TestFiles.Hash(pixels));
    }

    // Random pixels without a compression, and what they show
    internal static (BmpBuilder Builder, Bitmap Expected) Create(Random random, Size32 size, int bitCount, int headerLength, bool isIcon = false)
    {
        var palette = CreatePalette(random, bitCount > 8 ? 0 : headerLength is 12 or 16 ? 1 << bitCount : random.Next(1, (1 << bitCount) + 1));
        var pixels = CreatePixels(random, size, bitCount);
        var isTopDown = headerLength != 12 && !isIcon && random.Next(3) == 0;
        var expected = Bitmap.Create(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, 0, (result, _) =>
        {
            for (var i = 0; i < size.Width * size.Height; i++)
            {
                var (y, x) = Math.DivRem(i, size.Width);
                var row = pixels.AsSpan((isTopDown ? y : size.Height - 1 - y) * BmpBuilder.GetStride(size.Width, bitCount));
                var pixel = result.Slice(i * 4, 4);
                pixel[3] = 255;
                switch (bitCount)
                {
                    case 16:
                        var value = BinaryPrimitives.ReadUInt16LittleEndian(row[(x * 2)..]);
                        (pixel[0], pixel[1], pixel[2]) = (Get8(value >> 10 & 31), Get8(value >> 5 & 31), Get8(value & 31));
                        break;
                    case 24 or 32:
                        var color = row.Slice(x * bitCount / 8, 3);
                        (pixel[0], pixel[1], pixel[2]) = (color[2], color[1], color[0]);
                        break;
                    default:
                        var index = row[x * bitCount / 8] >> (8 - bitCount - x * bitCount % 8) & (1 << bitCount) - 1;
                        if (index * 3 < palette.Length)
                        {
                            palette.AsSpan(index * 3, 3).CopyTo(pixel);
                        }
                        else
                        {
                            pixel[..3].Clear();
                        }
                        break;
                }
            }
        });
        return (new(size, bitCount) { HeaderLength = headerLength, Palette = palette, Pixels = pixels, IsTopDown = isTopDown, GapLength = isIcon ? 0 : random.Next(2) * random.Next(20) }, expected);

        static byte Get8(int value) => (byte)Math.Round(value * 255 / 31.0, MidpointRounding.AwayFromZero);
    }

    // Runs, single pixels, jumps and ends in any order, and what they show
    private static (byte[] Runs, byte[] Pixels) CreateRuns(Random random, Size32 size, int bitCount, byte[] palette)
    {
        var runs = new List<byte>();
        var pixels = new byte[size.Width * size.Height * 4];
        var (x, y) = (0, 0);
        while (y < size.Height)
        {
            switch (random.Next(12))
            {
                case 0:
                    runs.AddRange([0, 0]);
                    (x, y) = (0, y + 1);
                    break;
                case 1:
                    var (right, down) = (random.Next(10), random.Next(3));
                    runs.AddRange([0, 2, (byte)right, (byte)down]);
                    (x, y) = (x + right, y + down);
                    break;
                case 2 when random.Next(4) == 0:
                    runs.AddRange([0, 1]);
                    return ([.. runs], pixels);
                case < 7:
                    var count = random.Next(1, 20);
                    var values = CreateValues(bitCount == 4 ? 1 : bitCount / 8);
                    runs.Add((byte)count);
                    runs.AddRange(values);
                    for (var i = 0; i < count; i++)
                    {
                        Draw(bitCount == 4 ? i % 2 == 0 ? values[0] >> 4 : values[0] & 15 : values[0], values);
                    }
                    break;
                default:
                    var length = random.Next(3, 20);
                    var singles = CreateValues(bitCount == 4 ? (length + 1) / 2 : length * bitCount / 8);
                    runs.AddRange([0, (byte)length]);
                    runs.AddRange(singles);
                    if (singles.Length % 2 != 0)
                    {
                        runs.Add(0);
                    }
                    for (var i = 0; i < length; i++)
                    {
                        Draw(bitCount == 4 ? singles[i / 2] >> (i % 2 == 0 ? 4 : 0) & 15 : singles[i * bitCount / 8], singles.AsSpan(bitCount == 24 ? i * 3 : 0));
                    }
                    break;
            }
        }
        return ([.. runs], pixels);

        byte[] CreateValues(int count)
        {
            var values = new byte[count];
            random.NextBytes(values);
            return values;
        }

        // What is outside of the image is lost
        void Draw(int index, ReadOnlySpan<byte> color)
        {
            if (x < size.Width)
            {
                var pixel = pixels.AsSpan(((size.Height - 1 - y) * size.Width + x) * 4, 4);
                if (bitCount == 24)
                {
                    (pixel[0], pixel[1], pixel[2]) = (color[2], color[1], color[0]);
                }
                else
                {
                    palette.AsSpan(index * 3, 3).CopyTo(pixel);
                }
                pixel[3] = 255;
            }
            x++;
        }
    }
}
