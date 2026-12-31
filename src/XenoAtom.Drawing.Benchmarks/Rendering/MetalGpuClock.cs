using System.Runtime.Versioning;
using Pomme;
using static Pomme.Metal;
using static Pomme.ObjCRuntime;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>The time between two empty command buffers around the frame, in the same queue. The first one waits for an event of the processor.</summary>
/// <param name="queue">The queue to which the renderer submits.</param>
/// <param name="load">Draws before the frame, through Vulkan, but it is the same GPU. It belongs to this object.</param>
[SupportedOSPlatform("macos26.0")]
internal sealed class MetalGpuClock(MTLCommandQueueProtocol queue, GpuLoad load) : GpuClock
{
    private readonly MTLSharedEventProtocol _event = queue.Device().NewSharedEvent();
    private ulong _frame;
    private MTLCommandBufferProtocol _before;

    protected override void Begin()
    {
        using var pool = new AutoreleasePool();
        _before = queue.CommandBuffer();
        objc_retain(new(_before.Handle));
        _before.EncodeWaitForEventValue(_event.AsMTLEventProtocol, ++_frame);
        _before.Commit();
    }

    protected override double End()
    {
        using var pool = new AutoreleasePool();
        var after = queue.CommandBuffer();
        after.Commit();
        load.Submit().Wait();
        _event.SetSignaledValue(_frame);
        after.WaitUntilCompleted();
        var time = after.GPUStartTime() - _before.GPUEndTime();
        objc_release(new(_before.Handle));
        return time * 1000;
    }

    public override void Dispose()
    {
        load.Dispose();
        objc_release(new(_event.Handle));
    }
}
