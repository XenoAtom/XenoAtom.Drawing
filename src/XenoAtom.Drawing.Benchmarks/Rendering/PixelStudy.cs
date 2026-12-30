using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using SkiaSharp;
using XenoAtom.Drawing.Benchmarks.Scenes;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Draws all kinds of frames of a scene into memory without a GPU, with our renderer or with Skia.</summary>
/// <remarks>
/// Skia mixes the numbers of sRGB with 8 bits, which is its fastest way, and uses one thread. Ours mixes linear light, or with <c>encoded</c> the same numbers as Skia. The
/// JIT makes the code for what it has seen, so measure each scene and each renderer in a process of its own.
/// </remarks>
internal static class PixelStudy
{
    private static readonly SKImageInfo s_info = new(Scene.Width, Scene.Height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());

    /// <summary>Runs the study.</summary>
    /// <param name="arguments">The name of a scene, then <c>ours</c>, <c>encoded</c> or <c>skia</c>. The number of threads of ours can follow, and a folder for the picture.</param>
    public static void Run(string[] arguments)
    {
        if (arguments is not [var name, ("ours" or "encoded" or "fast" or "fast-encoded" or "skia") and var who, .. var rest] || Scene.CreateAll().FirstOrDefault(scene => scene.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } scene)
        {
            Console.WriteLine("pixels <scene> ours|encoded|fast|fast-encoded|skia [threads] [folder]");
            return;
        }
        var threadCount = 1;
        if (rest is [var number, ..] && int.TryParse(number, CultureInfo.InvariantCulture, out threadCount))
        {
            rest = rest[1..];
        }

        var pixels = GC.AllocateArray<byte>(s_info.BytesSize, pinned: true);
        var isEncoded = who is "encoded" or "fast-encoded";
        var blurQuality = who is "fast" or "fast-encoded" ? BlurQuality.Fast : BlurQuality.Exact;
        using IPixelRenderer renderer = who == "skia" ? new SkiaPixelRenderer(pixels) : new OurPixelRenderer(pixels, Math.Max(threadCount, 1), isEncoded ? BlendSpace.EncodedSrgb : BlendSpace.Linear, blurQuality);
        if (rest is [var folder, ..])
        {
            scene.Load(renderer.Canvas);
            renderer.Draw(scene, default);
            var alpha = who is "ours" or "fast" ? BitmapAlpha.PremultipliedLinear : BitmapAlpha.PremultipliedEncoded;
            var bitmap = new Bitmap(new(Scene.Width, Scene.Height), BitmapFormat.Rgba8Srgb, alpha, pixels);
            File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(folder).FullName, $"{scene.Name} - {who}.png"), bitmap.Encode(PngEncodeOptions.Default));
        }

        Console.WriteLine("| Scene | Renderer | Frame | Median in ms | 95 % | Bytes for each frame |");
        Console.WriteLine("|---|---|---|--:|--:|--:|");
        foreach (var kind in scene.Kinds)
        {
            var (time, high, bytes) = Measure(renderer, scene, kind);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"| {scene.Name} | {who}, {threadCount} | {kind} | {time.ToString("F2")} | {high:F2} | {bytes:N0} |"));
        }
    }

    // The time of the frames after the JIT is done, and what all threads allocate in them. What a program does before the first frame of a page does not count.
    private static (Spread Time, double High, long Bytes) Measure(IPixelRenderer renderer, Scene scene, FrameKind kind)
    {
        const double warmUpSeconds = 1, seconds = 2;
        scene.Load(renderer.Canvas);
        var picture = renderer.Canvas.CreatePicture(canvas => scene.Draw(canvas, default));
        var times = new List<double>(100_000);
        var (total, bytes) = (Stopwatch.StartNew(), 0L);
        for (var i = 0; total.Elapsed.TotalSeconds < warmUpSeconds + seconds || times.Count < 5; i++)
        {
            if (kind == FrameKind.First)
            {
                renderer.Canvas.FreeLastLoad();
                scene.Load(renderer.Canvas);
                picture = renderer.Canvas.CreatePicture(canvas => scene.Draw(canvas, default));
            }
            var bytesBefore = GC.GetTotalAllocatedBytes(precise: true);
            var start = Stopwatch.GetTimestamp();
            if (scene.TryGetFrame(kind, i, out var frame, out var matrix))
            {
                renderer.Draw(scene, frame);
            }
            else
            {
                renderer.Draw(picture, matrix);
            }
            var time = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (total.Elapsed.TotalSeconds >= warmUpSeconds)
            {
                times.Add(time);
                bytes += GC.GetTotalAllocatedBytes(precise: true) - bytesBefore;
            }
        }
        return (Spread.Of(times), Spread.GetHigh(times), bytes / times.Count);
    }

    // Draws into the same pixels again and again.
    private interface IPixelRenderer : IDisposable
    {
        SceneCanvas Canvas { get; }

        void Draw(Scene scene, SceneFrame frame);

        void Draw(object picture, in Matrix3x2F64 matrix);
    }

    private sealed class OurPixelRenderer(byte[] pixels, int threadCount, BlendSpace blendSpace, BlurQuality blurQuality) : IPixelRenderer
    {
        private readonly RecorderCanvas _canvas = new();
        private readonly BitmapRenderer _renderer = new() { MaxThreads = threadCount };

        private readonly BitmapAlpha _alpha = blendSpace.IsEncoded() ? BitmapAlpha.PremultipliedEncoded : BitmapAlpha.PremultipliedLinear;

        private BitmapSpan Target => new(new(Scene.Width, Scene.Height), BitmapFormat.Rgba8Srgb, _alpha, pixels, s_info.RowBytes);

        public SceneCanvas Canvas => _canvas;

        public void Draw(Scene scene, SceneFrame frame)
        {
            _canvas.Recorder.Clear();
            scene.Draw(_canvas, frame);
            _renderer.Render(Target, _canvas.Recorder, new RenderOptions { BlendSpace = blendSpace, BlurQuality = blurQuality });
        }

        public void Draw(object picture, in Matrix3x2F64 matrix) => _renderer.Render(Target, (Picture)picture, new RenderOptions { BlendSpace = blendSpace, BlurQuality = blurQuality, Transform = matrix });

        public void Dispose()
        {
        }
    }

    private sealed class SkiaPixelRenderer(byte[] pixels) : IPixelRenderer
    {
        private readonly SkiaCanvas _canvas = new();
        private readonly SKSurface _surface = SKSurface.Create(s_info, Marshal.UnsafeAddrOfPinnedArrayElement(pixels, 0), s_info.RowBytes);

        public SceneCanvas Canvas => _canvas;

        public void Draw(Scene scene, SceneFrame frame)
        {
            _canvas.Begin(_surface.Canvas, Matrix3x2F64.Identity);
            scene.Draw(_canvas, frame);
        }

        public void Draw(object picture, in Matrix3x2F64 matrix)
        {
            _canvas.Begin(_surface.Canvas, matrix);
            _canvas.Draw(picture, Matrix3x2F64.Identity);
        }

        public void Dispose()
        {
            _canvas.Dispose();
            _surface.Dispose();
        }
    }
}
