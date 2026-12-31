using System.Diagnostics;
using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>How many draw calls the GPU gets can depend on the device, but not what is in the picture.</summary>
[TestClass]
[TestCategory("Part2")]
internal sealed class RenderStatisticsTests
{
    private static readonly RenderOptions s_options = new() { Background = Colors.White };

    [TestMethod]
    public void BothRenderers_CountTheSameThings()
    {
        using var target = CreateTarget();
        using var renderer = new GpuRenderer(GpuTarget.Device) { CollectsStatistics = true };
        Assert.IsNull(renderer.LastStatistics);
        Assert.AreEqual(0, renderer.FrameNumber);
        var picture = CountedPicture.Create(new CountedPicture.Letters());
        var onlyProcessor = new BitmapRenderer { CollectsStatistics = true };
        onlyProcessor.Render(new WritableBitmap(CountedPicture.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), picture, s_options);
        var expected = onlyProcessor.LastStatistics!.Value;

        Draw(renderer, target, picture, s_options);
        var first = renderer.LastStatistics!.Value;
        Assert.AreEqual(1, renderer.FrameNumber);
        Assert.IsGreaterThan(0, first.DrawCalls);
        Assert.AreEqual(renderer.DrawCalls, first.DrawCalls);
        Assert.AreEqual(expected with { DrawCalls = first.DrawCalls, ImageCache = first.ImageCache, ShapeCache = first.ShapeCache, LayerCache = first.LayerCache }, first);
        Assert.AreEqual(renderer.CachedShapeBytes, first.ShapeCache.Bytes);
        Assert.AreEqual(3, first.ShapeCache.Entries); // The path, the clip and the letter
        Assert.IsGreaterThan(0, first.LayerCache.Entries);
        Assert.IsGreaterThan(CountedPicture.Size.Width * CountedPicture.Size.Height, first.LayerCache.Bytes);

        Draw(renderer, target, picture, s_options);
        var second = renderer.LastStatistics!.Value;
        Assert.AreEqual((0, 0), (second.NewGlyphs, second.NewShapes));
        Assert.AreEqual(first.DrawCalls, second.DrawCalls);
        Assert.AreEqual(2, second.FrameNumber);
    }

    [TestMethod]
    public void AnArea_SaysWhichPixelsWereDrawn()
    {
        using var target = CreateTarget();
        using var renderer = new GpuRenderer(GpuTarget.Device) { CollectsStatistics = true };
        var recorder = new PictureRecorder();
        recorder.FillRect(new(2, 2, 12, 12), Colors.Red);
        var picture = recorder.Finish();
        Draw(renderer, target, picture, s_options);
        Assert.AreEqual(CountedPicture.Size.Width * CountedPicture.Size.Height, renderer.LastStatistics!.Value.DrawnPixels);
        Assert.AreEqual(1, renderer.LastStatistics!.Value.DrawCalls);
        Draw(renderer, target, picture, s_options with { Area = new Rect32(0, 0, 10, 20) });
        Assert.AreEqual(200, renderer.LastStatistics!.Value.DrawnPixels);
        Assert.AreEqual(CountedPicture.Size, renderer.LastStatistics!.Value.TargetSize);
        Draw(renderer, target, picture, s_options with { Area = PixelArea.Empty });
        var none = renderer.LastStatistics!.Value;
        Assert.AreEqual((3L, 0L, 0), (none.FrameNumber, none.DrawnPixels, none.DrawCalls));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatContinuesItsTarget_OnlyDrawsWhatItCanChange(bool hasMode)
    {
        using var renderer = new GpuRenderer(GpuTarget.Device) { CollectsStatistics = true };
        using var surface = renderer.CreateSurface(new(40, 30));
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { BlendMode = hasMode ? BlendMode.Difference : BlendMode.SourceOver }))
        {
            recorder.FillRect(new(1, 1, 9, 6), Colors.Red);
        }
        surface.Render(recorder);
        Assert.AreEqual(11 * 8, renderer.LastStatistics!.Value.DrawnPixels);
        Assert.AreEqual(40 * 30, renderer.LastStatistics!.Value.TargetPixels);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void WithoutAGpu_TheThreadsChangeNoNumber(int seed)
    {
        var size = new Size32(400, 300);
        var (one, many) = (new BitmapRenderer { CollectsStatistics = true, MaxThreads = 1 }, new BitmapRenderer { CollectsStatistics = true, MaxThreads = 8 });
        var target = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var scene = new RandomScene(seed, size, 40, RandomSceneParts.All);
        var recorder = new PictureRecorder();
        var draws = 0;
        for (var frame = 0; frame < 20; frame++)
        {
            recorder.Clear();
            scene.Record(recorder);
            one.Render(target, recorder, s_options);
            many.Render(target, recorder, s_options);
            Assert.AreEqual(one.LastStatistics, many.LastStatistics, $"Frame {frame}");
            draws += one.LastStatistics!.Value.DrawCalls;
            scene.Change();
        }
        Assert.IsGreaterThan(20, draws);
    }

    [TestMethod]
    public void TheCaches_SayWhatTheyHaveAndLose()
    {
        using var target = CreateTarget();
        using var renderer = new GpuRenderer(GpuTarget.Device) { CollectsStatistics = true };
        var recorder = new PictureRecorder();
        recorder.DrawImage(new WritableBitmap(new(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), new RectF64(0, 0, 16, 16));
        recorder.Draw(CountedPicture.Create(new CountedPicture.Letters()));
        var picture = recorder.Finish();
        Draw(renderer, target, picture, s_options);
        var first = renderer.LastStatistics!.Value;
        Assert.AreEqual(1, first.ImageCache.Entries);
        Assert.AreEqual(renderer.ImageCache.Bytes, first.ImageCache.Bytes);
        Assert.AreEqual((0, 0, 0), (first.ImageCache.Evicted, first.ShapeCache.Evicted, first.LayerCache.Evicted));
        renderer.Trim();
        Draw(renderer, target, picture, s_options);
        var second = renderer.LastStatistics!.Value;
        Assert.AreEqual((first.ImageCache.Entries, first.ShapeCache.Entries, first.LayerCache.Entries), (second.ImageCache.Evicted, second.ShapeCache.Evicted, second.LayerCache.Evicted));
        Assert.AreEqual(first.LayerCache.Bytes, second.LayerCache.Bytes);
        Draw(renderer, target, picture, s_options);
        var third = renderer.LastStatistics!.Value;
        Assert.AreEqual((0, 0, 0), (third.ImageCache.Evicted, third.ShapeCache.Evicted, third.LayerCache.Evicted));
    }

    [TestMethod]
    public void BudgetsOfZero_ThrowOutWhatTheFrameMade()
    {
        using var target = CreateTarget();
        using var renderer = new GpuRenderer(GpuTarget.Device, new CacheBudgets { Images = 0, Shapes = 0, Layers = 0 }) { CollectsStatistics = true };
        var recorder = new PictureRecorder();
        recorder.DrawImage(new WritableBitmap(new(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), new RectF64(0, 0, 16, 16));
        recorder.Draw(CountedPicture.Create(new CountedPicture.Letters()));
        var picture = recorder.Finish();
        for (var i = 0; i < 3; i++)
        {
            Draw(renderer, target, picture, s_options);
            var statistics = renderer.LastStatistics!.Value;
            Assert.AreEqual(new CacheStatistics { Evicted = 1 }, statistics.ImageCache);
            Assert.AreEqual((0, 3), (statistics.ShapeCache.Entries, statistics.ShapeCache.Evicted));
            Assert.AreEqual((0, 0L), (statistics.LayerCache.Entries, statistics.LayerCache.Bytes));
            Assert.IsGreaterThan(0, statistics.LayerCache.Evicted);
            Assert.AreEqual((1, 2), (statistics.NewGlyphs, statistics.NewShapes));
        }
    }

    [TestMethod]
    public void APictureImage_CountsInTheFrameThatDrawsIt()
    {
        using var target = CreateTarget();
        using var renderer = new GpuRenderer(GpuTarget.Device) { CollectsStatistics = true };
        var recorder = new PictureRecorder();
        recorder.DrawImage(new PictureImage(CountedPicture.Create(new CountedPicture.Letters()), new RectF64(0, 0, 160, 112), CountedPicture.Size), new RectF64(0, 0, 160, 112));
        var picture = recorder.Finish();
        Draw(renderer, target, picture, s_options);
        var first = renderer.LastStatistics!.Value;
        Assert.AreEqual((3, 3, 1, 2), (first.Layers, first.Clips, first.NewGlyphs, first.NewShapes));
        Draw(renderer, target, picture, s_options);
        var second = renderer.LastStatistics!.Value;
        Assert.AreEqual((1, 0, 0, 0, 0), (second.DrawCalls, second.Layers, second.Clips, second.NewGlyphs, second.NewShapes));
    }

    [TestMethod]
    public void AFrameThatThrows_HasNoNumbers()
    {
        using var target = CreateTarget();
        using var renderer = new GpuRenderer(GpuTarget.Device) { CollectsStatistics = true };
        Draw(renderer, target, CountedPicture.Create(new CountedPicture.Letters()), s_options);
        target.Commands.Begin();
        Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(target.Commands, target.Framebuffer, CountedPicture.Create(new BrokenLetters()), s_options));
        Assert.IsNull(renderer.LastStatistics);
        Assert.AreEqual(2, renderer.FrameNumber);
        target.Commands.Reset();
        Draw(renderer, target, CountedPicture.Create(new CountedPicture.Letters()), s_options);
        Assert.AreEqual(3, renderer.LastStatistics!.Value.FrameNumber);
    }

    [TestMethod]
    public void TheGpuTime_BelongsToItsFrame()
    {
        using var target = CreateTarget();
        using var renderer = CreateTimedRenderer();
        var picture = CountedPicture.Create(new CountedPicture.Letters());
        var times = new GpuFrameTime[4];
        Assert.AreEqual(0, renderer.ReadGpuTimes(times));
        for (var i = 1; i <= 40; i++)
        {
            Draw(renderer, target, picture, s_options);
            Assert.AreEqual(1, ReadGpuTimes(renderer, times, 1), $"Frame {i}");
            Assert.AreEqual(i, times[0].FrameNumber);
            Assert.AreEqual(renderer.FrameNumber, times[0].FrameNumber);
            Assert.IsTrue(times[0].Time >= TimeSpan.Zero && times[0].Time < TimeSpan.FromSeconds(10), $"{times[0]}");
            Assert.AreEqual(0, renderer.ReadGpuTimes(times), "Each time is given once");
        }
    }

    [TestMethod]
    public void AFrameThatIsNeverSubmitted_HasNoGpuTime()
    {
        using var target = CreateTarget();
        using var other = GpuTarget.Device.CreateCommandBuffer();
        using var renderer = CreateTimedRenderer();
        var picture = CountedPicture.Create(new CountedPicture.Letters());
        var times = new GpuFrameTime[8];
        for (var i = 0; i < 2 * GpuTimer.MaxFrames; i++)
        {
            // The queries of the frame without a submission still have the time of an earlier one
            target.Record(other, commands => renderer.Render(commands, target.Framebuffer, picture, s_options));
            Assert.AreEqual(0, renderer.ReadGpuTimes(times));
            other.Reset();
            Draw(renderer, target, picture, s_options);
            Assert.AreEqual(1, ReadGpuTimes(renderer, times, 1));
            Assert.AreEqual(renderer.FrameNumber, times[0].FrameNumber);
        }
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void FramesThatKeepTheirCommands_LeaveTheNextOnesWithoutATime()
    {
        using var target = CreateTarget();
        using var renderer = CreateTimedRenderer();
        var picture = CountedPicture.Create(new CountedPicture.Letters());
        var times = new GpuFrameTime[2 * GpuTimer.MaxFrames];
        var kept = new List<CommandBuffer>();
        try
        {
            for (var i = 0; i < GpuTimer.MaxFrames + 2; i++)
            {
                var commands = GpuTarget.Device.CreateCommandBuffer();
                kept.Add(commands);
                target.Record(commands, recording => renderer.Render(recording, target.Framebuffer, picture, s_options));
                target.Submit<Vector4>(commands);
            }
            // Commands that can only be submitted once keep nothing after that.
            var count = GpuTarget.SubmitCount > 1 ? GpuTimer.MaxFrames : kept.Count;
            Assert.AreEqual(count, ReadGpuTimes(renderer, times, count));
            for (var i = 0; i < count; i++)
            {
                Assert.AreEqual(i + 1, times[i].FrameNumber);
            }
            if (GpuTarget.SubmitCount == 1)
            {
                return;
            }

            // Another submission of the same commands is no other frame
            for (var i = 1; i < GpuTarget.SubmitCount; i++)
            {
                target.Submit<Vector4>(kept[0]);
            }
            kept[0].Reset();
            WaitForSlots(renderer, GpuTimer.MaxFrames - 1);
            Assert.AreEqual(0, renderer.ReadGpuTimes(times));
            Draw(renderer, target, picture, s_options);
            Assert.AreEqual(1, ReadGpuTimes(renderer, times, 1));
            Assert.AreEqual(GpuTimer.MaxFrames + 3, times[0].FrameNumber);
        }
        finally
        {
            kept.ForEach(static commands => commands.Dispose());
        }
    }

    [TestMethod]
    public void TimesThatNobodyReads_LeaveInTheirOrder()
    {
        using var target = CreateTarget();
        using var renderer = CreateTimedRenderer();
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 9, 9), Colors.Red);
        var picture = recorder.Finish();
        const int count = GpuTimer.MaxTimes + 6;
        for (var i = 0; i < count; i++)
        {
            Draw(renderer, target, picture, s_options);
        }
        target.Commands.Reset();
        WaitForSlots(renderer, 0);
        var times = new GpuFrameTime[10];
        var next = count - GpuTimer.MaxTimes + 1;
        while (renderer.ReadGpuTimes(times) is > 0 and var read)
        {
            for (var i = 0; i < read; i++)
            {
                Assert.AreEqual(next++, times[i].FrameNumber);
            }
        }
        Assert.AreEqual(count + 1, next);
        Assert.AreEqual(0, renderer.ReadGpuTimes([]));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ALateTime_ComesInItsOrder(bool allAreLate)
    {
        // MoltenVK can show the times of a frame a moment after the end of its commands
        using var target = CreateTarget();
        using var renderer = CreateTimedRenderer();
        var picture = CountedPicture.Create(new CountedPicture.Letters());
        var times = new GpuFrameTime[8];
        renderer.GpuTimer!.IsLate = slot => allAreLate || slot == 0;
        for (var i = 0; i < 4; i++)
        {
            Draw(renderer, target, picture, s_options);
        }
        renderer.GpuTimer.IsLate = null;
        target.Commands.Reset();
        WaitForSlots(renderer, 0);
        Assert.AreEqual(4, renderer.ReadGpuTimes(times));
        CollectionAssert.AreEqual(new long[] { 1, 2, 3, 4 }, times[..4].Select(static time => time.FrameNumber).ToArray());
    }

    [TestMethod]
    [DataRow(false, 0)]
    [DataRow(true, 0)]
    [DataRow(false, 2 * GpuTimer.MaxLateFrames)]
    [DataRow(true, 2 * GpuTimer.MaxLateFrames)]
    public void ALateTime_IsNotTheOneOfTheNextFrame(bool readsBefore, int otherFrames)
    {
        using var target = CreateTarget();
        using var other = GpuTarget.Device.CreateCommandBuffer();
        using var renderer = CreateTimedRenderer();
        var picture = CountedPicture.Create(new CountedPicture.Letters());
        var times = new GpuFrameTime[8];
        KeepAllSlotsButOne(renderer, target, picture, () =>
        {
            target.Record(target.Commands, commands => renderer.Render(commands, target.Framebuffer, picture, s_options));
            var late = renderer.FrameNumber;
            RecordWithoutMeasuring();

            // The commands are complete, but their time is late. The next frames need the slot, and nobody submits them.
            renderer.GpuTimer!.IsLate = static _ => true;
            target.Submit<Vector4>(target.Commands);
            target.Commands.Reset();
            if (readsBefore)
            {
                Assert.AreEqual(0, renderer.ReadGpuTimes(times));
            }
            RecordWithoutMeasuring();
            Record(GpuTimer.MaxLateFrames - 1); // With one more, the time would be lost if the driver itself is late too, as MoltenVK on a busy computer
            renderer.GpuTimer.IsLate = null;
            Assert.AreEqual(1, ReadGpuTimes(renderer, times, 1));
            Assert.AreEqual(late, times[0].FrameNumber);
            Assert.AreEqual(0, renderer.ReadGpuTimes(times));
        });

        // These are no reason to give up a time
        void RecordWithoutMeasuring()
        {
            renderer.MeasuresGpuTime = false;
            Record(otherFrames);
            renderer.MeasuresGpuTime = true;
        }

        void Record(int count)
        {
            for (var i = 0; i < count; i++)
            {
                target.Record(other, commands => renderer.Render(commands, target.Framebuffer, picture, s_options));
                other.Reset();
            }
        }
    }

    [TestMethod]
    public void AFrameThatThrows_KeepsNoSlot()
    {
        using var target = CreateTarget();
        using var renderer = CreateTimedRenderer();
        var picture = CountedPicture.Create(new CountedPicture.Letters());
        var times = new GpuFrameTime[8];
        KeepAllSlotsButOne(renderer, target, picture, () =>
        {
            target.Commands.Begin();
            Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(target.Commands, target.Framebuffer, CountedPicture.Create(new BrokenLetters()), s_options));
            target.Commands.Reset();
            Draw(renderer, target, picture, s_options);
            Assert.AreEqual(1, ReadGpuTimes(renderer, times, 1));
            Assert.AreEqual(renderer.FrameNumber, times[0].FrameNumber);
        });
    }

    [TestMethod]
    public void TimesThatNeverCome_DoNotStopTheMeasuring()
    {
        using var target = CreateTarget();
        using var renderer = CreateTimedRenderer();
        var picture = CountedPicture.Create(new CountedPicture.Letters());
        var times = new GpuFrameTime[2 * GpuTimer.MaxFrames];
        renderer.GpuTimer!.IsLate = static _ => true;
        for (var i = 0; i < 3 * GpuTimer.MaxFrames; i++)
        {
            Draw(renderer, target, picture, s_options);
            Assert.AreEqual(0, renderer.ReadGpuTimes(times));
        }
        renderer.GpuTimer.IsLate = null;
        target.Commands.Reset();
        WaitForSlots(renderer, 0);

        // Only the last frames still have their slots
        const int count = GpuTimer.MaxLateFrames;
        Assert.AreEqual(count, renderer.ReadGpuTimes(times));
        for (var i = 0; i < count; i++)
        {
            Assert.AreEqual(renderer.FrameNumber - count + 1 + i, times[i].FrameNumber);
        }
    }

    [TestMethod]
    public void MoreWork_TakesMoreGpuTime()
    {
        using var target = new GpuTarget(1024, 1024, hasDepth: true);
        using var renderer = CreateTimedRenderer();
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 4, 4), Colors.Red);
        var small = recorder.Finish();
        for (var i = 0; i < 200; i++)
        {
            recorder.FillEllipse(new(i, i, 1000, 1000), Colors.Red.WithAlpha(0.1f));
        }
        var large = recorder.Finish();
        Assert.IsGreaterThan(Measure(small), Measure(large));

        TimeSpan Measure(Picture picture)
        {
            var times = new GpuFrameTime[1];
            var all = new List<TimeSpan>();
            for (var i = 0; i < 9; i++)
            {
                Draw(renderer, target, picture, s_options);
                Assert.AreEqual(1, ReadGpuTimes(renderer, times, 1));
                all.Add(times[0].Time);
            }
            return all.Order().ElementAt(4);
        }
    }

    [TestMethod]
    public void MeasuringTheGpu_ChangesNoPixel()
    {
        using var target = CreateTarget();
        using var plain = new GpuRenderer(GpuTarget.Device);
        using var timed = CreateTimedRenderer();
        var picture = CountedPicture.Create(new CountedPicture.Letters());
        var small = new PictureRecorder();
        small.FillRect(new(3, 3, 60, 50), Colors.Blue.WithAlpha(0.5f));
        var over = small.Finish();
        CollectionAssert.AreEqual(Draw(plain), Draw(timed));

        // The caller has cleared the target before, and the second picture is drawn over the first
        Vector4[] Draw(GpuRenderer renderer) => target.Draw(commands =>
        {
            renderer.Render(commands, target.Framebuffer, over, default);
            renderer.Render(commands, target.Framebuffer, picture, default);
            renderer.Render(commands, target.Framebuffer, over, default);
        }, new(0.2f, 0.4f, 0.6f, 1));
    }

    [TestMethod]
    public void Counting_AllocatesNothing()
    {
        using var target = CreateTarget();
        using var renderer = CreateTimedRenderer();
        using var plain = new GpuRenderer(GpuTarget.Device);
        renderer.CollectsStatistics = true;
        var picture = CountedPicture.Create(new CountedPicture.Letters());
        var times = new GpuFrameTime[4];
        Measure(plain);
        var (expected, actual) = (Measure(plain), Measure(renderer));
        Assert.AreEqual(expected, actual);

        long Measure(GpuRenderer renderer)
        {
            for (var i = 0; i < 2 * GpuTimer.MaxFrames; i++)
            {
                Draw(renderer);
            }
            var allocated = 0L;
            for (var i = 0; i < GpuTimer.MaxFrames; i++)
            {
                allocated += Draw(renderer);
            }
            return allocated;
        }

        long Draw(GpuRenderer renderer)
        {
            target.Commands.Begin();
            var before = GC.GetAllocatedBytesForCurrentThread();
            renderer.Render(target.Commands, target.Framebuffer, picture, s_options);
            renderer.ReadGpuTimes(times);
            _ = renderer.LastStatistics;
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            target.Commands.End();
            GpuTarget.Device.Submit(target.Commands).Wait();
            return allocated;
        }
    }

    [TestMethod]
    public void AfterDispose_NothingIsMeasured()
    {
        var renderer = CreateTimedRenderer();
        renderer.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => renderer.CanMeasureGpuTime);
        Assert.ThrowsExactly<ObjectDisposedException>(() => renderer.MeasuresGpuTime = true);
        Assert.ThrowsExactly<ObjectDisposedException>(() => renderer.ReadGpuTimes(new GpuFrameTime[1]));
        Assert.IsNull(renderer.LastStatistics);
    }

    private static GpuRenderer CreateTimedRenderer()
    {
        var renderer = new GpuRenderer(GpuTarget.Device);
        if (!renderer.CanMeasureGpuTime)
        {
            Assert.ThrowsExactly<NotSupportedException>(() => renderer.MeasuresGpuTime = true);
            Assert.IsFalse(renderer.MeasuresGpuTime);
            renderer.Dispose();
            Assert.Inconclusive("The driver has no timestamps.");
        }
        renderer.MeasuresGpuTime = true;
        return renderer;
    }

    // Some drivers show the times a little after the end of the commands, so this waits for them
    private static int ReadGpuTimes(GpuRenderer renderer, GpuFrameTime[] times, int expectedCount)
    {
        var (count, watch) = (0, Stopwatch.StartNew());
        while ((count += renderer.ReadGpuTimes(times.AsSpan(count))) < expectedCount && watch.Elapsed < TimeSpan.FromSeconds(5))
        {
            Thread.Sleep(1);
        }
        return count;
    }

    // Waits until the times of all released recordings are there
    private static void WaitForSlots(GpuRenderer renderer, int expectedCount)
    {
        var watch = Stopwatch.StartNew();
        int count;
        while ((count = renderer.GpuTimer!.GetUsedSlots()) > expectedCount && watch.Elapsed < TimeSpan.FromSeconds(5))
        {
            Thread.Sleep(1);
        }
        Assert.AreEqual(expectedCount, count);
    }

    // Calls something while recordings that nobody submits leave a single slot
    private static void KeepAllSlotsButOne(GpuRenderer renderer, GpuTarget target, Picture picture, Action action)
    {
        var kept = new List<CommandBuffer>();
        try
        {
            for (var i = 0; i < GpuTimer.MaxFrames - 1; i++)
            {
                kept.Add(GpuTarget.Device.CreateCommandBuffer());
                target.Record(kept[i], commands => renderer.Render(commands, target.Framebuffer, picture, s_options));
            }
            action();
        }
        finally
        {
            kept.ForEach(static commands => commands.Dispose());
        }
    }

    private static GpuTarget CreateTarget() => new(CountedPicture.Size.Width, CountedPicture.Size.Height, hasDepth: true);

    private static void Draw(GpuRenderer renderer, GpuTarget target, Picture picture, RenderOptions options)
        => target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, options));

    private sealed class BrokenLetters : GlyphSource
    {
        public override GlyphKind GetKind(uint glyph) => GlyphKind.Outline;

        public override RectF64 GetBounds(uint glyph) => new(0, -0.8, 0.7, 0);

        public override bool TryGetOutline(uint glyph, PathBuilder builder) => throw new InvalidOperationException("No outline.");
    }
}
