using XenoAtom.Drawing;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace Gallery;

/// <summary>
/// Shows pages in a window, frame after frame. It keeps the renderer, the recorder and the command buffer, so a frame allocates nothing. It never
/// waits for the GPU: only <c>Acquire</c> waits, until the display can take another frame.
/// </summary>
internal sealed class PagePresenter : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly SwapchainDescription _description;
    private readonly VulkanRenderer _renderer;
    private readonly CommandBuffer _commands;
    private readonly PictureRecorder _recorder = new();
    private Swapchain? _swapchain;
    private uint _width;
    private uint _height;
    private bool _isDisposed;

    public PagePresenter(GraphicsDevice device, SwapchainSource source)
    {
        _device = device;

        // With a depth, the GPU skips what an opaque shape hides. With sRGB, transparent colors are mixed in linear light.
        _description = new SwapchainDescription(source, 0, 0, PixelFormat.R32_Float, syncToVerticalBlank: true) { ColorSrgb = true };
        _renderer = new VulkanRenderer(device);
        _commands = device.CreateCommandBuffer();
    }

    /// <summary>Draws a page as large as it fits into the window, and shows it.</summary>
    /// <param name="page">The page.</param>
    /// <param name="seconds">The time of an animation.</param>
    /// <param name="width">The width of the window in pixels of the screen, now.</param>
    /// <param name="height">The height of the window.</param>
    /// <returns>Whether the page is shown. If not, the window has just changed: draw the page again.</returns>
    public bool Show(Page page, double seconds, uint width, uint height)
    {
        if (_isDisposed || width == 0 || height == 0)
        {
            return true; // A minimized window shows nothing
        }

        if (_swapchain is null)
        {
            _swapchain = _device.CreateSwapchain(_description with { Width = width, Height = height });
        }
        else if (width != _width || height != _height || _swapchain.State == SwapchainState.NeedsResize)
        {
            _swapchain.Resize(width, height);
        }
        if (_swapchain.State == SwapchainState.NeedsResize)
        {
            return true; // Minimized since the caller has asked for the size
        }
        (_width, _height) = (width, height);

        var status = _swapchain.Acquire();
        var isBestSize = status == SwapchainStatus.Success;
        if (isBestSize || status == SwapchainStatus.Suboptimal)
        {
            Record(page, seconds);
            _device.Submit(_commands, _swapchain);
            status = _swapchain.Present();
        }

        if (status == SwapchainStatus.SurfaceLost)
        {
            _swapchain.Dispose();
            _swapchain = null; // The next call creates another one
            return false;
        }
        if (!isBestSize || status != SwapchainStatus.Success)
        {
            _width = 0; // The next call resizes it
            return false;
        }
        return true;
    }

    private void Record(Page page, double seconds)
    {
        _recorder.Clear();
        page.Draw(_recorder, seconds);

        // The page is in the middle of the window
        var framebuffer = _swapchain!.Framebuffer;
        var scale = Math.Min(framebuffer.Width / Page.Width, framebuffer.Height / Page.Height);
        var options = new RenderOptions
        {
            Background = page.Background,
            Transform = Matrix3x2F64.CreateScale(scale) * Matrix3x2F64.CreateTranslation(Math.Round((framebuffer.Width - Page.Width * scale) / 2), Math.Round((framebuffer.Height - Page.Height * scale) / 2)),
            SubpixelOrder = page.SubpixelOrder,
        };

        _commands.Begin();
        _renderer.Render(_commands, framebuffer, _recorder, options);
        _commands.End();
    }

    public void Dispose()
    {
        if (!_isDisposed)
        {
            _isDisposed = true;
            _swapchain?.Dispose();
            _commands.Dispose();
            _renderer.Dispose();
        }
    }
}
