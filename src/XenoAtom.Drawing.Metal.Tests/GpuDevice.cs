using System.Runtime.InteropServices;
using Pomme;
using static Pomme.Metal;

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>
/// The device of all tests, with the validation of Metal, which ends the process with a message at the first wrong call. The variable MTL_DEBUG_LAYER=0 switches it
/// off. Without a GPU of Apple, the tests are skipped. Where XENOATOM_DRAWING_REQUIRE_GPU is set, as in the CI, they fail.
/// </summary>
[TestClass]
internal static partial class GpuDevice
{
    private static GraphicsDevice? s_device;
    private static string? s_failure;

    /// <summary>Gets the device, or ends the test.</summary>
    public static GraphicsDevice Instance
    {
        get
        {
            if (s_device is null && s_failure is null)
            {
                try
                {
                    // Metal reads it when it is loaded, from the variables of the process, which are not those of .NET.
                    _ = setenv("MTL_DEBUG_LAYER", "1", 0);
                    using var pool = new AutoreleasePool();
                    _ = CoreGraphics.CGMainDisplayID();
                    var device = MTLCreateSystemDefaultDevice();
                    if (device.Handle == 0 || !GraphicsAdapter.IsSupported(device))
                    {
                        throw new PlatformNotSupportedException("The computer has no GPU of Apple silicon.");
                    }
                    var adapter = GraphicsAdapter.Get(device);
                    Console.WriteLine($"All tests run on {adapter.DeviceName}, {device.AsNSObjectProtocol.Description()}");
                    s_device = adapter.CreateDevice();
                }
                catch (Exception ex) when (Environment.GetEnvironmentVariable("XENOATOM_DRAWING_REQUIRE_GPU") is null)
                {
                    s_failure = ex.Message;
                }
            }
            if (s_device is null)
            {
                Assert.Inconclusive($"There is no device for Metal: {s_failure}");
            }
            return s_device;
        }
    }

    /// <summary>Fails if the GPU could not complete a command buffer. Other errors end the process.</summary>
    public static void CheckMessages() => Assert.AreEqual(0, s_device?.Failures.Count ?? 0);

    /// <summary>Lets a device believe that it is lost.</summary>
    public static void Lose(GraphicsDevice device) => device.Failures.Learn(MTLCommandBufferError.MTLCommandBufferErrorDeviceRemoved);

    [AssemblyCleanup]
    public static void Dispose()
    {
        RendererPool.Dispose();
        s_device?.Dispose();
        CheckMessages();
    }

    [LibraryImport("libSystem.dylib", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int setenv(string name, string value, int overwrite);
}
