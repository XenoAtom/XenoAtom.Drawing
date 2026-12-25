using System.Runtime.InteropServices;
using SkiaSharp;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Skia on Metal, which is the only way in which SkiaSharp uses the GPU of a Mac.</summary>
internal sealed partial class SkiaMetal : SkiaGpu
{
    private readonly nint _device = MTLCreateSystemDefaultDevice();
    private readonly nint _queue;

    public SkiaMetal(GraphicsDevice device)
    {
        _queue = SendMessage(_device, RegisterName("newCommandQueue"));
        Clock = new MetalClock(_device, _queue, new GpuLoad(device, GpuLoad.Layers));
    }

    public override GpuClock Clock { get; }

    public override GRContext? CreateGanesh() => GRContext.CreateMetal(new GRMtlBackendContext { DeviceHandle = _device, QueueHandle = _queue });

    public override SKGraphiteContext? CreateGraphite(SKGraphiteContextOptions options)
        => SKGraphiteContext.CreateMetal(new SKGraphiteMtlBackendContext { MtlDevice = _device, MtlQueue = _queue }, options);

    public override void Dispose()
    {
        Clock.Dispose();
        SendMessage(_queue, RegisterName("release"));
        SendMessage(_device, RegisterName("release"));
    }

    /// <summary>The time between two empty command buffers around the work of Skia. The first one waits for an event of the processor.</summary>
    private sealed class MetalClock(nint device, nint queue, GpuLoad load) : GpuClock
    {
        private readonly nint _event = SendMessage(device, RegisterName("newSharedEvent"));
        private ulong _frame;
        private nint _before;

        protected override void Begin()
        {
            _before = CreateCommands();
            EncodeWait(_before, RegisterName("encodeWaitForEvent:value:"), _event, ++_frame);
            SendMessage(_before, RegisterName("commit"));
        }

        protected override double End()
        {
            var after = CreateCommands();
            SendMessage(after, RegisterName("commit"));
            load.Submit().Wait(); // Through Vulkan, but it is the same GPU
            SetNumber(_event, RegisterName("setSignaledValue:"), _frame);
            SendMessage(after, RegisterName("waitUntilCompleted"));
            var time = GetNumber(after, RegisterName("GPUStartTime")) - GetNumber(_before, RegisterName("GPUEndTime"));
            SendMessage(_before, RegisterName("release"));
            SendMessage(after, RegisterName("release"));
            return time * 1000;
        }

        public override void Dispose()
        {
            load.Dispose();
            SendMessage(_event, RegisterName("release"));
        }

        private nint CreateCommands() => SendMessage(SendMessage(queue, RegisterName("commandBuffer")), RegisterName("retain"));
    }

    [LibraryImport("/System/Library/Frameworks/Metal.framework/Metal")]
    private static partial nint MTLCreateSystemDefaultDevice();

    [LibraryImport("/usr/lib/libobjc.dylib", EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint RegisterName(string name);

    [LibraryImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static partial nint SendMessage(nint receiver, nint selector);

    [LibraryImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static partial double GetNumber(nint receiver, nint selector);

    [LibraryImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static partial void SetNumber(nint receiver, nint selector, ulong value);

    [LibraryImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static partial void EncodeWait(nint receiver, nint selector, nint sharedEvent, ulong value);
}
