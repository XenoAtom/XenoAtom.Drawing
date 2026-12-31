using XenoAtom.Drawing.Testing;
namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests which tiles are kept, and that they are the right ones. No GPU is needed.</summary>
[TestClass]
[TestCategory("Part4")]
public sealed class TileCacheTests
{
    private static readonly Rect32 s_view = new(0, 0, 1000, 800);
    private static readonly Matrix3x2F64 s_scale = Matrix3x2F64.CreateScale(1.5);
    private static readonly Matrix3x2F64 s_small = Matrix3x2F64.CreateScale(60);

    private readonly TileCache _cache = new(new TileBatch());

    // What the GPU has.
    private readonly List<TileEdge> _edges = [];

    [TestMethod]
    public void MovedByWholePixels_HasTheSameTiles()
    {
        var path = CreatePath(1);
        // The cache rounds a place to 1/4096 of a pixel. This one stays, so the tiles are those that a tiler makes there.
        var matrix = new Matrix3x2F64(1.5, 0.25, -0.25, 1.5, 100.3125, 50.6875);
        var first = Draw(path, matrix, out _);
        Assert.AreEqual(1, _cache.Count);
        var second = Draw(path, matrix * Matrix3x2F64.CreateTranslation(37, -12), out var place);
        Assert.AreEqual(1, _cache.Count);
        Assert.AreEqual(first, second);

        // It is where it is without a cache.
        var tiles = new TileList();
        Assert.IsTrue(new PathTiler().TryAdd(path, FillRule.NonZero, matrix * Matrix3x2F64.CreateTranslation(37, -12), s_view, tiles, out var origin));
        Assert.AreEqual(origin, place);
        Assert.HasCount(tiles.Edges.Count, _edges);
        for (var i = 0; i < tiles.Edges.Count; i++)
        {
            Assert.IsLessThanOrEqualTo(1, Math.Abs(tiles.Edges[i].X0 - _edges[i].X0));
            Assert.IsLessThanOrEqualTo(1, Math.Abs(tiles.Edges[i].Y0 - _edges[i].Y0));
        }
    }

    [TestMethod]
    public void RoundingErrorsOfAPlace_ChangeNothing()
    {
        var path = CreatePath(1);
        Draw(path, Matrix3x2F64.CreateTranslation(0.3, 7), out _);
        Draw(path, Matrix3x2F64.CreateTranslation(0.1 + 0.2, 7), out _);
        Draw(path, Matrix3x2F64.CreateTranslation(100.3, 7 - 1e-9), out _);
        Assert.AreEqual(1, _cache.Count);
    }

    [TestMethod]
    public void EverythingElse_NeedsOtherTiles()
    {
        var path = CreatePath(1);
        var count = 0;
        Check(path, Matrix3x2F64.Identity);
        Check(path, Matrix3x2F64.CreateTranslation(0.5, 0));
        Check(path, Matrix3x2F64.CreateTranslation(0, 0.5));
        Check(path, Matrix3x2F64.CreateScale(1.001));
        Check(path, Matrix3x2F64.CreateRotation(0.001));
        Check(CreatePath(2), Matrix3x2F64.Identity);
        Check(path, Matrix3x2F64.Identity, FillRule.EvenOdd);
        Check(path, Matrix3x2F64.Identity, stroke: new Stroke(1));
        Check(path, Matrix3x2F64.Identity, stroke: new Stroke(2));
        Check(path, Matrix3x2F64.Identity, stroke: new Stroke(2) { Dashes = [1, 2] });

        // All of them are still there.
        Draw(path, Matrix3x2F64.Identity, out _);
        Draw(path, Matrix3x2F64.Identity, out _, stroke: new Stroke(2) { Dashes = [1, 2] });
        Assert.AreEqual(count, _cache.Count);

        void Check(GeometryPath path, in Matrix3x2F64 matrix, FillRule fillRule = FillRule.NonZero, Stroke? stroke = null)
        {
            Draw(path, matrix, out _, fillRule, stroke);
            Assert.AreEqual(++count, _cache.Count);
        }
    }

    [TestMethod]
    public void SameBounds_DoNotMakeTheSameShape()
    {
        var recorder = new PictureRecorder();
        var bounds = new RectF64(10, 10, 110, 110);
        var stroke = new Stroke(2) { Dashes = [4, 6] };
        recorder.StrokeRect(bounds, stroke, Colors.White);
        recorder.StrokeEllipse(bounds, stroke, Colors.White);
        recorder.StrokeRoundedRect(new(bounds, 1, 2, 3, 4), stroke, Colors.White);
        recorder.StrokeRoundedRect(new(bounds, 1, 2, 3, 5), stroke, Colors.White);
        recorder.StrokeRect(bounds, stroke with { DashOffset = 1 }, Colors.White);
        recorder.StrokeRect(bounds, stroke with { Dashes = [4, 6] }, Colors.Red);

        var frame = new FrameBuilder(_cache);
        for (var i = 0; i < 2; i++)
        {
            _cache.BeginFrame();
            frame.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            Assert.AreEqual(5, _cache.Count);
            Assert.AreEqual(6, frame.Draws.Count);
            _cache.OnUploaded();
        }
    }

    [TestMethod]
    public void LargePath_HasTilesAroundTheView()
    {
        var path = new PathBuilder().AddEllipse(new(0, 0, 20_000, 20_000)).Build();
        Draw(path, Matrix3x2F64.CreateTranslation(-2000, -2000), out _);
        Assert.IsLessThan(2000, _edges.Count);

        // A small move finds them, a large one does not.
        Draw(path, Matrix3x2F64.CreateTranslation(-2100, -1900), out _);
        Assert.AreEqual(1, _cache.Count);
        Draw(path, Matrix3x2F64.CreateTranslation(-3000, -2000), out _);
        Assert.AreEqual(2, _cache.Count);
    }

    [TestMethod]
    [DataRow(LineCap.Butt)]
    [DataRow(LineCap.Round)]
    public void NewDashedPath_InTwoClipsHasOneJob(LineCap cap)
    {
        var path = new PathBuilder().MoveTo(new(0, 40)).LineTo(new(5000, 40)).Build();
        var stroke = new Stroke(2) { Cap = cap, Dashes = [10, 5] };
        _cache.BeginFrame();
        foreach (var clip in new Rect32[] { s_view, new(40, 0, 800, 200) })
        {
            _cache.GetTiles(path, FillRule.NonZero, stroke, new TilePlacement(path.Bounds, stroke, Matrix3x2F64.Identity, clip));
        }
        Assert.AreEqual(1, _cache.Count);
    }

    [TestMethod]
    public void ThePathMatrix_ChangesTheDashCountButThePenMatrixDoesNot()
    {
        var path = new PathBuilder().MoveTo(new(0, 1)).LineTo(new(1, 1)).LineTo(new(1, 2)).Build();
        var stroke = new Stroke(1) { Dashes = [0.001, 0.001] };
        var scale = Matrix3x2F64.CreateScale(500, 1);
        foreach (var stretchPath in new[] { false, true })
        {
            var recorder = new PictureRecorder();
            recorder.Stroke(path, stretchPath ? scale : Matrix3x2F64.Identity, stroke, Colors.White, stretchPath ? Matrix3x2F64.Identity : scale);
            var frame = new FrameBuilder(_cache);
            _cache.BeginFrame();
            frame.Build(recorder.Finish().Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            Assert.AreEqual(stretchPath ? RenderLimitKinds.Paths : RenderLimitKinds.None, frame.GetResult().ReducedBy);
            _cache.OnUploaded();
        }
    }

    [TestMethod]
    public void DashedPath_KeepsItsTilesOnASmallMove()
    {
        var path = new PathBuilder().MoveTo(new(0, 40)).LineTo(new(5000, 40)).Build();
        var stroke = new Stroke(2) { Dashes = [5, 5] };
        foreach (var x in new[] { -200, -206, -194, -200 })
        {
            Draw(path, Matrix3x2F64.CreateTranslation(x, 0), out _, stroke: stroke);
            Assert.AreEqual(1, _cache.Count);
        }
    }

    [TestMethod]
    public void DashesAtTheLimit_ChangeOnAMoveInEitherDirection()
    {
        var builder = new PathBuilder().MoveTo(new(0, 8)).LineTo(new(1004, 8));
        for (var i = 0; i < 400; i++)
        {
            builder.LineTo(new(1004, i % 2 == 0 ? 790 : 8));
        }
        var path = builder.LineTo(new(5000, 8)).Build();
        var stroke = new Stroke(2) { Join = LineJoin.Bevel, Dashes = [1, 1] };
        foreach (var x in new[] { 0, -8, 0, -8 })
        {
            _cache.BeginFrame();
            var placement = new TilePlacement(path.Bounds, stroke, Matrix3x2F64.CreateTranslation(x, 0), s_view);
            Assert.AreEqual(x == -8, GetTiles(path, FillRule.NonZero, stroke, placement).HasTooManyDashes, $"Move by {x}");
            _cache.OnUploaded();
        }
    }

    [TestMethod]
    public void PartOfALargePath_HasThePixelsOfTheWhole()
    {
        // What is visible first decides for which part there are tiles. It must not change their coverage.
        var random = new RandomNumbers(3);
        var parts = 0;
        for (var i = 0; i < 40; i++)
        {
            var path = CreatePath(i);
            var matrix = Matrix3x2F64.CreateScale(random.Next(5, 12)) * Matrix3x2F64.CreateRotation(random.Next(0, 6)) * Matrix3x2F64.CreateTranslation(random.Next(-500, 500), random.Next(-500, 500));
            var whole = new TilePlacement(path.Bounds, null, matrix, new(-10_000, -10_000, 10_000, 10_000));
            Assert.AreEqual(whole.Bounds, whole.GetRegion(isKept: true));
            var expected = GetCoverage(whole, whole.Bounds);
            var bounds = whole.Bounds.Offset(new(whole.X, whole.Y));
            for (var j = 0; j < 10; j++)
            {
                var (left, top) = (bounds.Left + random.NextInt(bounds.Width), bounds.Top + random.NextInt(bounds.Height));
                var part = new TilePlacement(path.Bounds, null, matrix, Rect32.FromSize(left, top, 20 + random.NextInt(300), 20 + random.NextInt(300)));
                Assert.IsTrue(part.GetRegion(isKept: true).Contains(part.Visible));
                parts += part.GetRegion(isKept: true) == part.Bounds ? 0 : 1;
                var actual = GetCoverage(part, part.Visible);
                for (var y = 0; y < part.Visible.Height; y++)
                {
                    for (var x = 0; x < part.Visible.Width; x++)
                    {
                        var (column, row) = (x + part.Visible.Left - whole.Bounds.Left, y + part.Visible.Top - whole.Bounds.Top);
                        Assert.AreEqual(expected[row * whole.Bounds.Width + column], actual[y * part.Visible.Width + x], $"Path {i}, part {part.Visible}, pixel {x}, {y}");
                    }
                }
            }

            // The coverage of some pixels, from the tiles that the cache would make.
            byte[] GetCoverage(in TilePlacement placement, Rect32 pixels)
            {
                var tiles = new TileList();
                Assert.IsTrue(new PathTiler(int.MaxValue).TryAdd(path, FillRule.NonZero, placement.Matrix, placement.GetRegion(isKept: true), tiles, out var origin));
                var result = new byte[pixels.Width * pixels.Height];
                var coverage = new byte[TileBuilder.TileSize * TileBuilder.TileSize];
                foreach (var tile in tiles.Tiles)
                {
                    TileCoverage.Compute(tiles.Edges.AsSpan().Slice(tile.FirstEdge, tile.EdgeCount), tile.Winding, FillRule.NonZero, tile.Flags, coverage);
                    Copy(tile.Column, tile.Row);
                }
                coverage.AsSpan().Fill(byte.MaxValue);
                foreach (var span in tiles.Spans)
                {
                    for (var k = 0; k < span.Width; k++)
                    {
                        Copy(span.Column + k, span.Row);
                    }
                }
                return result;

                void Copy(int column, int row)
                {
                    var tile = Rect32.FromSize(origin.X + column * TileBuilder.TileSize, origin.Y + row * TileBuilder.TileSize, TileBuilder.TileSize, TileBuilder.TileSize);
                    var visible = Rect32.Intersect(tile, pixels);
                    for (var y = visible.Top; y < visible.Bottom; y++)
                    {
                        coverage.AsSpan((y - tile.Top) * TileBuilder.TileSize + visible.Left - tile.Left, visible.Width).CopyTo(result.AsSpan((y - pixels.Top) * pixels.Width + visible.Left - pixels.Left));
                    }
                }
            }
        }
        Assert.IsGreaterThan(200, parts);
    }

    [TestMethod]
    public void HugeAndInvalidPlaces_DoNoHarm()
    {
        var path = CreatePath(1);
        foreach (var number in (double[])[double.NaN, double.PositiveInfinity, double.NegativeInfinity, 1e300, -1e300, 1e18, 1e10, -1e10, 1L << 31, 1L << 29])
        {
            Assert.IsTrue(new TilePlacement(path.Bounds, null, Matrix3x2F64.CreateTranslation(number, 0), s_view).Visible.IsEmpty);
            Assert.IsTrue(new TilePlacement(path.Bounds, null, Matrix3x2F64.CreateTranslation(0, number), s_view).Visible.IsEmpty);
        }

        // Far away in its own space, but in the view.
        foreach (var distance in (double[])[1e6, 1e9, 1e12])
        {
            var far = path.Transform(Matrix3x2F64.CreateTranslation(distance, -distance));
            var placement = new TilePlacement(far.Bounds, null, Matrix3x2F64.CreateTranslation(-distance + 10, distance + 10), s_view);
            Assert.IsFalse(placement.Visible.IsEmpty);
            Assert.AreNotEqual(0, GetTiles(far, FillRule.NonZero, null, placement).TileCount);
        }

        // So large that only a part can be made.
        var huge = new TilePlacement(path.Bounds, null, Matrix3x2F64.CreateTranslation(-50, -50) * Matrix3x2F64.CreateScale(1e8), s_view);
        Assert.IsFalse(huge.CanBeKept);
        Assert.AreEqual(s_view, huge.Visible);
    }

    [TestMethod]
    public void Compact_KeepsWhatIsOfUse()
    {
        var random = new RandomNumbers(1);
        var paths = Enumerable.Range(0, 40).Select(CreatePath).ToArray();
        var strokes = new Stroke[] { new(1), new(2) { Join = LineJoin.Round } };
        var expected = new Dictionary<(int, int), string>();
        for (var frame = 0; frame < 300; frame++)
        {
            if (_cache.BeginFrame() || _edges.Count > 5000)
            {
                var old = _edges.ToArray();
                _edges.Clear();
                foreach (var copy in _cache.Compact(frame % 3 == 0 ? 0 : 3000))
                {
                    Assert.HasCount(copy.To, _edges);
                    _edges.AddRange(old.AsSpan(copy.From, copy.Count));
                }
                Assert.HasCount(_cache.EdgeCount, _edges);
            }

            // Some paths are drawn again and again, others only once.
            for (var i = 0; i < 6; i++)
            {
                int index = (int)random.Next(0, i < 4 ? 8 : 40), kind = index % 3;
                var scale = i < 4 ? 1 : 1 + frame * 0.01;
                var matrix = Matrix3x2F64.CreateScale(scale) * Matrix3x2F64.CreateTranslation(Math.Floor(random.Next(0, 100)), 20);
                var tiles = Draw(paths[index], matrix, out _, stroke: kind == 0 ? null : strokes[kind - 1], isNewFrame: false);
                if (scale == 1)
                {
                    if (expected.TryGetValue((index, kind), out var first))
                    {
                        Assert.AreEqual(first, tiles);
                    }
                    expected[(index, kind)] = tiles;
                }
            }
        }
        Assert.IsLessThan(200, _cache.Count);
    }

    [TestMethod]
    public void Compact_ForgetsTilesThatNoOtherFrameCanFind()
    {
        var path = new PathBuilder().AddPolygon([new(5, 5), new(190, 5), new(5, 160)]);
        var recorder = new PictureRecorder();
        recorder.Fill(path, Colors.Teal);
        using (recorder.SharpEdges())
        using (recorder.Clip([new ClipShape(path), new ClipShape(path.Build())]))
        {
            recorder.FillEllipse(new(10, 10, 100, 100), Colors.Red);
        }
        var frame = new FrameBuilder(_cache);
        _cache.BeginFrame();
        frame.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
        _cache.OnUploaded();
        Assert.AreEqual(3, _cache.Count);

        // A small area keeps tiles of the last complete frame, but only those that can come back.
        _cache.BeginFrame(FrameExtent.Small);
        _cache.Compact(int.MaxValue);
        Assert.AreEqual(0, _cache.Count);
        Assert.AreEqual(0, _cache.EdgeCount);
    }

    [TestMethod]
    public void WhatIsOld_IsWorthToCompact()
    {
        for (var i = 0; i < 10; i++)
        {
            Draw(CreatePath(i), Matrix3x2F64.Identity, out _);
        }

        var path = CreatePath(100);
        var compactions = 0;
        for (var frame = 0; frame < 1000; frame++)
        {
            if (_cache.BeginFrame())
            {
                compactions++;
                _cache.Compact(int.MaxValue);
            }
            Draw(path, Matrix3x2F64.Identity, out _, isNewFrame: false);
        }
        Assert.AreEqual(1, compactions);
        Assert.AreEqual(1, _cache.Count);
    }

    [TestMethod]
    public void WhatASingleFrameHasDrawn_IsForgottenSoon()
    {
        // As a chart that changes in each frame, beside a shape that stays. The cache looks for old tiles every 120 frames.
        var (shape, chart) = (CreatePath(1), CreatePath(2));
        var most = 0;
        for (var frame = 0; frame < 1000; frame++)
        {
            if (_cache.BeginFrame())
            {
                _cache.Compact(int.MaxValue);
            }
            Draw(shape, Matrix3x2F64.Identity, out _, isNewFrame: false);
            Draw(chart, Matrix3x2F64.CreateScale(1 + frame * 0.001), out _, isNewFrame: false);
            most = Math.Max(most, _cache.Count);
        }
        Assert.IsLessThanOrEqualTo(122, most);
    }

    [TestMethod]
    public void TilesOfTheSecondFrame_GetSlots()
    {
        _cache.ResetAtlas(100);
        var path = CreatePath(1);
        Assert.IsEmpty(DrawWithAtlas(path));
        var first = DrawWithAtlas(path);
        Assert.IsNotEmpty(first);
        Assert.HasCount(_cache.AtlasCount, first);
        Assert.HasCount(_cache.AtlasCount, first.Distinct());
        Assert.AreEqual(_cache.AtlasCount, _cache.NewAtlasTiles.Length);
        _cache.OnAtlasWritten();

        // They keep them, also when their edges move, and another shape gets others.
        Assert.AreSequenceEqual(first, DrawWithAtlas(path));
        Draw(CreatePath(3), Matrix3x2F64.Identity, out _);
        DrawWithAtlas(path);
        _cache.BeginFrame();
        _cache.Compact(int.MaxValue);
        Assert.AreSequenceEqual(first, DrawWithAtlas(path, isNewFrame: false));
        Assert.AreEqual(0, _cache.NewAtlasTiles.Length);
        DrawWithAtlas(CreatePath(2));
        var second = DrawWithAtlas(CreatePath(2), s_scale);
        Assert.IsEmpty(second);
        var other = CreatePath(4);
        DrawWithAtlas(other);
        second = DrawWithAtlas(other);
        Assert.IsNotEmpty(second);
        Assert.IsEmpty(first.Intersect(second));
    }

    [TestMethod]
    public void FullAtlas_StartsAgain()
    {
        var paths = Enumerable.Range(0, 20).Select(CreatePath).ToArray();
        _cache.ResetAtlas(60);
        for (var frame = 0; frame < 3; frame++)
        {
            _cache.BeginFrame();
            foreach (var path in paths)
            {
                DrawWithAtlas(path, isNewFrame: false);
            }
            Assert.AreEqual(frame > 0, _cache.IsAtlasFull);
        }
        _cache.OnAtlasWritten();
        _cache.BeginFrame();
        Assert.IsInRange(1, 60, _cache.AtlasCount);
        Assert.AreEqual(_cache.AtlasCount, _cache.AtlasInUse);
        Assert.IsGreaterThan(60, _cache.AtlasDemand);

        var demand = _cache.AtlasDemand;
        _cache.ResetAtlas(demand);
        foreach (var path in paths)
        {
            Assert.IsNotEmpty(DrawWithAtlas(path, isNewFrame: false));
        }
        Assert.IsFalse(_cache.IsAtlasFull);
        Assert.AreEqual(demand, _cache.AtlasCount);
        Assert.AreEqual(demand, _cache.NewAtlasTiles.Length);
        _cache.BeginFrame();
        _cache.BeginFrame();
        Assert.AreEqual(0, _cache.AtlasInUse);
    }

    [TestMethod]
    public void SmallGlyphs_ShareTheirImages()
    {
        var font = new InventedFont().Add(1, CreatePath(1)).Add(2, CreatePath(2));
        _cache.ResetAtlas(1 << 12);
        _cache.BeginFrame();
        var strike = _cache.GetStrike(font, s_small);
        var image = _cache.GetImage(strike, font, 1, 4, s_small);
        Assert.AreNotEqual(GlyphImage.NoPlace, image.Place);
        Assert.AreNotEqual(0u, image.Size);
        Assert.IsTrue(_cache.HasWaitingImages);
        _cache.MakeTiles(int.MaxValue);
        Assert.IsFalse(_cache.HasWaitingImages);
        Assert.AreNotEqual(0, _cache.NewAtlasTiles.Length);
        _cache.OnUploaded();
        _cache.OnAtlasWritten();

        // The next frame has it, and only another size, place, glyph or font needs another one.
        _cache.BeginFrame();
        Assert.AreEqual(strike, _cache.GetStrike(font, s_small));
        Assert.AreEqual(image.Place, _cache.GetImage(strike, font, 1, 4, s_small).Place);
        Assert.IsFalse(_cache.HasWaitingImages);
        var larger = s_small * Matrix3x2F64.CreateScale(1.01);
        var other = new InventedFont().Add(1, CreatePath(1));
        uint[] places =
        [
            image.Place, _cache.GetImage(strike, font, 1, 8, s_small).Place, _cache.GetImage(strike, font, 2, 4, s_small).Place,
            _cache.GetImage(_cache.GetStrike(font, larger), font, 1, 4, larger).Place, _cache.GetImage(_cache.GetStrike(other, s_small), other, 1, 4, s_small).Place,
        ];
        Assert.HasCount(places.Length, places.Distinct());

        // Neither a glyph that the font does not have nor a large one takes a place.
        var taken = _cache.AtlasTaken;
        Assert.AreEqual(0u, _cache.GetImage(strike, font, 1000, 4, s_small).Size);
        var large = Matrix3x2F64.CreateScale(10_000);
        Assert.IsTrue(_cache.GetImage(_cache.GetStrike(font, large), font, 1, 0, large).IsLarge);
        Assert.AreEqual(taken, _cache.AtlasTaken);
    }

    [TestMethod]
    public void Subpixels_FitTogetherOrNotAtAll()
    {
        var font = new InventedFont().Add(1, new PathBuilder().AddRect(new(100, 100, 200, 200)).Build());
        var look = new GlyphLook(SubpixelOrder.Rgb, false);
        _cache.ResetAtlas(AtlasStore.DefaultMinCapacity);
        _cache.BeginFrame();
        var strike = _cache.GetStrike(font, s_small, look);
        ref readonly var image = ref _cache.GetImage(strike, font, 1, 0, s_small, look);
        Assert.AreEqual(RenderLimitKinds.Memory, _cache.MakeTiles(4)); // One color fits, but not all three
        Assert.AreEqual(GlyphImage.NoPlace, image.Place);
        Assert.AreEqual(3, _cache.NewAtlasTiles.Length);
        foreach (var tile in _cache.NewAtlasTiles)
        {
            Assert.AreEqual(0u, (tile.Data >> 16) & 255, "An incomplete glyph must not leave a colored edge.");
        }
    }

    [TestMethod]
    public void AGlyphWithoutAPlaceForItsEdges_HasOneInTheNextFrame()
    {
        // The edges of the first one are not needed any more when its image is there. So the same frame has room for the second one, which then has tiles.
        var square = new PathBuilder().AddRect(new(100, 100, 200, 200)).Build();
        var font = new InventedFont().Add(1, square).Add(2, square);
        _cache.ResetAtlas(AtlasStore.DefaultMinCapacity);
        _cache.BeginFrame();
        _cache.GetImage(_cache.GetStrike(font, s_small), font, 1, 0, s_small);
        Assert.AreEqual(RenderLimitKinds.None, _cache.MakeTiles(int.MaxValue));
        var maxEdges = _cache.NewEdges.Length;
        Assert.AreNotEqual(0, maxEdges);

        _cache.Clear();
        _cache.ResetAtlas(AtlasStore.DefaultMinCapacity);
        _cache.BeginFrame();
        var strike = _cache.GetStrike(font, s_small);
        _cache.GetImage(strike, font, 1, 0, s_small);
        _cache.GetImage(strike, font, 2, 0, s_small);
        var generation = _cache.Generation;
        Assert.AreEqual(RenderLimitKinds.Memory, _cache.MakeTiles(maxEdges));
        Assert.AreNotEqual(generation, _cache.Generation);
        _cache.OnUploaded();
        _cache.OnAtlasWritten();

        _cache.BeginFrame();
        Assert.AreNotEqual(GlyphImage.NoPlace, _cache.GetImage(strike, font, 1, 0, s_small).Place);
        var image = _cache.GetImage(strike, font, 2, 0, s_small);
        Assert.AreEqual((GlyphImage.NoPlace, false), (image.Place, image.IsLarge));
        var tiles = _cache.GetTiles(_cache.GetTileStrike(font, s_small), font, 2, new TilePlacement(font.GetBounds(2), null, s_small, s_view));
        Assert.AreEqual(RenderLimitKinds.None, _cache.MakeTiles(maxEdges));
        Assert.AreNotEqual(0, _cache[tiles].TileCount);

        // A path without a place for its edges has none in the same frame again, because all paths of a frame need their edges in each frame.
        _cache.Clear();
        _cache.BeginFrame();
        _cache.GetTiles(square, FillRule.NonZero, null, new TilePlacement(square.Bounds, null, Matrix3x2F64.Identity, s_view));
        Assert.AreEqual(RenderLimitKinds.Shapes, _cache.MakeTiles(1));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NewAtlas_HasTheSlotsThatFramesNeed(bool onlyCanvas)
    {
        const int minCapacity = 64;
        var paths = Enumerable.Range(0, 20).Select(CreatePath).ToArray();
        _cache.ResetAtlas(minCapacity);
        for (var frame = 0; frame < 3; frame++)
        {
            Assert.IsFalse(DrawFrame(paths, out _));
        }

        // It was full for a whole frame, so the cache knows how many slots this frame needs.
        Assert.IsTrue(DrawFrame(paths, out var capacity));
        Assert.IsGreaterThan(minCapacity, capacity);
        for (var frame = 0; frame < 5; frame++)
        {
            Assert.IsFalse(DrawFrame(paths, out _));
        }
        Assert.IsFalse(_cache.IsAtlasFull);

        // One new path after the other fills it with slots that nobody needs any more. Then a smaller one is enough.
        var (last, count, path) = (capacity, 0, CreatePath(100));
        while (!DrawFrame([path], out capacity))
        {
            Assert.IsLessThan(1000, ++count);
            path = count % 2 == 0 ? CreatePath(100 + count) : path; // Only what comes back gets slots
        }
        Assert.IsLessThan(last, capacity);

        bool DrawFrame(GeometryPath[] shapes, out int newCapacity)
        {
            _cache.BeginFrame(onlyCanvas ? FrameExtent.Small : FrameExtent.Complete);
            var isNew = _cache.NeedsNewAtlas(minCapacity, out newCapacity);
            if (isNew)
            {
                _cache.ResetAtlas(newCapacity);
            }
            foreach (var shape in shapes)
            {
                DrawWithAtlas(shape, isNewFrame: false);
            }
            _cache.OnAtlasWritten();
            return isNew;
        }
    }

    [TestMethod]
    public void MissingGlyphs_CannotGrowTheCacheForever()
    {
        // A run can have any glyph numbers between its visible ones. Each frame has the same strike and no more pixels.
        var font = new InventedFont();
        _cache.ResetAtlas(AtlasStore.DefaultMinCapacity);
        for (var frame = 0; frame < 100; frame++)
        {
            _cache.BeginFrame();
            if (_cache.NeedsNewAtlas(AtlasStore.DefaultMinCapacity, out _))
            {
                return;
            }
            var strike = _cache.GetStrike(font, s_small);
            for (var i = 0; i < 4096; i++)
            {
                _cache.GetImage(strike, font, (uint)(frame * 4096 + i), 0, s_small);
            }
        }
        Assert.Fail("All the missing glyphs are still in the cache.");
    }

    [TestMethod]
    public void AtlasFullOfGlyphs_StartsAgain()
    {
        // A size of its own for each frame, as in an animation.
        var font = new InventedFont().Add(1, CreatePath(1)).Add(2, CreatePath(2));
        const int capacity = 1 << 9;
        _cache.ResetAtlas(capacity);
        var resets = 0;
        for (var frame = 0; frame < 5000; frame++)
        {
            _cache.BeginFrame();
            if (_cache.IsAtlasFull)
            {
                Assert.IsTrue(_cache.IsAtlasOld(0.75));
                _cache.ResetAtlas(capacity);
                resets++;
            }
            var matrix = s_small * Matrix3x2F64.CreateScale(1 + frame * 1e-5);
            var strike = _cache.GetStrike(font, matrix);
            Assert.AreNotEqual(0u, _cache.GetImage(strike, font, 1, 0, matrix).Size);
            Assert.AreNotEqual(0u, _cache.GetImage(strike, font, 2, 0, matrix).Size);
            _cache.MakeTiles(int.MaxValue);
            _cache.OnUploaded();
            _cache.OnAtlasWritten();
            Assert.IsInRange(0, capacity, _cache.AtlasTaken);
        }
        Assert.IsInRange(2, 500, resets);
    }

    [TestMethod]
    public void TilesOfGlyphs_AreFoundAgain()
    {
        var (font, otherFont) = (CreateFont(), CreateFont());
        var large = Matrix3x2F64.CreateScale(200);
        DrawText(font, large);
        Assert.AreEqual((2, 1), (_cache.Count, _cache.TileStrikeCount));
        DrawText(font, large * Matrix3x2F64.CreateTranslation(30, 40)); // Another run, in the next frame
        Assert.AreEqual((2, 1), (_cache.Count, _cache.TileStrikeCount));

        // Everything else has tiles of its own.
        DrawText(otherFont, large);
        DrawText(font, Matrix3x2F64.CreateScale(201));
        DrawText(font, Matrix3x2F64.CreateRotation(0.1) * large);
        DrawText(font, large, isFitted: true);
        Assert.AreEqual((10, 5), (_cache.Count, _cache.TileStrikeCount));
        DrawText(font, large);
        Assert.AreEqual((10, 5), (_cache.Count, _cache.TileStrikeCount));

        // The others were only drawn once. Their numbers go with their tiles, and the first text still finds its own.
        _cache.BeginFrame();
        _cache.Compact(int.MaxValue);
        Assert.AreEqual((2, 1), (_cache.Count, _cache.TileStrikeCount));
        DrawText(font, large, isNewFrame: false);
        Assert.AreEqual((2, 1), (_cache.Count, _cache.TileStrikeCount));
        DrawText(otherFont, large);
        Assert.AreEqual((4, 2), (_cache.Count, _cache.TileStrikeCount));

        _cache.Clear();
        Assert.AreEqual((0, 0), (_cache.Count, _cache.TileStrikeCount));
        DrawText(font, large);
        Assert.AreEqual((2, 1), (_cache.Count, _cache.TileStrikeCount));
    }

    [TestMethod]
    public void RandomText_DoesNotGrowForEver()
    {
        // A text that stays, beside four others that have another size and direction in each frame. The cache looks for old tiles every 120 frames.
        var random = new RandomNumbers(1);
        var fonts = Enumerable.Range(0, 3).Select(_ => CreateFont()).ToArray();
        var most = 0;
        for (var frame = 0; frame < 4000; frame++)
        {
            if (_cache.BeginFrame(frame % 7 == 0 ? FrameExtent.Complete : frame % 3 == 0 ? FrameExtent.Large : FrameExtent.Small))
            {
                _cache.Compact(int.MaxValue);
            }
            var count = _cache.Count;
            DrawText(fonts[0], Matrix3x2F64.CreateScale(200), isNewFrame: false);
            Assert.AreEqual(frame == 0 ? 2 : count, _cache.Count);
            for (var i = 0; i < 4; i++)
            {
                var matrix = Matrix3x2F64.CreateScale(random.Next(65, 300)) * Matrix3x2F64.CreateRotation(random.Next(0, 6));
                DrawText(fonts[(int)random.Next(0, 3)], matrix, isNewFrame: false);
            }
            Assert.IsLessThanOrEqualTo(_cache.Count, _cache.TileStrikeCount);
            most = Math.Max(most, _cache.TileStrikeCount);
        }
        Assert.IsLessThanOrEqualTo(500, most);
    }

    private static InventedFont CreateFont() => new InventedFont().Add(1, CreatePath(1)).Add(2, CreatePath(2));

    // Draws two glyphs as tiles, in the middle of the view.
    private void DrawText(InventedFont font, Matrix3x2F64 matrix, bool isFitted = false, bool isNewFrame = true)
    {
        if (isNewFrame)
        {
            _cache.BeginFrame();
        }
        matrix *= Matrix3x2F64.CreateTranslation(500, 400);
        var strike = _cache.GetTileStrike(font, matrix, isFitted);
        for (var glyph = 1u; glyph <= 2; glyph++)
        {
            var placement = new TilePlacement(font.GetBounds(glyph), null, matrix, s_view);
            Assert.IsFalse(placement.Visible.IsEmpty);
            _cache.GetTiles(strike, font, glyph, placement, isFitted);
        }
        _cache.MakeTiles(int.MaxValue);
        _cache.OnUploaded();
    }

    // Draws a path, and gets the slots of its tiles.
    private uint[] DrawWithAtlas(GeometryPath path, Matrix3x2F64? matrix = null, bool isNewFrame = true)
    {
        if (isNewFrame)
        {
            _cache.BeginFrame();
        }
        ref var tiles = ref GetTiles(path, FillRule.NonZero, null, new TilePlacement(path.Bounds, null, matrix ?? Matrix3x2F64.Identity, s_view));
        _cache.OnUploaded();
        var instances = _cache.GetInstances(ref tiles, canUseAtlas: true).ToArray();
        Assert.HasCount(tiles.TileCount, instances);
        return [.. instances.Where(instance => instance.Draw >> 24 == (uint)GpuInstanceKind.Atlas).Select(instance => instance.Data >> 16)];
    }

    // Draws a path, and describes its tiles without the places of its data.
    private string Draw(GeometryPath path, in Matrix3x2F64 matrix, out Point32 origin, FillRule fillRule = FillRule.NonZero, Stroke? stroke = null, bool isNewFrame = true)
    {
        if (isNewFrame)
        {
            _cache.BeginFrame();
        }
        var placement = new TilePlacement(path.Bounds, stroke, matrix, s_view);
        ref var tiles = ref GetTiles(path, fillRule, stroke, placement);
        _edges.AddRange(_cache.NewEdges);
        _cache.OnUploaded();
        origin = new(tiles.Origin.X + placement.X, tiles.Origin.Y + placement.Y);

        var instances = (GpuInstance[])[.. _cache.GetSolids(tiles), .. _cache.GetInstances(ref tiles, canUseAtlas: false)];
        Assert.IsNotEmpty(instances);
        var firstEdge = tiles.FirstEdge;
        return string.Join('\n', instances.Select(instance =>
        {
            var edges = _edges.Skip(firstEdge + (int)instance.First).Take((int)(instance.Data >> 16) & 0xFF);
            var isSolid = instance.Draw >> 24 == (uint)GpuInstanceKind.Solid;
            return $"{instance.Place:X} {instance.Data:X} {instance.Draw:X} {(isSolid ? "" : string.Join(' ', edges.Select(edge => $"{edge.X0},{edge.Y0},{edge.X1},{edge.Y1}")))}";
        }));
    }

    private ref CachedTiles GetTiles(GeometryPath path, FillRule fillRule, Stroke? stroke, in TilePlacement placement)
    {
        var index = _cache.GetTiles(path, fillRule, stroke, placement);
        _cache.MakeTiles(int.MaxValue);
        return ref _cache[index];
    }

    private static GeometryPath CreatePath(int seed)
    {
        var random = new RandomNumbers(seed);
        var builder = new PathBuilder().MoveTo(Next());
        for (var i = 0; i < 5; i++)
        {
            builder.QuadraticTo(Next(), Next());
        }
        return builder.Close().Build();

        PointF64 Next() => new(random.Next(0, 100), random.Next(0, 100));
    }
}
