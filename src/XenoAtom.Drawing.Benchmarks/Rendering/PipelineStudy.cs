using System.Diagnostics;
using System.Globalization;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Measures what the creation of the pipelines costs: how long a frame of an animation takes when it is the first one with a gradient, an image or
/// a clip by a path, and how long a renderer lives that draws one small picture.
/// </summary>
internal static class PipelineStudy
{
    private const int Size = 512;
    private const double FrameTime = 1000.0 / 120;
    private const double Delay = 100;

    private static readonly (string Name, Action<PictureRecorder> Draw)[] s_contents =
    [
        ("nothing new", static _ => { }),
        ("gradient", static recorder => recorder.FillRect(new(0, 0, 100, 100), new LinearGradient(default, new(100, 0), Colors.Red, Colors.Blue))),
        ("image", DrawImage),
        ("clip by a path", DrawInClip),
        ("all three", static recorder =>
        {
            DrawImage(recorder);
            DrawInClip(recorder);
        }),
    ];

    public static void Run(ReadOnlySpan<string> arguments)
    {
        // A device has a cache for its pipelines, so each round has a new one.
        var rounds = arguments is ["--quick"] ? 1 : 12;

        using var manager = GraphicsManager.Create();
        var adapter = GpuChoice.GetAdapter(manager);
        if (arguments is ["--once", var onlyName])
        {
            using var device = adapter.CreateDevice();
            var (first, changed, longest) = Animate(device, s_contents.First(content => content.Name == onlyName).Draw);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"| {onlyName} | {first:0.0} | {changed:0.0} | {longest:0.0} |"));
            return;
        }
        Console.WriteLine($"{adapter.DeviceName}, {rounds} rounds, each with a new device: median (range) in ms");
        Console.WriteLine();
        Console.WriteLine($"| {Delay} ms after the first frame | First frame | That frame | Longest frame after the first one |");
        Console.WriteLine("|---|--:|--:|--:|");
        foreach (var (name, draw) in s_contents)
        {
            var (first, changed, longest) = (new double[rounds], new double[rounds], new double[rounds]);
            for (var round = -1; round < rounds; round++)
            {
                // The first round is for the JIT
                var i = Math.Max(round, 0);
                using var device = adapter.CreateDevice();
                (first[i], changed[i], longest[i]) = Animate(device, draw);
            }
            Console.WriteLine($"| {name} | {Format(first)} | {Format(changed)} | {Format(longest)} |");
        }

        Console.WriteLine();
        Console.WriteLine("| One small picture, from the new renderer to the end of its Dispose | Until it is drawn | With Dispose |");
        Console.WriteLine("|---|--:|--:|");
        foreach (var (name, draw) in s_contents)
        {
            foreach (var hasNewDevice in (ReadOnlySpan<bool>)[true, false])
            {
                var (drawn, all) = (new double[rounds], new double[rounds]);
                using var sharedDevice = adapter.CreateDevice();
                for (var round = -1; round < rounds; round++)
                {
                    var i = Math.Max(round, 0);
                    using var newDevice = hasNewDevice ? adapter.CreateDevice() : null;
                    (drawn[i], all[i]) = DrawOnce(newDevice ?? sharedDevice, draw);
                }
                Console.WriteLine($"| {(name == s_contents[0].Name ? "only colors" : name)}, {(hasNewDevice ? "new device" : "same device")} | {Format(drawn)} | {Format(all)} |");
            }
        }
    }

    // Draws frames at a constant rate. One of them is the first one with something new.
    private static (double First, double Changed, double Longest) Animate(GraphicsDevice device, Action<PictureRecorder> draw)
    {
        using var target = new Target(device);
        using var renderer = new VulkanRenderer(device);
        var recorder = new PictureRecorder();
        var first = DrawFrame(0, hasChanged: false);
        var (changed, longest) = (0.0, 0.0);
        var clock = Stopwatch.StartNew();
        for (var frame = 1; frame * FrameTime < 3 * Delay; frame++)
        {
            while (clock.Elapsed.TotalMilliseconds < frame * FrameTime)
            {
                Thread.Sleep(1);
            }
            var hasChanged = frame * FrameTime >= Delay;
            var time = DrawFrame(frame, hasChanged);
            if (hasChanged && changed == 0)
            {
                changed = time;
            }
            longest = Math.Max(longest, time);
        }
        return (first, changed, longest);

        double DrawFrame(int frame, bool hasChanged)
        {
            var start = Stopwatch.GetTimestamp();
            recorder.Clear();
            recorder.FillRect(new(frame, 0, frame + 100, 100), Colors.Green);
            recorder.FillEllipse(new(200, frame, 300, frame + 100), Colors.Orange);
            if (hasChanged)
            {
                draw(recorder);
            }
            target.Draw(renderer, recorder);
            return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
    }

    private static (double Drawn, double All) DrawOnce(GraphicsDevice device, Action<PictureRecorder> draw)
    {
        using var target = new Target(device);
        var recorder = new PictureRecorder();
        recorder.FillEllipse(new(0, 0, 64, 64), Colors.Orange);
        draw(recorder);
        var start = Stopwatch.GetTimestamp();
        var renderer = new VulkanRenderer(device);
        target.Draw(renderer, recorder);
        var drawn = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        renderer.Dispose();
        return (drawn, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }

    private static void DrawImage(PictureRecorder recorder)
    {
        var bitmap = Bitmap.Create(new(16, 16), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(99));
        recorder.DrawImage(bitmap, new(0, 0, 100, 100));
    }

    private static void DrawInClip(PictureRecorder recorder)
    {
        using var clip = recorder.Clip(new PathBuilder().MoveTo(new(0, 0)).LineTo(new(90, 20)).LineTo(new(30, 80)).Close().Build());
        recorder.FillRect(new(0, 0, 100, 100), Colors.Purple);
    }

    private static string Format(double[] values)
    {
        Array.Sort(values);
        return string.Create(CultureInfo.InvariantCulture, $"{values[values.Length / 2]:0.0} ({values[0]:0.0}-{values[^1]:0.0})");
    }

    private sealed class Target : IDisposable
    {
        private readonly GraphicsDevice _device;
        private readonly Texture _texture;
        private readonly Texture _depth;
        private readonly Framebuffer _framebuffer;
        private readonly CommandBuffer _commands;

        public Target(GraphicsDevice device)
        {
            _device = device;
            var description = TextureDescription.Texture2D(Size, Size, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget);
            _texture = device.CreateTexture(description);
            _depth = device.CreateTexture(description with { Format = PixelFormat.D32_Float_S8_UInt, Usage = TextureUsage.DepthStencil });
            _framebuffer = device.CreateFramebuffer(new FramebufferDescription(_depth, _texture));
            _commands = device.CreateCommandBuffer();
        }

        public void Draw(VulkanRenderer renderer, PictureRecorder recorder)
        {
            _commands.Begin(CommandBufferBeginFlags.OneTime);
            _commands.SetFramebuffer(_framebuffer);
            _commands.ClearColorTarget(0, RgbaFloat.White);
            renderer.Render(_commands, _framebuffer, recorder, RenderOptions.Default);
            _commands.End();
            _device.Submit(_commands).Wait();
        }

        public void Dispose()
        {
            _commands.Dispose();
            _framebuffer.Dispose();
            _depth.Dispose();
            _texture.Dispose();
        }
    }
}
