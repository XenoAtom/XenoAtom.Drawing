using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>A recording continues the last one. Only the rounding of the target may give away where it ended.</summary>
[TestClass]
public sealed class ContinuedRenderingTests
{
    private const int Width = 37;
    private const int Height = 23;
    private static readonly Rect32 s_view = new(0, 0, Width, Height);
    private static readonly RenderOptions s_continue = new() { ContinuesTarget = true };

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    public void TheSameRecordingTwice_ChangesThePixelsTwice(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Colors.Red.WithAlpha(0.5));
        Check(painter, painter.Draw(recorder, s_continue), _ => new(0.5, 0, 0, 0.5));
        Check(painter, painter.DrawOver(recorder, s_continue), _ => new(0.75, 0, 0, 0.75));

        recorder.Clear();
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOut }))
        {
            recorder.FillRect(s_view, Colors.White.WithAlpha(0.5));
        }
        Check(painter, painter.DrawOver(recorder, s_continue), _ => new(0.375, 0, 0, 0.375));
        Check(painter, painter.DrawOver(recorder, s_continue), _ => new(0.1875, 0, 0, 0.1875));
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.GpuWithDepth, true)]
    public void AnEmptySource_ErasesTheWholeClip(PainterKind kind, bool hasSecondColor)
    {
        using var painter = new TestPainter(kind, Width, Height, renderer => renderer.HasSecondColor = hasSecondColor);
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RectF64(2, 1, 32.5, 18)))
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Source }))
        {
        }
        var ground = new Vector4(0.25f, 0.5f, 0, 0.5f);
        Check(painter, painter.Draw(recorder, s_continue, ground), i =>
        {
            var (x, y) = (i % Width, i / Width);
            return x < 2 || x > 32 || y < 1 || y >= 18 ? ground : x == 32 ? ground * 0.5f : default;
        });
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    public void AFirstBackdrop_ReadsBeyondThePixelsItChanges(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        var red = new Rect32(0, 0, 16, Height);
        recorder.FillRect(red, Colors.Red);
        Check(painter, painter.Draw(recorder, s_continue), i => i % Width < red.Right ? new(1, 0, 0, 1) : default);

        // Every red pixel is outside the backdrop. Even a row with no earlier draws has something to blur.
        var area = new Rect32(16, 3, 25, 21);
        var before = new Vector4[Width * Height];
        for (var y = 0; y < Height; y++)
        {
            before.AsSpan(y * Width, red.Width).Fill(new(1, 0, 0, 1));
        }
        var blurred = BlurReference.Blur(before, Width, s_view, area, new(3, 3), ImageTile.Clamp);
        recorder.Clear();
        recorder.DrawBackdrop((RectF64)area, new Backdrop { Blur = 6 });
        var result = painter.DrawOver(recorder, s_continue);
        Check(painter, result, i =>
        {
            var (x, y) = (i % Width, i / Width);
            return area.Contains(new Point32(x, y)) ? blurred[(y - area.Top) * area.Width + x - area.Left] : before[i];
        }, 1.2 / 255);
        for (var i = 0; i < result.Length; i++)
        {
            if (!area.Contains(new Point32(i % Width, i / Width)))
            {
                Assert.AreEqual(before[i], result[i]);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.GpuWithDepth, true)]
    public void OneRecordingOrTen_HaveTheSamePixels(PainterKind kind, bool hasSecondColor)
    {
        using var painter = new TestPainter(kind, Width, Height, renderer => renderer.HasSecondColor = hasSecondColor);
        var whole = new PictureRecorder();
        var part = new PictureRecorder();
        var expected = new Vector4D[Width * Height];
        BlendMode[] modes =
        [
            BlendMode.SourceOver, BlendMode.Difference, BlendMode.DestinationOver, BlendMode.SourceAtop, BlendMode.Multiply,
            BlendMode.Xor, BlendMode.DestinationIn, BlendMode.Source, BlendMode.Screen, BlendMode.SourceOver,
        ];
        for (var n = 0; n < modes.Length; n++)
        {
            part.Clear();
            var mode = modes[n];
            var clip = new Rect32(n, n % 3, Width - n % 4, Height - n % 5);
            var shape = n == 0 ? s_view : new Rect32(3 + n % 5, n, Width - n, Height - n % 2);
            var color = Color.FromLinear(n % 2, n % 3 == 0 ? 1 : 0, n % 4 == 0 ? 0 : 1, 0.5);
            Record(part);
            Record(whole);

            // The clip cuts the result of the mode, not the source. Never round the reference at a recording boundary.
            var source = new Vector4D(color.R, color.G, color.B, 1) * color.A;
            for (var y = clip.Top; y < clip.Bottom; y++)
            {
                for (var x = clip.Left; x < clip.Right; x++)
                {
                    ref var pixel = ref expected[y * Width + x];
                    pixel = ReferenceBlender.Blend(shape.Contains(new Point32(x, y)) ? source : default, pixel, mode);
                }
            }
            var pixels = n == 0 ? painter.Draw(part, s_continue) : painter.DrawOver(part, s_continue);
            Check(painter, pixels, i => expected[i], 1.0 / 1024);

            void Record(PictureRecorder recorder)
            {
                using var cut = recorder.Clip((RectF64)clip);
                using var layer = recorder.Layer(new LayerOptions { BlendMode = mode });
                recorder.FillRect(shape, color);
            }
        }
        Check(painter, painter.Draw(whole, s_continue), i => expected[i], 1.0 / 1024);
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    public void OnlyTheRootSeesTheOldTarget(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        using (recorder.Layer(1))
        {
            recorder.ClearRect(s_view);
        }
        var ground = new Vector4(0.5f, 0.125f, 0.25f, 0.5f);
        Check(painter, painter.Draw(recorder, s_continue, ground), _ => ground);
        recorder.Clear();
        recorder.DrawBackdrop((RectF64)s_view, new Backdrop { ColorMatrix = ColorMatrix.CreateBrightness(0.5) });
        Check(painter, painter.DrawOver(recorder, s_continue), _ => new(0.25, 0.0625, 0.125, 0.5));
        Check(painter, painter.Draw(recorder, default, ground), _ => ground);
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    public void CopiesReuseTheirMemoryBeyondTheOldLimit(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        for (var i = 0; i < 301; i++)
        {
            using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference });
            recorder.FillRect(s_view, Colors.Red);
        }
        Check(painter, painter.Draw(recorder, s_continue, new Vector4(1)), _ => new(0, 1, 1, 1));
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void AContinuationCannotAlsoReplaceAFrame(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        var history = new RedrawHistory();
        painter.CheckThrows<ArgumentException>(recorder, s_continue with { Background = default(Color) });
        painter.CheckThrows<ArgumentException>(recorder, s_continue with { Area = PixelArea.Empty });
        painter.CheckThrows<ArgumentException>(recorder, s_continue with { Area = s_view });
        painter.CheckThrows<ArgumentException>(recorder, s_continue with { History = history });
        Assert.ThrowsExactly<ArgumentException>(() => history.Update(recorder, s_continue));
        Assert.ThrowsExactly<ArgumentException>(() => history.Update(Picture.Empty, s_continue));
        Assert.ThrowsExactly<ArgumentException>(() => recorder.ToBitmap(1, 1, s_continue));
        if (painter.Renderer is { } renderer)
        {
            Assert.ThrowsExactly<ArgumentException>(() => renderer.RenderToBitmap(recorder, 1, 1, s_continue));
            painter.CheckThrows<ArgumentException>(recorder, s_continue with { BlendSpace = BlendSpace.EncodedSrgb });
        }
    }

    [TestMethod]
    [DataRow(TextureUsage.RenderTarget, 1, 1)]
    [DataRow(TextureUsage.RenderTarget | TextureUsage.Sampled, 2, 1)]
    [DataRow(TextureUsage.RenderTarget | TextureUsage.Sampled, 1, 2)]
    public void TheFirstRecordingNeedsAReadableTargetEvenWithoutAMode(TextureUsage usage, int levels, int layers)
    {
        var device = GpuTarget.Device;
        using var rented = RendererPool.Rent(out var renderer);
        using var texture = device.CreateTexture(TextureDescription.Texture2D(Width, Height, (uint)levels, (uint)layers, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, usage));
        using var framebuffer = device.CreateFramebuffer(new FramebufferDescription(null, texture));
        using var commands = device.CreateCommandBuffer();
        commands.Begin();
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, framebuffer, Picture.Empty, s_continue));
        commands.End();
    }

    [TestMethod]
    public void AWorkingTarget_DoesNotRoundUntouchedNeighbors()
    {
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference }))
        {
            recorder.FillRect(new(10, 10, 11, 11), Colors.Red);
        }
        using var floats = new GpuTarget(Width, Height);
        var old = new RgbaFloat(0.123456789f, 100000f, 0, 1);
        var before = floats.Draw(_ => { }, old);
        var after = floats.DrawOver<Vector4>(commands => renderer.Render(commands, floats.Framebuffer, recorder, s_continue));
        Assert.AreNotEqual(before[10 * Width + 10], after[10 * Width + 10]);
        Assert.AreEqual(before[9 * Width + 9], after[9 * Width + 9]);

        using var words = new GpuTarget(Width, Height, format: PixelFormat.R16_G16_B16_A16_UNorm);
        var options = s_continue with { BlendSpace = BlendSpace.EncodedSrgb };
        var first = words.Draw<ulong>(_ => { }, new RgbaFloat(32769f / 65535, 0, 0, 1));
        var last = words.DrawOver<ulong>(commands => renderer.Render(commands, words.Framebuffer, recorder, options));
        Assert.AreNotEqual(first[10 * Width + 10], last[10 * Width + 10]);
        Assert.AreEqual(first[9 * Width + 9], last[9 * Width + 9]);
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void NoWrites_StillReportAnOmittedPicture(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Colors.Red);
        for (var i = 0; i < Picture.MaxDepth; i++)
        {
            recorder.Draw(recorder.Finish());
        }
        recorder.ClearRect(new RectF64(100, 100, 120, 120));
        Assert.IsTrue(recorder.Content.GetWrites(Matrix3x2F64.CreateScale(double.NaN), s_view).IsEmpty);
        painter.Draw(recorder, s_continue);
        Assert.AreEqual(RenderLimitKinds.Nesting, painter.Result.OmittedBy);
    }

    [TestMethod]
    public void ReplayingGpuCommands_ReadsWhatIsThereAtExecution()
    {
        using var target = new GpuTarget(Width, Height, true, PixelFormat.R8_G8_B8_A8_UNorm);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference }))
        {
            recorder.FillRect(s_view, Colors.Red);
        }
        var picture = recorder.Finish();
        var options = s_continue with { BlendSpace = BlendSpace.EncodedSrgb };
        target.Draw<uint>(_ => { }, RgbaFloat.White);
        using var commands = GpuTarget.Device.CreateCommandBuffer();
        commands.Begin();
        Assert.AreEqual(default(RenderResult), renderer.Render(commands, target.Framebuffer, picture, options));
        commands.End();
        renderer.Trim();
        foreach (var color in new uint[] { 0xFFFFFF00, 0xFFFFFFFF })
        {
            GpuTarget.Device.Submit(commands);
            var pixels = target.DrawOver<uint>(_ => { });
            Assert.IsTrue(pixels.All(pixel => pixel == color));
        }
    }

    [TestMethod]
    public void WhenATargetIsDrawnInParts_BackdropsReadTheSameOldPixels()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 64, 32), Colors.Red);
        var target = new WritableBitmap(new(64, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var renderer = new BitmapRenderer();
        renderer.Render(target, recorder);
        var other = new WritableBitmap(target.ToBitmap());
        recorder.Clear();
        recorder.DrawBackdrop(new RectF64(0, 0, 64, 64), new Backdrop { Blur = 4 });
        // Four rows of cells need two parts. Each part can read one more row for the blur.
        var split = new BitmapRenderer(CellLimits.Default with { RowItems = 3 });
        Assert.AreEqual(default(RenderResult), renderer.Render(target, recorder, s_continue));
        Assert.AreEqual(default(RenderResult), split.Render(other, recorder, s_continue));
        CollectionAssert.AreEqual(target.ToBitmap().Pixels.ToArray(), other.ToBitmap().Pixels.ToArray());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ContinuedDrawing_AllocatesNothingAfterWarmup(bool gpu)
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference }))
        {
            recorder.FillRect(s_view, Colors.Red);
        }
        recorder.DrawBackdrop(new RectF64(2, 0, 20, Height), new Backdrop { Blur = 3 });
        if (gpu)
        {
            using var target = new GpuTarget(Width, Height, true);
            using var rented = RendererPool.Rent(out var renderer);
            target.Draw(_ => { }, RgbaFloat.White);
            Measure(() =>
            {
                var commands = target.Commands;
                commands.Begin();
                var result = renderer.Render(commands, target.Framebuffer, recorder, s_continue);
                commands.End();
                GpuTarget.Device.Submit(commands).Wait();
                return result;
            });
        }
        else
        {
            var target = new WritableBitmap(s_view.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
            var renderer = new BitmapRenderer();
            Measure(() => renderer.Render(target, recorder, s_continue));
            renderer.MaxThreads = 1;
            Measure(() => renderer.Render(target, recorder, s_continue));
        }

        static void Measure(Func<RenderResult> draw)
        {
            for (var i = 0; i < 10; i++)
            {
                Assert.AreEqual(default(RenderResult), draw());
            }
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 4; i++)
            {
                draw();
            }
            Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }

    private static void Check(TestPainter painter, Vector4[] pixels, Func<int, Vector4D> expected, double tolerance = 0)
    {
        Assert.AreEqual(default(RenderResult), painter.Result);
        for (var i = 0; i < pixels.Length; i++)
        {
            var color = expected(i);
            Assert.IsLessThanOrEqualTo(tolerance, Vector4D.GetError(color, pixels[i]), $"Pixel {i % Width}, {i / Width}: {pixels[i]} instead of {color}");
        }
    }
}
