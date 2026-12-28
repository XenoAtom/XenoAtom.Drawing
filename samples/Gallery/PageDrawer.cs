using XenoAtom.Drawing;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace Gallery;

/// <summary>Draws pages into bitmaps, on the processor or with the GPU.</summary>
internal sealed class PageDrawer : IDisposable
{
    /// <summary>The time of an animation at which its page is drawn, so that it always gives the same picture.</summary>
    public const double Seconds = 0.6;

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
    /// <param name="create">Makes the page for this picture.</param>
    /// <param name="scale">How many pixels a unit has in each direction.</param>
    public Bitmap Draw(Func<Page> create, double scale) => Draw(create, scale, new RectF64(0, 0, Page.Width, Page.Height));

    /// <summary>Draws a part of a page.</summary>
    /// <param name="create">Makes the page for this picture.</param>
    /// <param name="scale">How many pixels a unit has in each direction.</param>
    /// <param name="area">The part, in units of the page.</param>
    public Bitmap Draw(Func<Page> create, double scale, RectF64 area)
    {
        using var page = create();
        _recorder.Clear();
        page.Draw(_recorder, Seconds);
        var (width, height) = ((int)Math.Ceiling(area.Width * scale), (int)Math.Ceiling(area.Height * scale));
        var options = new RenderOptions { Background = page.Background, Transform = Matrix3x2F64.CreateTranslation(-area.Left, -area.Top) * Matrix3x2F64.CreateScale(scale) };
        if (page.Format == BitmapFormat.Rgba8DisplayP3)
        {
            if (_renderer is null)
            {
                var target = new WritableBitmap(new(width, height), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque);
                new BitmapRenderer().Render(target, _recorder, options);
                return target.ToBitmap();
            }
            return DrawDisplayP3OnGpu(width, height, options);
        }
        return _renderer is null ? _recorder.ToBitmap(new(width, height), options) : _renderer.RenderToBitmap(_recorder, new(width, height), options);
    }

    private Bitmap DrawDisplayP3OnGpu(int width, int height, in RenderOptions options)
    {
        var description = TextureDescription.Texture2D((uint)width, (uint)height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget);
        using var texture = _device!.CreateTexture(description);
        using var framebuffer = _device.CreateFramebuffer(new FramebufferDescription(null, texture));
        using var staging = _device.CreateTexture(description with { Usage = TextureUsage.Staging });
        using var commands = _device.CreateCommandBuffer();
        commands.Begin();
        _renderer!.Render(commands, framebuffer, _recorder, options with { Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3 } });
        commands.CopyTexture(texture, staging);
        commands.End();
        _device.Submit(commands).Wait();
        var mapped = _device.Map<byte>(staging, MapMode.Read);
        try
        {
            return new Bitmap(new(width, height), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque, mapped.Span, (int)mapped.MappedResource.RowPitch);
        }
        finally
        {
            _device.Unmap(staging);
        }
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
