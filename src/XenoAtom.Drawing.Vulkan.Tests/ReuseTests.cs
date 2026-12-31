using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Testing.Filters;
using XenoAtom.Drawing.Tests;
using XenoAtom.Drawing.Tests.Colors;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests that the data that stays on the GPU is right, whatever happens to the recordings that read it.</summary>
[TestClass]
[TestCategory("Part3")]
public sealed class ReuseTests
{
    private const int Width = 160;
    private const int Height = 120;

    // The buffer has so little place that it changes after a few frames.
    private const int MinCapacity = 1 << 10;
    private const int MinAtlasCapacity = 1 << 9;

    // Too large for a texture with others
    private static readonly Size32 s_photoSize = new(400, 200);

    private static readonly GeometryPath[] s_paths = [.. Enumerable.Range(0, 30).Select(CreatePath)];
    private static readonly InventedFont s_font = s_paths.Index().Aggregate(new InventedFont(), (font, item) => font.Add((uint)item.Index, item.Item));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ManyFrames_AreTheSameAsWithANewRenderer(bool hasDepth)
    {
        using var target = new GpuTarget(Width, Height, hasDepth);
        using var rented = RendererPool.Rent(out var renderer, MinCapacity, MinAtlasCapacity);
        var random = new RandomNumbers(1);
        for (var frame = 0; frame < 60; frame++)
        {
            var picture = CreatePicture(random, frame);
            var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default));
            CheckSame(DrawAlone(target, picture), pixels, $"Frame {frame}");
        }
        Assert.AreNotEqual(0, renderer.AtlasCount);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    public void RecordingSubmittedLate_ReadsItsOwnData(int framesOfAPicture)
    {
        // No shape comes back later, so the buffers and the textures keep their sizes and take turns, but not the ones that a recording waits
        // for. The coverage of a picture is in the atlas from its second frame on.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer, MinCapacity, MinAtlasCapacity);
        var random = new RandomNumbers(2);
        var waiting = new List<(CommandBuffer Commands, Picture Picture)>();
        Picture picture = null!;
        for (var frame = 0; frame < 200 * framesOfAPicture; frame++)
        {
            if (frame % framesOfAPicture == 0)
            {
                picture = CreatePicture(random, frame, isAllNew: true);
            }
            if (frame % 20 == 0)
            {
                var commands = GpuTarget.Device.CreateCommandBuffer();
                target.Record(commands, commands => renderer.Render(commands, target.Framebuffer, picture, default));
                waiting.Add((commands, picture));
            }
            else
            {
                target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default));
            }
        }

        Assert.AreEqual(framesOfAPicture > 1, renderer.AtlasCount > 0);

        // In another order, and twice.
        waiting.Reverse();
        foreach (var (commands, latePicture) in (ReadOnlySpan<(CommandBuffer, Picture)>)[.. waiting, .. waiting])
        {
            CheckSame(DrawAlone(target, latePicture), target.Submit<Vector4>(commands), "Late");
        }
        waiting.ForEach(item => item.Commands.Dispose());
    }

    [TestMethod]
    public void PhotosThatComeBack_CreateNoTexture()
    {
        // The textures have room for five of twelve photos. The list goes down, up and down again, and shows up to four at once.
        using var target = new GpuTarget(Width, Height);
        using var renderer = CreateRendererForPhotos(5);
        var created = 0;
        renderer.ImageStore.TextureCreated = _ => created++;
        var photos = CreatePhotos(12);
        var recorder = new PictureRecorder();
        foreach (var isDown in new[] { true, false, true })
        {
            for (var i = 0; i <= 24; i++)
            {
                DrawAndCheck((isDown ? i : 24 - i) * 15);
            }
            Assert.AreEqual(5, created);
        }

        // A recording that is submitted late needs its photos, while the others go by. They get new textures as long as it can read the old ones.
        using (var late = GpuTarget.Device.CreateCommandBuffer())
        {
            target.Record(late, commands => Render(commands, 0));
            for (var i = 0; i <= 24; i++)
            {
                DrawAndCheck(i * 15);
            }
            Assert.IsGreaterThan(5, created);
            CheckPhotos(target.Submit<Vector4>(late), 0);
        }
        var count = created;
        for (var i = 0; i <= 24; i++)
        {
            DrawAndCheck(i * 15);
        }
        Assert.AreEqual(count, created);

        void DrawAndCheck(int top) => CheckPhotos(target.Draw(commands => Render(commands, top)), top);

        void Render(CommandBuffer commands, int top)
        {
            DrawPhotos(recorder, photos, top);
            renderer.Render(commands, target.Framebuffer, recorder, default);
        }

        // Each photo has one gray. The texture unit of Lavapipe decodes it with an error of up to a third of a step.
        void CheckPhotos(Vector4[] pixels, int top)
        {
            for (var i = 0; i < photos.Length; i++)
            {
                var y = 25 + i * 40 - top;
                if (y is >= 0 and < Height)
                {
                    var pixel = pixels[y * Width + 50];
                    var gray = photos[i].Pixels[0];
                    var numbers = (Math.Round(ColorReference.Encode(pixel.X) * 255), Math.Round(ColorReference.Encode(pixel.Y) * 255), Math.Round(ColorReference.Encode(pixel.Z) * 255), pixel.W);
                    Assert.AreEqual(((double)gray, (double)gray, (double)gray, 1f), numbers, $"Photo {i} at {top}: {pixel}");
                }
            }
        }
    }

    [TestMethod]
    public void PhotosOfTwoTargets_KeepTheirPixels()
    {
        // The window only draws what has changed. Its first photo stays, and is drawn again when the mark over it moves, long after others have its texture.
        // The recordings of the other target are submitted late, while the window goes on.
        using GpuTarget window = new(Width, Height), other = new(Width, Height), whole = new(Width, Height);
        using var renderer = CreateRendererForPhotos(5);
        using var rented = RendererPool.Rent(out var wholeRenderer);
        using var late = GpuTarget.Device.CreateCommandBuffer();
        var owners = new Dictionary<ImageTexture, long>();
        var count = 0;
        var options = new RenderOptions { Background = Colors.White };
        var photos = CreatePhotos(13);
        var list = photos[1..];
        var (recorder, lateRecorder, history) = (new PictureRecorder(), new PictureRecorder(), new RedrawHistory());
        for (var i = 0; i < 100; i++)
        {
            if (i % 8 == 1)
            {
                DrawPhotos(lateRecorder, photos, i * 4);
                other.Record(late, commands => renderer.Render(commands, other.Framebuffer, lateRecorder, options));
            }

            DrawPhotos(recorder, list, Math.Abs(i % 48 - 24) * 15);
            recorder.DrawImage(photos[0], RectF64.FromSize(100, 10, 60, 30));
            recorder.FillRect(RectF64.FromSize(100 + i / 25 * 10, 10, 10, 10), Colors.Red);
            history.Update(recorder, options);
            var area = history.GetArea(new(Width, Height), 1);
            history.EndFrame(default);
            var pixels = window.DrawOver<Vector4>(commands => renderer.Render(commands, window.Framebuffer, recorder, options with { Area = area }));
            CheckSame(DrawWhole(recorder), pixels, $"Frame {i}");
            foreach (var page in renderer.ImageCache.Pages)
            {
                var texture = page.Texture!;
                if (owners.TryGetValue(texture, out var order) && order != page.Order)
                {
                    count++;
                }
                owners[texture] = page.Order;
            }

            if (i % 8 == 6)
            {
                CheckSame(DrawWhole(lateRecorder), other.Submit<Vector4>(late), $"Late frame {i}");
            }
        }
        Assert.IsGreaterThan(10, count, "Textures that were taken over");

        Vector4[] DrawWhole(PictureRecorder recorder) => whole.Draw(commands => wholeRenderer.Render(commands, whole.Framebuffer, recorder, options));
    }

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear, true, true)]
    [DataRow(BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, true, false)]
    [DataRow(BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedLinear, true, false)]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded, true, false)]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear, false, false)]
    public void Photos_OnlyShareMatchingTextures(BitmapFormat format, BitmapAlpha alpha, bool withLevels, bool canShare)
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = CreateRendererForPhotos(format.NeedsFloat ? 2 : 1);
        // The second draw is the one that looks for bitmaps that nobody has any more.
        for (var i = 0; i < ImageCache.SweepInterval - 2; i++)
        {
            renderer.ImageCache.BeginFrame();
        }
        var first = Draw(format, alpha, withLevels);
        first.WrittenArea = new(Point32.Zero, s_photoSize);
        target.Commands.Reset();
        if (canShare)
        {
            GC.Collect(); // The first photo itself can be gone when its texture leaves the cache.
        }
        var second = Draw(BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear, true);
        Assert.AreEqual(canShare, ReferenceEquals(first, second));
        Assert.AreEqual(default, second.WrittenArea);

        [MethodImpl(MethodImplOptions.NoInlining)]
        ImageTexture Draw(BitmapFormat format, BitmapAlpha alpha, bool withLevels)
        {
            var photo = Bitmap.Create(s_photoSize, format, alpha, 0, static (pixels, _) => pixels.Clear());
            var recorder = new PictureRecorder();
            recorder.DrawImage(photo, withLevels ? new(0, 0, 60, 30) : new(0, 0, 400, 200));
            target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            return renderer.ImageCache.Pages.Single().Texture!;
        }
    }

    [TestMethod]
    public void TwoRecordings_CanReadTheSameTextureInTurns()
    {
        using var first = GpuTarget.Device.CreateCommandBuffer();
        using var second = GpuTarget.Device.CreateCommandBuffer();
        first.Begin();
        second.Begin();
        var readers = new ReaderList();
        for (var i = 0; i < 32; i++)
        {
            readers.Add(first.CurrentRecording);
            readers.Add(second.CurrentRecording);
        }
        Assert.AreEqual(2, readers.Count);
        first.Reset();
        Assert.IsTrue(readers.HasAny());
        second.Reset();
        Assert.IsFalse(readers.HasAny());
    }

    [TestMethod]
    public void PhotosThatComeBack_AllocateNothing() => NewThread.Run(() =>
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = CreateRendererForPhotos(5);
        using var busyThreadPool = new BusyThreadPool();
        var photos = CreatePhotos(12);
        var recorder = new PictureRecorder();
        var commands = target.Commands;
        Assert.AreEqual(0, AllocatedBytes.Count(Scroll, Scroll));
        GpuDevice.CheckMessages();

        void Scroll()
        {
            for (var i = 0; i <= 48; i++)
            {
                DrawPhotos(recorder, photos, (i <= 24 ? i : 48 - i) * 15);
                commands.Begin(CommandBufferBeginFlags.OneTime);
                renderer.Render(commands, target.Framebuffer, recorder, default);
                commands.End();
                GpuTarget.Device.Submit(commands).Wait();
            }
        }
    });

    [TestMethod]
    public void DroppedRecording_LeavesItsData()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer, MinCapacity, MinAtlasCapacity);
        using var dropped = GpuTarget.Device.CreateCommandBuffer();
        var random = new RandomNumbers(3);
        for (var frame = 0; frame < 30; frame++)
        {
            var picture = CreatePicture(random, frame);
            target.Record(dropped, commands => renderer.Render(commands, target.Framebuffer, picture, default));
            dropped.Reset();
            var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default));
            CheckSame(DrawAlone(target, picture), pixels, $"Frame {frame}");
        }
    }

    [TestMethod]
    public void DisposedRenderer_Throws()
    {
        using var target = new GpuTarget(Width, Height);
        var renderer = new VulkanRenderer(GpuTarget.Device);
        var recorder = new PictureRecorder();
        var picture = recorder.Finish();
        renderer.Dispose();
        renderer.Dispose();
        target.Commands.Begin();
        Assert.ThrowsExactly<ObjectDisposedException>(() => renderer.Render(target.Commands, target.Framebuffer, picture, default));
        Assert.ThrowsExactly<ObjectDisposedException>(() => renderer.Render(target.Commands, target.Framebuffer, recorder, default));
        Assert.ThrowsExactly<ObjectDisposedException>(renderer.Trim);
        target.Commands.End();
    }

    [TestMethod]
    public void RendererDisposedBeforeTheSubmission_DrawsItsPicture()
    {
        using var target = new GpuTarget(Width, Height);
        var picture = CreatePicture(new(4), 0);
        using (var renderer = new VulkanRenderer(GpuTarget.Device))
        {
            target.Record(target.Commands, commands => renderer.Render(commands, target.Framebuffer, picture, default));
        }
        CheckSame(target.Submit<Vector4>(target.Commands), DrawAlone(target, picture), "Picture");
    }

    [TestMethod]
    public void FailedFrame_DoesNotChangeEarlierRecordingsOrTheNextFrame()
    {
        using var target = new GpuTarget(Width, Height);
        using var late = GpuTarget.Device.CreateCommandBuffer();
        var picture = CreatePicture(new(5), 1);
        var other = CreatePicture(new(6), 2);
        var expected = DrawAlone(target, picture);
        using (var renderer = new VulkanRenderer(GpuTarget.Device, MinCapacity, MinAtlasCapacity))
        {
            target.Record(target.Commands, commands => renderer.Render(commands, target.Framebuffer, picture, default));
            target.Commands.Reset();
            target.Record(late, commands => renderer.Render(commands, target.Framebuffer, picture, default));
            Assert.AreNotEqual(0, renderer.AtlasCount);

            // Without Begin, getting the recording fails after making and uploading the tiles.
            Assert.Throws<GraphicsException>(() => renderer.Render(target.Commands, target.Framebuffer, other, default));
            var next = target.Draw(commands => renderer.Render(commands, target.Framebuffer, other, default));
            CheckSame(DrawAlone(target, other), next, "After the failure");
        }
        CheckSame(expected, target.Submit<Vector4>(late), "Late");
        CheckSame(expected, target.Submit<Vector4>(late), "Again");
    }

    [TestMethod]
    public void TilesOfTheAtlas_HaveTheCoverageOfTheirEdges()
        => CheckFirstFrames(s_paths.Length, static (recorder, i) =>
        {
            recorder.Fill(s_paths[i], i % 2 == 0 ? FillRule.NonZero : FillRule.EvenOdd, Colors.White, Matrix3x2F64.CreateTranslation(i * 0.13, i * 0.07));
            return default;
        });

    [TestMethod]
    public void GlyphsOfTheAtlas_HaveTheCoverageOfTheirEdges()
    {
        // Glyphs that are turned or large have tiles, also where a small one would be an image.
        (double Size, double Angle)[] glyphs = [(13, 0.5), (24, 1.2), (40, 0.5), (40, -0.3), (90, 0), (90, 0.2)];
        CheckFirstFrames(glyphs.Length * 2, (recorder, i) =>
        {
            var (size, angle) = glyphs[i / 2];
            var run = GlyphRenderingTests.Turn(GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "HaS&", size), _ => angle);
            recorder.DrawGlyphs(run, Colors.White, Matrix3x2F64.CreateTranslation(20 + i * 0.13, 70 + i * 0.07));
            return i % 2 == 0 ? new() { TextWeightCorrection = 0 } : new();
        });
    }

    // The first frame computes the coverage, the second one keeps it, and the third one reads it.
    private static void CheckFirstFrames(int count, Func<PictureRecorder, int, RenderOptions> draw)
    {
        using var target = new GpuTarget(Width, Height);
        var (edgeCount, differenceCount, largest, text) = (0, 0, 0f, "");
        for (var i = 0; i < count; i++)
        {
            using var rented = RendererPool.Rent(out var renderer);
            var recorder = new PictureRecorder();
            var options = draw(recorder, i);
            var expected = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
            Assert.AreEqual(0, renderer.AtlasCount);
            for (var frame = 0; frame < 2; frame++)
            {
                var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
                Assert.AreNotEqual(0, renderer.AtlasCount);
                for (var j = 0; j < pixels.Length; j++)
                {
                    edgeCount += expected[j].X is > 0 and < 1 ? 1 : 0;
                    if (expected[j].X != pixels[j].X)
                    {
                        differenceCount++;
                        if (Math.Abs(expected[j].X - pixels[j].X) is var difference && difference > largest)
                        {
                            (largest, text) = (difference, string.Create(CultureInfo.InvariantCulture, $"picture {i}, frame {frame}, pixel {j % Width}, {j / Width} is {pixels[j].X:G9} and not {expected[j].X:G9}"));
                        }
                    }
                }
            }
        }

        // Not even the last bit differs, because it can decide how a color is rounded. Then a part of a frame would not have the pixels of the whole one.
        Assert.IsGreaterThan(1000, edgeCount);
        Assert.AreEqual(0, differenceCount, string.Create(CultureInfo.InvariantCulture, $"{differenceCount} of {edgeCount} pixels on edges differ, by up to {largest * 255:G3} steps of 255: {text}"));
    }

    [TestMethod]
    public void PartOfThePicture_IsCutByItsClip()
    {
        // The tiles are the same with and without the clip, which hides most of them.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var path = s_paths[0].Transform(Matrix3x2F64.CreateScale(1.5));
        var recorder = new PictureRecorder();
        recorder.Fill(path, Colors.White);
        var all = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        recorder.Clear();
        using (recorder.Clip(new RectF64(40, 30, 71, 50)))
        {
            recorder.Fill(path, Colors.White);
        }
        var part = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        for (var i = 0; i < all.Length; i++)
        {
            var isVisible = new Rect32(40, 30, 71, 50).Contains(new Point32(i % Width, i / Width));
            Assert.AreEqual(isVisible ? all[i] : default, part[i], $"Pixel {i % Width}, {i / Width}");
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)] // A working target
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)] // A clear
    public void FramesWithAWorkingTargetOrAClear_AllocateNothing(PixelFormat format)
    {
        using var target = new GpuTarget(Width, Height, format: format);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Colors.White);
        var commands = target.Commands;
        var allocated = 0L;
        for (var frame = 0; frame < 100; frame++)
        {
            commands.Begin(CommandBufferBeginFlags.OneTime);
            var start = GC.GetAllocatedBytesForCurrentThread();
            renderer.Render(commands, target.Framebuffer, recorder, default);
            if (frame >= 50)
            {
                allocated += GC.GetAllocatedBytesForCurrentThread() - start;
            }
            commands.End();
            GpuTarget.Device.Submit(commands).Wait();
        }
        GpuDevice.CheckMessages();
        Assert.AreEqual(0, allocated);
        Assert.AreEqual(format == PixelFormat.R8_G8_B8_A8_UNorm_SRgb ? 0 : 1, renderer.PipelineChanges);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Frames_AllocateNothing(bool isMoving) => NewThread.Run(() =>
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device, MinCapacity, MinAtlasCapacity) { MinAreaPixels = 1000, MinCommonPixels = 1, WaitsForAreas = true };
        var recorder = new PictureRecorder();
        var gradient = new LinearGradient(new(0, 0), new(100, 50), Colors.Red, Colors.Blue);
        GradientStop[] stops = [new(0, Colors.Red), new(0.2, Colors.Lime), new(1, Colors.Blue)];
        Gradient[] others = [new RadialGradient(new(50, 50), 40, stops), new SweepGradient(new(50, 50), stops) { Spread = GradientSpread.Repeat }]; // The last one is rare
        BlendMode[] modes = [BlendMode.Plus, BlendMode.Multiply, BlendMode.Overlay, BlendMode.DestinationIn, BlendMode.Luminosity]; // Each way to mix, and one that removes
        var inversion = new ColorMatrixFilter(ColorMatrix.CreateInversion(1)) { BlendSpace = BlendSpace.EncodedSrgb };
        var shadow = new DropShadowFilter(new(1, 2), 3, Colors.Black) { Input = inversion };
        var all = RandomFilters.CreateAllSteps(out var offset, out var flood, out var mix);
        var (glyphs, smallGlyphs) = (CreateGlyphs(500), CreateGlyphs(40));
        var wave = new PathBuilder();
        var commands = target.Commands;

        // After some frames, the lists have their sizes, also when all tiles are new in each frame. The one with all edges is the last: it grows until the old
        // ones are worth to leave out, after more than 300 frames. How much of the work this thread does depends on the thread pool. It does everything while
        // the pool is busy, so its lists are never larger than after that.
        using (new BusyThreadPool())
        {
            DrawFrames(400);
        }
        DrawFrames(100);
        Assert.AreEqual(0, DrawFrames(100));
        GpuDevice.CheckMessages();

        long DrawFrames(int count)
        {
            var start = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < count; frame++)
            {
                recorder.Clear();
                var matrix = isMoving ? Matrix3x2F64.CreateScale(1 + frame % 50 * 0.01) : Matrix3x2F64.CreateTranslation(frame % 50, 0);
                for (var i = 0; i < s_paths.Length; i++)
                {
                    recorder.Fill(s_paths[i], Colors.Teal, matrix);
                    recorder.Stroke(s_paths[i], new Stroke(2), Colors.Black, matrix);
                    recorder.StrokeLine(new(0, i), new(100, i * 3), new Stroke(3) { Join = LineJoin.Round, Cap = LineCap.Round }, Colors.Red, matrix);
                    recorder.FillRect(new(i, i, i + 20, i + 20), Colors.White, matrix);
                    recorder.Fill(s_paths[i], gradient, matrix);
                    recorder.FillRect(new(i, 50, i + 20, 70), others[i % 2], matrix);
                    recorder.DrawShadow(new(new RectF64(i, 30, i + 60, 90), 5), new Shadow { Color = Colors.Black, Blur = 2 + i, IsInner = i % 2 == 0 }, matrix);
                }
                recorder.DrawGlyphs(glyphs, Colors.Black, matrix);
                recorder.DrawGlyphs(smallGlyphs, Colors.Black, matrix);
                using (recorder.Clip(new RoundedRectF64(new(0, 0, 100, 100), 12), matrix))
                {
                    recorder.FillRect(new(0, 0, Width, Height), Colors.Teal);
                }
                using (recorder.Clip(s_paths[0], matrix))
                using (recorder.ClipOut(new RectF64(20, 20, 40, 40), matrix))
                {
                    recorder.FillRect(new(0, 0, 100, 100), Colors.Teal);
                    recorder.Fill(s_paths[1], Colors.Teal, matrix);
                }
                SetWave(wave, frame % 50 * 0.1);
                recorder.Fill(wave, FillRule.EvenOdd, gradient);
                recorder.Stroke(wave, new Stroke(2) { Join = LineJoin.Round }, Colors.Black, matrix);
                recorder.Stroke(wave, Matrix3x2F64.CreateScale(1, 0.5), new Stroke(2), Colors.Red);
                recorder.Stroke(s_paths[0], Matrix3x2F64.CreateScale(1, 1 + frame % 50 * 0.01), new Stroke(2), Colors.Red, matrix);
                using (recorder.Clip(wave))
                using (recorder.ClipOut(wave, matrix))
                {
                    recorder.FillRect(new(0, 0, 100, 100), Colors.Blue);
                    recorder.Fill(s_paths[1], Colors.Teal, matrix);
                }
                using (recorder.Clip([new(s_paths[0]) { Transform = matrix }, new(s_paths[1]), new(wave)]))
                {
                    recorder.FillRect(new(0, 0, 100, 100), Colors.Blue);
                }
                using (recorder.SharpEdges())
                {
                    recorder.Fill(s_paths[2], Colors.Teal, matrix);
                    recorder.Stroke(wave, new Stroke(2), Colors.Black, matrix);
                }
                using (recorder.Layer(0.5f))
                {
                    recorder.Fill(s_paths[2], gradient, matrix);
                    recorder.FillRect(new(10, 10, 50, 50), Colors.Teal);
                    for (var i = 0; i < 10; i++)
                    {
                        using var layer = recorder.Layer(0.5f);
                        recorder.FillRect(new(i * 10, 10, 90, 50), Colors.Red);
                        recorder.Fill(s_paths[i], Colors.Blue, matrix);
                    }
                }
                using (recorder.Layer(default, matrix))
                {
                    recorder.Fill(s_paths[3], gradient);
                    using var layer = recorder.Layer(new LayerOptions { Opacity = 0.5 }, matrix);
                    recorder.FillRect(new(10, 10, 50, 50), Colors.Red);
                    recorder.FillEllipse(new(10, 10, 50, 50), Colors.Teal);
                }
                using (recorder.Layer(new LayerOptions { IsSeamless = true }))
                {
                    recorder.Fill(s_paths[3], gradient, matrix);
                    recorder.FillEllipse(new(10, 10, 50, 50), Colors.Teal, matrix);
                }
                for (var i = 0; i < 6; i++)
                {
                    using var layer = recorder.Layer(new LayerOptions { Blur = 1 + i * 9 + frame % 50 * 0.1, ColorMatrix = ColorMatrix.CreateSaturation(0.5f), TintColor = i % 2 == 0 ? Colors.Black : null, BlendMode = modes[i % 2] });
                    recorder.Fill(s_paths[i], Colors.Teal, matrix);
                    recorder.DrawBackdrop(new(new RectF64(i * 9, 20, i * 9 + 40, 80), 5), new Backdrop { Blur = 1 + i * 9 + frame % 50 * 0.1, ColorMatrix = ColorMatrix.CreateSaturation(0.5f) }, matrix);
                }
                for (var i = 0; i < 3; i++)
                {
                    // The same steps with other numbers in each frame
                    using var layer = recorder.Layer(new LayerOptions { Filter = shadow, BlendMode = modes[i % 2] },
                        [new(shadow, new(i, frame % 7), 1 + i * 9 + frame % 50 * 0.1, Colors.Teal), new(inversion, ColorMatrix.CreateInversion(frame % 10 * 0.1))]);
                    recorder.Fill(s_paths[i], Colors.Red, matrix);
                }
                var turn = frame % 2 == 0 ? matrix : Matrix3x2F64.CreateRotation(0.1 + frame % 50 * 0.01);
                using (recorder.Layer(new LayerOptions { Filter = all }, [new(offset, new(frame % 50, 2.5)), new(flood, new RectF64(10, frame % 50, 90, 80)), new(mix, 0.1, 0.5, frame % 50 * 0.02, 0)], turn))
                {
                    recorder.Fill(s_paths[6], Colors.Red);
                }
                foreach (var mode in modes)
                {
                    using (recorder.Layer(new LayerOptions { BlendMode = mode }))
                    {
                        recorder.Fill(s_paths[4], gradient, matrix);
                    }
                    using (recorder.Layer(new LayerOptions { BlendMode = mode }))
                    {
                        recorder.Fill(s_paths[5], Colors.Teal, matrix);
                        recorder.FillEllipse(new(10, 10, 50, 50), gradient, matrix);
                    }
                }
                commands.Begin(CommandBufferBeginFlags.OneTime);
                renderer.Render(commands, target.Framebuffer, recorder, default);
                commands.End();
                GpuTarget.Device.Submit(commands).Wait();
            }
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }

        static void SetWave(PathBuilder wave, double phase)
        {
            wave.Clear();
            wave.MoveTo(new(0, 100));
            for (var x = 0; x <= 100; x += 5)
            {
                wave.LineTo(new(x, 50 + 30 * Math.Sin(x * 0.1 + phase)));
            }
            wave.QuadraticTo(new(120, 80), new(100, 100)).Close();
        }

        static GlyphRun CreateGlyphs(double size)
            => new(s_font, size, [.. Enumerable.Range(0, s_paths.Length).Select(i => (uint)i)], [.. Enumerable.Range(0, s_paths.Length).Select(i => new PointF64(i * 4.3, 90))]);
    });

    [TestMethod]
    public void RepeatedZoom_KeepsTheFrameLists()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Colors.White);
        // The dense corner leaves the window for most of the zoom.
        recorder.Draw(CreateHugePicture(10_000, 0), Matrix3x2F64.CreateScale(0.1) * Matrix3x2F64.CreateTranslation(143, 107));
        var picture = recorder.Finish();
        var commands = target.Commands;
        Cycle();
        Assert.AreEqual(0L, AllocatedBytes.Count(Cycle, Cycle));

        void Cycle()
        {
            for (var i = 0; i < 360; i++)
            {
                var scale = 1 + Math.Min(i, 360 - i) * 0.05;
                commands.Begin(CommandBufferBeginFlags.OneTime);
                var result = renderer.Render(commands, target.Framebuffer, picture, new RenderOptions { Transform = Matrix3x2F64.CreateScale(scale) });
                commands.End();
                GpuTarget.Device.Submit(commands).Wait();
                Assert.IsTrue(result.IsComplete);
            }
        }
    }

    [TestMethod]
    public void MemoryOfAHugeFrame_IsGivenBack()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device, MinCapacity, MinAtlasCapacity);
        var random = new RandomNumbers(8);
        var pictures = Enumerable.Range(0, 4).Select(i => CreatePicture(random, i)).ToArray();
        var expected = pictures.Select(picture => DrawAlone(target, picture)).ToArray();
        DrawFrames(2 * ListUse.FrameCount);
        var (heap, edgeCapacity) = (GC.GetTotalMemory(forceFullCollection: true), renderer.EdgeCapacity);

        var huge = CreateHugePicture(100_000, 20_000);
        target.Draw(commands => renderer.Render(commands, target.Framebuffer, huge, default));
        huge = null;
        var (hugeHeap, hugeEdges, hugeMemory) = (GC.GetTotalMemory(forceFullCollection: true), renderer.EdgeCapacity, GetGpuMemory());
        Assert.IsGreaterThan(heap + 10 * ListUse.LargeSize, hugeHeap);
        Assert.IsGreaterThan(8 * edgeCapacity, hugeEdges);

        DrawFrames(4 * ListUse.FrameCount);
        Assert.IsLessThan(heap + ListUse.LargeSize, GC.GetTotalMemory(forceFullCollection: true));
        Assert.IsLessThanOrEqualTo(2 * edgeCapacity, renderer.EdgeCapacity);
        Assert.IsLessThan(hugeMemory - hugeEdges * (long)Unsafe.SizeOf<TileEdge>() / 2, GetGpuMemory());

        void DrawFrames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                var i = frame % pictures.Length;
                CheckSame(expected[i], target.Draw(commands => renderer.Render(commands, target.Framebuffer, pictures[i], default)), $"Frame {frame}");
            }
        }

        static long GetGpuMemory() => (long)GpuTarget.Device.GetMemoryStatistics().UsedBytes;
    }

    [TestMethod]
    public void TwoEdgeBuffersAtEachScale_StayForTheNextZoom()
    {
        using var edges = new EdgeStore(GpuTarget.Device, MinCapacity);
        Assert.AreEqual(0L, AllocatedBytes.Count(Cycle, Cycle));

        void Cycle()
        {
            for (var i = 0; i < 4; i++)
            {
                edges.BeginFrame();
                edges.Replace(i < 2 ? 16 * MinCapacity : MinCapacity, []);
            }
        }
    }

    [TestMethod]
    public void SmallReplacements_AgeTheSparePagesIndependently()
    {
        using var edges = new EdgeStore(GpuTarget.Device, MinCapacity);
        using var atlas = new AtlasStore(GpuTarget.Device, MinAtlasCapacity);
        edges.Replace(16 * MinCapacity, []);
        var buffer = edges.Buffer;
        var texture = atlas.Texture;
        edges.Replace(MinCapacity, []);
        atlas.Replace(16 * MinAtlasCapacity);
        var large = atlas.Texture;
        atlas.Replace(MinAtlasCapacity);
        Assert.AreSame(texture, atlas.Texture);
        for (var i = 1; i <= 600; i++)
        {
            edges.BeginFrame();
            atlas.BeginFrame();
            edges.Replace(MinCapacity, []);
            atlas.Replace(MinAtlasCapacity);
            Assert.AreEqual(i == 600, buffer.IsDisposed);
            Assert.AreEqual(i == 600, large.IsDisposed);
        }
    }

    [TestMethod]
    public void SmallAreas_KeepTheLastCompleteAndLargeFramesTilePages()
    {
        using var edges = new EdgeStore(GpuTarget.Device, MinCapacity);
        using var atlas = new AtlasStore(GpuTarget.Device, MinAtlasCapacity);
        edges.BeginFrame();
        atlas.BeginFrame();
        var firstBuffer = edges.Buffer;
        var firstTexture = atlas.Texture;
        edges.BeginFrame(FrameExtent.Large);
        atlas.BeginFrame(FrameExtent.Large);
        edges.Replace(2 * MinCapacity, []);
        atlas.Replace(2 * MinAtlasCapacity);
        var secondBuffer = edges.Buffer;
        var secondTexture = atlas.Texture;
        edges.BeginFrame(FrameExtent.Small);
        atlas.BeginFrame(FrameExtent.Small);
        edges.Replace(4 * MinCapacity, []);
        atlas.Replace(4 * MinAtlasCapacity);
        for (var i = 0; i <= ListUse.FrameCount; i++)
        {
            edges.BeginFrame(FrameExtent.Small);
            atlas.BeginFrame(FrameExtent.Small);
        }
        Assert.IsFalse(firstBuffer.IsDisposed || secondBuffer.IsDisposed || firstTexture.IsDisposed || secondTexture.IsDisposed);
        // The next complete frame had a chance to take the spares and left them out.
        edges.BeginFrame();
        atlas.BeginFrame();
        edges.BeginFrame();
        atlas.BeginFrame();
        Assert.IsTrue(firstBuffer.IsDisposed && secondBuffer.IsDisposed && firstTexture.IsDisposed && secondTexture.IsDisposed);
    }

    [TestMethod]
    [DataRow(4, true)]
    [DataRow(8, false)]
    public void SparePages_CanBeUpToFourTimesLarger(int factor, bool canReuse)
    {
        using var edges = new EdgeStore(GpuTarget.Device, MinCapacity);
        using var atlas = new AtlasStore(GpuTarget.Device, factor * MinAtlasCapacity);
        edges.Replace(factor * MinCapacity, []);
        var buffer = edges.Buffer;
        var texture = atlas.Texture;
        edges.Replace(MinCapacity, []);
        atlas.Replace(MinAtlasCapacity);
        edges.Replace(MinCapacity, []);
        atlas.Replace(MinAtlasCapacity);
        Assert.AreEqual(canReuse, edges.Buffer == buffer);
        Assert.AreEqual(canReuse, atlas.Texture == texture);
        Assert.AreEqual(MinCapacity, edges.Capacity);
        if (canReuse)
        {
            Assert.AreEqual((long)factor * MinCapacity * Unsafe.SizeOf<TileEdge>(), edges.GetBytes(0));
        }
    }

    [TestMethod]
    public void SparePages_WithReadersAreNotReused()
    {
        using var edges = new EdgeStore(GpuTarget.Device, MinCapacity);
        using var atlas = new AtlasStore(GpuTarget.Device, MinAtlasCapacity);
        using var commands = GpuTarget.Device.CreateCommandBuffer();
        commands.Begin();
        edges.AddReader(commands.CurrentRecording);
        atlas.AddReader(commands.CurrentRecording);
        var buffer = edges.Buffer;
        var texture = atlas.Texture;
        for (var i = 0; i < 2; i++)
        {
            edges.Replace(MinCapacity, []);
            atlas.Replace(MinAtlasCapacity);
            Assert.AreNotSame(buffer, edges.Buffer);
            Assert.AreNotSame(texture, atlas.Texture);
        }
        commands.Reset();
    }

    [TestMethod]
    public void AtlasThatFillsAtTwoScales_ReusesBothSizes()
    {
        using var atlas = new AtlasStore(GpuTarget.Device, MinAtlasCapacity);
        Assert.AreEqual(0L, AllocatedBytes.Count(Cycle, Cycle));

        void Cycle()
        {
            atlas.Replace(MinAtlasCapacity * 2);
            atlas.Replace(MinAtlasCapacity * 2);
            atlas.Replace(MinAtlasCapacity);
        }
    }

    [TestMethod]
    public void UnusedSparePages_ExpireRegardlessOfSize()
    {
        using var edges = new EdgeStore(GpuTarget.Device, MinCapacity);
        using var atlas = new AtlasStore(GpuTarget.Device, MinAtlasCapacity);
        foreach (var factor in new[] { 4, 8 })
        {
            edges.Replace(factor * MinCapacity, []);
            atlas.Replace(factor * MinAtlasCapacity);
            var (largeBuffer, largeTexture) = (edges.Buffer, atlas.Texture);
            edges.Replace(MinCapacity, []);
            atlas.Replace(MinAtlasCapacity);
            for (var frame = 1; frame <= 2 * ListUse.FrameCount; frame++)
            {
                edges.BeginFrame();
                atlas.BeginFrame();
                Assert.AreEqual(frame >= ListUse.FrameCount, largeBuffer.IsDisposed, $"{factor} times, frame {frame}");
                Assert.AreEqual(frame >= ListUse.FrameCount, largeTexture.IsDisposed, $"{factor} times, frame {frame}");
            }
            Assert.IsFalse(edges.Buffer.IsDisposed || atlas.Texture.IsDisposed);
        }
    }

    [TestMethod]
    public void MemoryOfAPathWithManyLines_IsGivenBack()
    {
        // Its tiles have the coverage of their pixels, so only the lists that make them are large.
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var small = CreateHugePicture(10, 10);
        DrawFrames(2 * ListUse.FrameCount);
        var heap = GC.GetTotalMemory(forceFullCollection: true);

        var random = new RandomNumbers(8);
        var path = new PathBuilder().MoveTo(new(0, Height));
        for (var i = 0; i < 100_000; i++)
        {
            path.LineTo(new(i * Width / 100_000.0, random.Next(0, Height)));
        }
        var recorder = new PictureRecorder();
        recorder.Fill(path.Build(), Colors.Teal);
        target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        (path, recorder) = (null, null);
        Assert.IsGreaterThan(heap + 4 * ListUse.LargeSize, GC.GetTotalMemory(forceFullCollection: true));

        DrawFrames(4 * ListUse.FrameCount);
        Assert.IsLessThan(heap + ListUse.LargeSize, GC.GetTotalMemory(forceFullCollection: true));

        void DrawFrames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                target.Draw(commands => renderer.Render(commands, target.Framebuffer, small, default));
            }
        }
    }

    [TestMethod]
    public void HugeFramesInEachSecond_AllocateNothing()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var small = CreateHugePicture(10, 0);
        var huge = CreateHugePicture(20_000, 0);
        var commands = target.Commands;
        DrawFrames(3 * ListUse.FrameCount);
        Assert.AreEqual(0, DrawFrames(5 * ListUse.FrameCount));
        GpuDevice.CheckMessages();

        long DrawFrames(int count)
        {
            var start = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < count; frame++)
            {
                commands.Begin(CommandBufferBeginFlags.OneTime);
                renderer.Render(commands, target.Framebuffer, frame % 60 == 0 ? huge : small, default);
                commands.End();
                GpuTarget.Device.Submit(commands).Wait();
            }
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SmallFrames_KeepTheListsOfTheRightFrame(bool nested)
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var picture = CreateHugePicture(20_000, 0);
        var options = new RenderOptions { Background = Colors.White };
        if (nested)
        {
            // Only the picture inside the image needs large lists. A caret must keep them.
            var recorder = new PictureRecorder();
            var area = new RectF64(0, 0, Width, Height);
            recorder.DrawImage(new PictureImage(picture, area, new(Width, Height)), area);
            Draw(recorder.Finish());
            Assert.AreEqual(1, renderer.PictureDraws);
            options = options with { Area = new Rect32(0, 0, 8, 8) };
        }
        else
        {
            // The new lists after Trim must never inherit the size of the old ones.
            Draw(picture);
            renderer.Trim();
        }
        var layers = renderer.Layers;
        for (var i = 0; i <= ListUse.FrameCount; i++)
        {
            Draw(Picture.Empty);
        }
        Assert.AreSame(layers, renderer.Layers);

        void Draw(Picture frame)
        {
            var commands = target.Commands;
            commands.Begin(CommandBufferBeginFlags.OneTime);
            Assert.IsTrue(renderer.Render(commands, target.Framebuffer, frame, options).IsComplete);
            commands.End();
            GpuTarget.Device.Submit(commands).Wait();
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LargeFrameAfterManySmallAreas_CreatesNothing(bool isComplete)
    {
        // A window shows a spinner for some seconds, and then it scrolls: all of it, or what is below a toolbar. The first frame has nothing yet.
        var size = new Size32(640, 400);
        using var device = new TrackedDevice();
        using var target = new GpuTarget(size.Width, size.Height, hasDepth: true, device: device.Device);
        using var renderer = new VulkanRenderer(device.Device);
        var scene = new PictureRecorder();
        new RandomScene(2, new(400, 200), 40, RandomSceneParts.All).Record(scene);
        var (picture, huge, recorder) = (scene.Finish(), CreateHugePicture(20_000, 100), new PictureRecorder());
        var complete = new RenderOptions { Background = Colors.White };
        PixelArea small = new Rect32(16, 16, 48, 40), large = isComplete ? PixelArea.Everything : new Rect32(0, 100, size.Width, size.Height);
        var commands = target.Commands;
        Submit(complete);
        DrawFrames(5, large);
        for (var round = 0; round < 3; round++)
        {
            var allocated = DrawFrames(ListUse.FrameCount + 1, small);
            Assert.IsTrue(round == 0 || allocated == 0, $"{allocated} bytes for small areas, round {round}"); // The first small area is something new
            device.TakeAlive();

            // The device frees the buffers for the uploads of the large frame after 120 submissions, and gets them again: some objects of 100 to 200 bytes.
            Assert.IsLessThan(2048, DrawFrames(1, large), $"Round {round}");
            Assert.AreEqual("", device.TakeAlive(), $"Round {round}");
        }
        GpuDevice.CheckMessages();

        long DrawFrames(int count, PixelArea area)
        {
            var allocated = 0L;
            for (var frame = 0; frame < count; frame++)
            {
                recorder.Clear();
                recorder.FillRect(new(16, 16, 48, 40), Colors.Teal);
                recorder.Draw(picture, Matrix3x2F64.CreateTranslation(200, 170));
                recorder.Draw(huge, Matrix3x2F64.CreateTranslation(10, 200));
                for (var i = 0; i < 50; i++)
                {
                    // An animation creates its gradients again in each frame.
                    recorder.FillRect(RectF64.FromSize(i * 12, 380, 10, 10), new LinearGradient(new(0, 0), new(0, 400), Colors.Red.WithAlpha(i / 50f), Colors.Blue));
                }
                allocated += Submit(complete with { Area = area });
            }
            return allocated;
        }

        long Submit(in RenderOptions options)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            commands.Begin(CommandBufferBeginFlags.OneTime);
            renderer.Render(commands, target.Framebuffer, recorder, options);
            commands.End();
            device.Device.Submit(commands).Wait();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AThousandCanvasRecordings_ReuseTheirMemoryAndKeepTheWindow(bool hasWindow)
    {
        using var device = new TrackedDevice();
        using var window = new GpuTarget(Width, Height, hasDepth: true, device: device.Device);
        using var canvas = new GpuTarget(32, 32, device: device.Device);
        using var renderer = new VulkanRenderer(device.Device) { WaitsForAreas = true, HasExactPipelines = true }; // No other thread creates something later
        var page = new PictureRecorder();
        page.Fill(s_paths[1], Colors.Teal);
        page.DrawGlyphs(GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Canvas", 16), Colors.Black, Matrix3x2F64.CreateTranslation(5, 25));
        page.DrawImage(TestImages.CreateSmooth(new Random(5), new(32, 32), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), new(96, 8, 128, 40));
        page.DrawBackdrop(new RectF64(0, 40, Width, Height), new Backdrop { Blur = 6 });
        var part = new PictureRecorder();
        part.FillRect(new(0, 0, 32, 32), Colors.Red);
        part.ClearRect(new(8, 8, 24, 24));
        var options = new RenderOptions { ContinuesTarget = true };
        if (hasWindow)
        {
            Draw(window, page, new RenderOptions { Background = Colors.White });
            Assert.IsGreaterThan(0, renderer.TileCount);
            Assert.IsGreaterThan(0, renderer.AtlasTaken);
            Assert.IsGreaterThan(0, renderer.ImageCache.Count);
            Assert.IsGreaterThan(0, renderer.LayerTargetCount);
        }
        else
        {
            // Exercise the same caches on a renderer that has never seen a complete frame.
            part.Draw(page.Finish(), Matrix3x2F64.CreateScale(0.2));
        }

        Draw(canvas, part, options);
        var sizes = Sizes();
        for (var i = 1; i < 1000; i++)
        {
            if (i == 500)
            {
                device.TakeAlive(); // What the first draws have created
            }
            Draw(canvas, part, options);
        }
        Assert.AreEqual(sizes, Sizes());
        Assert.AreEqual("", device.TakeAlive());
        if (hasWindow)
        {
            Draw(window, page, new RenderOptions { Background = Colors.White });
            Assert.AreEqual(0, renderer.NewEdgeCount);
            Assert.AreEqual(sizes, Sizes());
            Assert.AreEqual("", device.TakeAlive());
        }

        // A path moves to the atlas on its second draw. Count its tiles once, and only the slots of glyphs.
        (int Tiles, int GlyphSlots, int Images, int Layers) Sizes()
            => (renderer.TileCount, renderer.AtlasTaken - renderer.AtlasCount, renderer.ImageCache.Count, renderer.LayerTargetCount);

        void Draw(GpuTarget target, PictureRecorder recorder, in RenderOptions settings)
        {
            var commands = target.Commands;
            commands.Begin(CommandBufferBeginFlags.OneTime);
            var result = renderer.Render(commands, target.Framebuffer, recorder, settings);
            commands.End();
            device.Device.Submit(commands).Wait();
            Assert.AreEqual(default(RenderResult), result);
        }
    }

    [TestMethod]
    public void CaretOnAGlassPanel_IsASmallArea()
    {
        // The backdrop reads the pixels around the caret, so the whole panel is drawn again: a third of the window. The layer beside it is larger, so it has
        // textures of its own.
        using var device = new TrackedDevice();
        using var target = new GpuTarget(640, 400, hasDepth: true, device: device.Device);
        using var renderer = new VulkanRenderer(device.Device);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 640, 400), Colors.Teal);
        recorder.DrawBackdrop(new RectF64(10, 60, 300, 380), new Backdrop { Blur = 5 });
        using (recorder.Layer(new LayerOptions { Opacity = 0.5f }))
        {
            recorder.FillEllipse(new(310, 45, 600, 360), Colors.Red);
            recorder.FillEllipse(new(320, 60, 635, 395), Colors.Blue);
        }
        DrawFrames(5, new Rect32(0, 40, 640, 400));
        for (var round = 0; round < 3; round++)
        {
            DrawFrames(130, new Rect32(40, 100, 42, 120));
            device.TakeAlive();
            DrawFrames(1, new Rect32(0, 40, 640, 400));
            Assert.AreEqual("", device.TakeAlive(), $"Round {round}");
        }

        void DrawFrames(int count, PixelArea area)
        {
            for (var frame = 0; frame < count; frame++)
            {
                target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, new RenderOptions { Background = Colors.White, Area = area }));
            }
        }
    }

    [TestMethod]
    public void FullAtlas_StaysWhileSmallAreasAreDrawn()
    {
        // An animation has filled it. Some time later, it starts again if much of it is of no use any more, but a small area cannot say this.
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device, MinCapacity, MinAtlasCapacity);
        var recorder = new PictureRecorder();
        var pathCount = 0;
        while (renderer.AtlasCount < MinAtlasCapacity / 4)
        {
            pathCount++;
            DrawFrames(2, 0, default);
        }
        var used = -1;
        for (var step = 1; renderer.AtlasCount != used; step++)
        {
            used = renderer.AtlasCount;
            DrawFrames(2, step, default);
        }
        Assert.IsInRange(MinAtlasCapacity * 3 / 4, MinAtlasCapacity, used);

        DrawFrames(300, 0, new Rect32(0, 0, 20, 20));
        Assert.AreEqual(used, renderer.AtlasCount);
        DrawFrames(1, 0, default);
        Assert.AreEqual(used, renderer.AtlasCount);

        void DrawFrames(int count, int step, PixelArea area)
        {
            recorder.Clear();
            for (var i = 0; i < pathCount; i++)
            {
                recorder.Fill(s_paths[i], Colors.Teal);
            }
            if (step > 0)
            {
                recorder.Fill(s_paths[29], Colors.Red, Matrix3x2F64.CreateScale(0.5 + step * 0.01));
            }
            for (var i = 0; i < count; i++)
            {
                target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, new RenderOptions { Background = Colors.White, Area = area }));
            }
        }
    }

    // With textures for so many photos at once, with their smaller levels.
    private static VulkanRenderer CreateRendererForPhotos(int count)
        => new(GpuTarget.Device, MinCapacity, MinAtlasCapacity, maxImageBytes: count * ImageLevels.GetBytes(s_photoSize, ImageLevels.GetCount(s_photoSize, isShared: false), isFloat: false)) { HasExactPipelines = true };

    private static Bitmap[] CreatePhotos(int count)
        => [.. Enumerable.Range(1, count).Select(i => Bitmap.Create(s_photoSize, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, i, static (pixels, i) => pixels.Fill((byte)(i * 20))))];

    // Below each other, each 40 pixels after the one before, at 0.15 of their size.
    private static void DrawPhotos(PictureRecorder recorder, Bitmap[] photos, int top)
    {
        recorder.Clear();
        recorder.FillRect(new(0, 0, Width, Height), Colors.White);
        for (var i = 0; i < photos.Length; i++)
        {
            recorder.DrawImage(photos[i], RectF64.FromSize(20, 10 + i * 40 - top, 60, 30));
        }
    }

    private static Picture CreateHugePicture(int ellipses, int paths)
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < ellipses; i++)
        {
            recorder.FillEllipse(new RectF64(i % Width, i / Width % Height, i % Width + 3, i / Width % Height + 3), i % 2 == 0 ? Colors.Teal : Colors.Red);
        }
        for (var i = 0; i < paths; i++)
        {
            recorder.Fill(s_paths[i % s_paths.Length], Colors.Teal, Matrix3x2F64.CreateScale(0.5 + i * 0.0002)); // Each has its own tiles
        }
        return recorder.Finish();
    }

    // Keeps all threads of the thread pool busy until it is disposed: the pool starts others too slowly to get through all of these.
    internal sealed class BusyThreadPool : IDisposable
    {
        private readonly ManualResetEvent _isFree = new(false);

        public BusyThreadPool()
        {
            for (var i = 0; i < 200; i++)
            {
                ThreadPool.UnsafeQueueUserWorkItem(static isFree => isFree.WaitOne(), _isFree, preferLocal: false);
            }
        }

        public void Dispose() => _isFree.Set();
    }

    // Shapes that come back in other frames, at other places, and some with a scale of their own.
    private static Picture CreatePicture(RandomNumbers random, int frame, bool isAllNew = false)
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < 8; i++)
        {
            var path = s_paths[(int)random.Next(0, s_paths.Length)];
            var matrix = Matrix3x2F64.CreateScale(isAllNew ? 0.5 + frame * 0.001 : i % 4 == 0 ? 0.5 + frame * 0.02 : 0.5)
                         * Matrix3x2F64.CreateTranslation(Math.Floor(random.Next(-20, Width)) + (i % 2) * 0.25, Math.Floor(random.Next(-20, Height)));
            var color = Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), i % 3 == 0 ? 1 : 0.5f);
            using var clip = i is 2 or 6 ? recorder.Clip(s_paths[random.NextInt(s_paths.Length)], matrix) : default;
            if (i == 7)
            {
                var glyph = (uint)random.NextInt(s_paths.Length);
                recorder.DrawGlyphs(new(s_font, 1000, [glyph, glyph], [new(0, 100), new(isAllNew ? 10.5 : 10, 100)]), color, matrix);

                // Small ones, which are images in the atlas.
                var glyphs = Enumerable.Range(0, 20).Select(_ => (uint)random.NextInt(s_paths.Length)).ToArray();
                recorder.DrawGlyphs(new(s_font, 110, glyphs, [.. glyphs.Select((_, j) => new PointF64(j * 10.3, 60))]), color, matrix);
            }
            else if (i % 3 == 1)
            {
                recorder.Stroke(path, new Stroke(3) { Dashes = i == 4 ? [10, 5] : [] }, color, matrix);
            }
            else if (i == 5)
            {
                recorder.StrokeRect(new(10, 10, 80, 60), new Stroke(3) { Dashes = [10, 5] }, color, matrix);
            }
            else
            {
                recorder.Fill(path, color, matrix);
            }
        }

        // Layers in each other, whose sizes change with the frame.
        using (recorder.Clip(new RectF64(random.Next(-20, 60), 10, 70 + frame % 50, 100)))
        using (recorder.Layer(0.5f))
        {
            AddTwo();
            using var layer = recorder.Layer(new LayerOptions { Opacity = 0.5f, BlendMode = frame % 2 == 0 ? BlendMode.SourceOver : BlendMode.Darken });
            AddTwo();
        }
        return recorder.Finish();

        void AddTwo()
        {
            for (var i = 0; i < 2; i++)
            {
                recorder.Fill(s_paths[random.NextInt(s_paths.Length)], i == 0 ? Colors.Orange : Colors.Purple, Matrix3x2F64.CreateScale(isAllNew ? 0.5 + frame * 0.001 : 0.5));
            }
        }
    }

    private static Vector4[] DrawAlone(GpuTarget target, Picture picture)
    {
        using var rented = RendererPool.Rent(out var renderer);
        return target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default));
    }

    // The coverage of tiles is the same when they come back. It has 8 bits, and what lies in the middle between two steps can go to either side.
    private static void CheckSame(Vector4[] expected, Vector4[] actual, string message)
    {
        var differenceCount = 0;
        for (var i = 0; i < expected.Length; i++)
        {
            var difference = Vector4.Abs(expected[i] - actual[i]);
            var error = Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W));
            Assert.IsLessThanOrEqualTo(1.5 / 255, error, $"{message}, pixel {i % Width}, {i / Width}: {actual[i]} instead of {expected[i]}");
            differenceCount += error > 1e-5 ? 1 : 0;
        }
        Assert.IsLessThanOrEqualTo(expected.Length / 1000, differenceCount, message);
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
