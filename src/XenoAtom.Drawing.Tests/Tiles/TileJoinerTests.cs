using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Tiles;

/// <summary>Compares the tiles of several shapes that are one with the exact coverage.</summary>
[TestClass]
public sealed class TileJoinerTests
{
    // A coverage with 8 bits, and what is lost when the points are rounded to 1/2048 of a pixel.
    private const double AreaError = 0.004;

    // Where the edges of two shapes cross in a pixel, 16 samples say how much of it both have.
    private const double SampleError = 0.13;

    private static readonly Rect32 s_view = new(0, 0, 160, 128);

    private readonly PathTiler _tiler = new();
    private readonly TileJoiner _joiner = new();
    private readonly TileList _tiles = new();

    [TestMethod]
    public void AnyShapes_CoverWhatOneOfThemCovers()
    {
        var random = new RandomNumbers(1);
        var (sum, count) = (0.0, 0);
        for (var i = 0; i < 300; i++)
        {
            // Polygons that do not cross themselves, with both rules and directions
            var shapes = new (PointF64[] Points, FillRule FillRule)[1 + random.NextInt(5)];
            var reference = new ReferenceRasterizer();
            for (var j = 0; j < shapes.Length; j++)
            {
                shapes[j] = (CreatePolygon(random), i % 3 == 0 ? (FillRule)random.NextInt(2) : FillRule.NonZero);
                reference.BeginShape(shapes[j].FillRule);
                reference.AddContour(shapes[j].Points);
            }
            var (expected, actual) = (reference.Rasterize(s_view, default), Draw(shapes));
            var (difference, pixel) = expected.FindLargestDifference(actual);
            Assert.IsLessThan(SampleError, difference, $"{i}, pixel {pixel}: {actual[pixel.X, pixel.Y]} and not {expected[pixel.X, pixel.Y]}");
            for (var y = s_view.Top; y < s_view.Bottom; y++)
            {
                foreach (var (exact, value) in expected.GetRow(y).ToArray().Zip(actual.GetRow(y).ToArray()))
                {
                    if (exact is > 0 and < 1)
                    {
                        sum += Math.Abs(exact - value);
                        count++;
                    }
                }
            }
        }
        Assert.IsLessThan(0.003, sum / count, "In the mean of all pixels at an edge");
    }

    [TestMethod]
    public void CommonEdges_LeaveNoLine()
    {
        // A star of triangles around a point, which all have two edges in common with their neighbors, in any direction. In the pixel in the middle, all
        // edges meet.
        var random = new RandomNumbers(2);
        for (var i = 0; i < 200; i++)
        {
            var (center, count) = (new PointF64(random.Next(50, 110), random.Next(40, 90)), 3 + random.NextInt(9));
            var corners = Enumerable.Range(0, count).Select(j => center + GetVector((j + random.Next(-0.3, 0.3)) / count, random.Next(10, 60))).ToArray();
            var shapes = new (PointF64[] Points, FillRule FillRule)[count];
            var reference = new ReferenceRasterizer();
            for (var j = 0; j < count; j++)
            {
                var (first, second) = (corners[j], corners[(j + 1) % count]);
                shapes[j] = (random.NextInt(2) == 0 ? [center, first, second] : [center, second, first], FillRule.NonZero);
                reference.BeginShape(FillRule.NonZero);
                reference.AddContour(shapes[j].Points);
            }
            var (expected, actual) = (reference.Rasterize(s_view, default), Draw(shapes));
            for (var y = s_view.Top; y < s_view.Bottom; y++)
            {
                for (var x = s_view.Left; x < s_view.Right; x++)
                {
                    var isInside = expected[x, y] > 1 - 1e-9;
                    var isMiddle = Math.Abs(x + 0.5 - center.X) <= 1 && Math.Abs(y + 0.5 - center.Y) <= 1;
                    // Each shape has its coverage rounded, so three of them in a pixel can miss a step of 255. In the middle, up to eleven meet, and some
                    // are so narrow that they have no sample.
                    Assert.AreEqual(expected[x, y], actual[x, y], isMiddle ? 0.05 : isInside ? 0.004 : SampleError, $"{i}, pixel {x}, {y}");
                }
            }
        }
    }

    [TestMethod]
    public void ThinStrips_AndCrossingEdges_KeepTheirArea()
    {
        // At a crossing the overlap can fall between samples. Allow half of one sample and one step of 255.
        const double error = 0.035;
        double[] edges = [0, 0.47, 0.5, 0.53, 1];
        var strips = Enumerable.Range(0, 4).Select(i => Strip(edges[i], edges[i + 1], 1)).ToArray();
        for (var i = 0; i < 4; i++)
        for (var j = 0; j < 4; j++)
        for (var k = 0; k < 4; k++)
        {
            if (i != j && i != k && j != k)
            {
                var pixels = Draw(strips[i], strips[j], strips[k], strips[6 - i - j - k]);
                Assert.AreEqual(1, pixels[0, 0], error, $"Order {i}, {j}, {k}");
            }
        }
        var (across, down) = (Strip(0, 1, 0.125), Strip(0, 0.25, 1));
        Assert.AreEqual(0.34375, Draw(across, down)[0, 0], error);
        Assert.AreEqual(0.34375, Draw(down, across)[0, 0], error);

        static (PointF64[], FillRule) Strip(double left, double right, double bottom)
            => ([new(left, 0), new(right, 0), new(right, bottom), new(left, bottom)], FillRule.NonZero);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SparseShapes_UseOnlyTheirOwnPartOfTheGrid(bool sharp)
    {
        // The whole grid would have more cells than a builder takes. Each shape needs only one.
        var bounds = new RectF64(0, 0, 65536, 65536);
        var path = new PicturePath(new PathBuilder().AddRect(new(0, 0, 16, 16)).Build());
        _joiner.Begin();
        foreach (var shift in new[] { 0, 65520 })
        {
            var matrix = Matrix3x2F64.CreateTranslation(shift, shift);
            Assert.IsTrue(_tiler.TryAddPart(path, FillRule.NonZero, matrix, matrix.TransformBounds(path.Bounds), bounds.RoundOut(), sharp, _joiner.Parts, out var origin));
            Assert.AreEqual(default, origin);
            Assert.IsTrue(_joiner.TryEndShape(FillRule.NonZero));
        }
        _joiner.Join(FillRule.NonZero, _tiles);
        Assert.AreEqual(2, _tiles.Spans.Count);
        Assert.AreEqual((4095, 4095), ((int)_tiles.Spans[1].Column, (int)_tiles.Spans[1].Row));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AShapeWithoutSamples_CanOverlapOneWithSamples(bool denseFirst)
    {
        // Both strips start at the same edge. The dense one covers about half a pixel, all of it inside the other one.
        const int steps = 320;
        PointF64[] dense = [new(3, 2), .. Enumerable.Range(0, steps + 1).Select(i => new PointF64(i % 2 == 0 ? 3.47 : 3.53, 2 + i / 32.0)), new(3, 12)];
        PointF64[] simple = [new(3, 2), new(3.75, 2), new(3.75, 12), new(3, 12)];
        var reference = new ReferenceRasterizer();
        foreach (var shape in new[] { dense, simple })
        {
            reference.BeginShape(FillRule.NonZero);
            reference.AddContour(shape);
        }
        var expected = reference.Rasterize(s_view, default);
        var actual = Draw((denseFirst ? dense : simple, FillRule.NonZero), (denseFirst ? simple : dense, FillRule.NonZero));
        var tiles = _joiner.Parts.Tiles.AsSpan();
        Assert.AreEqual(2, tiles.Length);
        Assert.AreEqual(denseFirst, (tiles[0].Flags & TileFlags.HasCoverage) != 0);
        Assert.AreEqual(!denseFirst, (tiles[1].Flags & TileFlags.HasCoverage) != 0);
        var (error, pixel) = expected.FindLargestDifference(actual);
        Assert.IsLessThan(SampleError, error, $"Pixel {pixel}: {actual[pixel.X, pixel.Y]} instead of {expected[pixel.X, pixel.Y]}");

        // Beside the dense strip, the samples of two neighboring shapes still tell us that they share an edge.
        PointF64[] left = [new(7, 2), new(7.5, 2), new(7.5, 12), new(7, 12)];
        PointF64[] right = [new(7.5, 2), new(8, 2), new(8, 12), new(7.5, 12)];
        var joined = Draw((denseFirst ? dense : left, default), (denseFirst ? left : dense, default), (right, default));
        Assert.AreEqual(1, joined[7, 5], AreaError);
    }

    [TestMethod]
    public void TheSameShapeAgain_ChangesNothing()
    {
        var random = new RandomNumbers(3);
        for (var i = 0; i < 100; i++)
        {
            var shape = (CreatePolygon(random), (FillRule)(i % 2));
            var once = Draw(shape);
            var edges = _tiles.Edges.AsSpan().ToArray();
            var twice = Draw(shape, shape, shape);
            Assert.IsLessThan(AreaError, once.FindLargestDifference(twice).Difference, $"{i}");
            var inside = Draw(shape, ([new(-10, -10), new(200, -10), new(200, 200), new(-10, 200)], FillRule.NonZero));
            Assert.AreEqual(s_view.Width * s_view.Height, inside.Area);
            Assert.AreEqual((0, 8), (_tiles.Tiles.Count, _tiles.Spans.Count));
            Assert.AreNotEqual(0, edges.Length);
        }
    }

    [TestMethod]
    public void ATileOfOneShape_KeepsItsEdges()
    {
        // Two shapes that are far away from each other, the second one first
        (PointF64[], FillRule) left = ([new(3, 3), new(20, 9), new(8, 25)], FillRule.NonZero), right = ([new(103, 63), new(120, 69), new(108, 85)], FillRule.NonZero);
        Draw(right, left);
        Assert.IsTrue(_tiles.Tiles.AsSpan().ToArray().All(tile => tile.Flags != TileFlags.HasCoverage && tile.EdgeCount > 0));
        var places = _tiles.Tiles.AsSpan().ToArray().Select(tile => tile.Row * 1000 + tile.Column).ToArray();
        CollectionAssert.AreEqual(places.Order().ToArray(), places);

        // The tiles of another rule have no edges any more, because all tiles of a clip have one rule.
        Draw(left, (right.Item1, FillRule.EvenOdd));
        Assert.IsTrue(_tiles.Tiles.AsSpan().ToArray().All(tile => tile.Flags == TileFlags.HasCoverage == tile.Row >= 3));
    }

    [TestMethod]
    public void NoShapes_CoverNothing()
    {
        _joiner.Begin();
        _tiles.Clear();
        _joiner.Join(FillRule.NonZero, _tiles);
        Assert.AreEqual((0, 0, 0), (_tiles.Tiles.Count, _tiles.Spans.Count, _tiles.Edges.Count));
    }

    [TestMethod]
    public void TooManyEdges_AreRefused()
    {
        _joiner.Begin();
        _joiner.Parts.Edges.UnsafeSetCount(TileBuilder.MaxEdges);
        Assert.IsTrue(_joiner.TryEndShape(FillRule.NonZero));
        _joiner.Parts.Edges.UnsafeSetCount(TileBuilder.MaxEdges + 1);
        Assert.IsFalse(_joiner.TryEndShape(FillRule.NonZero));
        Assert.IsGreaterThan(8L * TileBuilder.MaxEdges, _joiner.TakeListSize());
        Assert.AreEqual(0, _joiner.TakeListSize());
    }

    private CoverageMap Draw(params (PointF64[] Points, FillRule FillRule)[] shapes)
    {
        var paths = shapes.Select(shape => (Path: new PicturePath(new PathBuilder().AddPolygon(shape.Points).Build()), shape.FillRule)).ToArray();
        var bounds = paths.Aggregate(default(RectF64), (all, shape) => RectF64.Union(all, shape.Path.Bounds));
        _joiner.Begin();
        _tiles.Clear();
        var origin = default(Point32);
        foreach (var (path, fillRule) in paths)
        {
            Assert.IsTrue(_tiler.TryAddPart(path, fillRule, Matrix3x2F64.Identity, path.Bounds, Rect32.Intersect(bounds.RoundOut(), s_view), false, _joiner.Parts, out origin));
            Assert.IsTrue(_joiner.TryEndShape(fillRule));
        }
        _joiner.Join(shapes[0].FillRule, _tiles);
        return TileShader.Draw(_tiles, shapes[0].FillRule, origin, s_view);
    }

    private static PointF64[] CreatePolygon(RandomNumbers random)
    {
        var (center, radius, count, direction) = (new PointF64(random.Next(20, 140), random.Next(20, 108)), random.Next(2, 70), 3 + random.NextInt(12), random.NextInt(2) * 2 - 1);
        return [.. Enumerable.Range(0, count).Select(i => center + GetVector((i + random.Next(0, 0.9)) / count * direction, random.Next(0.3, 1) * radius))];
    }

    private static SizeF64 GetVector(double turns, double length) => new(Math.Cos(turns * Math.Tau) * length, Math.Sin(turns * Math.Tau) * length);
}
