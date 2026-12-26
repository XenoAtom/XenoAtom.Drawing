using XenoAtom.Drawing;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace Gallery;

/// <summary>Draws pages with the GPU, and saves them as PNG files.</summary>
internal sealed class PngWriter : IDisposable
{
    private readonly GraphicsManager _manager;
    private readonly GraphicsDevice _device;
    private readonly VulkanRenderer _renderer;
    private readonly PictureRecorder _recorder = new();
    private readonly double _scale;

    /// <summary>Creates a device.</summary>
    /// <param name="scale">How many pixels a unit has in each direction.</param>
    /// <param name="isChecked">Whether the validation layer of Vulkan checks all calls. It must be installed.</param>
    public PngWriter(double scale, bool isChecked)
    {
        _scale = scale;
        _manager = GraphicsManager.Create(new GraphicsManagerOptions(debug: isChecked) { SynchronizationValidation = isChecked, DebugLog = Log });
        _device = _manager.GetBestAdapter().CreateDevice();
        _renderer = new VulkanRenderer(_device);
        if (isChecked && !_manager.EnabledInstanceExtensions.Contains("VK_EXT_layer_settings"))
        {
            // The extension comes with the layer, except with an old one. Nothing else says that it is missing
            Console.Error.WriteLine("The validation layer is not installed, or too old to check the synchronization.");
            HasFailed = true;
        }
    }

    /// <summary>Gets whether the validation layer had something to say, or is missing.</summary>
    public bool HasFailed { get; private set; }

    public void Save(Page page, string path)
    {
        _recorder.Clear();
        page.Draw(_recorder, seconds: 0.6);
        var options = new RenderOptions { Background = page.Background, Transform = Matrix3x2F64.CreateScale(_scale), SubpixelOrder = page.SubpixelOrder };
        _renderer.RenderToBitmap(_recorder, (int)Math.Ceiling(Page.Width * _scale), (int)Math.Ceiling(Page.Height * _scale), options).Save(path);
    }

    public void Dispose()
    {
        _renderer.Dispose();
        _device.Dispose();
        _manager.Dispose();
    }

    private void Log(DebugLogLevel level, DebugLogKind kind, string message)
    {
        // The loader also reports drivers that are installed and do not work
        if ((kind & DebugLogKind.Validation) != 0 || level == DebugLogLevel.Error)
        {
            HasFailed = true;
        }
        Console.Error.WriteLine($"[{level}] {kind}: {message}");
    }
}
