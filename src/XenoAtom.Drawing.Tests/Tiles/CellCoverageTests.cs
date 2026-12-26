using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Tiles;

/// <summary>Compares the coverage for the CPU renderer with <see cref="TileCoverage"/>, and with the one of the shader.</summary>
[TestClass]
public sealed class CellCoverageTests
{
    // Both add up floats, but not in the same order.
    private const float RoundingError = 0.0005f;

    private readonly TileList _tiles = new();
    private readonly float[] _coverage = new float[256];
    private readonly byte[] _expected = new byte[256];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void RandomEdges_AreTheSameAsInTheSlowWay(FillRule fillRule)
    {
        // Closed contours are not needed: each edge counts for itself. Every third tile has only whole pixels, and others have long chains, so
        // that edges follow each other within a pixel.
        var random = new RandomNumbers(1);
        for (var i = 0; i < 3000; i++)
        {
            var edges = new TileEdge[1 + random.NextInt(i % 10 == 0 ? 255 : 30)];
            var step = i % 3 == 0 ? TileBuilder.UnitsPerPixel : 1;
            var last = NextPoint();
            for (var edge = 0; edge < edges.Length; edge++)
            {
                var start = random.NextInt(4) == 0 ? NextPoint() : last;
                last = i % 5 == 0 ? ((ushort)Math.Clamp(start.X + random.NextInt(3000) - 1500, 0, 32768), (ushort)Math.Clamp(start.Y + random.NextInt(3000) - 1500, 0, 32768)) : NextPoint();
                edges[edge] = new(start.X, start.Y, last.X, last.Y);
            }
            (ushort X, ushort Y) NextPoint() => ((ushort)(random.NextInt(32768 / step + 1) * step), (ushort)(random.NextInt(32768 / step + 1) * step));

            Check(edges, random.NextInt(5) - 2, fillRule, $"Tile {i}");
        }
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void OrderOfTheEdges_ChangesNoBit(FillRule fillRule)
    {
        // A part of a view can have the edges of a stroke in another order.
        var random = new RandomNumbers(4);
        var other = new float[_coverage.Length];
        var bytes = new byte[_expected.Length];
        for (var i = 0; i < 1000; i++)
        {
            var edges = new TileEdge[3 + random.NextInt(i % 10 == 0 ? 252 : 30)];
            var size = i % 2 == 0 ? 32769 : 5000;
            var first = Next();
            var last = first;
            for (var edge = 0; edge < edges.Length; edge++)
            {
                var next = edge == edges.Length - 1 ? first : random.NextInt(3) == 0 ? (last.X, Next().Y) : Next();
                (edges[edge], last) = (new(last.X, last.Y, next.X, next.Y), next);
            }
            (ushort X, ushort Y) Next() => ((ushort)random.NextInt(size), (ushort)random.NextInt(size));

            var flags = i % 3 == 0 ? TileFlags.None : TileFlags.MayOverlap;
            Compute(edges, _coverage, _expected);
            for (var j = edges.Length - 1; j > 0; j--)
            {
                var k = random.NextInt(j + 1);
                (edges[j], edges[k]) = (edges[k], edges[j]);
            }
            Compute(edges, other, bytes);
            Assert.IsTrue(_coverage.AsSpan().SequenceEqual(other), $"Tile {i}");
            Assert.IsTrue(_expected.AsSpan().SequenceEqual(bytes), $"Bytes of tile {i}");

            void Compute(TileEdge[] edges, float[] coverage, byte[] bytes)
            {
                CellCoverage.Compute(new(0, 0, 1, flags, 0, edges.Length, TileBox.All), edges, 0, fillRule, coverage);
                TileCoverage.Compute(edges, 1, fillRule, flags, bytes);
            }
        }
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void ManyWindings_DoNotOverflow(FillRule fillRule)
    {
        // More than fit into a byte, in both directions.
        foreach (var winding in new[] { 0, 100, -100, 127, -128, 300 })
        {
            foreach (var isUp in new[] { false, true })
            {
                var edges = new TileEdge[255];
                for (var i = 0; i < edges.Length; i++)
                {
                    var x = (ushort)(i * 128);
                    edges[i] = isUp ? new(x, 32768, (ushort)(x + 100), 0) : new(x, 0, (ushort)(x + 100), 32768);
                }
                Check(edges, winding, fillRule, $"Winding {winding}, up: {isUp}");
            }
        }
    }

    [TestMethod]
    [DataRow(short.MaxValue)]
    [DataRow(short.MinValue)]
    public void LargestWindings_GiveACoverage(int winding)
    {
        // A float cannot add a small area to such a number exactly, here and on the GPU.
        var random = new RandomNumbers(3);
        foreach (var flags in new[] { TileFlags.None, TileFlags.MayOverlap })
        {
            var edges = new TileEdge[255];
            for (var i = 0; i < edges.Length; i++)
            {
                edges[i] = new((ushort)random.NextInt(32769), (ushort)random.NextInt(32769), (ushort)random.NextInt(32769), (ushort)random.NextInt(32769));
            }
            CellCoverage.Compute(new(0, 0, winding, flags, 0, edges.Length, TileBox.All), edges, 0, FillRule.EvenOdd, _coverage);
            Assert.IsTrue(_coverage.All(c => c is >= 0 and <= 1));
        }
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void TilesOfShapes_AreTheSameAsInTheShader(FillRule fillRule)
    {
        // With the box and the flags that a tiler finds, and with bytes in place of too many edges.
        var tiler = new PathTiler(maxEdgesPerTile: 40, hasSharedGrid: true);
        var random = new RandomNumbers(2);
        var kinds = new HashSet<TileFlags>();
        for (var i = 0; i < 400; i++)
        {
            var builder = new PathBuilder().MoveTo(NextPoint());
            for (var verb = random.NextInt(i % 20 == 0 ? 200 : 8); verb >= 0; verb--)
            {
                _ = random.NextInt(3) == 0 ? builder.QuadraticTo(NextPoint(), NextPoint()) : builder.LineTo(NextPoint());
            }
            PointF64 NextPoint() => new(random.Next(-20, 120), random.Next(-20, 120));

            _tiles.Clear();
            var view = new Rect32(0, 0, 100, 100);
            _ = i % 3 == 0
                ? tiler.TryAdd(builder.Build(), new Stroke(random.Next(0.1, 9)) { Join = LineJoin.Round }, Matrix3x2F64.Identity, view, _tiles, out _)
                : tiler.TryAdd(builder.Build(), fillRule, Matrix3x2F64.Identity, view, _tiles, out _);
            foreach (var tile in _tiles.Tiles.ToArray())
            {
                kinds.Add(tile.Flags);
                CheckTile(tile, i % 3 == 0 ? FillRule.NonZero : fillRule, $"Shape {i}, tile {tile.Column}, {tile.Row}");
            }
        }
        CollectionAssert.IsSubsetOf(new[] { TileFlags.None, TileFlags.MayOverlap, TileFlags.HasCoverage }, kinds.Select(k => (k & TileFlags.HasCoverage) != 0 ? TileFlags.HasCoverage : k).Distinct().ToArray());
    }

    [TestMethod]
    public void Samples_AreTheOnesOfTheTiles()
    {
        for (var i = 0; i < TileCoverage.SampleCount; i++)
        {
            Assert.AreEqual((TileCoverage.SampleColumns[i] + 0.5f) / TileCoverage.SampleCount, PixelBox.SampleColumns[i]);
            Assert.AreEqual((i + 0.5f) / TileCoverage.SampleCount, PixelBox.GetSampleRows(i & ~3)[i & 3]);
        }

        // The left half of a pixel, and the same as a part of a larger rectangle.
        var half = PixelCoverage.GetMask(new RectF64(0, 0, 3.5, 9), new PixelBox(3, 5, 1, 1));
        Assert.AreEqual(8, System.Numerics.BitOperations.PopCount(half));
        Assert.AreEqual(PixelCoverage.AllSamples, PixelCoverage.GetMask(new RectF64(0, 0, 3.5, 9), new PixelBox(3, 5, 0.5f, 1)));
        Assert.AreEqual(PixelCoverage.AllSamples & ~half, PixelCoverage.GetMask(new RectF64(3.5, 0, 9, 9), new PixelBox(3, 5, 1, 1)));
    }

    [TestMethod]
    public void Intersection_IsExactForTheSameEdge()
    {
        var random = new RandomNumbers(4);
        for (var i = 0; i < 1000; i++)
        {
            var share = (float)random.Next(0.01, 0.99);
            var mask = (uint)random.NextInt(1 << 16);
            Assert.AreEqual(share, PixelCoverage.GetIntersection(share, share, mask, mask), 1e-5f);
            if (mask is not (0 or PixelCoverage.AllSamples))
            {
                Assert.AreEqual(0, PixelCoverage.GetIntersection(share, 1 - share, mask, ~mask & PixelCoverage.AllSamples), 1e-5f);
            }
            var other = (float)random.Next(0.01, 0.99);
            var common = PixelCoverage.GetIntersection(share, other, mask, (uint)random.NextInt(1 << 16));
            Assert.IsTrue(common >= Math.Max(share + other - 1, 0) && common <= Math.Min(share, other));
        }
    }

    private void Check(TileEdge[] edges, int winding, FillRule fillRule, string message)
    {
        _tiles.Clear();
        _tiles.Edges.UnsafeSetCount(edges.Length);
        edges.CopyTo(_tiles.Edges.AsSpan());
        foreach (var flags in new[] { TileFlags.None, TileFlags.MayOverlap })
        {
            // The shader begins at the other end of some edges. For a sample that is exactly on such an edge, it can round to the other side.
            CellCoverage.Compute(new(0, 0, winding, flags, 0, edges.Length, TileBox.All), edges, 0, fillRule, _coverage);
            TileCoverage.Compute(edges, winding, fillRule, flags, _expected);
            for (var i = 0; i < _expected.Length; i++)
            {
                Assert.AreEqual(_expected[i] / 255f, _coverage[i % 16 * 16 + i / 16], 0.5f / 255 + RoundingError, $"{message}, {flags}, pixel {i % 16}, {i / 16}");
            }
        }
    }

    // The coverage of the pixels, also when they are computed one by one, as the clips need it, and in parts.
    private void CheckTile(PathTile tile, FillRule fillRule, string message)
    {
        CellCoverage.Compute(tile, _tiles.Edges.AsSpan(), 0, fillRule, _coverage);
        var edges = (tile.Flags & TileFlags.HasCoverage) != 0 ? default : _tiles.Edges.AsSpan().Slice(tile.FirstEdge, tile.EdgeCount);
        for (var y = tile.Box.Top; y <= tile.Box.LastRow; y++)
        {
            for (var x = tile.Box.Left; x <= tile.Box.LastColumn; x++)
            {
                var expected = TileShader.GetCoverage(_tiles, tile, fillRule, x, y);
                Assert.AreEqual(expected, _coverage[x * 16 + y], RoundingError, $"{message}, pixel {x}, {y}");
                if (edges.IsEmpty)
                {
                    continue;
                }
                Assert.AreEqual(expected, PixelCoverage.GetCoverage(tile, edges, fillRule, new(x, y, 1, 1)), RoundingError, $"{message}, single pixel {x}, {y}");
                var samples = System.Numerics.BitOperations.PopCount(PixelCoverage.GetMask(tile, edges, fillRule, new(x, y, 1, 1)));
                if (tile.Flags == TileFlags.None)
                {
                    // Without samples, the areas of the parts of a pixel are the one of the pixel.
                    float width = 0.3f, height = 0.6f, sum = 0;
                    foreach (var (left, top, columns, rows) in ((float, float, float, float)[])[(0, 0, width, height), (width, 0, 1 - width, height), (0, height, width, 1 - height), (width, height, 1 - width, 1 - height)])
                    {
                        sum += columns * rows * PixelCoverage.GetCoverage(tile, edges, fillRule, new(x + left, y + top, columns, rows));
                    }
                    Assert.AreEqual(expected, sum, RoundingError, $"{message}, parts of pixel {x}, {y}");
                    Assert.AreEqual(expected, samples / 16f, 0.35f, $"{message}, samples of pixel {x}, {y}");
                }
            }
        }
    }
}
