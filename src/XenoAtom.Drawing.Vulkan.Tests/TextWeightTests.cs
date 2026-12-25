using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests the correction that gives text the weight that it has when the numbers of sRGB are mixed.</summary>
[TestClass]
public sealed class TextWeightTests
{
    private const int Width = 220;
    private const int Height = 130;

    private static readonly RenderOptions s_noCorrection = new() { TextWeightCorrection = 0 };
    private static readonly Font s_font = new(FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)), 1);

    // Black, white, a gray in the middle, a dark blue, a bright green, and a red that is partly transparent
    private static readonly Color[] s_colors =
    [
        Color.FromLinear(0, 0, 0), Color.FromLinear(1, 1, 1), Color.FromSrgb(128, 128, 128), Color.FromSrgb(0, 60, 160), Color.FromSrgb(150, 255, 140), Color.FromLinear(0.7f, 0.1f, 0, 0.5f),
    ];

    [TestMethod]
    public void Option_IsFrom0To1()
    {
        Assert.AreEqual(1, default(RenderOptions).TextWeightCorrection);
        Assert.AreEqual(1, new RenderOptions { TextWeightCorrection = 1 }.TextWeightCorrection);
        Assert.AreEqual(0.3, new RenderOptions { TextWeightCorrection = 0.3 }.TextWeightCorrection, 1e-15);
        Assert.AreEqual(0, s_noCorrection.TextWeightCorrection);
        foreach (var value in new[] { -0.1, 1.1, double.NaN, double.PositiveInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RenderOptions { TextWeightCorrection = value });
        }
    }

    [TestMethod]
    public void TextOverItsOpposite_IsAsWithEncodedBlending()
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var glyphs = CreateRun("Hamburg", 16);
        var coverage = Draw(target, renderer, glyphs, Color.FromLinear(1, 1, 1), s_noCorrection);
        foreach (var isBlack in (bool[])[true, false])
        {
            var (text, ground) = isBlack ? (0f, 1f) : (1f, 0f);
            var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, Record(glyphs, Color.FromLinear(text, text, text)), default), new(ground, ground, ground, 1));
            for (var i = 0; i < pixels.Length; i++)
            {
                var expected = coverage[i].W * text + (1 - coverage[i].W) * ground;
                Assert.AreEqual(expected, Color.FromLinear(pixels[i].X, pixels[i].Y, pixels[i].Z).ToSrgbF32().Green, 0.025, $"Black: {isBlack}, coverage {coverage[i].W}");
            }
        }
    }

    [TestMethod]
    public void Weight_IsTheSame_ForImagesAndTiles()
    {
        // Glyphs are images up to 64 pixels, and tiles above. The tiles of the first frame have edges, and later they come from the atlas. A
        // text that is turned has tiles too.
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        foreach (var (size, angle) in ((double, double)[])[(12, 0), (63.9, 0), (64.1, 0), (90, 0), (20, 0.1)])
        {
            var glyphs = CreateRun(size > 60 ? "eg" : "Hamburg", size);
            var matrix = Matrix3x2F64.CreateRotation(angle);
            foreach (var color in s_colors)
            {
                for (var frame = 0; frame < 3; frame++)
                {
                    var coverage = Draw(target, renderer, glyphs, Color.FromLinear(1, 1, 1), s_noCorrection, matrix);
                    var pixels = Draw(target, renderer, glyphs, color, default, matrix);
                    Assert.IsTrue(coverage.Any(pixel => pixel.W is > 0.3f and < 0.7f));
                    for (var i = 0; i < pixels.Length; i++)
                    {
                        CheckPixel(color.ToPremultiplied() * GetWeighted(coverage[i].W, color), pixels[i], $"Size {size}, angle {angle}, {color}, frame {frame}, coverage {coverage[i].W}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Gradient_HasTheWeightOfTheColorAtThePixel()
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var glyphs = CreateRun("Hamburg", 16);
        var gradient = new LinearGradient(new(0, 0), new(100, 0), Color.FromLinear(0, 0, 0), Color.FromLinear(1, 1, 1)) { Interpolation = ColorInterpolation.Linear };
        var coverage = Draw(target, renderer, glyphs, Color.FromLinear(1, 1, 1), s_noCorrection);
        var pixels = Draw(target, renderer, glyphs, gradient, default);
        for (var i = 0; i < pixels.Length; i++)
        {
            var light = (float)Math.Clamp((i % Width + 0.5) / 100, 0, 1);
            var color = Color.FromLinear(light, light, light);
            CheckPixel(color.ToPremultiplied() * GetWeighted(coverage[i].W, color), pixels[i], $"Pixel {i % Width}");
        }
    }

    [TestMethod]
    public void WhereNothingIsToCorrect_NothingChanges()
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var glyphs = CreateRun("HAMLET", 16); // Without curves, which are finer in a glyph than in a path
        var black = Color.FromLinear(0, 0, 0);

        // A path is not fitted to pixels either.
        var expected = Draw(target, renderer, glyphs, black, s_noCorrection with { IsSmallTextFitted = false });

        // With encoded blending. The target has linear light, so the picture is converted, with 16 bits.
        var encoded = Draw(target, renderer, glyphs, black, new() { BlendSpace = BlendSpace.EncodedSrgb, IsSmallTextFitted = false });

        // A path with the shape of the text
        var path = new PathBuilder();
        for (var i = 0; i < glyphs.Count; i++)
        {
            var outline = new PathBuilder();
            glyphs.Source.TryGetOutline(glyphs.Glyphs[i], outline);
            path.AddPath(outline.Build(), Matrix3x2F64.CreateScale(glyphs.Size) * Matrix3x2F64.CreateTranslation(glyphs.Positions[i].X, glyphs.Positions[i].Y));
        }
        var recorder = new PictureRecorder();
        recorder.Fill(path.Build(), black);
        var shape = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i].W, encoded[i].W, 0.002);
            Assert.AreEqual(expected[i].W, shape[i].W, 2 / 255.0);
        }
    }

    // The letters do not touch each other, so that a pixel has the coverage of one glyph. Their positions have an image.
    private static GlyphRun CreateRun(string text, double size)
    {
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        var glyphs = builder.Append(text, new TextStyle(s_font)).Build().Runs[0].Glyphs!;
        var positions = Enumerable.Range(0, glyphs.Count).Select(i => new PointF64(4 + Math.Round(i * size * 1.1) + 0.25 * (i % 4), Math.Round(size) + 4));
        return new(glyphs.Source, size, glyphs.Glyphs, [.. positions]);
    }

    private static PictureRecorder Record(GlyphRun glyphs, Paint paint, Matrix3x2F64? matrix = null)
    {
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(glyphs, paint, matrix ?? Matrix3x2F64.Identity);
        return recorder;
    }

    private static Vector4[] Draw(GpuTarget target, VulkanRenderer renderer, GlyphRun glyphs, Paint paint, RenderOptions options, Matrix3x2F64? matrix = null)
        => target.Draw(commands => renderer.Render(commands, target.Framebuffer, Record(glyphs, paint, matrix), options));

    private static float GetWeighted(double coverage, Color color) => GetWeighted(coverage, 0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B);

    // The coverage with which linear light gives the same as mixed numbers of sRGB, over the opposite of the text.
    internal static float GetWeighted(double coverage, double light)
    {
        var text = ToSrgb(light);
        var ground = 1 - text;
        if (Math.Abs(text - ground) < 0.02)
        {
            return (float)coverage;
        }
        return (float)((ToLight(text * coverage + ground * (1 - coverage)) - ToLight(ground)) / (ToLight(text) - ToLight(ground)));

        static double ToSrgb(double light) => light <= 0.0031308 ? light * 12.92 : 1.055 * Math.Pow(light, 1 / 2.4) - 0.055;

        static double ToLight(double value) => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    private static void CheckPixel(Vector4 expected, Vector4 actual, string message)
    {
        var difference = Vector4.Abs(expected - actual);
        Assert.IsLessThan(0.02f, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)), $"{message}: {actual} instead of {expected}");
    }
}
