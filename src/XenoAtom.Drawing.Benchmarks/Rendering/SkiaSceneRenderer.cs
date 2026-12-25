using System.Runtime.InteropServices;
using SkiaSharp;
using XenoAtom.Drawing.Benchmarks.Scenes;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Skia on Metal, which is the only way in which SkiaSharp uses the GPU of a Mac.</summary>
internal sealed partial class SkiaSceneRenderer : SceneRenderer
{
    private const int CacheSize = 256 << 20;

    private static readonly SKImageInfo s_info = new(Scene.Width, Scene.Height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());

    private readonly SkiaCanvas _canvas = new();
    private readonly int _samples;
    private readonly nint _queue;
    private readonly GRContext? _ganesh;
    private readonly SKGraphiteContext? _graphite;
    private readonly SKGraphiteRecorder? _recorder;
    private readonly SKSurface _surface;

    /// <summary>Creates a renderer.</summary>
    /// <param name="samples">0 for Ganesh, and otherwise the samples of a pixel with Graphite: 4, or 1 to get the edges from an atlas that the CPU fills.</param>
    public SkiaSceneRenderer(int samples)
    {
        _samples = samples;
        var device = MTLCreateSystemDefaultDevice();
        _queue = SendMessage(device, RegisterName("newCommandQueue"));
        if (samples == 0)
        {
            _ganesh = GRContext.CreateMetal(new GRMtlBackendContext { DeviceHandle = device, QueueHandle = _queue });
            _surface = SKSurface.Create(_ganesh, true, s_info);
        }
        else
        {
            _graphite = SKGraphiteContext.CreateMetal(new SKGraphiteMtlBackendContext { MtlDevice = device, MtlQueue = _queue },
                new SKGraphiteContextOptions { InternalMultisampleCount = samples, GpuBudgetInBytes = CacheSize });
            _recorder = _graphite.CreateRecorder(CacheSize);
            _surface = SKSurface.Create(_recorder, s_info);
        }
    }

    /// <summary>Gets whether this computer has it.</summary>
    public static bool IsSupported => OperatingSystem.IsMacOS();

    public override string Name => _samples switch
    {
        0 => "Skia Ganesh",
        1 => "Skia Graphite, exact edges",
        _ => $"Skia Graphite, {_samples} samples",
    };

    public override SceneCanvas Canvas => _canvas;

    public override void Submit(Scene scene, SceneFrame frame)
    {
        _canvas.Begin(_surface.Canvas, Matrix3x2F64.Identity);
        _surface.Canvas.Clear(SKColors.White);
        scene.Draw(_canvas, frame);
        End();
    }

    public override void Submit(object picture, in Matrix3x2F64 matrix)
    {
        _canvas.Begin(_surface.Canvas, Matrix3x2F64.Identity);
        _surface.Canvas.Clear(SKColors.White);
        _canvas.Draw(picture, matrix);
        End();
    }

    public override void Wait()
    {
        _ganesh?.Submit(true);
        _graphite?.Submit(new SKGraphiteSubmitInfo { Sync = true });
    }

    // SkiaSharp does not tell the time of the GPU. So it is the time between two empty command buffers around the work of Skia. If the GPU
    // waits for the processor in between, this counts too.
    public override double MeasureGpuTime(object picture)
    {
        var before = CommitEmpty();
        Submit(picture, Matrix3x2F64.Identity);
        var after = CommitEmpty();
        SendMessage(after, RegisterName("waitUntilCompleted"));
        Wait();
        var time = GetNumber(after, RegisterName("GPUStartTime")) - GetNumber(before, RegisterName("GPUEndTime"));
        SendMessage(before, RegisterName("release"));
        SendMessage(after, RegisterName("release"));
        return time * 1000;

        nint CommitEmpty()
        {
            var commands = SendMessage(SendMessage(_queue, RegisterName("commandBuffer")), RegisterName("retain"));
            SendMessage(commands, RegisterName("commit"));
            return commands;
        }
    }

    public override void Save(string file)
    {
        var pixels = new byte[s_info.BytesSize];
        if (_ganesh is not null)
        {
            using var image = _surface.Snapshot();
            using var pixmap = image.PeekPixels();
            var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            image.ReadPixels(s_info, handle.AddrOfPinnedObject(), s_info.RowBytes, 0, 0);
            handle.Free();
        }
        else
        {
            _graphite!.RequestReadPixels(_surface, s_info, new SKRectI(0, 0, Scene.Width, Scene.Height), result =>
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
        Save(file, pixels);
    }

    /// <summary>Writes the pixels of a frame.</summary>
    public static void Save(string file, byte[] pixels)
    {
        using var image = SKImage.FromPixelCopy(s_info, pixels);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(file, data.ToArray());
    }

    public override void Dispose()
    {
        _surface.Dispose();
        _recorder?.Dispose();
        _graphite?.Dispose();
        _ganesh?.Dispose();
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

    [LibraryImport("/System/Library/Frameworks/Metal.framework/Metal")]
    private static partial nint MTLCreateSystemDefaultDevice();

    [LibraryImport("/usr/lib/libobjc.dylib", EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint RegisterName(string name);

    [LibraryImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static partial nint SendMessage(nint receiver, nint selector);

    [LibraryImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static partial double GetNumber(nint receiver, nint selector);
}
