using System.Globalization;
using SkiaSharp;
using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;
using XenoAtom.Drawing.Vulkan.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Compares the edges of all renderers with the exact coverage of each pixel, so that their times can be judged.</summary>
/// <remarks>
/// The shapes are white on black, and the numbers of sRGB are mixed. So a component of a pixel is its coverage, in steps of 255. Each shape has
/// an area of its own: no renderer knows what two shapes cover together in a pixel.
/// </remarks>
internal static class EdgeStudy
{
    private const int AreaWidth = 128;
    private const int AreaHeight = 64;

    // How far the lines of the reference can be from the curves, in pixels
    private const double Precision = 1.0 / 1024;

    // A renderer draws lines instead of a curve, and a pixel can only be exact without one.
    private static readonly (string Name, Func<RandomNumbers, Shape> Create)[] s_kinds =
    [
        ("Shapes with straight sides", random => CreateOutline(random, hasCurves: false)), ("Shapes with curves", random => CreateOutline(random, hasCurves: true)),
        ("Paths that cross themselves", CreateCrossing),
        ("Strokes of 0.5 to 1 pixel", random => CreateStroke(random, random.Next(0.5, 1))), ("Strokes of 1 to 2 pixels", random => CreateStroke(random, random.Next(1, 2))),
        ("Text of 8 to 16 pixels", CreateWord),
    ];

    /// <summary>Runs the study.</summary>
    /// <param name="arguments"><c>--no-gpu</c> leaves out the renderers that need one.</param>
    public static void Run(string[] arguments)
    {
        var contents = s_kinds.Select(kind => new Content(kind.Create)).ToArray();
        Console.WriteLine($"The error at the edges in steps of 255: the mean, what 99 % of the pixels stay below, and the largest one. {contents[0].Shapes.Length} shapes of each kind");
        Console.WriteLine($"| Renderer | {string.Join(" | ", s_kinds.Select(kind => kind.Name))} |");
        Console.WriteLine($"|---|{string.Concat(s_kinds.Select(_ => "--:|"))}");
        Write("The exact coverage with 8 bits", content => [.. content.Exact.SelectMany(value => Enumerable.Repeat((byte)Math.Round(value * 255), 4))]);
        Write("XenoAtom without a GPU", DrawOurs);
        Write("Skia without a GPU", DrawSkia);
        if (arguments.Contains("--no-gpu"))
        {
            return;
        }

        using var manager = GraphicsManager.Create();
        using var device = GpuChoice.GetAdapter(manager).CreateDevice();
        string[] linear = [VulkanSceneRenderer.GetName(true, BlendSpace.Linear), VulkanSceneRenderer.GetName(false, BlendSpace.Linear)];
        foreach (var renderer in SceneRenderer.CreateAll(device, linear, Console.Error.WriteLine))
        {
            Write(renderer.Name, content =>
            {
                renderer.Submit(renderer.Canvas.CreatePicture(content.Draw), Matrix3x2F64.Identity);
                renderer.Wait();
                return renderer.ReadPixels();
            });
            renderer.Dispose();
        }

        void Write(string name, Func<Content, byte[]> draw) => Console.WriteLine($"| {name} | {string.Join(" | ", contents.Select(content => content.Compare(draw(content))))} |");
    }

    private static byte[] DrawOurs(Content content)
    {
        var picture = (Picture)new RecorderCanvas().CreatePicture(content.Draw);
        return picture.ToBitmap(new(Scene.Width, Scene.Height), new RenderOptions { BlendSpace = BlendSpace.EncodedSrgb }).Pixels.ToArray();
    }

    private static byte[] DrawSkia(Content content)
    {
        var info = new SKImageInfo(Scene.Width, Scene.Height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());
        using var surface = SKSurface.Create(info);
        using var canvas = new SkiaCanvas();
        canvas.Begin(surface.Canvas, Matrix3x2F64.Identity);
        content.Draw(canvas);
        using var pixels = surface.PeekPixels();
        return pixels.GetPixelSpan().ToArray();
    }

    // Each side is in its own part of a turn around the center, so no two of them meet.
    private static Shape CreateOutline(RandomNumbers random, bool hasCurves)
    {
        var count = 3 + random.NextInt(10);
        var radius = random.Next(3, 28);
        var start = random.Next(0, Math.Tau);
        var path = new PathBuilder().MoveTo(GetPoint(0));
        for (var i = 1; i <= count; i++)
        {
            _ = !hasCurves || random.NextInt(2) == 0 ? path.LineTo(GetPoint(i % count)) : path.QuadraticTo(GetPoint(i - 0.5), GetPoint(i % count));
        }
        return new(path.Close().Build());

        PointF64 GetPoint(double position)
        {
            // The same number for the same corner
            var distance = position == 0 ? radius : radius * random.Next(0.5, 1);
            var (sin, cos) = Math.SinCos(start + position * Math.Tau / count);
            return new(AreaWidth / 2 + cos * distance, AreaHeight / 2 + sin * distance);
        }
    }

    private static Shape CreateCrossing(RandomNumbers random)
    {
        var path = new PathBuilder().MoveTo(GetPoint(random));
        for (var i = 3 + random.NextInt(6); i > 0; i--)
        {
            _ = random.NextInt(2) == 0 ? path.LineTo(GetPoint(random)) : path.CubicTo(GetPoint(random), GetPoint(random), GetPoint(random));
        }
        return new(path.Close().Build());
    }

    private static Shape CreateStroke(RandomNumbers random, double width)
    {
        var path = new PathBuilder().MoveTo(GetPoint(random));
        _ = random.NextInt(2) == 0 ? path.LineTo(GetPoint(random)).LineTo(GetPoint(random)) : path.CubicTo(GetPoint(random), GetPoint(random), GetPoint(random));
        return new(path.Build(), width);
    }

    // The outlines, because the renderers put small glyphs at different parts of a pixel.
    private static Shape CreateWord(RandomNumbers random)
    {
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        var outlines = new Outlines();
        builder.Append(SceneText.CreateText(random.NextInt(1000), 1), new TextStyle(new Font(SceneText.Regular.Face, random.Next(8, 16)), Colors.White))
            .Build(new()).Draw(outlines, Matrix3x2F64.CreateTranslation(8 + random.Next(0, 1), 20 + random.Next(0, 1)));
        return new(outlines.Path.Build());
    }

    private static PointF64 GetPoint(RandomNumbers random) => new(random.Next(4, AreaWidth - 4), random.Next(4, AreaHeight - 4));

    private readonly record struct Shape(GeometryPath Path, double StrokeWidth = 0);

    private sealed class Outlines : ITextTarget
    {
        public PathBuilder Path { get; } = new();

        public void DrawGlyphs(GlyphRun glyphs, Color color, in Matrix3x2F64 transform)
        {
            for (var i = 0; i < glyphs.Count; i++)
            {
                var outline = new PathBuilder();
                glyphs.Source.TryGetOutline(glyphs.Glyphs[i], outline);
                Path.AddPath(outline.Build(), Matrix3x2F64.CreateScale(glyphs.Size) * Matrix3x2F64.CreateTranslation(glyphs.Positions[i].X, glyphs.Positions[i].Y) * transform);
            }
        }

        public void FillRect(RectF64 rect, Color color, in Matrix3x2F64 transform) => Path.AddRect(rect);
    }

    // The shapes of one kind, each with its area, and what they cover.
    private sealed class Content
    {
        private static readonly SceneColor s_black = new ColorRgba8(0, 0, 0);
        private static readonly SceneColor s_white = new ColorRgba8(255, 255, 255);

        public Content(Func<RandomNumbers, Shape> create)
        {
            var random = new RandomNumbers(12);
            for (var i = 0; i < Shapes.Length; i++)
            {
                Shapes[i] = create(random);
            }
            for (var i = 0; i < Shapes.Length; i++)
            {
                var (path, width) = Shapes[i];
                var lines = new LineRecorder();
                if (width == 0)
                {
                    PathFlattener.Flatten(path, Matrix3x2F64.Identity, Precision, ref lines);
                }
                var rasterizer = width == 0 ? lines.ToRasterizer()
                    : new StrokeReference(path, new Stroke(width) { Join = LineJoin.Round, Cap = LineCap.Round }, Matrix3x2F64.Identity, Precision).ToRasterizer();
                var coverage = rasterizer.Rasterize(new(0, 0, AreaWidth, AreaHeight), FillRule.NonZero);
                var (left, top) = GetPlace(i);
                for (var y = 0; y < AreaHeight; y++)
                {
                    coverage.GetRow(y).CopyTo(Exact.AsSpan((top + y) * Scene.Width + left));
                }
            }
        }

        public Shape[] Shapes { get; } = new Shape[Scene.Width / AreaWidth * (Scene.Height / AreaHeight)];

        public double[] Exact { get; } = new double[Scene.Width * Scene.Height];

        public void Draw(SceneCanvas canvas)
        {
            canvas.FillRect(new(0, 0, Scene.Width, Scene.Height), s_black, Matrix3x2F64.Identity);
            for (var i = 0; i < Shapes.Length; i++)
            {
                var ((path, width), (left, top)) = (Shapes[i], GetPlace(i));
                var matrix = Matrix3x2F64.CreateTranslation(left, top);
                if (width == 0)
                {
                    canvas.Fill(path, s_white, matrix);
                }
                else
                {
                    canvas.Stroke(path, width, s_white, matrix);
                }
            }
        }

        // The mean and the 99th percentile of the pixels that a shape covers in part, and the largest error of all pixels.
        public string Compare(byte[] pixels)
        {
            var (errors, largest) = (new List<double>(), 0.0);
            for (var i = 0; i < Exact.Length; i++)
            {
                var error = Math.Abs(pixels[i * 4] - Exact[i] * 255);
                largest = Math.Max(largest, error);
                if (Exact[i] is > 1e-6 and < 1 - 1e-6)
                {
                    errors.Add(error);
                }
            }
            errors.Sort();
            return string.Create(CultureInfo.InvariantCulture, $"{errors.Average():F2} / {errors[errors.Count * 99 / 100]:F1} / {largest:F1}");
        }

        private static (int Left, int Top) GetPlace(int index) => (index * AreaWidth % Scene.Width, index * AreaWidth / Scene.Width * AreaHeight);
    }
}
