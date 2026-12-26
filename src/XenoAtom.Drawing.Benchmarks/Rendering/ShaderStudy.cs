using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SkiaSharp;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// The parts of the command "shaders". For each paint, all shaders that could draw it take turns: the ones of the renderer today, and lean ones
/// without the code for rare paints. It also compares their pixels, because a frame draws with the shader that is there already.
/// </summary>
internal static class ShaderStudy
{
    private const int Many = 20;
    private const string Areas = "Large area";
    private const string Shapes = "Small shapes";
    private const string Ganesh = "Skia Ganesh";
    private const string ColorScene = "color";
    private const string LayerScene = "layer";
    private const string OnePieceScene = "two colors";

    private static readonly (string Part, string Scene)[] s_parts =
    [
        ("One color", ColorScene), ("Two colors", OnePieceScene), ("Two colors mixed as sRGB", "two colors, sRGB"), ("8 stops", "8 stops"), ("Radial", "radial"), ("Sweep", "sweep"),
        ("Image", "image"), ("Image enlarged", "image, 3 times as large"), ("Image reduced", "image, 2/3 as large"), ("Layer", LayerScene),
    ];

    public static readonly byte[] Area = StudyShaders.Shaders.Area_frag.ToArray();
    public static readonly byte[] AreaLean = StudyShaders.Shaders.AreaLean_frag.ToArray();
    public static readonly byte[] AreaWithImages = StudyShaders.Shaders.AreaWithImages_frag.ToArray();
    public static readonly byte[] AreaPlainImages = StudyShaders.Shaders.AreaPlainImages_frag.ToArray();
    public static readonly byte[] AreaLayers = StudyShaders.Shaders.AreaLayers_frag.ToArray();
    public static readonly byte[] Solid = StudyShaders.Shaders.Solid_frag.ToArray();
    public static readonly byte[] SolidLean = StudyShaders.Shaders.SolidLean_frag.ToArray();
    public static readonly byte[] SolidWithImages = StudyShaders.Shaders.SolidWithImages_frag.ToArray();
    public static readonly byte[] SolidWithPlainImages = StudyShaders.Shaders.SolidWithPlainImages_frag.ToArray();
    public static readonly byte[] Shape = StudyShaders.Shaders.Shape_frag.ToArray();
    public static readonly byte[] ShapeLean = StudyShaders.Shaders.ShapeLean_frag.ToArray();
    public static readonly byte[] ShapeWithImages = StudyShaders.Shaders.ShapeWithImages_frag.ToArray();
    public static readonly byte[] ShapeWithPlainImages = StudyShaders.Shaders.ShapeWithPlainImages_frag.ToArray();

    /// <summary>Gets or sets whether this process has the command "shaders", so that only these parts run.</summary>
    public static bool IsCommand { get; set; }

    /// <summary>Gets the names of all parts, in the order in which they run.</summary>
    public static string[] GetParts() => [GpuStudy.ClockPart, SkiaSceneRenderer.GetName(0), .. s_parts.Select(part => part.Part), NewPipelineStudy.Part];

    /// <summary>Gets whether a part of a GPU is one of this study, and measures a paint.</summary>
    public static bool Has(string part) => s_parts.Any(item => item.Part == part);

    /// <summary>Measures a paint.</summary>
    public static void Measure(GraphicsDevice device, PartRequest request, PartResult result)
    {
        const double maxSeconds = 2;
        var (blocks, maxRounds, minRounds) = request.IsQuick ? (1, 1, 1) : (5, 8, 3);
        var scene = s_parts.First(item => item.Part == request.Name).Scene;
        var frames = new Frames(device);
        var clock = new VulkanGpuClock(device, GpuLoad.Layers);
        var items = new List<Item>();
        foreach (var variant in GetVariants(scene))
        {
            var draw = frames.Create(variant, scene);
            items.Add(new(variant.Group, variant.Name, layers => clock.Measure(() => draw(layers))) { GetPixels = variant.HasSamePixels ? () => frames.GetPixels(draw) : null });
        }
        AddSkia(device, frames, scene, request, result, items);

        foreach (var item in items)
        {
            item.Measure(1); // Some drivers finish a pipeline only when it is used
        }
        for (var block = 0; block < blocks; block++)
        {
            var times = items.Select(_ => (One: new List<double>(), All: new List<double>())).ToArray();
            var start = Stopwatch.GetTimestamp();
            for (var round = 0; round < maxRounds && (round < minRounds || Stopwatch.GetElapsedTime(start).TotalSeconds < maxSeconds); round++)
            {
                for (var i = 0; i < items.Count; i++)
                {
                    var index = round % 2 == 0 ? i : items.Count - 1 - i;
                    times[index].One.Add(items[index].Measure(1));
                    times[index].All.Add(items[index].Measure(Many + 1));
                }
            }
            for (var i = 0; i < items.Count; i++)
            {
                items[i].Times.Add((GetTime(times[i].All) - GetTime(times[i].One)) / Many);
            }
        }
        (result.Title, result.Text) = ($"The shaders for: {scene}", Format(items));
    }

    private static double GetTime(List<double> times) => times.Order().ElementAt(times.Count / 4) * 1e6 / (Scene.Width * Scene.Height);

    private static string Format(List<Item> items)
    {
        var text = new MarkdownText();
        text.AddHeader(["Shader", "ns for each pixel of a further layer", "Blocks apart by", "Against today", "In each block", "Times Ganesh", "Pixels that differ from the first row"], labels: 1);
        var ganesh = items.FirstOrDefault(item => item.Group == Ganesh);
        var pixels = items[0].GetPixels!();
        foreach (var item in items)
        {
            var today = items.First(other => other.Group == item.Group);
            var time = Spread.Of(item.Times);
            var change = Spread.Of(item.Times.Zip(today.Times, (one, other) => one / other - 1));
            var (against, inEachBlock) = item == today ? ("", "") : (Format(change.Median), $"{Format(change.Least)} to {Format(change.Most)}");
            var timesGanesh = ganesh is null || item == ganesh ? "" : (time.Median / Spread.Of(ganesh.Times).Median).ToString("F2", CultureInfo.InvariantCulture);
            text.AddLine(string.Create(CultureInfo.InvariantCulture, $"| {item.Group}: {item.Name} | {time.ToString("F4")} | {(time.Most - time.Least) / time.Median * 100:F1} % | {against} | {inEachBlock} | {timesGanesh} | {(item == items[0] || item.GetPixels is null ? "" : Compare(pixels, item.GetPixels()))} |"));
        }
        return text.ToString();

        static string Format(double change) => string.Create(CultureInfo.InvariantCulture, $"{change * 100:+0.0;-0.0;0.0} %");

        // At the edges of an image, today's shader mixes the pixels itself, and the lean one lets the texture unit do it.
        static string Compare(byte[] pixels, byte[] others)
        {
            const int edge = 4;
            var (count, inside, largest) = (0, 0, 0);
            for (var i = 0; i < pixels.Length; i += 4)
            {
                var difference = 0;
                for (var j = i; j < i + 4; j++)
                {
                    difference = Math.Max(difference, Math.Abs(pixels[j] - others[j]));
                }
                if (difference > 0)
                {
                    var (x, y) = (i / 4 % Scene.Width, i / 4 / Scene.Width);
                    count++;
                    inside += Math.Min(Math.Min(x, Scene.Width - 1 - x), Math.Min(y, Scene.Height - 1 - y)) >= edge ? 1 : 0;
                    largest = Math.Max(largest, difference);
                }
            }
            return count == 0 ? "0" : string.Create(CultureInfo.InvariantCulture, $"{count}, by up to {largest} of 255, {(inside == 0 ? "all at an edge" : $"**{inside} of them not at an edge**")}");
        }
    }

    // The first one of each group is the one of the renderer today.
    private static IEnumerable<Variant> GetVariants(string scene)
    {
        const string perPixel = "lean, but each pixel reads which paint it has";
        const string skiaTarget = "lean, in a target without sRGB, as the one of Skia";
        const string rare = "the shader for everything, which a frame with a rare paint has";
        if (scene == ColorScene)
        {
            yield return new(Areas, "today", new(Area, StudyKind.Area, "0000"));
            yield return new(Areas, "in a target without sRGB, as the one of Skia", new(Area, StudyKind.Area, "0000")) { IsEncoded = true };
            yield return new(Shapes, "today, in a frame with only colors", new(Shape, StudyKind.Shape, "0000"));
            yield return new(Shapes, "today, in a frame with gradients", new(Shape, StudyKind.Shape, "1000"));
            yield return new(Shapes, "lean, in a frame with gradients", new(ShapeLean, StudyKind.Shape, "1000"));
            yield return new(Shapes, "today, in a frame with images", new(ShapeWithImages, StudyKind.Shape, "1000", StudyImages.Array));
            yield return new(Shapes, "lean, in a frame with images", new(ShapeWithPlainImages, StudyKind.Shape, "1000", StudyImages.Array));
            yield return new(Shapes, rare, new(ShapeWithImages, StudyKind.Shape, "1100", StudyImages.Array));
        }
        else if (scene == LayerScene)
        {
            yield return new(Areas, "today", new(AreaWithImages, StudyKind.Area, "1000", StudyImages.Array));
            yield return new(Areas, "lean, for images and layers", new(StudyShaders.Shaders.AreaPlainImagesAndLayers_frag.ToArray(), StudyKind.Area, "1000", StudyImages.Array));
            yield return new(Areas, "only layers", new(AreaLayers, StudyKind.Area, "1000", StudyImages.Array));
            yield return new(Shapes, "today", new(ShapeWithImages, StudyKind.Shape, "1000", StudyImages.Array));
            yield return new(Shapes, "lean", new(ShapeWithPlainImages, StudyKind.Shape, "1000", StudyImages.Array));
            yield return new(Shapes, rare, new(ShapeWithImages, StudyKind.Shape, "1100", StudyImages.Array));
        }
        else if (scene.StartsWith("image", StringComparison.Ordinal))
        {
            yield return new(Areas, "today", new(AreaWithImages, StudyKind.Area, "1000", StudyImages.Array));
            yield return new(Areas, "lean", new(AreaPlainImages, StudyKind.Area, "1000", StudyImages.Array));
            yield return new(Areas, "lean, with one texture and no array", new(StudyShaders.Shaders.AreaPlainImage_frag.ToArray(), StudyKind.Area, "1000", StudyImages.One));
            yield return new(Areas, "lean, with one texture, and the paint in a uniform buffer", new(StudyShaders.Shaders.AreaPlainImageUniform_frag.ToArray(), StudyKind.Area, "1000", StudyImages.One));
            yield return new(Areas, perPixel, new(SolidWithPlainImages, StudyKind.Solid, "1000", StudyImages.Array));
            yield return new(Areas, skiaTarget, new(AreaPlainImages, StudyKind.Area, "1000", StudyImages.Array)) { IsEncoded = true };
            yield return new(Shapes, "today", new(ShapeWithImages, StudyKind.Shape, "1000", StudyImages.Array));
            yield return new(Shapes, "lean", new(ShapeWithPlainImages, StudyKind.Shape, "1000", StudyImages.Array));
            yield return new(Shapes, "lean, with one texture and no array", new(StudyShaders.Shaders.ShapeWithPlainImage_frag.ToArray(), StudyKind.Shape, "1000", StudyImages.One));
            yield return new(Shapes, rare, new(ShapeWithImages, StudyKind.Shape, "1100", StudyImages.Array));
        }
        else
        {
            var constants = scene == OnePieceScene ? "1001" : "1000";
            yield return new(Areas, "today", new(Area, StudyKind.Area, constants));
            yield return new(Areas, "lean", new(AreaLean, StudyKind.Area, constants));
            yield return new(Areas, "lean, with the paint in a uniform buffer", new(StudyShaders.Shaders.AreaLeanUniform_frag.ToArray(), StudyKind.Area, constants, StudyImages.One));
            yield return new(Areas, perPixel, new(SolidLean, StudyKind.Solid, constants));
            yield return new(Areas, skiaTarget, new(AreaLean, StudyKind.Area, constants)) { IsEncoded = true };
            yield return new(Areas, "lean, without the pattern against bands", new(StudyShaders.Shaders.AreaLeanWithoutPattern_frag.ToArray(), StudyKind.Area, constants)) { HasPattern = false };
            yield return new(Shapes, "today", new(Shape, StudyKind.Shape, "1000"));
            yield return new(Shapes, "lean", new(ShapeLean, StudyKind.Shape, "1000"));
            yield return new(Shapes, "today, in a frame with images", new(ShapeWithImages, StudyKind.Shape, "1000", StudyImages.Array));
            yield return new(Shapes, "lean, in a frame with images", new(ShapeWithPlainImages, StudyKind.Shape, "1000", StudyImages.Array));
            yield return new(Shapes, rare, new(ShapeWithImages, StudyKind.Shape, "1100", StudyImages.Array));
        }
    }

    // The same over the whole target. Our gradients always have a pattern against bands, so the first row of Skia has its own one.
    private static void AddSkia(GraphicsDevice device, Frames frames, string scene, PartRequest request, PartResult result, List<Item> items)
    {
        if (scene == LayerScene || request.Without.Contains(Ganesh))
        {
            return;
        }
        var renderers = SceneRenderer.CreateAll(device, [.. SceneRenderer.All.Skip(1).Select(renderer => renderer.Name).Where(name => name != Ganesh)], result.Notes.Add);
        if (renderers.OfType<SkiaSceneRenderer>().FirstOrDefault() is not { } skia)
        {
            return;
        }
        var target = new SKRect(0, 0, Scene.Width, Scene.Height);
        switch (frames.Sources[scene])
        {
            case Gradient gradient:
                foreach (var hasPattern in (ReadOnlySpan<bool>)[true, false])
                {
                    var paint = new SKPaint { Shader = PaintStudy.CreateShader(gradient), IsDither = hasPattern };
                    Add(hasPattern ? "with its pattern against bands" : "without it", canvas => canvas.DrawRect(target, paint));
                }
                break;
            case Bitmap bitmap:
                var (image, opacity) = (skia.CreateImage(bitmap), new SKPaint { Color = SKColors.Black.WithAlpha(128) });
                Add("", canvas => canvas.DrawImage(image, target, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), opacity));
                break;
            default:
                var color = new SKPaint { Color = SKColors.Red.WithAlpha(128) };
                Add("", canvas => canvas.DrawRect(target, color));
                break;
        }

        void Add(string name, Action<SKCanvas> draw)
        {
            var pictures = new[] { 1, Many + 1 }.ToDictionary(layers => layers, layers => skia.Canvas.CreatePicture(canvas =>
            {
                for (var i = 0; i < layers; i++)
                {
                    draw(((SkiaCanvas)canvas).Canvas);
                }
            }));
            items.Add(new(Ganesh, name.Length == 0 ? "the same" : name, layers => skia.MeasureGpuTime(pictures[layers])));
        }
    }

    /// <summary>A shader that could draw a paint.</summary>
    private sealed record Variant(string Group, string Name, StudyPipeline Pipeline)
    {
        /// <summary>Gets whether the target has no conversion to sRGB.</summary>
        public bool IsEncoded { get; init; }

        /// <summary>Gets whether it has all that the renderer needs.</summary>
        public bool HasPattern { get; init; } = true;

        /// <summary>Gets whether it must draw exactly what the first one draws.</summary>
        public bool HasSamePixels => !IsEncoded && HasPattern;
    }

    private sealed record Item(string Group, string Name, Func<int, double> Measure)
    {
        /// <summary>Gets a function that draws one layer and reads it, or null if its pixels are others.</summary>
        public Func<byte[]>? GetPixels { get; init; }

        /// <summary>Gets the time of each block.</summary>
        public List<double> Times { get; } = [];
    }

    // All that the variants have in common. It lives as long as the process.
    private sealed class Frames
    {
        private readonly GraphicsDevice _device;
        private readonly StudyPipelines _pipelines;
        private readonly CommandBuffer _commands;
        private readonly DeviceBuffer _instances, _clips, _nothing, _paints, _stops, _uniformPaints;
        private readonly Dictionary<string, (DeviceBuffer Draws, Vector4 Color)> _scenes = [];
        private readonly Dictionary<string, TextureView> _textures = [];
        private readonly Dictionary<PixelFormat, (Texture Texture, Framebuffer Framebuffer)> _targets = [];

        public Frames(GraphicsDevice device)
        {
            _device = device;
            _pipelines = new(device, salt: null);
            _commands = device.CreateCommandBuffer();

            // The layers are rectangles of one color, and each scene gives them another paint.
            var recorder = new PictureRecorder();
            for (var i = 0; i <= Many; i++)
            {
                recorder.FillRect(new(0, 0, Scene.Width, Scene.Height), Colors.Red.WithAlpha(0.5f));
            }
            var frame = new FrameBuilder(new TileCache(new TileBatch(TileBuilder.MaxEdgesPerTile)));
            frame.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, Scene.Width, Scene.Height), hasDepth: false);
            _instances = CreateBuffer<GpuInstance>(frame.Instances.AsSpan());
            _clips = CreateBuffer<GpuClip>(frame.Clips.AsSpan());
            _nothing = CreateBuffer<GpuShape>([default]);

            var paints = new PaintTable(1 << 27, hasPieces: true);
            paints.Begin(isEncoded: false, isClipped: true, bits: 8);
            AddScene(ColorScene, -1, 0);
            PointF64 center = new(Scene.Width * 0.5, Scene.Height * 0.5);
            Color red = Colors.Red.WithAlpha(0.5f), blue = Colors.Blue.WithAlpha(0.5f);
            var stops = Enumerable.Range(0, 8).Select(i => new GradientStop((i + 0.5) / 8, Color.FromLinear(i % 3 * 0.5f, i % 5 * 0.25f, i % 2, 0.5f))).ToArray();
            AddGradient(OnePieceScene, new LinearGradient(default, center, red, blue));
            AddGradient("two colors, sRGB", new LinearGradient(default, center, red, blue) { Interpolation = ColorInterpolation.EncodedSrgb });
            AddGradient("8 stops", new LinearGradient(default, center, stops));
            AddGradient("radial", new RadialGradient(center, Scene.Width * 0.5, stops));
            AddGradient("sweep", new SweepGradient(center, stops));
            AddImage("image", 1);
            AddImage("image, 3 times as large", 1 / 3.0);
            AddImage("image, 2/3 as large", 1.5);
            AddLayer();
            _paints = CreateBuffer<GpuPaint>(paints.Paints.AsSpan());
            _stops = CreateBuffer<GpuGradientStop>(paints.Stops.AsSpan());
            var uniform = new GpuPaint[32];
            paints.Paints.AsSpan().CopyTo(uniform);
            _uniformPaints = device.CreateBuffer(new BufferDescription((uint)(Unsafe.SizeOf<GpuPaint>() * uniform.Length), BufferUsage.UniformBuffer));
            device.UpdateBuffer<GpuPaint>(_uniformPaints, 0, uniform);

            void AddGradient(string name, Gradient gradient)
            {
                Sources.Add(name, gradient);
                AddScene(name, paints.Add(gradient, Matrix3x2F64.Identity), 1);
            }

            void AddScene(string name, int paint, float opacity)
            {
                var draws = frame.Draws.AsSpan().ToArray();
                if (paint >= 0)
                {
                    foreach (ref var draw in draws.AsSpan())
                    {
                        draw = new(new(paint, 0, 0, -opacity), new(draw.X, draw.Y), (int)draw.Clip, draw.Weight);
                    }
                }
                _scenes.Add(name, (CreateBuffer<GpuDraw>(draws), draws[0].Color));
                Sources.TryAdd(name, "");
            }

            void AddImage(string name, double scale)
            {
                var bitmap = BenchmarkImages.CreatePhoto(new((int)(Scene.Width * scale), (int)(Scene.Height * scale)));
                Sources.Add(name, bitmap);
                var levels = 1 + BitOperations.Log2((uint)Math.Max(bitmap.Size.Width, bitmap.Size.Height));
                var image = new ImagePlace(default, bitmap.Size, levels, hasExtendedRange: false);
                var matrix = Matrix3x2F64.CreateScale((double)bitmap.Size.Width / Scene.Width, (double)bitmap.Size.Height / Scene.Height);
                paints.Paints.Add(Unsafe.BitCast<GpuImage, GpuPaint>(GpuImage.Create(image, bitmap, new(PointF64.Zero, bitmap.Size), matrix, ImageFilter.LinearMipmap, ImageTile.Clamp, ImageTile.Clamp, paints.Target)));
                AddScene(name, paints.Paints.Count - 1, 0.5f);

                // As in the renderer: shaders also write it, with another format.
                AddTexture(name, PixelFormat.R8_G8_B8_A8_UNorm, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.Sampled | TextureUsage.Storage | TextureUsage.MutableFormat, bitmap.Size, levels, bitmap.Pixels.ToArray());
            }

            // A finished layer, as FrameBuilder.Layers adds it. Its page is the target.
            void AddLayer()
            {
                paints.Paints.Add(ImagePaints.AsPaint(new() { Flags = (uint)GpuPaintKind.Layer | (uint)paints.Target << 16 }));
                AddScene(LayerScene, paints.Paints.Count - 1, 0.5f);
                var random = new Random(1);
                var pixels = new byte[Scene.Width * Scene.Height * 8];
                foreach (ref var value in MemoryMarshal.Cast<byte, Half>(pixels))
                {
                    value = (Half)(random.NextDouble() * 0.5);
                }
                AddTexture(LayerScene, PixelFormat.R16_G16_B16_A16_Float, PixelFormat.R16_G16_B16_A16_Float, TextureUsage.Sampled | TextureUsage.RenderTarget, new(Scene.Width, Scene.Height), 1, pixels);
            }
        }

        /// <summary>Gets the gradient or the bitmap of each scene, for the other renderer.</summary>
        public Dictionary<string, object> Sources { get; } = [];

        /// <summary>Creates a function that draws layers over the whole target.</summary>
        public Func<int, SubmissionToken> Create(Variant variant, string scene)
        {
            var framebuffer = GetTarget(variant.IsEncoded ? PixelFormat.R8_G8_B8_A8_UNorm : PixelFormat.R8_G8_B8_A8_UNorm_SRgb).Framebuffer;
            var pipeline = _pipelines.Create(variant.Pipeline, framebuffer.OutputDescription);
            var (draws, color) = _scenes[scene];
            BindableResource texture = _textures.TryGetValue(scene, out var view) ? view : _pipelines.NoAtlas;
            return layers =>
            {
                _commands.Begin(CommandBufferBeginFlags.OneTime);
                _commands.SetFramebuffer(framebuffer);
                _commands.SetFullViewports();
                _commands.SetFullScissorRects();
                _commands.ClearColorTarget(0, RgbaFloat.White);
                _commands.SetPipeline(pipeline);
                var constants = new GpuConstants(2f / Scene.Width, 2f / Scene.Height, 0, layers - 1);
                if (variant.Pipeline.Kind == StudyKind.Area)
                {
                    _commands.PushConstant(ShaderStages.Vertex | ShaderStages.Fragment, new GpuAreaConstants(constants, color));
                }
                else
                {
                    _commands.PushConstant(ShaderStages.Vertex, constants);
                }
                _commands.SetGraphicsResources(0, _instances, draws, _clips, _nothing, _nothing, _pipelines.NoAtlas, _paints, _stops);
                if (variant.Pipeline.Images == StudyImages.Array)
                {
                    _commands.SetGraphicsResources(1, _device.LinearSampler, texture);
                }
                else if (variant.Pipeline.Images == StudyImages.One)
                {
                    _commands.SetGraphicsResources(1, _device.LinearSampler, texture, _uniformPaints);
                }
                _commands.Draw(4, (uint)layers, 0, 0);
                _commands.End();
                return _device.Submit(_commands);
            };
        }

        /// <summary>Draws one layer, and gets its pixels.</summary>
        public unsafe byte[] GetPixels(Func<int, SubmissionToken> draw)
        {
            draw(1).Wait();
            var texture = GetTarget(PixelFormat.R8_G8_B8_A8_UNorm_SRgb).Texture;
            using var staging = _device.CreateTexture(TextureDescription.Texture2D(Scene.Width, Scene.Height, 1, 1, texture.Format, TextureUsage.Staging));
            _commands.Begin(CommandBufferBeginFlags.OneTime);
            _commands.CopyTexture(texture, staging);
            _commands.End();
            _device.Submit(_commands).Wait();
            var mapped = _device.Map(staging, MapMode.Read);
            var pixels = new byte[Scene.Width * Scene.Height * 4];
            for (var y = 0; y < Scene.Height; y++)
            {
                new ReadOnlySpan<byte>((byte*)mapped.Data + y * mapped.RowPitch, Scene.Width * 4).CopyTo(pixels.AsSpan(y * Scene.Width * 4));
            }
            _device.Unmap(staging);
            return pixels;
        }

        private (Texture Texture, Framebuffer Framebuffer) GetTarget(PixelFormat format)
        {
            if (!_targets.TryGetValue(format, out var target))
            {
                var texture = _device.CreateTexture(TextureDescription.Texture2D(Scene.Width, Scene.Height, 1, 1, format, TextureUsage.RenderTarget));
                target = (texture, _device.CreateFramebuffer(new FramebufferDescription(null, texture)));
                _targets.Add(format, target);
            }
            return target;
        }

        private void AddTexture(string name, PixelFormat format, PixelFormat readFormat, TextureUsage usage, Size32 size, int levels, byte[] pixels)
        {
            var texture = _device.CreateTexture(TextureDescription.Texture2D((uint)size.Width, (uint)size.Height, (uint)levels, 1, format, usage));
            for (var level = 0; level < levels; level++)
            {
                _device.UpdateTexture<byte>(texture, pixels, 0, 0, 0, (uint)size.Width, (uint)size.Height, 1, (uint)level, 0);
                if (level < levels - 1)
                {
                    // Only the time matters, so every second pixel is good enough.
                    var next = new Size32(Math.Max(size.Width / 2, 1), Math.Max(size.Height / 2, 1));
                    var from = MemoryMarshal.Cast<byte, uint>(pixels);
                    var to = new byte[next.Width * next.Height * 4];
                    var target = MemoryMarshal.Cast<byte, uint>(to);
                    for (var i = 0; i < target.Length; i++)
                    {
                        target[i] = from[Math.Min(i / next.Width * 2, size.Height - 1) * size.Width + Math.Min(i % next.Width * 2, size.Width - 1)];
                    }
                    (size, pixels) = (next, to);
                }
            }
            _textures.Add(name, _device.CreateTextureView(new TextureViewDescription(texture, readFormat)));
        }

        private DeviceBuffer CreateBuffer<T>(ReadOnlySpan<T> values) where T : unmanaged
        {
            var buffer = _device.CreateBuffer(new BufferDescription((uint)(Unsafe.SizeOf<T>() * values.Length), BufferUsage.StructuredBufferReadOnly));
            _device.UpdateBuffer(buffer, 0, values);
            return buffer;
        }
    }
}
