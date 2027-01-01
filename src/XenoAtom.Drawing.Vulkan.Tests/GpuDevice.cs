using System.Reflection;


namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>
/// The device of all tests, with the validation layer. The variable of <see cref="GpuChoice"/> chooses it on a computer with several GPUs. Without
/// a driver for Vulkan, the tests are skipped, except with this variable. Without the layer, they run and nothing checks their calls. Where
/// XENOATOM_DRAWING_REQUIRE_GPU is set, as in the CI, they fail without a device or without the layer.
/// </summary>
[TestClass]
internal static class GpuDevice
{
    private static readonly FieldInfo s_isLost = typeof(GraphicsDevice).GetField("_isLost", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static readonly List<string> s_messages = [];
    private static GraphicsManager? s_manager;
    private static GraphicsDevice? s_device;
    private static string? s_failure;

    private static bool IsRequired => Environment.GetEnvironmentVariable("XENOATOM_DRAWING_REQUIRE_GPU") is not null;

    /// <summary>Gets the device, or ends the test.</summary>
    public static GraphicsDevice Instance
    {
        get
        {
            if (s_device is null && s_failure is null)
            {
                try
                {
                    s_manager = GraphicsManager.Create(new GraphicsManagerOptions(debug: true) { SynchronizationValidation = true, DebugLog = Log });
                    var adapter = GpuChoice.GetAdapter(s_manager);
                    Console.WriteLine($"All tests run on {adapter.DeviceName}, driver {adapter.DriverName} {adapter.DriverInfo}");
                    s_device = adapter.CreateDevice();
                }
                catch (Exception ex) when (!GpuChoice.IsSet && !IsRequired)
                {
                    s_failure = ex.Message;
                    s_messages.Clear(); // The loader also says that there is no driver
                }
            }
            if (s_device is null)
            {
                Assert.Inconclusive($"There is no device for Vulkan: {s_failure}");
            }
            return s_device;
        }
    }

    /// <summary>Fails if the validation layer had something to say since the last call.</summary>
    public static void CheckMessages()
    {
        lock (s_messages)
        {
            var messages = string.Join("\n", s_messages);
            s_messages.Clear();
            Assert.AreEqual("", messages);
        }
    }

    /// <summary>Lets a device believe that it is lost, as after such an answer of the driver.</summary>
    public static void Lose(GraphicsDevice device) => s_isLost.SetValue(device, true);

    [AssemblyCleanup]
    public static void Dispose()
    {
        // The layer reports what is still alive.
        RendererPool.Dispose();
        s_device?.Dispose();
        s_manager?.Dispose();
        CheckMessages();
    }

    private static void Log(DebugLogLevel level, DebugLogKind kind, string message)
    {
        if (level == DebugLogLevel.Warning)
        {
            // Warnings of the loader about the drivers that are installed, and on Windows about a computer without any layer.
            if (message.Contains("in ICD", StringComparison.Ordinal) || message.Contains("Registry lookup failed to get layer manifest files", StringComparison.Ordinal))
            {
                return;
            }

            // The loader found the same layer twice, as with two installations of the Vulkan SDK.
            if (kind == DebugLogKind.General && (message.Contains("because it is a duplicate of", StringComparison.Ordinal) || message.Contains("was found to differ from OS loaded path", StringComparison.Ordinal)))
            {
                return;
            }

            // MoltenVK has this extension, and Vulkan asks to enable it then. The layer does not know it.
            if (message.Contains("VK_KHR_portability_subset is not a known extension string", StringComparison.Ordinal))
            {
                return;
            }

            // The layer is missing, or too old to check the synchronization.
            if (!IsRequired && message.Contains("The layer VK_LAYER_KHRONOS_validation is ", StringComparison.Ordinal))
            {
                Console.WriteLine(message);
                return;
            }
        }

        lock (s_messages)
        {
            s_messages.Add($"[{level}] {kind} - {message}");
        }
    }
}
