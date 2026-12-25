using System.Runtime.InteropServices;
using SkiaSharp;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Skia on Vulkan, in the native libraries of SkiaSharp for Windows and Linux. It has the device and the queue of our renderer, so both have the
/// same driver. Only one thread draws, so nobody else uses the queue meanwhile.
/// </summary>
internal sealed unsafe class SkiaVulkan(GraphicsDevice device) : SkiaGpu
{
    // Of the 55 numbers in VkPhysicalDeviceFeatures, Skia reads these.
    private const int FeatureCount = 55;
    private const int DualSourceBlend = 7;
    private const int MultiDrawIndirect = 9;
    private const int DrawIndirectFirstInstance = 10;

    private readonly VulkanDeviceInfo _info = device.VulkanInfo;
    private GRVkBackendContext? _ganesh;

    public override GpuClock Clock { get; } = new VulkanGpuClock(device, GpuLoad.Layers);

    public override GRContext? CreateGanesh()
    {
        var features = stackalloc uint[FeatureCount];
        new Span<uint>(features, FeatureCount).Clear();
        features[DualSourceBlend] = Has(GraphicsFeatures.DualSourceBlend);
        features[MultiDrawIndirect] = Has(GraphicsFeatures.MultiDrawIndirect);
        features[DrawIndirectFirstInstance] = Has(GraphicsFeatures.DrawIndirectFirstInstance);
        _ganesh = new GRVkBackendContext
        {
            VkInstance = _info.Instance,
            VkPhysicalDevice = _info.PhysicalDevice,
            VkDevice = _info.Device,
            VkQueue = _info.GraphicsQueue,
            GraphicsQueueIndex = _info.MainQueueFamilyIndex,
            MaxAPIVersion = _info.ApiVersion,
            GetProcedureAddress = GetProcedureAddress,
            Extensions = GRVkExtensions.Create(GetProcedureAddress, _info.Instance, _info.PhysicalDevice, [.. device.Adapter.Manager.EnabledInstanceExtensions], [.. device.EnabledExtensions]),
            VkPhysicalDeviceFeatures = (nint)features,
        };
        return GRContext.CreateVulkan(_ganesh);

        uint Has(GraphicsFeatures feature) => (device.Features & feature) != 0 ? 1u : 0;
    }

    // SkiaSharp cannot tell Graphite the extensions and features of the device. Graphite then uses none of them.
    public override SKGraphiteContext? CreateGraphite(SKGraphiteContextOptions options)
    {
        using var context = new SKGraphiteVkBackendContext
        {
            VkInstance = _info.Instance,
            VkPhysicalDevice = _info.PhysicalDevice,
            VkDevice = _info.Device,
            VkQueue = _info.GraphicsQueue,
            GraphicsQueueIndex = _info.MainQueueFamilyIndex,
            MaxApiVersion = _info.ApiVersion,
            GetProcedureAddress = GetProcedureAddress,
        };
        return SKGraphiteContext.CreateVulkan(context, options);
    }

    public override void Dispose()
    {
        _ganesh?.Extensions.Dispose();
        _ganesh?.Dispose();
        Clock.Dispose();
    }

    private nint GetProcedureAddress(string name, nint instance, nint device)
    {
        var text = Marshal.StringToCoTaskMemUTF8(name);
        try
        {
            return device != 0
                ? ((delegate* unmanaged<nint, nint, nint>)_info.GetDeviceProcAddr)(device, text)
                : ((delegate* unmanaged<nint, nint, nint>)_info.GetInstanceProcAddr)(instance, text);
        }
        finally
        {
            Marshal.FreeCoTaskMem(text);
        }
    }
}
