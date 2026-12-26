using System.Globalization;
using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Layers with a blur, a matrix for their colors, or one color, against a convolution with <see cref="double"/>.</summary>
[TestClass]
public sealed class LayerFilterRenderingTests
{
    private const int Width = 160;
    private const int Height = 120;

    // What the reference knows around the target. The largest blur that it can have reaches so far.
    private const int Margin = 144;

    // One step of a target with 8 bits.
    private const double Step = 1 / 255.0;

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void RandomBlurs_AreCloseToTheConvolution(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        using var large = new TestPainter(kind, Width + 2 * Margin, Height + 2 * Margin);
        var random = new RandomNumbers(kind == PainterKind.GpuWithDepth ? 1 : 2);
        var worst = (Error: 0.0, Text: "");
        for (var i = 0; i < 60; i++)
        {
            var content = CreateContent(random);
            var matrix = (i % 5) switch
            {
                0 or 1 => Matrix3x2F64.Identity,
                2 => Matrix3x2F64.CreateScale(random.Next(0.5, 1.5), random.Next(0.5, 1.5)),
                3 => Matrix3x2F64.CreateRotation(random.Next(0, 6), new(Width / 2, Height / 2)),
                _ => new Matrix3x2F64(random.Next(0.6, 1.2), random.Next(-0.4, 0.4), random.Next(-0.4, 0.4), random.Next(0.6, 1.2), random.Next(-20, 20), random.Next(-20, 20)),
            };

            // It is 1.75 times the blur that it reaches, and a matrix makes it larger.
            var blur = Math.Exp(random.Next(Math.Log(0.5), Math.Log(50)));
            var recorder = new PictureRecorder();
            using (recorder.Layer(new LayerOptions { Blur = blur }))
            {
                recorder.Draw(content);
            }
            var picture = recorder.Finish();
            var actual = painter.Draw(recorder => recorder.Draw(picture, matrix));
            var deviation = new SizeF64(blur / 2 * Math.Sqrt(matrix.M11 * matrix.M11 + matrix.M21 * matrix.M21), blur / 2 * Math.Sqrt(matrix.M12 * matrix.M12 + matrix.M22 * matrix.M22));
            var pixels = large.Draw(recorder => recorder.Draw(content, matrix * Matrix3x2F64.CreateTranslation(Margin, Margin)));
            var expected = BlurReference.Blur(pixels, Width + 2 * Margin, new(0, 0, Width + 2 * Margin, Height + 2 * Margin), Rect32.FromSize(Margin, Margin, Width, Height), deviation, repeatsEdge: false);
            for (var j = 0; j < actual.Length; j++)
            {
                var error = Vector4D.GetError(expected[j], actual[j]);
                if (!(error <= worst.Error))
                {
                    worst = (error, string.Create(CultureInfo.InvariantCulture, $"Picture {i}, blur {blur:F3}, {matrix}, pixel {j % Width}, {j / Width}: {actual[j]} instead of {(Vector4)expected[j]}, {error / Step:F3} steps"));
                }
            }
        }
        Assert.IsLessThan(1.2 * Step, worst.Error, worst.Text);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, FinePart.Rows)]
    [DataRow(PainterKind.Cpu, FinePart.Rows)]
    [DataRow(PainterKind.Gpu, FinePart.RowsOnBlack)]
    [DataRow(PainterKind.Cpu, FinePart.RowsOnBlack)]
    [DataRow(PainterKind.Gpu, FinePart.CoveredRect)]
    [DataRow(PainterKind.Cpu, FinePart.CoveredRect)]
    [DataRow(PainterKind.Gpu, FinePart.Stripes)]
    [DataRow(PainterKind.Cpu, FinePart.Stripes)]
    [DataRow(PainterKind.Gpu, FinePart.StripesOfAGradient)]
    [DataRow(PainterKind.Cpu, FinePart.StripesOfAGradient)]
    [DataRow(PainterKind.Gpu, FinePart.PixelsOfAnImage)]
    [DataRow(PainterKind.Cpu, FinePart.PixelsOfAnImage)]
    public void FineParts_AreBlurredAsTheyAreDrawn(PainterKind kind, FinePart part)
    {
        using var painter = new TestPainter(kind, FineParts.Size.Width, FineParts.Size.Height);
        var (worst, text) = (0.0, "");
        foreach (var deviation in FineParts.Deviations)
        {
            var picture = FineParts.CreatePicture(part, deviation);
            var error = FineParts.GetError(painter.Draw(recorder => recorder.Draw(picture)), part, deviation);
            worst = Math.Max(worst, error);
            text += string.Create(CultureInfo.InvariantCulture, $"Deviation {deviation}: {error / Step:F3} steps. ");
        }
        Assert.IsLessThan(Step, worst, text);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ARoundedRect_HasTheShadowOfTheFormula(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var color = Color.FromLinear(0.9f, 0.4f, 0.1f, 0.7f);
        foreach (var blur in new[] { 4, 9.5, 20, 45 })
        {
            var rect = new RoundedRectF64(new(40.25, 30.5, 121, 88), 11);
            var expected = painter.Draw(recorder => recorder.DrawShadow(rect, new Shadow { Color = color, Blur = blur }));
            var actual = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { Blur = blur, TintColor = color });
                recorder.FillRoundedRect(rect, Colors.White);
            });
            Compare(expected, actual, 0.007, $"Blur {blur}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AFilterColor_ClampsTheAlphaBeforeItTintsTheLayer(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 2, 2);
        var pixels = painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { TintColor = Colors.Red.WithAlpha(2) });
            recorder.FillRect(new(0, 0, 2, 2), Colors.White.WithAlpha(0.5f));
        });
        Assert.AreEqual(new Vector4(0.5f, 0, 0, 0.5f), pixels[0]);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AFilteredLayer_UsesTheBlurInPixelsEvenAtExtremeScales(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var expected = DrawAtScale(1);
        Assert.IsGreaterThan(0.4f, expected[16 * Width + 8].W);
        foreach (var scale in new[] { 1e160, 1e-180 })
        {
            Compare(expected, DrawAtScale(scale), Step, $"Scale {scale}");
        }

        Vector4[] DrawAtScale(double scale) => painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Blur = 4 / scale });
            recorder.FillRect(new(8 / scale, 8 / scale, 24 / scale, 24 / scale), Colors.Red);
        }, new RenderOptions { Transform = Matrix3x2F64.CreateScale(scale) });
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ContentOutsideOfTheTarget_IsSeenWithItsBlur(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var rect = new RectF64(-60, 20, -5, 100);
        var expected = painter.Draw(recorder => recorder.DrawShadow(rect, new Shadow { Color = Colors.Teal, Blur = 30 }));
        Assert.IsGreaterThan(0.2f, expected[60 * Width].W);
        var recorder = new PictureRecorder();
        Record(recorder);
        var picture = recorder.Finish();

        Check("Layer", recorder => Record(recorder));
        Check("Picture", recorder => recorder.Draw(picture));
        Check("Moved picture", recorder =>
        {
            recorder.Draw(new PictureRecorder().Finish());
            var other = new PictureRecorder();
            Record(other, -500);
            recorder.Draw(other.Finish(), Matrix3x2F64.CreateTranslation(500, 0));
        });
        Check("Layer in a layer", recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { IsSeamless = true });
            recorder.Draw(picture);
        });
        Check("Layer that is mixed", recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Plus });
            recorder.Draw(picture);
        });

        // A blur of a blur: the variances are added.
        Check("Two blurs", recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Blur = 18 });
            Record(recorder, 0, 24);
        });

        // The clip in the layer is blurred too, but not the one around it.
        Check("Clip in the layer", recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Blur = 30 });
            using var clip = recorder.Clip(rect);
            recorder.FillRect(new(-1000, -1000, 1000, 1000), Colors.Teal);
        });
        using (recorder.Clip(new RectF64(10, 0, 30, 50)))
        {
            Record(recorder);
        }
        picture = recorder.Finish();
        var cut = painter.Draw(recorder => recorder.Draw(picture));
        for (var i = 0; i < cut.Length; i++)
        {
            CheckPixel(new Rect32(10, 0, 30, 50).Contains(new Point32(i % Width, i / Width)) ? expected[i] : default, cut[i], 0.007, $"Clip around it, pixel {i % Width}, {i / Width}");
        }

        void Check(string name, Action<PictureRecorder> draw) => Compare(expected, painter.Draw(draw), 0.007, name);

        void Record(PictureRecorder recorder, double x = 0, double blur = 30)
        {
            using var layer = recorder.Layer(new LayerOptions { Blur = blur });
            recorder.FillRect(rect.Offset(new(x, 0)), Colors.Teal);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear, PixelFormat.R32_G32_B32_A32_Float)]
    [DataRow(PainterKind.Gpu, BlendSpace.EncodedSrgb, PixelFormat.R16_G16_B16_A16_UNorm)]
    [DataRow(PainterKind.Gpu, BlendSpace.EncodedSrgb, PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear, PixelFormat.R32_G32_B32_A32_Float)]
    public void AMatrixAndAColor_ChangeTheFinishedLayer(PainterKind kind, BlendSpace space, PixelFormat format)
    {
        // The content has all pixels of the target, once as it is, and once with a filter.
        using var painter = new TestPainter(kind, Width, Height);
        using var target = new GpuTarget(Width, Height, format: format);
        var random = new RandomNumbers(4);
        var (isEncoded, isClipped, has8Bits) = (space == BlendSpace.EncodedSrgb, format != PixelFormat.R32_G32_B32_A32_Float, format == PixelFormat.R8_G8_B8_A8_UNorm);
        for (var i = 0; i < 40; i++)
        {
            var content = CreateContent(random);
            var matrix = (i % 8) switch
            {
                0 => ColorMatrix.LuminanceToAlpha,
                1 => ColorMatrix.CreateSaturation(0),
                2 => ColorMatrix.CreateBrightness(3),
                3 => ColorMatrix.Identity,
                4 => default,
                _ => new(CreateRow(), CreateRow(), CreateRow(), CreateRow()),
            };
            Color? color = i % 3 == 0 ? Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0.2, 1)) : null;
            var opacity = i % 4 == 0 ? 0.5f : 1;
            var before = DrawPixels(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Plus }); // It stays a layer
                recorder.Draw(content);
            });
            var actual = DrawPixels(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { ColorMatrix = matrix, TintColor = color, Opacity = opacity });
                recorder.Draw(content);
            });
            var values = color is { } value ? (Vector4D)(isEncoded ? ToEncoded(value) : value.ToPremultiplied()) : default;
            for (var j = 0; j < actual.Length; j++)
            {
                if (before[j].W is < 0.02f and > 0)
                {
                    continue; // The numbers of a pixel with 8 bits are not exact enough
                }
                var expected = before[j].W == 0 ? default : Apply(matrix, before[j]);
                expected = (color is null ? expected : values * expected.W) * opacity;
                var error = has8Bits ? 3 * Step / Math.Max(before[j].W, 0.1f) * 3 : 0.0015 * (1 + Vector4D.GetError(default, expected)) / Math.Max(before[j].W, 0.05f);
                CheckPixel((Vector4)expected, actual[j], error, $"Picture {i}, {before[j]}, pixel {j % Width}, {j / Width}");
            }
        }

        Vector4 CreateRow() => new((float)random.Next(-1, 1.5), (float)random.Next(-1, 1.5), (float)random.Next(-1, 1.5), (float)random.Next(-0.3, 0.3));

        Vector4[] DrawPixels(Action<PictureRecorder> draw)
        {
            var recorder = new PictureRecorder();
            draw(recorder);
            var options = new RenderOptions { BlendSpace = space };
            return format switch
            {
                PixelFormat.R8_G8_B8_A8_UNorm => [.. target.Draw<uint>(Render).Select(static pixel => new Vector4(pixel & 255, (pixel >> 8) & 255, (pixel >> 16) & 255, pixel >> 24) / 255)],
                PixelFormat.R16_G16_B16_A16_UNorm => [.. target.Draw<ulong>(Render).Select(static pixel => new Vector4(pixel & 65535, (pixel >> 16) & 65535, (pixel >> 32) & 65535, pixel >> 48) / 65535)],
                _ => painter.Draw(recorder, options),
            };

            void Render(CommandBuffer commands) => painter.Renderer!.Render(commands, target.Framebuffer, recorder, options);
        }

        Vector4D Apply(ColorMatrix matrix, Vector4D pixel)
        {
            var light = new Vector4D(pixel.X / pixel.W, pixel.Y / pixel.W, pixel.Z / pixel.W, 1);
            var alpha = Math.Min(pixel.W * Math.Max(Dot(matrix.AlphaFactor), 0), 1);
            return new(Limit(Dot(matrix.Red)) * alpha, Limit(Dot(matrix.Green)) * alpha, Limit(Dot(matrix.Blue)) * alpha, alpha);

            double Dot(Vector4 row) => light.X * row.X + light.Y * row.Y + light.Z * row.Z + row.W;
        }

        double Limit(double light) => isClipped ? Math.Clamp(light, 0, 1) : light;

        static Vector4 ToEncoded(Color color)
        {
            var (red, green, blue) = color.ToSrgbF32();
            return new Vector4(red, green, blue, 1) * color.A;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AMaskByLuminance_ShowsWhatIsBelowItsBrightParts(PainterKind kind)
    {
        // The example of the docs
        using var painter = new TestPainter(kind, Width, Height);
        var below = Color.FromLinear(0.8f, 0.4f, 0.2f, 0.9f);
        var pixels = painter.Draw(recorder =>
        {
            using var group = recorder.Layer(new LayerOptions { IsSeamless = true });
            recorder.FillRect(new(0, 0, Width, Height), below);
            using var mask = recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn, ColorMatrix = ColorMatrix.LuminanceToAlpha });
            recorder.FillRect(new(0, 0, 40, Height), Colors.White);
            recorder.FillRect(new(40, 0, 80, Height), Color.FromLinear(0, 1, 0));
            recorder.FillRect(new(80, 0, 120, Height), Colors.Black);
        });
        var numbers = below.ToPremultiplied();
        CheckPixel(numbers, pixels[60 * Width + 20], 0.001, "White");
        CheckPixel(numbers * 0.7152f, pixels[60 * Width + 60], 0.001, "Green");
        CheckPixel(default, pixels[60 * Width + 100], 0.001, "Black");
        CheckPixel(default, pixels[60 * Width + 140], 0.001, "Nothing");
    }

    [TestMethod]
    public void AModeThatReadsWhatIsBelow_DoesNotCutTheNextFilter()
    {
        // The mode and a step of the blur are in the same page, so also in the same pass. Only the mode is limited to some of its pixels.
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var expected = DrawBoth(hasMode: false);
        var actual = DrawBoth(hasMode: true);
        for (var i = 0; i < actual.Length; i++)
        {
            if (i % Width >= 40)
            {
                CheckPixel(expected[i], actual[i], 0.001, $"Pixel {i % Width}, {i / Width}");
            }
        }
        Assert.IsGreaterThan(0.5f, actual[60 * Width + 90].W);

        Vector4[] DrawBoth(bool hasMode) => Draw(target, renderer, recorder =>
        {
            if (hasMode)
            {
                using var group = recorder.Layer(new LayerOptions { Opacity = 0.5f });
                recorder.FillRect(new(5, 5, 35, 35), Colors.Teal);
                recorder.FillRect(new(10, 5, 35, 35), Colors.Teal);
                using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Overlay });
                recorder.FillRect(new(10, 10, 30, 30), Colors.Orange);
                recorder.FillRect(new(12, 10, 30, 30), Colors.Orange);
            }
            using var blurred = recorder.Layer(new LayerOptions { Blur = 12 });
            recorder.FillRect(new(70, 40, 110, 80), Colors.Purple);
        });
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void EachMode_MixesTheFinishedFilter(PainterKind kind, BlendSpace space)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(9);
        foreach (var mode in Enum.GetValues<BlendMode>())
        {
            var (below, content) = (CreateContent(random), CreateContent(random));
            var filter = new LayerOptions { Blur = random.NextInt(3) * 7, ColorMatrix = ColorMatrix.CreateSaturation(0.5f), TintColor = (int)mode % 3 == 0 ? Colors.Orange : null };

            // One layer for both, or one for each. A step of a 16-bit float is more after the way back from sRGB.
            var error = space == BlendSpace.Linear ? 0.004 : 0.009;
            var expected = DrawBoth(hasTwoLayers: true, content);
            Compare(expected, DrawBoth(hasTwoLayers: false, content), error, $"{mode}");

            // Without a pixel, some modes still change what is below them.
            var empty = new PictureRecorder().Finish();
            Compare(DrawBoth(hasTwoLayers: true, empty), DrawBoth(hasTwoLayers: false, empty), error, $"{mode} of nothing");

            Vector4[] DrawBoth(bool hasTwoLayers, Picture content)
            {
                var recorder = new PictureRecorder();
                recorder.Draw(below);
                using (recorder.Clip(new RoundedRectF64(new(15, 10, 130, 100), 20)))
                using (recorder.Layer(hasTwoLayers ? new LayerOptions { BlendMode = mode, Opacity = 0.8f } : new LayerOptions { BlendMode = mode, Opacity = 0.8f, Blur = filter.Blur, ColorMatrix = filter.ColorMatrix, TintColor = filter.TintColor }))
                {
                    using var layer = hasTwoLayers ? recorder.Layer(filter) : default;
                    recorder.Draw(content);
                }
                return painter.Draw(recorder, new() { BlendSpace = space });
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ASeamlessLayer_IsBlurredWithoutItsSeams(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var blur in new[] { 0, 3, 40 })
        {
            var options = new LayerOptions { Blur = blur, ColorMatrix = ColorMatrix.CreateBrightness(0.5f) };
            var expected = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(options);
                using var seamless = recorder.Layer(new LayerOptions { IsSeamless = true });
                AddShapes(recorder);
            });
            var actual = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { Blur = blur, ColorMatrix = options.ColorMatrix, IsSeamless = true });
                AddShapes(recorder);
            });
            Compare(expected, actual, 1e-5, $"Blur {blur}");

            // Both shapes are white, so there is no edge between them.
            var alpha = Enumerable.Range(60, 30).Select(x => actual[60 * Width + x].W).ToArray();
            Assert.IsLessThan(0.02f, alpha.Max() - alpha.Min(), $"Blur {blur}");
        }

        static void AddShapes(PictureRecorder recorder)
        {
            recorder.Fill(new PathBuilder().AddPolygon(new(-100, -100), new(70, -100), new(80, 300), new(-100, 300)).Build(), Colors.White);
            recorder.Fill(new PathBuilder().AddPolygon(new(70, -100), new(300, -100), new(300, 300), new(80, 300)).Build(), Colors.White);
        }
    }

    [TestMethod]
    public void ManyFilters_ShareTheirPassesAndPages()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        using var small = new VulkanRenderer(GpuTarget.Device);
        small.Layers.MaxPagesPerLevel = 1;
        var random = new RandomNumbers(3);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Colors.White);
        for (var i = 0; i < 200; i++)
        {
            using var layer = recorder.Layer(new LayerOptions { Blur = 9, Opacity = 0.8f });
            var (x, y) = (random.Next(-10, Width), random.Next(-10, Height));
            recorder.FillRect(new(x, y, x + 12, y + 7), Colors.Blue.WithAlpha((float)random.Next(0.3, 1)));
        }
        var expected = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));

        // Without a working target: the content, one copy, two blurs and the frame. A page has no place for all of them.
        Assert.IsLessThan(30, renderer.TargetChanges);
        var pages = PartOfAFilterTests.GetPagesWithFilter(renderer);
        var actual = target.Draw(commands => small.Render(commands, target.Framebuffer, recorder, default));
        Assert.IsGreaterThan(renderer.TargetChanges, small.TargetChanges);

        // The layers have other places in their pages, which change no bit.
        var errors = expected.Zip(actual, static (first, second) => Vector4D.GetError(first, second)).ToArray();
        var worst = Array.IndexOf(errors, errors.Max());
        Assert.AreEqual(0, errors[worst], $"Pixel {worst % Width}, {worst / Width}: {actual[worst]} instead of {expected[worst]}, with pages of {PartOfAFilterTests.GetPagesWithFilter(small)} instead of {pages}");
    }

    [TestMethod]
    public void WithoutMemory_AFilteredLayerIsNotDrawn()
    {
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
        using var other = new VulkanRenderer(device);
        var (with, without) = (new PictureRecorder(), new PictureRecorder());
        Record(with, hasFilter: true);
        Record(without, hasFilter: false);
        var all = Draw(other, with);
        var count = textures.Count;
        Assert.IsGreaterThan(4, count);
        var expected = Draw(other, without);
        CollectionAssert.AreNotEqual(all, expected);
        for (var i = 0; i < count; i++)
        {
            using var renderer = new VulkanRenderer(device);
            isFailing = index => index == i;
            CollectionAssert.AreEqual(expected, Draw(renderer, with), $"Texture {i}");
            isFailing = static _ => false;
            CollectionAssert.AreEqual(all, Draw(renderer, with), $"After texture {i}");
        }

        Vector4[] Draw(VulkanRenderer renderer, PictureRecorder recorder)
        {
            textures.Clear();
            return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        }

        static void Record(PictureRecorder recorder, bool hasFilter)
        {
            recorder.FillRect(new(0, 0, Width, Height), Colors.White);
            if (hasFilter)
            {
                using var layer = recorder.Layer(new LayerOptions { Blur = 30 });
                recorder.FillRect(new(30, 30, 90, 90), Colors.Red);
                recorder.FillEllipse(new(50, 30, 120, 90), Colors.Blue);
            }
            recorder.FillRect(new(100, 10, 150, 50), Colors.Teal.WithAlpha(0.5f));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AnyNumbers_DoNoHarm(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(7);
        var reference = new PictureRecorder();
        reference.FillRect(new(10, 10, 60, 60), Colors.Red);
        using (reference.Layer(new LayerOptions { Blur = 12 }))
        {
            reference.FillRect(new(70, 20, 130, 90), Colors.Blue);
        }
        var expected = painter.Draw(reference);
        for (var i = 0; i < 300; i++)
        {
            var recorder = new PictureRecorder();
            using (recorder.Layer(new LayerOptions { Blur = random.NextAny(), ColorMatrix = i % 2 == 0 ? new(CreateRow(), CreateRow(), CreateRow(), CreateRow()) : null, TintColor = i % 3 == 0 ? Color.FromLinear(CreateNumber(), CreateNumber(), CreateNumber(), CreateNumber()) : null, Opacity = CreateNumber(), BlendMode = (BlendMode)random.NextInt(30) }))
            {
                recorder.FillRect(new(random.NextFinite(), random.NextFinite(), 50, 60), Color.FromLinear(CreateNumber(), CreateNumber(), CreateNumber()));
                recorder.FillEllipse(new(20, 10, random.NextFinite(), 90), Colors.Red.WithAlpha(0.5f));
            }
            var picture = recorder.Finish();
            recorder.FillRect(new(0, 0, 20, 20), Colors.White);
            recorder.Draw(picture, i % 4 == 0 ? new(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny()) : Matrix3x2F64.Identity);
            painter.Draw(recorder);
        }

        // The device is not lost, and nothing stays from these frames.
        CollectionAssert.AreEqual(expected, painter.Draw(reference));

        Vector4 CreateRow() => new(CreateNumber(), CreateNumber(), CreateNumber(), CreateNumber());

        float CreateNumber() => random.NextInt(3) == 0 ? (float)random.NextAny() : (float)random.Next(-1, 2);
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void CopiesOfABlur_HaveALimit(PainterKind kind)
    {
        // 4^12 blurs as large as the target. The frame ends, and what was drawn before the limit is right.
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { Blur = 60 }))
        {
            recorder.FillRect(new(-1000, -1000, 1000, 1000), Color.FromLinear(0, 1, 0));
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
        var pixels = painter.Draw(recorder => recorder.Draw(picture));
        CheckPixel(new(0, 1, 0, 1), pixels[Width * 50 + 50], 0.002, "Middle");
    }

    // Some shapes with many edges, also beyond the target.
    internal static Picture CreateContent(RandomNumbers random)
    {
        var recorder = new PictureRecorder();
        var image = Bitmap.Create(new(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, random, static (pixels, random) =>
        {
            foreach (ref var number in pixels)
            {
                number = (byte)(random.NextInt(2) * 255);
            }
        });
        for (var i = 0; i < 7; i++)
        {
            var rect = RectF64.FromPoints(new(random.Next(-60, 220), random.Next(-60, 180)), new(random.Next(-60, 220), random.Next(-60, 180)));
            var color = Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0.3, 1));
            switch (random.NextInt(5))
            {
                case 0:
                    recorder.FillRect(rect, color);
                    break;
                case 1:
                    recorder.FillRoundedRect(new(rect, 9), color);
                    break;
                case 2:
                    recorder.FillEllipse(rect, new LinearGradient(rect.TopLeft, rect.BottomRight, color, Colors.Blue));
                    break;
                case 3:
                    recorder.Stroke(new PathBuilder().AddEllipse(rect).Build(), new Stroke(3), color);
                    break;
                default:
                    recorder.DrawImage(image, rect);
                    break;
            }
        }
        return recorder.Finish();
    }

    private static Vector4[] Draw(GpuTarget target, VulkanRenderer renderer, Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
    }

    private static void Compare(Vector4[] expected, Vector4[] actual, double error, string message)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            CheckPixel(expected[i], actual[i], error, $"{message}, pixel {i % Width}, {i / Width}");
        }
    }

    private static void CheckPixel(Vector4 expected, Vector4 actual, double error, string message)
        => Assert.IsLessThanOrEqualTo(error, Vector4D.GetError(expected, actual), $"{message}: {actual} instead of {expected}");
}
