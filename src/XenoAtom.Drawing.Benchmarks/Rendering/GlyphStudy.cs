using System.Diagnostics;
using System.Globalization;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Draws the scenes with text while the renderer has seen no glyph of their fonts, so it makes the images of all of them.</summary>
internal static class GlyphStudy
{
    public static void Run(string[] arguments)
    {
        if (arguments is ["--images", var folder])
        {
            WriteImages(Directory.CreateDirectory(folder).FullName);
            return;
        }

        const int blocks = 15, warmUp = 3, framesPerBlock = 9;
        const double minTimeBefore = 0.05;
        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine(ClockCheck.Run(device, isQuick: false).Summary);
        Console.WriteLine("| First frame, in ms: median (fastest tenth) | CPU | GPU | Both |");
        Console.WriteLine("|---|--:|--:|--:|");
        foreach (var scene in Scene.CreateAll().Where(scene => scene is EditorScene or PageScene))
        {
            using var renderer = new VulkanSceneRenderer(device, hasDepth: true);
            var (cpu, gpu, both) = (new List<double>(), new List<double>(), new List<double>());
            var pictures = new object[framesPerBlock];
            for (var block = 0; block < blocks + warmUp; block++)
            {
                for (var i = 0; i < pictures.Length; i++)
                {
                    SceneText.LoadFonts();
                    scene.Load(renderer.Canvas);
                    pictures[i] = renderer.Canvas.CreatePicture(canvas => scene.Draw(canvas, default));
                }

                // Raises the clock of the GPU, with a picture whose glyphs do not count.
                var start = Stopwatch.GetTimestamp();
                while (Stopwatch.GetElapsedTime(start).TotalSeconds < minTimeBefore)
                {
                    renderer.Submit(pictures[0], Matrix3x2F64.Identity);
                    renderer.Wait();
                }

                // The clock of the GPU lets it wait for the processor, so the time of both needs frames of its own.
                for (var i = 1; i < pictures.Length; i += 2)
                {
                    start = Stopwatch.GetTimestamp();
                    renderer.Submit(pictures[i], Matrix3x2F64.Identity);
                    var submitTime = Stopwatch.GetElapsedTime(start);
                    renderer.Wait();
                    var time = Stopwatch.GetElapsedTime(start);
                    renderer.MeasureGpuTime(pictures[i + 1]);
                    if (block >= warmUp)
                    {
                        cpu.Add(submitTime.TotalMilliseconds);
                        gpu.Add(renderer.GetGpuTime());
                        both.Add(time.TotalMilliseconds);
                    }
                }
            }
            Console.WriteLine($"| {scene.Name} | {Format(cpu)} | {Format(gpu)} | {Format(both)} |");
        }

        static string Format(List<double> times)
        {
            times.Sort();
            return string.Create(CultureInfo.InvariantCulture, $"{times[times.Count / 2]:F3} ({times[times.Count / 10]:F3})");
        }
    }

    // The pictures of small text in site/docs/rendering.md, drawn by our renderer.
    private static void WriteImages(string folder)
    {
        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        using var renderer = new VulkanSceneRenderer(device, hasDepth: false);
        var fonts = FontCollection.FromFolder(TestFonts.Folder);
        using var builder = new TextLayoutBuilder(fonts);
        var face = SceneText.Regular.Face;

        // The same letters with and without what the renderer does for small text, each pixel as a square.
        var small = builder.Clear().Append("Fix the exact size", new TextStyle(new Font(face, 12), Colors.Black)).Build();
        foreach (var (name, options) in ((string, RenderOptions)[])
                 [("exact", new() { IsSmallTextFitted = false }), ("fitted", new()), ("lcd", new() { SubpixelOrder = SubpixelOrder.Rgb })])
        {
            Write($"text-small-{name}.png", 112, 18, 6, options, recorder => small.Draw(recorder, new PointF64(4, 1)));
        }
        foreach (var correction in new[] { 0, 1 })
        {
            Write($"text-weight-{correction}.png", 480, 64, 1, new() { TextWeightCorrection = correction }, recorder =>
            {
                foreach (var (left, text, ground) in ((int, Color, Color)[])[(0, Colors.Black, Colors.White), (240, Colors.White, Colors.Black)])
                {
                    recorder.FillRect(new(left, 0, left + 240, 64), ground);
                    var line = builder.Clear().Append("The weight of a text", new TextStyle(new Font(face, 22), text)).Build();
                    line.Draw(recorder, new PointF64(left + 14, 16));
                }
            });
        }

        void Write(string name, int width, int height, int magnification, RenderOptions options, Action<PictureRecorder> draw)
        {
            renderer.Submit((Picture)renderer.Canvas.CreatePicture(canvas => draw(((RecorderCanvas)canvas).Recorder)), options);
            renderer.Wait();
            var source = renderer.ReadPixels();
            var (columns, rows) = (width * magnification, height * magnification);
            var pixels = new byte[columns * rows * 4];
            for (var i = 0; i < columns * rows; i++)
            {
                var from = i / columns / magnification * Scene.Width + i % columns / magnification;
                source.AsSpan(from * 4, 4).CopyTo(pixels.AsSpan(i * 4));
            }
            var bitmap = new Bitmap(new(columns, rows), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, pixels);
            File.WriteAllBytes(Path.Combine(folder, name), bitmap.Encode(PngEncodeOptions.Default));
        }
    }
}
