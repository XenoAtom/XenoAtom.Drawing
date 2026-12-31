using Pomme;
using static Pomme.Metal;
using static Pomme.ObjCRuntime;

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>What an application has: a queue.</summary>
internal sealed class TestApplication : IDisposable
{
    public MTLCommandQueueProtocol Queue { get; } = GpuDevice.Instance.Native.NewCommandQueue();

    /// <param name="record">Records the commands.</param>
    /// <param name="isCommitted">Whether this also commits them.</param>
    public void Submit(Action<MTLCommandBufferProtocol> record, bool isCommitted = false)
    {
        using var pool = new AutoreleasePool();
        var commands = Queue.CommandBuffer();
        record(commands);
        if (!isCommitted)
        {
            commands.Commit();
        }
        commands.WaitUntilCompleted();
        Assert.AreEqual(MTLCommandBufferStatus.MTLCommandBufferStatusCompleted, commands.Status());
    }

    public void Dispose() => objc_release(new(Queue.Handle));
}

/// <summary>A texture whose pixels the CPU can read.</summary>
internal sealed unsafe class TestTarget : IDisposable
{
    private readonly int _width;
    private readonly int _height;

    public TestTarget(MTLPixelFormat format, int width, int height, MTLTextureUsage usage = MTLTextureUsage.MTLTextureUsageRenderTarget | MTLTextureUsage.MTLTextureUsageShaderRead)
    {
        (_width, _height) = (width, height);
        using var pool = new AutoreleasePool();
        var descriptor = MTLTextureDescriptor.Texture2DDescriptorWithPixelFormatWidthHeightMipmapped(format, (nuint)width, (nuint)height, false);
        descriptor.SetUsage(usage);
        descriptor.SetStorageMode(MTLStorageMode.MTLStorageModeShared);
        Texture = GpuDevice.Instance.Native.NewTextureWithDescriptor(descriptor);
    }

    public MTLTextureProtocol Texture { get; }

    public byte[] GetPixels()
    {
        var pixels = new byte[_width * _height * 4];
        fixed (byte* first = pixels)
        {
            Texture.GetBytesBytesPerRowFromRegionMipmapLevel(first, (nuint)_width * 4, MTLRegionMake2D(0, 0, (nuint)_width, (nuint)_height), 0);
        }
        return pixels;
    }

    public void Dispose() => objc_release(new(Texture.Handle));
}
