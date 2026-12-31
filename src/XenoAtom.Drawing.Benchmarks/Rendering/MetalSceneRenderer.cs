using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Pomme;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Metal;
using static Pomme.Metal;
using static Pomme.ObjCRuntime;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Our renderer for Metal, called as a program calls it.</summary>
[SupportedOSPlatform("macos26.0")]
internal sealed class MetalSceneRenderer : SceneRenderer
{
    private readonly BlendSpace _blendSpace;
    private readonly BlurQuality _blurQuality;
    private readonly RecorderCanvas _canvas = new();
    private readonly MetalRenderer _renderer = new();
    private readonly MetalGpuClock _clock;
    private readonly MTLTextureProtocol _texture;
    private MTLCommandBufferProtocol _last;

    /// <param name="device">The device for Vulkan, which raises the clock of the GPU before a frame is measured, as for all renderers.</param>
    /// <param name="blendSpace">What is mixed. For the numbers of sRGB, the target has no conversion, as the one of Skia.</param>
    /// <param name="blurQuality">How blurs are drawn.</param>
    public MetalSceneRenderer(GraphicsDevice device, BlendSpace blendSpace, BlurQuality blurQuality)
    {
        using var pool = new AutoreleasePool();
        (_blendSpace, _blurQuality) = (blendSpace, blurQuality);
        _clock = new(_renderer.CommandQueue, new GpuLoad(device, GpuLoad.Layers));
        var format = blendSpace == BlendSpace.EncodedSrgb ? MTLPixelFormat.MTLPixelFormatRGBA8Unorm : MTLPixelFormat.MTLPixelFormatRGBA8Unorm_sRGB;
        var description = MTLTextureDescriptor.Texture2DDescriptorWithPixelFormatWidthHeightMipmapped(format, Scene.Width, Scene.Height, false);
        description.SetUsage(MTLTextureUsage.MTLTextureUsageRenderTarget);
        description.SetStorageMode(MTLStorageMode.MTLStorageModePrivate);
        _texture = _renderer.Device.NewTextureWithDescriptor(description);
    }

    /// <summary>Gets whether this computer can use it.</summary>
    [SupportedOSPlatformGuard("macos26.0")]
    public static bool IsSupported => OperatingSystem.IsMacOSVersionAtLeast(26) && RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    public override string Name => GetName(_blendSpace, _blurQuality);

    public override bool IsLinear => _blendSpace == BlendSpace.Linear;

    public override SceneCanvas Canvas => _canvas;

    protected override GpuClock Clock => _clock;

    /// <summary>Gets the name of the renderer with these options.</summary>
    public static string GetName(BlendSpace blendSpace, BlurQuality blurQuality)
        => $"XenoAtom, Metal{(blendSpace == BlendSpace.Linear ? "" : ", sRGB numbers")}{(blurQuality == BlurQuality.Fast ? ", fast blur" : "")}";

    public override void Submit(Scene scene, SceneFrame frame)
    {
        using var pool = new AutoreleasePool();
        _canvas.Recorder.Clear();
        scene.Draw(_canvas, frame);
        var commands = _renderer.CommandQueue.CommandBuffer();
        _renderer.Render(commands, _texture, _canvas.Recorder, new RenderOptions { Background = Colors.White, BlendSpace = _blendSpace, BlurQuality = _blurQuality });
        Commit(commands);
    }

    public override void Submit(object picture, in Matrix3x2F64 matrix)
    {
        using var pool = new AutoreleasePool();
        var commands = _renderer.CommandQueue.CommandBuffer();
        _renderer.Render(commands, _texture, (Picture)picture, new RenderOptions { Background = Colors.White, Transform = matrix, BlendSpace = _blendSpace, BlurQuality = _blurQuality });
        Commit(commands);
    }

    public override void Wait()
    {
        if (_last.Handle != 0)
        {
            _last.WaitUntilCompleted();
        }
    }

    public override unsafe byte[] ReadPixels()
    {
        using var pool = new AutoreleasePool();
        var pixels = new byte[Scene.Width * Scene.Height * 4];
        var buffer = _renderer.Device.NewBufferWithLengthOptions((nuint)pixels.Length, MTLResourceOptions.MTLResourceStorageModeShared);
        var commands = _renderer.CommandQueue.CommandBuffer();
        var blit = commands.BlitCommandEncoder();
        blit.CopyFromTextureSourceSliceSourceLevelSourceOriginSourceSizeToBufferDestinationOffsetDestinationBytesPerRowDestinationBytesPerImage(
            _texture, 0, 0, default, new() { width = Scene.Width, height = Scene.Height, depth = 1 }, buffer, 0, Scene.Width * 4, (nuint)pixels.Length);
        blit.AsMTLCommandEncoderProtocol.EndEncoding();
        Commit(commands);
        Wait();
        new ReadOnlySpan<byte>((void*)buffer.Contents(), pixels.Length).CopyTo(pixels);
        objc_release(new(buffer.Handle));
        return pixels;
    }

    public override void Dispose()
    {
        Wait();
        objc_release(new(_last.Handle));
        objc_release(new(_texture.Handle));
        _clock.Dispose();
        _renderer.Dispose();
    }

    private void Commit(MTLCommandBufferProtocol commands)
    {
        commands.Commit();
        objc_retain(new(commands.Handle));
        objc_release(new(_last.Handle));
        _last = commands;
    }
}
