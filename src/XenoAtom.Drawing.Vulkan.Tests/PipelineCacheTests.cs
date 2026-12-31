using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests that a device can get the pipelines of an earlier run, and that a damaged file with them does no harm.</summary>
[TestClass]
[TestCategory("Part5")]
public sealed class PipelineCacheTests
{
    private const int Width = 96;
    private const int Height = 64;

    [TestMethod]
    public void AnyCache_GivesTheSamePixels()
    {
        var picture = CreatePicture();
        var (expected, cache) = Draw([]);
        var random = new Random(1);
        var changed = cache.ToArray();
        for (var i = 0; i < 1000; i++)
        {
            changed[random.Next(changed.Length)] ^= (byte)(1 << random.Next(8));
        }
        var anotherDriver = cache.ToArray();
        anotherDriver.AsSpan(16, 16).Clear();

        CollectionAssert.AreEqual(expected, Draw(cache).Pixels, "The data of an earlier run");
        CollectionAssert.AreEqual(expected, Draw(changed).Pixels, "1,000 wrong bits");
        CollectionAssert.AreEqual(expected, Draw(cache[..(cache.Length / 2)]).Pixels, "Half of the data");
        CollectionAssert.AreEqual(expected, Draw(anotherDriver).Pixels, "Another driver");
        GpuDevice.CheckMessages();

        (byte[] Pixels, byte[] Cache) Draw(byte[] data)
        {
            using var device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions { PipelineCacheData = data });
            byte[] pixels;
            using (var renderer = new VulkanRenderer(device))
            {
                pixels = renderer.RenderToBitmap(picture, new(Width, Height), new RenderOptions { Background = Colors.White }).Pixels.ToArray();
            }
            return (pixels, device.GetPipelineCacheData());
        }
    }

    // It needs the pipelines for shapes, gradients and images.
    private static Picture CreatePicture()
    {
        var recorder = new PictureRecorder();
        recorder.FillRoundedRect(new RoundedRectF64(new(8, 8, 60, 50), 10), new LinearGradient(new(8, 8), new(60, 50), Colors.Teal, Colors.Gold));
        recorder.DrawImage(TestImages.CreateSmooth(new Random(1), new(20, 20), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), new RectF64(64, 20, 90, 46));
        recorder.StrokeLine(new(10, 60), new(90, 5), new Stroke(3), Colors.Red);
        return recorder.Finish();
    }
}
