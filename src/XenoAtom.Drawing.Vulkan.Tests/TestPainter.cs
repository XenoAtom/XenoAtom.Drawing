using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Graphics;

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

    /// <summary>The renderer for Vulkan, which mixes the pixels of images in its shader on each GPU. See <see cref="VulkanRenderer.FiltersInShader"/>.</summary>
    GpuWithoutTextureUnit,
}

/// <summary>Draws pictures with one of the renderers, and returns linear and premultiplied pixels.</summary>
internal sealed class TestPainter : IDisposable
{
    private readonly GpuTarget? _target;
    private readonly VulkanRenderer? _renderer;
    private readonly RendererPool.Rented? _rented;
    private readonly BitmapRenderer _bitmapRenderer = new();
    private readonly Half[] _pixels;
    private readonly Size32 _size;

    public TestPainter(PainterKind kind, int width, int height, Action<VulkanRenderer>? configure = null, int minAtlasCapacity = AtlasStore.DefaultMinCapacity, int maxTextures = 0)
    {
        Kind = kind;
        _size = new(width, height);
        _pixels = new Half[kind == PainterKind.Cpu ? width * height * 4 : 0];
        if (kind != PainterKind.Cpu)
        {
            _target = new(width, height, hasDepth: kind == PainterKind.GpuWithDepth);
            _rented = RendererPool.Rent(out _renderer, minAtlasCapacity: minAtlasCapacity, maxTextures: maxTextures, filtersInShader: kind == PainterKind.GpuWithoutTextureUnit);
            configure?.Invoke(_renderer);
        }
    }

    /// <summary>Gets what draws.</summary>
    public PainterKind Kind { get; }

    /// <summary>Whether each draw at the root leaves the pixels opaque.</summary>
    public bool IsOpaque { get; init; }

    /// <summary>Gets the renderer for Vulkan, if it is the one that draws.</summary>
    public VulkanRenderer? Renderer => _renderer;

    /// <summary>Gets how much a number between 0 and 1 is rounded on its way into the result.</summary>
    public double Error => _target is null ? 1.0 / 4096 : 0;

    /// <summary>Gets what the renderer said about the last picture.</summary>
    public RenderResult Result { get; private set; }

    /// <summary>Draws a picture on nothing, or on a color.</summary>
    public Vector4[] Draw(Action<PictureRecorder> draw, RenderOptions options = default)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return Draw(recorder, options);
    }

    /// <inheritdoc cref="Draw(Action{PictureRecorder}, RenderOptions)"/>
    public Vector4[] Draw(PictureRecorder recorder, RenderOptions options = default, Vector4 ground = default)
    {
        if (IsOpaque)
        {
            ground.W = 1;
        }
        if (_target is not null)
        {
            return _target.Draw(commands => Render(commands, recorder, options), new(ground.X, ground.Y, ground.Z, ground.W));
        }
        for (var i = 0; i < _pixels.Length; i++)
        {
            _pixels[i] = (Half)ground[i % 4];
        }
        return DrawOver(recorder, options);
    }

    /// <summary>Draws a recording over the last result, without clearing the target.</summary>
    public Vector4[] DrawOver(PictureRecorder recorder, RenderOptions options)
    {
        if (_target is not null)
        {
            return _target.DrawOver<Vector4>(commands => Render(commands, recorder, options));
        }
        Render(recorder, options);
        var result = new Vector4[_size.Width * _size.Height];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = new((float)_pixels[i * 4], (float)_pixels[i * 4 + 1], (float)_pixels[i * 4 + 2], (float)_pixels[i * 4 + 3]);
        }
        return result;
    }

    /// <summary>Checks that a picture cannot be drawn. After that, the renderer can draw others.</summary>
    public void CheckThrows<TException>(PictureRecorder recorder, RenderOptions options = default) where TException : Exception
    {
        if (_target is null)
        {
            Assert.ThrowsExactly<TException>(() => Render(recorder, options));
            return;
        }
        _target.Commands.Begin();
        Assert.ThrowsExactly<TException>(() => _renderer!.Render(_target.Commands, _target.Framebuffer, recorder, options));
        _target.Commands.End();
    }

    private void Render(CommandBuffer commands, PictureRecorder recorder, in RenderOptions options)
        => Result = IsOpaque
            ? _renderer!.Render(commands, _target!.Framebuffer, recorder.Content, options, slots: null, surface: new SurfaceOptions { IsOpaque = true, BlendSpace = options.BlendSpace })
            : _renderer!.Render(commands, _target!.Framebuffer, recorder, options);

    private void Render(PictureRecorder recorder, RenderOptions options)
        => Result = _bitmapRenderer.Render(new BitmapSpan(_size, BitmapFormat.RgbaF16Linear, IsOpaque ? BitmapAlpha.Opaque : BitmapAlpha.PremultipliedLinear, MemoryMarshal.AsBytes(_pixels.AsSpan()), _size.Width * 8), recorder, options);

    public void Dispose()
    {
        _rented?.Dispose();
        _target?.Dispose();
    }
}
