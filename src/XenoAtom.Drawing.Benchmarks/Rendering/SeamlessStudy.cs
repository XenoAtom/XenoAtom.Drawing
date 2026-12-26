using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>What seamless layers cost: two maps with and without one, and the worst that a program can draw.</summary>
internal static class SeamlessStudy
{
    // <svg of a map or -> <folder for pictures or -> [cases]
    public static void Run(string[] arguments)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var (map, folder, names) = (arguments[0], arguments[1], arguments[2..]);
        using var manager = GraphicsManager.Create();
        using var device = manager.GetBestAdapter().CreateDevice();
        Console.WriteLine($"{ClockCheck.Run(device, isQuick: false).Summary}");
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
                var results = new[] { Measure(renderer, picture, isChanged: false), Measure(renderer, picture, isChanged: true) };
                Console.WriteLine($"{name,-12} {(hasLayer ? "seamless" : "plain"),-8} GPU {results[0].Gpu,8:F3} {results[1].Gpu,8:F3}   CPU {results[0].Cpu,8:F3} {results[1].Cpu,8:F3}   passes {renderer.PassCount}, entries {renderer.EntryCount}");
                if (folder != "-")
                {
                    renderer.Submit(picture, Matrix3x2F64.Identity);
                    renderer.Wait();
                    renderer.Save(Path.Combine(Directory.CreateDirectory(folder).FullName, $"{name}-{(hasLayer ? "seamless" : "plain")}.png"));
                }
            }
        }
    }

    private static (double Gpu, double Cpu) Measure(VulkanSceneRenderer renderer, Picture picture, bool isChanged)
    {
        var (gpu, cpu) = (new List<double>(), new List<double>());
        var total = Stopwatch.StartNew();
        for (var i = 0; i < 400 && (i < 5 || total.ElapsedMilliseconds < 2500); i++)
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
        if (map != "-")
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
        yield return ("ManyLarge", recorder =>
        {
            var random = new RandomNumbers(6);
            for (var i = 0; i < 300; i++)
            {
                recorder.FillRect(view.Inflate(random.Next(0, 50)), Color.FromLinear((float)random.Next(0, 1), 0.5f, 0.2f, 0.01f), Matrix3x2F64.CreateRotation(random.Next(0, 0.05)));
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
