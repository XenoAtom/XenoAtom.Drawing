using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Compares the samples of a cell in a seamless layer with ones that are found one by one.</summary>
[TestClass]
public sealed class CellSamplesTests
{
    private const int CellSize = TileBuilder.TileSize;

    // By how much a shape gets larger, and an error that a float can have in a cell.
    private const double Margin = 1.0 / 1024;
    private const double RoundingError = 1e-5;

    private readonly ushort[] _masks = new ushort[CellSamples.PixelCount];

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void Edges_CoverTheirSamples(FillRule fillRule)
    {
        // Closed contours are not needed: each edge counts for itself. Whole units of a sample are often exactly on a row of samples.
        var random = new RandomNumbers(1);
        var counts = new int[3];
        for (var i = 0; i < 300; i++)
        {
            var edges = new TileEdge[1 + random.NextInt(12)];
            for (var edge = 0; edge < edges.Length; edge++)
            {
                edges[edge] = new(NextNumber(), NextNumber(), NextNumber(), NextNumber());
            }
            var tile = new PathTile(0, 0, random.NextInt(5) - 2, TileFlags.None, 0, edges.Length, TileBox.All);
            foreach (var isSmaller in (bool[])[false, true])
            {
                CellSamples.GetMasks(tile, edges, fillRule, isSmaller, _masks);
                for (var sample = 0; sample < _masks.Length * 16; sample++)
                {
                    var (column, row, index) = (sample / 16 / CellSize, sample / 16 % CellSize, sample % 16);
                    var expected = IsInside(tile, edges, fillRule, isSmaller, new(column + PixelBox.SampleColumns[index], row + (index + 0.5) / 16));
                    counts[expected is { } isInside ? isInside ? 1 : 0 : 2]++;
                    if (expected is not null && expected != ((_masks[sample / 16] >> index & 1) != 0))
                    {
                        Assert.Fail($"Tile {i}, smaller: {isSmaller}, pixel {column}, {row}, sample {index}: it is {expected} that it is covered");
                    }
                }
            }
        }
        Assert.IsGreaterThan(100_000, counts[0]);
        Assert.IsGreaterThan(100_000, counts[1]);
        Assert.IsLessThan(100, counts[2]); // Too near to say

        ushort NextNumber() => (ushort)(random.NextInt(3) == 0 ? random.NextInt(257) * 128 : random.NextInt(32769));
    }

    [TestMethod]
    public void Rectangles_CoverTheirSamples()
    {
        var random = new RandomNumbers(2);
        const int left = 32, top = -16;
        for (var i = 0; i < 1000; i++)
        {
            var rect = new RectF64(left + NextNumber(), top + NextNumber(), left + NextNumber(), top + NextNumber());
            CellSamples.GetMasks(rect, left, top, _masks);
            for (var sample = 0; sample < _masks.Length * 16; sample++)
            {
                var (column, row, index) = (sample / 16 / CellSize, sample / 16 % CellSize, sample % 16);
                double x = left + column + PixelBox.SampleColumns[index], y = top + row + (index + 0.5) / 16;
                var isInside = x >= rect.Left - Margin && x <= rect.Right + Margin && y >= rect.Top - Margin && y <= rect.Bottom + Margin;
                if (isInside != ((_masks[sample / 16] >> index & 1) != 0))
                {
                    Assert.Fail($"{rect}, pixel {column}, {row}, sample {index}: it is {isInside} that it is covered");
                }
            }
        }

        double NextNumber() => random.NextInt(3) == 0 ? random.NextInt(24) - 4 : random.Next(-4, 20);
    }

    [TestMethod]
    public void Intersect_KeepsOrRemovesTheOthers()
    {
        var random = new RandomNumbers(3);
        ushort[] masks = new ushort[CellSamples.PixelCount], others = new ushort[CellSamples.PixelCount];
        for (var i = 0; i < masks.Length; i++)
        {
            (masks[i], others[i]) = ((ushort)random.NextInt(1 << 16), (ushort)random.NextInt(1 << 16));
        }
        foreach (var isOut in (bool[])[false, true])
        {
            var actual = masks.ToArray();
            CellSamples.Intersect(actual, others, isOut);
            CollectionAssert.AreEqual(masks.Select((mask, i) => (ushort)(mask & (isOut ? ~others[i] : others[i]))).ToArray(), actual);
        }
    }

    // Whether a sample is inside if all edges are moved to the left or to the right, or null if one is too near to say.
    private static bool? IsInside(in PathTile tile, TileEdge[] edges, FillRule fillRule, bool isSmaller, PointF64 sample)
    {
        const double units = TileBuilder.UnitsPerPixel;
        int left = tile.Winding, right = tile.Winding;
        foreach (var edge in edges)
        {
            double x0 = edge.X0 / units, y0 = edge.Y0 / units, x1 = edge.X1 / units, y1 = edge.Y1 / units;
            if (y0 > sample.Y == y1 > sample.Y)
            {
                continue;
            }
            double slope = (x1 - x0) / (y1 - y0), distance = sample.X - (x0 + (sample.Y - y0) * slope), margin = Margin * (1 + Math.Abs(slope)), error = RoundingError * (1 + Math.Abs(slope));
            if (Math.Abs(distance + margin) < error || Math.Abs(distance - margin) < error)
            {
                return null;
            }
            var sign = y1 > y0 ? 1 : -1;
            left += distance > -margin ? sign : 0;
            right += distance > margin ? sign : 0;
        }
        return isSmaller ? IsIn(left) && IsIn(right) : IsIn(left) || IsIn(right);

        bool IsIn(int winding) => fillRule == FillRule.EvenOdd ? (winding & 1) != 0 : winding != 0;
    }
}
