using System.Globalization;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Draws each scene once with each renderer, and says how far the picture is from ours. A renderer that draws something else is not worth a comparison.</summary>
internal static class PictureStudy
{
    // Ours mixes colors in linear light and Skia does not, so a transparent color can differ by some tens of steps.
    private const int LargeDifference = 64;

    public static void Run(string[] arguments)
    {
        string? images = null;
        if (arguments is [.. var before, "--images", var folder])
        {
            images = Directory.CreateDirectory(folder).FullName;
            arguments = before;
        }
        var isDebug = arguments.Contains("--debug");
        var names = arguments.Except(["--debug"]).ToArray();

        using var manager = GraphicsManager.Create(new GraphicsManagerOptions(isDebug));
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        Console.WriteLine($"{device.Adapter.DeviceName}, the difference from the picture of our renderer");
        Console.WriteLine("| Scene | Renderer | Mean, in steps of 255 | Pixels that are far away |");
        Console.WriteLine("|---|---|--:|--:|");
        Action<string> reportMissing = Console.Error.WriteLine;
        foreach (var name in Scene.CreateAll().Select(scene => scene.Name).Where(name => names.Length == 0 || names.Contains(name, StringComparer.OrdinalIgnoreCase)))
        {
            var renderers = SceneRenderer.CreateAll(device, [], reportMissing);
            reportMissing = _ => { };
            foreach (var difference in Compare(name, [.. renderers.Select(renderer =>
            {
                var scene = Scene.CreateAll().First(scene => scene.Name == name);
                scene.Load(renderer.Canvas);
                return (renderer, renderer.Canvas.CreatePicture(canvas => scene.Draw(canvas, default)));
            })], images))
            {
                Console.WriteLine($"| {name} | {difference.Renderer} | {difference.Format()} |");
            }
            foreach (var renderer in renderers)
            {
                renderer.Dispose();
            }
        }
    }

    /// <summary>Draws the same content with several renderers, and compares each picture with the first one.</summary>
    /// <param name="name">What is drawn.</param>
    /// <param name="items">The renderers, each with a picture of its own.</param>
    /// <param name="images">The folder for the pictures, or null.</param>
    public static List<PictureDifference> Compare(string name, (SceneRenderer Renderer, object Picture)[] items, string? images = null)
    {
        var result = new List<PictureDifference>();
        byte[]? first = null;
        foreach (var (renderer, picture) in items)
        {
            renderer.Submit(picture, Matrix3x2F64.Identity);
            renderer.Wait();
            var pixels = renderer.ReadPixels();
            first ??= pixels;
            var (sum, count) = (0L, 0);
            for (var i = 0; i < pixels.Length; i += 4)
            {
                var (red, green, blue) = (Math.Abs(first[i] - pixels[i]), Math.Abs(first[i + 1] - pixels[i + 1]), Math.Abs(first[i + 2] - pixels[i + 2]));
                sum += red + green + blue;
                count += Math.Max(red, Math.Max(green, blue)) > LargeDifference ? 1 : 0;
            }
            result.Add(new(name, renderer.Name, sum / (pixels.Length * 0.75), count / (pixels.Length * 0.25)));
            if (images is not null)
            {
                renderer.Save(Path.Combine(images, $"{name} - {renderer.Name}.png"));
            }
        }
        return result;
    }
}

/// <summary>How far a picture is from the one of our renderer.</summary>
/// <param name="Name">What was drawn.</param>
/// <param name="Renderer">Who drew it.</param>
/// <param name="Mean">The mean difference of a component, in steps of 255.</param>
/// <param name="Share">The share of the pixels with a large difference.</param>
internal sealed record PictureDifference(string Name, string Renderer, double Mean, double Share)
{
    /// <summary>Gets two cells of a table.</summary>
    public string Format() => string.Create(CultureInfo.InvariantCulture, $"{Mean:F2} | {Share * 100:F2} %");
}
