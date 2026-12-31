namespace XenoAtom.Drawing.Gpu.Tests;

internal sealed partial class GpuTarget
{
    /// <summary>Gets how often a test submits the same recording. Metal takes one only once, and Vulkan as often as wanted.</summary>
    public static int SubmitCount => 2;

    /// <summary>Submits a recording with textures or semaphores from elsewhere, waits for the GPU, and returns the pixels.</summary>
    public T[] Submit<T>(in SubmitDescription description) where T : unmanaged => Read<T>(_device.Submit(description));
}
