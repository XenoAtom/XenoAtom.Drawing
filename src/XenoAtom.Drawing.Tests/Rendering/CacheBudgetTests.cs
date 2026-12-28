using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors;

[TestClass]
public sealed class CacheBudgetTests
{
    private static readonly Rect32 s_bounds = new(0, 0, 96, 64);
    private static readonly RenderOptions s_options = new() { Background = Colors.White };

    [TestMethod]
    public void DefaultsAndInvalidBudgets()
    {
        Assert.AreEqual(default(CacheBudgets), new CacheBudgets { Images = null, Shapes = null, Layers = null });
        Assert.AreNotEqual(default(CacheBudgets), new CacheBudgets { Images = 0 });
        Assert.AreEqual(256L << 20, new LiveImages().MaxBytesOfPictures);
        Assert.AreEqual(64 << 20, CellLimits.Default.GlyphBytes);
        Assert.AreEqual(64L << 20, new GlyphPaintings().MaxSize);
        Assert.AreEqual(512L << 20, (long)CellLimits.Default.SurfacePixels * LightSurface.BytesPerPixel);
        Check(nameof(CacheBudgets.Images), () => new CacheBudgets { Images = -1 });
        Check(nameof(CacheBudgets.Shapes), () => new CacheBudgets { Shapes = long.MinValue });
        Check(nameof(CacheBudgets.Layers), () => new CacheBudgets { Layers = -1 });

        static void Check(string name, Action create)
        {
            var error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(create);
            Assert.AreEqual(name, error.ParamName);
            StringAssert.Contains(error.Message, name);
        }
    }

    [TestMethod]
    [DataRow(0L)]
    [DataRow(1L)]
    public void OneByteKeepsOneGrayPixel(long bytes)
    {
        var renderer = new BitmapRenderer(new CacheBudgets { Images = bytes });
        var gray = new WritableBitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
        var target = new WritableBitmap(s_bounds.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var recorder = new PictureRecorder();
        recorder.DrawImage(gray, s_bounds);
        renderer.Render(target, recorder, s_options);
        Assert.AreEqual(bytes, renderer.CachedImageBytes);
    }

    [TestMethod]
    public void TheImageBudgetReleasesTheCopyOnTheHeap()
    {
        const int bytes = 2048 * 1024 * 4;
        var source = new WritableBitmap(new(2048, 1024), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var target = new WritableBitmap(s_bounds.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var recorder = new PictureRecorder();
        recorder.DrawImage(source, s_bounds, new ImageOptions { Filter = ImageFilter.Nearest });
        var picture = recorder.Finish();
        Assert.IsGreaterThan(bytes / 2, Kept(bytes));
        Assert.IsLessThan(bytes / 2, Kept(bytes - 1));

        // As in BitmapRendererMemoryTests, use the median to allow for other threads of the test host.
        long Kept(long budget)
        {
            var renderer = new BitmapRenderer(new CacheBudgets { Images = budget }) { MaxThreads = 1 };
            var rounds = new long[5];
            for (var i = 0; i < rounds.Length; i++)
            {
                renderer.Render(target, picture, s_options);
                var used = GC.GetTotalMemory(forceFullCollection: true);
                renderer.Trim();
                rounds[i] = used - GC.GetTotalMemory(forceFullCollection: true);
            }
            return rounds.Order().ElementAt(2);
        }
    }

    [TestMethod]
    public void SmallGlyphsCanUseTheWholeShapeBudget()
    {
        var font = new OutlineGlyph();
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(new GlyphRun(font, 24, [1u], [new(10, 40)]), Colors.Black);
        var picture = recorder.Finish();
        var target = new WritableBitmap(s_bounds.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var normal = new BitmapRenderer();
        normal.Render(target, picture, s_options);
        var needed = normal.CachedShapeBytes;
        Assert.IsGreaterThan(0L, needed);
        var renderer = new BitmapRenderer(new CacheBudgets { Shapes = needed });
        var before = font.Count;
        Assert.AreEqual(default(RenderResult), renderer.Render(target, picture, s_options));
        var count = font.Count;
        Assert.IsGreaterThan(before, count);
        Assert.AreEqual(needed, renderer.CachedShapeBytes);
        Assert.AreEqual(default(RenderResult), renderer.Render(target, picture, s_options));
        Assert.AreEqual(count, font.Count);

        var smaller = new BitmapRenderer(new CacheBudgets { Shapes = needed - 1 });
        smaller.Render(target, picture, s_options);
        Assert.AreEqual(0L, smaller.CachedShapeBytes);
    }

    [TestMethod]
    [DataRow(1_300_000)]
    [DataRow(1_700_000)]
    public void SmallGlyphsOfManySizesStayWithinTheirLimit(int limit)
    {
        var renderer = new BitmapRenderer(CellLimits.Default with { GlyphBytes = limit });
        var target = new WritableBitmap(s_bounds.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var font = new OutlineGlyph();
        var recorder = new PictureRecorder();
        var largest = 0L;
        for (var i = 0; i < 2000; i++)
        {
            recorder.DrawGlyphs(new GlyphRun(font, 40 + i * 0.01, [1u], [new(10, 62)]), Colors.Black);
            Assert.AreEqual(default(RenderResult), renderer.Render(target, recorder.Finish(), s_options));
            largest = Math.Max(largest, renderer.CachedShapeBytes);
        }

        // Each size has an image of at least 40 x 40 bytes and two entries of 64, which are less than a tenth of it.
        Assert.IsGreaterThan(limit * 0.9, largest);
        Assert.IsLessThanOrEqualTo(limit * 1.1, largest);
    }

    private sealed class OutlineGlyph : GlyphSource
    {
        public int Count { get; private set; }

        public override GlyphKind GetKind(uint glyph) => GlyphKind.Outline;

        public override RectF64 GetBounds(uint glyph) => new(0, -1, 1, 0);

        public override bool TryGetOutline(uint glyph, PathBuilder builder)
        {
            Count++;
            builder.AddEllipse(GetBounds(glyph));
            return true;
        }
    }

    [TestMethod]
    public void CopiesAndTheirLevelsShareOneBudget()
    {
        const int bytes = 96 * 64 * 4;
        var source = new WritableBitmap(s_bounds.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var target = new WritableBitmap(s_bounds.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var recorder = new PictureRecorder();
        recorder.DrawImage(source, s_bounds);
        var renderer = new BitmapRenderer(new CacheBudgets { Images = bytes });
        renderer.Render(target, recorder, s_options);
        Assert.AreEqual((long)bytes, renderer.CachedImageBytes);
        recorder.DrawImage(source, new(0, 0, 24, 16), new ImageOptions { Filter = ImageFilter.LinearMipmap });
        renderer.Render(target, recorder, s_options);
        Assert.AreEqual(0L, renderer.CachedImageBytes);
        recorder.Clear();
        for (var i = 0; i < 3; i++)
        {
            recorder.DrawImage(new WritableBitmap(s_bounds.Size, source.Format, source.Alpha), s_bounds);
            renderer.Render(target, recorder, s_options);
            Assert.AreEqual((long)bytes, renderer.CachedImageBytes);
        }
    }

    [TestMethod]
    [DataRow(0L)]
    [DataRow(1L)]
    [DataRow(65536L)]
    [DataRow(long.MaxValue)]
    public void BudgetsApplyAfterTheWholeFrameAndSurviveTrim(long limit)
    {
        var recorder = new PictureRecorder();
        recorder.DrawImage(new WritableBitmap(s_bounds.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), s_bounds);
        using (recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            recorder.Draw(ExpensivePictures.Find("glyphs")!.Create(16, s_bounds.Size));
        }
        var image = new PictureImage(recorder.Finish(), s_bounds, s_bounds.Size);
        recorder.DrawImage(image, s_bounds);
        recorder.Draw(ExpensivePictures.Find("glyphs")!.Create(20, s_bounds.Size));
        var picture = recorder.Finish();
        var target = new WritableBitmap(s_bounds.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var normal = new BitmapRenderer();
        var result = normal.Render(target, picture, s_options);
        Assert.AreEqual(default(RenderResult), result);
        var expected = target.ToBitmap().Pixels.ToArray();
        Assert.IsGreaterThan(0L, normal.CachedShapeBytes);
        Assert.IsGreaterThan(0L, normal.CachedLayerBytes);
        Assert.IsGreaterThan(0L, normal.CachedImageBytes);
        var renderer = new BitmapRenderer(new CacheBudgets { Images = limit, Shapes = limit, Layers = limit });
        for (var i = 0; i < 4; i++)
        {
            if (i == 2)
            {
                renderer.Trim();
            }
            Assert.AreEqual(result, renderer.Render(target, picture, s_options));
            Assert.IsTrue(target.ToBitmap().Pixels.SequenceEqual(expected));
            Assert.IsLessThanOrEqualTo(limit, renderer.CachedImageBytes);
            Assert.IsLessThanOrEqualTo(limit, renderer.CachedShapeBytes);
            Assert.IsLessThanOrEqualTo(limit, renderer.CachedLayerBytes);
            if (limit == long.MaxValue)
            {
                Assert.AreEqual(normal.CachedImageBytes, renderer.CachedImageBytes);
                Assert.AreEqual(normal.CachedShapeBytes, renderer.CachedShapeBytes);
                Assert.AreEqual(normal.CachedLayerBytes, renderer.CachedLayerBytes);
            }
        }
    }

    [TestMethod]
    public void PaintingBudgetIncludesTheRecordingOfEachBitmap()
    {
        var font = new BitmapGlyph();
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(new GlyphRun(font, 24, [1u], [new(10, 40)]), Colors.Black);
        var target = new WritableBitmap(s_bounds.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var renderer = new BitmapRenderer(new CacheBudgets { Shapes = 1024 });
        renderer.Render(target, recorder, s_options);
        var before = font.Count;
        Assert.IsGreaterThan(0, before);
        renderer.Render(target, recorder, s_options);
        Assert.IsGreaterThan(before, font.Count);

        // A painting can exceed its half and still fit alongside the small glyphs.
        var normal = new BitmapRenderer();
        normal.Render(target, recorder, s_options);
        var fits = new BitmapRenderer(new CacheBudgets { Shapes = normal.CachedShapeBytes });
        fits.Render(target, recorder, s_options);
        var kept = font.Count;
        fits.Render(target, recorder, s_options);
        Assert.AreEqual(kept, font.Count);
    }

    private sealed class BitmapGlyph : GlyphSource
    {
        public int Count { get; private set; }
        public override GlyphKind GetKind(uint glyph) => GlyphKind.Painting;
        public override RectF64 GetBounds(uint glyph) => new(0, -1, 1, 0);
        public override bool TryGetOutline(uint glyph, PathBuilder builder) => false;

        public override bool TryPaint(uint glyph, IGlyphPainter painter)
        {
            Count++;
            var bitmap = GlyphBitmap.FromBgra8PremultipliedEncoded(new byte[] { 0, 0, 255, 255 }, new(1, 1), GetBounds(glyph));
            for (var i = 0; i < 64; i++)
            {
                painter.DrawBitmap(bitmap);
            }
            return true;
        }
    }

    [TestMethod]
    public void DefaultBudgetsAllocateNothingAfterWarmup()
    {
        var renderer = new BitmapRenderer(new CacheBudgets()) { MaxThreads = 1 };
        var picture = ExpensivePictures.Find("small blurs")!.Create(3, s_bounds.Size);
        var target = new WritableBitmap(s_bounds.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        renderer.Render(target, picture, s_options);
        renderer.Render(target, picture, s_options);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10; i++)
        {
            renderer.Render(target, picture, s_options);
        }
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
