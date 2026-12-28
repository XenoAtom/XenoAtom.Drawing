using SkiaSharp;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Skia on the GPU.</summary>
internal sealed class SkiaSceneRenderer : SceneRenderer
{
    private const int CacheSize = 256 << 20;

    private static readonly SKImageInfo s_info = new(Scene.Width, Scene.Height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());

    private readonly SkiaCanvas _canvas;
    private readonly int _samples;
    private readonly SkiaGpu _gpu;
    private readonly GRContext? _ganesh;
    private readonly SKGraphiteContext? _graphite;
    private readonly SKGraphiteRecorder? _recorder;
    private readonly SKSurface? _surface;

    /// <summary>Creates a renderer.</summary>
    /// <param name="device">The device of our renderer.</param>
    /// <param name="samples">0 for Ganesh, and otherwise the samples of a pixel with Graphite: 4, or 1 to get the edges from an atlas that the CPU fills.</param>
    /// <exception cref="InvalidOperationException">Skia refuses the device.</exception>
    public SkiaSceneRenderer(GraphicsDevice device, int samples)
    {
        _samples = samples;
        _canvas = new(CreateImage);
        _gpu = SkiaGpu.Create(device);
        try
        {
            if (samples == 0)
            {
                _ganesh = _gpu.CreateGanesh() ?? throw new InvalidOperationException("Skia makes no context for this device.");
                _surface = SKSurface.Create(_ganesh, true, s_info);
            }
            else
            {
                _graphite = _gpu.CreateGraphite(new SKGraphiteContextOptions { InternalMultisampleCount = samples, GpuBudgetInBytes = CacheSize })
                            ?? throw new InvalidOperationException("Skia makes no context for this device.");
                _recorder = _graphite.CreateRecorder(CacheSize);
                _surface = SKSurface.Create(_recorder, s_info);
            }
            if (_surface is null)
            {
                throw new InvalidOperationException($"Skia makes no target of {Scene.Width} x {Scene.Height} pixels.");
            }
        }
        catch
        {
            Free();
            throw;
        }
    }

    public override string Name => GetName(_samples);

    public override SkiaCanvas Canvas => _canvas;

    protected override GpuClock Clock => _gpu.Clock;

    /// <summary>Gets the name of the renderer with this number of samples.</summary>
    public static string GetName(int samples) => samples switch
    {
        0 => "Skia Ganesh",
        1 => "Skia Graphite, exact edges",
        _ => $"Skia Graphite, {samples} samples",
    };

    // With all its smaller copies. Skia has its images on the GPU before the first frame that shows them, and ours copies them in this frame.
    private SKImage CreateImage(SKImage image) => _ganesh is not null ? image.ToTextureImage(_ganesh, mipmapped: true) : image.ToTextureImage(_recorder!, mipmapped: true);

    public override void Submit(Scene scene, SceneFrame frame)
    {
        _canvas.Begin(_surface!.Canvas, Matrix3x2F64.Identity);
        _surface.Canvas.Clear(SKColors.White);
        scene.Draw(_canvas, frame);
        End();
    }

    public override void Submit(object picture, in Matrix3x2F64 matrix)
    {
        _canvas.Begin(_surface!.Canvas, Matrix3x2F64.Identity);
        _surface.Canvas.Clear(SKColors.White);
        _canvas.Draw(picture, matrix);
        End();
    }

    public override void Wait()
    {
        _ganesh?.Submit(true);
        _graphite?.Submit(new SKGraphiteSubmitInfo { Sync = true });
    }

    public override unsafe byte[] ReadPixels()
    {
        var pixels = new byte[s_info.BytesSize];
        if (_ganesh is not null)
        {
            fixed (byte* data = pixels)
            {
                if (!_surface!.ReadPixels(s_info, (nint)data, s_info.RowBytes, 0, 0)) throw new InvalidOperationException("Ganesh could not read the target pixels.");
            }
        }
        else
        {
            _graphite!.RequestReadPixels(_surface!, s_info, new SKRectI(0, 0, Scene.Width, Scene.Height), result =>
            {
                var rowBytes = (int)result.GetPlaneRowBytes(0);
                for (var y = 0; y < Scene.Height; y++)
                {
                    result.GetPlaneData(0).Slice(y * rowBytes, s_info.RowBytes).CopyTo(pixels.AsSpan(y * s_info.RowBytes));
                }
            });
            Wait();
            _graphite.CheckAsyncWorkCompletion();
        }
        return pixels;
    }

    public override void Dispose()
    {
        Wait();
        Free();
    }

    // Everything before the context that it belongs to
    private void Free()
    {
        _canvas.Dispose();
        _surface?.Dispose();
        _recorder?.Dispose();
        _graphite?.Dispose();
        _ganesh?.Dispose();
        _gpu.Dispose();
    }

    private void End()
    {
        if (_ganesh is not null)
        {
            _ganesh.Flush(true, false);
            return;
        }
        using var recording = _recorder!.Snap();
        if (_graphite!.InsertRecording(recording) != SKGraphiteInsertStatus.Success)
        {
            throw new InvalidOperationException("Graphite cannot draw the frame.");
        }
        _graphite.Submit(new SKGraphiteSubmitInfo());
    }
}
