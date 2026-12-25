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

    private void CheckTile(PathTile tile, FillRule fillRule, string message)
    {
        CellCoverage.Compute(tile, _tiles.Edges.AsSpan(), 0, fillRule, _coverage);
        for (var y = tile.Box.Top; y <= tile.Box.LastRow; y++)
        {
            for (var x = tile.Box.Left; x <= tile.Box.LastColumn; x++)
            {
                Assert.AreEqual(TileShader.GetCoverage(_tiles, tile, fillRule, x, y), _coverage[x * 16 + y], RoundingError, $"{message}, pixel {x}, {y}");
            }
        }
    }
}
