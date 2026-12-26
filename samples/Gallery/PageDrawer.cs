using XenoAtom.Drawing;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace Gallery;

/// <summary>Draws pages into bitmaps, on the processor or with the GPU.</summary>
internal sealed class PageDrawer : IDisposable
{
    /// <summary>The time of an animation at which its page is drawn, so that it always gives the same picture.</summary>
    private const double Seconds = 0.6;

    private readonly PictureRecorder _recorder = new();
    private readonly GraphicsManager? _manager;
    private readonly GraphicsDevice? _device;
    private readonly VulkanRenderer? _renderer;

    private PageDrawer()
    {
    }

    private PageDrawer(bool isChecked)
    {
        _manager = GraphicsManager.Create(new GraphicsManagerOptions(debug: isChecked) { SynchronizationValidation = isChecked, DebugLog = Log });
        _device = _manager.GetBestAdapter().CreateDevice();
        _renderer = new VulkanRenderer(_device);
    }

    /// <summary>Gets whether the validation layer had something to say, is missing, or is too old to check the synchronization.</summary>
    public bool HasFailed { get; private set; }

    /// <summary>Draws without a GPU. The pixels are the same on each computer.</summary>
    public static PageDrawer CreateWithoutGpu() => new();

    /// <summary>Draws with the GPU.</summary>
    /// <param name="isChecked">Whether the validation layer of Vulkan checks all calls. It must be installed.</param>
    public static PageDrawer CreateWithGpu(bool isChecked) => new(isChecked);

    /// <summary>Draws a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="scale">How many pixels a unit has in each direction.</param>
    public Bitmap Draw(Page page, double scale)
    {
        _recorder.Clear();
        page.Draw(_recorder, Seconds);
        var (width, height) = ((int)Math.Ceiling(Page.Width * scale), (int)Math.Ceiling(Page.Height * scale));
        var options = new RenderOptions { Background = page.Background, Transform = Matrix3x2F64.CreateScale(scale) };
        return _renderer is null ? _recorder.ToBitmap(width, height, options) : _renderer.RenderToBitmap(_recorder, width, height, options);
    }

    public void Dispose()
    {
        _renderer?.Dispose();
        _device?.Dispose();
        _manager?.Dispose();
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
