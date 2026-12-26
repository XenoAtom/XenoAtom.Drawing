using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>What seamless layers cost: two maps with and without one, and the worst that a program can draw.</summary>
internal static class SeamlessStudy
{
    private const string None = "-";

    // Windows ends a frame after two seconds, and the device is lost, or even the process ends. A case that could take so long is left out.
    private const double MaxTime = 1000;

    // [svg of a map or -] [folder for pictures or -] [cases]
    public static void Run(string[] arguments)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var (map, folder) = (arguments.ElementAtOrDefault(0) ?? None, arguments.ElementAtOrDefault(1) ?? None);
        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine($"{ClockCheck.Run(device, isQuick: false).Summary}");
        Console.WriteLine();
        Measure(device, map, folder, [.. arguments.Skip(2)], isQuick: false, Console.Out);
    }

    /// <summary>Writes a table with the times of all cases that need no file.</summary>
    /// <param name="device">The device to draw with.</param>
    /// <param name="isQuick">Whether each case is only drawn once, to see that it runs.</param>
    /// <param name="output">Gets the table.</param>
    public static void Measure(GraphicsDevice device, bool isQuick, TextWriter output) => Measure(device, None, None, [], isQuick, output);

    private static void Measure(GraphicsDevice device, string map, string folder, string[] names, bool isQuick, TextWriter output)
    {
        try
        {
            MeasureCases(device, map, folder, names, isQuick, output);
        }
        catch (GraphicsDeviceLostException) // The cases before it have their times
        {
            output.WriteLine("the GPU did not finish it, and the device was lost | | | | | |");
        }
    }

    private static void MeasureCases(GraphicsDevice device, string map, string folder, string[] names, bool isQuick, TextWriter output)
    {
        output.WriteLine("| Content | Layer | GPU: nothing changed | GPU: all changed | Processor: nothing changed | Processor: all changed | Passes | Entries of the lists |");
        output.WriteLine("|---|---|--:|--:|--:|--:|--:|--:|");
        foreach (var (name, create) in GetCases(map))
        {
            if (names.Length > 0 && !names.Contains(name))
            {
                continue;
            }
            foreach (var hasLayer in new[] { false, true })
            {
                using var renderer = new VulkanSceneRenderer(device, hasDepth: true);
                var recorder = new PictureRecorder();
                if (hasLayer)
                {
                    using var layer = recorder.Layer(new LayerOptions { IsSeamless = true });
                    create(recorder);
                }
                else
                {
                    create(recorder);
                }
                var picture = recorder.Finish();
                output.Write($"| {name} | {(hasLayer ? "seamless" : "none")} | ");

                // A ninth of the pixels
                renderer.MeasureGpuTime(() => renderer.Submit(picture, Matrix3x2F64.CreateScale(1 / 3.0)));
                if (renderer.GetGpuTime() is var time && !(9 * time <= MaxTime))
                {
                    output.WriteLine($"left out, because a ninth of its pixels took {time:F0} ms | | | | | |");
                    continue;
                }
                var results = new[] { Measure(renderer, picture, isChanged: false, isQuick), Measure(renderer, picture, isChanged: true, isQuick) };
                output.WriteLine($"{results[0].Gpu:F3} | {results[1].Gpu:F3} | {results[0].Cpu:F3} | {results[1].Cpu:F3} | {renderer.PassCount} | {renderer.EntryCount} |");
                if (folder != None)
                {
                    renderer.Submit(picture, Matrix3x2F64.Identity);
                    renderer.Wait();
                    renderer.Save(Path.Combine(Directory.CreateDirectory(folder).FullName, $"{name}-{(hasLayer ? "seamless" : "plain")}.png"));
                }
            }
        }
    }

    private static (double Gpu, double Cpu) Measure(VulkanSceneRenderer renderer, Picture picture, bool isChanged, bool isQuick)
    {
        var (gpu, cpu) = (new List<double>(), new List<double>());
        var (minFrames, minTime) = isQuick ? (1, 0) : (5, 1000);
        var total = Stopwatch.StartNew();
        for (var i = 0; i < minFrames || total.ElapsedMilliseconds < minTime; i++)
        {
            var matrix = isChanged ? Matrix3x2F64.CreateScale(0.95 + i % 250 * 0.0002) : Matrix3x2F64.Identity;
            renderer.MeasureGpuTime(() =>
            {
                var start = Stopwatch.GetTimestamp();
                renderer.Submit(picture, matrix);
                cpu.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            });
            gpu.Add(renderer.GetGpuTime());
        }
        cpu.RemoveRange(0, cpu.Count / 3);
        gpu.Sort();
        cpu.Sort();
        return (gpu[gpu.Count / 10], cpu[cpu.Count / 4]);
    }

    private static IEnumerable<(string Name, Action<PictureRecorder> Create)> GetCases(string map)
    {
        var view = new RectF64(0, 0, Scene.Width, Scene.Height);
        yield return ("Map", recorder =>
        {
            var canvas = new RecorderCanvas();
            var scene = new MapScene();
            scene.Load(canvas);
            recorder.Draw((Picture)canvas.CreatePicture(canvas => scene.Draw(canvas, default)));
        });
        if (map != None)
        {
            yield return ("Paris", recorder => DrawSvg(recorder, map));
        }

        // All of them can be seen, and each pixel has to look at all of them.
        yield return ("OneCell", recorder =>
        {
            var random = new RandomNumbers(5);
            for (var i = 0; i < 10_000; i++)
            {
                recorder.FillEllipse(new(1000 + random.Next(0, 5), 1000 + random.Next(0, 5), 1010 + random.Next(0, 6), 1010 + random.Next(0, 6)), Color.FromLinear((float)random.Next(0, 1), 0.5f, 0.2f, 0.004f));
            }
        });
        foreach (var alpha in new[] { 0.5f, 1 })
        {
            yield return (alpha < 1 ? "Front" : "FrontOpaque", recorder =>
            {
                DrawSmall(recorder, 20_000);
                recorder.FillRect(view, Color.FromLinear(0.2f, 0.4f, 0.6f, alpha));
            });
        }
        yield return ("Lines", recorder =>
        {
            var random = new RandomNumbers(7);
            for (var i = 0; i < 2_000; i++)
            {
                recorder.StrokeLine(new(random.Next(0, Scene.Width), random.Next(0, Scene.Height)), new(random.Next(0, Scene.Width), random.Next(0, Scene.Height)), new Stroke(random.Next(0.5, 3)), Color.FromLinear((float)random.Next(0, 1), 0.5f, 0.2f, (float)random.Next(0.3, 1.2)));
            }
        });
        yield return ("Images", recorder =>
        {
            for (var i = 0; i < 300; i++)
            {
                var color = (byte)(i % 256);
                var image = Bitmap.Create(new(1100, 1100), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, color, static (pixels, color) => pixels.Fill(color));
                recorder.DrawImage(image, new RectF64(i % 20 * 150, i / 20 * 130, i % 20 * 150 + 150, i / 20 * 130 + 130));
            }
        });

        // The heaviest one comes last.
        yield return ("ManyLarge", recorder =>
        {
            var random = new RandomNumbers(6);
            for (var i = 0; i < 300; i++)
            {
                recorder.FillRect(view.Inflate(random.Next(0, 50)), Color.FromLinear((float)random.Next(0, 1), 0.5f, 0.2f, 0.01f), Matrix3x2F64.CreateRotation(random.Next(0, 0.05)));
            }
        });
    }

    private static void DrawSmall(PictureRecorder recorder, int count)
    {
        var random = new RandomNumbers(8);
        for (var i = 0; i < count; i++)
        {
            var place = new PointF64(random.Next(0, Scene.Width), random.Next(0, Scene.Height));
            recorder.FillEllipse(new(place.X, place.Y, place.X + random.Next(5, 40), place.Y + random.Next(5, 40)), Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), 0.2f, i % 3 == 0 ? 0.5f : 1));
        }
    }

    private static void DrawSvg(PictureRecorder recorder, string file)
    {
        const double height = 1060;
        var scale = Matrix3x2F64.CreateScale(Scene.Width / 1096.0) * Matrix3x2F64.CreateTranslation(0, -300);
        var inherited = "#000";
        foreach (Match tag in Regex.Matches(File.ReadAllText(file), "<path[^>]*>|<g[^>]*>|</g>"))
        {
            if (!tag.Value.StartsWith("<path", StringComparison.Ordinal))
            {
                inherited = Attribute("fill") is { Length: > 0 } groupFill ? groupFill : "#000";
                continue;
            }
            var m = Regex.Match(tag.Value, "transform=\"matrix\\(([^)]*)\\)\"");
            var v = m.Success ? m.Groups[1].Value.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Select(Number).ToArray() : [1, 0, 0, 1, 0, 0];
            var hex = Attribute("fill") is { Length: > 0 } fill ? fill : inherited;
            hex = hex.Length == 4 ? $"#{hex[1]}{hex[1]}{hex[2]}{hex[2]}{hex[3]}{hex[3]}" : hex;
            var opacity = Math.Round(255 * (Attribute("opacity") is { Length: > 0 } o ? Number(o) : 1) * (Attribute("fill-opacity") is { Length: > 0 } f ? Number(f) : 1));
            var rgb = Convert.FromHexString(hex.AsSpan(1));
            var matrix = new Matrix3x2F64(v[0], v[1], v[2], v[3], v[4], v[5]) * new Matrix3x2F64(1, 0, 0, -1, 0, height) * scale;
            recorder.Fill(GeometryPath.Parse(Attribute("d")).Transform(matrix), Attribute("fill-rule") == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero, (Color)new ColorRgba8(rgb[0], rgb[1], rgb[2], (byte)opacity));

            string Attribute(string name) => Regex.Match(tag.Value, $"\\s{name}=\"([^\"]*)\"").Groups[1].Value;
        }
        static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
    }
}
