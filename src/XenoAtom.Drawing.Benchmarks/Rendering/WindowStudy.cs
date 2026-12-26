using System.Diagnostics;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Measures two windows. One shows a document that somebody reads, and the other one plays a video. A renderer counts its frames to find out what is old. So with
/// one renderer for both, the document gets old while the video plays, and its next frame has to make its tiles again. This says how long that frame takes.
/// </summary>
internal static class WindowStudy
{
    // More than twice the time that tiles are kept without a use.
    private const int VideoFrames = 250;
    private const int Rounds = 9;

    private static readonly Size32 s_videoSize = new(1280, 720);

    // The last one shows what the document takes when nothing gets old. A document without a video before it is no measure for this: the icons then took twice as
    // long, probably because the clock of the GPU is lower.
    private static readonly (string Name, bool HasArea, bool HasOwnRenderer)[] s_cases =
    [
        ("one renderer, whole frames of the video", false, false),
        ("one renderer, only the area of the video", true, false),
        ("two renderers", false, true),
    ];

    public static void Run(ReadOnlySpan<string> names)
    {
        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine($"{device.Adapter.DeviceName}, {Rounds} rounds: median (range) in ms for the first frame of the document after {VideoFrames} frames of a video");
        Console.WriteLine();
        Console.WriteLine("| Document | Windows | Processor | Until the GPU is done |");
        Console.WriteLine("|---|---|--:|--:|");
        foreach (var scene in Scene.CreateAll())
        {
            if (names.IsEmpty ? scene is DashboardScene or IconScene or MapScene or EditorScene or PageScene : names.Contains(scene.Name))
            {
                foreach (var (name, hasArea, hasOwnRenderer) in s_cases)
                {
                    var (processor, all) = Measure(device, scene, hasArea, hasOwnRenderer);
                    Console.WriteLine($"| {scene.Name} | {name} | {processor.ToString("0.00")} | {all.ToString("0.00")} |");
                }
            }
        }
    }

    private static (Spread Processor, Spread All) Measure(GraphicsDevice device, Scene scene, bool hasArea, bool hasOwnRenderer)
    {
        using var document = new Window(device, new(Scene.Width, Scene.Height));
        using var player = new Window(device, s_videoSize);
        using var renderer = new VulkanRenderer(device);
        using var secondRenderer = hasOwnRenderer ? new VulkanRenderer(device) : null;
        var canvas = new RecorderCanvas();
        scene.Load(canvas);
        canvas.Recorder.Clear();
        scene.Draw(canvas, default);
        var video = new Video();
        var white = new RenderOptions { Background = Colors.White };
        PixelArea videoArea = Video.Place;

        List<double> processor = [], all = [];
        for (var round = -1; round < Rounds; round++)
        {
            for (var i = 0; i < 3; i++)
            {
                document.Draw(renderer, canvas.Recorder, white); // Until all is in the atlas
            }
            for (var i = 0; i < VideoFrames; i++)
            {
                player.Draw(secondRenderer ?? renderer, video.RecordNextFrame(), hasArea && (round >= 0 || i > 0) ? white with { Area = videoArea } : white);
            }
            var (time, timeWithGpu) = document.Draw(renderer, canvas.Recorder, white);
            if (round >= 0) // The first round is for the JIT
            {
                processor.Add(time);
                all.Add(timeWithGpu);
            }
        }
        return (Spread.Of(processor), Spread.Of(all));
    }

    /// <summary>A window with a video and some controls below it.</summary>
    private sealed class Video
    {
        private readonly WritableBitmap _bitmap = new(new(s_videoSize.Width, s_videoSize.Height - 80), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        private readonly byte[] _pixels = new byte[s_videoSize.Width * (s_videoSize.Height - 80) * 4];
        private readonly PictureRecorder _recorder = new();
        private int _frame;

        public static Rect32 Place { get; } = new(0, 0, s_videoSize.Width, s_videoSize.Height - 80);

        public PictureRecorder RecordNextFrame()
        {
            _pixels.AsSpan().Fill((byte)++_frame);
            _bitmap.Write(Place, _pixels, _bitmap.Stride);
            _recorder.Clear();
            _recorder.DrawImage(_bitmap, (RectF64)Place);
            _recorder.FillRoundedRect(new RoundedRectF64(new RectF64(20, 670, 1260, 676), 3), Colors.LightGray);
            _recorder.FillEllipse(new RectF64(300, 664, 318, 682), Colors.DodgerBlue);
            return _recorder;
        }
    }

    private sealed class Window : IDisposable
    {
        private readonly GraphicsDevice _device;
        private readonly Texture _texture;
        private readonly Texture _depth;
        private readonly Framebuffer _framebuffer;
        private readonly CommandBuffer _commands;

        public Window(GraphicsDevice device, Size32 size)
        {
            _device = device;
            var description = TextureDescription.Texture2D((uint)size.Width, (uint)size.Height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget);
            _texture = device.CreateTexture(description);
            _depth = device.CreateTexture(description with { Format = PixelFormat.D32_Float_S8_UInt, Usage = TextureUsage.DepthStencil });
            _framebuffer = device.CreateFramebuffer(new FramebufferDescription(_depth, _texture));
            _commands = device.CreateCommandBuffer();
        }

        /// <summary>Draws a frame.</summary>
        /// <returns>The time until the commands are submitted, and until the GPU is done, in milliseconds.</returns>
        public (double Processor, double All) Draw(VulkanRenderer renderer, PictureRecorder recorder, in RenderOptions options)
        {
            var start = Stopwatch.GetTimestamp();
            _commands.Begin(CommandBufferBeginFlags.OneTime);
            renderer.Render(_commands, _framebuffer, recorder, options);
            _commands.End();
            var token = _device.Submit(_commands);
            var processor = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            token.Wait();
            return (processor, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        public void Dispose()
        {
            _device.WaitForIdle();
            _commands.Dispose();
            _framebuffer.Dispose();
            _depth.Dispose();
            _texture.Dispose();
        }
    }
}
