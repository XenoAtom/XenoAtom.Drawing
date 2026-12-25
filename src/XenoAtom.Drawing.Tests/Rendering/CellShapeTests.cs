using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Checks the coverage of the shapes with a formula. <c>BitmapRendererTests</c> for Vulkan compares it with the shader.</summary>
[TestClass]
public sealed class CellShapeTests
{
    private const int CellSize = TileBuilder.TileSize;

    // Without vectors, a cell takes about 20 times as long.
    private static int GetCount(int count) => Vector128.IsHardwareAccelerated ? count : count / 10;

    [TestMethod]
    public void Coverage_DoesNotDependOnTheBox()
    {
        // A box leaves out the sides and corners of the shape that do not reach it, and a smaller one leaves out more.
        var random = new RandomNumbers(1);
        float[] all = new float[CellSize * CellSize], part = new float[CellSize * CellSize];
        var edgeCount = 0;
        var shapeCount = GetCount(4000);
        for (var i = 0; i < shapeCount; i++)
        {
            var formula = CreateShape(random, i);
            var shape = new CellShape(formula.Shape);
            var pixels = CellShape.GetPixels(formula);
            for (var cell = 0; cell < 20; cell++)
            {
                var (left, top) = GetCell(random, pixels);
                shape.Compute(left, top, new TileBox(0, 0, CellSize - 1, CellSize - 1), all);
                for (var j = 0; j < 4; j++)
                {
                    int firstColumn = random.NextInt(CellSize), firstRow = random.NextInt(CellSize);
                    var box = new TileBox(firstColumn, firstRow, firstColumn + random.NextInt(CellSize - firstColumn), firstRow + random.NextInt(CellSize - firstRow));
                    shape.Compute(left, top, box, part);
                    for (var column = box.Left; column <= box.LastColumn; column++)
                    {
                        for (var row = box.Top & ~3; row <= (box.LastRow | 3); row++)
                        {
                            var (expected, actual) = (all[column * CellSize + row], part[column * CellSize + row]);
                            if (expected != actual)
                            {
                                Assert.Fail($"Shape {i}, cell {left}, {top}, pixel {column}, {row}: {actual} and not {expected}");
                            }
                            edgeCount += expected is > 0 and < 1 ? 1 : 0;
                        }
                    }
                }
            }
        }
        Assert.IsGreaterThan(shapeCount * 20, edgeCount);
    }

    [TestMethod]
    public void PartOfACell_IsTheOneOfItsPixels()
    {
        var random = new RandomNumbers(2);
        var coverage = new float[CellSize * CellSize];
        var counts = new int[3];
        var shapeCount = GetCount(20_000);
        for (var i = 0; i < shapeCount; i++)
        {
            var formula = CreateShape(random, i);
            var shape = new CellShape(formula.Shape);
            var pixels = CellShape.GetPixels(formula);
            for (var cell = 0; cell < 20; cell++)
            {
                var (left, top) = GetCell(random, pixels);
                var part = shape.GetPart(left, top);
                counts[(int)part]++;
                if (part == CellPart.Some)
                {
                    continue;
                }
                shape.Compute(left, top, new TileBox(0, 0, CellSize - 1, CellSize - 1), coverage);
                foreach (var share in coverage)
                {
                    // With rounding errors, which no target can show.
                    if (Math.Abs(share - (part == CellPart.All ? 1 : 0)) > 1e-4f)
                    {
                        Assert.Fail($"Shape {i}, cell {left}, {top}: {part}, but a pixel has {share}");
                    }
                }
            }
        }
        foreach (var count in counts)
        {
            Assert.IsGreaterThan(shapeCount / 5, count);
        }
    }

    // A cell that the shape can touch.
    private static (int Left, int Top) GetCell(RandomNumbers random, Rect32 pixels)
    {
        int columns = pixels.Width / CellSize + 2, rows = pixels.Height / CellSize + 2;
        return (((pixels.Left >> 4) + random.NextInt(columns)) * CellSize, ((pixels.Top >> 4) + random.NextInt(rows)) * CellSize);
    }

    private static ShapeFormula CreateShape(RandomNumbers random, int index)
    {
        while (true)
        {
            var size = (index % 5) switch { 0 => 0.3, 1 => 3, 2 => 30, 3 => 100, _ => 1000 };
            var rect = new RectF64(random.Next(-size, 0), random.Next(-size, 0), random.Next(0.1, 1) * size, random.Next(0.1, 1) * size);
            var radius = Math.Min(rect.Width, rect.Height) / 2;
            var shape = random.NextInt(5) switch
            {
                0 => new RoundedRectF64(rect, 0),
                1 => new RoundedRectF64(rect, new SizeF64(rect.Width / 2, rect.Height / 2)),
                2 => new RoundedRectF64(rect, radius * random.Next(0, 1)),
                3 => new RoundedRectF64(rect, 0, radius, radius * random.Next(0, 2), 0),
                _ => new RoundedRectF64(rect, NextRadii(), NextRadii(), NextRadii(), NextRadii()),
            };
            var matrix = random.NextInt(3) switch
            {
                0 => Matrix3x2F64.Identity,
                1 => Matrix3x2F64.CreateRotation(random.Next(0, Math.Tau)),
                _ => new Matrix3x2F64(random.Next(-2, 2), random.Next(-2, 2), random.Next(-2, 2), random.Next(-2, 2), 0, 0),
            } * Matrix3x2F64.CreateTranslation(random.Next(0, 300), random.Next(0, 300));
            ShapeFormula formula;
            if (random.NextInt(3) == 0 ? ShapeFormula.TryCreate(shape, new Stroke(random.Next(0.2, 0.2 * size)), matrix, out formula) : ShapeFormula.TryCreate(shape, matrix, out formula))
            {
                return formula;
            }

            // Also larger than half of a side. If two of them do not fit beside each other, all four get smaller.
            SizeF64 NextRadii() => random.NextInt(4) == 0 ? default : new(rect.Width * random.Next(0, 1), rect.Height * random.Next(0, 1));
        }
    }
}
