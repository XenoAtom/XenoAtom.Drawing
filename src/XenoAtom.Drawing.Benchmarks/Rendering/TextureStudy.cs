using System.Diagnostics;
using System.Globalization;
using SkiaSharp;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>What the usage flags of a texture cost when drawing the same pixels as in <see cref="PaintStudy"/>.</summary>
internal static class TextureStudy
{
    private const float Alpha = 0.5f;
    private const int Blocks = 7;

    public static int Run(string[] arguments)
    {
        if (arguments is not ([] or ["--adapter", _]))
        {
            Console.Error.WriteLine("Usage: textures [--adapter name-or-number]");
            return 1;
        }

        // Keep the benchmarks buildable with the released Graphics package until it has this flag.
        var hasPair = Enum.TryParse<TextureUsage>("MutableSrgb", out var pair);
        using var manager = GraphicsManager.Create();
        var adapter = arguments.Length == 0 ? GpuChoice.GetAdapter(manager) : manager.Adapters[GpuChoice.Find(manager, arguments[1])];
        using var device = adapter.CreateDevice();
        Console.WriteLine($"# Textures on {GpuReport.Describe(adapter)}");
        Console.WriteLine();
        Console.WriteLine(ClockCheck.Run(device, isQuick: false).Summary);
        Console.WriteLine($"GPU ns per pixel of each further layer, {Scene.Width} x {Scene.Height}, opacity 0.5. Median and range of {Blocks} blocks.");
        Console.WriteLine("All Drawing rows use texelFetch at 1:1 and textureLod for one level at 3x and two at 2/3, with manual filtering at the borders.");
        Console.WriteLine("All application textures use the same staged RGBA8 bytes. UNorm reads the numbers directly. The sRGB views decode them as Bitmap does.");
        Console.WriteLine("Storage also changes the layout from SHADER_READ_ONLY_OPTIMAL to GENERAL. Ganesh filters and blends encoded colors.");
        if (!hasPair) Console.WriteLine("**Missing MutableSrgb rows. Build with the Graphics package that has this flag.**");
        Console.WriteLine();
        Console.WriteLine("| Input | Image or texture usage | View | 1:1 | 3x | 2/3 |");
        Console.WriteLine("|---|---|---|--:|--:|--:|");

        using var renderer = new VulkanSceneRenderer(device, hasDepth: true);
        using var ganesh = new SkiaSceneRenderer(device, samples: 0);
        using var writer = new ImageWriter(device);
        string? check = null;
        foreach (var noise in new[] { false, true })
        {
            var results = new Dictionary<(string Name, string View), List<string>>();
            foreach (var size in new Size32[] { new(Scene.Width, Scene.Height), new(Scene.Width / 3, Scene.Height / 3), new(Scene.Width * 3 / 2, Scene.Height * 3 / 2) })
            {
                var bitmap = noise ? CreateNoise(size) : BenchmarkImages.CreatePhoto(size);
                using var objects = new OwnedObjects();
                var cases = new List<Case>();
                AddImages(device, writer, objects, bitmap, pair, AddImage);
                var skia = PaintStudy.DrawImage(ganesh, bitmap, Alpha, SKMipmapMode.Linear);
                var skiaCase = new Case(ganesh.Name, "encoded", ganesh, canvas => skia(((SkiaCanvas)canvas).Canvas));
                cases.Add(skiaCase);
                WarmUpAndCheck(cases, size);
                if (noise && size.Width > Scene.Width) check = CheckLevels(ganesh, bitmap, skiaCase);
                Measure(cases);
                foreach (var item in cases)
                {
                    var key = (item.Name, item.View);
                    if (!results.TryGetValue(key, out var times)) results.Add(key, times = []);
                    times.Add(Spread.Of(item.Times).ToString("F4"));
                }

                void AddImage(string name, string view, ImageSource image) => cases.Add(new(name, view, renderer,
                    canvas => ((RecorderCanvas)canvas).Recorder.DrawImage(image, new RectF64(0, 0, Scene.Width, Scene.Height), new ImageOptions { Opacity = Alpha })));
            }
            foreach (var (key, times) in results)
            {
                Console.WriteLine($"| {(noise ? "Noise" : "Photo")} | {key.Name} | {key.View} | {string.Join(" | ", times)} |");
            }
        }
        Console.WriteLine();
        Console.WriteLine(check);
        return 0;
    }

    private static Bitmap CreateNoise(Size32 size) => Bitmap.Create(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
    {
        new Random(1).NextBytes(pixels);
        for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
    });

    private static void AddImages(GraphicsDevice device, ImageWriter writer, OwnedObjects objects, Bitmap bitmap, TextureUsage pair,
        Action<string, string, ImageSource> add)
    {
        // Make the same levels as for Bitmap, once. Copy all of them via a staging buffer, even for the writable textures.
        var levels = bitmap.Width > Scene.Width ? ImageLevels.GetCount(bitmap.Size, isShared: false) : 1;
        using var source = new ImageTexture(device, bitmap.Size, levels, isFloat: false);
        add($"Bitmap ({source.Texture.Usage})", "sRGB", bitmap);
        writer.Write(source, bitmap.Pixels, bitmap.Size, bitmap.Format, bitmap.Alpha, new(Point32.Zero, bitmap.Size), Point32.Zero, levels);
        var description = TextureDescription.Texture2D((uint)bitmap.Width, (uint)bitmap.Height, (uint)levels, 1, source.Texture.Format, TextureUsage.Staging);
        using var staging = device.CreateTexture(description);
        using var commands = device.CreateCommandBuffer();
        commands.Begin();
        commands.CopyTexture(source.Texture, staging);
        commands.End();
        device.Submit(commands).Wait();

        commands.Begin();
        foreach (var mutable in pair == 0 ? new TextureUsage[] { 0, TextureUsage.MutableFormat } : [0, TextureUsage.MutableFormat, pair])
        {
            foreach (var storage in new TextureUsage[] { 0, TextureUsage.Storage })
            {
                var usage = TextureUsage.Sampled | mutable | storage;
                var texture = objects.Add(device.CreateTexture(description with { Usage = usage }));
                commands.CopyTexture(staging, texture);
                AddView("UNorm", texture.Format);
                // Same storage and read view as Bitmap. Only the upload differs.
                if (mutable != 0 && storage != 0) AddView("sRGB", source.View.Format);

                void AddView(string name, PixelFormat format)
                {
                    var view = objects.Add(device.CreateTextureView(new TextureViewDescription(texture, format)));
                    add(usage.ToString(), name, new TextureImage(view, BitmapAlpha.PremultipliedLinear));
                }
            }
        }
        commands.End();
        device.Submit(commands).Wait();
    }

    // Pay once for the uploads and pipeline creation. Check the same image through each view before timing it.
    private static void WarmUpAndCheck(List<Case> cases, Size32 size)
    {
        var references = new Dictionary<string, byte[]>();
        foreach (var item in cases)
        {
            item.Draw(item.Many);
            item.Draw(item.One);
            if (item.Renderer is not VulkanSceneRenderer renderer) continue;
            var pixels = renderer.ReadPixels();
            if (!references.TryAdd(item.View, pixels) && !pixels.AsSpan().SequenceEqual(references[item.View]))
            {
                throw new InvalidOperationException($"Different pixels for {item.Name}, {item.View}, {size}.");
            }
        }
    }

    private static void Measure(List<Case> cases)
    {
        var order = cases.ToArray();
        var random = new Random(1);
        // Keep complete rounds. With a longer load or a slower card, fewer rounds fit in a second.
        for (var block = 0; block < Blocks; block++)
        {
            var start = Stopwatch.GetTimestamp();
            for (var round = 0; round < 2 || Stopwatch.GetElapsedTime(start).TotalSeconds < 1; round++)
            {
                // The second frame can find texels of the first still in cache. Give each order equal weight and vary the preceding texture.
                random.Shuffle(order);
                foreach (var item in order) item.OneFirst = item.Measure(oneFirst: true);
                random.Shuffle(order);
                foreach (var item in order) item.RoundTimes.Add((item.OneFirst + item.Measure(oneFirst: false)) * 0.5);
            }
            foreach (var item in cases)
            {
                item.Times.Add(Spread.Of(item.RoundTimes).Median);
                item.RoundTimes.Clear();
            }
        }
    }

    // At 2/3, sharpening can make nearest mip choose level 0. Supply level 1 ourselves and draw each without mipmaps.
    // Estimate the mix by projecting the difference from level 0 onto the difference between the two references.
    private static string CheckLevels(SkiaSceneRenderer ganesh, Bitmap bitmap, Case measured)
    {
        measured.Draw(measured.One);
        var mixed = ganesh.ReadPixels();
        var first = Read(bitmap);
        var next = Read(HalfSize(bitmap));
        long product = 0, length = 0, error = 0;
        for (var i = 0; i < mixed.Length; i++)
        {
            if (i % 4 == 3) continue;
            var difference = next[i] - first[i];
            var change = mixed[i] - first[i];
            product += change * difference;
            length += difference * difference;
            error += change * change;
        }
        if (length == 0) throw new InvalidOperationException("The two Ganesh reference images are identical.");
        var share = (double)product / length;
        var rms = Math.Sqrt(Math.Max(0, error - share * product) / (Scene.Width * Scene.Height * 3));
        var ours = ImageLevels.GetLevel(1.5, 1);
        return string.Create(CultureInfo.InvariantCulture,
            $"At 2/3, Drawing gives level 1 a share of {ours:P1}. Ganesh on noise fits a share of {share:P1} (RMS error {rms:F2} of 255 against separate draws of levels 0 and 1).");

        byte[] Read(Bitmap reference)
        {
            var draw = PaintStudy.DrawImage(ganesh, reference, Alpha, SKMipmapMode.None);
            var picture = ganesh.Canvas.CreatePicture(canvas => draw(((SkiaCanvas)canvas).Canvas));
            ganesh.Submit(picture, Matrix3x2F64.Identity);
            ganesh.Wait();
            return ganesh.ReadPixels();
        }
    }

    // Ganesh filters the encoded bytes. The noise has an even width and height, and all its pixels are opaque.
    private static Bitmap HalfSize(Bitmap source) => Bitmap.Create(ImageLevels.GetNextSize(source.Size), source.Format, source.Alpha, source, static (target, image) =>
    {
        var pixels = image.Pixels;
        var index = 0;
        for (var y = 0; y < image.Height; y += 2)
        {
            var top = pixels.Slice(y * image.Stride, image.Stride);
            var bottom = pixels.Slice((y + 1) * image.Stride, image.Stride);
            for (var x = 0; x < image.Width * 4; x += 8)
            {
                for (var i = x; i < x + 4; i++) target[index++] = (byte)((top[i] + top[i + 4] + bottom[i] + bottom[i + 4] + 2) / 4);
            }
        }
    });

    private sealed class Case(string name, string view, SceneRenderer renderer, Action<SceneCanvas> draw)
    {
        public string Name => name;
        public string View => view;
        public SceneRenderer Renderer => renderer;
        public readonly object One = renderer.Canvas.CreatePicture(draw);
        public readonly object Many = renderer.Canvas.CreatePicture(canvas =>
        {
            for (var i = 0; i < PaintStudy.Many; i++) draw(canvas);
        });
        public readonly List<double> Times = [];
        public readonly List<double> RoundTimes = [];
        public double OneFirst;

        public double Measure(bool oneFirst)
        {
            var first = Renderer.MeasureGpuTime(oneFirst ? One : Many);
            var second = Renderer.MeasureGpuTime(oneFirst ? Many : One);
            return (oneFirst ? second - first : first - second) * 1e6 / ((PaintStudy.Many - 1) * Scene.Width * Scene.Height);
        }

        public void Draw(object picture)
        {
            Renderer.Submit(picture, Matrix3x2F64.Identity);
            Renderer.Wait();
        }
    }
}
