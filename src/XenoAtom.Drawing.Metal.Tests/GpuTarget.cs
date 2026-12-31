namespace XenoAtom.Drawing.Gpu.Tests;

internal sealed partial class GpuTarget
{
    /// <summary>Gets how often a test submits the same recording. Metal takes one only once, and Vulkan as often as wanted.</summary>
    public static int SubmitCount => 1;
}
