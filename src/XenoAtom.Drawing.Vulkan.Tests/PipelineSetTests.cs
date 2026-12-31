using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>The thread that creates the pipelines for later frames. The first tests need no device: they decide when each item is ready.</summary>
[TestClass]
[TestCategory("Part5")]
public class PipelineSetTests
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

    private static readonly Bitmap s_image = Bitmap.Create(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, 0, static (pixels, _) =>
    {
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)(i * 41 + 50);
        }
    });

    [TestMethod]
    public void OnlyTheLastItem_IsCreatedWithoutARequest()
    {
        var factory = new Factory();
        using var set = new PipelineSet<Item>(factory.Create, 4);
        factory.LetThrough(1);
        Assert.AreEqual(1, set.Get(1).Index);

        // The last one takes the place of all others.
        factory.LetThrough(3);
        foreach (var index in (ReadOnlySpan<int>)[3, 1, 2, 0, 2, 0, 3])
        {
            Assert.AreEqual(index < 2 ? 1 : 3, set.Get(index).Index);
        }

        // These calls have requested 2 and 0, one after the other.
        factory.WaitForBegin(2);
        Assert.AreEqual(1, factory.InWork);
        factory.LetThrough(2);
        factory.WaitForBegin(0);
        Assert.AreEqual(1, set.Get(0).Index);
        Assert.AreEqual(2, set.Get(2).Index);
        factory.LetThrough(0);
        WaitFor(set, 0, 0);
        for (var index = 0; index < 4; index++)
        {
            Assert.AreEqual(index, set.Get(index).Index);
        }
        CollectionAssert.AreEqual(new[] { 1, 3, 2, 0 }, factory.Begun);
    }

    [TestMethod]
    public void Get_WaitsForNoOtherItem()
    {
        var factory = new Factory();
        using var set = new PipelineSet<Item>(factory.Create, 3);
        factory.LetThrough(0);
        set.Get(0);
        factory.WaitForBegin(2);

        // The other thread still creates 2, so this call creates 1.
        factory.LetThrough(1);
        Assert.AreEqual(1, set.Get(1).Index);
        Assert.AreEqual(1, factory.InWork);

        // This one waits for 2, and does not create it a second time.
        var waiting = Task.Run(() => set.Get(2));
        Assert.IsFalse(waiting.Wait(50));
        factory.LetThrough(2);
        Assert.IsTrue(waiting.Wait(s_timeout));
        Assert.AreEqual(2, waiting.Result.Index);
        CollectionAssert.AreEqual(new[] { 0, 2, 1 }, factory.Begun);
    }

    [TestMethod]
    public void WithoutAChain_OnlyTheLastItemReplacesOthers()
    {
        var factory = new Factory();
        using var set = new PipelineSet<Item>(factory.Create, 4, isChain: false);
        factory.LetThrough(1);
        factory.LetThrough(2);
        Assert.IsNull(set.TryGet(2));
        WaitForItem(2);
        Assert.IsNull(set.TryGet(1)); // The next one cannot draw it
        WaitForItem(1);
        CollectionAssert.AreEqual(new[] { 2, 1 }, factory.Begun); // Nobody has asked for the last one

        factory.LetThrough(3);
        Assert.IsNull(set.TryGet(3));
        WaitForItem(3);
        Assert.AreEqual(3, set.TryGet(0)?.Index);
        factory.LetThrough(0);
        WaitForItem(0);

        void WaitForItem(int index) => Assert.IsTrue(SpinWait.SpinUntil(() => set.TryGet(index)?.Index == index, s_timeout));
    }

    [TestMethod]
    public void GetExact_TakesNoLaterItem()
    {
        var factory = new Factory();
        using var set = new PipelineSet<Item>(factory.Create, 3);
        factory.LetThrough(2);
        factory.LetThrough(0);
        Assert.AreEqual(2, set.GetExact(2).Index);
        Assert.AreEqual(0, set.GetExact(0).Index);
        Assert.AreEqual(2, set.Get(1).Index);

        // That call has requested 1. This one waits for it, and does not create it a second time.
        factory.WaitForBegin(1);
        var waiting = Task.Run(() => set.GetExact(1));
        Assert.IsFalse(waiting.Wait(50));
        factory.LetThrough(1);
        Assert.IsTrue(waiting.Wait(s_timeout));
        Assert.AreEqual(1, waiting.Result.Index);
        CollectionAssert.AreEqual(new[] { 2, 0, 1 }, factory.Begun);
    }

    [TestMethod]
    public void GetExact_CreatesItemsOnSeveralThreads()
    {
        var factory = new Factory();
        var set = new PipelineSet<Item>(factory.Create, 3);
        var first = Task.Run(() => set.GetExact(0));
        factory.WaitForBegin(0);
        var second = Task.Run(() => set.GetExact(1));
        factory.WaitForBegin(1); // It does not wait for the first one
        Assert.AreEqual(2, factory.InWork);
        var same = Task.Run(() => set.GetExact(0));
        factory.LetThrough(1);
        Assert.AreEqual(1, second.Result.Index);
        Assert.IsTrue(set.Has(1));
        Assert.IsFalse(set.Has(0));

        var dispose = Task.Run(set.Dispose);
        Assert.IsFalse(dispose.Wait(50));
        Assert.IsFalse(same.IsCompleted);
        factory.LetThrough(0);
        Assert.IsTrue(dispose.Wait(s_timeout));
        Assert.AreEqual(0, first.Result.Index);

        // The call that has waited for the same item gets it, or comes too late. It never creates another one.
        try
        {
            Assert.AreEqual(0, same.Result.Index);
        }
        catch (AggregateException exception) when (exception.InnerException is ObjectDisposedException)
        {
        }
        Assert.ThrowsExactly<ObjectDisposedException>(() => set.GetExact(2));
        CollectionAssert.AreEqual(new[] { 0, 1 }, factory.Begun);
        Assert.IsTrue(factory.Items.All(static item => item.IsDisposed));
    }

    [TestMethod]
    public void Dispose_WaitsForOneItem_AndBeginsNoOther()
    {
        var factory = new Factory();
        var set = new PipelineSet<Item>(factory.Create, 4);
        factory.LetThrough(2);
        factory.LetThrough(3);
        set.Get(2);
        set.Get(3);
        set.Get(0);
        set.Get(1);
        factory.WaitForBegin(0);
        var dispose = Task.Run(set.Dispose);
        Assert.IsFalse(dispose.Wait(50));
        factory.LetThrough(0);
        factory.LetThrough(1);
        Assert.IsTrue(dispose.Wait(s_timeout));
        Assert.IsTrue(factory.Items.All(static item => item.IsDisposed));
        Thread.Sleep(20); // What would begin now would be too late
        CollectionAssert.AreEqual(new[] { 2, 3, 0 }, factory.Begun);
        set.Dispose();
    }

    [TestMethod]
    public void Stop_BeginsNoOther()
    {
        var factory = new Factory();
        using var set = new PipelineSet<Item>(factory.Create, 3);
        factory.LetThrough(1);
        set.Get(1);
        factory.WaitForBegin(2);
        set.Get(0);
        set.Stop();
        factory.LetThrough(2);
        factory.LetThrough(0);
        set.Dispose();
        CollectionAssert.AreEqual(new[] { 1, 2 }, factory.Begun);
    }

    [TestMethod]
    public void FailedItem_IsTriedAgainByTheCallThatNeedsIt()
    {
        var factory = new Factory { IsFailing = true };
        using var set = new PipelineSet<Item>(factory.Create, 3);
        for (var index = 0; index < 3; index++)
        {
            factory.LetThrough(index);
        }

        // The first one fails, and nothing begins after it. The call after it tries it again.
        Assert.ThrowsExactly<GraphicsException>(() => set.Get(0));
        Assert.ThrowsExactly<GraphicsException>(() => set.Get(0));
        CollectionAssert.AreEqual(new[] { 0, 0 }, factory.Begun);

        // The other thread fails with the last one, and does not try it again.
        factory.IsFailing = false;
        factory.FailingIndex = 2;
        Assert.AreEqual(0, set.Get(0).Index);
        factory.WaitForBegin(2);
        Assert.AreEqual(1, set.Get(1).Index);
        Assert.ThrowsExactly<GraphicsException>(() => set.Get(2));
        factory.FailingIndex = -1;
        Assert.AreEqual(2, set.Get(2).Index);
        CollectionAssert.AreEqual(new[] { 0, 0, 0, 2, 1, 2, 2 }, factory.Begun);
    }

    [TestMethod]
    public void RequestedItemThatFails_LeavesTheLaterOne()
    {
        var factory = new Factory { FailingIndex = 0 };
        using var set = new PipelineSet<Item>(factory.Create, 3);
        for (var index = 0; index < 3; index++)
        {
            factory.LetThrough(index);
        }
        Assert.AreEqual(2, set.Get(2).Index);
        Assert.AreEqual(2, set.Get(0).Index);
        factory.WaitForBegin(0);
        Assert.AreEqual(2, set.Get(1).Index);
        WaitFor(set, 0, 1);
        CollectionAssert.AreEqual(new[] { 2, 0, 1 }, factory.Begun);
    }

    [TestMethod]
    public void CallThatWaitsForAFailure_TriesItAgain()
    {
        var factory = new Factory { FailingIndex = 1 };
        using var set = new PipelineSet<Item>(factory.Create, 2);
        factory.LetThrough(0);
        set.Get(0);
        factory.WaitForBegin(1);
        var waiting = Task.Run(() => set.Get(1));
        Assert.IsFalse(waiting.Wait(50));
        factory.LetThrough(1);
        Assert.IsInstanceOfType<GraphicsException>(Assert.ThrowsExactly<AggregateException>(() => waiting.Wait(s_timeout)).InnerException);
        CollectionAssert.AreEqual(new[] { 0, 1, 1 }, factory.Begun);
    }

    [TestMethod]
    public void TryGet_NeverWaits_AndRequestsTheItem()
    {
        var factory = new Factory();
        using var set = new PipelineSet<Item>(factory.Create, 3);
        Assert.IsNull(set.TryGet(1));
        factory.WaitForBegin(1);
        Assert.IsNull(set.TryGet(1));
        factory.LetThrough(1);
        Assert.IsTrue(SpinWait.SpinUntil(() => set.TryGet(1) is not null, s_timeout));

        // A later one is as good, until the item itself is there.
        Assert.AreEqual(1, set.TryGet(0)!.Index);
        factory.WaitForBegin(0);
        factory.LetThrough(0);
        WaitFor(set, 0, 0);
        CollectionAssert.AreEqual(new[] { 1, 0 }, factory.Begun);
    }

    [TestMethod]
    public void FailedPipelines_AreReleasedAndRetried()
    {
        // The pipelines of the first frame are created, and all later ones fail until the end of the second frame.
        using var pipelines = new Pipelines();
        pipelines.IsFailing = static index => index >= 2;
        using var target = new GpuTarget(1, 1, hasDepth: true, device: pipelines.Device);
        using var renderer = new VulkanRenderer(pipelines.Device);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 1, 1), Colors.Red);
        target.Draw(Render);
        pipelines.WaitForCount(3); // A failure of the other thread

        DrawWhiteImage(recorder);
        target.Commands.Begin();
        Assert.ThrowsExactly<GraphicsException>(() => Render(target.Commands));
        target.Commands.Reset();
        Assert.AreEqual(4, pipelines.Count);
        Assert.IsTrue(SpinWait.SpinUntil(() => pipelines.All.Skip(2).All(static pipeline => pipeline.IsDisposed), s_timeout)); // The other thread can still be at it
        Assert.IsFalse(pipelines.All.Take(2).Any(static pipeline => pipeline.IsDisposed));

        // The next frame gets its pipelines. Those of the first one are still there.
        pipelines.IsFailing = static _ => false;
        Assert.AreEqual(Vector4.One, target.Draw(Render)[0]);
        Assert.AreEqual(6, pipelines.Count);
        recorder.Clear();
        recorder.FillRect(new(0, 0, 1, 1), Colors.Red);
        target.Record(target.Commands, Render);
        Assert.AreEqual(6, pipelines.Count);

        renderer.Dispose();
        Assert.IsTrue(pipelines.All.All(static pipeline => pipeline.IsDisposed));
        Assert.AreEqual(Colors.Red.ToLinear(), target.Submit<Vector4>(target.Commands)[0]);
        Assert.ThrowsExactly<ObjectDisposedException>(() => Render(target.Commands));

        void Render(CommandBuffer commands) => renderer.Render(commands, target.Framebuffer, recorder, default);
    }

    [TestMethod]
    public void DisposeWhilePipelinesAreCreated_ReleasesAll()
    {
        // The other thread stays in the first pipeline for frames with everything.
        using var pipelines = new Pipelines();
        using var isBlocked = new ManualResetEventSlim();
        using var goOn = new ManualResetEventSlim();
        pipelines.IsFailing = index =>
        {
            if (index == 2)
            {
                isBlocked.Set();
                Assert.IsTrue(goOn.Wait(s_timeout));
            }
            return false;
        };
        using var target = new GpuTarget(1, 1, hasDepth: true, device: pipelines.Device);
        using var renderer = new VulkanRenderer(pipelines.Device);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 1, 1), Colors.Red);
        target.Draw(Render);
        Assert.IsTrue(isBlocked.Wait(s_timeout));

        // A frame with a gradient does not wait for them.
        recorder.Clear();
        recorder.FillRect(new(0, 0, 1, 1), new LinearGradient(default, new(1, 0), Colors.White, Colors.White));
        target.Record(target.Commands, Render);
        Assert.AreEqual(5, pipelines.Count);

        // The second pipeline of the other thread is not begun.
        var dispose = Task.Run(renderer.Dispose);
        Assert.IsFalse(dispose.Wait(50));
        goOn.Set();
        Assert.IsTrue(dispose.Wait(s_timeout));
        Assert.AreEqual(5, pipelines.Count);
        Assert.IsTrue(pipelines.All.All(static pipeline => pipeline.IsDisposed));
        Assert.AreEqual(Vector4.One, target.Submit<Vector4>(target.Commands)[0]);

        void Render(CommandBuffer commands) => renderer.Render(commands, target.Framebuffer, recorder, default);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EachKindOfFrame_CreatesItsPipelinesOnce(bool clipFirst)
    {
        using var pipelines = new Pipelines();
        using var target = new GpuTarget(20, 20, hasDepth: true, device: pipelines.Device);
        using var renderer = new VulkanRenderer(pipelines.Device);
        var recorder = new PictureRecorder();
        if (clipFirst)
        {
            DrawInClip();
        }
        else
        {
            recorder.FillRect(new(0, 0, 1, 1), Colors.White);
            Draw();
            pipelines.WaitForCount(4);

            // Nothing else is created before a frame needs it.
            Draw();
            Thread.Sleep(20);
            Assert.AreEqual(4, pipelines.Count);
        }
        for (var i = 0; i < 3; i++)
        {
            recorder.Clear();
            DrawWhiteImage(recorder);
            Draw();
            recorder.Clear();
            recorder.FillRect(new(0, 0, 1, 1), new LinearGradient(default, new(1, 0), Colors.White, Colors.White));
            Draw();
            recorder.Clear();
            recorder.DrawShadow(new RectF64(-50, -50, 50, 50), new Shadow { Color = Colors.White, Blur = 1 });
            Draw();
            recorder.Clear();
            recorder.FillRect(new(0, 0, 1, 1), Colors.White);
            Draw();
            using (recorder.Clip(new PathBuilder().MoveTo(new(-9, -9)).LineTo(new(20, -9)).LineTo(new(-9, 20)).Close().Build()))
            {
                recorder.FillRect(new(0, 0, 20, 20), Colors.White);
            }
            Draw();
            DrawInClip();
        }
        pipelines.WaitForCount(12);
        renderer.Dispose();
        Assert.AreEqual(12, pipelines.Count);

        void DrawInClip()
        {
            recorder.Clear();
            using (recorder.Clip(new RoundedRectF64(new(0, 0, 20, 20), 8)))
            {
                recorder.FillRect(new(0, 0, 20, 20), Colors.White);
            }
            var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            Assert.AreEqual(Vector4.Zero, pixels[0]);
            Assert.AreEqual(Vector4.One, pixels[10 * 20 + 10]);
        }

        void Draw() => Assert.AreEqual(Vector4.One, target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default))[0]);
    }

    [TestMethod]
    public void LargeArea_IsDrawnBeforeItsPipelineIsReady()
    {
        using var pipelines = new Pipelines();
        using var goOn = new ManualResetEventSlim();
        pipelines.IsFailing = index => index >= 2 && !goOn.Wait(s_timeout);
        using var target = new GpuTarget(20, 20, hasDepth: true, device: pipelines.Device);
        using var renderer = new VulkanRenderer(pipelines.Device) { MinAreaPixels = 1 };
        var recorder = new PictureRecorder();
        var white = Colors.White.WithAlpha(0.5f);
        recorder.FillRect(new(0, 0, 20, 20), new LinearGradient(new(0, 0), new(20, 0), white, white));
        Draw();
        Assert.AreEqual(1, renderer.Layers.GetUses(renderer.Layers.Passes[0]).Length);
        Draw();

        // Two for frames with everything, and one for areas.
        goOn.Set();
        pipelines.WaitForCount(5);
        for (var i = 0; i < 20; i++)
        {
            Draw();
        }
        renderer.Dispose();
        Assert.AreEqual(5, pipelines.Count);

        void Draw() => Assert.IsLessThanOrEqualTo(1e-6f, Vector4.Distance(new(0.5f), target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default))[0]));
    }

    /// <summary>The layers and their filters are the same for all targets, so a picture can prepare them before there is one.</summary>
    [TestMethod]
    public void PreparedFilters_ShareTheirPipelines()
    {
        using var pipelines = new Pipelines();
        var all = CreateLayer(new() { Filter = new MergeFilter(new BlurFilter(1), new NoiseFilter(new(1, 1))) });
        foreach (var kind in Enum.GetValues<FilterNodeKind>())
        {
            using var renderer = new VulkanRenderer(pipelines.Device);
            Assert.AreEqual(0, CountNew(static recorder => recorder.FillRect(new(0, 0, 9, 9), Colors.White)));
            CountNew(CreateLayer(new() { Opacity = 0.5 }));
            var layer = CreateLayer(new() { Filter = CreateFilter(kind) });
            var prepared = CountNew(layer);
            Assert.AreEqual(kind == FilterNodeKind.Source ? 0 : kind is FilterNodeKind.Blur or FilterNodeKind.DropShadow || kind >= FilterNodeKind.Morphology && kind is not (FilterNodeKind.Tile or FilterNodeKind.Picture) ? 2 : 1, prepared, $"{kind}");
            Assert.AreEqual(0, CountNew(layer), $"{kind} again");
            Assert.AreEqual(3 - prepared, CountNew(all), $"All after {kind}");

            int CountNew(Action<PictureRecorder> draw)
            {
                var (before, picture) = (pipelines.Count, Record(draw));
                Assert.IsTrue(renderer.PrepareAsync(picture).Wait(s_timeout));
                Assert.IsTrue(renderer.PrepareAsync(picture).IsCompletedSuccessfully);
                return pipelines.Count - before;
            }
        }
    }

    /// <summary>The thread that renders creates nothing for a prepared picture, either after a frame without it or in the very first one.</summary>
    [TestMethod]
    [DataRow(BlendSpace.Linear, SubpixelOrder.None, true, false, false)]
    [DataRow(BlendSpace.Linear, SubpixelOrder.Rgb, false, false, false)]
    [DataRow(BlendSpace.Linear, SubpixelOrder.None, false, true, false)]
    [DataRow(BlendSpace.EncodedSrgb, SubpixelOrder.None, false, false, false)]
    [DataRow(BlendSpace.Linear, SubpixelOrder.None, false, false, true)]
    [DataRow(BlendSpace.EncodedSrgb, SubpixelOrder.None, false, false, true)]
    [DataRow(BlendSpace.EncodedDisplayP3, SubpixelOrder.None, false, false, false)]
    public void AfterACall_NoFrameWaitsForAPipeline(BlendSpace space, SubpixelOrder order, bool hasDepth, bool isPrecise, bool hasOldPixels)
    {
        using var pipelines = new Pipelines();
        var format = !hasOldPixels ? PixelFormat.R32_G32_B32_A32_Float : space == BlendSpace.Linear ? PixelFormat.R8_G8_B8_A8_UNorm_SRgb : PixelFormat.R8_G8_B8_A8_UNorm;
        using var first = new GpuTarget(20, 20, hasDepth, format, device: pipelines.Device);
        var target = first;
        var options = new RenderOptions { BlendSpace = space, SubpixelOrder = order, IsPrecise = isPrecise, Background = hasDepth ? Colors.White : null, ContinuesTarget = hasOldPixels };
        var plain = Record(static recorder => recorder.FillRect(new(2, 2, 12, 12), Colors.White));
        var isFirst = false; // Every other picture is in the first frame of its renderer
        Check("Nothing", static _ => { });
        Check("Shadow", static recorder => recorder.DrawShadow(new(new(4, 4, 12, 12), 2), new Shadow { Color = Colors.Black, Blur = 3 }));
        Check("Shadow areas", static recorder =>
        {
            var rect = new RectF64(3, 3, 17, 17);
            recorder.DrawShadow(rect, new Shadow { Color = Colors.Black, Blur = 3 });
            recorder.DrawShadow(rect, new Shadow { Color = Colors.Black, Blur = 3, IsInner = true });
        }, minAreaPixels: 1);
        foreach (var kind in Enum.GetValues<FilterNodeKind>())
        {
            Check($"{kind}", CreateLayer(new() { Filter = CreateFilter(kind) }));
        }
        foreach (var kind in (FilterNodeKind[])[FilterNodeKind.Crop, FilterNodeKind.Blur, FilterNodeKind.Morphology])
        {
            Check($"{kind} of a backdrop", CreateLayer(new() { BackdropFilter = CreateFilter(kind), BackdropArea = new RectF64(0, 0, 10, 10) }));
        }
        foreach (var mode in Enum.GetValues<BlendMode>())
        {
            Check($"{mode}", CreateLayer(new() { BlendMode = mode, Opacity = 0.5 }));
        }
        foreach (var mode in (BlendMode[])[BlendMode.Plus, BlendMode.Multiply, BlendMode.Overlay])
        {
            var layer = Record(CreateLayer(new() { BlendMode = mode, Opacity = 0.5 }));
            Check($"{mode} in a layer", CreateLayer(new() { Opacity = 0.5 }, mode));
            Check($"{mode} in an image", recorder => DrawPicture(recorder, layer, null));
        }
        Check("Sharp edges", static recorder =>
        {
            using var scope = recorder.SharpEdges();
            recorder.FillEllipse(new(4, 4, 16, 16), Colors.Teal);
            using var clip = recorder.Clip(new RoundedRectF64(new(2, 2, 14, 14), 4));
            CreateLayer(new() { Opacity = 0.5, IsSeamless = true }, BlendMode.Multiply)(recorder);
        });
        Check("Clip of several shapes", static recorder =>
        {
            using var clip = recorder.Clip([new(new PathBuilder().AddEllipse(new(2, 2, 12, 12))), new(new PathBuilder().AddEllipse(new(8, 8, 18, 18)))]);
            recorder.FillRect(new(4, 4, 16, 16), new LinearGradient(new(0, 0), new(20, 0), Colors.Red, Colors.Blue));
            CreateLayer(new() { Opacity = 0.5 })(recorder);
        });
        foreach (var filter in (ImageFilter[])[ImageFilter.LinearMipmap, ImageFilter.Pixelated])
        {
            Check($"Image with a tint, {filter}", recorder => recorder.DrawImage(s_image, new(3, 3, 15, 15), new ImageOptions { TintColor = Colors.Teal, Filter = filter }));
        }
        foreach (var spaceOfLayer in Enum.GetValues<BlendSpace>())
        {
            Check($"{spaceOfLayer} in a layer", CreateLayer(new() { BlendSpace = spaceOfLayer, IsSeamless = true }, BlendMode.Multiply));
            Check($"{spaceOfLayer} with a mode", CreateLayer(new() { BlendSpace = spaceOfLayer, BlendMode = BlendMode.Overlay }));
            Check($"{spaceOfLayer} with a backdrop", CreateLayer(new() { BlendSpace = spaceOfLayer, BackdropFilter = new BlurFilter(2), BackdropArea = new(new(2, 2, 14, 14), 2) }));
            Check($"{spaceOfLayer} with a plane", recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { BlendSpace = spaceOfLayer });
                DrawPlane(recorder, static recorder => recorder.FillRect(new(4, 4, 16, 16), Colors.Teal), isFlat: false, null);
            });
        }
        Check("Backdrop", static recorder => recorder.DrawBackdrop(new(new(4, 4, 12, 12), 2), new Backdrop { Blur = 2 }));
        Check("Backdrop without a blur", static recorder => recorder.DrawBackdrop(new(new(4, 4, 12, 12), 2), new Backdrop { ColorMatrix = ColorMatrix.CreateInversion(1) }));
        foreach (var scale in (double?[])[null, 1])
        {
            foreach (var isFlat in (bool[])[false, true])
            {
                Check($"Plane, {scale}, {isFlat}", recorder => DrawPlane(recorder, CreateLayer(new() { Opacity = 0.5, IsSeamless = true }), isFlat, scale));
                Check($"Plane with a mode, {scale}, {isFlat}", recorder => DrawPlane(recorder, CreateLayer(new() { BlendMode = BlendMode.Multiply }), isFlat, scale));
            }
        }
        Check("Plane in a layer with a mode", static recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Overlay });
            DrawPlane(recorder, static recorder => recorder.FillRect(new(4, 4, 16, 16), Colors.Teal), isFlat: false, null);
        });
        var plane = Record(static recorder => DrawPlane(recorder, static recorder => recorder.FillRect(new(4, 4, 16, 16), Colors.Teal), isFlat: false, null));
        Check("Plane in a filter", CreateLayer(new() { Filter = new PictureFilter(plane) }));
        Check("Plane in an image", recorder => DrawPicture(recorder, plane, null));
        Check("Space with crossing planes", static recorder =>
        {
            using var space = recorder.Space();
            recorder.FillRect(new(3, 3, 17, 17), Colors.Gold);
            DrawPlane(recorder, static r => r.FillRect(new(2, 2, 16, 16), Colors.Teal), isFlat: false, null);
            DrawPlane(recorder, static r => r.FillRect(new(4, 4, 15, 15), Colors.Coral), isFlat: true, null);
        });
        foreach (var isSeamless in (bool[])[false, true])
        {
            var layer = Record(CreateLayer(new() { Opacity = 0.5, IsSeamless = isSeamless }));
            Check($"Layer, {isSeamless}", recorder => recorder.Draw(layer));
            foreach (var spaceOfImage in (BlendSpace?[])[null, BlendSpace.Linear, BlendSpace.EncodedSrgb, BlendSpace.EncodedDisplayP3])
            {
                Check($"Layer in an image, {isSeamless}, {spaceOfImage}", recorder => DrawPicture(recorder, layer, spaceOfImage));
                var inner = Record(recorder => DrawPicture(recorder, layer, null));
                Check($"Layer in an image in an image, {isSeamless}, {spaceOfImage}", recorder => DrawPicture(recorder, inner, spaceOfImage));
            }
        }

        // The curve and the primaries of a screen have a last pass of their own, except for a Display P3 one that gets the numbers it blends.
        var formats = new[]
        {
            (PixelFormat.R16_G16_B16_A16_Float, OutputCurve.Pq, ColorPrimaries.Rec2020),
            (PixelFormat.R8_G8_B8_A8_UNorm_SRgb, OutputCurve.Srgb, ColorPrimaries.DisplayP3),
            (PixelFormat.R8_G8_B8_A8_UNorm, OutputCurve.Srgb, ColorPrimaries.DisplayP3),
        };
        foreach (var (screen, curve, primaries) in hasOldPixels ? [] : formats)
        {
            using var other = new GpuTarget(20, 20, hasDepth, screen, device: pipelines.Device);
            (target, options) = (other, options with { Output = new() { Curve = curve, Primaries = primaries, WhiteLevel = 200 }, Background = Colors.White });
            Check($"{curve}", static _ => { });
            Check($"{curve}, the same", static _ => { });
            Check($"Seamless layer, {curve}", CreateLayer(new() { Opacity = 0.5, IsSeamless = true }));
            Check($"Mode, {curve}", CreateLayer(new() { BlendMode = BlendMode.Multiply }));
            Check($"Plane, {curve}", recorder => recorder.Draw(plane));
        }

        void Check(string name, Action<PictureRecorder> draw, long? minAreaPixels = null)
        {
            var picture = Record(recorder =>
            {
                recorder.FillRect(new(2, 2, 12, 12), Colors.White);
                draw(recorder);
            });
            isFirst = !isFirst;
            using var renderer = new VulkanRenderer(pipelines.Device) { MinAreaPixels = minAreaPixels };
            pipelines.IsFailing = static _ => false;
            if (!isFirst)
            {
                Draw(renderer, plain);
            }
            Assert.IsTrue((isFirst ? renderer.PrepareAsync(picture, target.Framebuffer.OutputDescription, options) : renderer.PrepareAsync(picture)).Wait(s_timeout));
            var (created, thread) = ("", Environment.CurrentManagedThreadId);
            pipelines.IsFailing = _ =>
            {
                created += Environment.CurrentManagedThreadId == thread ? $"{Environment.StackTrace}\n" : "";
                return false;
            };
            Draw(renderer, picture);
            Assert.AreEqual("", created, $"{name}, {isFirst}");
            Assert.IsTrue(renderer.PrepareAsync(picture).IsCompletedSuccessfully, $"{name}, {isFirst}");
        }

        void Draw(VulkanRenderer renderer, Picture picture)
        {
            if (hasOldPixels)
            {
                target.Draw<int>(commands => renderer.Render(commands, target.Framebuffer, picture, options));
            }
            else
            {
                target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, options));
            }
        }

        static void DrawPlane(PictureRecorder recorder, Action<PictureRecorder> draw, bool isFlat, double? scale)
        {
            using var plane = recorder.Plane(isFlat ? Matrix4x4F64.CreateTranslation(2, 1, 5) : Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(60), new PlaneOptions { Scale = scale });
            draw(recorder);
        }

        // In a slot, as an application shows what it changes
        static void DrawPicture(PictureRecorder recorder, Picture picture, BlendSpace? space)
        {
            var slot = new ImageSlot(new(20, 20));
            slot.SetContent(new PictureImage(picture, new(0, 0, 20, 20), new(20, 20)) { BlendSpace = space });
            recorder.DrawImage(slot, new(0, 0, 20, 20));
        }
    }

    /// <summary>The last target can be a canvas. Its next picture goes over the pixels that it has, whatever numbers these are.</summary>
    [TestMethod]
    [DataRow(BlendSpace.Linear, false)]
    [DataRow(BlendSpace.Linear, true)]
    [DataRow(BlendSpace.EncodedSrgb, false)]
    [DataRow(BlendSpace.EncodedSrgb, true)]
    [DataRow(BlendSpace.EncodedDisplayP3, false)]
    [DataRow(BlendSpace.EncodedDisplayP3, true)]
    public void AfterACanvas_ItsNextPictureIsPrepared(BlendSpace space, bool isOpaque)
    {
        using var pipelines = new Pipelines();
        LayerOptions[] layers = [new() { Opacity = 0.5 }, new() { BlendMode = BlendMode.Multiply }, new() { Filter = new BlurFilter(2) }, new() { BackdropFilter = new BlurFilter(2), BackdropArea = new RectF64(0, 0, 9, 9) }];
        foreach (var (options, isFloat16) in layers.SelectMany(static options => new[] { (options, false), (options, true) }))
        {
            pipelines.IsFailing = static _ => false;
            using var renderer = new VulkanRenderer(pipelines.Device);
            using var canvas = renderer.CreateSurface(new(20, 20), new SurfaceOptions { BlendSpace = space, IsOpaque = isOpaque, IsFloat16 = isFloat16 });
            canvas.Render(Record(static recorder => recorder.FillRect(new(0, 0, 15, 15), Colors.Gold)));
            var picture = Record(CreateLayer(options));
            Assert.IsTrue(renderer.PrepareAsync(picture).Wait(s_timeout));
            var (created, thread) = ("", Environment.CurrentManagedThreadId);
            pipelines.IsFailing = _ =>
            {
                created += Environment.CurrentManagedThreadId == thread ? $"{Environment.StackTrace}\n" : "";
                return false;
            };
            Assert.IsTrue(canvas.Render(picture).IsComplete);
            Assert.AreEqual("", created, $"{options}, {isFloat16}");
        }
    }

    [TestMethod]
    public void AVideo_IsPrepared()
    {
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        Assert.IsTrue(renderer.PrepareAsync(Record(static recorder => recorder.FillRect(new(2, 2, 12, 12), Colors.White))).Wait(s_timeout));
        Assert.IsFalse(renderer.ImageStore.VideoPipelines.Has(0));
        Assert.IsFalse(renderer.ImageStore.VideoPipelines.Has(1));

        // Also before it has a frame (SDR video prepares slot 0 only, not the lazy roll-off slot 1).
        Assert.IsTrue(renderer.PrepareAsync(Record(static recorder => recorder.DrawImage(new VideoImage(new(16, 16), default), new(0, 0, 16, 16)))).Wait(s_timeout));
        Assert.IsTrue(renderer.ImageStore.VideoPipelines.Has(0));
        Assert.IsFalse(renderer.ImageStore.VideoPipelines.Has(1));

        // An HDR PQ video prepares slot 1 too.
        var hdrVideo = new VideoImage(new(16, 16), new VideoFormat { Matrix = VideoMatrix.Bt2020, BitDepth = 10, Profile = ColorProfile.FromCicp(9, 16) });
        Assert.IsTrue(renderer.PrepareAsync(Record(recorder => recorder.DrawImage(hdrVideo, new(0, 0, 16, 16)))).Wait(s_timeout));
        Assert.IsTrue(renderer.ImageStore.VideoPipelines.Has(1));
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void AGainMapAndHdrBitmap_ArePrepared()
    {
        using var pipelines = new Pipelines();
        using var target = new GpuTarget(16, 16, format: PixelFormat.R16_G16_B16_A16_Float, device: pipelines.Device);
        using var renderer = new VulkanRenderer(pipelines.Device);
        Assert.IsFalse(renderer.ImageStore.GainMapPipelines.Has(0));
        Assert.IsFalse(renderer.ImageStore.GainMapPipelines.Has(1));

        var baseBmp = new Bitmap(new(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, new byte[8 * 8 * 4]);
        var mapBmp = new Bitmap(new(4, 4), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, new byte[16]);
        var gm = new GainMapImage(baseBmp, mapBmp, new GainMapMetadata
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });
        var hdrBmp = Bitmap.FromArray(new byte[8 * 8 * 8], new(8, 8), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, peakLuminance: 4000);
        var pic = Record(recorder =>
        {
            recorder.DrawImage(gm, new(0, 0, 8, 8));
            recorder.DrawImage(hdrBmp, new(8, 0, 16, 8));
        });
        var options = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 2.0 } };

        Assert.IsTrue(renderer.PrepareAsync(pic, target.Framebuffer.OutputDescription, options).Wait(s_timeout));
        Assert.IsTrue(renderer.ImageStore.GainMapPipelines.Has(0));
        Assert.IsTrue(renderer.ImageStore.GainMapPipelines.Has(1));

        // First render on the main thread creates no pipeline.
        var (created, thread) = ("", Environment.CurrentManagedThreadId);
        pipelines.IsFailing = _ =>
        {
            created += Environment.CurrentManagedThreadId == thread ? $"{Environment.StackTrace}\n" : "";
            return false;
        };
        target.Draw<ulong>(commands => renderer.Render(commands, target.Framebuffer, pic, options));
        Assert.AreEqual("", created);

        // An SDR video or foreign texture with an HDR bitmap fallback also prepares GainMapPipelines[1].
        using var fallbackRenderer = new VulkanRenderer(pipelines.Device);
        var fallbackVideo = new VideoImage(new(8, 8), new VideoFormat()) { Fallback = hdrBmp };
        var fallbackPic = Record(recorder => recorder.DrawImage(fallbackVideo, new(0, 0, 8, 8)));
        Assert.IsTrue(fallbackRenderer.PrepareAsync(fallbackPic, target.Framebuffer.OutputDescription, options).Wait(s_timeout));
        Assert.IsTrue(fallbackRenderer.ImageStore.GainMapPipelines.Has(1), "HDR FallbackBitmap must prepare RollOff pipeline.");
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void ATargetThatNoFrameCanHave_CannotBePrepared()
    {
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var picture = Record(static recorder => recorder.FillRect(new(0, 0, 9, 9), Colors.White));
        foreach (var output in (OutputDescription[])[
            new(null), new(null, new OutputAttachmentDescription(PixelFormat.R32_UInt)), new(null, new OutputAttachmentDescription(PixelFormat.R8_G8_B8_A8_UNorm), new OutputAttachmentDescription(PixelFormat.R8_G8_B8_A8_UNorm))])
        {
            Assert.AreEqual("target", Assert.ThrowsExactly<ArgumentException>(() => _ = renderer.PrepareAsync(picture, output, default)).ParamName);
        }
    }

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }

    // A layer with two shapes, which has another one with a mode
    private static Action<PictureRecorder> CreateLayer(LayerOptions options, BlendMode modeOfShape = BlendMode.SourceOver) => recorder =>
    {
        using var layer = recorder.Layer(options);
        recorder.FillRect(new(4, 4, 16, 16), new LinearGradient(new(0, 0), new(20, 0), Colors.Red, Colors.Blue));
        using var shape = recorder.Layer(new LayerOptions { BlendMode = modeOfShape });
        recorder.FillRect(new(6, 6, 18, 18), Colors.Teal);
    };

    private static LayerFilter CreateFilter(FilterNodeKind kind)
    {
        return kind switch
        {
            FilterNodeKind.Source => LayerFilter.Source,
            FilterNodeKind.Crop => new CropFilter(new(3, 3, 9, 9)),
            FilterNodeKind.Blur => new BlurFilter(2),
            FilterNodeKind.DropShadow => new DropShadowFilter(new(1, 1), 2, Colors.Black),
            FilterNodeKind.ColorMatrix => new ColorMatrixFilter(ColorMatrix.CreateInversion(1)),
            FilterNodeKind.Curves => new ColorCurveFilter { Red = ColorCurve.CreateTable(1, 0) },
            FilterNodeKind.Offset => new OffsetFilter(new(1.5, 1)),
            FilterNodeKind.Flood => new FloodFilter(Colors.Red),
            FilterNodeKind.Merge => new MergeFilter(new OffsetFilter(new(1, 1)), LayerFilter.Source),
            FilterNodeKind.Blend => new BlendFilter(BlendMode.Overlay, new FloodFilter(Colors.Red)),
            FilterNodeKind.Arithmetic => new ArithmeticFilter(1, 0.5, 0.5, 0, new FloodFilter(Colors.Red)),
            FilterNodeKind.Morphology => new MorphologyFilter(new(2, 2)),
            FilterNodeKind.Convolution => new ConvolutionFilter(3, 1, 1, 2, 1),
            FilterNodeKind.Tile => new TileFilter { Input = new CropFilter(new(2, 2, 7, 7)) },
            FilterNodeKind.Displacement => new DisplacementFilter(LayerFilter.Source, 5),
            FilterNodeKind.Noise => new NoiseFilter(new(0.1, 0.1)),
            FilterNodeKind.Light => new DiffuseLightFilter(LightSource.CreateDistant(45, 45)),
            FilterNodeKind.Picture => new PictureFilter(Record(static recorder => recorder.FillRect(new(3, 3, 8, 8), Colors.Teal))),
            _ => throw new NotSupportedException($"{kind}"),
        };
    }

    [TestMethod]
    public void APictureThatCannotBePrepared_StopsNoLaterFrame()
    {
        using var pipelines = new Pipelines();
        using var target = new GpuTarget(20, 20, hasDepth: true, device: pipelines.Device);
        using var renderer = new VulkanRenderer(pipelines.Device) { HasExactPipelines = true };
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = renderer.PrepareAsync(null!));
        pipelines.IsFailing = static _ => true;
        var picture = Record(static recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = new ColorMatrixFilter(ColorMatrix.CreateInversion(1)) });
            recorder.FillRect(new(0, 0, 20, 20), Colors.Black);
        });
        var task = renderer.PrepareAsync(picture);
        Assert.IsInstanceOfType<GraphicsException>(Assert.ThrowsExactly<AggregateException>(() => task.Wait(s_timeout)).InnerException);
        Assert.IsTrue(pipelines.All.All(static pipeline => pipeline.IsDisposed));

        pipelines.IsFailing = static _ => false;
        Assert.AreEqual(Vector4.One, target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default))[0]);
        Assert.IsTrue(renderer.PrepareAsync(picture).Wait(s_timeout));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var canceledTask = renderer.PrepareAsync(picture, canceled.Token);
        Assert.IsTrue(canceledTask.IsCanceled);
        renderer.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = renderer.PrepareAsync(picture));
    }

    [TestMethod]
    public void DisposeWhileAPictureIsPrepared_ReleasesAll()
    {
        using var pipelines = new Pipelines();
        using var isBlocked = new ManualResetEventSlim();
        using var goOn = new ManualResetEventSlim();
        pipelines.IsFailing = _ =>
        {
            isBlocked.Set();
            Assert.IsTrue(goOn.Wait(s_timeout));
            return false;
        };
        var renderer = new VulkanRenderer(pipelines.Device);
        var task = renderer.PrepareAsync(Record(CreateLayer(new() { Filter = new BlurFilter(3) { Input = new NoiseFilter(new(0.1, 0.1)) } })));
        Assert.IsTrue(isBlocked.Wait(s_timeout));
        var dispose = Task.Run(renderer.Dispose);
        Assert.IsFalse(dispose.Wait(50));
        goOn.Set();
        Assert.IsTrue(dispose.Wait(s_timeout));
        Assert.IsInstanceOfType<ObjectDisposedException>(Assert.ThrowsExactly<AggregateException>(() => task.Wait(s_timeout)).InnerException);
        Assert.AreEqual(1, pipelines.Count);
        Assert.IsTrue(pipelines.All[0].IsDisposed);
    }

    [TestMethod]
    [DataRow(false, SubpixelOrder.None)]
    [DataRow(true, SubpixelOrder.None)]
    [DataRow(true, SubpixelOrder.Rgb)]
    public void Frames_LookTheSameWithAllPipelinesThatCanDrawThem(bool hasDepth, SubpixelOrder order)
    {
        const int Size = 64;
        var random = new RandomNumbers(8);
        var font = new InventedFont().Add(0, new PathBuilder().AddPolygon(new(5, 60), new(48, 3), new(90, 50)).Build());
        using var target = new GpuTarget(Size, Size, hasDepth);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var options = new RenderOptions { SubpixelOrder = order };
        for (var i = 0; i < 60; i++)
        {
            // Frames with colors only, with gradients, with images, and with shadows
            var recorder = new PictureRecorder();
            for (var j = 0; j < 12; j++)
            {
                AddShape(recorder, i % 4);
            }
            using (recorder.Layer(new LayerOptions { Opacity = 0.7f, IsSeamless = i % 2 == 0 }))
            {
                AddShape(recorder, i % 4);
                AddShape(recorder, i % 4);
            }
            Vector4[]? expected = null;
            for (var content = Math.Min(i % 4, 2); content < 6; content++)
            {
                // Without a later one, a frame creates its own. Shadows have their own pipeline, so they need no other one.
                renderer.MinContent = content;
                var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, options), RgbaFloat.White);
                expected ??= pixels;
                for (var j = 0; j < pixels.Length; j++)
                {
                    var error = Vector4.Abs(expected[j] - pixels[j]);
                    Assert.IsLessThanOrEqualTo(1e-5f, Math.Max(Math.Max(error.X, error.Y), Math.Max(error.Z, error.W)), $"Picture {i}, content {content}, pixel {j % Size}, {j / Size}: {pixels[j]} instead of {expected[j]}");
                }
            }
        }

        void AddShape(PictureRecorder recorder, int content)
        {
            var rect = RectF64.FromPoints(new(random.Next(-9, 70), random.Next(-9, 70)), new(random.Next(-9, 70), random.Next(-9, 70)));
            var color = Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0.2, 1.3));
            switch (random.NextInt(7))
            {
                case 0:
                    recorder.FillRect(rect, color);
                    break;
                case 1:
                    recorder.FillRoundedRect(new(rect, 5), color);
                    break;
                case 2:
                    recorder.Fill(new PathBuilder().AddEllipse(rect).Build(), color);
                    break;
                case 3:
                    using (recorder.Clip(new RoundedRectF64(rect, 9)))
                    {
                        recorder.DrawGlyphs(new(font, 20, [0, 0], [new(10, 30), new(30, 50)]), color);
                        recorder.FillRect(new(10, 10, 60.5, 60.5), color);
                    }
                    break;
                case 4 when content > 0:
                    recorder.FillEllipse(rect, new LinearGradient(new(0, 0), new(Size, Size), color, Colors.Teal));
                    break;
                case 5 when content > 1:
                    recorder.DrawImage(s_image, rect);
                    break;
                case 6 when content > 2:
                    recorder.DrawShadow(new(rect, 5), new Shadow { Color = color, Blur = random.Next(0, 20), IsInner = random.NextInt(2) == 0 });
                    break;
                default:
                    recorder.DrawGlyphs(new(font, 20, [0, 0], [new(rect.Left, rect.Top), new(rect.Right, rect.Bottom)]), color);
                    break;
            }
        }
    }

    // Until a call gets this item
    private static void WaitFor(PipelineSet<Item> set, int index, int expected) => Assert.IsTrue(SpinWait.SpinUntil(() => set.Get(index).Index == expected, s_timeout));

    private static void DrawWhiteImage(PictureRecorder recorder)
    {
        recorder.Clear();
        recorder.DrawImage(Bitmap.Create(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(255)), new(0, 0, 1, 1));
    }

    private sealed class Item(int index) : IDisposable
    {
        public int Index { get; } = index;

        public bool IsDisposed { get; private set; }

        public void Dispose() => IsDisposed = true;
    }

    // Creates items. Each one waits until the test lets it through.
    private sealed class Factory
    {
        private readonly object _lock = new();
        private readonly HashSet<int> _open = [];
        private readonly List<int> _begun = [];
        private readonly List<Item> _items = [];
        private int _inWork;

        public bool IsFailing { get; set; }

        public int FailingIndex { get; set; } = -1;

        public int InWork => Read(() => _inWork);

        public int[] Begun => Read(_begun.ToArray);

        public Item[] Items => Read(_items.ToArray);

        public Item Create(int index)
        {
            lock (_lock)
            {
                _begun.Add(index);
                _inWork++;
                Monitor.PulseAll(_lock);
                WaitUntil(() => _open.Contains(index));
                _inWork--;
                if (IsFailing || FailingIndex == index)
                {
                    throw new GraphicsException("Cannot create the item.");
                }
                var item = new Item(index);
                _items.Add(item);
                return item;
            }
        }

        public void LetThrough(int index)
        {
            lock (_lock)
            {
                _open.Add(index);
                Monitor.PulseAll(_lock);
            }
        }

        public void WaitForBegin(int index)
        {
            lock (_lock)
            {
                WaitUntil(() => _begun.Contains(index));
            }
        }

        private void WaitUntil(Func<bool> condition)
        {
            while (!condition())
            {
                if (!Monitor.Wait(_lock, s_timeout))
                {
                    throw new TimeoutException();
                }
            }
        }

        private T Read<T>(Func<T> read)
        {
            lock (_lock)
            {
                return read();
            }
        }
    }

    // A device that keeps the pipelines for draws that it has created, and lets some fail.
    private sealed class Pipelines : IDisposable
    {
        private readonly List<Pipeline> _pipelines = [];

        public Pipelines()
        {
            Device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions { OnResourceCreated = OnCreated });
        }

        public GraphicsDevice Device { get; }

        // For the index of a pipeline
        public Predicate<int> IsFailing { get; set; } = static _ => false;

        public int Count => All.Length;

        public Pipeline[] All
        {
            get
            {
                lock (_pipelines)
                {
                    return _pipelines.ToArray();
                }
            }
        }

        public void WaitForCount(int count) => Assert.IsTrue(SpinWait.SpinUntil(() => Count >= count, s_timeout));

        public void Dispose() => Device.Dispose();

        private void OnCreated(GraphicsObject resource)
        {
            if (resource is Pipeline { IsComputePipeline: false } pipeline)
            {
                int index;
                lock (_pipelines)
                {
                    index = _pipelines.Count;
                    _pipelines.Add(pipeline);
                }
                if (IsFailing(index))
                {
                    throw new GraphicsException("Cannot create the pipeline.");
                }
            }
        }
    }
}
