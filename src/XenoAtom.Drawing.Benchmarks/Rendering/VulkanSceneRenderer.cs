using System.Runtime.InteropServices;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Our renderer.</summary>
internal sealed class VulkanSceneRenderer : SceneRenderer
{
    private readonly GraphicsDevice _device;
    private readonly bool _hasDepth;
    private readonly RecorderCanvas _canvas = new();
    private readonly VulkanRenderer _renderer;
    private readonly Texture _texture;
    private readonly Texture? _depth;
    private readonly Framebuffer _framebuffer;
    private readonly CommandBuffer _commands;
    private readonly TimestampQueryPool _queries;
    private SubmissionToken _token;

    public VulkanSceneRenderer(GraphicsDevice device, bool hasDepth)
    {
        _device = device;
        _hasDepth = hasDepth;
        _renderer = new(device);
        var description = TextureDescription.Texture2D(Scene.Width, Scene.Height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget);
        _texture = device.CreateTexture(description);
        _depth = hasDepth ? device.CreateTexture(description with { Format = PixelFormat.D32_Float_S8_UInt, Usage = TextureUsage.DepthStencil }) : null;
        _framebuffer = device.CreateFramebuffer(new FramebufferDescription(_depth, _texture));
        _commands = device.CreateCommandBuffer();
        _queries = device.CreateTimestampQueryPool(2);
    }

    public override string Name => _hasDepth ? "XenoAtom" : "XenoAtom, no depth";

    public override SceneCanvas Canvas => _canvas;

    public override void Submit(Scene scene, SceneFrame frame)
    {
        _canvas.Recorder.Clear();
        scene.Draw(_canvas, frame);
        Begin();
        _renderer.Render(_commands, _framebuffer, _canvas.Recorder, RenderOptions.Default);
        End();
    }

    public override void Submit(object picture, in Matrix3x2F64 matrix) => Submit((Picture)picture, new RenderOptions { Transform = matrix });

    public void Submit(Picture picture, in RenderOptions options)
    {
        Begin();
        _renderer.Render(_commands, _framebuffer, picture, options);
        End();
    }

    public override void Wait() => _token.Wait();

    /// <summary>Gets how many times the last frame changed its target, with the first one.</summary>
    public int PassCount => _renderer.TargetChanges;

    /// <summary>Sets how many pixels a transparent area has at least that gets a pipeline of its own.</summary>
    public long MinAreaPixels { set => _renderer.MinAreaPixels = value; }

    /// <summary>Gets how long the GPU worked on the last frame, in milliseconds.</summary>
    public double GetGpuTime() => _queries.TryGetTimestamp(0, out var start) && _queries.TryGetTimestamp(1, out var end) ? (end - start).TotalMilliseconds : double.NaN;

    public override double MeasureGpuTime(object picture)
    {
        Submit(picture, Matrix3x2F64.Identity);
        Wait();
        return GetGpuTime();
    }

    public override void Save(string file) => SkiaSceneRenderer.Save(file, ReadPixels());

    /// <summary>Gets what was drawn last, with 4 bytes for each pixel.</summary>
    public unsafe byte[] ReadPixels()
    {
        using var staging = _device.CreateTexture(TextureDescription.Texture2D(Scene.Width, Scene.Height, 1, 1, _texture.Format, TextureUsage.Staging));
        _commands.Begin();
        _commands.WriteTimestamp(_queries, 0, GraphicsPipelineStage.TopOfPipe);
        _commands.CopyTexture(_texture, staging);
        End();
        Wait();
        var mapped = _device.Map(staging, MapMode.Read);
        var pixels = new byte[Scene.Width * Scene.Height * 4];
        for (var y = 0; y < Scene.Height; y++)
        {
            new ReadOnlySpan<byte>((byte*)mapped.Data + y * mapped.RowPitch, Scene.Width * 4).CopyTo(pixels.AsSpan(y * Scene.Width * 4));
        }
        _device.Unmap(staging);
        return pixels;
    }

    public override void Dispose()
    {
        _device.WaitForIdle();
        _commands.Dispose();
        _queries.Dispose();
        _renderer.Dispose();
        _framebuffer.Dispose();
        _depth?.Dispose();
        _texture.Dispose();
    }

    private void Begin()
    {
        _commands.Begin(CommandBufferBeginFlags.OneTime);
        _commands.WriteTimestamp(_queries, 0, GraphicsPipelineStage.TopOfPipe);
        _commands.SetFramebuffer(_framebuffer);
        _commands.ClearColorTarget(0, RgbaFloat.White);
    }

    private void End()
    {
        _commands.WriteTimestamp(_queries, 1, GraphicsPipelineStage.BottomOfPipe);
        _commands.End();
        _token = _device.Submit(_commands);
    }
}
