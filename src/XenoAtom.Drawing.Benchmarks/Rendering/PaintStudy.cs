using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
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
    /// <summary>The name in the results for a shader that only writes a color, which no renderer can beat. It is measured with <see cref="OneColor"/>.</summary>
    public const string LeastRenderer = "The least";

    /// <summary>The name of the same with a target like the one of Skia.</summary>
    public const string LeastEncodedRenderer = "The least, sRGB numbers";

    /// <summary>The renderers that are not measured here. The edges are the only difference between the two kinds of Graphite, and a whole layer has none.</summary>
    public static readonly string[] LeftOut = [SkiaSceneRenderer.GetName(1)];

    private const string OneColor = "one color";
    internal const int Many = 20;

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

        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine(ClockCheck.Run(device, isQuick: false).Summary);
        var renderers = SceneRenderer.CreateAll(device, LeftOut, Console.Error.WriteLine);
        Console.WriteLine($"{device.Adapter.DeviceName}, {Scene.Width} x {Scene.Height}, time of the GPU in ns per pixel: the first layer / each further one");
        string[] names = [LeastRenderer, LeastEncodedRenderer, .. renderers.Select(renderer => renderer.Name)];
        Console.WriteLine($"| Layer | {string.Join(" | ", names)} |");
        Console.WriteLine($"|---|{string.Concat(names.Select(_ => "--:|"))}");
        MeasureTime(device, renderers, isQuick: false, times => Console.WriteLine(LayerTime.FormatRow(times, names)), _ => { });
        foreach (var renderer in renderers)
        {
            renderer.Dispose();
        }
    }

    // The pictures of doc/paints.md, doc/layers.md and doc/effects.md, drawn by our renderer.
    private static void WriteImages(string folder)
    {
        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        using var renderer = new VulkanSceneRenderer(device, hasDepth: false);

        foreach (var interpolation in Enum.GetValues<ColorSpace>())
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

        LayerPictures.Write(Write);
        ShapePictures.Write(Write);

        void Write(string name, int width, int height, Action<PictureRecorder> draw, int scale = 1)
        {
            renderer.Submit(renderer.Canvas.CreatePicture(canvas => draw(((RecorderCanvas)canvas).Recorder)), Matrix3x2F64.Identity);
            renderer.Wait();
            var pixels = MemoryMarshal.Cast<byte, uint>(renderer.ReadPixels());
            var enlarged = new uint[width * scale * height * scale];
            for (var i = 0; i < enlarged.Length; i++)
            {
                enlarged[i] = pixels[i / (width * scale) / scale * Scene.Width + i % (width * scale) / scale];
            }
            var bitmap = new Bitmap(new(width * scale, height * scale), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, MemoryMarshal.AsBytes<uint>(enlarged), width * scale * 4);
            File.WriteAllBytes(Path.Combine(folder, name), bitmap.Encode(PngEncodeOptions.Default));
        }
    }

    // Skia mixes in the space of its target, and SkiaSharp has no other choice. So there is no comparison for Oklab.
    private static void CompareColors()
    {
        const int width = 160, height = 120, count = 100;
        Console.WriteLine("| Gradient | Mixed in | Pixels | Not the same | Largest difference of the others |");
        Console.WriteLine("|---|---|--:|--:|--:|");
        foreach (var interpolation in new[] { ColorSpace.Linear, ColorSpace.EncodedSrgb })
        {
            using var space = interpolation == ColorSpace.Linear ? SKColorSpace.CreateSrgbLinear() : SKColorSpace.CreateSrgb();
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
                            if (interpolation == ColorSpace.EncodedSrgb && expected.W > 0)
                            {
                                var (red, green, blue) = Color.FromPremultiplied(expected).ToEncodedSrgb();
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

    private static Gradient CreateGradient(string kind, RandomNumbers random, ColorSpace interpolation, GradientSpread spread)
    {
        // Opaque colors, because Skia does not multiply them by their alpha before it mixes them.
        var offset = 0.0;
        var stops = new GradientStop[2 + random.NextInt(7)];
        for (var i = 0; i < stops.Length; i++)
        {
            offset = i == 0 ? 0 : i == stops.Length - 1 ? 1 : random.Next(offset, 1);
            stops[i] = new(offset, Color.FromEncodedSrgb(random.Next(0, 1), random.Next(0, 1), random.Next(0, 1)));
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
            SweepGradient sweep => SKShader.CreateSweepGradient(ToSkia(sweep.Center), colors, light, offsets, mode, 0, (float)((sweep.EndAngle - sweep.StartAngle) * 180 / Math.PI),
                matrix.PreConcat(SKMatrix.CreateRotation((float)sweep.StartAngle, (float)sweep.Center.X, (float)sweep.Center.Y))), // Its angles start at 0
            _ => throw new NotSupportedException(),
        };
    }

    private static SKPoint ToSkia(PointF64 point) => new((float)point.X, (float)point.Y);

    /// <summary>
    /// Measures layers over the whole target. The first one also pays for what the GPU does once in each frame. The others show the time of a pixel,
    /// but opaque ones only if the GPU cannot tell that they are hidden.
    /// </summary>
    /// <param name="device">The device of the renderers.</param>
    /// <param name="renderers">What to measure, in turns, because the GPU can change its clock.</param>
    /// <param name="isQuick">Whether each layer is drawn only once, to see that everything runs.</param>
    /// <param name="report">Gets the times of all renderers for each kind of layer, and once also the times of <see cref="LeastRenderer"/> and <see cref="LeastEncodedRenderer"/>.</param>
    /// <param name="reportPictures">Gets how far the pictures with an image are from ours. The colors of gradients differ because each library mixes them in its own way.</param>
    public static void MeasureTime(GraphicsDevice device, SceneRenderer[] renderers, bool isQuick, Action<LayerTime[]> report, Action<List<PictureDifference>> reportPictures)
    {
        PointF64 center = new(Scene.Width * 0.5, Scene.Height * 0.5);
        RectF64 target = new(0, 0, Scene.Width, Scene.Height);

        using var least = CreateLeast(device);
        using var leastEncoded = CreateLeast(device, PixelFormat.R8_G8_B8_A8_UNorm);
        using var clock = new VulkanGpuClock(device, GpuLoad.Layers);

        var images = new[] { ("with its own size", 1.0), ("enlarged 3 times", 1 / 3.0), ("reduced to 2/3", 1.5) }.Select(image =>
            (Name: $"image, {image.Item1}", Bitmap: BenchmarkImages.CreatePhoto(new((int)(Scene.Width * image.Item2), (int)(Scene.Height * image.Item2))))).ToArray();
        foreach (var alpha in new[] { 0.5f, 1 })
        {
            MeasurePaint(OneColor, Colors.Red.WithAlpha(alpha));
            foreach (var interpolation in Enum.GetValues<ColorSpace>())
            {
                MeasurePaint($"linear, 2 colors, {interpolation}", new LinearGradient(default, center, Colors.Red.WithAlpha(alpha), Colors.Blue.WithAlpha(alpha)) { Interpolation = interpolation });
            }
            foreach (var count in new[] { 2, 8, 256 })
            {
                // Two stops at other places than the ends need the search too.
                var stops = Enumerable.Range(0, count).Select(i => new GradientStop((i + 0.5) / count, Color.FromLinear(i % 3 * 0.5f, i % 5 * 0.25f, i % 2, alpha))).ToArray();
                MeasurePaint($"linear, {count} stops", new LinearGradient(default, center, stops));
                if (count == 8)
                {
                    MeasurePaint($"radial, {count} stops", new RadialGradient(center, Scene.Width * 0.5, stops));
                    MeasurePaint($"two circles, {count} stops", new RadialGradient(center, 10, default, 300, stops));
                    MeasurePaint($"sweep, {count} stops", new SweepGradient(center, stops));
                }
            }
            foreach (var (name, bitmap) in images)
            {
                Measure(name, recorder => recorder.DrawImage(bitmap, target, new ImageOptions { Opacity = alpha }),
                    renderer => DrawImage(renderer, bitmap, alpha, SKMipmapMode.Linear));
            }

            void MeasurePaint(string name, Paint paint) => Measure(name, recorder => recorder.FillRect(target, paint), renderer =>
            {
                var skiaPaint = renderer.Canvas.Keep(new SKPaint());
                if (paint.Source is Gradient gradient)
                {
                    using var shader = CreateShader(gradient);
                    skiaPaint.Shader = shader;
                }
                else
                {
                    skiaPaint.ColorF = new(paint.Color.R, paint.Color.G, paint.Color.B, paint.Color.A);
                }
                return canvas => canvas.DrawRect(0, 0, Scene.Width, Scene.Height, skiaPaint);
            });

            void Measure(string name, Action<PictureRecorder> drawOurs, Func<SkiaSceneRenderer, Action<SKCanvas>> createSkia)
            {
                var pictures = renderers.Select(renderer =>
                {
                    var drawSkia = renderer is SkiaSceneRenderer skia ? createSkia(skia) : null;
                    return new[] { 0, 1, Many }.ToDictionary(layers => layers, layers => renderer.Canvas.CreatePicture(canvas =>
                    {
                        for (var i = 0; i < layers; i++)
                        {
                            if (canvas is RecorderCanvas recorder)
                            {
                                drawOurs(recorder.Recorder);
                            }
                            else
                            {
                                drawSkia!(((SkiaCanvas)canvas).Canvas);
                            }
                        }
                    }));
                }).ToArray();
                var items = renderers.Select((renderer, i) => (renderer.Name, Measure: (Func<int, double>)(layers => renderer.MeasureGpuTime(pictures[i][layers]))));
                if (name == OneColor && alpha < 1)
                {
                    items = [(LeastRenderer, layers => clock.Measure(() => least.Submit(layers))), (LeastEncodedRenderer, layers => clock.Measure(() => leastEncoded.Submit(layers))), .. items];
                }
                name = alpha < 1 ? $"Alpha 0.5: {name}" : $"Opaque: {name}";
                var times = MeasureInTurns(name, [.. items], isQuick);
                if (times.Length > renderers.Length)
                {
                    times = [.. times.Select(time => time with { Least = time.Renderer == LeastRenderer || renderers.Any(renderer => renderer.Name == time.Renderer && renderer.IsLinear) ? LeastRenderer : LeastEncodedRenderer })];
                }
                report(times);
                if (name.Contains("image"))
                {
                    reportPictures(PictureStudy.Compare(name, [.. renderers.Select((renderer, i) => (renderer, pictures[i][1]))]));
                }
            }
        }
    }

    internal static Action<SKCanvas> DrawImage(SkiaSceneRenderer renderer, Bitmap bitmap, float alpha, SKMipmapMode mipmaps)
    {
        var image = renderer.Canvas.GetImage(bitmap);
        var paint = renderer.Canvas.Keep(new SKPaint { Color = SKColors.Black.WithAlpha((byte)Math.Round(alpha * 255)) });
        return canvas => canvas.DrawImage(image, new SKRect(0, 0, Scene.Width, Scene.Height), new SKSamplingOptions(SKFilterMode.Linear, mipmaps), paint);
    }

    /// <summary>Creates what <see cref="LeastRenderer"/> draws.</summary>
    public static LayerFloor CreateLeast(GraphicsDevice device, PixelFormat format = PixelFormat.R8_G8_B8_A8_UNorm_SRgb) => new(device, Colors.Red.WithAlpha(0.5f), Many, format);

    /// <summary>Measures frames without a layer, with one and with many. A slow GPU gets fewer rounds, so that this takes about the same time everywhere.</summary>
    /// <param name="name">What is drawn.</param>
    /// <param name="items">The functions that draw a number of layers and get the time of the GPU in milliseconds.</param>
    /// <param name="isQuick">Whether each frame is drawn only once.</param>
    public static LayerTime[] MeasureInTurns(string name, (string Renderer, Func<int, double> Measure)[] items, bool isQuick)
    {
        const double maxSeconds = 0.6;
        var (blocks, maxRounds, minRounds) = isQuick ? (1, 1, 1) : (5, 8, 3);
        var first = items.Select(_ => new List<double>()).ToArray();
        var further = items.Select(_ => new List<double>()).ToArray();
        for (var block = 0; block < blocks; block++)
        {
            var times = items.Select(_ => new List<double>[] { [], [], [] }).ToArray();
            var start = Stopwatch.GetTimestamp();
            for (var round = 0; round < maxRounds && (round < minRounds || Stopwatch.GetElapsedTime(start).TotalSeconds < maxSeconds); round++)
            {
                for (var i = 0; i < items.Length; i++)
                {
                    times[i][0].Add(items[i].Measure(0));
                    times[i][1].Add(items[i].Measure(1));
                    times[i][2].Add(items[i].Measure(Many));
                }
            }
            for (var i = 0; i < items.Length; i++)
            {
                var (none, one, all) = (GetTime(times[i][0]), GetTime(times[i][1]), GetTime(times[i][2]));
                first[i].Add(one - none);
                further[i].Add((all - one) / (Many - 1));
            }
        }
        return [.. items.Select((item, i) => new LayerTime(name, item.Renderer, Spread.Of(first[i]), Spread.Of(further[i])))];
    }

    private static double GetTime(List<double> times) => times.Order().ElementAt(times.Count / 4) * 1e6 / (Scene.Width * Scene.Height);
}

/// <summary>How long the GPU needs for a pixel of a layer over the whole target, in ns.</summary>
/// <param name="Layer">What was drawn.</param>
/// <param name="Renderer">Who drew it.</param>
/// <param name="First">The time of the first layer.</param>
/// <param name="Further">The time of each layer above it.</param>
internal sealed record LayerTime(string Layer, string Renderer, Spread First, Spread Further)
{
    /// <summary>Gets the name of the least that is possible with a target like the one of this renderer, if it was measured with this layer.</summary>
    public string? Least { get; init; }

    /// <summary>Gets the row of a table with a column for each renderer.</summary>
    public static string FormatRow(IReadOnlyList<LayerTime> times, IEnumerable<string> renderers)
        => $"| {times[0].Layer} | {string.Join(" | ", renderers.Select(name => times.FirstOrDefault(time => time.Renderer == name) is { } time ? $"{time.First.ToString("F4")} / {time.Further.ToString("F4")}" : ""))} |";
}
