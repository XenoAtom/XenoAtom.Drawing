using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors;

/// <summary>The renderer without a GPU counts the same on each computer, so these are exact numbers.</summary>
[TestClass]
public sealed class RenderStatisticsTests
{
    private static readonly RenderOptions s_options = new() { Background = Colors.White };

    [TestMethod]
    public void OnlyWhoAsks_GetsNumbers()
    {
        var (renderer, target, picture) = (new BitmapRenderer(), CreateTarget(), CountedPicture.Create(new CountedPicture.Letters()));
        Assert.IsFalse(renderer.CollectsStatistics);
        renderer.Render(target, picture, s_options);
        Assert.IsNull(renderer.LastStatistics);
        renderer.CollectsStatistics = true;
        Assert.IsNull(renderer.LastStatistics);
        renderer.Render(target, picture, s_options);
        Assert.AreEqual(2, renderer.LastStatistics!.Value.FrameNumber, "The frames before count too");
        renderer.CollectsStatistics = true; // Changes nothing
        Assert.IsNotNull(renderer.LastStatistics);
        renderer.CollectsStatistics = false;
        Assert.IsNull(renderer.LastStatistics);
        renderer.Render(target, picture, s_options);
        renderer.CollectsStatistics = true;
        renderer.Render(target, picture, s_options);
        Assert.AreEqual(4, renderer.LastStatistics!.Value.FrameNumber);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(8)]
    public void EachKindOfWork_IsCounted(int threads)
    {
        var renderer = new BitmapRenderer { CollectsStatistics = true, MaxThreads = threads };
        var picture = CountedPicture.Create(new CountedPicture.Letters());
        var target = CreateTarget();
        renderer.Render(target, picture, s_options);
        var first = renderer.LastStatistics!.Value;
        Assert.AreEqual(1, first.FrameNumber);

        // 3 shapes, 3 glyphs, 2 and 1 rectangles in layers, the blurred picture of the second one, the backdrop, and 3 rectangles in clips
        Assert.AreEqual(3 + 3 + 3 + 1 + 1 + 3, first.DrawCalls);
        Assert.AreEqual(3, first.Layers);
        Assert.AreEqual(3, first.Clips); // With the shape of the backdrop, and without the one that hides nothing
        Assert.AreEqual(1, first.NewGlyphs);
        Assert.AreEqual(CountedPicture.GlyphCount - 1, first.ReusedGlyphs);
        Assert.AreEqual(2, first.NewShapes);
        Assert.AreEqual(0, first.ReusedShapes);
        Assert.AreEqual(target.Size, first.TargetSize);
        Assert.AreEqual(160 * 112, first.TargetPixels);
        Assert.AreEqual(160 * 112, first.DrawnPixels);

        renderer.Render(target, picture, s_options);
        var second = renderer.LastStatistics!.Value;
        Assert.AreEqual(first with { FrameNumber = 2, NewGlyphs = 0, ReusedGlyphs = CountedPicture.GlyphCount }, second);
    }

    [TestMethod]
    public void AnArea_SaysWhichPixelsWereDrawn()
    {
        var (renderer, target, picture) = (new BitmapRenderer { CollectsStatistics = true }, CreateTarget(), CountedPicture.Create(new CountedPicture.Letters()));
        renderer.Render(target, picture, s_options with { Area = new Rect32(150, 100, 1000, 1000) });
        var corner = renderer.LastStatistics!.Value;
        Assert.AreEqual(10 * 12, corner.DrawnPixels);
        Assert.AreEqual(160 * 112, corner.TargetPixels);
        Assert.AreEqual(new PixelArea(new Rect32(150, 100, 160, 112)), corner.Area);
        Assert.AreEqual(0, corner.DrawCalls);

        // The rectangles are far from each other, so they stay two, and each is drawn alone
        var wide = new WritableBitmap(new(2000, 40), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 2000, 20), Colors.Red);
        renderer.Render(wide, recorder, s_options with { Area = PixelArea.Empty.Union(new Rect32(0, 0, 10, 40)).Union(new Rect32(1900, 0, 1910, 40)) });
        var both = renderer.LastStatistics!.Value;
        Assert.AreEqual(2, both.Area.Count);
        Assert.AreEqual(2 * 10 * 40, both.DrawnPixels);
        Assert.AreEqual(2, both.DrawCalls);

        renderer.Render(target, picture, s_options);
        renderer.Render(target, picture, s_options with { Area = PixelArea.Empty });
        var none = renderer.LastStatistics!.Value;
        Assert.AreEqual(4, none.FrameNumber);
        Assert.AreEqual(0, none.DrawnPixels);
        Assert.AreEqual(0, none.DrawCalls);
        Assert.IsGreaterThan(0, none.ShapeCache.Entries, "The caches still have what the frame before left");
    }

    [TestMethod]
    public void WhatAnOpaqueRectangleHides_IsNotCounted()
    {
        var recorder = new PictureRecorder();
        recorder.FillEllipse(new(4, 4, 50, 50), Colors.Blue);
        using (recorder.Layer(0.5))
        {
            recorder.FillRect(new(4, 30, 30, 50), Colors.Red);
            recorder.FillRect(new(20, 40, 50, 60), Colors.Green);
        }
        recorder.FillRect(new(0, 0, 160, 112), Colors.White);
        recorder.FillRect(new(4, 30, 30, 50), Colors.Red);
        var renderer = new BitmapRenderer { CollectsStatistics = true };
        renderer.Render(CreateTarget(), recorder, s_options);
        Assert.AreEqual(2, renderer.LastStatistics!.Value.DrawCalls);
        Assert.AreEqual(0, renderer.LastStatistics!.Value.Layers);
    }

    [TestMethod]
    public void AFrameThatThrows_HasNoNumbers()
    {
        var (renderer, target, picture) = (new BitmapRenderer { CollectsStatistics = true }, CreateTarget(), CountedPicture.Create(new CountedPicture.Letters()));
        renderer.Render(target, picture, s_options);
        Assert.IsNotNull(renderer.LastStatistics);
        using var source = new CancellationTokenSource();
        var checks = 0;
        renderer.OnCancellationCheck = () =>
        {
            if (++checks == 4)
            {
                source.Cancel();
            }
        };
        Assert.ThrowsExactly<OperationCanceledException>(() => renderer.Render(target, picture, s_options, source.Token));
        Assert.IsNull(renderer.LastStatistics);
        renderer.OnCancellationCheck = null;
        renderer.Render(target, picture, s_options);
        Assert.AreEqual(3, renderer.LastStatistics!.Value.FrameNumber);
    }

    [TestMethod]
    public void TheCaches_SayWhatTheyHaveAndLose()
    {
        var renderer = new BitmapRenderer { CollectsStatistics = true };
        var target = CreateTarget();
        var recorder = new PictureRecorder();
        recorder.DrawImage(new WritableBitmap(new(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), new RectF64(0, 0, 16, 16));
        recorder.Draw(CountedPicture.Create(new CountedPicture.Letters()));
        var picture = recorder.Finish();
        renderer.Render(target, picture, s_options);
        var first = renderer.LastStatistics!.Value;
        Assert.AreEqual(new CacheStatistics { Bytes = 16 * 16 * 4, Entries = 1 }, first.ImageCache);
        Assert.AreEqual(renderer.CachedShapeBytes, first.ShapeCache.Bytes);
        Assert.AreEqual(1, first.ShapeCache.Entries);
        Assert.AreEqual(renderer.CachedLayerBytes, first.LayerCache.Bytes);
        Assert.AreEqual(1, first.LayerCache.Entries);

        // Everything leaves, and the next frame makes it again
        renderer.Trim();
        renderer.Render(target, picture, s_options);
        var second = renderer.LastStatistics!.Value;
        Assert.AreEqual(1, second.ImageCache.Evicted);
        Assert.AreEqual(1, second.ShapeCache.Evicted);
        Assert.AreEqual(1, second.LayerCache.Evicted);
        Assert.AreEqual(1, second.ImageCache.Entries);
        Assert.AreEqual(1, second.NewGlyphs);

        // A copy that nobody draws leaves after some frames, once
        var evicted = 0;
        for (var i = 0; i < 40; i++)
        {
            renderer.Render(target, new PictureRecorder(), s_options);
            evicted += renderer.LastStatistics!.Value.ImageCache.Evicted;
        }
        Assert.AreEqual(1, evicted);
        Assert.AreEqual(default, renderer.LastStatistics!.Value.ImageCache);

        // Only what leaves from now on counts
        renderer.CollectsStatistics = false;
        renderer.Trim();
        renderer.CollectsStatistics = true;
        renderer.Render(target, picture, s_options);
        Assert.AreEqual(0, renderer.LastStatistics!.Value.ShapeCache.Evicted);
    }

    [TestMethod]
    public void BudgetsOfZero_ThrowOutWhatTheFrameMade()
    {
        var renderer = new BitmapRenderer(new CacheBudgets { Images = 0, Shapes = 0, Layers = 0 }) { CollectsStatistics = true };
        var recorder = new PictureRecorder();
        recorder.DrawImage(new WritableBitmap(new(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), new RectF64(0, 0, 16, 16));
        recorder.Draw(CountedPicture.Create(new CountedPicture.Letters()));
        for (var i = 0; i < 3; i++)
        {
            renderer.Render(CreateTarget(), recorder, s_options);
            var statistics = renderer.LastStatistics!.Value;
            var empty = new CacheStatistics { Evicted = 1 };
            Assert.AreEqual(empty, statistics.ImageCache);
            Assert.AreEqual(empty, statistics.ShapeCache);
            Assert.AreEqual(empty, statistics.LayerCache);
            Assert.AreEqual(1, statistics.NewGlyphs, "It was made before it left");
        }
    }

    [TestMethod]
    public void ASurface_IsAFrameToo()
    {
        var renderer = new BitmapRenderer { CollectsStatistics = true };
        using var surface = renderer.CreateSurface(new(40, 30));
        var recorder = new PictureRecorder();
        recorder.FillRect(new(1, 1, 9, 9), Colors.Red);
        surface.Render(recorder);
        var statistics = renderer.LastStatistics!.Value;
        Assert.AreEqual(1, statistics.DrawCalls);
        Assert.AreEqual(40 * 30, statistics.TargetPixels);
    }

    [TestMethod]
    public void AGlyphThatIsDiscarded_IsNotMade()
    {
        // A frame that finds the cache full begins again. What waits then has no bytes yet.
        var glyphs = new CellGlyphs(1 << 20, new GlyphPaintings(), SharedWork.DefaultCostPerHelper);
        var letters = new CountedPicture.Letters();
        var matrix = Matrix3x2F64.CreateScale(16);
        foreach (var order in new[] { SubpixelOrder.None, SubpixelOrder.Rgb })
        {
            var made = glyphs.MadeCount;
            var look = new GlyphLook(order, IsFitted: false);
            var strike = glyphs.GetStrike(letters, matrix, look);
            var index = glyphs.GetIndex(strike, letters, 1, 0, matrix, look);
            Assert.IsTrue(glyphs.TryUse(index, letters, 1, 0, matrix, look));
            glyphs.DiscardWaiting();
            Assert.AreEqual(made, glyphs.MadeCount);
            Assert.IsTrue(glyphs.TryUse(index, letters, 1, 0, matrix, look));
            glyphs.Complete();
            Assert.AreEqual(made + 1, glyphs.MadeCount);
        }
    }

    [TestMethod]
    public void WhatContinuesItsTarget_OnlyDrawsWhatItCanChange()
    {
        var renderer = new BitmapRenderer { CollectsStatistics = true };
        var recorder = new PictureRecorder();
        recorder.FillRect(new(1, 1, 9, 6), Colors.Red);
        renderer.Render(CreateTarget(), recorder, new RenderOptions { ContinuesTarget = true });
        Assert.AreEqual(new PixelArea(new Rect32(0, 0, 11, 8)), renderer.LastStatistics!.Value.Area);
        Assert.AreEqual(160 * 112, renderer.LastStatistics!.Value.TargetPixels);

        using var surface = renderer.CreateSurface(new(40, 30));
        surface.Render(recorder);
        Assert.AreEqual(11 * 8, renderer.LastStatistics!.Value.DrawnPixels);
    }

    [TestMethod]
    public void ThePixels_AreTheSame()
    {
        var picture = CountedPicture.Create(new CountedPicture.Letters());
        var (plain, counted) = (CreateTarget(), CreateTarget());
        new BitmapRenderer().Render(plain, picture, s_options);
        new BitmapRenderer { CollectsStatistics = true }.Render(counted, picture, s_options);
        using var expected = plain.LockRead();
        using var actual = counted.LockRead();
        Assert.IsTrue(expected.Pixels.SequenceEqual(actual.Pixels));
    }

    [TestMethod]
    public void Counting_AllocatesNothing()
    {
        var (renderer, target, picture) = (new BitmapRenderer { CollectsStatistics = true, MaxThreads = 1 }, CreateTarget(), CountedPicture.Create(new CountedPicture.Letters()));
        var calls = 0L;
        for (var i = 0; i < 3; i++)
        {
            Render();
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 20; i++)
        {
            Render();
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.IsGreaterThan(0, calls);

        void Render()
        {
            renderer.Render(target, picture, s_options);
            calls += renderer.LastStatistics!.Value.DrawCalls;
        }
    }

    [TestMethod]
    public void TheDefault_IsAFrameOfNothing()
    {
        var statistics = default(RenderStatistics);
        Assert.AreEqual(0, statistics.TargetPixels);
        Assert.AreEqual(0, statistics.DrawnPixels);
        Assert.AreEqual((long)int.MaxValue * int.MaxValue, new RenderStatistics { TargetSize = new(int.MaxValue, int.MaxValue) }.DrawnPixels);
    }

    private static WritableBitmap CreateTarget() => new(CountedPicture.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
}
