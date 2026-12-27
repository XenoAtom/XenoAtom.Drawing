using System.Buffers.Binary;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests.Colors;

namespace XenoAtom.Drawing.Tests;

/// <summary>Tests the small levels of parts of large images.</summary>
[TestClass]
public sealed class ImageReducerTests
{
    private readonly ImageReducer _reducer = new();

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque)]
    [DataRow(BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque)]
    [DataRow(BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque)]
    [DataRow(BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque)]
    [DataRow(BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque)]
    [DataRow(BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque)]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight)]
    [DataRow(BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedLinear)]
    [DataRow(BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Straight)]
    [DataRow(BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear)]
    public void EachPixel_IsTheMeanOfItsSquare(BitmapFormat format, BitmapAlpha alpha)
    {
        Size32[] sizes = [new(1, 1), new(1, 70), new(131, 3), new(97, 61), new(200, 133), new(256, 128)];
        foreach (var size in sizes)
        {
            var image = CreateImage(size.Width, size, format, alpha);

            // The sum of the light of all pixels above and to the left of each one, multiplied by the alpha.
            var sums = new Vector4D[size.Width + 1, size.Height + 1];
            for (var y = 0; y < size.Height; y++)
            {
                for (var x = 0; x < size.Width; x++)
                {
                    var color = ColorReference.Read(image, x, y);
                    var opacity = alpha == BitmapAlpha.Opaque ? 1 : color[3];
                    sums[x + 1, y + 1] = new Vector4D(color[0] * opacity, color[1] * opacity, color[2] * opacity, opacity) + sums[x, y + 1] + sums[x + 1, y] - sums[x, y];
                }
            }

            // Below and above the limit for whole numbers
            foreach (var maxLevel in (int[])[ImageReducer.MaxLevelOfWholeNumbers, ImageReducer.MaxLevelOfWholeNumbers + 1])
            {
                var levels = Reduce(_reducer, image, new(0, 0, size.Width, size.Height), 1, maxLevel, maxLevel);
                for (var level = 1; level <= maxLevel; level++)
                {
                    var bitmap = levels[level - 1];
                    for (var y = 0; y < bitmap.Height; y++)
                    {
                        for (var x = 0; x < bitmap.Width; x++)
                        {
                            var (left, top, right, bottom) = (x << level, y << level, Math.Min((x + 1) << level, size.Width), Math.Min((y + 1) << level, size.Height));
                            var sum = sums[right, bottom] - sums[left, bottom] - sums[right, top] + sums[left, top];
                            var opacity = Math.Max(sum.W, 1e-300);
                            double[] mean = [sum.X / opacity, sum.Y / opacity, sum.Z / opacity, sum.W / ((right - left) * (bottom - top))];
                            ColorReference.AssertNearest(mean, bitmap, x, y, $"{size}, level {level} of {maxLevel}", tolerance: 0.02);
                        }
                    }
                }
            }
        }
    }

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 4)]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 9)]
    [DataRow(BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 7)]
    [DataRow(BitmapFormat.Bgra8Srgb, BitmapAlpha.Straight, 5)]
    [DataRow(BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, 5)]
    public void EachPart_HasTheSameBits(BitmapFormat format, BitmapAlpha alpha, int maxLevel)
    {
        // More pixels in both directions than a thread takes at once
        var (size, random) = (new Size32(9001, 203), new RandomNumbers(maxLevel));
        var image = CreateImage(1, size, format, alpha);
        var all = Reduce(_reducer, image, new(0, 0, size.Width, size.Height), 1, maxLevel, maxLevel);
        var withHelpers = new ImageReducer(costPerHelper: 1) { MaxHelpers = 3 };
        for (var i = 0; i < 40; i++)
        {
            var level = 1 + random.NextInt(maxLevel);
            var count = 1 + random.NextInt(Math.Min(3, maxLevel - level + 1));
            var side = 1 << (level + count - 1);
            var (left, right) = GetEdges(size.Width);
            var (top, bottom) = GetEdges(size.Height);
            Rect32 area = i == 0 ? new(0, 0, size.Width, size.Height) : new(left, top, right, bottom);
            var levels = Reduce(i % 4 == 3 ? _reducer : withHelpers, image, area, level, count, maxLevel);
            for (var j = 0; j < count; j++)
            {
                var pixels = ImageReducer.GetPixels(area, level + j);
                Assert.AreEqual(new Size32(pixels.Width, pixels.Height), levels[j].Size);
                for (var y = 0; y < pixels.Height; y++)
                {
                    var bytesPerPixel = levels[j].Format.BytesPerPixel;
                    var expected = all[level + j - 1].GetRow(pixels.Top + y).Slice(pixels.Left * bytesPerPixel, pixels.Width * bytesPerPixel);
                    Assert.IsTrue(expected.SequenceEqual(levels[j].GetRow(y)), $"Part {area}, level {level + j}, row {y}");
                }
            }

            (int Start, int End) GetEdges(int length)
            {
                var sides = (length - 1) / side + 1;
                var start = random.NextInt(sides);
                return (start * side, Math.Min((start + 1 + random.NextInt(sides - start)) * side, length));
            }
        }
    }

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb)]
    [DataRow(BitmapFormat.Bgra8Srgb)]
    [DataRow(BitmapFormat.Gray8Srgb)]
    [DataRow(BitmapFormat.Rgb10Srgb)]
    public void White_StaysWhite(BitmapFormat format)
    {
        // The largest sums. The fourth byte of an opaque image can be anything.
        var image = Bitmap.Create(new(700, 300), format, BitmapAlpha.Opaque, format, static (pixels, format) =>
        {
            pixels.Fill(255);
            for (var i = 3; i < pixels.Length && format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb; i += 4)
            {
                pixels[i] = 0;
            }
        });
        foreach (var maxLevel in (int[])[ImageReducer.MaxLevelOfWholeNumbers, 11])
        {
            foreach (var level in Reduce(_reducer, image, new(0, 0, 700, 300), 1, maxLevel, maxLevel))
            {
                for (var y = 0; y < level.Height; y++)
                {
                    for (var x = 0; x < level.Width; x++)
                    {
                        ColorReference.AssertNearest([1, 1, 1, 1], level, x, y, $"{level.Size}", tolerance: -0.499);
                    }
                }
            }
        }
    }

    [TestMethod]
    [DataRow(BitmapAlpha.Opaque)]
    [DataRow(BitmapAlpha.Straight)]
    public void SecondTime_AllocatesNothing(BitmapAlpha alpha)
    {
        var image = CreateImage(1, new(5000, 300), BitmapFormat.Rgba8Srgb, alpha);
        var reducer = new ImageReducer(costPerHelper: 1) { MaxHelpers = 3 };
        Rect32 area = new(0, 0, 5000, 300);
        var result = new byte[ImageReducer.GetLength(image.Format, area, 2, 3)];
        var allocated = AllocatedBytes.Count(Reduce, Reduce);
        Assert.AreEqual(0, allocated);

        void Reduce() => reducer.Reduce(image.Pixels, image.Size, image.Format, image.Alpha, area, 2, 3, 4, result);
    }

    [TestMethod]
    [DataRow(3)]
    [DataRow(8)]
    public void AGrayCopy_HasTheSamePixelsInOneByte(int maxLevel)
    {
        var image = CreateImage(5, new(8193, 129), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
        var area = new Rect32(Point32.Zero, image.Size);
        var rgba = new byte[ImageReducer.GetLength(image.Format, area, 1, 2)];
        _reducer.Reduce(image.Pixels, image.Size, image.Format, image.Alpha, area, 1, 2, maxLevel, rgba);
        var gray = new byte[rgba.Length / 4];
        var first = (int)ImageReducer.GetLength(image.Format, area, 1, 1) / 4;
        _reducer.Reduce(image.Pixels, image.Size, image.Format, image.Alpha, area, 1, 2, maxLevel, gray.AsSpan(0, first), next: gray.AsSpan(first), keepGray: true);
        for (var i = 0; i < gray.Length; i++)
        {
            Assert.AreEqual(rgba[4 * i], gray[i]);
        }
    }

    [TestMethod]
    public void OneTile_PreparesEvenLateHelpers()
    {
        var reducer = new ImageReducer(costPerHelper: 1) { MaxHelpers = 3 };
        var image = CreateImage(1, new(512, 256), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var result = new byte[image.Pixels.Length];

        // Start three helpers with narrow rows. Any of them can still take the single wide tile.
        Reduce(new(0, 0, 8, 256), 1);
        var allocated = AllocatedBytes.Count(() => Reduce(new(0, 0, 512, 64), 3), () => Reduce(new(0, 0, 512, 256), 3));

        // All workers must already have room for the wide rows and the extra levels.
        Assert.AreEqual(0, allocated);

        void Reduce(Rect32 area, int count) => reducer.Reduce(image.Pixels, image.Size, image.Format, image.Alpha, area, 1, count, 3, result);
    }

    [TestMethod]
    public void TooFewBytes_AreRefused()
    {
        var image = CreateImage(1, new(40, 30), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        Rect32 area = new(0, 0, 40, 30);
        var length = (int)ImageReducer.GetLength(image.Format, area, 1, 2);
        Assert.AreEqual((20 * 15 + 10 * 8) * 4, length);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _reducer.Reduce(image.Pixels, image.Size, image.Format, image.Alpha, area, 1, 2, 2, new byte[length - 1]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _reducer.Reduce(image.Pixels[..^1], image.Size, image.Format, image.Alpha, area, 1, 2, 2, new byte[length]));
        var first = new byte[20 * 15 * 4];
        var second = new byte[10 * 8 * 4];
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _reducer.Reduce(image.Pixels, image.Size, image.Format, image.Alpha, area, 1, 2, 2, first, next: second.AsSpan(1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _reducer.Reduce(image.Pixels, image.Size, image.Format, image.Alpha, area, 1, 2, 2, first.AsSpan(1), next: second));
    }

    private static Bitmap[] Reduce(ImageReducer reducer, Bitmap image, Rect32 area, int level, int count, int maxLevel)
    {
        // The bytes behind the result stay as they are.
        var length = (int)ImageReducer.GetLength(image.Format, area, level, count);
        var bytes = new byte[length + 64];
        bytes.AsSpan(length).Fill(0xA5);
        reducer.Reduce(image.Pixels, image.Size, image.Format, image.Alpha, area, level, count, maxLevel, bytes);
        Assert.IsFalse(bytes.AsSpan(length).ContainsAnyExcept((byte)0xA5));

        var format = ImageReducer.GetFormat(image.Format);
        var result = new Bitmap[count];
        for (var i = 0; i < count; i++)
        {
            var pixels = ImageReducer.GetPixels(area, level + i);
            var start = (int)ImageReducer.GetLength(image.Format, area, level, i);
            result[i] = Bitmap.Create(new(pixels.Width, pixels.Height), format, image.Alpha == BitmapAlpha.Opaque ? BitmapAlpha.Opaque : BitmapAlpha.PremultipliedLinear, (bytes, start),
                static (pixels, state) => state.bytes.AsSpan(state.start, pixels.Length).CopyTo(pixels));
        }
        return result;
    }

    private static Bitmap CreateImage(int seed, Size32 size, BitmapFormat format, BitmapAlpha alpha)
    {
        if (alpha == BitmapAlpha.PremultipliedLinear)
        {
            return CreateImage(seed, size, format, BitmapAlpha.Straight).ConvertTo(format, alpha);
        }
        if (format != BitmapFormat.RgbaF16Linear)
        {
            return TestImages.CreateRandom(new(seed), size, format, alpha);
        }
        return Bitmap.Create(size, format, alpha, new Random(seed), static (pixels, random) =>
        {
            for (var i = 0; i < pixels.Length; i += 2)
            {
                BinaryPrimitives.WriteHalfLittleEndian(pixels[i..], (Half)random.NextDouble());
            }
        });
    }
}
