using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Large rectangles that are blended have another shader. Nobody may see which one it was.</summary>
[TestClass]
[TestCategory("Part1")]
public sealed class LargeAreaTests
{
    private const int Width = 128;
    private const int Height = 96;

    [TestMethod]
    [DataRow(false, SubpixelOrder.None)]
    [DataRow(true, SubpixelOrder.None)]
    [DataRow(true, SubpixelOrder.Rgb)]
    public void RandomPictures_LookTheSameWithAndWithoutAreas(bool hasDepth, SubpixelOrder order)
    {
        // Areas above and below the limit are on top of each other, with everything that can be around them.
        using var target = new GpuTarget(Width, Height, hasDepth);
        using var rented = RendererPool.Rent(out var renderer);
        renderer.WaitsForAreas = true;
        var random = new RandomNumbers(hasDepth ? 1 : 2);
        var font = new InventedFont().Add(0, new PathBuilder().AddPolygon(new(5, 60), new(48, 3), new(90, 50)).Build());
        var path = new PathBuilder().AddPolygon(new(-20, 90), new(60, -30), new(140, 70)).Build();
        var image = Bitmap.Create(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, 0, static (pixels, _) =>
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = (byte)(i * 41 + 50);
            }
        });
        var options = new RenderOptions { SubpixelOrder = order };
        var (areas, others, inPages) = (0, 0, 0);
        for (var i = 0; i < 150; i++)
        {
            var recorder = new PictureRecorder();
            var (left, hasImages, hasPathClips) = (25, i % 3 == 0, i % 5 == 0);
            recorder.FillRect(new(0, 0, Width, Height), Colors.White);
            AddNodes(0);
            var picture = recorder.Finish();

            renderer.MinAreaPixels = long.MaxValue;
            var expected = Draw();
            Assert.AreEqual(0, CountAreas(renderer, isInPage: null));
            renderer.MinAreaPixels = i % 2 == 0 ? 2000 : 1;
            var actual = Draw();
            areas += CountAreas(renderer, isInPage: null);
            inPages += CountAreas(renderer, isInPage: true);
            for (var j = 0; j < expected.Length; j++)
            {
                // The last bit of a color can be one step of the 16-bit floats in the page of a layer.
                var error = Vector4.Abs(expected[j] - actual[j]);
                Assert.IsLessThanOrEqualTo(1e-3f, Math.Max(Math.Max(error.X, error.Y), Math.Max(error.Z, error.W)), $"Picture {i}, pixel {j % Width}, {j / Width}: {actual[j]} instead of {expected[j]}");
            }

            Vector4[] Draw() => target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, options), RgbaFloat.White);

            void AddNodes(int depth)
            {
                for (var count = 2 + random.NextInt(6); count > 0 && left > 0; count--)
                {
                    left--;
                    var rect = CreateRect();
                    switch (random.NextInt(10))
                    {
                        case 0 when depth < 4:
                            using (recorder.Clip(rect))
                            {
                                AddNodes(depth + 1);
                            }
                            break;
                        case 1 when depth < 4:
                            using (hasPathClips ? recorder.Clip(path) : recorder.Clip(new RoundedRectF64(rect, 9)))
                            {
                                AddNodes(depth + 1);
                            }
                            break;
                        case 2 or 3 when depth < 4:
                            using (recorder.Layer(new LayerOptions { Opacity = (float)random.Next(0.2, 1), IsSeamless = random.NextInt(5) == 0, BlendMode = random.NextInt(3) == 0 ? BlendMode.Multiply : BlendMode.SourceOver }))
                            {
                                AddNodes(depth + 1);
                            }
                            break;
                        case 4:
                            recorder.FillRoundedRect(new(rect, 7), CreatePaint());
                            break;
                        case 5:
                            recorder.DrawGlyphs(new(font, 300, [0, 0], [new(rect.Left, rect.Bottom), new(rect.Left + 30, rect.Bottom)]), Colors.Black);
                            break;
                        case 6 when hasImages:
                            recorder.DrawImage(image, rect, new() { Opacity = random.NextInt(2) == 0 ? 1 : 0.4f });
                            break;
                        case 7:
                            recorder.DrawShadow(new(rect, 7), new Shadow { Color = Colors.Navy.WithAlpha(0.6f), Blur = 6, IsInner = random.NextInt(2) == 0 });
                            break;
                        default:
                            others++;
                            recorder.FillRect(rect, CreatePaint());
                            break;
                    }
                }
            }
        }
        Assert.IsGreaterThan(200, areas); // Without the rectangles of one color
        Assert.IsGreaterThan(50, inPages);
        Assert.IsGreaterThan(300, others);

        RectF64 CreateRect()
        {
            var rect = RectF64.FromPoints(new(random.Next(-40, Width + 40), random.Next(-40, Height + 40)), new(random.Next(-40, Width + 40), random.Next(-40, Height + 40)));
            return random.NextInt(3) > 0 ? (RectF64)rect.RoundOut() : rect;
        }

        Paint CreatePaint()
        {
            var color = Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), random.NextInt(3) == 0 ? 1 : (float)random.Next(0, 1));
            return random.NextInt(4) switch
            {
                0 => new LinearGradient(new(0, 0), new(Width, 30), color, Colors.Blue.WithAlpha(0.3f)),
                1 => new RadialGradient(new(30, 30), 50, [new(0, color), new(0.4, Colors.Lime), new(1, Colors.Red)]),
                _ => color,
            };
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, BlendSpace.EncodedSrgb)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, BlendSpace.Linear)]
    public void SpecializedAreas_KeepTheBytesOfTheShapePipeline(PixelFormat format, BlendSpace space)
    {
        using var target = new GpuTarget(Width, Height, format: format);
        using var renderer = new VulkanRenderer(GpuTarget.Device) { WaitsForAreas = true, HasExactPipelines = true };
        var options = new RenderOptions { Background = Colors.White, BlendSpace = space };
        var stops = new GradientStop[] { new(0, Colors.Teal), new(0.4, Colors.Gold), new(1, Colors.Crimson) };
        var bitmap = Bitmap.Create(new(41, 31), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (bytes, _) => new Random(17).NextBytes(bytes));
        Paint[] paints =
        [
            new LinearGradient(new(0, 0), new(Width, 30), Colors.Red, Colors.Blue) { Interpolation = space == BlendSpace.Linear ? ColorSpace.Linear : ColorSpace.EncodedSrgb },
            new LinearGradient(new(3, 5), new(Width, 80), stops),
            new RadialGradient(new(60, 40), 72, stops),
            new RadialGradient(new(30, 30), 10, new(50, 40), 60, stops),
            new SweepGradient(new(60, 40), stops),
            new ImagePattern(bitmap) { Filter = ImageFilter.Nearest, Transform = Matrix3x2F64.CreateScale(2.5) },
            new ImagePattern(bitmap) { Filter = ImageFilter.Linear, Transform = Matrix3x2F64.CreateScale(2.5) },
        ];
        foreach (var paint in paints)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, Width, Height), paint.MultiplyOpacity(0.6));
            renderer.MinAreaPixels = long.MaxValue;
            var expected = Draw();
            Assert.AreEqual(0, CountAreas(renderer, isInPage: null));
            renderer.MinAreaPixels = 1;
            var actual = Draw();
            Assert.AreEqual(1, CountAreas(renderer, isInPage: null));
            CollectionAssert.AreEqual(expected, actual, $"{paint.Source}");

            uint[] Draw() => target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
        }
    }

    [TestMethod]
    public void EachArea_HasThePipelineForItsPaint()
    {
        // Colors, gradients with one piece, a few or many, and images take turns in one pass.
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(GpuTarget.Device) { WaitsForAreas = true };
        var stops = new GradientStop[40];
        for (var i = 0; i < stops.Length; i++)
        {
            stops[i] = new(i / 39.0, (i % 3 == 0 ? Colors.Teal : i % 3 == 1 ? Colors.Gold : Colors.Crimson).WithAlpha(0.3f));
        }
        var image = Bitmap.Create(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, 0, static (pixels, _) => pixels.Fill(90));
        Paint[] paints =
        [
            Colors.Navy.WithAlpha(0.2f),
            new LinearGradient(new(0, 0), new(Width, 30), Colors.Red.WithAlpha(0.3f), Colors.Blue.WithAlpha(0.3f)),
            new RadialGradient(new(30, 30), 90, stops[..4]),
            new SweepGradient(new(60, 40), stops),
            new RadialGradient(new(30, 30), 10, new(50, 40), 60, stops) { Spread = GradientSpread.Reflect },
            new ImagePattern(image) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat },
        ];
        var recorder = new PictureRecorder();
        for (var i = 0; i < 4 * paints.Length; i++)
        {
            recorder.FillRect(new(i, 0, Width, Height - i), paints[i * 5 % paints.Length].MultiplyOpacity(i < paints.Length ? 1 : 0.5f));
        }

        renderer.MinAreaPixels = long.MaxValue;
        var expected = Draw();
        Assert.AreEqual(0, CountAreas(renderer, isInPage: null));
        renderer.MinAreaPixels = 1;
        var actual = Draw();
        Assert.AreEqual(4 * (paints.Length - 1), CountAreas(renderer, isInPage: null)); // Not the color
        for (var i = 0; i < expected.Length; i++)
        {
            var error = Vector4.Abs(expected[i] - actual[i]);
            Assert.IsLessThanOrEqualTo(1e-3f, Math.Max(Math.Max(error.X, error.Y), Math.Max(error.Z, error.W)), $"Pixel {i % Width}, {i / Width}: {actual[i]} instead of {expected[i]}");
        }

        // A difference in the last bit can round to another byte. A rectangle has to survive a change
        // of pipeline, even if the change comes from another paint in the same frame.
        using var encoded = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm);
        var options = new RenderOptions { BlendSpace = BlendSpace.EncodedSrgb, Background = Colors.White };
        var areas = DrawBytes();
        renderer.MinAreaPixels = long.MaxValue;
        CollectionAssert.AreEqual(areas, DrawBytes());

        uint[] DrawBytes() => encoded.Draw<uint>(commands => renderer.Render(commands, encoded.Framebuffer, recorder, options));
        Vector4[] Draw() => target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default), RgbaFloat.White);
    }

    [TestMethod]
    public void AreasWithImages_LookTheSameWithTheOtherShader()
    {
        // Each area is a draw call whose pixels have the same paint. But they are in one batch with other textures, and an image in nine parts has a
        // paint for each part.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        renderer.WaitsForAreas = true;
        Bitmap[] images = [CreateImage(new(4, 4), BitmapFormat.Rgba8Srgb), CreateImage(new(40, 30), BitmapFormat.Rgba8Srgb), CreateImage(new(300, 200), BitmapFormat.Rgba8Srgb), CreateImage(new(30, 40), BitmapFormat.RgbaF16Linear)];
        var recorder = new PictureRecorder();
        var count = 0;
        foreach (var filter in Enum.GetValues<ImageFilter>())
        {
            foreach (var image in images)
            {
                var (offset, size) = (count++, image.Size);
                var destination = RectF64.FromSize(offset, 0, Width - 20, Height - 5);
                recorder.DrawImage(image, destination, new() { Opacity = 0.5f, Filter = filter });
                recorder.DrawImage(image, destination, new() { Opacity = 0.4f, Filter = filter, NineSliceCenter = new(size.Width * 0.25, size.Height * 0.25, size.Width * 0.5, size.Height * 0.75) });
                var pattern = new ImagePattern(image) { Filter = filter, TileX = ImageTile.Repeat, TileY = (ImageTile)(offset % 4), Transform = Matrix3x2F64.CreateRotation(offset) * Matrix3x2F64.CreateScale(0.7) };
                recorder.FillRect(destination, new Paint(pattern).MultiplyOpacity(0.3f));
                using (recorder.Layer(new LayerOptions { Opacity = 0.9f }))
                {
                    recorder.FillRect(destination, new Paint(pattern).MultiplyOpacity(0.2f));
                    recorder.FillRect(destination, new SweepGradient(new(60, 40), [new(0, Colors.Teal.WithAlpha(0.1f)), new(1, Colors.Gold.WithAlpha(0.2f))]));
                }
            }
        }

        renderer.MinAreaPixels = long.MaxValue;
        var expected = Draw();
        Assert.AreEqual(0, CountAreas(renderer, isInPage: null));
        renderer.MinAreaPixels = 1;
        var actual = Draw();
        Assert.AreEqual(count * 6, CountAreas(renderer, isInPage: null)); // Three images, the layer, and what is in it
        for (var i = 0; i < expected.Length; i++)
        {
            var error = Vector4.Abs(expected[i] - actual[i]);
            Assert.IsLessThanOrEqualTo(1e-3f, Math.Max(Math.Max(error.X, error.Y), Math.Max(error.Z, error.W)), $"Pixel {i % Width}, {i / Width}: {actual[i]} instead of {expected[i]}");
        }

        Vector4[] Draw() => target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default), RgbaFloat.White);

        static Bitmap CreateImage(Size32 size, BitmapFormat format) => Bitmap.Create(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, 0, static (pixels, _) =>
        {
            var random = new RandomNumbers(pixels.Length);
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = (byte)random.NextInt(256);
            }
        }).ConvertTo(format);
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.R10_G10_B10_A2_UNorm)]
    public void OnTargetsWithFewBits_AreasHaveTheSamePattern(PixelFormat format)
    {
        using var target = new GpuTarget(Width, Height, format: format);
        using var rented = RendererPool.Rent(out var renderer);
        renderer.WaitsForAreas = true;
        var paints = new Paint[]
        {
            new LinearGradient(new(0, 0), new(Width, Height), Color.FromSrgb(60, 61, 62).WithAlpha(0.9f), Color.FromSrgb(63, 65, 61).WithAlpha(0.9f)), // An opaque one is no area
            new LinearGradient(new(0, 0), new(Width, 0), Colors.Black.WithAlpha(0.03f), Colors.Transparent),
            new RadialGradient(new(60, 40), 90, [new(0, Colors.White.WithAlpha(0.1f)), new(0.5, Colors.Teal.WithAlpha(0.12f)), new(1, Colors.Transparent)]),
        };
        var (most, message) = (0, "");
        foreach (var space in Enum.GetValues<BlendSpace>())
        {
            for (var i = 0; i < 2 * paints.Length; i++)
            {
                var recorder = new PictureRecorder();
                recorder.FillRect(new(0, 0, Width, Height), Color.FromSrgb(170, 170, 170));
                using (i % 2 == 0 ? default : recorder.Layer(new LayerOptions { Opacity = 0.7f }))
                {
                    recorder.FillRect(new(8, 0, Width, Height - 8), paints[i / 2]);
                    recorder.FillRect(new(0, 8, Width - 8, Height), paints[i / 2]);
                }
                renderer.MinAreaPixels = long.MaxValue;
                var expected = Draw();
                Assert.AreEqual(0, CountAreas(renderer, isInPage: null));
                renderer.MinAreaPixels = 1;
                var actual = Draw();
                Assert.IsGreaterThan(0, CountAreas(renderer, isInPage: false));

                var (different, largest) = (0, 0);
                for (var j = 0; j < expected.Length; j++)
                {
                    different += expected[j] == actual[j] ? 0 : 1;
                    largest = Math.Max(largest, GetDifference(expected[j], actual[j]));
                }
                Assert.IsLessThanOrEqualTo(1, largest, $"Picture {i}, {space}: {different} pixels, up to {largest} steps");
                if (different >= most)
                {
                    (most, message) = (different, $"Picture {i}, {space}: {different} of {expected.Length} pixels are different");
                }

                uint[] Draw() => target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, new() { BlendSpace = space }));
            }
        }

        // Two shaders can round the last bit of a color in another way. This only changes a pixel that is between two steps.
        Console.WriteLine(message);
        Assert.IsLessThanOrEqualTo(Width * Height / 200, most, message);

        int GetDifference(uint left, uint right)
        {
            var (bits, result) = (format == PixelFormat.R10_G10_B10_A2_UNorm ? 10 : 8, 0);
            for (var shift = 0; shift < 32; shift += bits)
            {
                var mask = (1u << bits) - 1;
                result = Math.Max(result, Math.Abs((int)((left >> shift) & mask) - (int)((right >> shift) & mask)));
            }
            return result;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AreasOnTopOfEachOther_AreMixedInTheirOrder(bool hasDepth)
    {
        // A small one is between two large ones, and an opaque one hides what is below it.
        using var target = new GpuTarget(Width, Height, hasDepth);
        using var rented = RendererPool.Rent(out var renderer);
        (renderer.MinAreaPixels, renderer.WaitsForAreas) = (60 * 60, true);
        (Rect32 Rect, Color Color)[] shapes =
        [
            (new(0, 0, 100, 90), Color.FromLinear(1, 0, 0, 0.5f)),
            (new(10, 10, 120, 80), Color.FromLinear(0, 1, 0, 0.5f)),
            (new(20, 20, 50, 40), Color.FromLinear(0, 0, 1, 0.5f)),
            (new(5, 5, 90, 70), Color.FromLinear(1, 1, 0, 0.25f)),
            (new(30, 0, 60, 60), Color.FromLinear(0, 1, 1)),
            (new(15, 25, 110, 96), Color.FromLinear(1, 0, 1, 0.75f)),
            (new(40, 30, 128, 96), Color.FromLinear(0.5f, 0.5f, 0.5f)),
            (new(0, 0, 128, 96), Color.FromLinear(0, 0, 0, 0.125f)),
        ];
        var recorder = new PictureRecorder();
        foreach (var (rect, color) in shapes)
        {
            recorder.FillRect(rect, new LinearGradient(new(0, 0), new(Width, 0), color, color)); // One color alone is no area
        }
        var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default), RgbaFloat.White);
        Assert.AreEqual(hasDepth ? 5 : 6, renderer.Layers.GetUses(renderer.Layers.Passes[0]).Length);
        for (var i = 0; i < pixels.Length; i++)
        {
            var expected = Vector4.One;
            foreach (var (rect, color) in shapes)
            {
                if (rect.Contains(new Point32(i % Width, i / Width)))
                {
                    expected = color.ToPremultiplied() + expected * (1 - color.A);
                }
            }
            Assert.IsLessThanOrEqualTo(1e-5, Vector4D.GetError(expected, pixels[i]), $"Pixel {i % Width}, {i / Width}: {pixels[i]} instead of {expected}");
        }
    }

    [TestMethod]
    public void OnlyLargeAreasOfWholePixels_HaveTheirOwnDrawCall()
    {
        var limit = FrameBuilder.DefaultMinAreaPixels;
        var view = new Rect32(0, 0, 4096, 4096);
        var large = new Rect32(100, 100, 100 + limit / 1024, 100 + 1024);
        Paint half = new LinearGradient(new(0, 0), new(4096, 0), Colors.Teal.WithAlpha(0.5f), Colors.Gold.WithAlpha(0.5f));
        Paint opaque = new LinearGradient(new(0, 0), new(4096, 0), Colors.Teal, Colors.Gold);
        var path = new PathBuilder().AddPolygon(new(0, 0), new(4096, 0), new(0, 4096)).Build();

        Check(1, recorder => recorder.FillRect(large, half));
        Check(0, recorder => recorder.FillRect(large, opaque));
        Check(1, recorder => recorder.FillRect(large, opaque), hasDepth: false);
        Check(0, recorder => recorder.FillRect(large, Colors.Teal.WithAlpha(0.5f)));
        Check(0, recorder => recorder.FillRect(large, Colors.Teal), hasDepth: false);
        Check(0, recorder => recorder.FillRect(new Rect32(large.Left, large.Top, large.Right, large.Bottom - 1), half));

        // The edges have a draw of their own.
        Check(0, recorder => recorder.FillRoundedRect(new((RectF64)large, 20), half));
        Check(1, recorder => recorder.FillRoundedRect(new(new RectF64(0.5, 0.5, 2000.5, 1000.5), 20), half), draws: 2);

        // What counts are the pixels that can be seen, and the clip may not cut them.
        Check(0, recorder => recorder.FillRect(new Rect32(-10000, 0, 50, 10000), half));
        Check(1, recorder => Clip(recorder, recorder.Clip(new RectF64(0, 0, 1000, 1000)), half));
        Check(0, recorder => Clip(recorder, recorder.Clip(new RectF64(0.5, 0, 1000, 1000)), half));
        Check(0, recorder => Clip(recorder, recorder.Clip(new RoundedRectF64(new(0, 0, 1000, 1000), 20)), half));
        Check(0, recorder => Clip(recorder, recorder.Clip(path), half));

        // A layer is one too, but not one with another mode.
        Check(1, recorder => AddLayer(recorder, new() { Opacity = 0.5f }));
        Check(0, recorder => AddLayer(recorder, new() { Opacity = 0.5f, BlendMode = BlendMode.Xor }));

        void Check(int expected, Action<PictureRecorder> draw, bool hasDepth = true, int? draws = null)
        {
            var recorder = new PictureRecorder();
            draw(recorder);
            var builder = new FrameBuilder(new TileCache(new()));
            builder.Build(recorder.Content, Matrix3x2F64.Identity, view, hasDepth);
            builder.Layers.Complete(builder.Draws.Count);
            var count = 0;
            foreach (ref readonly var pass in builder.Layers.Passes)
            {
                foreach (ref readonly var use in builder.Layers.GetUses(pass))
                {
                    count += use.Way == BlendWay.Area ? 1 : 0;
                }
            }
            Assert.AreEqual(expected, count);
            Assert.AreEqual(draws ?? builder.Draws.Count, builder.Draws.Count);
        }

        static void Clip(PictureRecorder recorder, RecordingScope clip, Paint paint)
        {
            using (clip)
            {
                recorder.FillRect(new(-5000, -5000, 5000, 5000), paint);
            }
        }

        void AddLayer(PictureRecorder recorder, LayerOptions options)
        {
            // Two shapes, whose bounds are large and the shapes are not.
            using var layer = recorder.Layer(options);
            recorder.FillRect(new(0, 0, 10, 10), half);
            recorder.FillRect(new(1000, 1000, 1010, 1010), half);
        }
    }

    // How many draws have the shader for areas: all, or the ones in a page or not in one.
    internal static int CountAreas(VulkanRenderer renderer, bool? isInPage)
    {
        var count = 0;
        foreach (ref readonly var pass in renderer.Layers.Passes)
        {
            foreach (ref readonly var use in renderer.Layers.GetUses(pass))
            {
                count += use.Way == BlendWay.Area && (isInPage is null || isInPage == pass.Page is not null) ? 1 : 0;
            }
        }
        return count;
    }
}
