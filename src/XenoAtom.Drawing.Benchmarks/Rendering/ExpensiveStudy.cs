// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Draws the <see cref="ExpensivePictures"/>, each in a process of its own with a limit for its time and its memory. A picture begins small and grows until a
/// frame takes too long. So no frame stops the GPU for others, and the time of the whole picture is computed from the last frames.
/// </summary>
internal static class ExpensiveStudy
{
    private const double MaxFrameSeconds = 0.5;

    // The next frame can take four times as long, and other programs cannot draw meanwhile.
    private const double MaxGpuSeconds = 0.25;
    private const long MaxManagedBytes = 12L << 30;

    private static readonly TimeSpan s_maxTime = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_maxTimeOfFull = TimeSpan.FromSeconds(10);
    private static readonly Size32 s_size = new(1920, 1080);

    /// <summary>Runs the study.</summary>
    /// <param name="arguments">
    /// The renderers, <c>gpu</c>, <c>cpu</c> or <c>cpu1</c> with one thread, then names of pictures. Without names, all of them, or with <c>--part 1/4</c> a quarter.
    /// With <c>--full</c> before all others, a picture does not grow: it is drawn once with all it has, for 10 seconds at most.
    /// </param>
    public static void Run(string[] arguments)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (arguments is ["--one" or "--one-full", var renderer, var name])
        {
            Measure(renderer, ExpensivePictures.Find(name) ?? throw new ArgumentException($"There is no picture '{name}'."), arguments[0] == "--one-full");
            return;
        }
        var isFull = arguments is ["--full", ..];
        arguments = isFull ? arguments[1..] : arguments;
        string[] renderers = [.. arguments.TakeWhile(argument => argument is "gpu" or "cpu" or "cpu1")];
        var names = arguments.Skip(renderers.Length).ToArray();
        if (names is ["--part", var part])
        {
            var (index, count) = (int.Parse(part[..part.IndexOf('/')]), int.Parse(part[(part.IndexOf('/') + 1)..]));
            names = [.. ExpensivePictures.All.Where((_, i) => i % count == index - 1).Select(picture => picture.Name)];
        }
        Console.WriteLine("| Picture | Renderer | Count | Recording in ms | First frame | Second frame | GPU | Managed MB | Process MB | Omitted by | Reduced by |");
        Console.WriteLine("|:--|:--|--:|--:|--:|--:|--:|--:|--:|:--|:--|");
        foreach (var picture in names.Length == 0 ? ExpensivePictures.All.Select(picture => picture.Name) : names)
        {
            foreach (var one in renderers.Length == 0 ? ["gpu", "cpu"] : renderers)
            {
                Start(one, picture, isFull);
            }
        }
    }

    private static void Start(string renderer, string picture, bool isFull)
    {
        var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(info.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            info.ArgumentList.Add(typeof(ExpensiveStudy).Assembly.Location);
        }
        foreach (var argument in (string[])["expensive", isFull ? "--one-full" : "--one", renderer, picture])
        {
            info.ArgumentList.Add(argument);
        }
        info.Environment["DOTNET_GCHeapHardLimit"] = MaxManagedBytes.ToString("X", CultureInfo.InvariantCulture);
        using var process = Process.Start(info)!;
        if (!process.WaitForExit(s_maxTime))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            Console.WriteLine($"| {picture} | {renderer} | | | not done after {s_maxTime.TotalSeconds} s | | | | | | |");
        }
        else if (process.ExitCode != 0)
        {
            Console.WriteLine($"| {picture} | {renderer} | | | ended with the code {process.ExitCode} | | | | | | |");
        }
    }

    private static void Measure(string renderer, ExpensivePicture expensive, bool isFull)
    {
        using IRenderer target = renderer == "gpu" ? new GpuRenderer() : new PixelRenderer(renderer == "cpu1" ? 1 : Environment.ProcessorCount);
        var warm = expensive.Create(expensive.FirstCount, s_size);
        for (var i = 0; i < 3; i++)
        {
            target.Draw(warm);
        }
        for (var count = isFull ? expensive.Count : expensive.FirstCount; ;)
        {
            var start = Stopwatch.GetTimestamp();
            Picture picture;
            Frame first, second;
            try
            {
                picture = expensive.Create(count, s_size);
                var recording = Stopwatch.GetElapsedTime(start);
                using var end = isFull ? new Timer(_ => Stop(renderer, expensive), null, s_maxTimeOfFull, Timeout.InfiniteTimeSpan) : null;
                first = target.Draw(picture);
                second = isFull ? first : target.Draw(picture);
                var info = GC.GetGCMemoryInfo(GCKind.Any);
                Console.WriteLine(
                    $"| {expensive.Name} | {renderer} | {count} | {recording.TotalMilliseconds:F1} | {first.Milliseconds:F2} | {second.Milliseconds:F2} | {first.GpuMilliseconds:F2} "
                    + $"| {GC.GetTotalMemory(false) >> 20} | {Environment.WorkingSet >> 20} | {first.Result.OmittedBy} | {first.Result.ReducedBy} |");
            }
            catch (Exception exception) when (exception is OutOfMemoryException or OverflowException or GraphicsException or InvalidOperationException)
            {
                Console.WriteLine($"| {expensive.Name} | {renderer} | {count} | | {exception.GetType().Name}: {exception.Message.ReplaceLineEndings(" ")} | | | | | | |");
                return;
            }
            var next = expensive.GetNextCount(count);
            if (next == count)
            {
                return;
            }
            if (Math.Max(first.Milliseconds, second.Milliseconds) > MaxFrameSeconds * 1000 || first.GpuMilliseconds > MaxGpuSeconds * 1000)
            {
                var ratio = expensive.GetRatio(count, expensive.Count);
                Console.WriteLine($"| {expensive.Name} | {renderer} | {expensive.Count} | | ≈ {first.Milliseconds * ratio / 1000:G3} s if nothing stops it | | ≈ {first.GpuMilliseconds * ratio / 1000:G3} s | | | | |");
                return;
            }
            count = next;
        }
    }

    private static void Stop(string renderer, ExpensivePicture expensive)
    {
        Console.WriteLine($"| {expensive.Name} | {renderer} | {expensive.Count} | | not done after {s_maxTimeOfFull.TotalSeconds} s | | | {GC.GetTotalMemory(false) >> 20} | {Environment.WorkingSet >> 20} | | |");
        Environment.Exit(0);
    }

    private readonly record struct Frame(double Milliseconds, double GpuMilliseconds, RenderResult Result);

    private interface IRenderer : IDisposable
    {
        Frame Draw(Picture picture);
    }

    private sealed class PixelRenderer(int threads) : IRenderer
    {
        private readonly BitmapRenderer _renderer = new() { MaxThreads = threads };
        private readonly WritableBitmap _target = new(s_size, BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque);

        public Frame Draw(Picture picture)
        {
            var start = Stopwatch.GetTimestamp();
            var result = _renderer.Render(_target, picture, new RenderOptions { Background = Colors.White });
            return new(Stopwatch.GetElapsedTime(start).TotalMilliseconds, 0, result);
        }

        public void Dispose()
        {
        }
    }

    private sealed class GpuRenderer : IRenderer
    {
        private readonly GraphicsManager _manager = GraphicsManager.Create();
        private readonly GraphicsDevice _device;
        private readonly VulkanRenderer _renderer;
        private readonly Texture _texture;
        private readonly Texture _depth;
        private readonly Framebuffer _framebuffer;
        private readonly CommandBuffer _commands;
        private readonly TimestampQueryPool _queries;

        public GpuRenderer()
        {
            _device = GpuChoice.GetAdapter(_manager).CreateDevice();
            _renderer = new(_device);
            var description = TextureDescription.Texture2D((uint)s_size.Width, (uint)s_size.Height, 1, 1, PixelFormat.B8_G8_R8_A8_UNorm_SRgb, TextureUsage.RenderTarget);
            _texture = _device.CreateTexture(description);
            _depth = _device.CreateTexture(description with { Format = PixelFormat.R32_Float, Usage = TextureUsage.DepthStencil });
            _framebuffer = _device.CreateFramebuffer(new FramebufferDescription(_depth, _texture));
            _commands = _device.CreateCommandBuffer();
            _queries = _device.CreateTimestampQueryPool(2);
        }

        public Frame Draw(Picture picture)
        {
            var start = Stopwatch.GetTimestamp();
            _commands.Begin(CommandBufferBeginFlags.OneTime);
            _commands.WriteTimestamp(_queries, 0, GraphicsPipelineStage.TopOfPipe);
            var result = _renderer.Render(_commands, _framebuffer, picture, new RenderOptions { Background = Colors.White });
            _commands.WriteTimestamp(_queries, 1, GraphicsPipelineStage.BottomOfPipe);
            _commands.End();
            var time = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            _device.Submit(_commands).Wait();
            var gpuTime = _queries.TryGetTimestamp(0, out var from) && _queries.TryGetTimestamp(1, out var to) ? (to - from).TotalMilliseconds : double.NaN;
            return new(time, gpuTime, result);
        }

        public void Dispose()
        {
            _device.WaitForIdle();
            _commands.Dispose();
            _queries.Dispose();
            _renderer.Dispose();
            _framebuffer.Dispose();
            _depth.Dispose();
            _texture.Dispose();
            _device.Dispose();
            _manager.Dispose();
        }
    }
}
