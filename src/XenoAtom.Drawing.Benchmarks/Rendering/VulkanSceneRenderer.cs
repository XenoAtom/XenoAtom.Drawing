using System.Runtime.InteropServices;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Our renderer.</summary>
internal sealed class VulkanSceneRenderer : SceneRenderer
{
    private readonly GraphicsDevice _device;
    private readonly BlendSpace _blendSpace;
    private readonly BlurQuality _blurQuality;
    private readonly RecorderCanvas _canvas = new();
    private readonly VulkanRenderer _renderer;
    private readonly Texture _texture;
    private readonly Texture? _depth;
    private readonly Framebuffer _framebuffer;
    private readonly CommandBuffer _commands;
    private readonly TimestampQueryPool _queries;
    private readonly VulkanGpuClock _clock;
    private SubmissionToken _token;

    /// <param name="device">The device to draw with.</param>
    /// <param name="hasDepth">Whether there is a depth, so that nothing hidden is drawn.</param>
    /// <param name="blendSpace">What is mixed. For the numbers of sRGB, the target has no conversion, as the one of Skia.</param>
    /// <param name="blurQuality">How blurs balance speed against exactness.</param>
    public VulkanSceneRenderer(GraphicsDevice device, bool hasDepth, BlendSpace blendSpace = BlendSpace.Linear, BlurQuality blurQuality = BlurQuality.Exact)
    {
        _device = device;
        _blendSpace = blendSpace;
        _blurQuality = blurQuality;
        _renderer = new(device);
        Name = GetName(hasDepth, blendSpace, blurQuality);
        var description = TextureDescription.Texture2D(Scene.Width, Scene.Height, 1, 1, blendSpace == BlendSpace.EncodedSrgb ? PixelFormat.R8_G8_B8_A8_UNorm : PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget);
        _texture = device.CreateTexture(description);
        _depth = hasDepth ? device.CreateTexture(description with { Format = PixelFormat.D32_Float_S8_UInt, Usage = TextureUsage.DepthStencil }) : null;
        _framebuffer = device.CreateFramebuffer(new FramebufferDescription(_depth, _texture));
        _commands = device.CreateCommandBuffer();
        _queries = device.CreateTimestampQueryPool(2);
        _clock = new(device, GpuLoad.Layers);
    }

    public override string Name { get; }

    public override bool IsLinear => _blendSpace == BlendSpace.Linear;

    public override SceneCanvas Canvas => _canvas;

    protected override GpuClock Clock => _clock;

    /// <summary>Gets the name of the renderer with these options.</summary>
    public static string GetName(bool hasDepth, BlendSpace blendSpace, BlurQuality blurQuality = BlurQuality.Exact)
        => $"XenoAtom{(hasDepth ? "" : ", no depth")}{(blendSpace == BlendSpace.Linear ? "" : ", sRGB numbers")}{(blurQuality == BlurQuality.Fast ? ", fast blur" : "")}";

    public override void Submit(Scene scene, SceneFrame frame)
    {
        _canvas.Recorder.Clear();
        scene.Draw(_canvas, frame);
        Begin();
        _renderer.Render(_commands, _framebuffer, _canvas.Recorder, new RenderOptions { BlendSpace = _blendSpace, BlurQuality = _blurQuality });
        End();
    }

    public override void Submit(object picture, in Matrix3x2F64 matrix) => Submit((Picture)picture, new RenderOptions { Transform = matrix, BlendSpace = _blendSpace, BlurQuality = _blurQuality });

    public void Submit(Picture picture, in RenderOptions options)
    {
        Begin();
        _renderer.Render(_commands, _framebuffer, picture, options);
        End();
    }

    /// <summary>Submits a frame of a window: the options have a background, so nothing is cleared before.</summary>
    /// <param name="recorder">What to draw.</param>
    /// <param name="options">The options of the frame.</param>
    /// <param name="drawBefore">Draws into other textures that the frame shows, or null.</param>
    public void Submit(PictureRecorder recorder, in RenderOptions options, Action<VulkanRenderer, CommandBuffer>? drawBefore = null)
    {
        Begin(isCleared: false);
        drawBefore?.Invoke(_renderer, _commands);
        _renderer.Render(_commands, _framebuffer, recorder, options);
        End();
    }

    public override void Wait() => _token.Wait();

    /// <summary>Gets how many times the last frame changed its target, with the first one.</summary>
    public int PassCount => _renderer.TargetChanges;

    /// <summary>Gets how many entries the lists of the seamless layers have.</summary>
    public int EntryCount => _renderer.Lists.Entries.Count;

    /// <summary>Sets how many pixels a transparent area has at least that gets a pipeline of its own.</summary>
    public long MinAreaPixels { set => _renderer.MinAreaPixels = value; }

    /// <summary>Gets how long the GPU worked on the commands of the last frame, in milliseconds. The copies to its buffers do not count.</summary>
    public double GetGpuTime() => _queries.TryGetTimestamp(0, out var start) && _queries.TryGetTimestamp(1, out var end) ? (end - start).TotalMilliseconds : double.NaN;

    public override unsafe byte[] ReadPixels()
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
        _clock.Dispose();
        _renderer.Dispose();
        _framebuffer.Dispose();
        _depth?.Dispose();
        _texture.Dispose();
    }

    private void Begin(bool isCleared = true)
    {
        _commands.Begin(CommandBufferBeginFlags.OneTime);
        _commands.WriteTimestamp(_queries, 0, GraphicsPipelineStage.TopOfPipe);
        if (isCleared)
        {
            _commands.SetFramebuffer(_framebuffer);
            _commands.ClearColorTarget(0, RgbaFloat.White);
        }
    }

    private void End()
    {
        _commands.WriteTimestamp(_queries, 1, GraphicsPipelineStage.BottomOfPipe);
        _commands.End();
        _token = _device.Submit(_commands);
    }
}
