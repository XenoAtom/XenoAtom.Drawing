using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Compares what text does in a cell of the CPU renderer with the same formulas for one pixel, with 64 bits.</summary>
[TestClass]
public sealed class TextKernelsTests
{
    private const int Size = TileBuilder.TileSize;
    private const int PixelCount = Size * Size;

    [TestMethod]
    public void Weight_KeepsWhatIsWholeOrEmpty()
    {
        for (var light = 0f; light <= 1; light += 1 / 64f)
        {
            Assert.AreEqual(0, TextKernels.GetWeighted(0, light, 1));
            Assert.AreEqual(1, TextKernels.GetWeighted(1, light, 1), 1e-6f);
            Assert.AreEqual(0.3f, TextKernels.GetWeighted(0.3f, light, 0), 1e-7f);
        }

        // Dark text gets bolder, bright text thinner, and a gray in the middle stays as it is.
        Assert.IsGreaterThan(0.6f, TextKernels.GetWeighted(0.5f, 0, 1));
        Assert.IsLessThan(0.3f, TextKernels.GetWeighted(0.5f, 1, 1));
        Assert.AreEqual(0.5f, TextKernels.GetWeighted(0.5f, 0.2140f, 1), 0.01f);
    }

    [TestMethod]
    public void Light_IsTheOneOfTheColorWithoutItsAlpha()
    {
        Assert.AreEqual(1, TextKernels.GetLight(Vector4.One), 1e-6f);
        Assert.AreEqual(0.7152f, TextKernels.GetLight(new Vector4(0, 0.25f, 0, 0.25f)), 1e-6f);
        Assert.AreEqual(0, TextKernels.GetLight(default), "A transparent color");
        Assert.AreEqual(1, TextKernels.GetLight(new Vector4(3, 3, 3, 1)), "More light than white");
    }

    [TestMethod]
    [DataRow(1f)]
    [DataRow(0.4f)]
    public void Weight_ReachesAllPixelsOfTheBox(float strength)
    {
        var random = new RandomNumbers(4);
        float[] coverage = CreateNumbers(random, PixelCount), colors = CreateColors(random);
        for (var i = 0; i < 100; i++)
        {
            var box = CreateBox(random);
            float[] one = [.. coverage], many = [.. coverage];
            TextKernels.ApplyWeight(one, 0.3f, strength, box);
            TextKernels.ApplyWeight(many, colors, strength, box);
            for (var pixel = 0; pixel < PixelCount; pixel++)
            {
                var (column, row) = (pixel / Size, pixel % Size);
                if (IsNear(box, column, row))
                {
                    Assert.AreEqual(GetWeighted(coverage[pixel], 0.3f, strength), one[pixel], 1e-6);
                    Assert.AreEqual(TextKernels.GetWeighted(coverage[pixel], 0.3f, strength), one[pixel]);
                    var light = GetLight(colors, column, row);
                    Assert.AreEqual(light, TextKernels.GetLight(colors, pixel), 1e-6);
                    Assert.AreEqual(GetWeighted(coverage[pixel], light, strength), many[pixel], 2e-6);
                }
                else
                {
                    Assert.AreEqual(coverage[pixel], one[pixel]);
                    Assert.AreEqual(coverage[pixel], many[pixel]);
                }
            }
        }
    }

    [TestMethod]
    [DataRow(1f, true)]
    [DataRow(1f, false)]
    [DataRow(0f, true)]
    [DataRow(0.4f, false)]
    public void EachColor_IsMixedWithItsOwnShare(float strength, bool isOpaque)
    {
        var random = new RandomNumbers(5);
        for (var i = 0; i < 50; i++)
        {
            float[] shares = CreateNumbers(random, 3 * PixelCount), colors = CreateColors(random), before = CreateColors(random, isOpaque);
            var box = CreateBox(random);
            float[] cell = [.. before];
            TextKernels.BlendSubpixels(cell, shares, colors, strength, box, isOpaque);
            for (var pixel = 0; pixel < PixelCount; pixel++)
            {
                var (column, row) = (pixel / Size, pixel % Size);
                double alpha = colors[GetIndex(column, row, 3)], largest = 0;
                for (var part = 0; part < 4; part++)
                {
                    var index = GetIndex(column, row, part);
                    if (!IsNear(box, column, row) || (part == 3 && isOpaque))
                    {
                        Assert.AreEqual(before[index], cell[index]);
                        continue;
                    }

                    // The alpha takes the largest of the three.
                    var share = part == 3 ? largest : GetWeighted(shares[part * PixelCount + pixel], colors[index] / alpha, strength);
                    largest = Math.Max(largest, share);
                    Assert.AreEqual(colors[index] * share + before[index] * (1 - alpha * share), cell[index], 3e-6, $"Pixel {column}, {row}, part {part}");
                }
            }
        }
    }

    private static int GetIndex(int column, int row, int part) => (column * 4 + part) * Size + row;

    // Vectors of four rows also change some pixels above and below the box.
    private static bool IsNear(TileBox box, int column, int row) => column >= box.Left && column <= box.LastColumn && row >= (box.Top & ~3) && row <= (box.LastRow | 3);

    private static double GetLight(float[] colors, int column, int row)
        => (0.2126 * colors[GetIndex(column, row, 0)] + 0.7152 * colors[GetIndex(column, row, 1)] + 0.0722 * colors[GetIndex(column, row, 2)]) / colors[GetIndex(column, row, 3)];

    // The formula of TextWeight.glsl.
    private static double GetWeighted(double coverage, double light, double strength)
    {
        double text = 1.15 * Math.Sqrt(light) - 0.15 * light, ground = 1 - text, pixel = ground + (text - ground) * coverage;
        return coverage * (1 + ((GetSlope(pixel, ground) / GetSlope(text, ground)) - 1) * strength);

        static double GetSlope(double a, double b) => 0.012522878 + 0.682171111 * (a + b) + 0.305306011 * ((a + b) * (a + b) - a * b);
    }

    private static TileBox CreateBox(RandomNumbers random)
    {
        int left = random.NextInt(Size), top = random.NextInt(Size);
        return new(left, top, left + random.NextInt(Size - left), top + random.NextInt(Size - top));
    }

    private static float[] CreateNumbers(RandomNumbers random, int count)
        => [.. Enumerable.Range(0, count).Select(_ => random.NextInt(3) switch { 0 => 0, 1 => 1, _ => (float)random.Next(0, 1) })];

    // Multiplied by their alpha, with the layout of a cell.
    private static float[] CreateColors(RandomNumbers random, bool isOpaque = false)
    {
        var colors = new float[TileBlendKernels.CellLength];
        for (var pixel = 0; pixel < PixelCount; pixel++)
        {
            var alpha = isOpaque ? 1 : (float)random.Next(0.1, 1);
            for (var part = 0; part < 4; part++)
            {
                colors[GetIndex(pixel / Size, pixel % Size, part)] = part == 3 ? alpha : alpha * (float)random.Next(0, 1);
            }
        }
        return colors;
    }
}
