using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

[TestClass]
public sealed class ImageLevelsTests
{
    [TestMethod]
    public void WholeImage_HasAllLevels()
    {
        var size = new Size32(100, 37);
        RectF64 all = new Rect32(Point32.Zero, size);
        foreach (var (scale, level, share) in new[] { (0.1, 0, 0f), (1, 0, 0f), (Math.Sqrt(2), 0, 0.5f), (2, 1, 0f), (6, 2, 0.5849625f), (64, 6, 0f), (1e9, 6, 0f), (double.NaN, 0, 0f), (double.PositiveInfinity, 6, 0f) })
        {
            var levels = new ImageLevels(size, 7, all, scale);
            Assert.AreEqual(level, levels.Level, $"{scale}");
            Assert.AreEqual(share, levels.NextShare, 1e-6f, $"{scale}");
            Assert.AreEqual(new(0, 0, Math.Max(1, 100 >> level), Math.Max(1, 37 >> level)), levels.Pixels, $"{scale}");
        }
    }

    [TestMethod]
    public void Part_NeverReadsItsNeighbors()
    {
        var random = new RandomNumbers(1);
        for (var i = 0; i < 3000; i++)
        {
            var size = new Size32(1 + random.NextInt(70), 1 + random.NextInt(70));
            var (x, y) = (random.NextInt(size.Width), random.NextInt(size.Height));
            var part = Rect32.FromSize(x, y, 1 + random.NextInt(size.Width - x), 1 + random.NextInt(size.Height - y));
            var levels = new ImageLevels(size, 7, part, random.Next(0.5, 80));

            Assert.IsTrue(part.Contains(GetCovered(levels.Pixels, levels.Level)), $"{part} of {size}, level {levels.Level}: {levels.Pixels}");
            if (levels.NextShare > 0)
            {
                Assert.IsTrue(part.Contains(GetCovered(levels.NextPixels, levels.Level + 1)), $"{part} of {size}, level {levels.Level + 1}: {levels.NextPixels}");
            }

            // All pixels of the image that the ones of a level are made of, step by step as the shader does it.
            Rect32 GetCovered(Rect32 pixels, int level)
            {
                Assert.IsFalse(pixels.IsEmpty);
                for (; level > 0; level--)
                {
                    var (width, height) = (Math.Max(1, size.Width >> (level - 1)), Math.Max(1, size.Height >> (level - 1)));
                    var (right, bottom) = (GetLast(pixels.Right - 1, width), GetLast(pixels.Bottom - 1, height));
                    pixels = new(width == 1 ? 0 : pixels.Left * 2, height == 1 ? 0 : pixels.Top * 2, right + 1, bottom + 1);
                }
                return pixels;
            }

            static int GetLast(int index, int size) => size == 1 ? 0 : (size & 1) == 0 ? 2 * index + 1 : 2 * index + 2;
        }
    }

    [TestMethod]
    public void AnySource_HasAPixelOfTheImage()
    {
        var random = new RandomNumbers(2);
        var size = new Size32(20, 10);
        for (var i = 0; i < 20000; i++)
        {
            var source = new RectF64(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
            var levels = new ImageLevels(size, 5, source, random.NextAny());
            Assert.IsInRange(0, 4, levels.Level);
            Assert.IsInRange(0f, 1f, levels.NextShare);
            Assert.IsFalse(levels.Pixels.IsEmpty, source.ToString());
            Assert.IsTrue(new Rect32(0, 0, 20 >> levels.Level, Math.Max(1, 10 >> levels.Level)).Contains(levels.Pixels), $"{source}: {levels.Pixels}");
        }
    }
}
