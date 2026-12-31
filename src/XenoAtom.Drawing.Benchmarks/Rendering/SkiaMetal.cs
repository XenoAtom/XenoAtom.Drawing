using System.Runtime.Versioning;
using SkiaSharp;
using static Pomme.Metal;
using static Pomme.ObjCRuntime;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Skia on Metal, which is the only way in which SkiaSharp uses the GPU of a Mac.</summary>
[SupportedOSPlatform("macos26.0")]
internal sealed class SkiaMetal : SkiaGpu
{
    private readonly MTLDeviceProtocol _device = MTLCreateSystemDefaultDevice();
    private readonly MTLCommandQueueProtocol _queue;

    public SkiaMetal(GraphicsDevice device)
    {
        _queue = _device.NewCommandQueue();
        Clock = new MetalGpuClock(_queue, new GpuLoad(device, GpuLoad.Layers));
    }

    public override GpuClock Clock { get; }

    public override GRContext? CreateGanesh() => GRContext.CreateMetal(new GRMtlBackendContext { DeviceHandle = _device.Handle, QueueHandle = _queue.Handle });

    public override SKGraphiteContext? CreateGraphite(SKGraphiteContextOptions options)
        => SKGraphiteContext.CreateMetal(new SKGraphiteMtlBackendContext { MtlDevice = _device.Handle, MtlQueue = _queue.Handle }, options);

    public override void Dispose()
    {
        Clock.Dispose();
        objc_release(new(_queue.Handle));
        objc_release(new(_device.Handle));
    }
}
