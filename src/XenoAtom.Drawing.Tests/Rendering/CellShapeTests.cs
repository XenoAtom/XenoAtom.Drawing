using System.Numerics;
using System.Runtime.CompilerServices;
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
            var pixels = formula.Bounds.RoundOut();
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
                            var isBeside = row < box.Top || row > box.LastRow; // Vectors draw these rows too, and a turned shape must have nothing there
                            var (expected, actual) = (isBeside && formula.IsTurned ? 0 : all[column * CellSize + row], part[column * CellSize + row]);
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
    public void Coverage_DoesNotDependOnTheStack()
    {
        // Compute does not clear its memory on the stack. What another method has left there must not matter.
        var random = new RandomNumbers(5);
        float[] expected = new float[CellSize * CellSize], actual = new float[CellSize * CellSize];
        var shapeCount = GetCount(4000);
        for (var i = 0; i < shapeCount; i++)
        {
            var formula = CreateShape(random, i);
            var shape = new CellShape(formula.Shape);
            var (left, top) = GetCell(random, formula.Bounds.RoundOut());
            FillStack(0);
            shape.Compute(left, top, TileBox.All, expected);
            FillStack(0xCC);
            shape.Compute(left, top, TileBox.All, actual);
            Assert.IsTrue(expected.AsSpan().SequenceEqual(actual), $"Shape {i}, cell {left}, {top}");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void FillStack(byte value)
        {
            Span<byte> memory = stackalloc byte[16384];
            memory.Fill(value);
        }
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
            var pixels = formula.Bounds.RoundOut();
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

    [TestMethod]
    public void OneShareInRowsAndColumns_IsTrue()
    {
        var random = new RandomNumbers(4);
        float[] coverage = new float[CellSize * CellSize], other = new float[CellSize * CellSize];
        int shapeCount = GetCount(20_000), rowCount = 0, columnCount = 0, pairCount = 0;
        for (var i = 0; i < shapeCount; i++)
        {
            var formula = CreateShape(random, i);
            var shape = new CellShape(formula.Shape);
            var pixels = formula.Bounds.RoundOut();
            for (var cell = 0; cell < 20; cell++)
            {
                var (left, top) = GetCell(random, pixels);
                var (hasRows, hasColumns) = (shape.HasOneShareInRows(left), shape.HasOneShareInColumns(top));
                if (shape.GetPart(left, top) != CellPart.Some || (!hasRows && !hasColumns))
                {
                    continue;
                }
                shape.Compute(left, top, TileBox.All, coverage);
                for (var j = 0; j < coverage.Length; j++)
                {
                    int column = j / CellSize, row = j % CellSize;
                    Assert.IsTrue(!hasRows || coverage[j] == coverage[row], $"Shape {i}, cell {left}, {top}, pixel {column}, {row}: the row has two shares");
                    Assert.IsTrue(!hasColumns || coverage[j] == coverage[column * CellSize], $"Shape {i}, cell {left}, {top}, pixel {column}, {row}: the column has two shares");
                }
                rowCount += hasRows ? 1 : 0;
                columnCount += hasColumns ? 1 : 0;

                // Another cell beside it has the same rows then.
                var otherLeft = GetCell(random, pixels).Left;
                if (hasRows && otherLeft != left && shape.HasOneShareInRows(otherLeft) && shape.GetPart(otherLeft, top) == CellPart.Some)
                {
                    shape.Compute(otherLeft, top, TileBox.All, other);
                    Assert.IsTrue(coverage.AsSpan().SequenceEqual(other), $"Shape {i}, cells {left} and {otherLeft}, {top}: the rows differ");
                    pairCount++;
                }
            }
        }
        Assert.IsGreaterThan(shapeCount / 40, rowCount);
        Assert.IsGreaterThan(shapeCount / 40, columnCount);
        Assert.IsGreaterThan(shapeCount / 100, pairCount);
    }

    [TestMethod]
    public void SinglePixels_AreTheOnesOfTheCell()
    {
        // The code for one pixel follows the shader line by line, and knows its samples too.
        var random = new RandomNumbers(3);
        var coverage = new float[CellSize * CellSize];
        int shapeCount = GetCount(2000), partCount = 0;
        for (var i = 0; i < shapeCount; i++)
        {
            var formula = CreateShape(random, i);
            var shape = new CellShape(formula.Shape);
            var (left, top) = GetCell(random, formula.Bounds.RoundOut());
            shape.Compute(left, top, TileBox.All, coverage);
            for (var j = 0; j < 50; j++)
            {
                int column = random.NextInt(CellSize), row = random.NextInt(CellSize);
                var pixel = new PixelBox(column, row, 1, 1);
                var expected = coverage[column * CellSize + row];
                Assert.AreEqual(expected, shape.GetCoverage(left, top, pixel), 0.001f, $"Shape {i}, cell {left}, {top}, pixel {column}, {row}");

                // The samples are compared with the shape itself, and not with its coverage, which is only near enough where a corner is smaller than a pixel.
                var mask = shape.GetMask(left, top, pixel);
                for (var sample = 0; sample < TileCoverage.SampleCount; sample++)
                {
                    if (IsInside(formula.Shape, new(left + column + 0.5, top + row + 0.5), new(left + column + PixelBox.SampleColumns[sample], top + row + (sample + 0.5) / 16)) is { } isInside)
                    {
                        Assert.AreEqual(isInside, (mask >> sample & 1) != 0, $"Shape {i}, cell {left}, {top}, pixel {column}, {row}, sample {sample}");
                    }
                }
                partCount += mask is > 0 and < PixelCoverage.AllSamples ? 1 : 0;
            }
        }
        Assert.IsGreaterThan(shapeCount / 2, partCount);
    }

    // A cell that the shape can touch.
    private static (int Left, int Top) GetCell(RandomNumbers random, Rect32 pixels)
    {
        int columns = pixels.Width / CellSize + 2, rows = pixels.Height / CellSize + 2;
        return (((pixels.Left >> 4) + random.NextInt(columns)) * CellSize, ((pixels.Top >> 4) + random.NextInt(rows)) * CellSize);
    }

    // Whether a point of a pixel is in a shape, or null if it is too near to an edge to say. The middle of the pixel decides which corner counts.
    private static bool? IsInside(GpuShape shape, PointF64 middle, PointF64 point)
    {
        var (x, y, errorX, errorY) = ToShape(shape, point);
        var (middleX, middleY, _, _) = ToShape(shape, middle);
        bool isRight = middleX >= shape.Split.X, isBottom = middleY >= shape.Split.Y;
        if (x >= shape.Split.X != isRight || y >= shape.Split.Y != isBottom)
        {
            return null;
        }
        var corner = (isRight, isBottom) switch { (false, false) => 0, (true, false) => 1, (true, true) => 2, _ => 3 };
        double radiusX = shape.RadiusX[corner], radiusY = shape.RadiusY[corner];
        (x, y) = (isRight ? x : -x, isBottom ? y : -y);
        double innerX = shape.HalfSize.X - (double)shape.Inset.X, innerY = shape.HalfSize.Y - (double)shape.Inset.Y;
        var hasInner = shape.HalfSize.X - shape.Inset.X > 0 && shape.HalfSize.Y - shape.Inset.Y > 0;
        var (isCertain, isPossible) = (Contains(1) && !ContainsInner(-1), Contains(-1) && !ContainsInner(1));
        return isCertain == isPossible ? isCertain : null;

        bool Contains(int error) => IsInRoundedRect(x + error * errorX, y + error * errorY, shape.HalfSize.X, shape.HalfSize.Y, radiusX, radiusY);

        bool ContainsInner(int error) => hasInner
            && IsInRoundedRect(x + error * errorX, y + error * errorY, innerX, innerY, Math.Max(radiusX - shape.Inset.X, 0), Math.Max(radiusY - shape.Inset.Y, 0));

        static bool IsInRoundedRect(double x, double y, double width, double height, double radiusX, double radiusY)
        {
            if (x > width || y > height)
            {
                return false;
            }
            double cornerX = x - (width - radiusX), cornerY = y - (height - radiusY);
            return cornerX <= 0 || cornerY <= 0 || cornerX * cornerX / (radiusX * radiusX) + cornerY * cornerY / (radiusY * radiusY) <= 1;
        }

        // The position from the middle of the shape, and how far a float can be away from it.
        static (double X, double Y, double ErrorX, double ErrorY) ToShape(in GpuShape shape, PointF64 point)
        {
            double column = point.X - shape.X, row = point.Y - shape.Y;
            double x1 = shape.Matrix.X * column, x2 = shape.Matrix.Z * row, y1 = shape.Matrix.Y * column, y2 = shape.Matrix.W * row;
            return (x1 + x2 + shape.Offset.X, y1 + y2 + shape.Offset.Y,
                1e-6 * (Math.Abs(x1) + Math.Abs(x2) + Math.Abs(shape.Offset.X) + shape.HalfSize.X), 1e-6 * (Math.Abs(y1) + Math.Abs(y2) + Math.Abs(shape.Offset.Y) + shape.HalfSize.Y));
        }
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
