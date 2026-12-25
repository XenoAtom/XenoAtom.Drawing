using System.Globalization;
using System.Numerics;
using SkiaSharp;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Compares gradients with Skia. The colors are the ones of the reference that the tests of the renderer have too, so a mistake that both of ours
/// share would show here. The time is the one of the GPU for large areas.
/// </summary>
internal static class PaintStudy
{
    public static void Run(string[] arguments)
    {
        if (arguments is ["--images", var folder])
        {
            WriteImages(Directory.CreateDirectory(folder).FullName);
            return;
        }
        if (arguments is not ["--time"])
        {
            CompareColors();
        }
        MeasureTime();
    }

    // The pictures of doc/paints.md, drawn by our renderer.
    private static void WriteImages(string folder)
    {
        using var manager = GraphicsManager.Create();
        using var device = manager.GetBestAdapter().CreateDevice();
        using var renderer = new VulkanSceneRenderer(device, hasDepth: false);

        foreach (var interpolation in Enum.GetValues<ColorInterpolation>())
        {
            Write($"interpolation-{interpolation.ToString().ToLowerInvariant()}.png", 480, 150, recorder =>
            {
                var top = 0;
                foreach (var (from, to) in new[] { (Colors.Black, Colors.White), (Colors.Blue, Colors.Yellow), (Colors.Red, Colors.Lime), (Colors.White, Colors.Blue), (Colors.DarkViolet, Colors.Orange) })
                {
                    recorder.FillRect(new(0, top, 480, top + 30), new LinearGradient(new(0, 0), new(480, 0), from, to) { Interpolation = interpolation });
                    top += 30;
                }
            });
        }

        GradientStop[] stops = [new(0, Colors.Teal), new(0.5, Colors.Gold), new(1, Colors.Crimson)];
        Write("gradients.png", 600, 150, recorder =>
        {
            recorder.FillRect(new(0, 0, 150, 150), new LinearGradient(new(0, 0), new(150, 150), stops));
            recorder.FillRect(new(150, 0, 300, 150), new RadialGradient(new(225, 75), 75, stops));
            recorder.FillRect(new(300, 0, 450, 150), new RadialGradient(new(350, 50), 5, new(375, 75), 75, stops));
            recorder.FillRect(new(450, 0, 600, 150), new SweepGradient(new(525, 75), [new(0, Colors.Teal), new(1.0 / 3, Colors.Gold), new(2.0 / 3, Colors.Crimson), new(1, Colors.Teal)]));
        });
        Write("spreads.png", 450, 150, recorder =>
        {
            foreach (var spread in Enum.GetValues<GradientSpread>())
            {
                var left = (int)spread * 150;
                recorder.FillRect(new(left, 0, left + 150, 150), new LinearGradient(new(left + 50, 0), new(left + 100, 0), Colors.Teal, Colors.Gold) { Spread = spread });
            }
        });

        void Write(string name, int width, int height, Action<PictureRecorder> draw)
        {
            renderer.Submit(renderer.Canvas.CreatePicture(canvas => draw(((RecorderCanvas)canvas).Recorder)), Matrix3x2F64.Identity);
            renderer.Wait();
            var bitmap = new Bitmap(new(width, height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, renderer.ReadPixels().AsSpan(0, ((height - 1) * Scene.Width + width) * 4), Scene.Width * 4);
            File.WriteAllBytes(Path.Combine(folder, name), bitmap.Encode(PngEncodeOptions.Default));
        }
    }

    // Skia mixes in the space of its target, and SkiaSharp has no other choice. So there is no comparison for Oklab.
    private static void CompareColors()
    {
        const int width = 160, height = 120, count = 100;
        Console.WriteLine("| Gradient | Mixed in | Pixels | Not the same | Largest difference of the others |");
        Console.WriteLine("|---|---|--:|--:|--:|");
        foreach (var interpolation in new[] { ColorInterpolation.Linear, ColorInterpolation.Srgb })
        {
            using var space = interpolation == ColorInterpolation.Linear ? SKColorSpace.CreateSrgbLinear() : SKColorSpace.CreateSrgb();
            using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.RgbaF32, SKAlphaType.Premul, space));
            var random = new RandomNumbers(8);
            foreach (var kind in new[] { "Linear", "Radial", "Two circles", "Sweep" })
            {
                var (others, worst) = (0, 0f);
                for (var i = 0; i < count; i++)
                {
                    var gradient = CreateGradient(kind, random, interpolation, (GradientSpread)(i % 3));
                    gradient.Transform.TryInvert(out var toGradient);
                    using var shader = CreateShader(gradient);
                    using var paint = new SKPaint { Shader = shader };
                    surface.Canvas.Clear(SKColors.Transparent);
                    surface.Canvas.DrawPaint(paint);
                    using var pixmap = surface.PeekPixels();
                    var pixels = pixmap.GetPixelSpan<Vector4>();
                    for (var pixel = 0; pixel < pixels.Length; pixel++)
                    {
                        var difference = GetDifference(pixels[pixel], new(pixel % width + 0.5, pixel / width + 0.5));
                        if (difference > 0.004f)
                        {
                            others++;
                        }
                        else
                        {
                            worst = Math.Max(worst, difference);
                        }
                    }

                    // At a hard change, both sides are right.
                    float GetDifference(Vector4 color, PointF64 point)
                    {
                        var result = float.MaxValue;
                        for (var j = 0; j < 9 && result > 0.002f; j++)
                        {
                            var k = (j + 4) % 9;
                            var expected = GradientReference.GetColor(gradient, toGradient.Transform(point + new SizeF64((k % 3 - 1) * 0.002, (k / 3 - 1) * 0.002)));
                            if (interpolation == ColorInterpolation.Srgb && expected.W > 0)
                            {
                                var (red, green, blue) = Color.FromPremultiplied(expected).ToSrgbF32();
                                expected = new Vector4(red, green, blue, 1) * expected.W;
                            }
                            var difference = Vector4.Abs(color - expected);
                            result = Math.Min(result, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)));
                        }
                        return result;
                    }
                }
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"| {kind} | {interpolation} | {count * width * height} | {others} | {worst:F5} |"));
            }
        }
        Console.WriteLine();
    }

    private static Gradient CreateGradient(string kind, RandomNumbers random, ColorInterpolation interpolation, GradientSpread spread)
    {
        // Opaque colors, because Skia does not multiply them by their alpha before it mixes them.
        var offset = 0.0;
        var stops = new GradientStop[2 + random.NextInt(7)];
        for (var i = 0; i < stops.Length; i++)
        {
            offset = i == 0 ? 0 : i == stops.Length - 1 ? 1 : random.Next(offset, 1);
            stops[i] = new(offset, Color.FromSrgbF32((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1)));
        }
        PointF64 from = new(random.Next(0, 160), random.Next(0, 120)), to = new(random.Next(0, 160), random.Next(0, 120));
        var transform = Matrix3x2F64.CreateRotation(random.Next(0, 6)) * Matrix3x2F64.CreateScale(random.Next(0.5, 2), random.Next(0.5, 2)) * Matrix3x2F64.CreateTranslation(random.Next(0, 60), random.Next(0, 60));
        return kind switch
        {
            "Linear" => new LinearGradient(from, to, stops) { Interpolation = interpolation, Spread = spread, Transform = transform },
            "Radial" => new RadialGradient(from, random.Next(5, 100), stops) { Interpolation = interpolation, Spread = spread, Transform = transform },
            "Two circles" => new RadialGradient(from, random.Next(0, 60), to, random.Next(0, 60), stops) { Interpolation = interpolation, Spread = spread, Transform = transform },
            _ => new SweepGradient(from, random.Next(0, 3), random.Next(3.1, 6.2), stops) { Interpolation = interpolation, Spread = spread, Transform = transform },
        };
    }

    private static SKShader CreateShader(Gradient gradient)
    {
        var colors = gradient.Stops.ToArray().Select(stop => new SKColorF(stop.Color.R, stop.Color.G, stop.Color.B, stop.Color.A)).ToArray();
        var offsets = gradient.Stops.ToArray().Select(stop => (float)stop.Offset).ToArray();
        var mode = gradient.Spread switch { GradientSpread.Repeat => SKShaderTileMode.Repeat, GradientSpread.Reflect => SKShaderTileMode.Mirror, _ => SKShaderTileMode.Clamp };
        var transform = gradient.Transform;
        var matrix = new SKMatrix((float)transform.M11, (float)transform.M21, (float)transform.M31, (float)transform.M12, (float)transform.M22, (float)transform.M32, 0, 0, 1);
        using var light = SKColorSpace.CreateSrgbLinear();
        return gradient switch
        {
            LinearGradient linear => SKShader.CreateLinearGradient(ToSkia(linear.Start), ToSkia(linear.End), colors, light, offsets, mode, matrix),
            RadialGradient radial => SKShader.CreateTwoPointConicalGradient(ToSkia(radial.StartCenter), (float)radial.StartRadius, ToSkia(radial.EndCenter), (float)radial.EndRadius, colors, light, offsets, mode, matrix),
            SweepGradient sweep => SKShader.CreateSweepGradient(ToSkia(sweep.Center), colors, light, offsets, mode, ToDegrees(sweep.StartAngle), ToDegrees(sweep.EndAngle), matrix),
            _ => throw new NotSupportedException(),
        };

        static float ToDegrees(double angle) => (float)(angle * 180 / Math.PI);
    }

    private static SKPoint ToSkia(PointF64 point) => new((float)point.X, (float)point.Y);

    // The whole target many times. What does not grow with the number of layers is not part of the result.
    // Layers over the whole target. The first one also pays for what the GPU does once in each frame. The others show the time of a pixel, but
    // opaque ones only if the GPU cannot tell that they are hidden.
    private static void MeasureTime()
    {
        const int many = 20, rounds = 40;
        using var manager = GraphicsManager.Create();
        using var device = manager.GetBestAdapter().CreateDevice();
        using var ours = new VulkanSceneRenderer(device, hasDepth: true);
        using var oursWithoutDepth = new VulkanSceneRenderer(device, hasDepth: false);
        SceneRenderer[] skia = SkiaSceneRenderer.IsSupported ? [new SkiaSceneRenderer(0), new SkiaSceneRenderer(4)] : [];
        SceneRenderer[] renderers = [ours, oursWithoutDepth, .. skia];
        Console.WriteLine($"{device.Adapter.DeviceName}, {Scene.Width} x {Scene.Height}, time of the GPU in ns per pixel: the first layer / each further one");
        Console.WriteLine($"| Paint | {string.Join(" | ", renderers.Select(renderer => renderer.Name))} |");
        Console.WriteLine($"|---|{string.Concat(renderers.Select(_ => "--:|"))}");
        PointF64 center = new(Scene.Width * 0.5, Scene.Height * 0.5);

        using (var floor = new LayerFloor(device, Colors.Red.WithAlpha(0.5f), many))
        {
            for (var i = 0; i < 300; i++)
            {
                floor.MeasureGpuTime(many); // Until the GPU has its highest clock
            }
            var times = CreateTimes();
            for (var round = 0; round < rounds; round++)
            {
                times[0].Add(floor.MeasureGpuTime(0));
                times[1].Add(floor.MeasureGpuTime(1));
                times[2].Add(floor.MeasureGpuTime(many));
            }
            Console.WriteLine($"| Alpha 0.5: only a color, without code for shapes | {Format(times)} |{string.Concat(renderers.Skip(1).Select(_ => " |"))}");
        }

        foreach (var alpha in new[] { 0.5f, 1 })
        {
            Measure("one color", Colors.Red.WithAlpha(alpha));
            foreach (var interpolation in Enum.GetValues<ColorInterpolation>())
            {
                Measure($"linear, 2 colors, {interpolation}", new LinearGradient(default, center, Colors.Red.WithAlpha(alpha), Colors.Blue.WithAlpha(alpha)) { Interpolation = interpolation });
            }
            foreach (var count in new[] { 2, 8, 256 })
            {
                // Two stops at other places than the ends need the search too.
                var stops = Enumerable.Range(0, count).Select(i => new GradientStop((i + 0.5) / count, Color.FromLinear(i % 3 * 0.5f, i % 5 * 0.25f, i % 2, alpha))).ToArray();
                Measure($"linear, {count} stops", new LinearGradient(default, center, stops));
                if (count == 8)
                {
                    Measure($"radial, {count} stops", new RadialGradient(center, Scene.Width * 0.5, stops));
                    Measure($"two circles, {count} stops", new RadialGradient(center, 10, default, 300, stops));
                    Measure($"sweep, {count} stops", new SweepGradient(center, stops));
                }
            }

            void Measure(string name, Paint paint)
            {
                // In turns, because the GPU can change its clock.
                var pictures = renderers.Select(renderer => new[] { 0, 1, many }.Select(layers => CreatePicture(renderer, paint, layers)).ToArray()).ToArray();
                var times = renderers.Select(_ => CreateTimes()).ToArray();
                for (var round = 0; round < rounds; round++)
                {
                    for (var i = 0; i < renderers.Length; i++)
                    {
                        for (var layers = 0; layers < 3; layers++)
                        {
                            times[i][layers].Add(renderers[i].MeasureGpuTime(pictures[i][layers]));
                        }
                    }
                }
                Console.WriteLine($"| {(alpha < 1 ? "Alpha 0.5" : "Opaque")}: {name} | {string.Join(" | ", times.Select(Format))} |");
            }
        }
        foreach (var renderer in skia)
        {
            renderer.Dispose();
        }

        // Without layers, with one, and with many
        static List<double>[] CreateTimes() => [[], [], []];

        static string Format(List<double>[] times)
        {
            var (none, one, all) = (GetTime(times[0]), GetTime(times[1]), GetTime(times[2]));
            return string.Create(CultureInfo.InvariantCulture, $"{one - none:F4} / {(all - one) / (many - 1):F4}");
        }

        static double GetTime(List<double> times) => times.Order().ElementAt(times.Count / 4) * 1e6 / (Scene.Width * Scene.Height);

        static object CreatePicture(SceneRenderer renderer, Paint paint, int layers) => renderer.Canvas.CreatePicture(canvas =>
        {
            using var skiaPaint = new SKPaint();
            if (paint.Source is Gradient gradient)
            {
                skiaPaint.Shader = CreateShader(gradient);
            }
            else
            {
                skiaPaint.ColorF = new(paint.Color.R, paint.Color.G, paint.Color.B, paint.Color.A);
            }
            for (var i = 0; i < layers; i++)
            {
                if (canvas is RecorderCanvas recorder)
                {
                    recorder.Recorder.FillRect(new(0, 0, Scene.Width, Scene.Height), paint);
                }
                else
                {
                    ((SkiaCanvas)canvas).Canvas.DrawRect(0, 0, Scene.Width, Scene.Height, skiaPaint);
                }
            }
        });
    }
}
