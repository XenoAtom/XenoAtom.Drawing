using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>What the blend modes of layers do to the pixels below them.</summary>
[TestClass]
[TestCategory("Part4")]
public sealed class BlendModeRenderingTests
{
    private const int Width = 96;
    private const int Height = 64;

    // What is stored in a page is wrong by as much.
    private const double HalfError = 1.0 / 2048;

    private static readonly Rect32 s_view = new(0, 0, Width, Height);
    private static readonly RectF64 s_everything = new(-1000, -1000, 1000, 1000);
    private static readonly BlendMode[] s_modes = Enum.GetValues<BlendMode>();
    private static readonly Color s_below = Color.FromLinear(0.2f, 0.7f, 0.4f, 0.8f);

    // Red, green, blue and alpha. All but the first one are outside of sRGB.
    private static readonly Vector4[] s_wideColors = [new(1), new(1.5f, -0.25f, 0.5f, 1), new(-0.5f, 2, 1, 1), new(-0.5f, -0.25f, 1.25f, 0.5f)];

    [TestMethod]
    [DataRow(PixelFormat.R16_G16_B16_A16_UNorm, BlendSpace.EncodedSrgb, true, 4, true)]
    [DataRow(PixelFormat.R16_G16_B16_A16_UNorm, BlendSpace.EncodedSrgb, false, 1, false)]
    [DataRow(PixelFormat.R16_G16_B16_A16_UNorm, BlendSpace.Linear, true, 1, true)]
    [DataRow(PixelFormat.R16_G16_B16_A16_UNorm, BlendSpace.Linear, false, 4, false)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, BlendSpace.Linear, true, 4, true)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, BlendSpace.Linear, false, 1, false)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, BlendSpace.EncodedSrgb, true, 1, false)]
    public void RandomTrees_AreTheSameAsTheReference(PixelFormat format, BlendSpace blendSpace, bool hasDepth, int maxPages, bool hasSecondColor)
    {
        using var target = new GpuTarget(Width, Height, hasDepth, format);
        using var rented = RendererPool.Rent(out var renderer);
        (renderer.HasSecondColor, renderer.MinAreaPixels, renderer.WaitsForAreas) = (hasSecondColor, maxPages == 1 ? 1 : 1500, true);
        renderer.Layers.MaxPagesPerLevel = maxPages;
        var isFloat = format == PixelFormat.R32_G32_B32_A32_Float;
        var random = new RandomNumbers(maxPages + (blendSpace == BlendSpace.EncodedSrgb ? 10 : 0) + (isFloat ? 20 : 0));
        var (mostPasses, direct, uses) = (0, 0, new Dictionary<(BlendMode, BlendWay), int>());
        CheckRandomTrees(random, blendSpace, isFloat, Draw);

        // Each mode was mixed in all ways that it has here.
        foreach (var mode in s_modes.Where(mode => mode is not (BlendMode.SourceOver or BlendMode.Destination) && !(isFloat && mode == BlendMode.Plus)))
        {
            Assert.IsTrue(uses.ContainsKey((mode, BlendUse.GetWay(mode, renderer.HasSecondColor))), $"{mode}");
        }
        Assert.IsGreaterThan(5, uses[(BlendMode.SourceOver, BlendWay.Area)]); // Only layers: the shapes have one color
        Assert.IsGreaterThan(10, mostPasses);
        Assert.IsGreaterThan(0, direct);

        Vector4[] Draw(PictureRecorder recorder, RenderOptions options)
        {
            var pixels = isFloat ? target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, options))
                : Array.ConvertAll(target.Draw<ulong>(commands => renderer.Render(commands, target.Framebuffer, recorder, options)), ReadPixel);
            mostPasses = Math.Max(mostPasses, renderer.Layers.Passes.Length);
            foreach (ref readonly var pass in renderer.Layers.Passes)
            {
                direct += renderer.Layers.Passes.Length == 1 ? 1 : 0;
                foreach (ref readonly var use in renderer.Layers.GetUses(pass))
                {
                    Assert.IsFalse(use.IsLeftOut);
                    uses[(use.Mode, use.Way)] = uses.GetValueOrDefault((use.Mode, use.Way)) + 1;
                }
            }
            return pixels;
        }

        static Vector4 ReadPixel(ulong pixel) => new Vector4(pixel & 0xFFFF, pixel >> 16 & 0xFFFF, pixel >> 32 & 0xFFFF, pixel >> 48) / 0xFFFF;
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void RandomTrees_AreTheSameWithoutAGpu(BlendSpace blendSpace)
    {
        using var painter = new TestPainter(PainterKind.Cpu, Width, Height);
        CheckRandomTrees(new(blendSpace == BlendSpace.Linear ? 1 : 2), blendSpace, isFloat: true, (recorder, options) => painter.Draw(recorder, options));
    }

    private static void CheckRandomTrees(RandomNumbers random, BlendSpace blendSpace, bool isFloat, Func<PictureRecorder, RenderOptions, Vector4[]> draw)
    {
        // The recorder and a reference with double get the same shapes. The ones of the reference are rectangles, whose coverage is exact.
        var isEncoded = blendSpace == BlendSpace.EncodedSrgb;
        for (var i = 0; i < 80; i++)
        {
            // Some more pictures get the errors of a page on purpose. They say how far a small error can go: some modes divide by small numbers.
            var recorder = new PictureRecorder();
            var pictures = CreatePictures();
            var hasModesInFrame = random.NextInt(3) > 0;
            Fill(recorder, pictures, s_everything, s_everything, Color.FromLinear(0.2f, 0.7f, 0.4f, random.NextInt(2) == 0 ? 1 : 0.5f));
            var left = 30;
            AddNodes(recorder, pictures, s_everything, 0, isJoined: false);

            var options = new RenderOptions { BlendSpace = blendSpace };
            var pixels = draw(recorder, options);
            for (var j = 0; j < pixels.Length; j++)
            {
                // In the numbers of sRGB, so that an error is as large as it looks.
                var expected = EncodeResult(pictures[0][j]);
                var allowed = pictures.Skip(1).Max(picture => Vector4D.GetError(EncodeResult(picture[j]), expected));
                var actual = isFloat ? Encode(pixels[j]) : (Vector4D)pixels[j]; // A target with floats has linear light
                Assert.IsLessThanOrEqualTo(0.6 + allowed * 255 * 3, Vector4D.GetError(expected, actual) * 255, $"Tree {i}, pixel {j % Width}, {j / Width}: {actual} instead of {expected}");
            }

            void AddNodes(PictureRecorder recorder, Vector4D[][] pictures, RectF64 clip, int depth, bool isJoined)
            {
                for (var count = 1 + random.NextInt(5); count > 0 && left > 0; count--)
                {
                    left--;
                    var rect = CreateRect(isJoined);
                    switch (random.NextInt(6))
                    {
                        case 0 when depth < 5:
                            using (recorder.Clip(rect))
                            {
                                AddNodes(recorder, pictures, RectF64.Intersect(clip, rect), depth + 1, isJoined);
                            }
                            break;
                        case 1 or 2 or 3 when depth < 5:
                            // A layer that changes nothing is none, so a clip cuts each of its shapes. An opacity of almost 1 keeps it.
                            var options = new LayerOptions
                            {
                                Opacity = random.NextInt(2) == 0 ? MathF.BitDecrement(1) : (float)random.Next(0.1, 1),
                                BlendMode = depth > 0 || hasModesInFrame ? s_modes[random.NextInt(s_modes.Length)] : BlendMode.SourceOver,
                                IsSeamless = random.NextInt(4) == 0,
                            };
                            if (isFloat && options.BlendMode == BlendMode.Plus)
                            {
                                options = options with { BlendMode = BlendMode.Xor }; // More light than 1 has a test of its own
                            }

                            // Some are empty, and some have one shape.
                            var layers = CreatePictures();
                            using (recorder.Layer(options))
                            {
                                switch (random.NextInt(6))
                                {
                                    case 0:
                                        break;
                                    case 1 or 2:
                                        Fill(recorder, layers, random.NextInt(2) == 0 ? s_everything : CreateRect(isJoined || options.IsSeamless), s_everything, CreateColor());
                                        break;
                                    default:
                                        AddNodes(recorder, layers, s_everything, depth + 1, isJoined || options.IsSeamless);
                                        break;
                                }
                            }
                            for (var j = 0; j < pictures.Length; j++)
                            {
                                for (var k = 0; k < layers[j].Length; k++)
                                {
                                    Blend(j, ref pictures[j][k], layers[j][k] * options.Opacity, options.BlendMode, GetCoverage(clip, k));
                                }
                            }
                            break;
                        default:
                            Fill(recorder, pictures, rect, clip, CreateColor());
                            break;
                    }
                }
            }
        }

        static Vector4D[][] CreatePictures() => [.. Enumerable.Range(0, 5).Select(_ => new Vector4D[Width * Height])];

        Vector4D EncodeResult(Vector4D color) => isEncoded ? color : Encode(color);

        RectF64 CreateRect(bool isWhole)
        {
            var rect = RectF64.FromPoints(new(random.Next(-20, Width + 20), random.Next(-20, Height + 20)), new(random.Next(-20, Width + 20), random.Next(-20, Height + 20)));
            return isWhole || random.NextInt(3) == 0 ? (RectF64)rect.RoundOut() : rect;
        }

        Color CreateColor() => Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), random.NextInt(2) == 0 ? 1 : (float)random.Next(0, 1));

        void Fill(PictureRecorder recorder, Vector4D[][] pictures, RectF64 rect, RectF64 clip, Color color)
        {
            recorder.FillRect(rect, color);
            var source = isEncoded ? GetEncoded(color) : (Vector4D)color.ToPremultiplied();
            var visible = RectF64.Intersect(rect, clip);
            for (var i = 0; i < pictures.Length; i++)
            {
                for (var j = 0; j < pictures[i].Length; j++)
                {
                    Blend(i, ref pictures[i][j], source, BlendMode.SourceOver, GetCoverage(visible, j));
                }
            }
        }

        void Blend(int picture, ref Vector4D pixel, Vector4D source, BlendMode mode, double coverage)
        {
            if (coverage == 0)
            {
                return;
            }
            pixel = Mix(pixel, source, mode, coverage, isClipped: !isFloat);
            if (picture > 0)
            {
                pixel = new(pixel.X * CreateError(), pixel.Y * CreateError(), pixel.Z * CreateError(), Math.Min(pixel.W * CreateError(), 1));
            }
        }

        double CreateError() => 1 + (random.NextInt(2) * 2 - 1) * HalfError;
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth, false)]
    [DataRow(PainterKind.GpuWithDepth, true)]
    [DataRow(PainterKind.Cpu, false)]
    public void ClearRect_UsesItsMatrixAndTheOuterClip(PainterKind kind, bool hasSecondColor)
    {
        using var painter = new TestPainter(kind, Width, Height, renderer => renderer.HasSecondColor = hasSecondColor);
        var actual = painter.Draw(recorder =>
        {
            recorder.FillRect(s_view, Colors.Red);
            using (recorder.Clip(new RectF64(4, 0, 40, 35)))
            {
                recorder.ClearRect(new RectF64(0, 0, 20.5, 50), Matrix3x2F64.CreateTranslation(2, 5));
            }
            recorder.FillRect(new(0, 8, 10, 9), Colors.Blue);
        });
        var erased = new RectF64(4, 5, 22.5, 35);
        for (var i = 0; i < actual.Length; i++)
        {
            var blue = i / Width == 8 && i % Width < 10;
            var expected = blue ? new Vector4D(0, 0, 1, 1) : new Vector4D(1, 0, 0, 1) * (1 - GetCoverage(erased, i));
            Check(expected, actual[i], 0.001, $"Pixel {i % Width}, {i / Width}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth, false)]
    [DataRow(PainterKind.GpuWithDepth, true)]
    [DataRow(PainterKind.Cpu, false)]
    public void AModeWithoutContent_StillChangesWhatIsBelow(PainterKind kind, bool hasSecondColor)
    {
        // The layer is empty, or what is in it is outside of the window or of the clip, or has no opacity.
        using var painter = new TestPainter(kind, Width, Height, renderer => renderer.HasSecondColor = hasSecondColor);
        var clip = new RectF64(10, 8, 40.5, 30);
        foreach (var mode in s_modes)
        {
            var options = new LayerOptions { BlendMode = mode, Opacity = MathF.BitDecrement(1) }; // With 1, SourceOver has no layer
            foreach (var (name, content) in new (string, Action<PictureRecorder>)[]
                     {
                         ("Empty", recorder => recorder.Layer(options).Dispose()),
                         ("Outside of the window", recorder => AddLayer(recorder, options, new(-500, -500, -400, -400))),
                         ("Outside of the clip", recorder => AddLayer(recorder, options, new(60, 40, 80, 50))),
                         ("Without opacity", recorder => AddLayer(recorder, options with { Opacity = 0 }, clip)),
                         ("Partly", recorder => AddLayer(recorder, options, new(20, 20, 70, 25))),
                     })
            {
                foreach (var isPicture in new[] { false, true })
                {
                    var pixels = painter.Draw(recorder =>
                    {
                        recorder.FillRect(new(4, 4, 90, 60), s_below);
                        using var scope = recorder.Clip(clip);
                        if (isPicture)
                        {
                            // The picture around it knows it too. Moved, and again by a second one.
                            var picture = Record(content);
                            recorder.Draw(Record(recorder => recorder.Draw(picture, Matrix3x2F64.CreateTranslation(-300, 0))), Matrix3x2F64.CreateTranslation(300, 0));
                        }
                        else
                        {
                            content(recorder);
                        }
                    });
                    for (var i = 0; i < pixels.Length; i++)
                    {
                        var below = (Vector4D)s_below.ToPremultiplied() * GetCoverage(new(4, 4, 90, 60), i);
                        var source = name == "Partly" ? (Vector4D)Colors.Blue.ToPremultiplied() * GetCoverage(new(20, 20, 70, 25), i) : default;
                        Check(Mix(below, source, mode, GetCoverage(clip, i), isClipped: false), pixels[i], 0.001, $"{mode}, {name}, picture: {isPicture}, pixel {i % Width}, {i / Width}");
                    }
                }
            }
        }

        static void AddLayer(PictureRecorder recorder, LayerOptions options, RectF64 rect)
        {
            using var layer = recorder.Layer(options);
            recorder.FillRect(rect, Colors.Red);
            recorder.FillRect(rect, Colors.Blue);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth, false, false)]
    [DataRow(PainterKind.GpuWithDepth, true, false)]
    [DataRow(PainterKind.GpuWithDepth, false, true)]
    [DataRow(PainterKind.GpuWithDepth, true, true)]
    [DataRow(PainterKind.Cpu, false, false)]
    [DataRow(PainterKind.Cpu, false, true)]
    public void OneShape_LooksTheSameAsItsPage(PainterKind kind, bool hasSecondColor, bool hasClip)
    {
        // A second shape that nobody sees keeps the page.
        using var painter = new TestPainter(kind, Width, Height, renderer => renderer.HasSecondColor = hasSecondColor);
        var gradient = new LinearGradient(new(0, 0), new(Width, 0), Colors.Red, Colors.Blue.WithAlpha(0.3f));
        var image = Bitmap.Create(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, 0, static (pixels, _) =>
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = (byte)(i * 41 + 50);
            }
        });
        var path = new PathBuilder().AddPolygon(new(5, 60), new(48, 3), new(90, 50)).Build();
        var clipRect = new RoundedRectF64(new(8, 6, 85.5, 55), 12);
        var clipCoverage = painter.Draw(recorder =>
        {
            using var clip = recorder.Clip(clipRect);
            recorder.FillRect(s_everything, Colors.White);
        });
        foreach (var mode in s_modes.Where(mode => mode is not (BlendMode.SourceOver or BlendMode.Destination)))
        {
            foreach (var (name, reachesAll, draw) in new (string, bool, Action<PictureRecorder>)[]
                     {
                         ("Color", true, recorder => recorder.FillRect(s_everything, Colors.Orange.WithAlpha(0.7f))),
                         ("Gradient", true, recorder => recorder.FillRect(s_everything, gradient)),
                         ("Image", true, recorder => recorder.DrawImage(image, new RectF64(-3.5, -4, Width + 3, Height + 5.5))),
                         ("Rect", false, recorder => recorder.FillRect(new(10.5, 10.25, 80, 50.5), Colors.Orange)),
                         ("Path", false, recorder => recorder.Fill(path, gradient)),
                         ("Ellipse", false, recorder => recorder.FillEllipse(new(20.5, 10, 70, 50), Colors.Orange.WithAlpha(0.7f))),
                         ("Stroke", false, recorder => recorder.StrokeRect(new(20.5, 10, 70, 50), new Stroke(5), gradient)),
                         ("Shadow", false, recorder => recorder.DrawShadow(new(new RectF64(20.5, 10, 70, 50), 9), new Shadow { Color = Colors.Orange, Blur = 9 })),
                         ("Turned", false, recorder => recorder.FillRect(new(-30, -30, 60, 41), Colors.Orange, Matrix3x2F64.CreateRotation(0.3))), // Its corner is not near the edge of a pixel, or the formula reaches beyond the bounds
                     })
            {
                Draw(isAlone: true, mode == BlendMode.Clear || reachesAll || !mode.ReachesOut(), out var simple);
                Draw(isAlone: false, mode == BlendMode.Clear, out var complete); // Its content does not matter
                for (var i = 0; i < simple.Length; i++)
                {
                    // Where an edge of the clip and one of the shape can be in one pixel, only the single draw knows both of them.
                    if (hasClip && !reachesAll && clipCoverage[i].W is > 0 and < 1)
                    {
                        continue;
                    }
                    Check(complete[i], simple[i], 0.004, $"{mode}, {name}, pixel {i % Width}, {i / Width}");
                }

                void Draw(bool isAlone, bool isDirect, out Vector4[] pixels)
                {
                    pixels = painter.Draw(recorder =>
                    {
                        recorder.FillRect(new(4, 4, 90, 60), s_below);
                        using var clip = hasClip ? recorder.Clip(clipRect) : default;
                        using var layer = recorder.Layer(new LayerOptions { BlendMode = mode, Opacity = 0.8f });
                        draw(recorder);
                        if (!isAlone)
                        {
                            recorder.FillRect(s_everything, Colors.Black.WithAlpha(1e-6f));
                        }
                    });
                    if (painter.Renderer is { } renderer)
                    {
                        Assert.AreEqual(isDirect, renderer.Layers.Passes.ToArray().All(pass => pass.Page is null), $"{mode}, {name}, alone: {isAlone}");
                    }
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void OneShapeWithAMode_IsCutOnlyOnceAtItsOwnEdge(PainterKind kind)
    {
        // The clip and the shape both cover half of the pixel, and it is the same half.
        using var painter = new TestPainter(kind, Width, Height);
        var rect = new RectF64(4.5, 0, 40, Height);
        var path = new PathBuilder().AddPolygon(new(4.5, -1), new(40, -1), new(39, Height + 1), new(4.5, Height + 1)).Build();
        foreach (var isPath in (bool[])[false, true])
        {
            var pixels = painter.Draw(recorder =>
            {
                recorder.FillRect(s_everything, Colors.White);
                using var clip = isPath ? recorder.Clip(path) : recorder.Clip(rect);
                using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOut });
                if (isPath)
                {
                    recorder.Fill(path, Colors.Black);
                }
                else
                {
                    recorder.FillRect(rect, Colors.Black);
                }
            });
            Check(new Vector4(0.5f), pixels[4], isPath ? 1.0 / 255 : 0, $"Path: {isPath}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void OneShapeWithAMode_HasItsExactEdgesInASeamlessLayer(PainterKind kind)
    {
        // The mode ends the samples that the shapes of the outer layer share. So the shape needs none, also if its own layer is seamless.
        using var painter = new TestPainter(kind, Width, Height);
        var path = new PathBuilder().AddPolygon(new(5, 60), new(48, 3), new(90, 50)).Build();
        foreach (var mode in s_modes.Where(mode => !mode.ReachesOut() && mode is not (BlendMode.SourceOver or BlendMode.Destination)))
        {
            foreach (var (hasClip, isCutOnce) in ((bool, bool)[])[(false, false), (true, false), (true, true)])
            {
                foreach (var isPath in (bool[])[false, true])
                {
                    Vector4[] expected = Draw(isSeamless: false, isInnerSeamless: false), one = Draw(isSeamless: true, isInnerSeamless: false), both = Draw(isSeamless: true, isInnerSeamless: true);
                    for (var i = 0; i < expected.Length; i++)
                    {
                        var name = $"{mode}, path: {isPath}, clip: {hasClip}, cut once: {isCutOnce}, pixel {i % Width}, {i / Width}";
                        Check(expected[i], one[i], 1.0 / 255, name);
                        Check(expected[i], both[i], 1.0 / 255, name + ", both layers are seamless");
                    }

                    Vector4[] Draw(bool isSeamless, bool isInnerSeamless) => painter.Draw(recorder =>
                    {
                        using var outer = recorder.Layer(new LayerOptions { IsSeamless = isSeamless, Opacity = 0.9f });
                        recorder.FillRect(new(4, 4, 90, 56), s_below);
                        using var clip = hasClip ? recorder.Clip(new RectF64(9.3, 6.6, 70, 40)) : default;
                        using var inner = recorder.Layer(new LayerOptions { IsSeamless = isInnerSeamless, IsCutOnce = isCutOnce, BlendMode = mode });
                        if (isPath)
                        {
                            recorder.Fill(path, Colors.Orange);
                        }
                        else
                        {
                            recorder.FillRoundedRect(new RoundedRectF64(new RectF64(6.4, 2.7, 80, 50.5), new SizeF64(9, 13.7)), Colors.Orange);
                        }
                    });
                }
            }
        }
    }

    // A color of Display P3 can have such numbers. Multiplied by white, it stays what it is.
    [TestMethod]
    public void ColorsBeyondSrgb_GiveTheSameInEachWay() => CheckPairs(s_modes, s_wideColors);

    // The product of both colors is too large for a float, but not the one with their alphas.
    [TestMethod]
    public void Multiply_OfAHugeColorThatIsNearlyTransparent_IsFinite()
        => CheckPairs([BlendMode.Multiply], [new(32, 0, 0, 1), new(-MathF.ScaleB(1, 125), 0, 0, MathF.ScaleB(1, -124))]);

    private static void CheckPairs(BlendMode[] modes, Vector4[] colors)
    {
        using var blending = new TestPainter(PainterKind.Gpu, colors.Length, colors.Length, static renderer => renderer.HasSecondColor = true);
        using var copying = new TestPainter(PainterKind.Gpu, colors.Length, colors.Length, static renderer => renderer.HasSecondColor = false);
        using var withoutGpu = new TestPainter(PainterKind.Cpu, colors.Length, colors.Length);
        var wrong = new List<string>();
        foreach (var mode in modes)
        {
            foreach (var (name, painter) in new[] { ("two sources", blending), ("copy", copying), ("no GPU", withoutGpu) })
            {
                var pixels = painter.Draw(recorder => AddPairs(recorder, mode, colors));
                for (var i = 0; i < pixels.Length; i++)
                {
                    Vector4 source = Color.FromLinear(colors[i % colors.Length]).ToPremultiplied(), below = Color.FromLinear(colors[i / colors.Length]).ToPremultiplied();
                    var expected = ReferenceBlender.Blend((Vector4D)source, below, mode);
                    if (!(Vector4D.GetError(expected, pixels[i]) <= 0.002))
                    {
                        wrong.Add($"{mode}, {name}, {source} on {below}: {pixels[i]} instead of {expected}");
                    }
                }
            }
        }
        Assert.IsEmpty(wrong, string.Join(Environment.NewLine, wrong));
    }

    [TestMethod]
    public void ColorsBeyondSrgb_AreLimitedFirstWithoutFloats()
    {
        var size = new Size32(s_wideColors.Length, s_wideColors.Length);
        var limited = Array.ConvertAll(s_wideColors, color => Vector4.Clamp(color, Vector4.Zero, Vector4.One));
        using var target = new GpuTarget(size.Width, size.Height, format: PixelFormat.R16_G16_B16_A16_UNorm);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var bitmapRenderer = new BitmapRenderer();
        foreach (var mode in s_modes)
        {
            foreach (var hasSecondColor in new[] { true, false })
            {
                renderer.HasSecondColor = hasSecondColor;
                CollectionAssert.AreEqual(Draw(limited), Draw(s_wideColors), $"{mode}, two sources: {hasSecondColor}");
            }
            CollectionAssert.AreEqual(DrawWithoutGpu(limited), DrawWithoutGpu(s_wideColors), $"{mode}, without a GPU");

            ulong[] Draw(Vector4[] colors)
            {
                var recorder = new PictureRecorder();
                AddPairs(recorder, mode, colors);
                return target.Draw<ulong>(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            }

            byte[] DrawWithoutGpu(Vector4[] colors)
            {
                var recorder = new PictureRecorder();
                AddPairs(recorder, mode, colors);
                var pixels = new byte[size.Width * size.Height * 4];
                bitmapRenderer.Render(new BitmapSpan(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear, pixels, size.Width * 4), recorder, default);
                return pixels;
            }
        }
    }

    // Each pixel has another pair: the column says what is drawn, and the row on what.
    private static void AddPairs(PictureRecorder recorder, BlendMode mode, Vector4[] colors)
    {
        for (var i = 0; i < colors.Length * colors.Length; i++)
        {
            var (column, row) = (i % colors.Length, i / colors.Length);
            var pixel = new RectF64(column, row, column + 1, row + 1);
            using var clip = recorder.Clip(pixel);
            recorder.FillRect(pixel, Color.FromLinear(colors[row]));
            using var layer = recorder.Layer(new LayerOptions { BlendMode = mode });
            recorder.FillRect(pixel, Color.FromLinear(colors[column]));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.Gpu, true)]
    [DataRow(PainterKind.Cpu, false)]
    public void APathWithAMode_ChangesNothingBesideIt(PainterKind kind, bool hasSecondColor)
    {
        // The path ends inside of its last tiles. What is below them, but not below the path, stays.
        using var painter = new TestPainter(kind, Width, Height, renderer => renderer.HasSecondColor = hasSecondColor);
        var path = new PathBuilder().AddPolygon(new(4, 4), new(70, 4), new(80, 24), new(4, 24)).Build();
        var wrong = new List<string>();
        foreach (var mode in s_modes.Where(mode => mode is not (BlendMode.SourceOver or BlendMode.Destination) && !mode.ReachesOut()))
        {
            var pixels = painter.Draw(recorder =>
            {
                recorder.FillRect(s_view, s_below);
                using var layer = recorder.Layer(new LayerOptions { BlendMode = mode });
                recorder.Fill(path, Colors.Orange);
            });
            AddWrongPixels(wrong, mode.ToString(), pixels, new Rect32(4, 4, 80, 24), _ => s_below.ToPremultiplied());
        }
        Assert.IsEmpty(wrong, string.Join("\n", wrong));
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.Gpu, true)]
    [DataRow(PainterKind.Cpu, false)]
    public void TwoPathsWithAMode_DoNotChangeEachOther(PainterKind kind, bool hasSecondColor)
    {
        // Nothing of the second path is near the first one, so they share a pass and its copies. But its last tiles reach over the first one.
        using var painter = new TestPainter(kind, Width, Height, renderer => renderer.HasSecondColor = hasSecondColor);
        var first = new PathBuilder().AddPolygon(new(4, 33), new(70, 33), new(80, 60), new(4, 60)).Build();
        var second = new PathBuilder().AddPolygon(new(4, 4), new(70, 4), new(80, 24), new(4, 24)).Build();
        var wrong = new List<string>();
        foreach (var mode in s_modes.Where(mode => mode is not (BlendMode.SourceOver or BlendMode.Destination) && !mode.ReachesOut()))
        {
            foreach (var hasBackground in (bool[])[true, false])
            {
                var alone = DrawPaths(first);
                var passes = painter.Renderer?.Layers.Passes.Length;
                var both = DrawPaths(first, second);
                Assert.AreEqual(passes, painter.Renderer?.Layers.Passes.Length, $"{mode}, {hasBackground}");
                AddWrongPixels(wrong, $"{mode}, {hasBackground}", both, new Rect32(4, 4, 80, 24), i => alone[i]);

                Vector4[] DrawPaths(params ReadOnlySpan<GeometryPath> paths)
                {
                    var recorder = new PictureRecorder();
                    if (hasBackground)
                    {
                        recorder.FillRect(s_view, s_below);
                    }
                    foreach (var path in paths)
                    {
                        using var layer = recorder.Layer(new LayerOptions { BlendMode = mode });
                        recorder.Fill(path, Colors.Orange);
                    }
                    return painter.Draw(recorder);
                }
            }
        }
        Assert.IsEmpty(wrong, string.Join("\n", wrong));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AfterAFrameWithAMode_TheCallerDrawsToAllPixels(bool isInLayer)
    {
        // A shape that reads a copy of some pixels may only change these. A pipeline of the caller that has the scissor test comes after it.
        using var target = new GpuTarget(Width, Height);
        using var white = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        white.Draw(_ => { }, RgbaFloat.White);
        using var vertexShader = GpuTarget.Device.CreateShader(new ShaderDescription(ShaderStages.Vertex, CompiledShaders.Shaders.Convert_vert.Decompress()));
        using var fragmentShader = GpuTarget.Device.CreateShader(new ShaderDescription(ShaderStages.Fragment, CompiledShaders.Shaders.Convert_frag.Decompress()));
        using var layout = GpuTarget.Device.CreateResourceLayout(new ResourceLayoutDescription(new ResourceLayoutElementDescription("Source", ResourceKind.TextureReadOnly, ShaderStages.Fragment)));
        using var pipeline = GpuTarget.Device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
            BlendStateDescription.SingleOverrideBlend, DepthStencilStateDescription.Disabled, RasterizerStateDescription.CullNone with { ScissorTestEnabled = true }, PrimitiveTopology.TriangleStrip,
            new ShaderSetDescription([], [vertexShader, fragmentShader]), layout, target.Framebuffer.OutputDescription)
        {
            PushConstantRanges = [new(ShaderStages.Fragment, 0, (uint)Unsafe.SizeOf<GpuConvertConstants>())],
        });

        var recorder = new PictureRecorder();
        using (isInLayer ? recorder.Layer(0.5f) : default)
        {
            recorder.FillRect(s_view, s_below);
            using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Darken });
            recorder.FillEllipse(new(12, 12, 28, 28), Colors.Orange);
        }
        var pixels = target.Draw(commands =>
        {
            renderer.Render(commands, target.Framebuffer, recorder, default);
            commands.SetPipeline(pipeline);
            commands.PushConstant(ShaderStages.Fragment, new GpuConvertConstants(default, ColorConversion.None, hasBackground: 0));
            commands.SetGraphicsResources(0, white.Framebuffer.ColorTargets[0].Target);
            commands.Draw(4, 1, 0, 0);
        });
        Assert.AreEqual(BlendWay.Copy, renderer.Layers.GetUses(renderer.Layers.Passes[^(isInLayer ? 2 : 1)])[^1].Way);
        Assert.AreEqual(Width * Height, pixels.Count(pixel => pixel == Vector4.One));
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void RandomPathsWithAMode_ChangeNothingBesideThem(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(5);
        var wrong = new List<string>();
        for (var i = 0; i < 600; i++)
        {
            // Some are in a clip that ends between two pixels, which divides the coverage by its share, and some in a clip with tiles of its own.
            var points = new PointF64[5];
            foreach (ref var point in points.AsSpan())
            {
                point = new(random.Next(5, 65), random.Next(5, 45));
            }
            var path = new PathBuilder().AddPolygon(points).Build();
            var pixels = path.Bounds.RoundOut();
            var clip = new RectF64(pixels.Left - random.Next(0, 4), pixels.Top - random.Next(0, 4), pixels.Right + random.Next(0, 12), pixels.Bottom + random.Next(0, 12));
            var clipPath = new PathBuilder().AddPolygon(new(clip.Left + random.Next(0, 9), clip.Top), new(clip.Right, clip.Top), new(clip.Right, clip.Bottom), new(clip.Left, clip.Bottom)).Build();
            var actual = painter.Draw(recorder =>
            {
                recorder.FillRect(s_view, s_below);
                using var scope = (i % 3) switch { 0 => default, 1 => recorder.Clip(clip), _ => recorder.Clip(clipPath) };
                using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Darken });
                recorder.Fill(path, Colors.Orange);
            });
            AddWrongPixels(wrong, $"Path {i}", actual, pixels, _ => s_below.ToPremultiplied());
        }
        Assert.IsEmpty(wrong, $"{wrong.Count} wrong paths\n" + string.Join("\n", wrong.Take(4)));
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void APicture_IsNoGroup_AndALayerIsOne(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var mode in s_modes.Where(mode => mode is not BlendMode.Destination))
        {
            Action<PictureRecorder> content = recorder =>
            {
                recorder.FillRect(new(20, 0, 50, Height), Color.FromLinear(0.9f, 0.1f, 0.5f, 0.6f));
                using var layer = recorder.Layer(new LayerOptions { BlendMode = mode });
                recorder.FillRect(new(0, 0, 60, 30), Color.FromLinear(0.5f, 0.3f, 0.8f, 0.9f));
                recorder.FillRect(new(0, 0, 40, 30), Color.FromLinear(0.2f, 0.8f, 0.4f));
            };
            var picture = Record(content);
            var alone = painter.Draw(content);
            var expected = painter.Draw(recorder =>
            {
                recorder.FillRect(s_view, s_below);
                content(recorder);
            });
            CollectionAssert.AreEqual(expected, painter.Draw(recorder =>
            {
                recorder.FillRect(s_view, s_below);
                recorder.Draw(picture);
            }), $"{mode}");

            var group = painter.Draw(recorder =>
            {
                recorder.FillRect(s_view, s_below);
                using var layer = recorder.Layer(1);
                recorder.Draw(picture);
            });
            for (var i = 0; i < group.Length; i++)
            {
                Check(Mix(s_below.ToPremultiplied(), alone[i], BlendMode.SourceOver, 1, isClipped: false), group[i], 0.001, $"{mode}, pixel {i % Width}, {i / Width}");
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, PixelFormat.R32_G32_B32_A32_Float)]
    [DataRow(PainterKind.Gpu, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(PainterKind.Cpu, PixelFormat.R32_G32_B32_A32_Float)]
    public void WhatWasInTheTarget_IsNotBelowThePicture(PainterKind kind, PixelFormat format)
    {
        // A hole in the picture shows the target, and all modes work as over nothing.
        using var painter = new TestPainter(kind, Width, Height);
        using var target = new GpuTarget(Width, Height, format: format);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 60, Height), Color.FromLinear(1, 0, 0));
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOut }))
        {
            recorder.FillRect(new(20, 0, Width, Height), Colors.Black);
        }
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
        {
            recorder.FillRect(new(40, 0, 80, Height), Color.FromLinear(0, 0, 1));
        }
        var background = new RgbaFloat(0, 1, 0, 1);
        var pixels = format == PixelFormat.R32_G32_B32_A32_Float ? painter.Draw(recorder, default, new(background.R, background.G, background.B, background.A))
            : Array.ConvertAll(target.Draw<uint>(commands => painter.Renderer!.Render(commands, target.Framebuffer, recorder, default), background), pixel => new Vector4(pixel & 255, pixel >> 8 & 255, pixel >> 16 & 255, pixel >> 24) / 255);
        Vector4 red = new(1, 0, 0, 1), green = new(0, 1, 0, 1), blue = new(0, 0, 1, 1);
        CollectionAssert.AreEqual(new[] { red, green, blue, green }, new[] { pixels[10], pixels[30], pixels[60], pixels[90] });
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, PixelFormat.R32_G32_B32_A32_Float, 1.5f)]
    [DataRow(PainterKind.Gpu, PixelFormat.R16_G16_B16_A16_UNorm, 1f)]
    [DataRow(PainterKind.Cpu, PixelFormat.R32_G32_B32_A32_Float, 1.5f)]
    public void Plus_IsLimitedAfterTheSum(PainterKind kind, PixelFormat format, float largest)
    {
        // Half of a pixel adds half of the light. A target with more light than 1 keeps it, but no alpha is more than 1.
        using var painter = new TestPainter(kind, Width, Height);
        using var target = new GpuTarget(Width, Height, format: format);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Color.FromLinear(0.75f, 0.25f, 0));
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Plus }))
        {
            recorder.FillRect(new(10, 10, 20.5, 20), Color.FromLinear(0.75f, 0.25f, 0.5f));
        }

        // The sum is taken away again, and shows what was there.
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
        {
            recorder.FillRect(s_view, Color.FromLinear(0.5f, 0.5f, 0.5f));
        }
        var options = new RenderOptions { BlendSpace = format == PixelFormat.R32_G32_B32_A32_Float ? BlendSpace.Linear : BlendSpace.EncodedSrgb };
        if (options.BlendSpace == BlendSpace.Linear)
        {
            var pixels = painter.Draw(recorder, options);
            Check(new(largest / 2, 0.25, 0.25, 1), pixels[15 * Width + 15], 0.001, "Inside");
            Check(new(0.5625, 0.1875, 0.125, 1), pixels[15 * Width + 20], 0.001, "Edge");
            Check(new(0.375, 0.125, 0, 1), pixels[15 * Width + 30], 0.001, "Outside");
        }
        else
        {
            // 0.75 as light is more than 0.5 as a number of sRGB, so the sum is limited to 1 before it is multiplied.
            var pixels = target.Draw<ulong>(commands => painter.Renderer!.Render(commands, target.Framebuffer, recorder, options));
            var half = Color.FromLinear(0.5, 0.5, 0.5).ToEncodedSrgb().Red;
            Assert.AreEqual(half * largest, (pixels[15 * Width + 15] & 0xFFFF) / 65535f, 0.001f);
        }
    }

    [TestMethod]
    [DataRow(BlendMode.Overlay, 2, 3)]
    [DataRow(BlendMode.Screen, 1, 1)]
    public void OnlyShapesOnTopOfEachOther_NeedACopyEach(BlendMode mode, int passesBesideEachOther, int passesOnTop)
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var rented = RendererPool.Rent(out var renderer);
        Assert.AreEqual(passesBesideEachOther, CountPasses(new(0, 0, 30, 60), new(33, 0, 60, 60), new(65, 0, 90, 30)));
        Assert.AreEqual(passesOnTop, CountPasses(new(0, 0, 30, 60), new(20, 0, 60, 60), new(65, 0, 90, 30)));

        // Nothing is below them.
        Assert.AreEqual(1, CountPasses(new(0, 0, 30, 60), new(33, 0, 60, 60), new(65, 0, 90, 30), hasBackground: false));

        int CountPasses(RectF64 first, RectF64 second, RectF64 third, bool hasBackground = true)
        {
            Draw(target, renderer, recorder =>
            {
                if (hasBackground)
                {
                    recorder.FillRect(s_view, s_below);
                }
                foreach (var rect in (ReadOnlySpan<RectF64>)[first, second, third])
                {
                    using var layer = recorder.Layer(new LayerOptions { BlendMode = mode });
                    recorder.FillRect(rect, Colors.Orange);
                }
            });
            return renderer.Layers.Passes.Length;
        }
    }

    [TestMethod]
    [DataRow(0, "Page")]
    [DataRow(1, "Copy")]
    [DataRow(2, "Both")]
    public void ModesWithoutMemory_AreNotDrawn(int failing, string name)
    {
        // The copy has no depth, so it is the first color texture of a frame: the pages come after it.
        var textures = new List<Texture>();
        var isFailing = false;
        using var device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = resource =>
            {
                if (resource is Texture { Format: PixelFormat.R16_G16_B16_A16_Float } texture)
                {
                    textures.Add(texture);
                    var isCopy = textures.Count == 2; // After the working target
                    if (isFailing && textures.Count > 1 && (failing == 2 || isCopy == (failing == 1)))
                    {
                        throw new GraphicsException("There is no memory.");
                    }
                }
            },
        });
        using var target = new GpuTarget(Width, Height, hasDepth: true, device: device);
        using var other = new VulkanRenderer(device);
        var all = Draw(target, other, recorder => Record(recorder, hasLayer: true, hasShape: true, hasMask: true));
        Assert.HasCount(4, textures);

        // The layer needs a page and a copy, the shape only a copy, and the mask only a page. Both pages do not fit into one texture.
        var expected = Draw(target, other, recorder => Record(recorder, hasLayer: false, hasShape: failing == 0, hasMask: failing == 1));
        CollectionAssert.AreNotEqual(all, expected);
        using var renderer = new VulkanRenderer(device);
        textures.Clear();
        isFailing = true;
        var actual = Draw(target, renderer, recorder => Record(recorder, hasLayer: true, hasShape: true, hasMask: true), out var result);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Memory }, result);
        for (var i = 0; i < actual.Length; i++)
        {
            Check(expected[i], actual[i], 0.0005, $"{name}, pixel {i % Width}, {i / Width}"); // Without modes, there is no target between that rounds
        }
        isFailing = false;
        CollectionAssert.AreEqual(all, Draw(target, renderer, recorder => Record(recorder, hasLayer: true, hasShape: true, hasMask: true), out result), name);
        Assert.AreEqual(default, result);

        static void Record(PictureRecorder recorder, bool hasLayer, bool hasShape, bool hasMask)
        {
            recorder.FillRect(s_view, s_below);
            if (hasLayer)
            {
                using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Overlay });
                recorder.FillRect(new(0, 0, 30, 30), Colors.Orange);
                recorder.FillEllipse(new(0, 0, 30, 30), Colors.Purple);
            }
            if (hasShape)
            {
                using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Overlay });
                recorder.FillEllipse(new(64, 0, 90, 30), Colors.Purple);
            }
            if (hasMask)
            {
                using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn });
                recorder.FillEllipse(new(0, 0, Width, Height), Colors.Black);
                recorder.FillRect(new(0, 0, 20, 20), Colors.Black);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void HundredsOfLayersWithAMode_AreAllDrawn(PainterKind kind)
    {
        // Each mode has to read what is below it in its layer. All layers share the passes for that.
        using var painter = new TestPainter(kind, Width, Height);
        const int size = 4;
        var pixels = painter.Draw(recorder =>
        {
            for (var i = 0; i < Width * Height / (size * size); i++)
            {
                var rect = RectF64.FromSize(i % (Width / size) * size, i / (Width / size) * size, size - 1, size - 1);
                using var group = recorder.Layer(1);
                recorder.FillRect(rect, Color.FromLinear(1, 0.5f, 0));
                using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference });
                recorder.FillRect(rect, Color.FromLinear(1, 1, 1));
            }
        });
        if (painter.Renderer is { } renderer)
        {
            Assert.AreEqual(3, renderer.Layers.Passes.Length);
        }
        for (var i = 0; i < pixels.Length; i++)
        {
            var isInside = Math.Max(i % Width % size, i / Width % size) < size - 1;
            Check(isInside ? new(0, 0.5f, 1, 1) : default, pixels[i], 0.001, $"Pixel {i % Width}, {i / Width}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void CardsWithModes_ShareTheirPasses(PainterKind kind)
    {
        // Each card has its own ground, then a mode that reads it, a layer above this, and another mode. No card touches another one, so all grounds can be drawn
        // first, although they come after the modes of the cards before them.
        using var painter = new TestPainter(kind, Width, Height);
        const int size = 32; // The cells that remember what was drawn
        var (ground, first, second, third, last) = (Color.FromLinear(0.2f, 0.5f, 0.8f), Color.FromLinear(0.9f, 0.3f, 0.6f), Color.FromLinear(0.1f, 0.8f, 0.2f, 0.7f), Color.FromLinear(1, 0.5f, 0.1f), Color.FromLinear(0, 0, 1, 0.5f));
        var pixels = painter.Draw(recorder =>
        {
            for (var y = 0; y + size <= Height; y += size)
            {
                for (var x = 0; x + size <= Width; x += size)
                {
                    recorder.FillRect(new(x, y, x + 30, y + 30), ground);
                    Blend(BlendMode.Difference, x, y, 20, first);
                    using (recorder.Layer(0.5f))
                    {
                        recorder.FillRect(new(x, y, x + 10, y + 10), second);
                        recorder.FillRect(new(x, y + 5, x + 10, y + 25), second);
                    }
                    Blend(BlendMode.Exclusion, x, y, 8, third);
                    Blend(BlendMode.HardLight, x, y, 8, third);
                }
            }
            recorder.FillRect(new(0, 0, Width, 4), last); // Above all of them

            void Blend(BlendMode mode, int x, int y, int length, Color color)
            {
                // Two shapes, so that they need a page
                using var layer = recorder.Layer(new LayerOptions { BlendMode = mode });
                recorder.FillRect(new(x, y, x + length, y + 2), color);
                recorder.FillRect(new(x, y + 2, x + length, y + length), color);
            }
        });
        if (painter.Renderer is { } renderer)
        {
            // All grounds, all first modes, and all last ones. The layers of the two modes come before them, and each page can have some of both.
            var pages = renderer.Layers.Passes.ToArray().Select(pass => pass.Page).ToArray();
            Assert.AreEqual(3, pages.Count(page => page is null));
            Assert.IsLessThanOrEqualTo(3 + 2 * pages.Distinct().Count(page => page is not null), pages.Length);
        }
        for (var i = 0; i < pixels.Length; i++)
        {
            var (column, row) = (i % Width, i / Width);
            var (x, y, expected) = (column % size, row % size, default(Vector4D));
            if (row < Height / size * size && column < Width / size * size && Math.Max(x, y) < 30)
            {
                expected = (Vector4D)ground.ToPremultiplied();
                expected = Math.Max(x, y) < 20 ? Mix(expected, (Vector4D)first.ToPremultiplied(), BlendMode.Difference, 1, isClipped: true) : expected;
                var count = x < 10 ? (y < 10 ? 1 : 0) + (y is >= 5 and < 25 ? 1 : 0) : 0;
                if (count > 0)
                {
                    var layer = (Vector4D)second.ToPremultiplied();
                    layer = count == 2 ? Mix(layer, layer, BlendMode.SourceOver, 1, isClipped: true) : layer;
                    expected = Mix(expected, layer * 0.5, BlendMode.SourceOver, 1, isClipped: true);
                }
                foreach (var mode in (ReadOnlySpan<BlendMode>)[BlendMode.Exclusion, BlendMode.HardLight])
                {
                    expected = Math.Max(x, y) < 8 ? Mix(expected, (Vector4D)third.ToPremultiplied(), mode, 1, isClipped: true) : expected;
                }
            }
            expected = row < 4 ? Mix(expected, (Vector4D)last.ToPremultiplied(), BlendMode.SourceOver, 1, isClipped: true) : expected;
            Check(expected, pixels[i], 0.003, $"Pixel {column}, {row}");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABackdropInABlendedLayer_ReadsTheContinuedTargetBeforeLaterCards(bool hollow)
    {
        using var target = new GpuTarget(640, 320, hasDepth: true, LayerTargets.Format);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        // All of these shapes share the first segment, even though the tiles of the paths reach into the next cell
        // or the rectangles around the strokes contain the ones that follow them.
        if (hollow)
        {
            for (var inset = 8; inset <= 136; inset += 64)
            {
                using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference });
                recorder.StrokeRect(new(inset, inset, 320 - inset, 320 - inset), new Stroke(2), Colors.Teal);
            }
        }
        else
        {
            recorder.FillRect(new(68, 4, 76, 24), Colors.Blue);
            for (var x = 54; x >= 22; x -= 32)
            {
                using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference });
                recorder.Fill(new PathBuilder().AddPolygon(new(x, 6), new(x + 7, 6), new(x + 7, 17)).Build(), Colors.Teal);
            }
        }
        using (recorder.Clip(new RectF64(0, 0, 320, 320)))
        using (recorder.Layer(new LayerOptions
        {
            BlendMode = BlendMode.Difference,
            BackdropFilter = new OffsetFilter(new(-320, 0)),
            BackdropArea = new RectF64(0, 0, 640, 320),
        }))
        {
            recorder.FillRect(new(24, 6, 40, 18), Colors.White);
        }
        for (var x = 332; x < 630; x += 64)
        {
            recorder.FillRect(new(x, 4, x + 16, 24), Colors.Red);
            using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference });
            recorder.FillRect(new(x, 4, x + 16, 24), Colors.White);
        }
        var options = new RenderOptions { ContinuesTarget = true, BlendSpace = BlendSpace.Linear };
        var pixels = target.Draw<(Half, Half, Half, Half)>(commands => renderer.Render(commands, target.Framebuffer, recorder, options), new(0, 0, 0, 1));
        // The offset takes pixel (336, 16) before the card at 332 turns it red.
        Assert.AreEqual(((Half)0, (Half)0, (Half)0, (Half)1), pixels[16 * 640 + 16]);
        Assert.AreEqual(2, renderer.Layers.Passes.ToArray().Count(pass => pass.Page is null));
    }

    [TestMethod]
    public void FramesOfCardsWithModes_AllocateNothing()
    {
        // The cards move, and each frame has another number of them.
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var (recorder, commands, mostPasses) = (new PictureRecorder(), target.Commands, 0);
        Cycle();
        Assert.AreEqual(0L, AllocatedBytes.Count(Cycle, Cycle));
        Assert.AreEqual(3, mostPasses); // All grounds, the page of the layers, and all modes
        GpuDevice.CheckMessages();

        void Cycle()
        {
            for (var frame = 0; frame < 60; frame++)
            {
                recorder.Clear();
                for (var i = 0; i < 1 + frame % 6; i++)
                {
                    var (x, y) = (i % 3 * 32 + frame % 5, i / 3 * 32);
                    recorder.FillRect(new(x, y, x + 25, y + 25), Colors.Teal);
                    using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference });
                    recorder.FillRect(new(x, y, x + 10, y + 10), Colors.Red);
                    recorder.FillRect(new(x, y + 10, x + 10, y + 20), Colors.White);
                }
                commands.Begin(CommandBufferBeginFlags.OneTime);
                renderer.Render(commands, target.Framebuffer, recorder, default);
                commands.End();
                GpuTarget.Device.Submit(commands).Wait();
                mostPasses = Math.Max(mostPasses, renderer.Layers.Passes.Length);
            }
        }
    }

    [TestMethod]
    public void CopiesOfAPictureWithModes_HaveALimit()
    {
        // 4^12 copies that all need what is below them. The frame ends, and what comes too late is not drawn.
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var rented = RendererPool.Rent(out var renderer);
        renderer.Layers.MaxInterrupts = 5;
        var picture = Record(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference });
            recorder.FillRect(s_view, Color.FromLinear(1, 1, 1));
        });
        for (var i = 0; i < 12; i++)
        {
            var inner = picture;
            picture = Record(recorder =>
            {
                for (var j = 0; j < 4; j++)
                {
                    recorder.Draw(inner);
                }
            });
        }
        var pixels = Draw(target, renderer, recorder =>
        {
            recorder.FillRect(s_view, Color.FromLinear(1, 0, 0));
            recorder.Draw(picture);
        }, out var result);
        Assert.AreEqual(6, renderer.Layers.Passes.Length);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Blending | RenderLimitKinds.Shapes }, result);

        // An odd number of times, white makes the other color.
        Check(new(0, 1, 1, 1), pixels[Width * 30 + 30], 0.001, "Middle");
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void TheEdgeOfAMask_IsTheOneOfAClip(PainterKind kind)
    {
        // The two ways to hide something around an ellipse.
        using var painter = new TestPainter(kind, Width, Height);
        var ellipse = new PathBuilder().AddEllipse(new(10, 5, 80, 60)).Build();
        var clipped = painter.Draw(recorder =>
        {
            using var clip = recorder.Clip(ellipse);
            recorder.FillRect(s_view, s_below);
        });
        var masked = painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(MathF.BitDecrement(1));
            recorder.FillRect(s_view, s_below);
            using var mask = recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn });
            recorder.Fill(ellipse, Colors.Black);
        });
        for (var i = 0; i < clipped.Length; i++)
        {
            Check(clipped[i], masked[i], 0.004, $"Pixel {i % Width}, {i / Width}");
        }
    }

    // What a layer does to a pixel where the clip around it shows a part of it.
    private static Vector4D Mix(Vector4D below, Vector4D source, BlendMode mode, double coverage, bool isClipped)
    {
        if (mode == BlendMode.Plus)
        {
            // The sum is limited, and not each part of it.
            var sum = below + source * coverage;
            var largest = isClipped ? 1 : double.PositiveInfinity;
            return new(Math.Min(sum.X, largest), Math.Min(sum.Y, largest), Math.Min(sum.Z, largest), Math.Min(sum.W, 1));
        }
        return below * (1 - coverage) + ReferenceBlender.Blend(source, below, mode) * coverage;
    }

    private static Vector4D GetEncoded(Color color)
    {
        var (red, green, blue) = color.ToEncodedSrgb();
        return new Vector4D(red, green, blue, 1) * color.A;
    }

    // The color itself has the numbers of sRGB, and is then multiplied by its alpha again.
    private static Vector4D Encode(Vector4D color) => color.W <= 0 ? color
        : new Vector4D(ExactImage.Encode(color.X / color.W), ExactImage.Encode(color.Y / color.W), ExactImage.Encode(color.Z / color.W), 1) * color.W;

    private static double GetCoverage(RectF64 rect, int pixel)
    {
        var (x, y) = (pixel % Width, pixel / Width);
        return Math.Max(0, Math.Min(rect.Right, x + 1) - Math.Max(rect.Left, x)) * Math.Max(0, Math.Min(rect.Bottom, y + 1) - Math.Max(rect.Top, y));
    }

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }

    private static Vector4[] Draw(GpuTarget target, VulkanRenderer renderer, Action<PictureRecorder> draw) => Draw(target, renderer, draw, out _);

    private static Vector4[] Draw(GpuTarget target, VulkanRenderer renderer, Action<PictureRecorder> draw, out RenderResult result)
    {
        var (picture, resultOfFrame) = (Record(draw), default(RenderResult));
        var pixels = target.Draw(commands => resultOfFrame = renderer.Render(commands, target.Framebuffer, picture, default));
        result = resultOfFrame;
        return pixels;
    }

    // Adds a line if pixels outside of a rectangle have another color.
    private static void AddWrongPixels(List<string> wrong, string name, Vector4[] pixels, Rect32 changed, Func<int, Vector4D> getExpected)
    {
        var (count, first) = (0, 0);
        for (var i = pixels.Length - 1; i >= 0; i--)
        {
            if (!changed.Contains(new Point32(i % Width, i / Width)) && Vector4D.GetError(getExpected(i), pixels[i]) > 0.5 / 255)
            {
                (count, first) = (count + 1, i);
            }
        }
        if (count > 0)
        {
            wrong.Add($"{name}: {count} wrong pixels, the first is {first % Width}, {first / Width}: {pixels[first]} instead of {getExpected(first)}");
        }
    }

    private static void Check(Vector4D expected, Vector4 actual, double error, string message)
        => Assert.IsLessThanOrEqualTo(error, Vector4D.GetError(expected, actual), $"{message}: {actual} instead of {expected}");
}
