using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests that <see cref="VulkanRenderer.Trim"/> frees memory, and changes no pixel.</summary>
[TestClass]
public sealed class TrimTests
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
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        using var other = new VulkanRenderer(GpuTarget.Device);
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
    public void RecordingsBefore_KeepWhatTheyNeed()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true, PixelFormat.B8_G8_R8_A8_UNorm);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var scene = new RandomScene(4, new(Width, Height), 20, RandomSceneParts.All);
        var recorder = new PictureRecorder();
        var options = RedrawRenderingTests.GetOptions(4);
        var recordings = new List<(CommandBuffer Commands, uint[] Pixels)>();
        for (var frame = 0; frame < 8; frame++)
        {
            recorder.Clear();
            scene.Record(recorder);
            var commands = GpuTarget.Device.CreateCommandBuffer();
            target.Record(commands, commands => renderer.Render(commands, target.Framebuffer, recorder, options));
            recordings.Add((commands, target.Submit<uint>(commands)));
            if (frame % 2 == 0)
            {
                GpuTarget.Device.Submit(commands); // The GPU still draws it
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
        using var target = new GpuTarget(Width, Height, hasDepth: true, PixelFormat.B8_G8_R8_A8_UNorm);
        var picture = CreateLargePicture();
        long trimmed;
        using (var renderer = new VulkanRenderer(GpuTarget.Device))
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
    }
}
