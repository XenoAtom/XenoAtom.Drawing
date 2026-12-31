using System.Reflection;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests;

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>Tests that <see cref="GpuRenderer.Trim"/> frees memory, and changes no pixel.</summary>
[TestClass]
[TestCategory("Part4")]
internal sealed class TrimTests
{
    private const int Width = 200;
    private const int Height = 150;

    [TestMethod]
    [DataRow(0, PixelFormat.B8_G8_R8_A8_UNorm_SRgb)]
    [DataRow(1, PixelFormat.B8_G8_R8_A8_UNorm_SRgb)]
    [DataRow(2, PixelFormat.B8_G8_R8_A8_UNorm)]
    [DataRow(3, PixelFormat.B8_G8_R8_A8_UNorm)]
    public void TheNextFrame_HasTheSamePixels(int seed, PixelFormat format)
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true, format);
        using var renderer = new GpuRenderer(GpuTarget.Device) { HasExactPipelines = true };
        using var rented = RendererPool.Rent(out var other);
        var scene = new RandomScene(seed, new(Width, Height), 20, RandomSceneParts.All);
        var recorder = new PictureRecorder();
        var options = RedrawRenderingTests.GetOptions(seed);
        for (var frame = 0; frame < 10; frame++)
        {
            recorder.Clear();
            scene.Record(recorder);
            other.ForgetTiles();
            var expected = target.Draw<uint>(commands => other.Render(commands, target.Framebuffer, recorder, options));
            for (var i = 0; i < 3; i++)
            {
                target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
            }

            renderer.Trim();
            var areaOptions = options with { Area = new Rect32(20, 30, 120, 100) };
            CollectionAssert.AreEqual(expected, target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options)), $"Frame {frame}");
            renderer.Trim();
            CollectionAssert.AreEqual(expected, target.DrawOver<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, areaOptions)), $"Area of frame {frame}");
            scene.Change();
        }
    }

    [TestMethod]
    [DataRow(0, PixelFormat.B8_G8_R8_A8_UNorm_SRgb)]
    [DataRow(3, PixelFormat.B8_G8_R8_A8_UNorm)]
    public void ARentedRenderer_IsLikeANewOne(int seed, PixelFormat format)
    {
        // The other tests rely on it: whatever was drawn with a renderer of the pool, and with which settings, it does the same work as a new one. No other test has
        // this capacity. So the renderer does not have so many pipelines that the pool lets go of it.
        const int minAtlasCapacity = 2 * AtlasStore.DefaultMinCapacity;
        using var target = new GpuTarget(Width, Height, hasDepth: true, format);
        var recorder = new PictureRecorder();
        GpuRenderer used;
        using (RendererPool.Rent(out used, minAtlasCapacity: minAtlasCapacity))
        {
            (used.MinAreaPixels, used.MinCommonPixels, used.WaitsForAreas, used.MinContent, used.HasSecondColor) = (1, 1, true, 1, false);
            (used.Layers.MaxPagesPerLevel, used.Layers.MaxInterrupts) = (1, 2);
            var textures = 0;
            used.ImageStore.TextureCreated = _ => textures++;
            DrawFrames(seed + 1, 40, 5, _ => Draw(used));
            Assert.AreNotEqual(0, textures);
            used.ImageStore.TextureCreated = static _ => Assert.Fail("A setting of the test before.");
        }

        using var rented = RendererPool.Rent(out var renderer, minAtlasCapacity: minAtlasCapacity);
        Assert.AreSame(used, renderer);
        using var other = new GpuRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, minAtlasCapacity) { HasExactPipelines = true };
        DrawFrames(seed, 20, 5, frame =>
        {
            CollectionAssert.AreEqual(Draw(other), Draw(renderer), $"Frame {frame}");
            Assert.AreEqual(GetNumbers(other), GetNumbers(renderer), $"Frame {frame}");
        });

        void DrawFrames(int sceneSeed, int count, int frames, Action<int> draw)
        {
            var scene = new RandomScene(sceneSeed, new(Width, Height), count, RandomSceneParts.All);
            for (var frame = 0; frame < frames; frame++)
            {
                recorder.Clear();
                scene.Record(recorder);
                draw(frame);
                draw(frame); // The second time, the tiles come from the atlas
                scene.Change();
            }
        }

        uint[] Draw(GpuRenderer renderer) => target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, RedrawRenderingTests.GetOptions(seed)));

        // All settings and counters, also those that come later. Only the number of the frame goes on.
        static string GetNumbers(GpuRenderer renderer) => string.Join(", ",
            from item in new object[] { renderer, renderer.Layers }
            from property in item.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            where property.PropertyType == typeof(int) || property.PropertyType == typeof(long) || property.PropertyType == typeof(bool)
            where property.Name != nameof(GpuRenderer.FrameNumber)
            select $"{property.Name} {property.GetValue(item)}");
    }

    [TestMethod]
    public void RecordingsBefore_KeepWhatTheyNeed()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true, PixelFormat.B8_G8_R8_A8_UNorm);
        using var renderer = new GpuRenderer(GpuTarget.Device);
        using var other = new GpuRenderer(GpuTarget.Device);
        var scene = new RandomScene(4, new(Width, Height), 20, RandomSceneParts.All);
        var recorder = new PictureRecorder();
        var options = RedrawRenderingTests.GetOptions(4);
        var recordings = new List<(CommandBuffer Commands, uint[] Pixels)>();
        for (var frame = 0; frame < 8; frame++)
        {
            recorder.Clear();
            scene.Record(recorder);
            var pixels = target.Draw<uint>(commands => other.Render(commands, target.Framebuffer, recorder, options));
            other.ForgetTiles(); // Each frame is like the first one of a new renderer
            var commands = GpuTarget.Device.CreateCommandBuffer();
            target.Record(commands, commands => renderer.Render(commands, target.Framebuffer, recorder, options));
            recordings.Add((commands, pixels));
            if (frame % 2 == 0)
            {
                // The GPU still draws it
                using var drawn = GpuTarget.Device.CreateCommandBuffer();
                target.Record(drawn, commands => renderer.Render(commands, target.Framebuffer, recorder, options));
                GpuTarget.Device.Submit(drawn);
            }
            renderer.Trim();
            scene.Change();
        }

        recordings.Reverse();
        foreach (var (commands, pixels) in recordings)
        {
            CollectionAssert.AreEqual(pixels, target.Submit<uint>(commands));
            commands.Dispose();
        }
    }

    [TestMethod]
    public void OnlyTheSmallestBuffers_AreLeft()
    {
        // This format needs another target of the same size, with 12 bytes for a pixel.
        using var target = new GpuTarget(1000, 800, hasDepth: true, PixelFormat.B8_G8_R8_A8_UNorm);
        var picture = CreateLargePicture();
        long trimmed;
        using (var renderer = new GpuRenderer(GpuTarget.Device))
        {
            Draw();
            renderer.Trim();
            var heap = GC.GetTotalMemory(forceFullCollection: true);
            Draw();
            Draw();
            var (used, usedHeap) = (GetGpuMemory(), GC.GetTotalMemory(forceFullCollection: true));
            renderer.Trim();
            trimmed = GetGpuMemory();
            var trimmedHeap = GC.GetTotalMemory(forceFullCollection: true);
            Assert.IsGreaterThan(5L << 20, used - trimmed); // The image alone has so much
            Assert.IsGreaterThan(5L << 20, usedHeap - trimmedHeap);
            Assert.IsLessThan(heap + (1 << 16), trimmedHeap);

            void Draw()
            {
                target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, picture, default));
                target.Commands.Reset(); // It would keep what the picture needs
            }
        }
        Assert.IsLessThan(4L << 20, trimmed - GetGpuMemory());

        static long GetGpuMemory()
        {
            GpuTarget.Device.WaitForIdle();
            return (long)GpuTarget.Device.GetMemoryStatistics().UsedBytes;
        }
    }

    private static Picture CreateLargePicture()
    {
        var recorder = new PictureRecorder();
        recorder.DrawImage(TestImages.CreateSmooth(new Random(1), new(1000, 1000), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), new RectF64(0, 0, Width, Height));
        recorder.DrawImage(new PictureImage(CreateEllipse(), new(0, 0, 10, 10), new(1000, 1000)), new RectF64(0, 0, Width, Height));
        for (var i = 0; i < 100_000; i++)
        {
            recorder.FillEllipse(RectF64.FromSize(i % Width, i / Width % Height, 3, 3), i % 2 == 0 ? Colors.Teal : Colors.Red);
        }
        for (var i = 0; i < 3; i++)
        {
            using var layer = recorder.Layer(new LayerOptions { Blur = 3 + i * 5, Opacity = 0.5f });
            recorder.FillRect(new(10, 10, Width, Height), Colors.Gold);
        }
        return recorder.Finish();

        static Picture CreateEllipse()
        {
            var recorder = new PictureRecorder();
            recorder.FillEllipse(new(0, 0, 10, 10), Colors.Teal);
            return recorder.Finish();
        }
    }
}
