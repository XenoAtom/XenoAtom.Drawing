using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

[TestClass]
[TestCategory("Part1")]
public sealed class DrawingSurfaceTests
{
    private static readonly Rect32 s_view = new(0, 0, 40, 26);

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    public void TheViewChangesButASnapshotStaysEvenAfterDisposal(PainterKind kind)
    {
        using var painter = new TestPainter(kind, s_view.Width, s_view.Height);
        using var surface = Create(painter);
        Assert.AreEqual(default(SurfaceOptions), surface.Options);
        Assert.AreEqual(s_view.Size, surface.Size);
        var image = surface.View;
        var view = Show(image);
        Check(painter, view, _ => default);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Colors.Red);
        Assert.AreEqual(default(RenderResult), surface.Render(recorder));
        using var snapshot = surface.Snapshot();
        var picture = Show(snapshot).Finish();
        recorder.Clear();
        recorder.ClearRect(new RectF64(0, 0, 10, 26));
        surface.Render(recorder.Finish());
        Assert.AreSame(image, surface.View);
        Check(painter, view, x => x < 10 ? default : new(1, 0, 0, 1));
        surface.Dispose();
        recorder.Draw(picture);
        Check(painter, recorder, _ => new(1, 0, 0, 1));
        painter.CheckThrows<ObjectDisposedException>(view);
        snapshot.Dispose();
        painter.CheckThrows<ObjectDisposedException>(recorder);
        Assert.ThrowsExactly<ObjectDisposedException>(() => surface.Render(recorder));
        Assert.ThrowsExactly<ObjectDisposedException>(() => surface.Snapshot());
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void DrawingIntoItself_ReadsTheSnapshotOnly(PainterKind kind)
    {
        using var painter = new TestPainter(kind, s_view.Width, s_view.Height);
        using var surface = Create(painter);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 10, 26), Colors.Red);
        surface.Render(recorder);
        using var snapshot = surface.Snapshot();
        recorder.Clear();
        recorder.DrawImage(snapshot, new RectF64(5, 0, 45, 26));
        surface.Render(recorder);
        Check(painter, Show(surface.View), x => x < 15 ? new(1, 0, 0, 1) : default);
        Check(painter, Show(snapshot), x => x < 10 ? new(1, 0, 0, 1) : default);
        Assert.ThrowsExactly<ArgumentException>(() => surface.Render(Show(surface.View)));
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    public void AnOpaqueSurfaceHasFullAlphaBetweenModes(PainterKind kind)
    {
        using var painter = new TestPainter(kind, s_view.Width, s_view.Height);
        using var surface = Create(painter, new() { IsOpaque = true });
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Colors.Red);
        recorder.ClearRect(new RectF64(8, 0, 40, 26));
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn }))
        {
            recorder.FillRect(s_view, Colors.White.WithAlpha(0.5));
        }
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOver }))
        {
            recorder.FillRect(s_view, Colors.Blue);
        }
        Assert.AreEqual(default(RenderResult), surface.Render(recorder));
        Check(painter, Show(surface.View), x => new(x < 8 ? 0.5 : 0, 0, 0, 1));
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void AnOmissionLeavesNoPartOfTheRecording(PainterKind kind)
    {
        using var painter = new TestPainter(kind, s_view.Width, s_view.Height);
        using var surface = Create(painter);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Colors.Red.WithAlpha(0.5));
        surface.Render(recorder);
        var cycle = new ImageSlot(s_view.Size);
        cycle.SetContent(cycle);
        recorder.DrawImage(cycle, s_view);
        var result = surface.Render(recorder);
        Assert.AreEqual(RenderLimitKinds.Nesting, result.OmittedBy);
        Check(painter, Show(surface.View), _ => new(0.5, 0, 0, 0.5));
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void AViewInAPictureImage_ChangesWithTheSurface(PainterKind kind)
    {
        using var painter = new TestPainter(kind, s_view.Width, s_view.Height);
        using var surface = Create(painter);
        var image = new PictureImage(Show(surface.View).Finish(), s_view, s_view.Size);
        var page = Show(image);
        var part = new PictureRecorder();
        part.FillRect(s_view, Colors.Red);
        surface.Render(part);
        Check(painter, page, _ => new(1, 0, 0, 1));
        using var old = surface.Snapshot();
        part.Clear();
        part.ClearRect(new(0, 0, 8, s_view.Height));
        surface.Render(part);
        Check(painter, page, x => x < 8 ? default : new(1, 0, 0, 1));
        Assert.ThrowsExactly<ArgumentException>(() => surface.Render(page));
        Check(painter, Show(old), _ => new(1, 0, 0, 1));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DrawingAndShowing_AllocateNothingAfterWarmup(bool gpu)
    {
        var part = new PictureRecorder();
        part.FillRect(new(3, 5, 37, 19), Colors.Blue.WithAlpha(0.5));
        part.ClearRect(new(5, 6, 8, 10));
        if (gpu)
        {
            using var rented = RendererPool.Rent(out var renderer);
            using var target = new GpuTarget(s_view.Width, s_view.Height);
            using var surface = renderer.CreateSurface(s_view.Size);
            var page = Show(surface.View);
            Measure(() =>
            {
                var result = surface.Render(part);
                var commands = target.Commands;
                commands.Begin(CommandBufferBeginFlags.OneTime);
                result = result.Add(renderer.Render(commands, target.Framebuffer, page, default));
                commands.End();
                GpuTarget.Device.Submit(commands).Wait();
                return result;
            });
        }
        else
        {
            var renderer = new BitmapRenderer { MaxThreads = 1 };
            using var surface = renderer.CreateSurface(s_view.Size);
            var page = Show(surface.View);
            var target = new WritableBitmap(s_view.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
            Measure(() => surface.Render(part).Add(renderer.Render(target, page)));
        }

        static void Measure(Func<RenderResult> frame)
        {
            for (var i = 0; i < 12; i++)
            {
                Assert.AreEqual(default(RenderResult), frame());
            }
            var result = default(RenderResult);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 16; i++)
            {
                result = result.Add(frame());
            }
            Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.AreEqual(default(RenderResult), result);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void TheFirstEraseCanReplaceAllPixelsOrOnlyTheOnesInItsClip(PainterKind kind)
    {
        using var painter = new TestPainter(kind, s_view.Width, s_view.Height);
        foreach (var opaque in new[] { false, true })
        {
            using var surface = Create(painter, new() { IsOpaque = opaque });
            var part = new PictureRecorder();
            part.FillRect(s_view, Colors.Red);
            surface.Render(part);
            using var red = surface.Snapshot();
            part.Clear();
            using (part.Clip(new RectF64(0, 0, 20, 26)))
            {
                part.ClearRect(s_view);
                Assert.AreEqual(default(RenderResult), surface.Render(part));
            }
            using var half = surface.Snapshot();
            part.Clear();
            part.ClearRect(s_view);
            part.FillRect(new(0, 0, 5, 26), Colors.Blue);
            Assert.AreEqual(default(RenderResult), surface.Render(part));
            var empty = opaque ? new Vector4D(0, 0, 0, 1) : default;
            Check(painter, Show(surface.View), x => x < 5 ? new(0, 0, 1, 1) : empty);
            Check(painter, Show(half), x => x < 20 ? empty : new(1, 0, 0, 1));
            Check(painter, Show(red), _ => new(1, 0, 0, 1));
        }
    }

    [TestMethod]
    public void TooManyShapesInTheLastCell_LeaveTheFirstCellAlone()
    {
        using var painter = new TestPainter(PainterKind.Cpu, s_view.Width, s_view.Height);
        var renderer = new BitmapRenderer(CellLimits.Default with { Items = 10 });
        using var surface = renderer.CreateSurface(s_view.Size);
        var part = new PictureRecorder();
        part.FillRect(s_view, Colors.Blue);
        surface.Render(part);
        part.Clear();
        part.FillRect(new(0, 0, 4, 4), Colors.Red);
        for (var i = 0; i < 20; i++)
        {
            part.FillRect(new(36, 20, 40, 26), Colors.Red.WithAlpha(0.5));
        }
        Assert.AreEqual(RenderLimitKinds.Shapes, surface.Render(part).OmittedBy);
        Check(painter, Show(surface.View), _ => new(0, 0, 1, 1));
    }

    [TestMethod]
    public void AFailureWhileCreatingASurface_LeavesNothingAfterDisposal()
    {
        using var device = new TrackedDevice();
        for (var index = 0; ; index++)
        {
            using var renderer = new VulkanRenderer(device.Device);
            var failed = device.Fail(index, () =>
            {
                using var surface = renderer.CreateSurface(s_view.Size);
            });
            renderer.Dispose();
            Assert.AreEqual("", device.TakeAlive(), $"Failure at {index}");
            if (!failed)
            {
                break;
            }
        }
    }

    [TestMethod]
    public void DisposingTheRenderer_ReleasesSurfacesAndSnapshots()
    {
        using var device = new TrackedDevice();
        using var renderer = new VulkanRenderer(device.Device);
        using var surface = renderer.CreateSurface(s_view.Size);
        using var old = surface.Snapshot();
        var part = new PictureRecorder();
        part.ClearRect(s_view);
        surface.Render(part);
        renderer.Dispose();
        Assert.AreEqual("", device.TakeAlive());
        Assert.ThrowsExactly<ObjectDisposedException>(() => surface.Render(part));
        Assert.ThrowsExactly<ObjectDisposedException>(() => surface.Snapshot());
        Assert.ThrowsExactly<ObjectDisposedException>(() => renderer.CreateSurface(s_view.Size));
        Assert.ThrowsExactly<ObjectDisposedException>(() => old.ReadSlot());
    }

    [TestMethod]
    public void TheLiveViewOfGpuCommands_HasThePixelsOfTheirRecording()
    {
        using var rented = RendererPool.Rent(out var renderer);
        using var surface = renderer.CreateSurface(s_view.Size);
        using var target = new GpuTarget(s_view.Width, s_view.Height);
        var fill = new PictureRecorder();
        fill.FillRect(s_view, Colors.Red);
        surface.Render(fill);
        var page = Show(surface.View);
        target.Record(target.Commands, commands => renderer.Render(commands, target.Framebuffer, page, default));
        fill.Clear();
        fill.FillRect(s_view, Colors.Blue);
        for (var i = 0; i < 10; i++)
        {
            Assert.AreEqual(default(RenderResult), surface.Render(fill));
        }
        Assert.IsTrue(target.Submit<Vector4>(target.Commands).All(pixel => pixel == new Vector4(1, 0, 0, 1)));
        Assert.IsTrue(target.Draw(commands => renderer.Render(commands, target.Framebuffer, page, default)).All(pixel => pixel == new Vector4(0, 0, 1, 1)));
    }

    [TestMethod]
    public void OneModeAmongManyShapes_NeedsNoOtherVersion()
    {
        using var painter = new TestPainter(PainterKind.Gpu, s_view.Width, s_view.Height);
        painter.Renderer!.Layers.MaxInterrupts = 3;
        using var surface = Create(painter);
        var first = Read(surface);
        var part = new PictureRecorder();
        for (var i = 0; i < 20; i++)
        {
            part.FillRect(new(i, 0, i + 1, 26), Colors.Red);
        }
        part.ClearRect(new(0, 0, 3, 26));
        Assert.AreEqual(default(RenderResult), surface.Render(part));
        var next = Read(surface);
        Assert.AreSame(first.Content, next.Content);
        Assert.AreEqual(first.Revision + 1, next.Revision);
        Check(painter, Show(surface.View), x => x is >= 3 and < 20 ? new(1, 0, 0, 1) : default);
    }

    [TestMethod]
    public void SeveralPicturesThatNeedTooManyPassesTogether_CanBeDrawnApart()
    {
        using var painter = new TestPainter(PainterKind.Gpu, s_view.Width, s_view.Height);
        painter.Renderer!.Layers.MaxInterrupts = 3;
        using var surface = Create(painter);
        var part = new PictureRecorder();
        part.FillRect(s_view, Colors.White);
        surface.Render(part);
        var first = Read(surface);
        part.Clear();
        foreach (var color in new[] { Colors.Red, Colors.Blue })
        {
            using var layer = part.Layer(new LayerOptions { BlendMode = BlendMode.Difference });
            part.FillRect(s_view, color);
        }
        var pair = part.Finish();
        part.Draw(pair);
        part.Draw(pair);
        part.Draw(pair);
        Assert.AreEqual(default(RenderResult), surface.Render(part));
        Assert.AreEqual(first.Revision + 1, Read(surface).Revision);
        Check(painter, Show(surface.View), _ => new(0, 1, 0, 1));
    }

    [TestMethod]
    public void AFailedRecordingWithALiveImage_ReleasesTheImageAndKeepsTheVersion()
    {
        using var painter = new TestPainter(PainterKind.Gpu, s_view.Width, s_view.Height);
        painter.Renderer!.Layers.MaxInterrupts = 2;
        using var surface = Create(painter);
        using var source = Create(painter);
        var sourceBefore = Read(source);
        var before = Read(surface);
        using var snapshot = surface.Snapshot();
        var part = Show(source.View);
        for (var i = 0; i < 8; i++)
        {
            using var layer = part.Layer(new LayerOptions { BlendMode = BlendMode.Difference });
            part.FillRect(s_view, Colors.Blue);
        }
        Assert.AreEqual(RenderLimitKinds.Blending, surface.Render(part).OmittedBy);
        var after = Read(surface);
        Assert.AreSame(before.Content, after.Content);
        Assert.AreEqual(before.Revision, after.Revision);
        part.Clear();
        part.FillRect(s_view, Colors.Red);
        Assert.AreEqual(default(RenderResult), source.Render(part));
        Assert.AreSame(sourceBefore.Content, Read(source).Content);
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void ASpareOnlyLacksTheWritesSinceItsLastUse(PainterKind kind)
    {
        using var painter = new TestPainter(kind, s_view.Width, s_view.Height);
        using var surface = Create(painter);
        var first = Read(surface).Content;
        var part = new PictureRecorder();
        using (var saved = surface.Snapshot())
        {
            part.FillRect(new(5, 6, 9, 12), Colors.Red);
            Assert.AreEqual(default(RenderResult), surface.Render(part));
            part.Clear();
            part.FillRect(new(10, 6, 16, 12), Colors.Blue);
            Assert.AreEqual(default(RenderResult), surface.Render(part));
        }
        var missing = ((SurfacePixels)first!).Missing;
        Assert.IsTrue(missing.Contains(new Rect32(5, 6, 16, 12)));
        Assert.IsLessThan(s_view.Width, missing.Width);
        using var second = surface.Snapshot();
        part.Clear();
        part.FillRect(new(20, 6, 23, 12), Colors.White);
        Assert.AreEqual(default(RenderResult), surface.Render(part));
        Assert.AreSame(first, Read(surface).Content);
        Assert.IsTrue(((SurfacePixels)first).Missing.IsEmpty);
        var pixels = painter.Draw(Show(surface.View), default);
        Assert.AreEqual(new Vector4(1, 0, 0, 1), pixels[7 * s_view.Width + 6]);
        Assert.AreEqual(new Vector4(0, 0, 1, 1), pixels[7 * s_view.Width + 11]);
        Assert.AreEqual(Vector4.One, pixels[7 * s_view.Width + 21]);
        Assert.AreEqual(Vector4.Zero, pixels[7 * s_view.Width + 24]);
    }

    private static SlotState Read(DrawingSurface surface)
    {
        var state = surface.View.ReadSlot();
        state.Content!.EndRead();
        return state;
    }

    [TestMethod]
    public void ALongSeriesOfModes_IsSubmittedInPartsAndPublishedOnce()
    {
        using var painter = new TestPainter(PainterKind.Gpu, s_view.Width, s_view.Height);
        painter.Renderer!.Layers.MaxInterrupts = 3;
        using var surface = Create(painter);
        var part = new PictureRecorder();
        part.FillRect(s_view, Colors.White);
        surface.Render(part);
        part.Clear();
        for (var i = 0; i < 11; i++)
        {
            using var layer = part.Layer(new LayerOptions { BlendMode = BlendMode.Difference });
            part.FillRect(s_view, Colors.Red);
        }
        Assert.AreEqual(default(RenderResult), surface.Render(part));
        Check(painter, Show(surface.View), _ => new(0, 1, 1, 1));

        // The last draw is one picture. Its inner calls cannot be divided at this level.
        var many = part.Finish();
        part.FillRect(s_view, Colors.Red);
        part.FillRect(s_view, Colors.Teal);
        part.FillRect(s_view, Colors.White);
        part.Draw(many);
        Assert.AreEqual(RenderLimitKinds.Blending, surface.Render(part).OmittedBy);
        Check(painter, Show(surface.View), _ => new(0, 1, 1, 1));
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void AHistoryKeepsItsVersionAndFindsTheNextChanges(PainterKind kind)
    {
        using var painter = new TestPainter(kind, s_view.Width, s_view.Height);
        using var surface = Create(painter);
        var page = Show(surface.View);
        var history = new RedrawHistory();
        var options = new RenderOptions { Background = Colors.White, History = history };
        history.Update(page, options);
        history.GetArea(s_view.Size, 1);
        var part = new PictureRecorder();
        part.FillRect(new(2, 4, 6, 8), Colors.Red);
        surface.Render(part);
        Assert.IsTrue(painter.Draw(page, options).All(pixel => pixel == Vector4.One));
        history.EndFrame(default);
        part.Clear();
        part.FillRect(new(8, 4, 10, 8), Colors.Blue);
        surface.Render(part);
        history.Update(page, options);
        var area = history.GetArea(s_view.Size, 1);
        Assert.IsTrue(RedrawRenderingTests.Contains(area, 2, 5));
        Assert.IsTrue(RedrawRenderingTests.Contains(area, 9, 5));
        Assert.IsFalse(RedrawRenderingTests.Contains(area, 38, 22));
        history.EndFrame(default);
        history.Update(page, options);
        Assert.IsTrue(history.GetArea(s_view.Size, 1).IsEmpty);
    }

    [TestMethod]
    public void AViewNeedsTheSameKindOfRendererAndTheSameDevice()
    {
        using var cpu = new TestPainter(PainterKind.Cpu, s_view.Width, s_view.Height);
        using var gpu = new TestPainter(PainterKind.Gpu, s_view.Width, s_view.Height);
        using var bitmap = Create(cpu);
        using var texture = Create(gpu);
        gpu.CheckThrows<NotSupportedException>(Show(bitmap.View));
        cpu.CheckThrows<NotSupportedException>(Show(texture.View));
        using var other = new TrackedDevice();
        using var renderer = new VulkanRenderer(other.Device);
        using var surface = renderer.CreateSurface(s_view.Size);
        Assert.ThrowsExactly<NotSupportedException>(() => surface.Render(Show(texture.View)));
    }

    [TestMethod]
    public void ARecordingRejectedBeforeTheFirstDraw_DoesNotKeepAReader()
    {
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        using var surface = renderer.CreateSurface(s_view.Size);
        var first = Read(surface);
        using var other = new TrackedDevice();
        using var second = new VulkanRenderer(other.Device);
        using var target = new GpuTarget(s_view.Width, s_view.Height, device: other.Device);
        var page = Show(surface.View);
        target.Commands.Begin();
        Assert.ThrowsExactly<NotSupportedException>(() => second.Render(target.Commands, target.Framebuffer, page, default));
        var part = new PictureRecorder();
        part.FillRect(s_view, Colors.Red);
        Assert.AreEqual(default(RenderResult), surface.Render(part));
        Assert.AreSame(first.Content, Read(surface).Content);
        target.Commands.Reset();
    }

    [TestMethod]
    public void LaterWritesDoNotChangeThePixelsOfReplayableGpuCommands()
    {
        using var rented = RendererPool.Rent(out var renderer);
        using var surface = renderer.CreateSurface(s_view.Size);
        using var target = new GpuTarget(s_view.Width, s_view.Height);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Colors.Red);
        surface.Render(recorder);
        using var snapshot = surface.Snapshot();
        var shows = Show(snapshot);
        target.Record(target.Commands, commands => renderer.Render(commands, target.Framebuffer, shows, default));
        snapshot.Dispose();
        recorder.Clear();
        recorder.FillRect(s_view, Colors.Blue);
        surface.Render(recorder);
        surface.Dispose();
        renderer.Trim();
        for (var i = 0; i < 2; i++)
        {
            Assert.IsTrue(target.Submit<Vector4>(target.Commands).All(pixel => pixel == new Vector4(1, 0, 0, 1)));
        }
    }

    private static DrawingSurface Create(TestPainter painter, SurfaceOptions options = default)
        => painter.Renderer is { } renderer ? renderer.CreateSurface(s_view.Size, options) : new BitmapRenderer().CreateSurface(s_view.Size, options);

    private static PictureRecorder Show(ImageSource image)
    {
        var recorder = new PictureRecorder();
        recorder.DrawImage(image, s_view, new ImageOptions { Filter = ImageFilter.Nearest });
        return recorder;
    }

    private static void Check(TestPainter painter, PictureRecorder recorder, Func<int, Vector4D> expected)
    {
        var pixels = painter.Draw(recorder);
        Assert.AreEqual(default(RenderResult), painter.Result);
        for (var i = 0; i < pixels.Length; i++)
        {
            var color = expected(i % s_view.Width);
            Assert.IsLessThanOrEqualTo(1.0 / 255, Vector4D.GetError(color, pixels[i]), $"Pixel {i}: {pixels[i]} instead of {color}");
        }
    }
}
