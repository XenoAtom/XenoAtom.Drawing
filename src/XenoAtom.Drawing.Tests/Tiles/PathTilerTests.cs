using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Tiles;

/// <summary>Compares the tiles of paths and strokes with the exact coverage.</summary>
[TestClass]
public sealed class PathTilerTests
{
    // Half of the smallest step of a color with 8 bits, and what is lost when the points are rounded to 1/2048 of a pixel.
    private const double AreaError = 0.002;

    // Where contours overlap within a pixel, 16 samples decide, or the area if all samples agree and only a sliver is left.
    private const double SampleError = 0.13;

    private static readonly Rect32 s_view = new(0, 0, 160, 128);

    private readonly PathTiler _tiler = new();
    private readonly TileList _tiles = new();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Rect_InsideOfATile()
    {
        // No edge touches the upper or the lower side of the tile.
        var map = Draw(new PathBuilder().AddRect(new(-40, 3.25, 40, 9.25)).Build(), FillRule.NonZero, Matrix3x2F64.Identity, new(-64, 0, 64, 16));
        Assert.AreEqual(0.75, map[0, 3]);
        Assert.AreEqual(1, map[0, 4]);
        Assert.AreEqual(0.25, map[0, 9]);
        Assert.AreEqual(0, map[0, 10]);
        Assert.AreEqual(0, map[0, 2]);
        Assert.AreEqual(80 * 6, map.Area, 1e-6);
        Assert.AreEqual(0, _tiles.Spans.Count);
    }

    [TestMethod]
    public void Rect_FillsWholeTiles()
    {
        Draw(new PathBuilder().AddRect(new(0, 0, 160, 128)).Build(), FillRule.NonZero, Matrix3x2F64.Identity, s_view);
        Assert.AreEqual(8, _tiles.Spans.Count);
        Assert.AreEqual(80, _tiles.Spans.AsSpan().ToArray().Sum(span => span.Width));
        Assert.AreEqual(0, _tiles.Tiles.Count);
    }

    [TestMethod]
    public void HorizontalStroke_NeedsOnlyItsRows()
    {
        // From the left to the right through all tiles: two lines, and one edge at the left side of the tile between them.
        Draw(new PathBuilder().AddRect(new(-10, 20.5, 200, 23.25)).Build(), FillRule.NonZero, Matrix3x2F64.Identity, s_view);
        Assert.AreEqual(10, _tiles.Tiles.Count);
        foreach (var tile in _tiles.Tiles.AsSpan())
        {
            Assert.AreEqual(3, tile.EdgeCount);
            Assert.AreEqual(new TileBox(0, 0, 15, 3).Value, tile.Box.Value);
        }
    }

    [TestMethod]
    public void VerticalStroke_NeedsOnlyItsColumns()
    {
        Draw(new PathBuilder().AddRect(new(20.5, -10, 23, 200)).Build(), FillRule.NonZero, Matrix3x2F64.Identity, s_view);
        Assert.AreEqual(8, _tiles.Tiles.Count);
        foreach (var tile in _tiles.Tiles.AsSpan())
        {
            Assert.AreEqual(2, tile.EdgeCount);
            Assert.AreEqual(new TileBox(0, 0, 2, 15).Value, tile.Box.Value);
        }
    }

    [TestMethod]
    public void LineThatEntersAndLeavesATileAtItsLeft_HasOneClosingEdge()
    {
        // A spike with its point in the second tile, drawn as one curve, and as two that end at the border of the tile.
        var spike = new PathBuilder().AddPolygon(new(2, 3), new(20, 6), new(2, 9)).Build();
        CheckExact(spike, FillRule.NonZero, Matrix3x2F64.Identity, "Spike");
        Assert.AreEqual(2, _tiles.Tiles.Count);
        Assert.AreEqual(3, _tiles.Tiles[1].EdgeCount);

        // Many of them below each other: one edge at the left for each, none of which goes down to the bottom.
        var spikes = new PathBuilder();
        for (var i = 0; i < 4; i++)
        {
            spikes.AddPolygon(new(2, i * 4 + 0.5), new(20, i * 4 + 2), new(2, i * 4 + 3.5));
        }
        CheckExact(spikes.Build(), FillRule.NonZero, Matrix3x2F64.Identity, "Spikes");
        Assert.AreEqual(2, _tiles.Tiles.Count);
        Assert.AreEqual(12, _tiles.Tiles[1].EdgeCount);

        // The first tile begins with the first pixel, so the second one has two columns of the spikes.
        Assert.AreEqual(1, _tiles.Tiles[1].Box.LastColumn);
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void ConvexPaths_AreExact(FillRule fillRule)
    {
        var random = new RandomNumbers(1);
        for (var i = 0; i < 200; i++)
        {
            var center = new PointF64(random.Next(0, 160), random.Next(0, 128));
            var path = CreateEllipse(center, random.Next(0.1, 90), random.Next(0.1, 90));
            CheckExact(path, fillRule, Matrix3x2F64.CreateRotation(random.Next(0, 6), center), $"Ellipse {i}");
        }
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void PolygonsThatDoNotCrossThemselves_AreExact(FillRule fillRule)
    {
        var random = new RandomNumbers(2);
        for (var i = 0; i < 300; i++)
        {
            // Around a center, with any distance from it.
            var center = new PointF64(random.Next(20, 140), random.Next(20, 108));
            var count = 3 + random.NextInt(20);
            var radius = random.Next(2, 90);
            var builder = new PathBuilder();
            for (var point = 0; point < count; point++)
            {
                var angle = (point + random.Next(0, 0.9)) / count * Math.Tau * (i % 2 == 0 ? 1 : -1);
                var distance = random.Next(0.3, 1) * radius;
                var position = new PointF64(center.X + Math.Cos(angle) * distance, center.Y + Math.Sin(angle) * distance);
                if (point == 0)
                {
                    builder.MoveTo(position);
                }
                else
                {
                    builder.LineTo(position);
                }
            }
            builder.Close();
            CheckExact(builder.Build(), fillRule, Matrix3x2F64.Identity, $"Polygon {i}");
        }
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void PolygonsThatCrossThemselves(FillRule fillRule)
    {
        var random = new RandomNumbers(3);
        var (sum, count, worst) = (0.0, 0, 0.0);
        for (var i = 0; i < 200; i++)
        {
            var path = CreatePolygon(random, 3 + random.NextInt(12), () => i % 3 == 0 ? new(random.NextInt(20) * 8, random.NextInt(16) * 8) : new(random.Next(-30, 190), random.Next(-30, 158)));
            var (map, reference) = (Draw(path, fillRule, Matrix3x2F64.Identity, s_view), DrawReference(path, fillRule, Matrix3x2F64.Identity, s_view));
            for (var y = 0; y < s_view.Height; y++)
            {
                for (var x = 0; x < s_view.Width; x++)
                {
                    var difference = Math.Abs(map[x, y] - reference[x, y]);
                    worst = Math.Max(worst, difference);
                    sum += difference;
                    count += difference > AreaError ? 1 : 0;
                }
            }
        }
        TestContext.WriteLine(FormattableString.Invariant($"{fillRule}: worst {worst:F4}, mean {sum / (200 * s_view.Width * s_view.Height):F6}, {count / 200.0} of {s_view.Width * s_view.Height} pixels are not exact."));
        Assert.IsLessThan(0.25, worst);
        Assert.IsLessThan(40, count / 200.0);
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void SamePaths_OnTopOfEachOther(FillRule fillRule)
    {
        // Twice in the same direction, and once in the other one.
        var circle = CreateEllipse(new(70.3, 60.7), 50, 40);
        var twice = new PathBuilder().AddPath(circle).AddPath(circle).Build();
        CheckExact(twice, fillRule, Matrix3x2F64.Identity, "Twice", SampleError);

        var none = new PathBuilder().AddRect(new(10.3, 10.6, 90.2, 80.1)).AddPolygon(new(10.3, 10.6), new(10.3, 80.1), new(90.2, 80.1), new(90.2, 10.6)).Build();
        Assert.AreEqual(0, Draw(none, fillRule, Matrix3x2F64.Identity, s_view).Area);
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void RectsWithEdgesInTheSamePixels(FillRule fillRule)
    {
        // Horizontal edges cover nothing, but the samples must know that they are there.
        var path = new PathBuilder().AddRect(new(5.2, 10.3, 90.4, 70.8)).AddRect(new(20.5, 10.6, 95.1, 70.2)).Build();
        CheckExact(path, fillRule, Matrix3x2F64.Identity, "Rects", SampleError);
        Assert.AreEqual(fillRule == FillRule.NonZero ? 0.7 : 0.3, Draw(path, fillRule, Matrix3x2F64.Identity, s_view)[50, 10], SampleError / 2);
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void PathsThatLeaveTheView_AreExact(FillRule fillRule)
    {
        // Beyond each side, with contours that go around the view too.
        var random = new RandomNumbers(4);
        var view = new Rect32(-13, 7, 60, 70);
        for (var i = 0; i < 400; i++)
        {
            var center = new PointF64(random.Next(-100, 160), random.Next(-100, 170));
            var size = i % 2 == 0 ? 60 : 300;
            var path = i % 4 < 2
                ? CreateEllipse(center, random.Next(1, size), random.Next(1, size))
                : new PathBuilder().AddPolygon(Next(), Next(), Next()).Build();
            CheckExact(path, fillRule, Matrix3x2F64.Identity, $"Path {i}", view: view);

            PointF64 Next() => new(center.X + random.Next(-size, size), center.Y + random.Next(-size, size));
        }
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void View_ChangesNothing(FillRule fillRule)
    {
        // The same pixels, whether the view shows all or a part. The view is a tile away, so that the origin is the same.
        var random = new RandomNumbers(5);
        for (var i = 0; i < 100; i++)
        {
            var path = CreatePolygon(random, 4 + random.NextInt(12), () => new(random.Next(-100, 260), random.Next(-100, 260)));
            var all = Draw(path, fillRule, Matrix3x2F64.Identity, new(-112, -112, 272, 272));
            var view = Rect32.FromSize(-112 + 16 * random.NextInt(16), -112 + 16 * random.NextInt(16), 16 * (1 + random.NextInt(8)), 16 * (1 + random.NextInt(8)));
            var part = Draw(path, fillRule, Matrix3x2F64.Identity, view);
            for (var y = view.Top; y < view.Bottom; y++)
            {
                for (var x = view.Left; x < view.Right; x++)
                {
                    Assert.AreEqual(all[x, y], part[x, y], SampleError, $"Path {i} at {x}, {y}");
                }
            }
        }
    }

    [TestMethod]
    public void View_ChangesNothing_ForStrokes()
    {
        // With a view, the stroker leaves out what nobody sees, and closes the outline in any way there. A path that is still in its builder too.
        var random = new RandomNumbers(13);
        for (var i = 0; i < 300; i++)
        {
            var builder = new PathBuilder().MoveTo(Next());
            for (var segment = random.NextInt(5); segment >= 0; segment--)
            {
                _ = random.NextInt(3) == 0 ? builder.CubicTo(Next(), Next(), Next()) : builder.LineTo(Next());
            }
            if (random.NextInt(3) == 0)
            {
                builder.Close();
            }

            // Every tenth one is wider than all views.
            var stroke = new Stroke(i % 10 == 0 ? 400 : random.Next(0.5, 40))
            {
                Join = (LineJoin)random.NextInt(3),
                Cap = (LineCap)random.NextInt(3),
                Dashes = i % 3 == 0 ? [random.Next(1, 40), random.Next(1, 40)] : [],
            };
            var all = DrawStroke(new(-112, -112, 272, 272));
            var view = Rect32.FromSize(-112 + 16 * random.NextInt(16), -112 + 16 * random.NextInt(16), 16 * (1 + random.NextInt(8)), 16 * (1 + random.NextInt(8)));
            var part = DrawStroke(view);
            for (var y = view.Top; y < view.Bottom; y++)
            {
                for (var x = view.Left; x < view.Right; x++)
                {
                    Assert.AreEqual(all[x, y], part[x, y], AreaError, $"Stroke {i} at {x}, {y}");
                }
            }

            CoverageMap DrawStroke(Rect32 view)
            {
                _tiles.Clear();
                Assert.IsTrue(i % 2 == 0
                    ? _tiler.TryAdd(builder.Build(), stroke, Matrix3x2F64.Identity, view, _tiles, out var origin)
                    : _tiler.TryAdd(builder, builder.Build().Bounds, stroke, Matrix3x2F64.Identity, view, _tiles, out origin));
                return TileShader.Draw(_tiles, FillRule.NonZero, origin, view);
            }
        }

        PointF64 Next() => new(random.Next(-400, 560), random.Next(-400, 560));
    }

    [TestMethod]
    public void LinesInTheView_HaveTheSameEdgesAsLinesThatCanBeCut()
    {
        // A line in the view starts where the last one ended. Another one has numbers of its own, so that a part of it is like all of it. For a line
        // that is not cut, both ways must give the same edges, or the pixels of a frame depend on its view.
        const int columns = 10, rows = 8;
        var random = new RandomNumbers(22);
        var builder = new TileBuilder();
        TileList expected = new(), actual = new();
        var edgeCount = 0;
        for (var i = 0; i < 5000; i++)
        {
            var points = new PointF64[3 + random.NextInt(8)];
            var last = new PointF64(random.Next(0, columns), random.Next(0, rows)) * TileBuilder.TileUnits;
            foreach (ref var point in points.AsSpan())
            {
                // Lines of all lengths and directions, also along the borders of the tiles and through their corners.
                double x = random.Next(0, columns) * TileBuilder.TileUnits, y = random.Next(0, rows) * TileBuilder.TileUnits;
                var tiles = (random.NextInt(5) - 2) * TileBuilder.TileUnits;
                last = random.NextInt(8) switch
                {
                    0 => new(x, last.Y),
                    1 => new(last.X, y),
                    2 => last + new SizeF64(random.Next(-3, 3), random.Next(-3, 3)),
                    3 => last + new SizeF64(tiles, random.NextInt(2) == 0 ? tiles : -tiles),
                    4 => new(random.NextInt(columns) * TileBuilder.TileUnits, random.NextInt(rows) * TileBuilder.TileUnits),
                    _ => new(x, y),
                };
                point = last = new(Math.Clamp(last.X, 0, columns * TileBuilder.TileUnits - 1), Math.Clamp(last.Y, 0, rows * TileBuilder.TileUnits - 1));
            }

            expected.Clear();
            builder.Begin(columns, rows, false);
            builder.BeginContour(points[0]);
            builder.AddLines(points.AsSpan(1));
            builder.EndContour();
            Assert.IsTrue(builder.End(FillRule.NonZero, false, expected));

            actual.Clear();
            builder.Begin(columns, rows, true);
            builder.BeginContour(points[0]);
            for (var j = 0; j < points.Length; j++)
            {
                AddClippedLine(builder, points[j], points[(j + 1) % points.Length]);
            }
            builder.EndContour();
            Assert.IsTrue(builder.End(FillRule.NonZero, false, actual));

            var name = $"Polygon {i}: {string.Join(' ', points)}";
            CollectionAssert.AreEqual(Array.ConvertAll(expected.Edges.AsSpan().ToArray(), GetValues), Array.ConvertAll(actual.Edges.AsSpan().ToArray(), GetValues), name);
            CollectionAssert.AreEqual(Array.ConvertAll(expected.Tiles.AsSpan().ToArray(), GetTile), Array.ConvertAll(actual.Tiles.AsSpan().ToArray(), GetTile), name);
            CollectionAssert.AreEqual(Array.ConvertAll(expected.Spans.AsSpan().ToArray(), GetSpan), Array.ConvertAll(actual.Spans.AsSpan().ToArray(), GetSpan), name);
            edgeCount += expected.Edges.Count;
        }
        Assert.IsGreaterThan(100_000, edgeCount);

        static (int, int, int, int) GetValues(TileEdge edge) => (edge.X0, edge.Y0, edge.X1, edge.Y1);
        static (int, int, int, TileFlags, int, int, int) GetTile(PathTile tile) => (tile.Column, tile.Row, tile.Winding, tile.Flags, tile.FirstEdge, tile.EdgeCount, tile.Box.Value);
        static (int, int, int) GetSpan(TileSpan span) => (span.Column, span.Row, span.Width);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "AddClippedLine")]
        static extern void AddClippedLine(TileBuilder builder, PointF64 from, PointF64 to);
    }

    [TestMethod]
    public void PartOfAnOutline_HasTheTilesOfTheWhole()
    {
        // A line that the view cuts goes through the same tiles as all of it. Near a border, its rounded points can be in another tile than the line.
        // And the outline can begin at any of its points, as the one of a stroke does in a part.
        const int columns = 8, rows = 7;
        var random = new RandomNumbers(23);
        var builder = new TileBuilder();
        TileList all = new(), part = new();
        var tileCount = 0;
        for (var i = 0; i < 20_000; i++)
        {
            var points = new PointF64[3 + random.NextInt(6)];
            var last = default(PointF64);
            foreach (ref var point in points.AsSpan())
            {
                double x = NextNearBorder(random, columns), y = NextNearBorder(random, rows);
                last = random.NextInt(6) switch
                {
                    0 => new(x, last.Y + random.Next(-3, 3)),
                    1 => new(last.X + random.Next(-3, 3), y),
                    2 => new(random.Next(0, columns) * TileBuilder.TileUnits, random.Next(0, rows) * TileBuilder.TileUnits),
                    _ => new(x, y),
                };
                point = last;
            }

            // The whole view has a tile more on each side, so that no line leaves it.
            GetTiles(points, new(-1, -1, columns + 1, rows + 1), all);
            int left = random.NextInt(columns), top = random.NextInt(rows);
            var view = new Rect32(left, top, left + 1 + random.NextInt(columns - left), top + 1 + random.NextInt(rows - top));
            var first = random.NextInt(2) * random.NextInt(points.Length);
            GetTiles([.. points[first..], .. points[..first]], view, part);
            tileCount += CheckPart(all, new(-1, -1), part, view, canBeginElsewhere: first > 0, $"Polygon {i} from {first} in {view}: {string.Join(' ', points)}");
        }
        Assert.IsGreaterThan(40_000, tileCount);

        void GetTiles(PointF64[] points, Rect32 view, TileList tiles)
        {
            tiles.Clear();
            builder.Begin(view.Width, view.Height, isClipped: true);
            var moved = Array.ConvertAll(points, point => new PointF64(point.X - view.Left * (double)TileBuilder.TileUnits, point.Y - view.Top * (double)TileBuilder.TileUnits));
            builder.BeginContour(moved[0]);
            builder.AddLines(moved.AsSpan(1));
            builder.EndContour();
            Assert.IsTrue(builder.End(FillRule.NonZero, false, tiles));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PartOfAPath_HasTheTilesOfTheWhole(bool isStroke)
    {
        const int columns = 8, rows = 7;
        var tiler = new PathTiler(hasSharedGrid: true);
        var random = new RandomNumbers(24);
        TileList all = new(), part = new();
        var tileCount = 0;
        for (var i = 0; i < 5000; i++)
        {
            var builder = new PathBuilder().MoveTo(Next());
            for (var segment = random.NextInt(5); segment >= 0; segment--)
            {
                _ = random.NextInt(3) switch
                {
                    0 => builder.LineTo(Next()),
                    1 => builder.QuadraticTo(Next(), Next()),
                    _ => builder.CubicTo(Next(), Next(), Next()),
                };
            }
            var path = (random.NextInt(2) == 0 ? builder.Close() : builder).Build();
            var stroke = new Stroke(random.NextInt(2) == 0 ? 2 : random.Next(0.5, 30)) { Join = (LineJoin)random.NextInt(3), Cap = (LineCap)random.NextInt(3) };
            var rule = (FillRule)random.NextInt(2);

            var allOrigin = Draw(new(-1000, -1000, 1000, 1000), all);
            int left = random.NextInt(columns), top = random.NextInt(rows);
            var view = new Rect32(left, top, left + 1 + random.NextInt(columns - left), top + 1 + random.NextInt(rows - top));
            var partOrigin = Draw(new(view.Left * 16, view.Top * 16, view.Right * 16, view.Bottom * 16), part);

            // The grid of the part begins with the first tile of the path.
            var name = $"Path {i} in {view}: {string.Join(' ', path.Points.ToArray())}, {stroke.Width}, {stroke.Join}, {stroke.Cap}";
            if (part.Tiles.Count + part.Spans.Count > 0)
            {
                view = new(partOrigin.X / 16, partOrigin.Y / 16, view.Right, view.Bottom);
            }
            tileCount += CheckPart(all, new(allOrigin.X >> 4, allOrigin.Y >> 4), part, view, canBeginElsewhere: isStroke, name);

            Point32 Draw(Rect32 pixels, TileList tiles)
            {
                tiles.Clear();
                Assert.IsTrue(isStroke
                    ? tiler.TryAdd(path, stroke, Matrix3x2F64.Identity, pixels, tiles, out var origin)
                    : tiler.TryAdd(path, rule, Matrix3x2F64.Identity, pixels, tiles, out origin));
                return origin;
            }
        }
        Assert.IsGreaterThan(10_000, tileCount);

        PointF64 Next() => new PointF64(NextNearBorder(random, columns), NextNearBorder(random, rows)) / TileBuilder.UnitsPerPixel;
    }

    // Often at the border of a tile, and up to a unit and a half beside it, else anywhere.
    private static double NextNearBorder(RandomNumbers random, int tiles)
    {
        ReadOnlySpan<double> offsets = [-1.5, -1, -0.7, -0.5, -0.4, -0.1, 0, 0.1, 0.4, 0.5, 0.7, 1, 1.5];
        return random.NextInt(3) == 0
            ? random.Next(0, tiles) * TileBuilder.TileUnits
            : random.NextInt(tiles + 1) * TileBuilder.TileUnits + offsets[random.NextInt(offsets.Length)];
    }

    // Compares all tiles in a view, which is given in tiles, with the ones of a larger view. Returns how many have edges.
    private static int CheckPart(TileList all, Point32 allOrigin, TileList part, Rect32 view, bool canBeginElsewhere, string name)
    {
        var (expected, actual) = (GetTiles(all, allOrigin, view), GetTiles(part, view.TopLeft, view));
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], actual[i], $"Tile {i % view.Width}, {i / view.Width}. {name}");
        }
        return part.Tiles.Count;

        string[] GetTiles(TileList tiles, Point32 origin, Rect32 view)
        {
            var result = new string[view.Width * view.Height];
            foreach (var span in tiles.Spans.AsSpan())
            {
                for (var i = 0; i < span.Width; i++)
                {
                    Set(span.Column + i, span.Row, "covered");
                }
            }
            foreach (var tile in tiles.Tiles.AsSpan())
            {
                var edges = tiles.Edges.AsSpan().Slice(tile.FirstEdge, tile.EdgeCount).ToArray();
                Set(tile.Column, tile.Row, $"winding {tile.Winding}, {tile.Flags}, box {tile.Box.Value:X4}, edges {(canBeginElsewhere ? GetSortedEdges(edges) : string.Join(' ', edges.Select(GetEdge)))}");
            }
            return result;

            static string GetEdge(TileEdge edge) => $"{edge.X0},{edge.Y0}-{edge.X1},{edge.Y1}";

            // The edges of an outline that begins elsewhere have another order, and those along the left side have the same starts and ends in other pairs.
            static string GetSortedEdges(TileEdge[] edges)
            {
                var atLeft = edges.Where(edge => edge.X0 == 0 && edge.X1 == 0).ToArray();
                var heights = atLeft.Select(edge => (Y: edge.Y0, Change: 1)).Concat(atLeft.Select(edge => (Y: edge.Y1, Change: -1)))
                    .GroupBy(end => end.Y, end => end.Change).Where(ends => ends.Sum() != 0).OrderBy(ends => ends.Key).Select(ends => $"{ends.Key}:{ends.Sum()}");
                return string.Join(' ', edges.Where(edge => edge.X0 != 0 || edge.X1 != 0).Select(GetEdge).Order(StringComparer.Ordinal).Concat(heights));
            }

            void Set(int column, int row, string tile)
            {
                (column, row) = (column + origin.X - view.Left, row + origin.Y - view.Top);
                if (column >= 0 && row >= 0 && column < view.Width && row < view.Height)
                {
                    result[row * view.Width + column] = tile;
                }
            }
        }
    }

    [TestMethod]
    [DataRow(1e6)]
    [DataRow(1e9)]
    [DataRow(1e12)]
    [DataRow(1e30)]
    public void LinesToHugePlaces_AreExact(double distance)
    {
        // The reference has ends on the same lines, but nearer ones. Many lines are almost horizontal or vertical.
        const double near = 1e4;
        var random = new RandomNumbers(21);
        var view = new Rect32(-13, 7, 60, 70);
        for (var i = 0; i < 400; i++)
        {
            // One corner in the view, and two that are far away.
            var corner = new PointF64(random.Next(view.Left, view.Right), random.Next(view.Top, view.Bottom));
            var angle = random.NextInt(4) * Math.PI / 2 + random.Next(-1, 1) * (i % 3) switch { 0 => 1e-8, 1 => 0.02, _ => 1 };
            var (first, second) = (Math.SinCos(angle), Math.SinCos(angle + random.Next(0.1, 2)));
            Compare([At(first, distance), At(second, distance), corner], [At(first, near), At(second, near), corner]);

            // A band that goes through the whole view.
            var (left, right, width) = (random.Next(-20, 80), random.Next(-20, 80), random.Next(0.5, 30));
            var middle = (left + right) * 0.5;
            var change = (right - left) * 0.5 * (near / distance);
            PointF64[] far = [new(-distance, left), new(distance, right), new(distance, right + width), new(-distance, left + width)];
            PointF64[] reference = [new(-near, middle - change), new(near, middle + change), new(near, middle + change + width), new(-near, middle - change + width)];
            Compare(far, reference);
            Compare(Array.ConvertAll(far, Turn), Array.ConvertAll(reference, Turn));

            PointF64 At((double Sin, double Cos) direction, double length) => new(corner.X + direction.Cos * length, corner.Y + direction.Sin * length);

            static PointF64 Turn(PointF64 point) => new(point.Y, point.X);

            void Compare(PointF64[] points, PointF64[] nearPoints)
            {
                var expected = DrawReference(new PathBuilder().AddPolygon(nearPoints).Build(), FillRule.NonZero, Matrix3x2F64.Identity, view);
                Check(Draw(new PathBuilder().AddPolygon(points).Build(), FillRule.NonZero, Matrix3x2F64.Identity, view), expected, $"Path {i}: {string.Join(' ', points)}", AreaError);
            }
        }
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void ClippedTriangles_OnTileBorders_AreExact(FillRule rule)
    {
        var random = new RandomNumbers(12);
        var view = new Rect32(0, 0, 48, 48);
        // The first edge leaves the first tile to the right, but has no area of its own.
        var triangle = new PathBuilder().AddPolygon(new(0.5, 16), new(32.5, 16), new(32, 64)).Build();
        CheckExact(triangle, rule, Matrix3x2F64.Identity, "Horizontal edge", view: view);
        for (var i = 0; i < 250; i++)
        {
            var a = Next();
            var b = Next();
            var c = Next();
            var path = new PathBuilder().MoveTo(a).LineTo(b).LineTo(c).Build();
            var matrix = i % 2 == 0 ? Matrix3x2F64.Identity : new Matrix3x2F64(-1, 0, 0, 1, 48, 0);
            CheckExact(path, rule, matrix, $"{a}, {b}, {c}", view: view);
        }

        PointF64 Next() => new(Coordinate(), Coordinate());
        double Coordinate() => (random.NextInt(6) - 1) * 16 + (random.NextInt(3) == 0 ? 0.5 : 0);
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void ManyEqualContours_BetweenSamples(FillRule rule)
    {
        var builder = new PathBuilder();
        for (var i = 0; i < 64; i++)
        {
            builder.AddRect(new(0, 0, 1.0 / 64, 5));
        }
        CheckExact(builder.Build(), rule, Matrix3x2F64.Identity, "Strip", SampleError, new(0, 0, 2, 5));
    }

    [TestMethod]
    public void Origin_FollowsThePath()
    {
        // Moved by whole pixels, the tiles are the same, so that a renderer can keep them.
        var path = CreateEllipse(new(20.3, 10.2), 18, 9);
        _tiles.Clear();
        Assert.IsTrue(_tiler.TryAdd(path, FillRule.NonZero, Matrix3x2F64.Identity, s_view, _tiles, out var origin));
        Assert.AreEqual(new Point32(2, 1), origin);
        var expected = (_tiles.Tiles.ToArray(), _tiles.Spans.ToArray(), _tiles.Edges.ToArray());

        _tiles.Clear();
        Assert.IsTrue(_tiler.TryAdd(path, FillRule.NonZero, Matrix3x2F64.CreateTranslation(1000, -3000), new(-10000, -10000, 10000, 10000), _tiles, out origin));
        Assert.AreEqual(new Point32(1002, -2999), origin);
        CollectionAssert.AreEqual(expected.Item1, _tiles.Tiles.ToArray());
        CollectionAssert.AreEqual(expected.Item2, _tiles.Spans.ToArray());
        CollectionAssert.AreEqual(expected.Item3, _tiles.Edges.ToArray());
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void SharedGrid_BeginsAtMultiplesOfATile(FillRule fillRule)
    {
        // The same coverage, wherever the shape and the view begin, also at the left of the first pixel and above it.
        var tiler = new PathTiler(hasSharedGrid: true);
        var random = new RandomNumbers(13);
        for (var i = 0; i < 200; i++)
        {
            int left = random.NextInt(60) - 40, top = random.NextInt(60) - 40;
            var view = new Rect32(left, top, left + 1 + random.NextInt(120), top + 1 + random.NextInt(120));
            var path = i % 2 == 0
                ? CreateEllipse(new(random.Next(-30, 120), random.Next(-30, 120)), random.Next(1, 60), random.Next(1, 60))
                : new PathBuilder().AddPolygon(new(random.Next(-60, 40), random.Next(-60, 40)), new(random.Next(40, 160), random.Next(-60, 40)), new(random.Next(-60, 160), random.Next(40, 160))).Build();
            _tiles.Clear();
            Assert.IsTrue(tiler.TryAdd(path, fillRule, Matrix3x2F64.Identity, view, _tiles, out var origin));
            Assert.AreEqual(new Point32(0, 0), new Point32(origin.X & 15, origin.Y & 15));
            if (_tiles.Tiles.Count + _tiles.Spans.Count > 0)
            {
                Assert.IsTrue(origin.X > left - 16 && origin.Y > top - 16, $"{origin} for {view}");
                CheckTiles(view, origin);
            }
            Check(TileShader.Draw(_tiles, fillRule, origin, view), DrawReference(path, fillRule, Matrix3x2F64.Identity, view), $"Shape {i} in {view}", AreaError);
        }
    }

    [TestMethod]
    public void SharedGrid_GivesACurveTheSameLines()
    {
        // The same as a grid of its own, also if that one has more pixels than somebody sees, as for tiles that are kept.
        var tiler = new PathTiler(hasSharedGrid: true);
        var random = new RandomNumbers(17);
        for (var i = 0; i < 300; i++)
        {
            var size = Math.Pow(10, random.Next(1, 3.5));
            var path = CreateEllipse(new(random.Next(-size, size), random.Next(-size, size)), size * random.Next(0.2, 1), size * random.Next(0.2, 1));
            Stroke? stroke = i % 2 == 0 ? null : new Stroke(random.Next(0.5, 20));
            var pixels = (stroke is null ? path.Bounds : PathTiler.GetStrokeBounds(path.Bounds, stroke.Value, Matrix3x2F64.Identity)).RoundOut();
            var margin = random.NextInt(300);
            if (!Rect32.Intersect(pixels, s_view).IsEmpty)
            {
                var picture = Draw(tiler, s_view);
                Check(picture, Draw(_tiler, s_view), $"Shape {i}", AreaError);
                Check(picture, Draw(_tiler, new(s_view.Left - margin, s_view.Top - margin, s_view.Right + margin, s_view.Bottom + margin)), $"Shape {i}, {margin} pixels more", AreaError);
            }

            CoverageMap Draw(PathTiler tiler, Rect32 view)
            {
                _tiles.Clear();
                Point32 origin;
                Assert.IsTrue(stroke is null
                    ? tiler.TryAdd(path, FillRule.NonZero, Matrix3x2F64.Identity, view, _tiles, out origin)
                    : tiler.TryAdd(path, stroke.Value, Matrix3x2F64.Identity, view, _tiles, out origin));
                return TileShader.Draw(_tiles, FillRule.NonZero, origin, s_view);
            }
        }
    }

    [TestMethod]
    public void SharedGrid_TakesTheLargestViews()
    {
        // One column more than the view has can be too many. At both ends, there are the last pixels that a shape can have.
        var tiler = new PathTiler(hasSharedGrid: true);
        var path = new PathBuilder().AddRect(new(int.MinValue, int.MinValue, int.MaxValue, int.MaxValue)).Build();
        foreach (var (view, isPossible) in new[]
        {
            (Rect32.FromSize(-(1 << 30), -(1 << 30), 20, 20), true),
            (Rect32.FromSize((1 << 30) - 21, (1 << 30) - 21, 20, 20), true),
            (Rect32.FromSize(0, 0, TileBuilder.MaxColumns * 16, 1), true),
            (Rect32.FromSize(1, 0, TileBuilder.MaxColumns * 16, 1), false),
        })
        {
            _tiles.Clear();
            Assert.AreEqual(isPossible, tiler.TryAdd(path, FillRule.NonZero, Matrix3x2F64.Identity, view, _tiles, out var origin), $"{view}");
            if (isPossible)
            {
                Assert.AreEqual(view.TopLeft, new Point32(origin.X + (view.Left & 15), origin.Y + (view.Top & 15)));
                Assert.AreNotEqual(0, _tiles.Spans.Count + _tiles.Tiles.Count);
            }
        }
    }

    [TestMethod]
    public void Strokes_AreExact()
    {
        var random = new RandomNumbers(6);
        for (var i = 0; i < 100; i++)
        {
            // A line has no overlaps, and an ellipse only where its stroke is wider than its bend.
            var center = new PointF64(random.Next(0, 160), random.Next(0, 128));
            var path = i % 2 == 0
                ? new PathBuilder().MoveTo(center).LineTo(new(random.Next(-50, 200), random.Next(-50, 200))).Build()
                : CreateEllipse(center, random.Next(20, 90), random.Next(20, 90));
            var stroke = new Stroke(random.Next(0.5, 8)) { Cap = (LineCap)(i % 3) };
            _tiles.Clear();
            Assert.IsTrue(_tiler.TryAdd(path, stroke, Matrix3x2F64.Identity, s_view, _tiles, out var origin));
            var recorder = new LineRecorder();
            PathStroker.Stroke(path, stroke, Matrix3x2F64.Identity, PathFlattener.DefaultTolerance, ref recorder);
            Check(TileShader.Draw(_tiles, FillRule.NonZero, origin, s_view), recorder.ToRasterizer().Rasterize(s_view, FillRule.NonZero), $"Stroke {i}", AreaError);
        }
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void TilesWithManyEdges_HaveTheirCoverage(FillRule fillRule)
    {
        // A star around the middle of a tile, whose lines are all in it. Its contour does not cross itself.
        var builder = new PathBuilder();
        for (var i = 0; i < 400; i++)
        {
            var (sin, cos) = Math.SinCos(i / 400.0 * Math.Tau);
            var radius = i % 2 == 0 ? 24 : 4;
            var point = new PointF64(40 + cos * radius, 40 + sin * radius);
            _ = i == 0 ? builder.MoveTo(point) : builder.LineTo(point);
        }
        var path = builder.Close().Build();
        CheckExact(path, fillRule, Matrix3x2F64.Identity, "Star", SampleError);
        Assert.IsTrue(_tiles.Tiles.ToArray().Any(tile => (tile.Flags & TileFlags.HasCoverage) != 0));
        Assert.IsTrue(_tiles.Tiles.ToArray().All(tile => tile.EdgeCount <= TileBuilder.MaxEdgesPerTile));
    }

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void Coverage_IsTheSameAsInTheShader(FillRule fillRule)
    {
        var random = new RandomNumbers(7);
        var coverage = new byte[256];
        for (var i = 0; i < 300; i++)
        {
            // Closed contours are not needed: each edge counts for itself.
            var edges = new TileEdge[1 + random.NextInt(30)];
            var step = i % 3 == 0 ? TileBuilder.UnitsPerPixel : 1;
            for (var edge = 0; edge < edges.Length; edge++)
            {
                edges[edge] = new(Next(), Next(), Next(), Next());
            }
            ushort Next() => (ushort)(random.NextInt(32768 / step + 1) * step);

            foreach (var flags in new[] { TileFlags.None, TileFlags.MayOverlap })
            {
                var winding = random.NextInt(5) - 2;
                _tiles.Clear();
                _tiles.Edges.UnsafeSetCount(edges.Length);
                edges.CopyTo(_tiles.Edges.AsSpan());
                TileCoverage.Compute(edges, winding, fillRule, flags, coverage);
                for (var pixel = 0; pixel < 256; pixel++)
                {
                    var expected = TileShader.GetCoverage(_tiles, new(0, 0, winding, flags, 0, edges.Length, TileBox.All), fillRule, pixel % 16, pixel / 16);
                    Assert.AreEqual(expected, coverage[pixel] / 255f, 0.0025f, $"Tile {i}, {flags}, pixel {pixel}");
                }
            }
        }
    }

    [TestMethod]
    public void AnyNumbers_GiveValidTiles()
    {
        var random = new RandomNumbers(8);
        var view = new Rect32(-20, -10, 300, 200);
        for (var i = 0; i < 4000; i++)
        {
            var builder = new PathBuilder().MoveTo(NextPoint());
            for (var verb = random.NextInt(12); verb >= 0; verb--)
            {
                _ = random.NextInt(6) switch
                {
                    0 => builder.MoveTo(NextPoint()),
                    1 => builder.QuadraticTo(NextPoint(), NextPoint()),
                    2 => builder.CubicTo(NextPoint(), NextPoint(), NextPoint()),
                    _ => builder.LineTo(NextPoint()),
                };
            }
            var path = builder.Build();
            var matrix = random.NextInt(3) == 0 ? new Matrix3x2F64(Next(), Next(), Next(), Next(), Next(), Next()) : Matrix3x2F64.Identity;
            _tiles.Clear();
            var isStroke = i % 2 == 0;
            var isAdded = isStroke
                ? _tiler.TryAdd(path, new Stroke(random.Next(0, 20)) { Join = (LineJoin)random.NextInt(3), Cap = (LineCap)random.NextInt(3) }, matrix, view, _tiles, out var origin)
                : _tiler.TryAdd(path, (FillRule)random.NextInt(2), matrix, view, _tiles, out origin);
            Assert.IsTrue(isAdded);
            CheckTiles(view, origin);
        }

        // Mostly numbers that others do not make invisible.
        double Next() => random.NextInt(8) == 0 ? random.NextAny() : random.NextInt(3) == 0 ? random.NextFinite() : random.Next(-100, 400);
        PointF64 NextPoint() => new(Next(), Next());
    }

    [TestMethod]
    public void MatrixThatLosesItsPrecision_StaysInTheTiles()
    {
        // The points are the difference of huge numbers, and can be far from the bounds.
        var random = new RandomNumbers(9);
        var view = new Rect32(0, 0, 200, 200);
        for (var i = 0; i < 1000; i++)
        {
            var scale = Math.ScaleB(1, random.NextInt(70));
            var path = CreatePolygon(random, 6, () => new(1 + random.Next(0, 100) / scale, 1 + random.Next(0, 100) / scale));
            var matrix = new Matrix3x2F64(scale, random.Next(-1, 1) * scale, random.Next(-1, 1) * scale, scale, -scale, -scale);
            _tiles.Clear();
            Assert.IsTrue(_tiler.TryAdd(path, FillRule.NonZero, matrix, view, _tiles, out var origin));
            CheckTiles(view, origin);
        }
    }

    [TestMethod]
    public void NothingToSee_GivesNoTiles()
    {
        foreach (var (path, view) in new[]
        {
            (GeometryPath.Empty, s_view),
            (CreateEllipse(new(10, 10), 5, 5), Rect32.Empty),
            (CreateEllipse(new(10, 10), 5, 5), new Rect32(20, 0, 40, 40)),
            (CreateEllipse(new(double.NaN, 10), 5, 5), s_view),
            (CreateEllipse(new(10, 10), double.PositiveInfinity, 5), s_view),
            (new PathBuilder().MoveTo(new(3, 3)).LineTo(new(60, 3)).Build(), s_view),
        })
        {
            _tiles.Clear();
            Assert.IsTrue(_tiler.TryAdd(path, FillRule.NonZero, Matrix3x2F64.Identity, view, _tiles, out _));
            Assert.AreEqual(0, _tiles.Tiles.Count + _tiles.Spans.Count);
        }
    }

    [TestMethod]
    public void ClosingEdgesThatCancel_LeaveALargeWinding()
    {
        const int unit = TileBuilder.UnitsPerPixel;
        var builder = new TileBuilder();
        builder.Begin(2, 1, isClipped: false);
        PointF64[] rect = [new(32 * unit, 0), new(32 * unit, 16 * unit), new(0, 16 * unit)];
        PointF64[] across = [new(32 * unit, unit)];
        for (var i = 0; i < 1 << 16; i++)
        {
            builder.BeginContour(default);
            builder.AddLines(rect);
            builder.EndContour();

            // There and back at the same height. Its two closing edges in the second tile cancel.
            builder.BeginContour(new(0, unit));
            builder.AddLines(across);
            builder.EndContour();
        }
        builder.BeginContour(new(18 * unit, 2 * unit));
        builder.AddLines([new(20 * unit, 5 * unit), new(22 * unit, 2 * unit)]);
        builder.EndContour();
        Assert.IsTrue(builder.End(FillRule.NonZero, isConvex: false, _tiles));
        var pixels = TileShader.Draw(_tiles, FillRule.NonZero, default, new(0, 0, 32, 16));
        Assert.AreEqual(32 * 16, pixels.Area);
    }

    [TestMethod]
    public void LastBatchOfLines_CanGoOverTheLimit()
    {
        var builder = new TileBuilder();
        var points = new PointF64[4096];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = new(1 + i % 2, 1);
        }
        builder.Begin(1, 1, isClipped: false);
        builder.BeginContour(points[^1]);
        for (var i = 0; i < TileBuilder.MaxEdges; i += points.Length)
        {
            builder.AddLines(points);
        }
        builder.AddLines(points.AsSpan(0, 2));
        builder.EndContour();
        Assert.IsFalse(builder.End(FillRule.NonZero, isConvex: false, _tiles));
        Assert.AreEqual(0, _tiles.Tiles.Count + _tiles.Spans.Count + _tiles.Edges.Count);
    }

    [TestMethod]
    public void TooLarge_IsRefused()
    {
        // A view with too many tiles, and then a path with too many lines. The next one is drawn again.
        var large = new Rect32(-(1 << 29), -(1 << 29), 1 << 29, 1 << 29);
        Assert.IsFalse(_tiler.TryAdd(CreateEllipse(default, 1e8, 1e8), FillRule.NonZero, Matrix3x2F64.Identity, large, _tiles, out _));

        var points = new PointF64[TileBuilder.MaxEdges + 2];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = new(5 + i % 7, 5 + i % 5);
        }
        Assert.IsFalse(_tiler.TryAdd(new PathBuilder().AddPolygon(points).Build(), FillRule.NonZero, Matrix3x2F64.Identity, s_view, _tiles, out _));
        Assert.AreEqual(0, _tiles.Tiles.Count + _tiles.Spans.Count + _tiles.Edges.Count);
        CheckExact(CreateEllipse(new(50, 50), 30, 30), FillRule.NonZero, Matrix3x2F64.Identity, "After it");
    }

    [TestMethod]
    public void SecondTime_AllocatesNothing() => NewThread.Run(() =>
    {
        var paths = new[] { CreateEllipse(new(80, 60), 70, 50), CreatePolygon(new(10), 40, () => new(10, 10)), CreatePolygon(new(11), 60, new RandomNumbers(12) is var random ? () => new(random.Next(-50, 200), random.Next(-50, 200)) : null!) };
        var stroke = new Stroke(5) { Join = LineJoin.Round };
        for (var i = 0; i < 3; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            _tiles.Clear();
            foreach (var path in paths)
            {
                _tiler.TryAdd(path, FillRule.EvenOdd, Matrix3x2F64.Identity, s_view, _tiles, out _);
                _tiler.TryAdd(path, stroke, Matrix3x2F64.Identity, s_view, _tiles, out _);
            }
            if (i > 0)
            {
                Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
            }
        }
    });

    private void CheckTiles(Rect32 view, Point32 origin)
    {
        int columns = (view.Right - origin.X + 15) / 16, rows = (view.Bottom - origin.Y + 15) / 16;
        foreach (var span in _tiles.Spans.AsSpan())
        {
            Assert.IsTrue(span.Width > 0 && span.Column + span.Width <= columns && span.Row < rows, $"{span.Column}, {span.Row}: {span.Width}");
        }
        foreach (var tile in _tiles.Tiles.AsSpan())
        {
            Assert.IsTrue(tile.Column < columns && tile.Row < rows, $"{tile.Column}, {tile.Row}");
            var count = (tile.Flags & TileFlags.HasCoverage) != 0 ? TileCoverage.EdgesPerTile : tile.EdgeCount;
            Assert.IsTrue(count > 0 && tile.FirstEdge >= 0 && tile.FirstEdge + count <= _tiles.Edges.Count);
            if ((tile.Flags & TileFlags.HasCoverage) == 0)
            {
                foreach (var edge in _tiles.Edges.AsSpan().Slice(tile.FirstEdge, count))
                {
                    Assert.IsTrue(edge.X0 <= 32768 && edge.Y0 <= 32768 && edge.X1 <= 32768 && edge.Y1 <= 32768);
                }
            }
        }
    }

    private static GeometryPath CreateEllipse(PointF64 center, double radiusX, double radiusY)
        => new PathBuilder().AddEllipse(new(center.X - radiusX, center.Y - radiusY, center.X + radiusX, center.Y + radiusY)).Build();

    private static GeometryPath CreatePolygon(RandomNumbers random, int count, Func<PointF64> next)
    {
        var builder = new PathBuilder();
        for (var i = 0; i < count; i++)
        {
            if (i == 0 || (i % 5 == 0 && random.NextInt(3) == 0))
            {
                builder.MoveTo(next());
            }
            else
            {
                builder.LineTo(next());
            }
        }
        return builder.Build();
    }

    private void CheckExact(GeometryPath path, FillRule fillRule, in Matrix3x2F64 matrix, string message, double error = AreaError, Rect32? view = null)
        => Check(Draw(path, fillRule, matrix, view ?? s_view), DrawReference(path, fillRule, matrix, view ?? s_view), message, error);

    private static void Check(CoverageMap map, CoverageMap reference, string message, double error)
    {
        var (difference, pixel) = map.FindLargestDifference(reference);
        Assert.IsLessThanOrEqualTo(error, difference, $"{message}: {map[pixel.X, pixel.Y]} instead of {reference[pixel.X, pixel.Y]} at {pixel}");
    }

    private CoverageMap Draw(GeometryPath path, FillRule fillRule, in Matrix3x2F64 matrix, Rect32 view)
    {
        _tiles.Clear();
        Assert.IsTrue(_tiler.TryAdd(path, fillRule, matrix, view, _tiles, out var origin));
        return TileShader.Draw(_tiles, fillRule, origin, view);
    }

    private static CoverageMap DrawReference(GeometryPath path, FillRule fillRule, in Matrix3x2F64 matrix, Rect32 view)
    {
        var recorder = new LineRecorder();
        PathFlattener.Flatten(path, matrix, PathFlattener.DefaultTolerance, ref recorder);
        return recorder.ToRasterizer().Rasterize(view, fillRule);
    }
}
