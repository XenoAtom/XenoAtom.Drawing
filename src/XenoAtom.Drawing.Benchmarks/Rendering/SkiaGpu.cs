using SkiaSharp;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>What Skia needs of an interface to the GPU: its two contexts, and the time of the GPU.</summary>
internal abstract class SkiaGpu : IDisposable
{
    public abstract GpuClock Clock { get; }

    /// <summary>Creates the older renderer of Skia, or gets null if it cannot run.</summary>
    public abstract GRContext? CreateGanesh();

    /// <summary>Creates the newer renderer of Skia, or gets null if it cannot run.</summary>
    public abstract SKGraphiteContext? CreateGraphite(SKGraphiteContextOptions options);

    public abstract void Dispose();

    /// <summary>Gets the only one that SkiaSharp has on a system: Metal on a Mac, and otherwise Vulkan with the device of our renderer.</summary>
    public static SkiaGpu Create(GraphicsDevice device) => OperatingSystem.IsMacOS() ? new SkiaMetal(device) : new SkiaVulkan(device);
}
