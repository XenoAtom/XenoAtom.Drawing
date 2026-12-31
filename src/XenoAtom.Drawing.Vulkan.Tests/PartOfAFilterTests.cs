using System.Globalization;
using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Testing.Filters;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>A part of a frame with blurs and backdrops has the pixels of the whole one: a program can draw only what has changed.</summary>
[TestClass]
[TestCategory("Part3")]
public sealed class PartOfAFilterTests
{
    private const int Width = 240;
    private const int Height = 180;

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, "WholePixels", true)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, "WholePixels", false)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, "Rects", false)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, "Rects", true)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, "Paths", true)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, "Paths", false)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, "Gradients", false)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, "Gradients", true)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, "Images", true)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, "Images", false)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, "SlantedRects", true)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, "SlantedRects", false)]
    public void APartOfAFrame_HasTheSamePixels(PixelFormat format, string kind, bool hasSmallParts)
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true, format: format);
        using var rented = RendererPool.Rent(out var renderer);
        var random = new RandomNumbers(kind.Length);
        var (count, parts, worst, text) = (0, 0, 0.0, "");

        for (var i = 0; i < 40; i++)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, Width, Height), Colors.White);
            AddObjects(recorder, random, kind, 0);
            var picture = recorder.Finish();

            // Here, the paths come from their edges, and in the parts from the atlas.
            var expected = Draw(picture, null);
            var pages = GetPagesWithFilter(renderer);
            for (var j = 0; j < 4; j++)
            {
                var (left, top) = (random.NextInt(Width - 1), random.NextInt(Height - 1));
                var needed = new Rect32(left, top, left + 1 + random.NextInt(Width - left), top + 1 + random.NextInt(Height - top));
                if (hasSmallParts)
                {
                    needed = Rect32.Intersect(needed, Rect32.FromSize(left, top, 9, 9));
                }
                var drawn = BackdropArea.GetAreaToDraw(picture.Content, Matrix3x2F64.Identity, needed, new(0, 0, Width, Height));
                parts += drawn[0] == new Rect32(0, 0, Width, Height) ? 0 : 1;
                var actual = Draw(picture, needed);
                for (var k = 0; k < actual.Length; k++)
                {
                    if (actual[k] != expected[k] && needed.Contains(new Point32(k % Width, k / Width)))
                    {
                        count++;
                        if (Vector4D.GetError(expected[k], actual[k]) is var error && error > worst)
                        {
                            (worst, text) = (error, string.Create(CultureInfo.InvariantCulture, $"picture {i}, part {needed}, pixel {k % Width}, {k / Width}: {actual[k]} instead of {expected[k]}, with pages of {GetPagesWithFilter(renderer)} instead of {pages}"));
                        }
                    }
                }
            }
        }
        Assert.AreEqual(0, count, $"{count} pixels differ, by up to {worst}: {text}");
        Assert.IsGreaterThan(hasSmallParts ? 30 : 10, parts);

        Vector4[] Draw(Picture picture, Rect32? part)
        {
            RenderOptions options = new() { Background = default(Color), Area = part is { } rect ? rect : PixelArea.Everything };
            return format == PixelFormat.R8_G8_B8_A8_UNorm
                ? [.. target.Draw<uint>(Render).Select(static pixel => new Vector4(pixel & 255, (pixel >> 8) & 255, (pixel >> 16) & 255, pixel >> 24) / 255)]
                : target.Draw(Render);

            void Render(CommandBuffer commands) => renderer.Render(commands, target.Framebuffer, picture, options);
        }
    }

    [TestMethod]
    public void APartWithoutTheGradient_HasThePatternOfItsLayer()
    {
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm);
        using var rented = RendererPool.Rent(out var renderer);
        var gradient = new LinearGradient(new(120, 0), new(240, 0), Colors.Red, Colors.Blue);
        foreach (var draw in (Action<PictureRecorder>[])
        [
            recorder => recorder.FillRect(new(130, 0, 200, 100), gradient),
            static recorder => recorder.DrawShadow(new RectF64(150, 30, 180, 60), new Shadow { Color = Colors.Black, Blur = 10 }),
            static recorder => recorder.DrawBackdrop(new RectF64(130, 0, 200, 100), new Backdrop { Blur = 10 }),
        ])
        {
            var recorder = new PictureRecorder();
            using (recorder.Layer(0.5f))
            {
                recorder.FillRect(new(0, 0, 150, 100), Color.FromLinear(0.31f, 0.41f, 0.59f));
                draw(recorder);
            }
            var picture = recorder.Finish();
            var expected = Draw(picture, new(0, 0, Width, Height));
            var actual = Draw(picture, new(10, 10, 60, 60));
            var colors = new HashSet<uint>();
            for (var y = 10; y < 60; y++)
            {
                for (var x = 10; x < 60; x++)
                {
                    colors.Add(expected[y * Width + x]);
                    Assert.AreEqual(expected[y * Width + x], actual[y * Width + x], $"{x}, {y}");
                }
            }
            Assert.IsGreaterThan(1, colors.Count);
        }

        uint[] Draw(Picture picture, RectF64 part)
        {
            var recorder = new PictureRecorder();
            using (recorder.Clip(part))
            {
                recorder.Draw(picture);
            }
            return target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        }
    }

    /// <summary>Gets the sizes of the pages that a filter has read in the last frame. A place between two pixels is divided by them.</summary>
    internal static string GetPagesWithFilter(VulkanRenderer renderer)
    {
        var sizes = new List<string>();
        foreach (ref readonly var pass in renderer.Layers.Passes)
        {
            if (pass is { Page: { HasFilter: true, Target.Texture: { } texture } })
            {
                sizes.Add(string.Create(CultureInfo.InvariantCulture, $"{texture.Width} x {texture.Height}"));
            }
        }
        return string.Join(", ", sizes.Distinct());
    }

    // It also gives a color to what is empty
    private static readonly ColorMatrix s_fill = new(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, 0.8f * Vector4.UnitW, new(0.1f, 0.2f, 0, 0.2f));

    private static void AddObjects(PictureRecorder recorder, RandomNumbers random, string kind, int depth)
    {
        for (var i = 0; i < 3; i++)
        {
            AddShapes(recorder, random, kind);
            var blur = random.NextInt(5) == 0 ? 0 : Math.Exp(random.Next(0, 4.5));
            switch (random.NextInt(depth < 2 ? 6 : 1))
            {
                case 1:
                    var backdrop = new Backdrop { Blur = Math.Min(blur, 30), ColorMatrix = random.NextInt(2) == 0 ? ColorMatrix.CreateSaturation(1.5f) : random.NextInt(4) == 0 ? s_fill : null };
                    recorder.DrawBackdrop(new RoundedRectF64(CreateRect(random, kind), 12), backdrop, CreateMatrix(random, kind));
                    break;
                case 2:
                    var options = new LayerOptions { Blur = blur, Opacity = 0.8f, ColorMatrix = random.NextInt(2) == 0 ? ColorMatrix.CreateBrightness(0.7f) : random.NextInt(4) == 0 ? s_fill : null, IsLuminanceMask = random.NextInt(6) == 0 };
                    using (recorder.Layer(options, CreateMatrix(random, kind)))
                    {
                        AddObjects(recorder, random, kind, depth + 1);
                    }
                    break;
                case 4:
                    var graph = RandomFilters.CreateAny(() => random.Next(0, 1), 4, 60, 30, CreateRect(random, kind), new(1, 1));
                    using (recorder.Layer(new LayerOptions { Filter = graph, Opacity = 0.8f }, CreateMatrix(random, kind)))
                    {
                        AddObjects(recorder, random, kind, depth + 1);
                    }
                    break;
                case 5:
                    var below = RandomFilters.CreateAny(() => random.Next(0, 1), 3, 40, 20, CreateRect(random, kind), new(1, 1));
                    using (recorder.Layer(new LayerOptions { BackdropFilter = below, BackdropArea = new(CreateRect(random, kind), 12), Opacity = random.NextInt(2) == 0 ? 1 : 0.8, Blur = random.NextInt(3) == 0 ? 9 : 0 }, CreateMatrix(random, kind)))
                    {
                        AddObjects(recorder, random, kind, depth + 1);
                    }
                    break;
                case 3:
                    using (recorder.Layer(new LayerOptions { BlendMode = (BlendMode)random.NextInt(16), Opacity = 0.7f }))
                    {
                        AddObjects(recorder, random, kind, depth + 1);
                    }
                    break;
            }
        }
    }

    private static void AddShapes(PictureRecorder recorder, RandomNumbers random, string kind)
    {
        for (var i = 0; i < 3; i++)
        {
            var rect = CreateRect(random, kind);
            var color = Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0.3, 1));
            switch (kind)
            {
                case "WholePixels" or "Rects" or "SlantedRects":
                    recorder.FillRoundedRect(new(rect, random.NextInt(2) * 9), color);
                    break;
                case "Paths":
                    recorder.Stroke(new PathBuilder().AddEllipse(rect).Build(), new Stroke(5), color);
                    break;
                case "Gradients":
                    recorder.FillRect(rect, new LinearGradient(rect.TopLeft, rect.BottomRight, color, Colors.Blue));
                    break;
                default:
                    recorder.DrawImage(s_image, rect);
                    break;
            }
        }
    }

    private static readonly Bitmap s_image = Bitmap.Create(new(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, new RandomNumbers(1), static (pixels, random) =>
    {
        foreach (ref var number in pixels)
        {
            number = (byte)(random.NextInt(2) * 255);
        }
    });

    private static Matrix3x2F64 CreateMatrix(RandomNumbers random, string kind)
        => kind == "SlantedRects" ? new(random.Next(0.6, 1.2), random.Next(-0.6, 0.6), random.Next(-0.6, 0.6), random.Next(0.6, 1.2), random.Next(-20, 20), random.Next(-20, 20)) : Matrix3x2F64.Identity;

    private static RectF64 CreateRect(RandomNumbers random, string kind)
    {
        var rect = RectF64.FromPoints(new(random.Next(-60, Width + 60), random.Next(-60, Height + 60)), new(random.Next(-60, Width + 60), random.Next(-60, Height + 60)));
        return kind == "WholePixels" ? new(Math.Round(rect.Left), Math.Round(rect.Top), Math.Round(rect.Right), Math.Round(rect.Bottom)) : rect;
    }
}
