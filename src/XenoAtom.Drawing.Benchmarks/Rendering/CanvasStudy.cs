// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// What a <see cref="DrawingSurface"/> costs in each blend space, with 8 and with 16 bits: a stroke on it, a frame that shows it, and pixels that are written
/// and read, as by a page with a canvas. With a GPU, and without one on one thread.
/// </summary>
internal static class CanvasStudy
{
    private const int Samples = 41;

    // A stroke and a frame are for the large size, and the pixels to write and read for the small one.
    private static readonly Size32 s_size = new(3840, 2160);
    private static readonly Rect32 s_part = new(0, 0, 1920, 1080);

    public static void Run()
    {
        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine(ClockCheck.Run(device, isQuick: false).Summary);
        Console.WriteLine($"{device.Adapter.DeviceName}, a canvas of {s_size.Width} x {s_size.Height}, and {s_part.Width} x {s_part.Height} straight pixels: median (range) in ms");
        Console.WriteLine();
        Console.WriteLine("| Canvas | Renderer | Stroke | Show | Write | Read |");
        Console.WriteLine("|---|---|--:|--:|--:|--:|");
        var stroke = CreateStroke();
        foreach (var isFloat16 in (bool[])[false, true])
        {
            foreach (var blendSpace in Enum.GetValues<BlendSpace>())
            {
                var options = new SurfaceOptions { BlendSpace = blendSpace, IsFloat16 = isFloat16 };
                var name = $"{blendSpace}, {(isFloat16 ? 16 : 8)} bits";
                Console.WriteLine($"| {name} | one thread | {MeasureCpu(stroke, options)} |");
                Console.WriteLine($"| {name} | GPU | {MeasureGpu(device, stroke, options)} |");
            }
        }
    }

    private static string MeasureCpu(Picture stroke, SurfaceOptions options)
    {
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var target = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        using var canvas = renderer.CreateSurface(s_size, options);
        using var pixels = renderer.CreateSurface(s_part.Size, options);
        var frame = CreateFrame(canvas);
        return $"{Measure(() => GetTime(() => canvas.Render(stroke)))} | {Measure(() => GetTime(() => renderer.Render(target, frame)))} | {MeasurePixels(pixels, static () => { })}";
    }

    // The stroke and the frame are the time of the GPU alone. Pixels that are written count until the GPU has them.
    private static string MeasureGpu(GraphicsDevice device, Picture stroke, SurfaceOptions options)
    {
        using var renderer = new VulkanRenderer(device);
        using var clock = new VulkanGpuClock(device, GpuLoad.Layers);
        using var texture = device.CreateTexture(TextureDescription.Texture2D((uint)s_size.Width, (uint)s_size.Height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.RenderTarget));
        using var framebuffer = device.CreateFramebuffer(new FramebufferDescription(null, texture));
        using var commands = device.CreateCommandBuffer();
        using var canvas = renderer.CreateSurface(s_size, options);
        using var pixels = renderer.CreateSurface(s_part.Size, options);
        var frame = CreateFrame(canvas);
        var result = $"{Measure(() => clock.Measure(() => canvas.Render(stroke)))} | {Measure(() => clock.Measure(Show))} | {MeasurePixels(pixels, device.WaitForIdle)}";
        device.WaitForIdle();
        return result;

        void Show()
        {
            commands.Begin(CommandBufferBeginFlags.OneTime);
            renderer.Render(commands, framebuffer, frame);
            commands.End();
            device.Submit(commands);
        }
    }

    // The bytes of an image on a web page: with the colors of the canvas, and not multiplied by the alpha
    private static string MeasurePixels(DrawingSurface canvas, Action wait)
    {
        var format = canvas.Options.IsFloat16 ? BitmapFormat.RgbaF16Linear : canvas.Options.BlendSpace == BlendSpace.EncodedDisplayP3 ? BitmapFormat.Rgba8DisplayP3 : BitmapFormat.Rgba8Srgb;
        var random = new Random(42);
        var pixels = new byte[s_part.Width * s_part.Height * format.BytesPerPixel];
        if (format == BitmapFormat.RgbaF16Linear)
        {
            foreach (ref var number in MemoryMarshal.Cast<byte, Half>(pixels.AsSpan()))
            {
                number = (Half)random.NextSingle();
            }
        }
        else
        {
            random.NextBytes(pixels);
        }
        var write = Measure(() => GetTime(() =>
        {
            canvas.Write(s_part, pixels, format, BitmapAlpha.Straight);
            wait();
        }));
        var read = Measure(() => GetTime(() =>
        {
            using var read = canvas.BeginRead(s_part, format, BitmapAlpha.Straight);
            read.CopyTo(pixels);
        }));
        return $"{write} | {read}";
    }

    private static double GetTime(Action action)
    {
        var start = Stopwatch.GetTimestamp();
        action();
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    private static string Measure(Func<double> measure)
    {
        // The JIT compiles a method again after 30 calls and a pause of 100 ms, more than once
        for (var i = 0; i < 4; i++)
        {
            for (var j = 0; j < 35; j++)
            {
                measure();
            }
            Thread.Sleep(120);
        }
        return Spread.Of(Enumerable.Range(0, Samples).Select(_ => measure()).ToArray()).ToString("0.000");
    }

    private static Picture CreateFrame(DrawingSurface canvas)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, s_size.Width, s_size.Height), Colors.White);
        recorder.DrawImage(canvas.View, new RectF64(0, 0, s_size.Width, s_size.Height));
        return recorder.Finish();
    }

    private static Picture CreateStroke()
    {
        var path = new PathBuilder()
            .MoveTo(new(120, 140))
            .CubicTo(new(960, 40), new(1800, 900), new(2600, 520))
            .CubicTo(new(3100, 300), new(3500, 1400), new(3700, 1980))
            .Build();
        var recorder = new PictureRecorder();
        recorder.Stroke(path, new Stroke(8) { Cap = LineCap.Round, Join = LineJoin.Round }, Color.FromDisplayP3(0.95, 0.25, 0.15, 0.85));
        return recorder.Finish();
    }
}
