using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests the lists for the shaders. No GPU is needed.</summary>
[TestClass]
[TestCategory("Part1")]
public sealed class FrameBuilderTests
{
    private static readonly Rect32 s_view = new(0, 0, 500, 400);
    private static readonly GradientStop[] s_stops = [new(0, Colors.Red), new(0.5, Colors.Lime), new(0.7, Colors.Teal), new(1, Colors.Blue)];

    private static readonly GeometryPath[] s_paths = [.. Enumerable.Range(0, 60).Select(CreatePath)];
    private static readonly InventedFont s_font = s_paths.Index().Aggregate(new InventedFont(), (font, item) => font.Add((uint)item.Index, item.Item));

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Threads_ChangeNothing(bool hasDepth)
    {
        var (cache, otherCache) = (new TileCache(new()), new TileCache(new(TileBuilder.MaxEdgesPerTile, helperCount: 4, costPerHelper: 1)));
        var (builder, otherBuilder) = (new FrameBuilder(cache), new FrameBuilder(otherCache));
        var random = new RandomNumbers(1);
        for (var frame = 0; frame < 100; frame++)
        {
            var picture = CreatePicture(random, frame);
            Build(builder, cache, picture, hasDepth);
            Build(otherBuilder, otherCache, picture, hasDepth);
            CheckSame(cache.NewEdges, otherCache.NewEdges);
            CheckSame(builder, otherBuilder);
            cache.OnUploaded();
            otherCache.OnUploaded();
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TilesThatAreNew_ComeInTheSameOrder(bool hasDepth)
    {
        // The second frame has all tiles, the first one puts them between the other instances.
        var cache = new TileCache(new());
        var (builder, otherBuilder) = (new FrameBuilder(cache), new FrameBuilder(cache));
        var random = new RandomNumbers(2);
        for (var frame = 0; frame < 50; frame++)
        {
            var picture = CreatePicture(random, frame);
            Build(builder, cache, picture, hasDepth);
            Build(otherBuilder, cache, picture, hasDepth);

            // Only the rectangles that are opaque have another order, which their depth makes right.
            builder.Solids.AsSpan().Sort((a, b) => (a.Draw, a.Place).CompareTo((b.Draw, b.Place)));
            otherBuilder.Solids.AsSpan().Sort((a, b) => (a.Draw, a.Place).CompareTo((b.Draw, b.Place)));
            CheckSame(builder, otherBuilder);
            cache.OnUploaded();
        }
    }

    [TestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    public void NonFiniteFrameTransform_DrawsNothing(double bad)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(-10, -10, 10, 10), Colors.White);
        var builder = new FrameBuilder(new TileCache(new()));
        builder.Build(recorder.Content, new Matrix3x2F64(bad, 0, 0, 1, 0, 0), s_view, hasDepth: false);
        Assert.AreEqual(0, builder.Draws.Count);
    }

    /// <summary>
    /// The pixels of all layers have a limit of 64 times the target. A table of 8 x 8 counts like any other step, and the content of its layer has some more pixels
    /// than the target. One of 32 x 32 reads 16 times as much, and counts so.
    /// </summary>
    [TestMethod]
    [DataRow(8, 31)]
    [DataRow(32, 3)]
    public void LargeTables_TakeMoreOfTheLimit(int length, int count)
    {
        var filter = new ConvolutionFilter(length, length, [.. Enumerable.Repeat(1.0, length * length)]);
        var builder = new FrameBuilder(new TileCache(new()));
        foreach (var isTooMuch in (bool[])[false, true])
        {
            var recorder = new PictureRecorder();
            for (var i = 0; i < count + (isTooMuch ? 1 : 0); i++)
            {
                using var layer = recorder.Layer(new LayerOptions { Filter = filter });
                recorder.FillRect(new(0, 0, 1024, 1024), Colors.White);
            }
            builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, 1024, 1024), hasDepth: false);
            Assert.AreEqual(new RenderResult { OmittedBy = isTooMuch ? RenderLimitKinds.LayerPixels : RenderLimitKinds.None }, builder.GetResult());
        }
    }

    [TestMethod]
    public void TinyFlatMatrix_HasNoFormula()
    {
        const double tiny = 2e-162;
        var matrix = new Matrix3x2F64(tiny, tiny, tiny, tiny, 0, 0);
        var rect = new RoundedRectF64(new(0, 0, 1e163, 1e163), 1e162);
        Assert.IsFalse(ShapeFormula.TryCreate(rect, matrix, out _));
    }

    [TestMethod]
    public void Circles_AlwaysHaveAFormula()
    {
        var random = new RandomNumbers(3);
        for (var i = 0; i < 10_000; i++)
        {
            // The bounds are rounded, so the radius can be more than half of their size.
            double x = random.Next(-2000, 2000), y = random.Next(-2000, 2000), radius = random.Next(0.1, 300), scale = random.Next(0.1, 10);
            var circle = new RoundedRectF64(new(x - radius, y - radius, x + radius, y + radius), radius);
            Assert.IsTrue(ShapeFormula.TryCreate(circle, Matrix3x2F64.CreateScale(scale), out _));
            Assert.IsTrue(ShapeFormula.TryCreate(circle, new Stroke(random.Next(0.1, 10)), Matrix3x2F64.CreateScale(scale), out _));
        }
    }

    [TestMethod]
    public void PathsThatCanBeSeen_AreNeverLeftOut()
    {
        var random = new RandomNumbers(12);
        var cache = new TileCache(new());
        var builder = new FrameBuilder(cache);
        var tiler = new PathTiler();
        var tiles = new TileList();
        var (seen, unseen) = (0, 0);
        for (var i = 0; i < 4000; i++)
        {
            // Thin triangles around the edges of the view, whose corners can be far away from their points.
            var path = new PathBuilder().AddPolygon(Next(40), Next(40), Next(40)).Build();
            var stroke = new Stroke(random.Next(0, 12)) { Join = (LineJoin)random.NextInt(3), Cap = (LineCap)random.NextInt(3), MiterLimit = random.Next(1, 12) };
            var matrix = Matrix3x2F64.CreateRotation(random.Next(0, 6)) * Matrix3x2F64.CreateScale(random.Next(0.2, 3), random.Next(-3, 3))
                * Matrix3x2F64.CreateTranslation(random.NextInt(2) * s_view.Width + random.Next(-80, 80), random.NextInt(2) * s_view.Height + random.Next(-80, 80));
            var isFilled = i % 4 == 0;
            var recorder = new PictureRecorder();
            tiles.Clear();
            if (isFilled)
            {
                recorder.Fill(path, Colors.White, matrix);
                Assert.IsTrue(tiler.TryAdd(path, FillRule.NonZero, matrix, s_view, tiles, out _));
            }
            else
            {
                recorder.Stroke(path, stroke, Colors.White, matrix);
                Assert.IsTrue(tiler.TryAdd(path, stroke, matrix, s_view, tiles, out _));
            }
            Build(builder, cache, recorder.Finish(), hasDepth: false);
            cache.OnUploaded();
            if (builder.Draws.Count == 0)
            {
                Assert.AreEqual(0, tiles.Tiles.Count + tiles.Spans.Count, $"Path {i}, {matrix}, {(isFilled ? "filled" : stroke)}");
                unseen++;
            }
            else
            {
                seen++;
            }
        }
        Assert.IsGreaterThan(500, seen);
        Assert.IsGreaterThan(500, unseen);

        PointF64 Next(double size) => new(random.Next(-size, size), random.Next(-size, size));
    }

    [TestMethod]
    public void Colors_AreClippedBeforeTheirAlpha()
    {
        float[] numbers = [0, -0f, float.Epsilon, 0.25f, 0.9f, 1, MathF.BitIncrement(1), 7, -0.5f, float.PositiveInfinity, float.NegativeInfinity, float.NaN];
        float[] alphas = [0.25f, 1, 3];
        var random = new RandomNumbers(11);
        var builder = new FrameBuilder(new TileCache(new()));
        for (var i = 0; i < 2000; i++)
        {
            var color = Color.FromLinear(Next(numbers), Next(numbers), Next(numbers), Next(alphas));
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, 10, 10), color);
            recorder.FillRect(new(20, 0, 30, 10), Colors.Teal);
            recorder.FillRect(new(40, 0, 50, 10), color);
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false, isClipped: true);

            var values = color.ToLinear();
            var alpha = Math.Min(values.W, 1);
            var expected = new Vector4(Math.Clamp(values.X, 0, 1) * alpha, Math.Clamp(values.Y, 0, 1) * alpha, Math.Clamp(values.Z, 0, 1) * alpha, alpha);
            if (!color.IsFinite)
            {
                Assert.AreEqual(1, builder.Draws.Count, $"{color}"); // It draws nothing
                continue;
            }
            Assert.AreEqual(3, builder.Draws.Count);
            Assert.AreEqual(expected, builder.Draws[0].Color, $"{color}");
            Assert.AreEqual(Colors.Teal.ToPremultiplied(), builder.Draws[1].Color);
            Assert.AreEqual(expected, builder.Draws[2].Color, $"{color}");
        }

        float Next(float[] values) => values[random.NextInt(values.Length)];
    }

    [TestMethod]
    public void ClipsThatHideNothing_AreNotForTheShader()
    {
        // The last clip is between the corners of the first two, and the third one is around all of them.
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RoundedRectF64(new(10, 10, 410, 310), 20)))
        using (recorder.Clip(new RoundedRectF64(new(11, 11, 409, 309), 20)))
        using (recorder.Clip(new RoundedRectF64(new(-100, -100, 600, 500), 20)))
        using (recorder.Clip(new RoundedRectF64(new(50, 50, 300, 200), 10)))
        {
            recorder.FillRect(new(0, 0, 500, 400), Colors.White);
        }
        var builder = new FrameBuilder(new TileCache(new()));
        builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
        Assert.AreEqual(default, builder.GetResult());
        Assert.AreEqual(3, builder.Shapes.Count);
        Assert.AreEqual(GpuShape.None, builder.Shapes[0].Next);
        Assert.AreEqual(0u, builder.Shapes[1].Next);
        Assert.AreEqual(GpuShape.None, builder.Shapes[2].Next);
    }

    [TestMethod]
    public void NestedPictures_HaveALimitEvenWhenEveryShapeIsOutside()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(-10, 0, -5, 5), Colors.Red);
        recorder.FillRect(new(510, 0, 515, 5), Colors.Red);
        var picture = recorder.Finish();
        for (var i = 0; i < 10; i++)
        {
            recorder.Draw(picture);
            recorder.Draw(picture);
            picture = recorder.Finish();
        }

        // The frame has room for only 32 draws. Replaying all copies would take over 2,000 calls.
        recorder.Draw(picture);
        recorder.FillRect(s_view, Colors.White);
        var builder = new FrameBuilder(new TileCache(new()), 1024);
        builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
        Assert.AreEqual(0, builder.Draws.Count);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, builder.GetResult());
    }

    [TestMethod]
    public void ClipsThatHideNothing_CountInCopiesOfAPicture()
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < 4; i++)
        {
            recorder.Clip(new RectF64(-10, -10, 1000, 1000)).Dispose();
        }
        recorder.FillRect(new(0, 0, 5, 5), Colors.Red);
        var picture = recorder.Finish();
        for (var i = 0; i < 10; i++)
        {
            recorder.Draw(picture);
        }

        // The frame has room for 21 clips. That is enough for 5 copies, although none of the clips is needed.
        var builder = new FrameBuilder(new TileCache(new()), 1024);
        builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
        Assert.AreEqual(5, builder.Draws.Count);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, builder.GetResult());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PathClip_NeedsTheGpuOnlyAtItsOutline(bool isOut)
    {
        // A large opaque rectangle in a large clip: most of it can hide what is below, and only the tiles at the outline look at the clip.
        var recorder = new PictureRecorder();
        var path = new PathBuilder().AddPolygon(new(50, 20), new(450, 60), new(400, 380), new(20, 300)).Build();
        using (isOut ? recorder.ClipOut(path) : recorder.Clip(path))
        {
            recorder.FillRect(s_view, Colors.Red);
        }
        var cache = new TileCache(new());
        var builder = new FrameBuilder(cache);
        builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: true);
        Assert.AreEqual(2, builder.Draws.Count);
        var (solidArea, cutArea) = (0, 0);
        foreach (ref readonly var instance in builder.Solids.AsSpan())
        {
            Assert.AreEqual(1, instance.DrawIndex);
            solidArea += GetArea(instance);
        }
        foreach (ref readonly var instance in builder.Instances.AsSpan())
        {
            Assert.AreEqual(0, instance.DrawIndex);
            cutArea += GetArea(instance);
        }
        var area = 119_000; // Of the polygon, a bit less than it is
        Assert.IsGreaterThan((isOut ? s_view.Width * s_view.Height - 125_000 : area) * 7 / 10, solidArea);
        Assert.IsLessThan(35_000, cutArea);

        // The grid stays on the GPU.
        cache.OnUploaded();
        cache.BeginFrame();
        builder.Build(recorder.Content, Matrix3x2F64.CreateTranslation(3, 0), s_view, hasDepth: true);
        Assert.AreEqual(0, cache.NewEdges.Length);

        static int GetArea(in GpuInstance instance) => (int)(instance.Data & 0xFFFF) * (int)(instance.Data >> 16);
    }

    [TestMethod]
    public void ShapesInsideOfAPathClip_DoNotNeedIt()
    {
        var recorder = new PictureRecorder();
        var path = new PathBuilder().AddPolygon(new(50, 20), new(450, 60), new(400, 380), new(20, 300)).Build();
        using (recorder.Clip(path))
        {
            recorder.FillRect(new(200, 100, 230, 130), Colors.Red);
            recorder.Fill(s_paths[0], Colors.Red, Matrix3x2F64.CreateTranslation(150, 150));
            recorder.FillEllipse(new(0, 0, 25, 25), Colors.Red); // Hidden
            using (recorder.Clip(new RoundedRectF64(new(200, 200, 300, 300), 20)))
            {
                recorder.FillRect(new(0, 0, 500, 400), Colors.Red);
            }
            using (recorder.Clip(new RectF64(0, 0, 25, 25)))
            {
                recorder.FillRect(new(0, 0, 500, 400), Colors.Red);
            }
        }
        var builder = new FrameBuilder(new TileCache(new()));
        builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
        foreach (ref readonly var instance in builder.Instances.AsSpan())
        {
            for (var shape = builder.Clips[(int)builder.Draws[instance.DrawIndex].Clip].Shape; shape != GpuShape.None; shape = builder.Shapes[(int)shape].Next)
            {
                Assert.AreEqual(GpuShape.None, builder.Shapes[(int)shape].Tiles);
            }
        }
        Assert.AreNotEqual(0, builder.Instances.Count);
    }

    [TestMethod]
    public void PathClips_HaveALimitInCopiesOfAPicture()
    {
        // In the bounds of the path, but in none of its tiles. Two to the power of 40 copies would never end.
        var path = new PathBuilder().AddPolygon(new(0, 0), new(500, 0), new(500, 20), new(20, 20), new(20, 400), new(0, 400)).Build();
        foreach (var isNewClip in new[] { false, true })
        {
            var recorder = new PictureRecorder();
            using (isNewClip ? recorder.Clip(path) : default)
            {
                recorder.FillRect(new(100, 100, 400, 390), Colors.Red);
                recorder.Fill(s_paths[0], Colors.Red, Matrix3x2F64.CreateScale(2) * Matrix3x2F64.CreateTranslation(100, 100));
            }
            var picture = recorder.Finish();
            for (var i = 0; i < 40; i++)
            {
                recorder.Draw(picture);
                recorder.Draw(picture, Matrix3x2F64.CreateTranslation(0.25, 0));
                picture = recorder.Finish();
            }
            using (isNewClip ? default : recorder.Clip(path))
            {
                recorder.Draw(picture);
            }
            var builder = new FrameBuilder(new TileCache(new()), 1 << 20);
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            Assert.AreEqual(0, builder.Instances.Count);
            Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, builder.GetResult());
        }
    }

    [TestMethod]
    public void MoreCellsThanTheLimit_HideEverything()
    {
        // Each clip is as large as the view, and none is like another. Four of them have as many cells as a frame can make.
        var view = new Rect32(0, 0, 16384, 16384);
        var cache = new TileCache(new());
        var builder = new FrameBuilder(cache);
        foreach (var isOut in new[] { false, true })
        {
            var recorder = new PictureRecorder();
            for (var i = 0; i < 6; i++)
            {
                var path = new PathBuilder().AddPolygon(new(i, 0), new(16384, 0), new(16384, 16384)).Build();
                using (isOut ? recorder.ClipOut(path) : recorder.Clip(path))
                {
                    recorder.FillRect(new(0, 0, 16384, 16384), Colors.Red);
                }
            }
            cache.Clear();
            builder.Build(recorder.Content, Matrix3x2F64.Identity, view, hasDepth: false);
            var draws = new HashSet<int>();
            foreach (ref readonly var instance in builder.Instances.AsSpan())
            {
                draws.Add(instance.DrawIndex / 2);
            }
            Assert.IsTrue(draws.SetEquals([0, 1, 2, 3]), string.Join(", ", draws));
            Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, builder.GetResult());

            // The next frame tries the others again.
            cache.OnUploaded();
            cache.BeginFrame();
            builder.Build(recorder.Content, Matrix3x2F64.Identity, view, hasDepth: false);
            Assert.AreEqual(12, builder.Draws.Count);
            Assert.AreEqual(default, builder.GetResult());
        }
    }

    [TestMethod]
    public void Glyphs_CountAsCommands()
    {
        // Most of the glyphs are empty, but somebody has to look at them. The frame has room for 32 draws.
        var glyphs = new uint[20];
        glyphs.AsSpan(..^1).Fill(1000);
        var recorder = new PictureRecorder();
        var run = new GlyphRun(s_font, 1000, glyphs, new PointF64[20]);
        recorder.DrawGlyphs(run, Colors.Red, Matrix3x2F64.CreateScale(1, -1));
        var picture = recorder.Finish();
        for (var i = 0; i < 100; i++)
        {
            recorder.Draw(picture);
        }
        var builder = new FrameBuilder(new TileCache(new()), 1024);
        builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
        Assert.AreEqual(1, builder.Draws.Count);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, builder.GetResult());

        // Nobody has to look at the ones of a run that is outside.
        recorder.Clear();
        for (var i = 0; i < 5; i++)
        {
            recorder.DrawGlyphs(run, Colors.Red, Matrix3x2F64.CreateTranslation(100_000, 0));
        }
        recorder.DrawGlyphs(run, Colors.Red, Matrix3x2F64.CreateScale(1, -1));
        builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
        Assert.AreEqual(1, builder.Draws.Count);
        Assert.AreEqual(default, builder.GetResult());
    }

    [TestMethod]
    public void KeptRun_RetriesAnImageThatDidNotFitInTheEdgeBuffer()
    {
        // The bars alone take more than the 24 edges of the frame. The square is drawn twice, so its run is kept.
        var bars = new PathBuilder();
        for (var x = 0; x < 1000; x += 50)
        {
            bars.AddRect(new(x, 0, x + 25, 1000));
        }
        var font = new InventedFont().Add(1, bars.Build()).Add(2, new PathBuilder().AddRect(new(0, 0, 500, 500)).Build());
        var run = new GlyphRun(font, 20, [2], [new(10, 30)]);
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(new(font, 20, [1], [new(50, 30)]), Colors.Red);
        recorder.DrawGlyphs(run, Colors.Red);
        recorder.DrawGlyphs(run, Colors.Blue);
        var cache = new TileCache(new());
        cache.ResetAtlas(AtlasStore.DefaultMinCapacity);
        var builder = new FrameBuilder(cache, 192);
        cache.BeginFrame();
        builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
        Assert.IsTrue(cache.NewEdges.IsEmpty);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Memory }, builder.GetResult());
        cache.OnAtlasWritten();

        recorder.Clear();
        recorder.DrawGlyphs(run, Colors.Red);
        cache.BeginFrame();
        builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
        Assert.IsFalse(cache.NewEdges.IsEmpty, "The square needs its edges, not the empty image of the last frame.");
        Assert.AreEqual(default, builder.GetResult());
        Assert.AreNotEqual(0, builder.Instances.Count);
    }

    [TestMethod]
    public void Glyphs_WithTheLastPaint_AreStillDrawn()
    {
        var recorder = new PictureRecorder();
        var gradient = new LinearGradient(new(0, 0), new(10, 0), Colors.Red, Colors.Blue);
        for (var i = 0; i < 15; i++)
        {
            recorder.FillRect(new(0, 0, 5, 5), gradient);
        }
        var font = new InventedFont().Add(1, new PathBuilder().AddRect(new(0, 0, 500, 500)).Build());
        recorder.DrawGlyphs(new(font, 20, [1, 1], [new(10, 30), new(30, 30)]), gradient);
        recorder.FillRect(new(0, 0, 5, 5), Colors.Red);

        var cache = new TileCache(new());
        cache.ResetAtlas(AtlasStore.DefaultMinCapacity);
        var builder = new FrameBuilder(cache, 1024);
        for (var frame = 0; frame < 3; frame++)
        {
            cache.BeginFrame();
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            Assert.AreEqual(16, builder.Draws.Count);
            Assert.AreEqual(17, builder.Instances.Count);
        }
    }

    [TestMethod]
    public void TextInsideOfPathClip_PaysNothingForIt()
    {
        var cache = new TileCache(new());
        cache.ResetAtlas(1 << 14);
        var builder = new FrameBuilder(cache);
        var run = new GlyphRun(s_font, 12, [0, 0, 0], [new(20, 40), new(30, 40), new(40, 40)]);
        var clip = new PathBuilder().AddPolygon([new(-900, -500), new(900, -500), new(0, 900)]).Build();
        for (var frame = 0; frame < 3; frame++)
        {
            var recorder = new PictureRecorder();
            using (recorder.Clip(clip))
            {
                recorder.DrawGlyphs(run, Colors.Red);
            }
            cache.BeginFrame();
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            Assert.AreEqual(3, builder.Instances.Count);
            foreach (var instance in builder.Instances)
            {
                Assert.AreEqual((uint)GpuInstanceKind.Glyph, instance.Draw >> 24);
                Assert.AreEqual(GpuShape.None, builder.Clips[(int)builder.Draws[(int)(instance.Draw & 0xFFFFFF)].Clip].Shape);
            }
        }
    }

    [TestMethod]
    public void ManyRunsThatComeBack_AreAllKept()
    {
        // With so many, about half of them share the place in which the frame builder remembers that a run was drawn once.
        const int count = 3000;
        var cache = new TileCache(new());
        cache.ResetAtlas(1 << 14);
        var builder = new FrameBuilder(cache);
        var recorder = new PictureRecorder();
        for (var i = 0; i < count; i++)
        {
            recorder.DrawGlyphs(new GlyphRun(s_font, 12, [0, 0, 0], [new(20, 40), new(5000, 40), new(6000, 40)]), Colors.Red);
        }
        for (var frame = 0; frame < 20; frame++)
        {
            cache.BeginFrame();
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            if (frame == 0)
            {
                // A run with the hash code of another one is already kept here, with its two other glyphs. One process of about 15 has such a pair, and
                // more than a few pairs never happen.
                Assert.IsInRange(count, count + 2 * 10, builder.Instances.Count);
            }
        }
        Assert.AreEqual(3 * count, builder.Instances.Count); // A run that is kept has all its glyphs, also those outside of the view
    }

    [TestMethod]
    public void GlyphsThatAreNewInEachFrame_KeepTheirImages_AndAllocateNothing() => NewThread.Run(static () =>
    {
        // Each frame has other glyphs at other places. After some frames, each glyph has been at each quarter of a pixel.
        var cache = new TileCache(new());
        cache.ResetAtlas(1 << 14);
        var builder = new FrameBuilder(cache);
        var recorder = new PictureRecorder();
        var random = new RandomNumbers(1);
        var glyphs = new uint[40];
        var positions = new PointF64[glyphs.Length];
        var framesWithNewImages = 0;
        for (var i = 0; i < 200; i++)
        {
            Draw();
        }
        framesWithNewImages = 0;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 200; i++)
        {
            Draw();
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(0, framesWithNewImages);

        void Draw()
        {
            for (var i = 0; i < glyphs.Length; i++)
            {
                glyphs[i] = (uint)random.NextInt(s_paths.Length);
                positions[i] = new(i * 5 + random.NextInt(8) / 8.0, 40 + random.NextInt(10));
            }
            recorder.Clear();
            recorder.DrawGlyphs(new GlyphSpan(s_font, 12, glyphs, positions), Colors.Red);
            cache.BeginFrame();
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            Assert.IsInRange(1, glyphs.Length, builder.Instances.Count);
            framesWithNewImages += cache.NewEdges.IsEmpty ? 0 : 1;
            cache.OnUploaded();
            cache.OnAtlasWritten();
        }
    });

    [TestMethod]
    public void RunsWithTheSameHashCode_HaveTheirOwnImages()
    {
        // The hash code of an object has 26 bits, so two of about 10,000 runs have the same one. All of them have their first glyph at another place.
        var runs = new Dictionary<int, GlyphRun>();
        GlyphRun second;
        do
        {
            second = new(s_font, 12, [0, 0, 0], [new(20 + runs.Count % 400, 40 + runs.Count / 400), new(5000, 40), new(6000, 40)]);
        }
        while (runs.TryAdd(RuntimeHelpers.GetHashCode(second), second));
        var first = runs[RuntimeHelpers.GetHashCode(second)];

        var cache = new TileCache(new());
        cache.ResetAtlas(1 << 14);
        var builder = new FrameBuilder(cache);
        var expected = Build(new(cache), first.Slice(0, 1), second.Slice(0, 1));
        Assert.HasCount(2, expected);
        Assert.AreNotEqual(expected[0], expected[1]);

        // The frame builder takes the second run for the first one that comes back, so it keeps the second one at once, with the glyphs outside of the view.
        // The first one has to wait for its place.
        foreach (var count in (int[])[1 + 3, 1 + 3, 3 + 3, 3 + 3])
        {
            CollectionAssert.AreEqual(expected, Build(builder, first, second));
            Assert.AreEqual(count, builder.Instances.Count);
        }

        (Rect32, uint)[] Build(FrameBuilder builder, params GlyphRun[] runs)
        {
            var recorder = new PictureRecorder();
            foreach (var run in runs)
            {
                recorder.DrawGlyphs(run, Colors.Red);
            }
            cache.BeginFrame();
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            return GetImages(builder, s_view);
        }
    }

    [TestMethod]
    public void RunsThatComeBack_HaveTheImagesOfTheirGlyphs()
    {
        var random = new RandomNumbers(7);
        var cache = new TileCache(new());
        cache.ResetAtlas(1 << 14);
        var builder = new FrameBuilder(cache);
        var (imageCount, keptCount) = (0, 0);
        for (var i = 0; i < 300; i++)
        {
            // Some glyphs are empty, and some positions do not exist.
            var glyphs = Enumerable.Range(0, 1 + random.NextInt(20)).Select(_ => random.NextInt(6) == 0 ? 1000u : 0).ToArray();
            var run = new GlyphRun(s_font, random.Next(5, 60), glyphs, [.. glyphs.Select((_, j) => random.NextInt(20) == 0 ? new PointF64(double.NaN, 0) : new(j * random.Next(5, 10), random.Next(-3, 3)))]);
            var scale = Matrix3x2F64.CreateScale(random.NextInt(2) == 0 ? 1 : random.Next(0.5, 1));
            var clip = random.NextInt(3) == 0 ? new RectF64(random.Next(0, 20), random.Next(0, 20), random.Next(30, 60), random.Next(30, 60)) : new RectF64(-1000, -1000, 1000, 1000);
            var fraction = new PointF64(random.NextInt(8) / 8.0, random.NextInt(8) / 8.0);
            for (var frame = 0; frame < 5; frame++)
            {
                // The first frames look at each glyph, and the later ones only copy the run.
                var matrix = scale * Matrix3x2F64.CreateTranslation(random.NextInt(60) + fraction.X, random.NextInt(60) + fraction.Y);
                var actual = Build(run, matrix, clip);
                CollectionAssert.AreEqual(Build(run.Slice(0, run.Count - 1), run.Slice(run.Count - 1, 1), matrix, clip), actual, $"Run {i}, frame {frame}");
                imageCount += actual.Length;
                keptCount += frame > 1 ? actual.Length : 0;
            }
        }
        Assert.IsGreaterThan(1000, imageCount);
        Assert.IsGreaterThan(500, keptCount);

        (Rect32, uint)[] Build(params object[] arguments)
        {
            var (matrix, clip) = ((Matrix3x2F64)arguments[^2], (RectF64)arguments[^1]);
            var recorder = new PictureRecorder();
            using (recorder.Clip(clip))
            {
                foreach (var run in arguments[..^2])
                {
                    recorder.DrawGlyphs((GlyphRun)run, Colors.Red, matrix);
                }
            }
            cache.BeginFrame();
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            return GetImages(builder, Rect32.Intersect(clip.RoundOut(), s_view));
        }
    }

    // Where the images are that can be seen, with their places in the atlas.
    private static (Rect32, uint)[] GetImages(FrameBuilder builder, Rect32 pixels)
    {
        var images = new List<(Rect32, uint)>();
        foreach (var instance in builder.Instances)
        {
            if (instance.Draw >> 24 == (uint)GpuInstanceKind.Glyph)
            {
                var draw = builder.Draws[(int)(instance.Draw & 0xFFFFFF)];
                var rect = Rect32.FromSize(draw.X + (int)(instance.Place & 0xFFFF), draw.Y + (int)(instance.Place >> 16), (int)(instance.Data & 0xFFFF), (int)(instance.Data >> 16));
                if (!Rect32.Intersect(rect, pixels).IsEmpty)
                {
                    images.Add((rect, instance.First));
                }
            }
        }
        return [.. images];
    }

    [TestMethod]
    public void PaintsWithoutAPlace_EndTheFrame()
    {
        var recorder = new PictureRecorder();
        var gradient = new LinearGradient(new(0, 0), new(10, 0), Colors.Red, Colors.Blue);
        recorder.FillRect(new(-5, -5, 0, 0), gradient); // Nobody sees it, so it takes no place
        for (var i = 0; i < 20; i++)
        {
            recorder.FillRect(new(0, 0, 5, 5), gradient);
        }
        recorder.FillRect(new(0, 0, 5, 5), Colors.Red);

        // The frame has room for 16 paints and 32 draws. The draw with the last paint is still there.
        const int size = 1024;
        Assert.AreEqual(size, 16 * Unsafe.SizeOf<GpuPaint>());
        var builder = new FrameBuilder(new TileCache(new()), size);
        for (var frame = 0; frame < 2; frame++)
        {
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            Assert.AreEqual((16, 16), (builder.Paints.Paints.Length, builder.Draws.Count));
            Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, builder.GetResult());
        }
    }

    [TestMethod]
    public void ImagesWithoutAPlace_EndTheFrame()
    {
        // The frame has room for 16 paints. An image in nine parts needs 10 of them, and the copies of a picture count too.
        var image = Bitmap.Create(new(30, 30), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, 0, static (_, _) => { });
        var parts = new PictureRecorder();
        parts.DrawImage(image, new(0, 0, 50, 50), new() { NineSliceCenter = new(10, 10, 20, 20) });
        var picture = parts.Finish();
        Check((11, 2), recorder => recorder.DrawImage(image, new(0, 0, 5, 5)), recorder => recorder.Draw(picture), recorder => recorder.Draw(picture), recorder => recorder.FillRect(new(0, 0, 5, 5), Colors.Red));
        Check((10, 1), recorder => recorder.Draw(picture), recorder => recorder.Draw(picture), recorder => recorder.DrawImage(image, new(0, 0, 5, 5)));
        Check((16, 16), [.. Enumerable.Repeat<Action<PictureRecorder>>(recorder => recorder.DrawImage(image, new(0, 0, 5, 5)), 20)]);

        static void Check((int Paints, int Draws) expected, params Action<PictureRecorder>[] draws)
        {
            var recorder = new PictureRecorder();
            foreach (var draw in draws)
            {
                draw(recorder);
            }
            var builder = new FrameBuilder(new TileCache(new()), 1024);
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            Assert.AreEqual(expected, (builder.Paints.Paints.Length, builder.Draws.Count));
            Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, builder.GetResult());
        }
    }

    [TestMethod]
    public void PiecesWithoutAPlace_EndTheFrame()
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < 7; i++)
        {
            recorder.FillRect(new(0, 0, 5, 5), new SweepGradient(new(i, 0), s_stops));
        }

        // The frame has room for the pieces of 4 gradients. The next one draws nothing, and ends the frame.
        var count = new GradientPieces(new SweepGradient(new(0, 0), s_stops), BlendSpace.Linear).RecordCount;
        var builder = new FrameBuilder(new TileCache(new()), (uint)((5 * count - 1) * Unsafe.SizeOf<GpuGradientStop>()));
        for (var frame = 0; frame < 2; frame++)
        {
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            Assert.AreEqual((4 * count, 4, 5), (builder.Paints.Stops.Count, builder.Paints.Paints.Length, builder.Draws.Count));
            Assert.AreEqual(default, builder.Draws[4].Color);
            Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, builder.GetResult());
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(10)]
    [DataRow(80)]
    public void AFilterWithoutAPlaceForItsNumbers_LeavesOutItsLayer(double blur)
    {
        // A blur, a matrix and a color. Each frame has room for one number more, until all have a place. The last ones never go over the end.
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { Blur = blur, ColorMatrix = ColorMatrix.CreateSaturation(0.5), TintColor = Colors.Red, IsLuminanceMask = true }))
        {
            recorder.FillRect(new(10, 10, 50, 50), Colors.White);
        }
        var completeCount = 0;
        for (var room = 16; room < 256; room++)
        {
            var builder = new FrameBuilder(new TileCache(new()), (uint)(room * Unsafe.SizeOf<GpuGradientStop>()));
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            Assert.IsLessThanOrEqualTo(room, builder.Paints.Stops.Count);
            if (builder.GetResult().IsComplete)
            {
                completeCount++;
                Assert.IsGreaterThanOrEqualTo(6, builder.Paints.Stops.Count);
                Assert.AreNotEqual(0, builder.Draws.Count);
                continue;
            }
            Assert.AreEqual(0, completeCount, "A larger frame has room too");
            Assert.AreEqual(RenderLimitKinds.Shapes, builder.GetResult().OmittedBy);
            Assert.AreEqual(0, builder.Paints.Paints.Length);
        }
        Assert.IsTrue(completeCount is > 100 and < 240, $"{completeCount}");
    }

    [TestMethod]
    public void GradientsThatTakeTurns_HaveTheirPiecesOnce()
    {
        // As the rows of a list do.
        Gradient[] gradients = [new LinearGradient(new(0, 0), new(10, 0), s_stops), new SweepGradient(new(0, 0), s_stops), new RadialGradient(new(0, 0), 9, s_stops)];
        var recorder = new PictureRecorder();
        for (var i = 0; i < 300; i++)
        {
            recorder.FillRect(new(0, 0, 5, 5), gradients[i % 3]);
        }
        var count = new GradientPieces(gradients[0], BlendSpace.Linear).RecordCount;
        var builder = new FrameBuilder(new TileCache(new()));
        for (var frame = 0; frame < 2; frame++)
        {
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: false);
            Assert.AreEqual((3 * count, 300), (builder.Paints.Stops.Count, builder.Draws.Count));
            for (var i = 0; i < 300; i++)
            {
                Assert.AreEqual((uint)(i % 3 * count), builder.Paints.Paints[i].FirstStop);
            }
        }
    }

    [TestMethod]
    public void LargestBuffers_FitInTheByteSpanOfWriteTransient()
    {
        Check<GpuInstance>();
        Check<GpuClip>();
        Check<GpuShape>();

        static void Check<T>() where T : unmanaged
        {
            var count = FrameBuilder.GetMaxCount<T>(uint.MaxValue);
            Assert.IsLessThanOrEqualTo((long)int.MaxValue, (long)count * Unsafe.SizeOf<T>());
        }
    }

    [TestMethod]
    public void SmallBuffers_AreNeverTooFull()
    {
        const int size = 1 << 14;
        var cache = new TileCache(new());
        var builder = new FrameBuilder(cache, size);
        var random = new RandomNumbers(3);
        for (var frame = 0; frame < 100; frame++)
        {
            Build(builder, cache, CreatePicture(random, frame, count: random.NextInt(500)), hasDepth: frame % 2 == 0);
            Assert.IsLessThanOrEqualTo(size, builder.Instances.Count * Unsafe.SizeOf<GpuInstance>());
            Assert.IsLessThanOrEqualTo(size, builder.Solids.Count * Unsafe.SizeOf<GpuInstance>());
            Assert.IsLessThanOrEqualTo(size, builder.Draws.Count * Unsafe.SizeOf<GpuDraw>());
            Assert.IsLessThanOrEqualTo(size, builder.Clips.Count * Unsafe.SizeOf<GpuClip>());
            Assert.IsLessThanOrEqualTo(size, builder.Shapes.Count * Unsafe.SizeOf<GpuShape>());
            Assert.IsLessThanOrEqualTo(size, builder.Paints.Paints.Length * Unsafe.SizeOf<GpuPaint>());
            Assert.IsLessThanOrEqualTo(size, cache.NewEdges.Length * Unsafe.SizeOf<TileEdge>());
            cache.OnUploaded();
        }

        // What did not fit is there as soon as there is enough place.
        var recorder = new PictureRecorder();
        for (var i = 0; i < s_paths.Length; i++)
        {
            recorder.Fill(s_paths[i], Colors.White, Matrix3x2F64.CreateTranslation(0.5, 0.5));
        }
        cache.BeginFrame();
        builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: true);
        cache.OnUploaded();
        var instances = 0;
        for (var i = 0; i < s_paths.Length; i++)
        {
            recorder.Clear();
            recorder.Fill(s_paths[i], Colors.White, Matrix3x2F64.CreateTranslation(0.5, 0.5));
            cache.BeginFrame();
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: true);
            cache.OnUploaded();
            Assert.AreNotEqual(0, builder.Instances.Count);
            instances += builder.Instances.Count;
        }
        Assert.IsGreaterThan(size / Unsafe.SizeOf<GpuInstance>(), instances);
    }

    /// <summary>A backdrop in open layers needs room for its steps and for the copy of these layers with their clips, all at the same time.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OpenLayers_NeverFillABufferTooMuch(bool isOfLayer)
    {
        var size = isOfLayer ? 12288 : 6144; // A graph asks for the stops of a blur in each of its passes
        var cache = new TileCache(new());
        var builder = new FrameBuilder(cache, (uint)size);
        var recorder = new PictureRecorder();
        var path = new PathBuilder().AddEllipse(new(0, 0, 80, 60)).AddEllipse(new(20, 20, 60, 40)).Build();
        var (omitted, complete) = (0, 0);
        for (var count = 0; count < size / 32; count++)
        {
            foreach (var isClipped in (bool[])[false, true])
            {
                recorder.Clear();
                for (var i = 0; i < count; i++)
                {
                    using var clip = isClipped ? recorder.Clip(new RectF64(0.5 + i, 0.5, 300, 60)) : default;
                    recorder.FillRect(new(i, 0, i + 1, 1), Colors.White);
                }
                using (recorder.Clip(path))
                using (recorder.Layer(new LayerOptions { IsOpenToBackdrops = true, IsCutOnce = true }))
                {
                    recorder.FillRect(new(0, 0, 80, 60), Colors.Red);
                    using (recorder.Clip(new RoundedRectF64(new(10.5, 10.5, 70, 50), 8)))
                    using (recorder.Layer(new LayerOptions { IsOpenToBackdrops = true, IsCutOnce = true }))
                    {
                        recorder.FillRect(new(0, 0, 80, 60), Colors.Blue);
                        if (isOfLayer)
                        {
                            recorder.Layer(new LayerOptions { BackdropFilter = new BlurFilter(4), BackdropArea = new(new(4, 4, 60, 50), 0) }).Dispose();
                        }
                        else
                        {
                            recorder.DrawBackdrop(new RectF64(4, 4, 60, 50), new Backdrop { Blur = 4 });
                        }
                    }
                }
                Build(builder, cache, recorder.Finish(), hasDepth: count % 2 == 0);
                (omitted, complete) = builder.GetResult() == default ? (omitted, complete + 1) : (omitted + 1, complete);
                var text = $"{count} shapes, {(isClipped ? "each in a clip" : "without clips")}";
                Assert.IsLessThanOrEqualTo(size, builder.Instances.Count * Unsafe.SizeOf<GpuInstance>(), text);
                Assert.IsLessThanOrEqualTo(size, builder.Draws.Count * Unsafe.SizeOf<GpuDraw>(), text);
                Assert.IsLessThanOrEqualTo(size, builder.Clips.Count * Unsafe.SizeOf<GpuClip>(), text);
                Assert.IsLessThanOrEqualTo(size, builder.Shapes.Count * Unsafe.SizeOf<GpuShape>(), text);
                Assert.IsLessThanOrEqualTo(size, builder.Paints.Paints.Length * Unsafe.SizeOf<GpuPaint>(), text);
                cache.OnUploaded();
            }
        }
        Assert.IsGreaterThan(20, omitted);
        Assert.IsGreaterThan(20, complete);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFrameWithoutRoom_LeavesNothingIncompleteInTheCache(bool hasDepth)
    {
        // The first frame has room for a few shapes only. The next one has the same picture and the same cache, and is as complete as with a new one.
        var random = new RandomNumbers(9);
        var picture = CreatePicture(random, frame: 1, count: 300);
        var (cache, otherCache) = (CreateCache(), CreateCache());
        foreach (var size in new uint[] { 192, 1 << 10, 1 << 12, 1 << 14 })
        {
            var small = new FrameBuilder(cache, size);
            Build(small, cache, picture, hasDepth);
            Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, small.GetResult(), $"{size} bytes");
            cache.OnUploaded();
            cache.OnAtlasWritten();

            // The same builder does not remember it either.
            Build(small, cache, Picture.Empty, hasDepth);
            Assert.AreEqual(default, small.GetResult());
        }
        var (builder, otherBuilder) = (new FrameBuilder(cache), new FrameBuilder(otherCache));
        Build(builder, cache, picture, hasDepth);
        Build(otherBuilder, otherCache, picture, hasDepth);
        Assert.AreEqual(default, builder.GetResult());
        Assert.AreEqual(GetCounts(otherBuilder), GetCounts(builder));

        static TileCache CreateCache()
        {
            var cache = new TileCache(new());
            cache.ResetAtlas(AtlasStore.DefaultMinCapacity);
            return cache;
        }

        static (int, int, int, int, int, int) GetCounts(FrameBuilder builder)
            => (builder.Instances.Count, builder.Solids.Count, builder.Draws.Count, builder.Clips.Count, builder.Shapes.Count, builder.Paints.Paints.Length);
    }

    private static void Build(FrameBuilder builder, TileCache cache, Picture picture, bool hasDepth)
    {
        if (cache.BeginFrame() || cache.EdgeCount > 20_000)
        {
            cache.Compact(int.MaxValue);
        }
        builder.Build(picture.Content, Matrix3x2F64.Identity, s_view, hasDepth);
    }

    private static void CheckSame(FrameBuilder expected, FrameBuilder actual)
    {
        CheckSame<GpuInstance>(expected.Instances.AsSpan(), actual.Instances.AsSpan());
        CheckSame<GpuInstance>(expected.Solids.AsSpan(), actual.Solids.AsSpan());
        CheckSame<GpuDraw>(expected.Draws.AsSpan(), actual.Draws.AsSpan());
        CheckSame<GpuClip>(expected.Clips.AsSpan(), actual.Clips.AsSpan());
        CheckSame<GpuShape>(expected.Shapes.AsSpan(), actual.Shapes.AsSpan());
        CheckSame<GpuPaint>(expected.Paints.Paints, actual.Paints.Paints);
    }

    private static void CheckSame<T>(ReadOnlySpan<T> expected, ReadOnlySpan<T> actual) where T : unmanaged
    {
        Assert.AreEqual(expected.Length, actual.Length);
        Assert.AreEqual(-1, FindDifference(MemoryMarshal.AsBytes(expected), MemoryMarshal.AsBytes(actual)));

        static int FindDifference(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual)
        {
            var same = expected.CommonPrefixLength(actual);
            return same == expected.Length ? -1 : same;
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeepPictures_GiveTheSameFrame(bool hasDepth)
    {
        const int levels = 10;
        var (cache, otherCache, recorder) = (new TileCache(new()), new TileCache(new()), new PictureRecorder());
        var (builder, otherBuilder) = (new FrameBuilder(cache), new FrameBuilder(otherCache));
        for (var seed = 0; seed < 50; seed++)
        {
            new RandomScene(seed, new(s_view.Width, s_view.Height), 40, RandomSceneParts.All & ~RandomSceneParts.AnyImages).Record(recorder);
            var picture = recorder.Finish();
            var deep = picture;
            for (var i = 0; i < levels; i++)
            {
                recorder.Draw(deep);
                deep = recorder.Finish();
            }
            Build(builder, cache, picture, hasDepth);
            Build(otherBuilder, otherCache, deep, hasDepth);
            Assert.AreNotEqual(0, builder.Draws.Count);
            CheckSame(builder, otherBuilder);
            cache.OnUploaded();
            otherCache.OnUploaded();
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DeepPicturesAndLayers_FitOntoASmallStack(bool isBlurred)
    {
        // Each picture has a layer that has the next picture. Where the stack ends, the rest is not drawn, and nothing else happens.
        var options = isBlurred ? new LayerOptions { Blur = 1 } : new LayerOptions { Opacity = 0.99f, BlendMode = BlendMode.Overlay };
        var recorder = new PictureRecorder();
        var picture = Record(new PictureRecorder());
        for (var i = 1; i < Picture.MaxDepth; i++)
        {
            using (recorder.Layer(options))
            {
                recorder.FillRect(new(0, 0, 200, 200), Colors.Green);
                recorder.Draw(picture);
            }
            picture = recorder.Finish();
        }

        var all = CountDraws(NewThread.LargeStack);
        var some = CountDraws(200 << 10);
        Assert.IsGreaterThan(0, some);
        Assert.IsLessThanOrEqualTo(all, some);

        int CountDraws(int stackSize) => NewThread.Run(stackSize, () =>
        {
            var builder = new FrameBuilder(new TileCache(new()));
            builder.Build(picture.Content, Matrix3x2F64.Identity, s_view, hasDepth: true);
            return builder.Draws.Count;
        });

        static Picture Record(PictureRecorder recorder)
        {
            recorder.FillRect(new(10, 10, 60, 60), Colors.Red);
            return recorder.Finish();
        }
    }

    // Paths that come back and new ones, between formula shapes, some of them in a clip.
    private static Picture CreatePicture(RandomNumbers random, int frame, int count = 60)
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < count; i++)
        {
            Paint paint = Color.FromLinear(0.1f, 0.2f, 0.3f, random.NextInt(2) == 0 ? 1 : 0.5f);
            if (random.NextInt(3) == 0)
            {
                paint = new LinearGradient(new(0, 0), new(random.Next(10, 100), 50), Colors.Red, Colors.Blue.WithAlpha(random.NextInt(2) == 0 ? 1 : 0.3f));
            }
            var path = s_paths[random.NextInt(s_paths.Length)];
            var matrix = Matrix3x2F64.CreateScale(random.NextInt(2) == 0 ? 1 : 1 + frame * 0.01) * Matrix3x2F64.CreateTranslation(random.NextInt(400), random.NextInt(300));
            using var outerClip = random.NextInt(6) switch
            {
                0 => recorder.Clip(s_paths[random.NextInt(s_paths.Length)], Matrix3x2F64.CreateScale(4)),
                1 => recorder.ClipOut(path, matrix),
                _ => default,
            };
            using var clip = random.NextInt(4) switch
            {
                0 => recorder.Clip(new RectF64(100, 50, 300, 250)),
                1 => recorder.Clip(new RoundedRectF64(new RectF64(100, 50, 300.5, 250), 30)),
                _ => default,
            };
            switch (random.NextInt(6))
            {
                case 5:
                    recorder.DrawGlyphs(new(s_font, 1000, [(uint)random.NextInt(s_paths.Length), 77, (uint)random.NextInt(s_paths.Length)], [new(0, 0), new(10, 0), new(40.5, 10)]), paint, matrix);
                    break;
                case 0:
                    recorder.FillRoundedRect(new(new RectF64(10, 10, 80, 60), 9), paint, matrix);
                    break;
                case 1:
                    recorder.StrokeRect(new(10, 10, 80, 60), new Stroke(3) { Dashes = [10, 5] }, paint, matrix);
                    break;
                case 2:
                    recorder.Stroke(path, new Stroke(3), paint, matrix);
                    break;
                default:
                    recorder.Fill(path, paint, matrix);
                    break;
            }
        }
        return recorder.Finish();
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
