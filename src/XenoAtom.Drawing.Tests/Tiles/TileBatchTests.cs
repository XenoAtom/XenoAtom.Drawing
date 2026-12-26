using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Tiles;

/// <summary>Compares the tiles of a batch, which has several threads, with the ones that a tiler makes one after the other.</summary>
[TestClass]
public sealed class TileBatchTests
{
    private static readonly Rect32 s_view = new(0, 0, 400, 300);

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(7)]
    public void ManyRuns_GiveTheTilesOfATiler(int helperCount)
    {
        var random = new RandomNumbers(1);
        var paths = Enumerable.Range(0, 100).Select(_ => CreatePath(random)).ToArray();
        var batch = new TileBatch(TileBuilder.MaxEdgesPerTile, helperCount, costPerHelper: 1);
        var tiler = new PathTiler();
        var expected = new TileList();
        for (var run = 0; run < 300; run++)
        {
            // From one shape to hundreds, so that the threads are also late, or have nothing to do.
            var items = new List<(GeometryPath Path, FillRule FillRule, Stroke? Stroke, Matrix3x2F64 Matrix)>();
            for (var i = random.NextInt(run % 3 == 0 ? 300 : 5); i >= 0; i--)
            {
                Stroke? stroke = random.NextInt(3) == 0 ? new Stroke(random.Next(0.5, 10)) { Join = LineJoin.Round } : null;
                items.Add((paths[random.NextInt(paths.Length)], (FillRule)random.NextInt(2), stroke, Matrix3x2F64.CreateScale(random.Next(0.1, 4))));
                Assert.AreEqual(items.Count - 1, batch.Add(items[^1].Path, items[^1].FillRule, stroke, items[^1].Matrix, s_view));
            }
            batch.Run();
            Assert.AreEqual(items.Count, batch.Count);
            for (var i = 0; i < items.Count; i++)
            {
                expected.Clear();
                var (path, fillRule, stroke, matrix) = items[i];
                _ = stroke is null ? tiler.TryAdd(path, fillRule, matrix, s_view, expected, out var origin) : tiler.TryAdd(path, stroke.Value, matrix, s_view, expected, out origin);
                Check(expected, origin, batch.GetResult(i));
            }
            batch.Clear();
        }
    }

    [TestMethod]
    public void SharedGrid_IsTheOneOfATiler()
    {
        var random = new RandomNumbers(5);
        var (batch, tiler, expected) = (new TileBatch(TileBuilder.MaxEdgesPerTile, 3, costPerHelper: 1, hasSharedGrid: true), new PathTiler(hasSharedGrid: true), new TileList());
        var items = Enumerable.Range(0, 100).Select(_ => (Path: CreatePath(random), Matrix: Matrix3x2F64.CreateTranslation(random.Next(-50, 300), random.Next(-50, 200)))).ToArray();
        foreach (var (path, matrix) in items)
        {
            batch.Add(path, FillRule.NonZero, null, matrix, s_view);
        }
        batch.Run();
        for (var i = 0; i < items.Length; i++)
        {
            expected.Clear();
            Assert.IsTrue(tiler.TryAdd(items[i].Path, FillRule.NonZero, items[i].Matrix, s_view, expected, out var origin));
            Check(expected, origin, batch.GetResult(i));
        }
    }

    [TestMethod]
    public void KeptPixels_HaveTheSameTiles()
    {
        // Some rows, or a part of one row: the tiles in there with their edges, bit by bit, and the spans that touch it. The last two are some columns
        // of several rows, where others beside them can be kept too.
        var random = new RandomNumbers(6);
        var (batch, all) = (new TileBatch(TileBuilder.MaxEdgesPerTile, 3, costPerHelper: 1, hasSharedGrid: true), new TileBatch(TileBuilder.MaxEdgesPerTile, 0, costPerHelper: 1, hasSharedGrid: true));
        for (var i = 0; i < 60; i++)
        {
            var path = CreatePath(random);
            var matrix = Matrix3x2F64.CreateScale(random.Next(0.5, 4)) * Matrix3x2F64.CreateTranslation(random.Next(-100, 300), random.Next(-100, 200));
            batch.Add(path, FillRule.NonZero, null, matrix, s_view);
            all.Add(path, FillRule.NonZero, null, matrix, s_view);
        }
        all.Run();
        foreach (var pixels in (Rect32[])[s_view, new(0, 0, 400, 16), new(0, 16, 400, 160), new(0, 160, 400, 300), new(64, 80, 128, 96), new(384, 288, 400, 300), new(0, 0, 208, 300), new(208, 160, 304, 240)])
        {
            batch.Run(keptPixels: pixels);
            var hasOthers = pixels is { Width: < 400, Height: > 16 };
            var (tileCount, spanCount) = (0, 0);
            for (var i = 0; i < all.Count; i++)
            {
                TileBatchResult expected = all.GetResult(i), result = batch.GetResult(i);
                Assert.AreEqual(expected.Origin, result.Origin);
                int index = 0, spanIndex = 0;
                foreach (var tile in expected.Tiles)
                {
                    if (!Touches(tile.Column, tile.Row, 1))
                    {
                        continue;
                    }
                    while (hasOthers && (result.Tiles[index].Column, result.Tiles[index].Row) != (tile.Column, tile.Row))
                    {
                        index++;
                    }
                    var kept = result.Tiles[index++];
                    Assert.AreEqual((tile.Column, tile.Row, tile.Winding, tile.Flags, tile.EdgeCount, tile.Box), (kept.Column, kept.Row, kept.Winding, kept.Flags, kept.EdgeCount, kept.Box));
                    Assert.IsTrue(expected.Edges.Slice(tile.FirstEdge - expected.FirstEdge, tile.EdgeCount).SequenceEqual(result.Edges.Slice(kept.FirstEdge - result.FirstEdge, kept.EdgeCount)));
                }
                foreach (var span in expected.Spans)
                {
                    if (Touches(span.Column, span.Row, span.Width))
                    {
                        while (hasOthers && !span.Equals(result.Spans[spanIndex]))
                        {
                            spanIndex++;
                        }
                        Assert.AreEqual(span, result.Spans[spanIndex++]);
                    }
                }
                if (!hasOthers)
                {
                    Assert.AreEqual((index, spanIndex), (result.Tiles.Length, result.Spans.Length));
                }
                (tileCount, spanCount) = (tileCount + index, spanCount + spanIndex);

                bool Touches(int column, int row, int width)
                {
                    var origin = all.GetResult(i).Origin;
                    return !Rect32.Intersect(pixels, Rect32.FromSize(origin.X + column * 16, origin.Y + row * 16, width * 16, 16)).IsEmpty;
                }
            }
            Assert.AreNotEqual(0, tileCount + spanCount);
        }
    }

    [TestMethod]
    public void Shapes_HaveTheTilesOfTheirPaths()
    {
        var recorder = new PictureRecorder();
        var color = Color.FromLinear(0, 0, 0);
        var dashes = new Stroke(3) { Dashes = [7, 4] };
        recorder.StrokeLine(new(10, 20), new(200, 90), dashes, color);
        recorder.FillRect(new(10, 20, 200, 90), color);
        recorder.StrokeRect(new(10, 20, 200, 90), dashes, color);
        recorder.FillEllipse(new(10, 20, 200, 90), color);
        recorder.StrokeRoundedRect(new(new RectF64(10, 20, 200, 90), 12), dashes, color);
        recorder.FillRoundedRect(new(new RectF64(10, 20, 200, 90), new SizeF64(3, 4), new SizeF64(5, 6), new SizeF64(7, 8), new SizeF64(9, 10)), color);
        recorder.StrokeEllipse(new(10, 20, 200, 90), dashes, color);
        var ellipse = new RectF64(10, 20, 200, 90);
        PathBuilder[] paths =
        [
            new PathBuilder().MoveTo(new(10, 20)).LineTo(new(200, 90)), new PathBuilder().AddRect(ellipse), new PathBuilder().AddRect(ellipse), new PathBuilder().AddEllipse(ellipse),
            new PathBuilder().AddRoundedRect(new(ellipse, 12)), new PathBuilder().AddRoundedRect(new(ellipse, new SizeF64(3, 4), new SizeF64(5, 6), new SizeF64(7, 8), new SizeF64(9, 10))),
            new PathBuilder().AddEllipse(ellipse),
        ];
        var matrix = Matrix3x2F64.CreateRotation(0.1);
        var batch = new TileBatch();
        foreach (ref readonly var command in recorder.Content.Commands)
        {
            batch.Add(recorder.Content, command, matrix, s_view);
        }

        // The batch has all that it needs.
        recorder.Clear();
        batch.Run();
        Assert.AreEqual(paths.Length, batch.Count);
        for (var i = 0; i < paths.Length; i++)
        {
            var expected = new TileList();
            var path = paths[i].Build();
            _ = i is 0 or 2 or 4 or 6 ? new PathTiler().TryAdd(path, dashes, matrix, s_view, expected, out var origin) : new PathTiler().TryAdd(path, FillRule.NonZero, matrix, s_view, expected, out origin);
            Assert.AreNotEqual(0, expected.Edges.Count);
            Check(expected, origin, batch.GetResult(i));
        }
    }

    [TestMethod]
    public void Glyphs_HaveTheTilesOfTheirOutlines()
    {
        var random = new RandomNumbers(4);
        var font = new InventedFont();
        var paths = new GeometryPath[50];
        for (var i = 0; i < paths.Length; i++)
        {
            paths[i] = CreatePath(random);
            font.Add((uint)i, paths[i]);
        }

        // The font has 1000 units and points up. In the view of the second half, a part of the glyph is outside. No curve needs more than 16
        // equal steps at this size. A longer one has other lines if a control point is outside of the view, which only the tiler of a path knows.
        var matrix = Matrix3x2F64.CreateScale(360, -360) * Matrix3x2F64.CreateTranslation(20.25, 30.5);
        var pathMatrix = Matrix3x2F64.CreateScale(0.36) * Matrix3x2F64.CreateTranslation(20.25, 30.5);
        var batch = new TileBatch();
        for (var i = 0; i < 2 * paths.Length; i++)
        {
            batch.Add(font, (uint)(i % paths.Length), matrix, GetView(i));
        }
        batch.Add(font, 1000, matrix, s_view); // The font does not have it
        batch.Run();
        for (var i = 0; i < 2 * paths.Length; i++)
        {
            var expected = new TileList();
            Assert.IsTrue(new PathTiler().TryAdd(paths[i % paths.Length], FillRule.NonZero, pathMatrix, GetView(i), expected, out var origin));
            CheckNearlySame(expected, origin, batch.GetResult(i));
        }
        Assert.AreEqual(0, batch.GetResult(2 * paths.Length).Tiles.Length);

        Rect32 GetView(int i) => Rect32.Intersect(pathMatrix.TransformBounds(paths[i % paths.Length].Bounds).RoundOut(), i < paths.Length ? s_view : new(40, 50, 90, 80));
    }

    [TestMethod]
    public void FittedGlyphs_HaveTheTilesOfTheirNewOutlines()
    {
        var font = new InventedFont { Heights = (536, 714) };
        font.Add(1, new PathBuilder().AddRect(new(100, 0, 300, 536)).Build());
        font.Add(2, new PathBuilder().AddRect(new(100, 200, 300, 300)).Build()); // A dash stays where it is
        var matrix = Matrix3x2F64.CreateScale(12) * Matrix3x2F64.CreateTranslation(3.25, 20);

        // An x of 6.4 pixels gets 7.
        (uint Glyph, bool IsFitted, RectF64 Place)[] glyphs =
        [
            (1, true, new(4.45, 13, 6.85, 20)), (1, false, new(4.45, 20 - 6.432, 6.85, 20)), (2, true, new(4.45, 20 - 3.6, 6.85, 20 - 2.4)),
        ];
        var batch = new TileBatch();
        foreach (var (glyph, isFitted, place) in glyphs)
        {
            batch.Add(font, glyph, matrix, place.RoundOut(), isFitted);
        }
        batch.Run();
        for (var i = 0; i < glyphs.Length; i++)
        {
            var (expected, place) = (new TileList(), glyphs[i].Place);

            // The space of the font points up, so its rectangle starts at the baseline.
            var path = new PathBuilder().AddPolygon(place.BottomLeft, place.BottomRight, place.TopRight, place.TopLeft).Build();
            Assert.IsTrue(new PathTiler().TryAdd(path, FillRule.NonZero, Matrix3x2F64.Identity, place.RoundOut(), expected, out var origin));
            CheckNearlySame(expected, origin, batch.GetResult(i));
        }
    }

    [TestMethod]
    public void ShapesAfterTheLimit_AreLeftOut()
    {
        var path = CreatePath(new(1));
        var batch = new TileBatch(TileBuilder.MaxEdgesPerTile, 0, 1);
        Add();
        batch.Run(maxEdges: 1000);
        var count = 0;
        while (count < batch.Count && !batch.GetResult(count).IsLeftOut)
        {
            count++;
        }
        var edges = batch.GetResult(0).Edges.Length;
        Assert.AreEqual(1000 / edges + 1, count);
        for (var i = count; i < batch.Count; i++)
        {
            Assert.IsTrue(batch.GetResult(i).IsLeftOut);
            Assert.AreEqual(0, batch.GetResult(i).Tiles.Length);
        }

        // The next run has its own limit.
        batch.Clear();
        Add();
        batch.Run();
        Assert.IsFalse(batch.GetResult(batch.Count - 1).IsLeftOut);

        void Add()
        {
            for (var i = 0; i < 100; i++)
            {
                batch.Add(path, FillRule.NonZero, null, Matrix3x2F64.Identity, s_view);
            }
        }
    }

    [TestMethod]
    public void Helpers_LeaveOutTheSameShapesAtTheLimit()
    {
        // The first chunk takes much longer than the others. The later ones can finish first.
        var line = new PathBuilder().MoveTo(new(1, 1)).LineTo(new(390, 1)).Build();
        var stroke = new Stroke(1) { Dashes = [0.02, 0.02] };
        var triangle = new PathBuilder().AddPolygon(new(1, 1), new(6, 8), new(1, 9)).Build();
        var tiler = new PathTiler();
        var tiles = new TileList();
        tiler.TryAdd(line, stroke, Matrix3x2F64.Identity, s_view, tiles, out _);
        var first = tiles.Edges.Count;
        tiles.Clear();
        tiler.TryAdd(triangle, FillRule.NonZero, Matrix3x2F64.Identity, s_view, tiles, out var origin);
        var batch = new TileBatch(TileBuilder.MaxEdgesPerTile, 4, costPerHelper: 1);
        for (var run = 0; run < 10; run++)
        {
            batch.Add(line, FillRule.NonZero, stroke, Matrix3x2F64.Identity, s_view);
            for (var i = 0; i < 100; i++)
            {
                batch.Add(triangle, FillRule.NonZero, null, Matrix3x2F64.Identity, s_view);
            }
            var kept = run % 8;
            batch.Run(maxEdges: first + kept * tiles.Edges.Count);
            Assert.AreEqual(first, batch.GetResult(0).Edges.Length);
            for (var i = 1; i <= kept; i++)
            {
                Check(tiles, origin, batch.GetResult(i));
            }
            for (var i = kept + 1; i < batch.Count; i++)
            {
                Assert.IsTrue(batch.GetResult(i).IsLeftOut, $"Shape {i}");
                Assert.IsTrue(batch.GetResult(i).Edges.IsEmpty);
            }
            batch.Clear();
        }
    }

    [TestMethod]
    public void EmptyBatch_DoesNothing()
    {
        var batch = new TileBatch();
        batch.Run();
        Assert.AreEqual(0, batch.Count);
    }

    [TestMethod]
    public void Runs_AllocateNothingInAnyThread()
    {
        var random = new RandomNumbers(1);
        var paths = Enumerable.Range(0, 200).Select(_ => CreatePath(random)).ToArray();
        var stroke = new Stroke(3);
        var batch = new TileBatch(TileBuilder.MaxEdgesPerTile, 3, 1);

        // Which thread does what is different in each run, so the lists need some time until they are large enough. The rest of the process
        // allocates a little about every 100 ms, so a round has to be much shorter, also without SIMD.
        var least = long.MaxValue;
        for (var round = 0; round < 500 && least > 0; round++)
        {
            var start = GC.GetTotalAllocatedBytes(precise: true);
            for (var i = 0; i < 2; i++)
            {
                foreach (var path in paths)
                {
                    batch.Add(path, FillRule.NonZero, null, Matrix3x2F64.Identity, s_view);
                    batch.Add(path, FillRule.NonZero, stroke, Matrix3x2F64.Identity, s_view);
                }
                batch.Run();
                batch.Clear();
            }
            least = Math.Min(least, GC.GetTotalAllocatedBytes(precise: true) - start);
        }
        Assert.AreEqual(0, least);
    }

    // Another way to the same points can round them to the next step.
    private static void CheckNearlySame(TileList expected, Point32 origin, TileBatchResult result)
    {
        Assert.AreEqual(origin, result.Origin);
        Assert.AreEqual(expected.Tiles.Count, result.Tiles.Length);
        Assert.AreEqual(expected.Spans.Count, result.Spans.Length);
        Assert.AreEqual(expected.Edges.Count, result.Edges.Length);
        for (var i = 0; i < result.Edges.Length; i++)
        {
            var (edge, other) = (result.Edges[i], expected.Edges[i]);
            Assert.IsLessThanOrEqualTo(1, Math.Max(Math.Abs(edge.X0 - other.X0), Math.Abs(edge.Y0 - other.Y0)));
            Assert.IsLessThanOrEqualTo(1, Math.Max(Math.Abs(edge.X1 - other.X1), Math.Abs(edge.Y1 - other.Y1)));
        }
    }

    private static void Check(TileList expected, Point32 origin, TileBatchResult result)
    {
        Assert.IsFalse(result.IsLeftOut);
        Assert.AreEqual(expected.Tiles.Count, result.Tiles.Length);
        if (expected.Tiles.Count + expected.Spans.Count > 0)
        {
            Assert.AreEqual(origin, result.Origin);
        }
        for (var i = 0; i < result.Tiles.Length; i++)
        {
            var (tile, other) = (result.Tiles[i], expected.Tiles[i]);
            Assert.AreEqual((other.Column, other.Row, other.Winding, other.Flags, other.EdgeCount, other.Box.Value), (tile.Column, tile.Row, tile.Winding, tile.Flags, tile.EdgeCount, tile.Box.Value));
            Assert.AreEqual(other.FirstEdge, tile.FirstEdge - result.FirstEdge);
        }
        Assert.IsTrue(MemoryMarshal.AsBytes(expected.Spans.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(result.Spans)));
        Assert.IsTrue(MemoryMarshal.AsBytes(expected.Edges.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(result.Edges)));
    }

    private static GeometryPath CreatePath(RandomNumbers random)
    {
        var builder = new PathBuilder().MoveTo(Next());
        for (var i = random.NextInt(12); i >= 0; i--)
        {
            builder.QuadraticTo(Next(), Next());
        }
        return builder.Close().Build();

        PointF64 Next() => new(random.Next(0, 100), random.Next(0, 100));
    }
}
