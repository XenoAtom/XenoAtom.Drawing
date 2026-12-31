using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>What layers do to the pixels of a picture.</summary>
[TestClass]
[TestCategory("Part3")]
public sealed class LayerRenderingTests
{
    private const int Width = 160;
    private const int Height = 120;

    private static readonly Rect32 s_view = new(0, 0, Width, Height);
    private static readonly RectF64 s_everything = new(-1000, -1000, 1000, 1000);
    private static readonly GradientStop[] s_stops = [new(0, Colors.Red), new(0.4, Colors.Lime.WithAlpha(0.5f)), new(1, Colors.Blue)];

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void OverlappingShapes_FadeAsOne(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var pixels = painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(0.5f);
            recorder.FillRect(new(10, 10, 60, 60), Color.FromLinear(1, 0, 0));
            recorder.FillRect(new(40, 40, 90, 90), Color.FromLinear(0, 0, 1));
        });
        Assert.AreEqual(new Vector4(0.5f, 0, 0, 0.5f), pixels[20 * Width + 20]);
        Assert.AreEqual(new Vector4(0, 0, 0.5f, 0.5f), pixels[50 * Width + 50]);
        Assert.AreEqual(new Vector4(0, 0, 0.5f, 0.5f), pixels[80 * Width + 80]);
        Assert.AreEqual(Vector4.Zero, pixels[80 * Width + 20]);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AGroupThatIsCutOnce_LeavesTheGroundOnce(PainterKind kind)
    {
        // The clip covers a half of the pixels in column 10. There, two shapes that are cut for themselves leave a quarter of the ground.
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var options in (LayerOptions[])[default, new() { IsCutOnce = true }])
        {
            var pixels = painter.Draw(recorder =>
            {
                recorder.FillRect(s_everything, Color.FromLinear(0, 1, 0));
                using var clip = recorder.Clip(new RectF64(10.5, 10, 100, 100));
                using var layer = recorder.Layer(options);
                recorder.FillRect(new(0, 0, 60, 110), Color.FromLinear(1, 0, 0));
                recorder.FillRect(new(0, 0, 60, 50), Color.FromLinear(0, 0, 1));
            });
            CheckPixel(options.IsCutOnce ? new(0, 0.5f, 0.5f, 1) : new(0.25f, 0.25f, 0.5f, 1), pixels[30 * Width + 10], 0.002, "Two shapes at the edge");
            CheckPixel(new(0.5f, 0.5f, 0, 1), pixels[80 * Width + 10], 0.002, "One shape at the edge");
            CheckPixel(new(0, 0, 1, 1), pixels[30 * Width + 11], 0.002, "Inside");
            CheckPixel(new(0, 1, 0, 1), pixels[30 * Width + 9], 0.002, "Outside");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AGroupThatIsCutOnce_IsALayerWithoutAnotherEffect(PainterKind kind)
    {
        // An opacity of almost 1 needs the layer too, and changes nothing that can be seen.
        using var painter = new TestPainter(kind, Width, Height);
        var expected = Draw(new() { Opacity = MathF.BitDecrement(1) });
        Compare(expected, Draw(new() { IsCutOnce = true }), 0.001);
        Assert.IsGreaterThan(0.02f, Enumerable.Zip(expected, Draw(default)).Max(pair => Vector4.Abs(pair.First - pair.Second).Y));

        Vector4[] Draw(LayerOptions options) => painter.Draw(recorder =>
        {
            recorder.FillRect(s_everything, Colors.White);
            using var clip = recorder.Clip(new RoundedRectF64(new RectF64(10.3, 10.6, 150.2, 110.4), 30));
            using var layer = recorder.Layer(options);
            recorder.FillRect(s_everything, Colors.Black);
            recorder.FillRect(new(0, 0, 80, 120), Colors.Red);
            recorder.FillEllipse(new(5, 40, 100, 130), Colors.Blue);
        });
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AnOpenLayer_GivesThePixelsOfAFinishedOne(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        LayerOptions[] options =
        [
            default, new() { Opacity = 0.5 }, new() { Opacity = 0 }, new() { IsSeamless = true }, new() { IsCutOnce = true }, new() { BlendMode = BlendMode.Multiply },
            new() { BlendMode = BlendMode.Clear }, new() { TintColor = Colors.Teal.WithAlpha(0.5) },
        ];
        foreach (var (outer, inner) in from a in options from b in options select (a, b))
        {
            // Both clips have pixels that they cover in part, and there, it matters whether they cut the layer or each shape.
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, 100, 100), Colors.Gold);
            recorder.Clip(new RoundedRectF64(new RectF64(10.5, 10.5, 90.5, 90.5), 12));
            var scope = recorder.Layer(outer);
            recorder.FillRect(new(0, 0, 70, 100), Colors.Red);
            recorder.FillRect(new(0, 0, 100, 70), Colors.Blue.WithAlpha(0.7));
            recorder.Clip(new RectF64(20.5, 20.5, 80.25, 80.25));
            recorder.Layer(inner);
            recorder.FillEllipse(new(20, 20, 90, 90), Colors.Lime);
            recorder.FillRect(new(0, 30, 100, 100), Colors.White);

            var open = painter.Draw(recorder);
            scope.Dispose(); // This also ends the layer in it
            CollectionAssert.AreEqual(painter.Draw(recorder), open, $"{outer.Opacity}, {outer.BlendMode} around {inner.Opacity}, {inner.BlendMode}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ALayerWithAMatrix_IsAPictureWithThisLayer(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        LayerOptions[] options =
        [
            default, new() { Opacity = 0.5 }, new() { IsSeamless = true }, new() { IsCutOnce = true }, new() { BlendMode = BlendMode.Multiply }, new() { BlendMode = BlendMode.SourceIn },
            new() { Blur = 7 }, new() { TintColor = Colors.Teal }, new() { ColorMatrix = new ColorMatrix(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, Vector4.UnitW, new(0.1f, 0.2f, 0, 0.2f)) },
        ];
        Matrix3x2F64[] matrices =
        [
            Matrix3x2F64.CreateTranslation(13, -7), Matrix3x2F64.CreateTranslation(-20.3, 5.6), Matrix3x2F64.CreateScale(1.3, 0.6), Matrix3x2F64.CreateRotation(0.4, new(80, 60)),
            new(0.8, 0.3, -0.5, 1.1, 20, -10), Matrix3x2F64.CreateScale(0, 1), new(double.NaN, 0, 0, 1, 0, 0),
        ];
        var content = CreateContent();
        var gradient = new LinearGradient(new(0, 0), new(Width, 0), s_stops);
        Action<PictureRecorder>[] contents =
        [
            recorder => recorder.Draw(content),
            recorder => recorder.FillEllipse(new(20, 20, 130, 90), gradient),
            recorder =>
            {
                using (recorder.Clip(new RoundedRectF64(new RectF64(30.2, 20, 120, 90.7), 9)))
                {
                    recorder.FillRect(new(0, 0, 100, 100), gradient);
                    recorder.DrawShadow(new RectF64(40, 30, 90, 70), new Shadow { Color = Colors.Black, Blur = 9 });
                }
                recorder.DrawGlyphs(CreateGlyphs(), Colors.Navy);
            },
        ];
        foreach (var (option, matrix, draw) in from a in options from b in matrices from c in contents select (a, b, c))
        {
            var expected = Draw(recorder =>
            {
                var inner = new PictureRecorder();
                using (inner.Layer(option))
                {
                    draw(inner);
                }
                recorder.Draw(inner.Finish(), matrix);
            });
            var actual = Draw(recorder =>
            {
                using var layer = recorder.Layer(option, matrix);
                draw(recorder);
            });
            for (var i = 0; i < actual.Length; i++)
            {
                CheckPixel(expected[i], actual[i], 0.001, $"Options {Array.IndexOf(options, option)}, {matrix}, content {Array.IndexOf(contents, draw)}, pixel {i % Width}, {i / Width}");
            }
        }

        Vector4[] Draw(Action<PictureRecorder> draw)
        {
            // From the third frame on, all paths come from the atlas.
            Vector4[] pixels = [];
            for (var i = 0; i < 3; i++)
            {
                pixels = painter.Draw(recorder =>
                {
                    recorder.FillRect(s_view, Colors.Gold);
                    using var clip = recorder.Clip(new RoundedRectF64(new RectF64(10.5, 10.5, 150.2, 110.4), 20));
                    draw(recorder);
                });
            }
            return pixels;
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, BlendSpace.Linear, false, 4)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, BlendSpace.Linear, true, 4)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, BlendSpace.Linear, true, 1)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, BlendSpace.EncodedSrgb, true, 4)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, BlendSpace.EncodedSrgb, false, 1)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, BlendSpace.Linear, true, 4)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, BlendSpace.Linear, false, 1)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, BlendSpace.EncodedSrgb, true, 1)]
    public void RandomTrees_AreTheSameAsTheReference(PixelFormat format, BlendSpace blendSpace, bool hasDepth, int maxPages)
    {
        // The recorder and a reference with double get the same shapes. The ones of the reference are rectangles, whose coverage is exact.
        using var target = new GpuTarget(Width, Height, hasDepth, format);
        using var rented = RendererPool.Rent(out var renderer);
        renderer.Layers.MaxPagesPerLevel = maxPages;
        var isEncoded = blendSpace == BlendSpace.EncodedSrgb;
        var isFloat = format == PixelFormat.R32_G32_B32_A32_Float;
        var random = new RandomNumbers(maxPages);
        var (mostPasses, layerCount) = (0, 0);
        for (var i = 0; i < 40; i++)
        {
            var recorder = new PictureRecorder();
            var expected = new Vector4D[Width * Height];
            Fill(recorder, expected, s_everything, s_everything, Color.FromLinear(0.2f, 0.7f, 0.4f));
            var left = 40;
            AddNodes(recorder, expected, s_everything, 0);

            RenderOptions options = new() { BlendSpace = blendSpace };
            Vector4[] pixels = isFloat ? target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, options))
                : Array.ConvertAll(target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options)), pixel => new Vector4(pixel & 255, pixel >> 8 & 255, pixel >> 16 & 255, pixel >> 24) / 255);
            mostPasses = Math.Max(mostPasses, renderer.Layers.Passes.Length);
            for (var j = 0; j < pixels.Length; j++)
            {
                // In the numbers of sRGB, so that an error is as large as it looks.
                var (want, have) = (expected[j], new Vector4D(pixels[j].X, pixels[j].Y, pixels[j].Z, pixels[j].W));
                want = isEncoded ? want : Encode(want);
                have = isFloat ? Encode(have) : have;
                var error = Math.Max(Math.Max(Math.Abs(want.X - have.X), Math.Abs(want.Y - have.Y)), Math.Max(Math.Abs(want.Z - have.Z), Math.Abs(want.W - have.W))) * 255;

                // A target with 8 bits rounds after each draw.
                Assert.IsLessThanOrEqualTo(isFloat ? 0.6 : isEncoded ? 3 : 1.1, error, $"Tree {i}, pixel {j % Width}, {j / Width}: {have} instead of {want}");
            }

            void AddNodes(PictureRecorder recorder, Vector4D[] pixels, RectF64 clip, int depth)
            {
                for (var count = 1 + random.NextInt(5); count > 0 && left > 0; count--)
                {
                    left--;
                    var rect = CreateRect();
                    switch (random.NextInt(5))
                    {
                        case 0 when depth < 5:
                            using (recorder.Clip(rect))
                            {
                                AddNodes(recorder, pixels, RectF64.Intersect(clip, rect), depth + 1);
                            }
                            break;
                        case 1 or 2 when depth < 5:
                            layerCount++;
                            var opacity = (float)random.Next(0.1, 1);
                            var layer = new Vector4D[pixels.Length];
                            using (recorder.Layer(opacity))
                            {
                                AddNodes(recorder, layer, s_everything, depth + 1);
                            }
                            for (var j = 0; j < pixels.Length; j++)
                            {
                                Blend(ref pixels[j], layer[j] * (opacity * GetCoverage(clip, j)));
                            }
                            break;
                        default:
                            Fill(recorder, pixels, rect, clip, Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), random.NextInt(2) == 0 ? 1 : (float)random.Next(0, 1)));
                            break;
                    }
                }
            }
        }
        Assert.IsGreaterThan(100, layerCount);
        Assert.IsGreaterThan(maxPages == 1 ? 7 : 4, mostPasses);

        RectF64 CreateRect()
        {
            var rect = RectF64.FromPoints(new(random.Next(-20, Width + 20), random.Next(-20, Height + 20)), new(random.Next(-20, Width + 20), random.Next(-20, Height + 20)));
            return random.NextInt(3) == 0 ? rect.RoundOut() : rect;
        }

        void Fill(PictureRecorder recorder, Vector4D[] pixels, RectF64 rect, RectF64 clip, Color color)
        {
            recorder.FillRect(rect, color);
            var (red, green, blue) = color.ToEncodedSrgb();
            var linear = color.ToLinear();
            var source = isEncoded ? new Vector4D(red, green, blue, 1) * color.A : new Vector4D(linear.X, linear.Y, linear.Z, 1) * color.A;
            var visible = RectF64.Intersect(rect, clip);
            for (var i = 0; i < pixels.Length; i++)
            {
                Blend(ref pixels[i], source * GetCoverage(visible, i));
            }
        }

        static void Blend(ref Vector4D pixel, Vector4D source) => pixel = source + pixel * (1 - source.W);

        static double GetCoverage(RectF64 rect, int pixel)
        {
            var (x, y) = (pixel % Width, pixel / Width);
            return Math.Max(0, Math.Min(rect.Right, x + 1) - Math.Max(rect.Left, x)) * Math.Max(0, Math.Min(rect.Bottom, y + 1) - Math.Max(rect.Top, y));
        }

        static Vector4D Encode(Vector4D color) => new(ExactImage.Encode(color.X), ExactImage.Encode(color.Y), ExactImage.Encode(color.Z), color.W);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AnyContent_IsTheSameInALayer(PainterKind kind)
    {
        // An opacity of almost 1 changes nothing that a target of 16 bits could show. The layer has another place in its page than on the target.
        using var painter = new TestPainter(kind, Width, Height);
        var content = CreateContent();
        foreach (var matrix in new[] { Matrix3x2F64.Identity, Matrix3x2F64.CreateScale(0.8) * Matrix3x2F64.CreateTranslation(20.3, -5.6), Matrix3x2F64.CreateRotation(0.4, new(80, 60)) })
        {
            // The first two frames put the coverage into the atlas.
            Vector4[] expected = null!;
            for (var i = 0; i < 3; i++)
            {
                expected = painter.Draw(recorder => recorder.Draw(content, matrix));
            }
            foreach (var clip in new[] { s_everything, new RectF64(33, 21, 140, 97), new RectF64(-10, 50, 70, 200) })
            {
                var actual = painter.Draw(recorder =>
                {
                    // These are beside the layer in its page, and hidden on the target.
                    AddSmallLayers(recorder);
                    recorder.FillRect(s_view, Colors.White);
                    using var layerClip = recorder.Clip(clip);
                    using var layer = recorder.Layer(MathF.BitDecrement(1));
                    recorder.Draw(content, matrix);
                });
                if (painter.Renderer is { } renderer)
                {
                    Assert.IsGreaterThan(1, renderer.Layers.Passes.Length);
                }
                for (var i = 0; i < actual.Length; i++)
                {
                    var isVisible = clip.Contains(new PointF64(i % Width + 0.5, i / Width + 0.5));
                    var over = isVisible ? expected[i] + new Vector4(1 - expected[i].W) : Vector4.One;
                    CheckPixel(over, actual[i], 0.004, $"Pixel {i % Width}, {i / Width}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ALayerWithOneShape_LooksTheSameAsItsPage(PainterKind kind)
    {
        // A second shape that nobody sees keeps the layer.
        using var painter = new TestPainter(kind, Width, Height);
        var gradient = new LinearGradient(new(0, 0), new(Width, 0), s_stops);
        var image = CreateImage();
        foreach (var draw in (ReadOnlySpan<Action<PictureRecorder>>)[
            recorder => recorder.FillEllipse(new(10, 10, 90, 80), Colors.Red.WithAlpha(0.7f)),
            recorder => recorder.Fill(CreatePath(), gradient),
            recorder => recorder.StrokeRect(new(10.3, 10, 90, 80.7), new Stroke(5), gradient),
            recorder => recorder.DrawImage(image, new RectF64(10.5, 10, 100, 100)),

            // With clips of its own: around it, through its edge, with a hole, and as a path
            recorder =>
            {
                using var clip = recorder.Clip(new RoundedRectF64(new(10.5, 10, 100, 100), 12));
                recorder.DrawImage(image, new RectF64(10.5, 10, 100, 100));
            },
            recorder =>
            {
                using var clip = recorder.Clip(new RectF64(20.3, 0, 80.6, 60.2));
                using var hole = recorder.ClipOut(new RoundedRectF64(new(40, 30, 60, 50), 5), Matrix3x2F64.CreateRotation(0.1));
                recorder.FillEllipse(new(10, 10, 90, 80), gradient);
            },
            recorder =>
            {
                using var clip = recorder.Clip(CreatePath(), Matrix3x2F64.CreateTranslation(5, 5));
                recorder.FillRect(new(0, 20.5, 200, 100), Colors.Red.WithAlpha(0.7f));
            },
        ])
        {
            foreach (var (clip, matrix) in (ReadOnlySpan<(RectF64, Matrix3x2F64)>)[(s_everything, Matrix3x2F64.Identity), (new(33, 21, 140, 97), Matrix3x2F64.CreateRotation(0.3) * Matrix3x2F64.CreateScale(1.1, 0.9))])
            {
                var simple = painter.Draw(recorder => Draw(recorder, false));
                CheckLayers(false);
                var complete = painter.Draw(recorder => Draw(recorder, true));
                CheckLayers(true);
                Compare(simple, complete, 0.6 / 255);

                void Draw(PictureRecorder recorder, bool hasSecondShape)
                {
                    using var outer = recorder.Clip(clip);
                    using var layer = recorder.Layer(new LayerOptions { Opacity = 0.4f }, matrix);
                    draw(recorder);
                    if (hasSecondShape)
                    {
                        recorder.FillRect(new(50, 40, 52, 42), Colors.Black.WithAlpha(1e-6f));
                    }
                }
            }
        }

        void CheckLayers(bool hasLayers)
        {
            if (painter.Renderer is { } renderer)
            {
                Assert.AreEqual(hasLayers, renderer.Layers.HasLayers);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AClipOfOneShape_CountsOnceWithTheSameOneAroundTheLayer(PainterKind kind)
    {
        // A picture in a card: both have the same round corners. The card must not shine through at the corners of an opaque picture.
        using var painter = new TestPainter(kind, Width, Height);
        var card = new RoundedRectF64(new(10.5, 10.5, 100, 90), 20);
        var image = Bitmap.Create(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(255));
        var expected = painter.Draw(recorder =>
        {
            using var clip = recorder.Clip(card);
            recorder.FillRect(s_view, Color.FromLinear(1, 1, 1, 0.5f));
        });
        var actual = painter.Draw(recorder =>
        {
            using var clip = recorder.Clip(card);
            using var layer = recorder.Layer(0.5f);
            using var inner = recorder.Clip(card);
            recorder.DrawImage(image, card.Rect);
        });
        Compare(expected, actual, 0.6 / 255);
    }

    [TestMethod]
    public void ManyImagesAndLayers_NeedSeveralBatches()
    {
        // Each draw call can have three textures, and each image and page has its own.
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var rented = RendererPool.Rent(out var renderer, maxTextures: 3);
        using var rentedOther = RendererPool.Rent(out var other);
        renderer.Layers.MaxPagesPerLevel = 2;
        var images = Enumerable.Range(0, 10).Select(i => Bitmap.Create(new(300 + i, 30), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, i, static (pixels, i) => pixels.Fill((byte)(i * 20 + 40)))).ToArray();
        var recorder = new PictureRecorder();
        for (var i = 0; i < 30; i++)
        {
            using var layer = i % 3 == 0 ? recorder.Layer(0.5f) : default;
            for (var j = 0; j < 4; j++)
            {
                recorder.DrawImage(images[(i * 3 + j) % images.Length], new RectF64(i * 3, j * 25, i * 3 + 80, j * 25 + 40));
            }
        }
        var expected = target.Draw(commands => other.Render(commands, target.Framebuffer, recorder, default));
        Compare(expected, target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default)), 1e-6);
        Assert.IsGreaterThan(renderer.Layers.Passes.Length, renderer.BatchCount);
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(PainterKind.GpuWithDepth, PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PainterKind.Cpu, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    public void GradientsInLayers_HaveTheirPatternOnce(PainterKind kind, PixelFormat format)
    {
        // The layer hides the one below, so the target gets the slow gradient itself. A mean over 8 x 8 pixels is closer to it than one step.
        using var target = new GpuTarget(Width, Height, hasDepth: true, format);
        using var rented = RendererPool.Rent(out var renderer);
        const float opacity = 0.75f;
        var gradient = new LinearGradient(new(0, 0), new(Width, 0), Color.FromSrgb(100, 100, 100), Color.FromSrgb(104, 104, 104)) { Interpolation = ColorSpace.EncodedSrgb };
        var options = new RenderOptions { BlendSpace = BlendSpace.EncodedSrgb };
        var pixels = DrawBytes(recorder =>
        {
            recorder.FillRect(s_view, Color.FromSrgb(100, 100, 100));
            using var outer = recorder.Layer(opacity);
            recorder.FillRect(s_view, Colors.Red);
            using var inner = recorder.Layer(MathF.BitDecrement(1));
            recorder.FillRect(s_view, Colors.Red);
            recorder.FillRect(s_view, gradient);
        });
        if (kind != PainterKind.Cpu)
        {
            Assert.HasCount(3, renderer.Layers.Passes.ToArray());
        }
        for (var block = 0; block < Width / 8; block++)
        {
            var sum = 0;
            for (var i = 0; i < 64; i++)
            {
                var (x, value) = (block * 8 + i % 8, (int)pixels[(i / 8 + 40) * Width + block * 8 + i % 8]);
                var exact = 100 + 4 * opacity * (x + 0.5) / Width;
                Assert.IsLessThanOrEqualTo(1.6, Math.Abs(value - exact), $"Pixel {x}");
                sum += value;
            }
            Assert.IsLessThanOrEqualTo(0.45, Math.Abs(sum / 64.0 - (100 + 4 * opacity * (block * 8 + 4.0) / Width)), $"Block {block}");
        }

        // Without a gradient, there is no pattern: one color stays one color.
        pixels = DrawBytes(recorder =>
        {
            recorder.FillRect(s_view, gradient);
            recorder.FillRect(s_view, Color.FromSrgb(100, 100, 100));
            using var layer = recorder.Layer(0.3f);
            recorder.FillRect(s_view, Colors.Red);
            recorder.FillRect(s_view, Color.FromSrgb(101, 101, 101));
        });
        Assert.IsTrue(pixels.All(pixel => pixel == pixels[0]));

        byte[] DrawBytes(Action<PictureRecorder> draw)
        {
            var recorder = new PictureRecorder();
            draw(recorder);
            if (kind == PainterKind.Cpu)
            {
                return [.. MemoryMarshal.Cast<byte, ColorRgba8>(recorder.Finish().ToBitmap(new(Width, Height), options).Pixels).ToArray().Select(static pixel => pixel.R)];
            }
            return Array.ConvertAll(target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options)), pixel => (byte)pixel);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TextInALayer_HasNoSubpixels(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var glyphs = CreateGlyphs();
        var options = new RenderOptions { SubpixelOrder = SubpixelOrder.Rgb };
        Assert.AreEqual(kind == PainterKind.Cpu || (GpuTarget.Device.Features & GraphicsFeatures.DualSourceBlend) != 0, HasColors(1), "Without a layer");
        Assert.AreEqual(HasColors(1), HasColors(1, 3), "In a layer that only moves it");
        Assert.IsFalse(HasColors(MathF.BitDecrement(1)), "In a layer");

        bool HasColors(float opacity, double x = 0)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(s_view, Colors.White);
            using (recorder.Layer(new LayerOptions { Opacity = opacity }, Matrix3x2F64.CreateTranslation(x, 0)))
            {
                recorder.FillRect(s_view, Colors.White);
                recorder.DrawGlyphs(glyphs, Colors.Black);
            }
            return painter.Draw(recorder, options).Any(pixel => Math.Abs(pixel.X - pixel.Z) > 0.01);
        }
    }

    [TestMethod]
    public void LayersOfTheNextFrames_UseTheSameTextures()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var rented = RendererPool.Rent(out var renderer);
        for (var i = 0; i < 20; i++)
        {
            // Two layers in each other, whose size changes a little.
            Draw(target, renderer, recorder =>
            {
                using var outer = recorder.Layer(0.5f);
                AddTwo(recorder, 60 + i % 5);
                using var inner = recorder.Layer(0.5f);
                AddTwo(recorder, 50 + i % 5);
            });
            Assert.IsLessThanOrEqualTo(4, renderer.LayerTargetCount);
        }

        // Without layers, they leave after some time.
        for (var i = 0; i <= ListUse.FrameCount; i++)
        {
            Draw(target, renderer, recorder => recorder.FillRect(new(0, 0, 10, 10), Colors.Red));
        }
        Assert.AreEqual(0, renderer.LayerTargetCount);

        static void AddTwo(PictureRecorder recorder, double size)
        {
            recorder.FillRect(new(0, 0, size, size), Colors.Red);
            recorder.FillRect(new(10, 10, size, size), Colors.Blue);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LayersWithoutMemory_AreNotDrawn(bool hasClip)
    {
        // One layer with another one in it, and one over both, which gets the textures of the inner one: two colors and one depth, because all have
        // the same size.
        var textures = new List<Texture>();
        Predicate<int> isFailing = static _ => false;
        using var device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = resource =>
            {
                if (resource is Texture { Format: PixelFormat.R16_G16_B16_A16_Float or PixelFormat.R32_Float } texture)
                {
                    textures.Add(texture);
                    if (isFailing(textures.Count - 1))
                    {
                        throw new GraphicsException("There is no memory.");
                    }
                }
            },
        });
        using var target = new GpuTarget(Width, Height, hasDepth: true, device: device);
        using var otherRenderer = new VulkanRenderer(device);
        var recorder = new PictureRecorder();
        var result = default(RenderResult);
        Record(hasInner: true, hasOuter: true, hasLast: true);
        var all = Draw(otherRenderer);
        Assert.HasCount(3, textures);
        for (var i = 0; i <= 3; i++)
        {
            // The first two are for the inner layer. At last, there is no memory at all.
            Record(hasInner: false, hasOuter: i < 2, hasLast: i < 3);
            var expected = Draw(otherRenderer);
            CollectionAssert.AreNotEqual(all, expected);

            using var renderer = new VulkanRenderer(device);
            Record(hasInner: true, hasOuter: true, hasLast: true);
            isFailing = index => index == i || i == 3;
            CollectionAssert.AreEqual(expected, Draw(renderer), $"Texture {i}");
            Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Memory }, result);
            var lost = i switch { 0 => textures[..1], 1 => textures[..2], 2 => textures[2..], _ => textures };
            Assert.IsTrue(lost.All(static texture => texture.IsDisposed));
            Assert.IsTrue(textures.Except(lost).All(static texture => !texture.IsDisposed), "What another page still needs");

            isFailing = static _ => false;
            CollectionAssert.AreEqual(all, Draw(renderer), $"After texture {i}");
            Assert.AreEqual(default, result);
        }

        Vector4[] Draw(VulkanRenderer renderer)
        {
            textures.Clear();
            return target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, recorder, default));
        }

        void Record(bool hasInner, bool hasOuter, bool hasLast)
        {
            recorder.Clear();
            recorder.FillRect(s_view, Colors.White);
            var clip = new PathBuilder().MoveTo(new(5, 5)).LineTo(new(Width - 5, 20)).LineTo(new(40, Height - 5)).Close().Build();
            using var scope = hasClip ? recorder.Clip(clip) : default;
            if (hasOuter)
            {
                using var outer = recorder.Layer(0.5f);
                AddTwo(Colors.Red, 0);
                if (hasInner)
                {
                    using var inner = recorder.Layer(0.5f);
                    AddTwo(Colors.Lime, 20);
                }
                recorder.FillRect(new(70, 50, 80, 60), Colors.Black);
            }
            if (hasLast)
            {
                using var last = recorder.Layer(0.5f);
                AddTwo(Colors.Blue, 40);
            }
            recorder.FillRect(new(90, 30, 110, 60), Colors.Gray);
        }

        void AddTwo(Color color, double top)
        {
            recorder.FillRect(new(0, top, Width, top + 60), color);
            recorder.FillRect(new(0, 0, 60, Height), color);
            recorder.FillRect(new(0, top, 20, top + 20), color);
            recorder.FillRect(new(0, top, 20, top + 20), color);
        }
    }

    [TestMethod]
    public void FilterStepsAndSimpleLayers_AllocateNoDepthTexture()
    {
        var depthCount = 0;
        using var device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = resource =>
            {
                if (resource is Texture { Format: PixelFormat.R32_Float })
                {
                    depthCount++;
                }
            },
        });
        using var target = new GpuTarget(Width, Height, hasDepth: true, device: device);
        using var renderer = new VulkanRenderer(device);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Colors.White);
        using (recorder.Layer(0.5f))
        {
            recorder.FillRect(new(10, 10, 80, 80), Colors.Red);
            recorder.FillEllipse(new(20, 20, 70, 70), Colors.Blue);
        }
        foreach (var options in (LayerOptions[])[new(), new() { Blur = 8 }, new() { Filter = new MorphologyFilter(new(2, 2)) }])
        {
            using var layer = recorder.Layer(options with { IsSeamless = true });
            for (var i = 0; i < 6; i++)
            {
                recorder.FillRect(new(i * 10, 10, i * 10 + 10, 60), Colors.Lime);
            }
        }
        using (recorder.Layer(new LayerOptions { Blur = 8 }))
        {
            recorder.FillRect(new(10, 10, 80, 80), Colors.Red);
            recorder.FillEllipse(new(20, 20, 70, 70), Colors.Blue);
        }
        _ = target.Draw(commands => Assert.AreEqual(default(RenderResult), renderer.Render(commands, target.Framebuffer, recorder, default)));
        Assert.AreEqual(0, depthCount);
    }

    [TestMethod]
    public void OneCommandThatDrawsManyShapes_KeepsDepth()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        Check(recorder =>
        {
            using var scope = recorder.SharpEdges();
            AddShapes(recorder);
        });
        Check(recorder =>
        {
            using var space = recorder.Space();
            AddShapes(recorder);
        });
        Check(recorder => recorder.DrawGlyphs(CreateGlyphs(), Colors.Red));

        void Check(Action<PictureRecorder> draw)
        {
            Draw(target, renderer, recorder =>
            {
                using var layer = recorder.Layer(0.5f);
                draw(recorder);
            });
            Assert.IsTrue(renderer.Layers.Passes[0].Page is { HasDepth: true });
        }

        static void AddShapes(PictureRecorder recorder)
        {
            for (var i = 0; i < 10; i++)
            {
                recorder.FillRect(new(i, i, 80, 80), Colors.Red);
            }
        }
    }

    [TestMethod]
    public void ALostDevice_IsNoLackOfMemory()
    {
        var isLost = false;
        using var device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = resource =>
            {
                if (isLost && resource is Texture)
                {
                    throw new GraphicsDeviceLostException();
                }
            },
        });
        using var target = new GpuTarget(Width, Height, device: device);
        using var renderer = new VulkanRenderer(device);
        var recorder = new PictureRecorder();
        using (recorder.Layer(0.5f))
        {
            recorder.FillRect(s_view, Colors.Red);
            recorder.FillRect(s_view, Colors.Blue);
        }
        isLost = true;
        target.Commands.Begin();
        Assert.ThrowsExactly<GraphicsDeviceLostException>(() => renderer.Render(target.Commands, target.Framebuffer, recorder, default));
        target.Commands.Reset();
        isLost = false;
    }

    [TestMethod]
    public void CopiesOfAPictureWithLayers_HaveALimit()
    {
        // 4^12 copies of two layers. The frame ends, and what was drawn before the limit is right.
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        for (var i = 0; i < 2; i++)
        {
            using var layer = recorder.Layer(0.9f);
            recorder.FillRect(s_view, Color.FromLinear(1, 0, 0));
            recorder.FillRect(s_view, Color.FromLinear(0, 1, 0));
        }
        var picture = recorder.Finish();
        for (var i = 0; i < 12; i++)
        {
            for (var j = 0; j < 4; j++)
            {
                recorder.Draw(picture);
            }
            picture = recorder.Finish();
        }
        var result = default(RenderResult);
        var pixels = target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, picture, default));
        CheckPixel(new(0, 1, 0, 1), pixels[Width * 50 + 50], 0.001, "Middle");
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels | RenderLimitKinds.Shapes }, result);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void LayersWithoutPixels_KeepTheTarget(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RectF64(0, 0, 20, 20)))
        using (recorder.Layer(0.5f))
        {
            // Their bounds are there, but no pixel is.
            recorder.Fill(new PathBuilder().AddPolygon(new(0, 0), new(200, 0), new(200, 100)).Build(), Colors.Red, Matrix3x2F64.CreateTranslation(-30, -70));
            recorder.Fill(new PathBuilder().AddPolygon(new(0, 0), new(200, 0), new(200, 100)).Build(), Colors.Red, Matrix3x2F64.CreateTranslation(-31, -72));
        }
        var ground = new Vector4(0.1f, 0.2f, 0.3f, 1);
        var pixels = painter.Draw(recorder, default, ground);
        Compare([.. Enumerable.Repeat(ground, pixels.Length)], pixels, 1e-6 + painter.Error);
    }

    private static void AddSmallLayers(PictureRecorder recorder)
    {
        for (var i = 0; i < 3; i++)
        {
            using var layer = recorder.Layer(0.5f);
            recorder.FillRect(new(0, 0, 13 + i, 7 + i * 2), Colors.Red);
            recorder.FillEllipse(new(0, 0, 13 + i, 7 + i * 2), Colors.Red);
        }
    }

    // Everything that the renderer draws in a way of its own.
    private static Picture CreateContent()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(20, 20, 100, 80), Colors.Teal);
        recorder.FillRect(new(25.5, 25.3, 60, 70), new LinearGradient(new(20, 0), new(100, 0), s_stops));
        recorder.FillRect(new(90, 5, 150, 60), new RadialGradient(new(120, 30), 30, s_stops));
        recorder.Fill(CreatePath(), Colors.Orange.WithAlpha(0.6f));
        recorder.Stroke(CreatePath(), new Stroke(3) { Dashes = [8, 4] }, Colors.Black);
        recorder.StrokeRoundedRect(new(new(30, 30, 130, 110), 12), new Stroke(2.5), Colors.Purple);
        recorder.StrokeLine(new(5, 110), new(150, 90), new Stroke(1.5), Colors.Red);
        recorder.DrawImage(CreateImage(), new RectF64(100, 70, 140, 100));
        recorder.DrawImage(CreateImage(), new RectF64(10.4, 70.2, 60, 115));
        recorder.FillEllipse(new(70, 60, 110, 110), new ImagePattern(CreateImage()) { TileX = ImageTile.Repeat, TileY = ImageTile.Mirror });
        recorder.DrawGlyphs(CreateGlyphs(), Colors.Black);
        using (recorder.Clip(new RoundedRectF64(new(15, 10, 145, 100), 30)))
        using (recorder.ClipOut(CreatePath(), Matrix3x2F64.CreateTranslation(20, 0)))
        {
            recorder.FillRect(new(0, 0, 160, 50), Colors.Yellow.WithAlpha(0.5f));
            recorder.Fill(CreatePath(), Colors.Blue.WithAlpha(0.5f), Matrix3x2F64.CreateTranslation(0, 30));
        }
        return recorder.Finish();
    }

    private static GeometryPath CreatePath() => new PathBuilder().MoveTo(new(20, 90)).QuadraticTo(new(60, -40), new(90, 60)).CubicTo(new(140, 100), new(60, 130), new(130, 20)).Close().Build();

    private static Bitmap CreateImage() => Bitmap.Create(new(40, 30), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, 0, static (pixels, _) =>
    {
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)(i % 4 == 3 ? 255 - i / 40 : i * 7 / 4 * (i % 4 + 1));
        }
    });

    private static GlyphRun CreateGlyphs()
    {
        var font = new InventedFont().Add(1, new PathBuilder().AddEllipse(new(50, 0, 550, 700)).Build()).Add(2, new PathBuilder().AddPolygon(new(0, 0), new(600, 0), new(300, 700)).Build());
        return new(font, 14, [.. Enumerable.Range(0, 14).Select(i => (uint)(1 + i % 2))], [.. Enumerable.Range(0, 14).Select(i => new PointF64(10 + i * 9.7, 40))]);
    }

    private static Vector4[] Draw(GpuTarget target, VulkanRenderer renderer, Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
    }

    private static void Compare(Vector4[] expected, Vector4[] actual, double error)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            CheckPixel(expected[i], actual[i], error, $"Pixel {i % Width}, {i / Width}");
        }
    }

    private static void CheckPixel(Vector4 expected, Vector4 actual, double error, string message)
    {
        var difference = Vector4.Abs(actual - expected);
        var largest = Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W));
        Assert.IsLessThanOrEqualTo(error, largest, $"{message}: {actual} instead of {expected}");
    }
}
