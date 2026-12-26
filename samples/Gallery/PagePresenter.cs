using XenoAtom.Graphics;

namespace Gallery;

/// <summary>What became of a frame.</summary>
internal enum PageStatus
{
    /// <summary>The window shows it, maybe since an earlier frame.</summary>
    Shown,

    /// <summary>The window has just changed: draw the page again.</summary>
    Changed,

    /// <summary>The window has no pixels, because it is minimized, for example. There is nothing to draw until it changes.</summary>
    Hidden,
}

/// <summary>
/// Shows pages in a window, frame after frame. It has no wait of its own: <c>Acquire</c> and <c>Present</c> wait until the display can take
/// another frame. A frame that changes nothing is not shown, and does not wait.
/// </summary>
internal sealed class PagePresenter : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly SwapchainDescription _description;
    private readonly PageRenderer _renderer;
    private Swapchain? _swapchain;
    private uint _width;
    private uint _height;
    private bool _isDisposed;

    public PagePresenter(GraphicsDevice device, SwapchainSource source)
    {
        _device = device;

        // With a depth, the GPU skips what an opaque shape hides. With sRGB, transparent colors are mixed in linear light.
        _description = new SwapchainDescription(source, 0, 0, PixelFormat.R32_Float, syncToVerticalBlank: true) { ColorSrgb = true };
        _renderer = new PageRenderer(device);
    }

    /// <summary>Draws a page as large as it fits into the window, and shows it.</summary>
    /// <param name="page">The page.</param>
    /// <param name="seconds">The time of an animation.</param>
    /// <param name="width">The width of the window in pixels of the screen, now.</param>
    /// <param name="height">The height of the window.</param>
    public PageStatus Show(Page page, double seconds, uint width, uint height)
    {
        if (_isDisposed || width == 0 || height == 0)
        {
            return PageStatus.Hidden;
        }

        if (_swapchain is null)
        {
            _swapchain = _device.CreateSwapchain(_description with { Width = width, Height = height });
            _renderer.Invalidate();
        }
        else if (width != _width || height != _height || _swapchain.State == SwapchainState.NeedsResize)
        {
            _swapchain.Resize(width, height);
            _renderer.Invalidate(); // The new images are empty, also if they have the same size
        }
        if (_swapchain.State == SwapchainState.NeedsResize)
        {
            return PageStatus.Hidden; // Minimized since the caller has asked for the size
        }
        (_width, _height) = (width, height);

        if (!_renderer.Update(page, seconds, _swapchain.Width, _swapchain.Height))
        {
            return PageStatus.Shown;
        }

        var status = _swapchain.Acquire();
        var isBestSize = status == SwapchainStatus.Success;
        if (isBestSize || status == SwapchainStatus.Suboptimal)
        {
            _device.Submit(_renderer.Render(_swapchain.Framebuffer, _swapchain.ImageAge), _swapchain);
            status = _swapchain.Present();
            if (status is SwapchainStatus.Success or SwapchainStatus.Suboptimal)
            {
                _renderer.EndFrame();
            }
        }

        if (status == SwapchainStatus.SurfaceLost)
        {
            _swapchain.Dispose();
            _swapchain = null; // The next call creates another one
            return PageStatus.Changed;
        }
        if (!isBestSize || status != SwapchainStatus.Success)
        {
            _width = 0; // The next call resizes it
            return PageStatus.Changed;
        }
        return PageStatus.Shown;
    }

    /// <summary>Makes the next frame a complete one, because the window has lost its pixels.</summary>
    public void Invalidate() => _renderer.Invalidate();

    public void Dispose()
    {
        if (!_isDisposed)
        {
            _isDisposed = true;
            _swapchain?.Dispose();
            _renderer.Dispose();
        }
    }
}
