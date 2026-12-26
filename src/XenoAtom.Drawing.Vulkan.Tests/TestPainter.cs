using System.Numerics;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>What draws the pictures of a test. All of them have to give the same ones.</summary>
public enum PainterKind
{
    /// <summary>The renderer for Vulkan, without a buffer for the depth.</summary>
    Gpu,

    /// <summary>The renderer for Vulkan, with one.</summary>
    GpuWithDepth,

    /// <summary>The renderer without a GPU.</summary>
    Cpu,
}

/// <summary>Draws pictures with one of the renderers, and returns linear and premultiplied pixels.</summary>
internal sealed class TestPainter : IDisposable
{
    private readonly GpuTarget? _target;
    private readonly VulkanRenderer? _renderer;
    private readonly BitmapRenderer _bitmapRenderer = new();
    private readonly Half[] _pixels;
    private readonly Size32 _size;

    public TestPainter(PainterKind kind, int width, int height, Func<VulkanRenderer>? createRenderer = null)
    {
        Kind = kind;
        _size = new(width, height);
        _pixels = new Half[kind == PainterKind.Cpu ? width * height * 4 : 0];
        if (kind != PainterKind.Cpu)
        {
            _target = new(width, height, hasDepth: kind == PainterKind.GpuWithDepth);
            _renderer = createRenderer?.Invoke() ?? new(GpuTarget.Device);
        }
    }

    /// <summary>Gets what draws.</summary>
    public PainterKind Kind { get; }

    /// <summary>Gets how much a number between 0 and 1 is rounded on its way into the result.</summary>
    public double Error => _target is null ? 1.0 / 4096 : 0;

    /// <summary>Draws a picture on nothing.</summary>
    public Vector4[] Draw(Action<PictureRecorder> draw, RenderOptions options = default)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return Draw(recorder, options);
    }

    /// <inheritdoc cref="Draw(Action{PictureRecorder}, RenderOptions)"/>
    public Vector4[] Draw(PictureRecorder recorder, RenderOptions options = default)
    {
        if (_target is not null)
        {
            return _target.Draw(commands => _renderer!.Render(commands, _target.Framebuffer, recorder, options));
        }
        _pixels.AsSpan().Clear();
        _bitmapRenderer.Render(recorder, new BitmapSpan(MemoryMarshal.AsBytes(_pixels.AsSpan()), _size, _size.Width * 8, BitmapFormat.RgbaF16Linear, BitmapAlpha.Premultiplied), options);
        var result = new Vector4[_size.Width * _size.Height];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = new((float)_pixels[i * 4], (float)_pixels[i * 4 + 1], (float)_pixels[i * 4 + 2], (float)_pixels[i * 4 + 3]);
        }
        return result;
    }

    public void Dispose()
    {
        _renderer?.Dispose();
        _target?.Dispose();
    }
}
