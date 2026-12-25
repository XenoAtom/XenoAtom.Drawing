using System.Numerics;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>A texture to draw into, and its pixels.</summary>
internal sealed class GpuTarget : IDisposable
{
    private readonly Texture _texture;
    private readonly Texture _staging;
    private readonly Texture? _depth;

    /// <summary>Creates a target with a <see cref="float"/> for each number, or with another format.</summary>
    public GpuTarget(int width, int height, bool hasDepth = false, PixelFormat format = PixelFormat.R32_G32_B32_A32_Float, PixelFormat depthFormat = PixelFormat.D32_Float_S8_UInt)
    {
        var description = TextureDescription.Texture2D((uint)width, (uint)height, 1, 1, format, TextureUsage.RenderTarget | TextureUsage.Sampled);
        _texture = Device.CreateTexture(description);
        _staging = Device.CreateTexture(description with { Usage = TextureUsage.Staging });
        _depth = hasDepth ? Device.CreateTexture(description with { Format = depthFormat, Usage = TextureUsage.DepthStencil }) : null;
        Framebuffer = Device.CreateFramebuffer(new FramebufferDescription(_depth, _texture));
        Commands = Device.CreateCommandBuffer();
    }

    public static GraphicsDevice Device => GpuDevice.Instance;

    public Framebuffer Framebuffer { get; }

    public CommandBuffer Commands { get; }

    /// <summary>Clears the target, records something, waits for the GPU, and returns the pixels. Each has four numbers of type <see cref="float"/>.</summary>
    public Vector4[] Draw(Action<CommandBuffer> record, RgbaFloat background = default) => Draw<Vector4>(record, background);

    /// <summary>Clears the target, records something, waits for the GPU, and returns the pixels.</summary>
    public T[] Draw<T>(Action<CommandBuffer> record, RgbaFloat background = default) where T : unmanaged
    {
        Record(Commands, record, background);
        return Submit<T>(Commands);
    }

    /// <summary>Makes a recording that clears the target and draws something.</summary>
    public void Record(CommandBuffer commands, Action<CommandBuffer> record, RgbaFloat background = default)
    {
        commands.Begin();
        commands.SetFramebuffer(Framebuffer);
        commands.ClearColorTarget(0, background);
        record(commands);
        commands.CopyTexture(_texture, _staging);
        commands.End();
    }

    /// <summary>Submits such a recording, waits for the GPU, and returns the pixels.</summary>
    public unsafe T[] Submit<T>(CommandBuffer commands) where T : unmanaged
    {
        Device.Submit(commands).Wait();
        var mapped = Device.Map(_staging, MapMode.Read);
        var pixels = new T[_staging.Width * _staging.Height];
        for (var y = 0; y < _staging.Height; y++)
        {
            new ReadOnlySpan<T>((byte*)mapped.Data + y * mapped.RowPitch, (int)_staging.Width).CopyTo(pixels.AsSpan(y * (int)_staging.Width));
        }
        Device.Unmap(_staging);
        GpuDevice.CheckMessages();
        return pixels;
    }

    public void Dispose()
    {
        Commands.Dispose();
        Framebuffer.Dispose();
        _depth?.Dispose();
        _staging.Dispose();
        _texture.Dispose();
    }
}
