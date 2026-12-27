using XenoAtom.Drawing;
using XenoAtom.Graphics;

namespace Gallery;

/// <summary>The color mode requested for a window swapchain.</summary>
internal enum WindowColorMode
{
    /// <summary>Standard sRGB window (default).</summary>
    Srgb,

    /// <summary>Display P3 wide gamut with the sRGB curve.</summary>
    DisplayP3,

    /// <summary>Extended linear 16-bit float HDR (scRGB on Windows, linear EDR on macOS).</summary>
    Hdr,

    /// <summary>Rec. 2020 with the PQ (ST 2084) curve.</summary>
    Pq,
}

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
    private readonly SwapchainSource _source;
    private readonly SwapchainDescription _description;
    private readonly PageRenderer _renderer;
    private SurfaceSwapchain? _swapchain;
    private SwapchainFormat? _preferredFormat;
    private OutputColor _output;
    private WindowColorMode _colorMode;
    private uint _width;
    private uint _height;
    private bool _isDisposed;

    public PagePresenter(GraphicsDevice device, SwapchainSource source, WindowColorMode colorMode = WindowColorMode.Srgb)
    {
        _device = device;
        _source = source;
        _colorMode = colorMode;
        _preferredFormat = SelectFormat(device, source, colorMode);

        // With a depth, the GPU skips what an opaque shape hides. With sRGB, transparent colors are mixed in linear light.
        _description = new SwapchainDescription(source, 0, 0, PixelFormat.R32_Float, syncToVerticalBlank: true)
        {
            ColorSrgb = true,
            PreferredFormat = _preferredFormat,
        };
        _renderer = new PageRenderer(device);
    }

    /// <summary>Gets the active color mode description for the window title.</summary>
    public string ActiveColorDescription => _swapchain?.ActiveFormat is { } format
        ? $"{format.ColorSpace} ({format.Format})"
        : _colorMode.ToString();

    /// <summary>Changes the requested swapchain color mode, falling back to sRGB if the surface does not support it.</summary>
    public void SetColorMode(WindowColorMode mode)
    {
        _colorMode = mode;
        _preferredFormat = SelectFormat(_device, _source, mode);
        if (_swapchain is not null)
        {
            _swapchain.PreferredFormat = _preferredFormat;
            if (_width > 0 && _height > 0)
            {
                _swapchain.Resize(_width, _height);
                UpdateOutput();
            }
            _renderer.Invalidate();
        }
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
            _swapchain = _device.CreateSwapchain(_description with { Width = width, Height = height, PreferredFormat = _preferredFormat });
            UpdateOutput();
            _renderer.Invalidate();
        }
        else if (width != _width || height != _height || _swapchain.State == SwapchainState.NeedsResize)
        {
            _swapchain.Resize(width, height);
            UpdateOutput();
            _renderer.Invalidate(); // The new images are empty, also if they have the same size
        }
        if (_swapchain.State == SwapchainState.NeedsResize)
        {
            return PageStatus.Hidden; // Minimized since the caller has asked for the size
        }
        (_width, _height) = (width, height);

        if (!_renderer.Update(page, seconds, _swapchain.Width, _swapchain.Height, _output))
        {
            return PageStatus.Shown;
        }

        var status = _swapchain.Acquire();
        var isBestSize = status == SwapchainStatus.Success;
        if (isBestSize || status == SwapchainStatus.Suboptimal)
        {
            // Acquire can recreate the swapchain with a fallback format, so re-check ActiveFormat before rendering.
            var previousOutput = _output;
            UpdateOutput();
            if (!_output.Equals(previousOutput))
            {
                _renderer.Invalidate();
                _renderer.Update(page, seconds, _swapchain.Width, _swapchain.Height, _output);
            }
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

    private void UpdateOutput()
    {
        _output = _swapchain?.ActiveFormat is { } active ? GetOutputColor(active) : default;
    }

    private static SwapchainFormat? SelectFormat(GraphicsDevice device, SwapchainSource source, WindowColorMode mode)
    {
        if (mode == WindowColorMode.Srgb)
        {
            return null;
        }

        var formats = device.Adapter.GetSwapchainFormats(source);
        return mode switch
        {
            WindowColorMode.DisplayP3 => Pick(formats, SwapchainColorSpace.DisplayP3,
                PixelFormat.B8_G8_R8_A8_UNorm_SRgb, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, PixelFormat.B8_G8_R8_A8_UNorm, PixelFormat.R8_G8_B8_A8_UNorm),
            WindowColorMode.Hdr => Pick(formats, SwapchainColorSpace.ScRgb, PixelFormat.R16_G16_B16_A16_Float),
            WindowColorMode.Pq => Pick(formats, SwapchainColorSpace.Rec2020Pq,
                PixelFormat.R10_G10_B10_A2_UNorm, PixelFormat.B10_G10_R10_A2_UNorm, PixelFormat.R16_G16_B16_A16_Float),
            _ => null,
        };

        static SwapchainFormat? Pick(IReadOnlyList<SwapchainFormat> available, SwapchainColorSpace space, params ReadOnlySpan<PixelFormat> preferred)
        {
            foreach (var format in preferred)
            {
                var candidate = new SwapchainFormat(format, space);
                for (var i = 0; i < available.Count; i++)
                {
                    if (available[i] == candidate)
                    {
                        return candidate;
                    }
                }
            }
            return null;
        }
    }

    private static OutputColor GetOutputColor(SwapchainFormat active) => active.ColorSpace switch
    {
        SwapchainColorSpace.DisplayP3 => new OutputColor { Primaries = ColorPrimaries.DisplayP3 },
        SwapchainColorSpace.ScRgb when active.Format is PixelFormat.R16_G16_B16_A16_Float or PixelFormat.R32_G32_B32_A32_Float
            // Fixed sample headroom; a real application queries the display for its live headroom.
            => new OutputColor { Curve = OperatingSystem.IsWindows() ? OutputCurve.ScRgb : OutputCurve.Linear, Headroom = 4.0 },
        SwapchainColorSpace.Rec2020Pq => new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Pq },
        SwapchainColorSpace.Rec2020Hlg => new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Hlg },
        _ => default,
    };
}
