using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using SkiaSharp;
using XenoAtom.Drawing.Benchmarks.Scenes;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Draws the scenes into memory without a GPU, with our renderer and with Skia, both on one thread.</summary>
/// <remarks>
/// Skia mixes the numbers of sRGB with 8 bits, which is its fastest way. Ours mixes linear light, or with <c>encoded</c> the same numbers as Skia. The
/// JIT makes the code for what it has seen, so measure each scene and each renderer in a process of its own.
/// </remarks>
internal static class PixelStudy
{
    private static readonly SKImageInfo s_info = new(Scene.Width, Scene.Height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());

    /// <summary>Runs the study.</summary>
    /// <param name="arguments">The name of a scene, then <c>ours</c>, <c>encoded</c> or <c>skia</c>. A folder for the pictures can follow.</param>
    public static void Run(string[] arguments)
    {
        if (arguments is not [var name, "ours" or "encoded" or "skia", ..] || Scene.CreateAll().FirstOrDefault(scene => scene.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } scene)
        {
            Console.WriteLine("pixels <scene> ours|encoded|skia [folder]");
            return;
        }

        var pixels = new byte[s_info.BytesSize];
        var (sameTime, newTime) = arguments[1] == "skia" ? MeasureSkia(scene, pixels) : MeasureOurs(scene, pixels, arguments[1] == "encoded" ? BlendSpace.EncodedSrgb : BlendSpace.Linear);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"| {scene.Name} | {arguments[1]} | {sameTime} | {newTime} |"));
        if (arguments.Length > 2)
        {
            var bitmap = new Bitmap(new(Scene.Width, Scene.Height), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear, pixels);
            File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(arguments[2]).FullName, $"{scene.Name} - {arguments[1]}.png"), bitmap.Encode(PngEncodeOptions.Default));
        }
    }

    private static (string Same, string New) MeasureOurs(Scene scene, byte[] pixels, BlendSpace blendSpace)
    {
        var options = new RenderOptions { BlendSpace = blendSpace };
        var canvas = new RecorderCanvas();
        scene.Load(canvas);
        var picture = (Picture)canvas.CreatePicture(c => scene.Draw(c, default));
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var size = new Size32(Scene.Width, Scene.Height);
        return (Measure(_ => renderer.Render(new BitmapSpan(pixels, size, s_info.RowBytes, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear), picture, options)),
            Measure(i =>
            {
                canvas.Recorder.Clear();
                scene.Draw(canvas, new(i, 0));
                renderer.Render(new BitmapSpan(pixels, size, s_info.RowBytes, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear), canvas.Recorder, options);
            }));
    }

    private static (string Same, string New) MeasureSkia(Scene scene, byte[] pixels)
    {
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        using var surface = SKSurface.Create(s_info, handle.AddrOfPinnedObject(), s_info.RowBytes);
        var canvas = new SkiaCanvas();
        scene.Load(canvas);
        var picture = canvas.CreatePicture(c => scene.Draw(c, default));
        var results = (Measure(_ =>
            {
                canvas.Begin(surface.Canvas, Matrix3x2F64.Identity);
                canvas.Draw(picture, Matrix3x2F64.Identity);
            }),
            Measure(i =>
            {
                canvas.Begin(surface.Canvas, Matrix3x2F64.Identity);
                scene.Draw(canvas, new(i, 0));
            }));
        handle.Free();
        return results;
    }

    // The median and the range of the frames after the JIT is done, in milliseconds.
    private static string Measure(Action<int> draw)
    {
        const double warmUpSeconds = 2, seconds = 4;
        var times = new List<double>();
        var total = Stopwatch.StartNew();
        for (var i = 0; total.Elapsed.TotalSeconds < warmUpSeconds + seconds || times.Count < 5; i++)
        {
            var start = Stopwatch.GetTimestamp();
            draw(i % 100);
            if (total.Elapsed.TotalSeconds >= warmUpSeconds)
            {
                times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
        }
        draw(0); // The frame of the picture that is saved, the same for both
        times.Sort();
        return string.Create(CultureInfo.InvariantCulture, $"{times[times.Count / 2]:F2} ({times[times.Count / 10]:F2} - {times[times.Count * 9 / 10]:F2})");
    }
}
