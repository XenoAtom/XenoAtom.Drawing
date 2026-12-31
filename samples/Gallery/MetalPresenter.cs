using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Pomme;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Metal;
using static Pomme.CoreGraphics;
using static Pomme.Metal;
using static Pomme.ObjCRuntime;
using static Pomme.QuartzCore;

namespace Gallery;

/// <summary>Shows pages in a window with Metal: it draws into the textures of a <c>CAMetalLayer</c>.</summary>
/// <remarks><c>nextDrawable</c> waits until the display can take another frame. A frame that changes nothing is not shown, and does not wait.</remarks>
[SupportedOSPlatform("macos26.0")]
internal sealed class MetalPresenter : IPagePresenter
{
    private readonly CAMetalLayer _layer;
    private readonly MetalRenderer _renderer = new();
    private readonly PageRecorder _page = new();
    private OutputColor _output;
    private uint _width;
    private uint _height;

    /// <summary>Prepares the layer of a window.</summary>
    /// <param name="layer">The layer, which belongs to the window.</param>
    /// <param name="mode">The colors of the window.</param>
    public MetalPresenter(nint layer, WindowColorMode mode)
    {
        _layer = new(layer);
        _layer.SetDevice(_renderer.Device);
        _layer.SetFramebufferOnly(true); // Nobody reads the pixels, so the GPU can compress them for the display
        SetColorMode(mode);
    }

    /// <summary>Gets whether this computer can use it.</summary>
    [SupportedOSPlatformGuard("macos26.0")]
    public static bool IsSupported => OperatingSystem.IsMacOSVersionAtLeast(26) && RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    public string? ActiveFormat { get; private set; }

    public void SetColorMode(WindowColorMode mode)
    {
        // With sRGB in the format, transparent colors are mixed in linear light. With 10 bits, the renderer does this and encodes the result.
        (var format, var space, _output) = mode switch
        {
            WindowColorMode.DisplayP3 => (MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB, kCGColorSpaceDisplayP3, new OutputColor { Primaries = ColorPrimaries.DisplayP3 }),
            // Fixed sample headroom; a real application asks its NSScreen for the one of the display.
            WindowColorMode.Hdr => (MTLPixelFormat.MTLPixelFormatRGBA16Float, kCGColorSpaceExtendedLinearSRGB, new OutputColor { Curve = OutputCurve.Linear, Headroom = 4.0 }),
            WindowColorMode.Pq => (MTLPixelFormat.MTLPixelFormatBGR10A2Unorm, kCGColorSpaceITUR_2100_PQ, new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Pq }),
            _ => (MTLPixelFormat.MTLPixelFormatBGRA8Unorm_sRGB, kCGColorSpaceSRGB, default(OutputColor)),
        };
        _layer.SetPixelFormat(format);
        _layer.SetWantsExtendedDynamicRangeContent(mode is WindowColorMode.Hdr or WindowColorMode.Pq);
        var colorSpace = CGColorSpaceCreateWithName(space);
        _layer.SetColorspace(colorSpace);
        objc_release(new(colorSpace.Handle)); // The layer keeps it
        ActiveFormat = $"{mode} ({format.ToString()["MTLPixelFormat".Length..]}), Metal";
        _page.Invalidate();
    }

    public PageStatus Show(Page page, double seconds, uint width, uint height)
    {
        if (width == 0 || height == 0)
        {
            return PageStatus.Hidden;
        }
        if (width != _width || height != _height)
        {
            _layer.SetDrawableSize(new() { width = width, height = height });
            (_width, _height) = (width, height);
            _page.Invalidate();
        }
        if (!_page.Update(page, seconds, width, height, _output))
        {
            return PageStatus.Shown;
        }

        // What Metal returns without a retain lives until the end of the pool.
        using var pool = new AutoreleasePool();
        var drawable = _layer.NextDrawable();
        if (drawable.Handle == 0)
        {
            return PageStatus.Changed; // No texture was free for a second
        }
        var commands = _renderer.CommandQueue.CommandBuffer();

        // Metal does not promise that the texture still has the pixels of an earlier frame, so each one is complete.
        var result = _renderer.Render(commands, drawable.Texture(), _page.Recorder, _page.GetOptions(age: 0));
        commands.PresentDrawable(drawable.AsMTLDrawableProtocol);
        commands.Commit();
        _page.EndFrame(result);
        return PageStatus.Shown;
    }

    public void Invalidate() => _page.Invalidate();

    public void Dispose() => _renderer.Dispose();
}
