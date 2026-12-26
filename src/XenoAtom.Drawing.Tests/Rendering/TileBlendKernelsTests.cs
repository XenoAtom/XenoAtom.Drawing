using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Checks how the CPU renderer reads the pixels of a finished cell, and how it combines the coverages of a shape and its clips.</summary>
[TestClass]
public sealed class TileBlendKernelsTests
{
    private const int Size = TileBuilder.TileSize;

    [TestMethod]
    public void Blocks_HaveTheColorsOfTheRows()
    {
        var random = new RandomNumbers(1);
        var cell = new float[TileBlendKernels.CellLength];
        Vector4[] rows = new Vector4[Size * 4], blocks = new Vector4[Size * Size];
        var flatCount = 0;
        for (var i = 0; i < 200; i++)
        {
            // Some blocks have one color. In others, a single number of one pixel is different.
            TileBlendKernels.Fill(cell, new(0.25f, 0.5f, 0.75f, 1));
            for (var j = random.NextInt(12); j > 0; j--)
            {
                cell[random.NextInt(cell.Length)] = random.NextInt(10) == 0 ? float.NaN : (float)random.Next(0, 1);
            }

            var count = TileBlendKernels.ReadBlocks(cell, blocks, out var flatBlocks);
            var next = 0;
            for (var block = 0; block < 16; block++)
            {
                var isFlat = (flatBlocks >> block & 1) != 0;
                TileBlendKernels.ReadRows(cell, block / 4 * 4, rows);
                var hasOneColor = true;
                for (var pixel = 0; pixel < 16; pixel++)
                {
                    var (expected, first) = (rows[pixel / 4 * Size + block % 4 * 4 + pixel % 4], rows[block % 4 * 4]);
                    var actual = blocks[next + (isFlat ? 0 : pixel)];
                    Assert.AreEqual(expected.AsVector3(), actual.AsVector3(), $"Cell {i}, block {block}, pixel {pixel}");
                    hasOneColor &= expected.AsVector3() == first.AsVector3();
                }
                Assert.AreEqual(hasOneColor, isFlat, $"Cell {i}, block {block}");
                next += isFlat ? 1 : 16;
                flatCount += isFlat ? 1 : 0;
            }
            Assert.AreEqual(next, count);
        }
        Assert.IsGreaterThan(500, flatCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ColorsOfPixels_AreDrawnOverTheCell(bool isOpaque)
    {
        var random = new RandomNumbers(3);
        float[] coverage = new float[Size * Size], colors = new float[TileBlendKernels.CellLength], before = new float[TileBlendKernels.CellLength];
        for (var i = 0; i < 100; i++)
        {
            foreach (ref var share in coverage.AsSpan())
            {
                share = random.NextInt(3) switch { 0 => 0, 1 => 1, _ => (float)random.Next(0, 1) };
            }
            for (var j = 0; j < before.Length; j++)
            {
                (before[j], colors[j]) = (isOpaque && j / Size % 4 == 3 ? 1 : (float)random.Next(0, 1), (float)random.Next(0, 1));
            }
            int left = random.NextInt(Size), top = random.NextInt(Size);
            var box = new TileBox(left, top, left + random.NextInt(Size - left), top + random.NextInt(Size - top));
            float[] whole = [.. before], part = [.. before];
            TileBlendKernels.Blend(whole, colors, isOpaque);
            TileBlendKernels.Blend(part, coverage, colors, box, isOpaque);
            for (var j = 0; j < before.Length; j++)
            {
                int column = j / Size / 4, channel = j / Size % 4, row = j % Size;
                var alpha = colors[(column * 4 + 3) * Size + row];
                Assert.AreEqual(channel == 3 && isOpaque ? 1 : colors[j] + before[j] * (1 - alpha), whole[j], 1e-6f, $"Column {column}, row {row}, channel {channel}");
                if (column < box.Left || column > box.LastColumn || row < (box.Top & ~3) || row > (box.LastRow | 3))
                {
                    Assert.AreEqual(before[j], part[j], $"Column {column}, row {row}, channel {channel}");
                }
                else
                {
                    var share = coverage[column * Size + row];
                    Assert.AreEqual(channel == 3 && isOpaque ? 1 : colors[j] * share + before[j] * (1 - alpha * share), part[j], 1e-6f, $"Column {column}, row {row}, channel {channel}");
                }
            }
        }
    }

    [TestMethod]
    public void Product_FindsThePixelsThatBothCoverPartly()
    {
        var random = new RandomNumbers(2);
        float[] coverage = new float[Size * Size], visible = new float[Size * Size];
        var count = 0;
        for (var i = 0; i < 200; i++)
        {
            for (var pixel = 0; pixel < coverage.Length; pixel++)
            {
                (coverage[pixel], visible[pixel]) = (Next(), Next());
            }
            int left = random.NextInt(Size), top = random.NextInt(Size);
            var box = new TileBox(left, top, left + random.NextInt(Size - left), top + random.NextInt(Size - top));
            float[] marked = [.. coverage], product = [.. coverage], rest = [.. visible];
            var bothParts = new ushort[Size];
            TileBlendKernels.Multiply(marked, visible, box, bothParts);
            TileBlendKernels.Multiply(product, visible, box);
            TileBlendKernels.Invert(rest);
            for (var pixel = 0; pixel < coverage.Length; pixel++)
            {
                var (column, row) = (pixel / Size, pixel % Size);
                Assert.AreEqual(1 - visible[pixel], rest[pixel]);
                if (column >= box.Left && column <= box.LastColumn && row >= box.Top && row <= box.LastRow)
                {
                    Assert.AreEqual(coverage[pixel] * visible[pixel], marked[pixel], $"Pixel {column}, {row}");
                    Assert.AreEqual(PixelCoverage.IsPart(coverage[pixel]) && PixelCoverage.IsPart(visible[pixel]), (bothParts[column] >> row & 1) != 0, $"Pixel {column}, {row}");
                    count++;
                }
                else if (column < box.Left || column > box.LastColumn || row < (box.Top & ~3) || row > (box.LastRow | 3))
                {
                    Assert.AreEqual(coverage[pixel], marked[pixel], $"Pixel {column}, {row}");
                }
                Assert.AreEqual(marked[pixel], product[pixel], $"Pixel {column}, {row}");
            }
        }
        Assert.IsGreaterThan(2000, count);

        float Next() => random.NextInt(3) switch { 0 => 0, 1 => 1, _ => (float)random.Next(0, 1) };
    }
}
