// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Draws the <see cref="ExpensivePictures"/>, each in a process of its own with a limit for its time and its memory. They are drawn with the limit that the docs
/// suggest for a page of a stranger, so the report says how long such a page can take on this computer, and what a unit of work costs.
/// </summary>
internal static class ExpensiveStudy
{
    private const double MaxFrameSeconds = 0.5;

    // The next frame can take four times as long, and other programs cannot draw meanwhile.
    private const double MaxGpuSeconds = 0.25;
    private const long MaxManagedBytes = 12L << 30;

    // As in the docs: the window can be filled 4000 times.
    private const long LimitPerPixel = 4000;

    // The first frame of a picture has this part of the limit. If a price is wrong, this one tells it, and no frame blocks the screen.
    private const int FirstPart = 16;

    private static readonly TimeSpan s_maxTimeOfRun = TimeSpan.FromMinutes(9); // The last picture can take a little more
    private static readonly TimeSpan s_maxTime = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_maxTimeOfFull = TimeSpan.FromSeconds(10);
    private static readonly Size32 s_size = new(1920, 1080);

    // A photo for a bright screen then needs its gain map. Nothing else changes with it.
    private static readonly RenderOptions s_options = new() { Background = Colors.White, Output = new() { Headroom = 1 } };

    private enum Mode
    {
        /// <summary>All that a picture has, with a limit.</summary>
        Limited,

        /// <summary>All that a picture has, without a limit, for some seconds.</summary>
        Full,

        /// <summary>More and more of the picture without a limit, until a frame takes too long. The time of the whole picture is computed from the last frames.</summary>
        Grow,
    }

    /// <summary>Runs the study.</summary>
    /// <param name="arguments">
    /// The renderers, <c>gpu</c>, <c>cpu</c> or <c>cpu1</c> with one thread, then names of pictures. Without names, all of them, or with <c>--part 1/4</c> a quarter.
    /// With <c>--full</c> before all others, a picture has no limit and is drawn once, for 10 seconds at most. With <c>--grow</c>, it has no limit either and begins
    /// small.
    /// </param>
    public static void Run(string[] arguments)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (arguments is ["--one", var modeOfOne, var renderer, var name])
        {
            var expensive = ExpensivePictures.Find(name) ?? throw new ArgumentException($"There is no picture '{name}'.");
            using IRenderer target = renderer == "gpu" ? new GpuRenderer() : new PixelRenderer(renderer == "cpu1" ? 1 : Environment.ProcessorCount);
            var mode = Enum.Parse<Mode>(modeOfOne);
            if (mode == Mode.Limited)
            {
                MeasureLimited(target, renderer, expensive);
            }
            else
            {
                Measure(target, renderer, expensive, mode == Mode.Full);
            }
            return;
        }
        var modeOfAll = arguments switch { ["--full", ..] => Mode.Full, ["--grow", ..] => Mode.Grow, _ => Mode.Limited };
        arguments = modeOfAll == Mode.Limited ? arguments : arguments[1..];
        string[] renderers = [.. arguments.TakeWhile(argument => argument is "gpu" or "cpu" or "cpu1")];
        renderers = renderers.Length == 0 ? ["gpu", "cpu", "cpu1"] : renderers;
        var names = arguments.Skip(renderers.Length).ToArray();
        if (names is ["--part", var part])
        {
            var (index, count) = (int.Parse(part[..part.IndexOf('/')]), int.Parse(part[(part.IndexOf('/') + 1)..]));
            names = [.. ExpensivePictures.All.Where((_, i) => i % count == index - 1).Select(picture => picture.Name)];
        }
        names = names.Length == 0 ? [.. ExpensivePictures.All.Select(picture => picture.Name)] : names;
        if (modeOfAll == Mode.Limited)
        {
            RunLimited(renderers, names);
            return;
        }
        Console.WriteLine("| Picture | Renderer | Count | Recording in ms | First frame | Second frame | GPU | Managed MB | Process MB | Omitted by | Reduced by |");
        Console.WriteLine("|:--|:--|--:|--:|--:|--:|--:|--:|--:|:--|:--|");
        foreach (var picture in names)
        {
            foreach (var one in renderers)
            {
                Start(one, picture, modeOfAll, s_maxTime);
            }
        }
    }

    private static void RunLimited(string[] renderers, string[] names)
    {
        var limit = LimitPerPixel * s_size.Width * s_size.Height;
        Console.WriteLine($"Pictures that are made to be slow, {s_size.Width} x {s_size.Height}, each drawn with {nameof(PictureRecorder)}.{nameof(PictureRecorder.Draw)}(picture, transform, maxWork: {LimitPerPixel} x the pixels = {limit / 1e9:F1} G units).");
        Console.WriteLine($"{RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, {Environment.ProcessorCount} threads, {RuntimeInformation.FrameworkDescription}. gpu: Vulkan, cpu: no GPU and all threads, cpu1: no GPU and one thread.");
        Console.WriteLine();
        Console.WriteLine("| Picture | Things | Renderer | First frame in ms | of it on the GPU | Second frame | ms for 1 G units | Managed MB | Process MB | Left out because of | Less quality because of |");
        Console.WriteLine("|:--|--:|:--|--:|--:|--:|--:|--:|--:|:--|:--|");
        var start = Stopwatch.GetTimestamp();
        var lines = new List<(string Renderer, string Picture, double Time, double TimeOfUnits)>();
        var skipped = new List<string>();
        foreach (var picture in names)
        {
            foreach (var one in renderers)
            {
                var left = s_maxTimeOfRun - Stopwatch.GetElapsedTime(start);
                if (left <= TimeSpan.Zero)
                {
                    skipped.Add($"{picture} ({one})");
                    continue;
                }
                var line = Start(one, picture, Mode.Limited, s_maxTime);
                var cells = line.Split('|', StringSplitOptions.TrimEntries);
                var time = cells.Length > 7 && double.TryParse(cells[4], out var first) && double.TryParse(cells[6], out var second) ? Math.Max(first, second) : double.PositiveInfinity;
                lines.Add((one, picture, time, cells.Length > 7 && double.TryParse(cells[7], out var units) ? units : double.PositiveInfinity));
            }
        }
        Console.WriteLine();
        foreach (var group in lines.GroupBy(line => line.Renderer))
        {
            var (byTime, byUnits) = (group.OrderByDescending(line => line.Time).ToArray(), group.OrderBy(line => line.TimeOfUnits).ToArray());
            Console.WriteLine($"{group.Key}: the slowest frame takes {byTime[0].Time:F0} ms ({string.Join(", ", byTime.Take(3).Select(line => $"{line.Picture} {line.Time:F0}"))}). 1 G units take {byUnits[byUnits.Length / 2].TimeOfUnits:F1} ms in the middle, and {byUnits[^1].TimeOfUnits:F1} at most.");
        }
        Console.WriteLine(skipped.Count == 0 ? $"All of them ran, in {Stopwatch.GetElapsedTime(start).TotalSeconds:F0} s." : $"Not run after {s_maxTimeOfRun.TotalMinutes} minutes: {string.Join(", ", skipped)}.");
    }

    // Runs one picture in its own process, and returns the last line that it has written.
    private static string Start(string renderer, string picture, Mode mode, TimeSpan maxTime)
    {
        var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, RedirectStandardOutput = true };
        if (Path.GetFileNameWithoutExtension(info.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            info.ArgumentList.Add(typeof(ExpensiveStudy).Assembly.Location);
        }
        foreach (var argument in (string[])["expensive", "--one", mode.ToString(), renderer, picture])
        {
            info.ArgumentList.Add(argument);
        }
        info.Environment["DOTNET_GCHeapHardLimit"] = MaxManagedBytes.ToString("X", CultureInfo.InvariantCulture);
        var last = "";
        using var process = Process.Start(info)!;
        process.OutputDataReceived += (_, line) =>
        {
            if (line.Data is { Length: > 0 } text)
            {
                Console.WriteLine(text);
                last = text;
            }
        };
        process.BeginOutputReadLine();
        if (!process.WaitForExit(maxTime))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            Write($"not done after {maxTime.TotalSeconds} s");
        }
        else
        {
            process.WaitForExit(); // Until all lines are there
            if (process.ExitCode != 0)
            {
                Write($"ended with the code {process.ExitCode}");
            }
        }
        return last;

        void Write(string message)
        {
            last = mode == Mode.Limited ? $"| {picture} | | {renderer} | {message} | | | | | | | |" : $"| {picture} | {renderer} | | | {message} | | | | | | |";
            Console.WriteLine(last);
        }
    }

    private static void MeasureLimited(IRenderer target, string renderer, ExpensivePicture expensive)
    {
        WarmUp(target, expensive);
        var limit = LimitPerPixel * s_size.Width * s_size.Height;
        try
        {
            var picture = expensive.Create(expensive.Count, s_size);
            var small = target.Draw(Limit(picture, limit / FirstPart));
            if (small.Total * FirstPart > s_maxTime.TotalMilliseconds / 2)
            {
                Console.WriteLine($"| {expensive.Name} | {expensive.Count} | {renderer} | {small.Total:F0} with 1/{FirstPart} of the limit | | | | | | {small.Result.OmittedBy} | {small.Result.ReducedBy} |");
                return;
            }

            // Its lists have the size of the smaller frame, and it finds what the picture costs again.
            picture = expensive.Create(expensive.Count, s_size);
            var limited = Limit(picture, limit);
            var (first, second) = (target.Draw(limited), target.Draw(limited));
            var units = (first.Result.OmittedBy & RenderLimitKinds.Work) != 0 ? limit : Math.Min(limit, PictureWork.Get(picture).Total.Total);
            Console.WriteLine(
                $"| {expensive.Name} | {expensive.Count} | {renderer} | {first.Total:F1} | {first.GpuMilliseconds:F1} | {second.Total:F1} | {Math.Max(first.Total, second.Total) / units * 1e9:F1} "
                + $"| {GC.GetTotalMemory(false) >> 20} | {Environment.WorkingSet >> 20} | {first.Result.OmittedBy} | {first.Result.ReducedBy} |");
        }
        catch (Exception exception) when (exception is OutOfMemoryException or OverflowException or GraphicsException or InvalidOperationException)
        {
            Console.WriteLine($"| {expensive.Name} | {expensive.Count} | {renderer} | {exception.GetType().Name}: {exception.Message.ReplaceLineEndings(" ")} | | | | | | | |");
        }

        static Picture Limit(Picture picture, long limit)
        {
            var recorder = new PictureRecorder();
            recorder.Draw(picture, Matrix3x2F64.Identity, limit);
            return recorder.Finish();
        }
    }

    private static void WarmUp(IRenderer target, ExpensivePicture expensive)
    {
        var warm = expensive.Create(expensive.FirstCount, s_size);
        for (var i = 0; i < 3; i++)
        {
            target.Draw(warm);
        }
    }

    private static void Measure(IRenderer target, string renderer, ExpensivePicture expensive, bool isFull)
    {
        WarmUp(target, expensive);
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

    private readonly record struct Frame(double Milliseconds, double GpuMilliseconds, RenderResult Result)
    {
        public double Total => Milliseconds + GpuMilliseconds;
    }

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
            var result = _renderer.Render(_target, picture, s_options);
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
            var result = _renderer.Render(_commands, _framebuffer, picture, s_options);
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
