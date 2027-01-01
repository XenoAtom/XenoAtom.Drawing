using Pomme;
using static Pomme.Metal;

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>Tests that a depth has no memory, except when a pass has more shapes than the GPU can collect.</summary>
[TestClass]
[TestCategory("Part2")]
internal sealed class DepthMemoryTests
{
    private const int Width = 320;
    private const int Height = 240;

    private static readonly RenderOptions s_options = new() { Background = Colors.White };

    [TestMethod]
    public void ADepth_HasMemoryOnlyForVeryManyShapes()
    {
        using var device = CreateDevice();
        var before = device.GetMemoryStatistics();
        using (var depth = device.CreateTexture(TextureDescription.Texture2D(Width, Height, 1, 1, PixelFormat.D32_Float_S8_UInt, TextureUsage.DepthStencil)))
        {
            Check(Texture.MaxShapesWithoutDepthMemory, hasMemory: false);
            Check(Texture.MaxShapesWithoutDepthMemory + 1, hasMemory: true);
            var native = depth.Native.Handle;
            Check(1, hasMemory: false, isKept: true);
            Check(int.MaxValue, hasMemory: true);
            Assert.AreEqual(native, depth.Native.Handle);

            // One large frame does not keep the memory for ever
            for (var i = 0; i < 100; i++)
            {
                depth.PrepareDepth(1);
            }
            Check(1, hasMemory: false);
            Check(int.MaxValue, hasMemory: true);

            void Check(int shapeCount, bool hasMemory, bool isKept = false)
            {
                depth.PrepareDepth(shapeCount);
                Assert.AreEqual(hasMemory ? MTLStorageMode.MTLStorageModePrivate : MTLStorageMode.MTLStorageModeMemoryless, depth.Native.AsMTLResourceProtocol.StorageMode());
                var bytes = device.GetMemoryStatistics().UsedBytes - before.UsedBytes;
                if (hasMemory || isKept)
                {
                    Assert.IsGreaterThanOrEqualTo((ulong)Width * Height * 5, bytes);
                }
                else
                {
                    Assert.AreEqual(0ul, bytes);
                }
            }
        }
        Assert.AreEqual((before.AllocationCount, before.UsedBytes), (device.GetMemoryStatistics().AllocationCount, device.GetMemoryStatistics().UsedBytes));
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(1, 0)]
    [DataRow(1, 100)]
    public void ADisposedDepth_IsNotCounted(int largeFrames, int smallFrames)
    {
        using var device = CreateDevice();
        var before = device.GetMemoryStatistics();
        var depth = device.CreateTexture(TextureDescription.Texture2D(Width, Height, 1, 1, PixelFormat.R32_Float, TextureUsage.DepthStencil));
        Assert.AreEqual(before.AllocationCount + 1, device.GetMemoryStatistics().AllocationCount);
        for (var i = 0; i < largeFrames + smallFrames; i++)
        {
            depth.PrepareDepth(i < largeFrames ? int.MaxValue : 1);
        }
        Assert.AreEqual(before.AllocationCount + 1, device.GetMemoryStatistics().AllocationCount);
        depth.Dispose();
        Assert.AreEqual((before.AllocationCount, before.UsedBytes), (device.GetMemoryStatistics().AllocationCount, device.GetMemoryStatistics().UsedBytes));
    }

    [TestMethod]
    [DataRow(MTLCommandBufferError.MTLCommandBufferErrorMemoryless)]
    [DataRow(MTLCommandBufferError.MTLCommandBufferErrorTimeout)] // What the GPU of a virtual Mac reports
    public void AfterAPassWithTooManyShapes_EachDepthHasMemory_AndThePixelsAreTheSame(MTLCommandBufferError error)
    {
        using var device = CreateDevice();
        using var target = new GpuTarget(Width, Height, hasDepth: true, device: device);
        using var renderer = new GpuRenderer(device);
        var picture = CreatePicture(400);
        var expected = Draw();
        Assert.AreEqual(MTLStorageMode.MTLStorageModeMemoryless, GetStorage(target));

        device.Failures.Add(MTLCommandBufferError.MTLCommandBufferErrorInternal);
        Draw();
        Assert.AreEqual(MTLStorageMode.MTLStorageModeMemoryless, GetStorage(target));

        device.Failures.Add(error);
        CollectionAssert.AreEqual(expected, Draw());
        Assert.AreEqual(MTLStorageMode.MTLStorageModePrivate, GetStorage(target));

        System.Numerics.Vector4[] Draw() => target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, s_options));
    }

    [TestMethod]
    public void AFrameWithVeryManyShapes_HasDepthMemory()
    {
        using var device = CreateDevice();
        using var target = new GpuTarget(Width, Height, hasDepth: true, device: device);
        using var renderer = new GpuRenderer(device);
        var picture = CreatePicture(Texture.MaxShapesWithoutDepthMemory + 1);
        target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, s_options));
        Assert.AreEqual(MTLStorageMode.MTLStorageModePrivate, GetStorage(target));
        Assert.AreEqual(0, device.Failures.Count);
    }

    [TestMethod]
    public void EachRectangleOfAnArea_CountsAllShapes()
    {
        const int width = 1000, height = 30;
        using var device = CreateDevice();
        using var target = new GpuTarget(width, height, hasDepth: true, device: device);
        using var renderer = new GpuRenderer(device);
        var recorder = new PictureRecorder();
        for (var i = 0; i < Texture.MaxShapesWithoutDepthMemory * 2 / 3; i++)
        {
            recorder.FillRect(new RectF64(i % 3, i % 5, width, height), Color.FromSrgb(0, 0, 255, 1)); // In both rectangles
        }
        PixelArea left = new Rect32(0, 0, 50, height);
        Draw(left);
        Assert.AreEqual(MTLStorageMode.MTLStorageModeMemoryless, GetStorage(target));
        var both = left.Union(new Rect32(width - 50, 0, width, height));
        Assert.AreEqual(2, both.Count);
        Draw(both);
        Assert.AreEqual(MTLStorageMode.MTLStorageModePrivate, GetStorage(target));

        void Draw(PixelArea area)
            => target.DrawOver<System.Numerics.Vector4>(commands => renderer.Render(commands, target.Framebuffer, recorder, s_options with { Area = area }));
    }

    private static GraphicsDevice CreateDevice() => GpuDevice.Instance.Adapter.CreateDevice();

    private static MTLStorageMode GetStorage(GpuTarget target) => target.Framebuffer.DepthTarget!.Value.Target.Native.AsMTLResourceProtocol.StorageMode();

    // Opaque shapes that hide each other, some with soft edges and some with a clear color.
    private static Picture CreatePicture(int count)
    {
        var random = new Random(1);
        var recorder = new PictureRecorder();
        for (var i = 0; i < count; i++)
        {
            var color = Color.FromSrgb((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), (byte)(i % 3 == 0 ? 128 : 255));
            var place = RectF64.FromSize(random.Next(Width), random.Next(Height), 10 + random.Next(60), 10 + random.Next(50));
            if (i % 2 == 0)
            {
                recorder.FillRect(place, color);
            }
            else
            {
                recorder.FillEllipse(place, color);
            }
        }
        return recorder.Finish();
    }
}
