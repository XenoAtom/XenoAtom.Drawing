using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Checks how the CPU renderer reads the pixels of a finished cell.</summary>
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
}
