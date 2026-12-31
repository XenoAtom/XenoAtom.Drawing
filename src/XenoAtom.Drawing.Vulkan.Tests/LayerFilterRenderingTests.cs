using System.Globalization;
using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Layers with a blur, a matrix for their colors, or one color, against a convolution with <see cref="double"/>.</summary>
[TestClass]
[TestCategory("Part1")]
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
                _ => new Matrix3x2F64(0, random.Next(0.5, 1.5), -random.Next(0.5, 1.5), 0, Width, 0),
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
            var expected = BlurReference.Blur(pixels, Width + 2 * Margin, new(0, 0, Width + 2 * Margin, Height + 2 * Margin), Rect32.FromSize(Margin, Margin, Width, Height), deviation, ImageTile.None);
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
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void SlantedBlurs_AreCloseToTheConvolution(PainterKind kind)
    {
        // If a matrix slants a layer, or stretches it and turns it, the blur is an ellipse that lies across the pixels.
        using var painter = new TestPainter(kind, Width, Height);
        using var large = new TestPainter(kind, Width + 2 * Margin, Height + 2 * Margin);
        var random = new RandomNumbers(kind == PainterKind.GpuWithDepth ? 1 : 2);
        Span<double> most = [0, 0, 0];
        string[] texts = ["", "", ""];
        for (var i = 0; i < 60; i++)
        {
            var content = CreateContent(random);
            var matrix = CreateSlantedMatrix(random);
            var blur = Math.Exp(random.Next(Math.Log(1), Math.Log(40)));
            var recorder = new PictureRecorder();
            using (recorder.Layer(new LayerOptions { Blur = blur }))
            {
                recorder.Draw(content);
            }
            var picture = recorder.Finish();
            var actual = painter.Draw(recorder => recorder.Draw(picture, matrix));
            var pixels = large.Draw(recorder => recorder.Draw(content, matrix * Matrix3x2F64.CreateTranslation(Margin, Margin)));
            var kernel = BlurReference.CreateKernel(blur / 2, matrix);

            // The smaller deviation of the ellipse: below two pixels, the pixels along a slanted line are too far from each other for an exact blur.
            var deviation = blur / 2 * GetSmallerScale(matrix);
            var size = deviation < 1 ? 0 : deviation < 2 ? 1 : 2;
            for (var j = random.NextInt(37); j < actual.Length; j += 37)
            {
                var expected = BlurReference.GetPixel(pixels, Width + 2 * Margin, new(0, 0, Width + 2 * Margin, Height + 2 * Margin), Margin + j % Width, Margin + j / Width, kernel, ImageTile.None);
                if (Vector4D.GetError(expected, actual[j]) is var error && !(error <= most[size]))
                {
                    most[size] = error;
                    texts[size] = string.Create(CultureInfo.InvariantCulture, $"Picture {i}, blur {blur:F3}, deviation {deviation:F3}, {matrix}, pixel {j % Width}, {j / Width}: {actual[j]} instead of {(Vector4)expected}, {error / Step:F3} steps");
                }
            }
        }
        Assert.IsTrue(most[0] < 12 * Step && most[1] < 3 * Step && most[2] < 1.2 * Step, string.Join('\n', texts));
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AThinBlur_DoesNotJumpWhenTapsPair(PainterKind kind)
    {
        // Keep the picture fixed as the longer direction crosses the threshold for pairing.
        const int size = 32;
        using var painter = new TestPainter(kind, size, size);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(-50, 16, 80, 17), Colors.White);
        var line = recorder.Finish();
        var matrix = new Matrix3x2F64(1, 0.38, 0, Math.Sqrt(0.4 * 0.4 - 0.38 * 0.38), 0, 0);
        Assert.IsTrue(matrix.TryInvert(out var inverse));
        var before = Draw(4.9999);
        var after = Draw(5.0001);
        Assert.IsGreaterThan(0.4f, before[16 * size + 16].W);
        for (var y = 0; y < size; y++)
        {
            CheckPixel(before[y * size + 16], after[y * size + 16], Step, $"Row {y}");
        }

        Vector4[] Draw(double variance) => painter.Draw(target =>
        {
            var inner = new PictureRecorder();
            using (inner.Layer(new LayerOptions { Blur = 2 * Math.Sqrt(variance) }))
            {
                inner.Draw(line, inverse);
            }
            target.Draw(inner.Finish(), matrix);
        });
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ABlurThatTurns_DoesNotJump(PainterKind kind)
    {
        // The content stays where it is, and only the ellipse of the blur turns. It has other steps along the pixels than across them, others where its longer
        // direction changes from the columns to the rows, and more or fewer copies.
        const int size = 64;
        const double angle = Math.PI / 720;
        using var painter = new TestPainter(kind, size, size);
        var text = "";
        var isRight = true;
        foreach (var (along, across) in new[] { (20, 5), (12, 4), (6, 3), (3, 1.5), (2, 0.7), (1.2, 0.3), (0.5, 0.2) })
        {
            var (before, first, worst) = (default(Vector4[]), default(Vector4[]), (Error: 0.0, Degrees: 0.0));
            for (var i = 0; i <= 720; i++)
            {
                var matrix = Matrix3x2F64.CreateScale(along, across) * Matrix3x2F64.CreateRotation(i * angle, new(size / 2, size / 2));
                Assert.IsTrue(matrix.TryInvert(out var toLayer));
                var pixels = painter.Draw(recorder =>
                {
                    var inner = new PictureRecorder();
                    using (inner.Layer(new LayerOptions { Blur = 2 }))
                    {
                        inner.Draw(s_edges, toLayer);
                    }
                    recorder.Draw(inner.Finish(), matrix);
                });
                for (var j = 0; before is not null && j < pixels.Length; j++)
                {
                    worst = Vector4D.GetError(before[j], pixels[j]) is var error && error > worst.Error ? (error, i * 0.25) : worst;
                }
                (before, first) = (pixels, first ?? pixels);
            }

            // How much an edge changes at most with each angle, and one step more. A blur of less than a pixel is not exact in a direction between the pixels.
            var most = 0.242 * angle * (along * along - across * across) / (2 * across * across) + (across > 1 ? 1 : 4) * Step;
            text += string.Create(CultureInfo.InvariantCulture, $"{along} x {across}: {worst.Error / Step:F3} of {most / Step:F3} steps at {worst.Degrees} degrees. ");
            isRight &= worst.Error < most;

            // After half a turn, it is the same again.
            Compare(first!, before!, 0.1 * Step, $"{along} x {across}");
        }
        Assert.IsTrue(isRight, text);
    }

    // Edges in several directions, and a thin line.
    private static readonly Picture s_edges = CreateEdges();

    private static Picture CreateEdges()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(-200, -200, 30.3, 24.6), Colors.White);
        recorder.Fill(new PathBuilder().MoveTo(new(70, 20)).LineTo(new(20, 90)).LineTo(new(90, 90)).Close().Build(), Colors.Red);
        recorder.FillRect(new(48.2, -100, 49.2, 200), Colors.Lime);
        return recorder.Finish();
    }

    // It turns and stretches, or slants, and moves the middle of the target to itself.
    internal static Matrix3x2F64 CreateSlantedMatrix(RandomNumbers random)
    {
        var matrix = random.NextInt(3) switch
        {
            0 => Matrix3x2F64.CreateScale(random.Next(0.4, 1.4), random.Next(0.4, 1.4)) * Matrix3x2F64.CreateRotation(random.Next(0, 6)),
            1 => new(1, random.Next(-0.8, 0.8), 0, random.NextInt(2) * 2 - 1, 0, 0),
            _ => new(random.Next(0.6, 1.2), random.Next(-0.4, 0.4), random.Next(-0.4, 0.4), random.Next(0.6, 1.2), 0, 0),
        };
        return Matrix3x2F64.CreateTranslation(-Width / 2, -Height / 2) * matrix * Matrix3x2F64.CreateTranslation(Width / 2, Height / 2);
    }

    // How large the smaller axis of a circle is after a matrix.
    private static double GetSmallerScale(in Matrix3x2F64 matrix)
    {
        var sum = matrix.M11 * matrix.M11 + matrix.M12 * matrix.M12 + matrix.M21 * matrix.M21 + matrix.M22 * matrix.M22;
        return Math.Sqrt((sum - Math.Sqrt(Math.Max(sum * sum - 4 * matrix.Determinant * matrix.Determinant, 0))) / 2);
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
            var shadow = Record(recorder => recorder.DrawShadow(rect, new Shadow { Color = color, Blur = blur }));
            var picture = Record(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { Blur = blur, TintColor = color });
                recorder.FillRoundedRect(rect, Colors.White);
            });
            foreach (var matrix in new Matrix3x2F64[]
            {
                Matrix3x2F64.Identity,
                Matrix3x2F64.CreateScale(1.4, 0.8) * Matrix3x2F64.CreateRotation(0.6, new(40, 60)),
                new(1, 0.5, 0, 1, 0, -40),
                new(1, 0, -0.7, 1, 40, 0),
            })
            {
                Compare(painter.Draw(recorder => recorder.Draw(shadow, matrix)), painter.Draw(recorder => recorder.Draw(picture, matrix)), 0.007, $"Blur {blur}, {matrix}");
            }
        }

        static Picture Record(Action<PictureRecorder> draw)
        {
            var recorder = new PictureRecorder();
            draw(recorder);
            return recorder.Finish();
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
        var countOfEmpty = 0;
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
                5 => new(CreateRow(), CreateRow(), CreateRow(), CreateRow(), Vector4.Abs(CreateRow())), // It fills what is empty
                _ => new(CreateRow(), CreateRow(), CreateRow(), CreateRow(), CreateRow() with { W = 0 }),
            };
            var isMask = i % 5 == 4;
            Color? color = i % 3 == 0 ? Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0.2, 1)) : null;
            var opacity = i % 4 == 0 ? 0.5f : 1;
            var before = DrawPixels(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Plus }); // It stays a layer
                recorder.Draw(content);
            });
            var actual = DrawPixels(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { ColorMatrix = matrix, IsLuminanceMask = isMask, TintColor = color, Opacity = opacity });
                recorder.Draw(content);
            });
            var values = color is { } value ? (Vector4D)(isEncoded ? ToEncoded(value) : value.ToPremultiplied()) : default;
            for (var j = 0; j < actual.Length; j++)
            {
                if (before[j].W is < 0.02f and > 0 || (has8Bits && before[j].W == 0 && IsBesideColor(before, j)))
                {
                    continue; // The numbers of a pixel with 8 bits are not exact enough, and a very small alpha is 0 there
                }
                countOfEmpty += before[j].W == 0 ? 1 : 0;
                var expected = Apply(matrix, before[j], isMask);
                expected = (color is null ? expected : values * expected.W) * opacity;
                var error = has8Bits ? 3 * Step / Math.Max(before[j].W, 0.1f) * 3 : 0.0015 * (1 + Vector4D.GetError(default, expected)) / Math.Max(before[j].W, 0.05f);
                CheckPixel((Vector4)expected, actual[j], error, $"Picture {i}, {before[j]}, pixel {j % Width}, {j / Width}");
            }
        }
        Assert.IsGreaterThan(10_000, countOfEmpty);

        static bool IsBesideColor(Vector4[] pixels, int index)
        {
            for (var y = Math.Max(index / Width - 1, 0); y <= Math.Min(index / Width + 1, Height - 1); y++)
            {
                for (var x = Math.Max(index % Width - 1, 0); x <= Math.Min(index % Width + 1, Width - 1); x++)
                {
                    if (pixels[y * Width + x].W > 0)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        Vector4 CreateRow() => new((float)random.Next(-1, 1.5), (float)random.Next(-1, 1.5), (float)random.Next(-1, 1.5), (float)random.Next(-0.5, 0.8));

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

        Vector4D Apply(ColorMatrix matrix, Vector4D pixel, bool isMask)
        {
            // No pixel here has an alpha between 0 and one step of 8 bits, where the color counts in proportion
            var light = pixel.W == 0 ? default : new Vector4D(pixel.X / pixel.W, pixel.Y / pixel.W, pixel.Z / pixel.W, pixel.W);
            Vector4D color = new(Limit(Dot(matrix.Red, matrix.Constants.X)), Limit(Dot(matrix.Green, matrix.Constants.Y)), Limit(Dot(matrix.Blue, matrix.Constants.Z)), 1);
            var alpha = Math.Clamp(Dot(matrix.Alpha, matrix.Constants.W), 0, 1);
            return color * (isMask ? alpha * Math.Clamp(color.X * 0.2126 + color.Y * 0.7152 + color.Z * 0.0722, 0, 1) : alpha);

            double Dot(Vector4 row, float constant) => light.X * row.X + light.Y * row.Y + light.Z * row.Z + light.W * row.W + constant;
        }

        double Limit(double light) => isClipped ? Math.Clamp(light, 0, 1) : light;

        static Vector4 ToEncoded(Color color)
        {
            var (red, green, blue) = color.ToEncodedSrgb();
            return new Vector4(red, green, blue, 1) * color.A;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void APixelThatIsNearlyTransparent_GetsALittleOfAnAlphaMadeOfItsColor(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        ReadOnlySpan<double> steps = [0.01, 0.25, 0.5, 1, 2, 100];
        foreach (var constant in (ReadOnlySpan<float>)[0, 0.25f])
        {
            var matrix = new ColorMatrix(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, new(0.5f, 0, 0, 0), new(0, 0, 0, constant));
            foreach (var step in steps)
            {
                var pixels = painter.Draw(recorder =>
                {
                    using var clip = recorder.Clip(new RectF64(0, 0, 100, Height));
                    using var layer = recorder.Layer(new LayerOptions { ColorMatrix = matrix });
                    recorder.FillRect(new(0, 0, 50, Height), Colors.White.WithAlpha(step / 255));
                });

                // Below one step of 8 bits, there is no jump from a pixel that nobody sees to one that everybody sees
                var share = (float)Math.Min(step, 1);
                var (alpha, light) = (0.5f * share + constant, constant > 0 ? share : 1);
                CheckPixel(new Vector4(light, light, light, 1) * alpha, pixels[20 * Width + 20], 0.002, $"{step} steps, {constant}");
                CheckPixel(new(0, 0, 0, constant), pixels[20 * Width + 70], 0.001, $"Beside {step} steps, {constant}");
            }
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
            using var mask = recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn, IsLuminanceMask = true });
            recorder.FillRect(new(0, 0, 40, Height / 2), Colors.White);
            recorder.FillRect(new(0, Height / 2, 40, Height), Colors.White.WithAlpha(0.25));
            recorder.FillRect(new(40, 0, 80, Height), Color.FromLinear(0, 1, 0));
            recorder.FillRect(new(80, 0, 120, Height), Colors.Black);
        });
        var numbers = below.ToPremultiplied();
        CheckPixel(numbers, pixels[20 * Width + 20], 0.001, "White");
        CheckPixel(numbers * 0.25f, pixels[100 * Width + 20], 0.001, "White with an alpha");
        CheckPixel(numbers * 0.7152f, pixels[60 * Width + 60], 0.001, "Green");
        CheckPixel(default, pixels[60 * Width + 100], 0.001, "Black");
        CheckPixel(default, pixels[60 * Width + 140], 0.001, "Nothing");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AMatrixThatGivesAnAlphaToNothing_FillsItsClip(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        Vector4 filled = new(0.25f, 0, 0.5f, 0.5f), below = new(1, 1, 1, 1); // The first one is multiplied by its alpha
        var matrix = new ColorMatrix(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, 0.5f * Vector4.UnitW, new(0.5f, 0, 1, 0.5f));
        RectF64 clip = new(20, 10, 100, 90);
        Rect32 inside = new(20, 10, 100, 90), everything = new(0, 0, Width, Height);

        Check("In a clip", inside, filled, recorder => DrawIn(recorder, clip, default));
        Check("Without a clip", everything, filled, recorder => DrawIn(recorder, null, default));
        Check("With an opacity", inside, filled * 0.5f, recorder => DrawIn(recorder, clip, new() { Opacity = 0.5 }));
        Check("With a color", inside, new Vector4(0, 0.25f, 0, 0.25f), recorder => DrawIn(recorder, clip, new() { TintColor = Color.FromLinear(0, 1, 0, 0.5) }));
        Check("Seamless", inside, filled, recorder => DrawIn(recorder, clip, new() { IsSeamless = true }));
        Check("In a layer", inside, filled * 0.5f, recorder =>
        {
            using var layer = recorder.Layer(0.5);
            DrawIn(recorder, clip, default);
        });
        Check("In a layer with a blur, far from its end", new(50, 40, 70, 60), filled, recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Blur = 10 });
            DrawIn(recorder, clip, default);
        }, isOnlyInside: true);
        Check("In a picture that is turned", everything, filled, recorder =>
        {
            var picture = new PictureRecorder();
            DrawIn(picture, null, default);
            recorder.Draw(picture.Finish(), Matrix3x2F64.CreateScale(0.01, 3) * Matrix3x2F64.CreateRotation(0.7) * Matrix3x2F64.CreateTranslation(500, -70));
        });
        foreach (var blur in new[] { 3e6, 1e300 })
        {
            // Hardly anything of the content can be seen after such a blur, but the matrix comes after it.
            Check($"With a blur of {blur:0} pixels", inside, filled, recorder => DrawIn(recorder, clip, new() { Blur = blur }));
        }
        foreach (var distance in new[] { 2e15, -2e15 })
        {
            Check("In a clip far away", inside, filled, recorder =>
            {
                var picture = new PictureRecorder();
                DrawIn(picture, clip.Offset(new(distance, 0)), default);
                recorder.Draw(picture.Finish(), Matrix3x2F64.CreateTranslation(-distance, 0));
            });
        }
        foreach (var scale in new[] { 1e-16, 1e6, 1e12 })
        {
            foreach (var angle in new[] { 0, 0.7 })
            {
                Check($"In a picture with the scale {scale} and the angle {angle}", everything, filled, recorder =>
                {
                    var picture = new PictureRecorder();
                    DrawIn(picture, null, default);
                    recorder.Draw(picture.Finish(), Matrix3x2F64.CreateScale(scale) * Matrix3x2F64.CreateRotation(angle) * Matrix3x2F64.CreateTranslation(50, 20));
                });
            }
        }
        Check("Over something", inside, below * 0.5f + filled, recorder =>
        {
            recorder.FillRect(clip, Colors.White);
            DrawIn(recorder, clip, default);
        });
        Check("A backdrop over nothing", inside, filled, recorder => recorder.DrawBackdrop(clip, new Backdrop { ColorMatrix = matrix }));
        Check("A backdrop with a blur over nothing", inside, filled, recorder => recorder.DrawBackdrop(clip, new Backdrop { ColorMatrix = matrix, Blur = 8 }));

        // A shape in the layer: its alpha counts for a half, so the rest is filled, and its color gets the constants.
        var pixels = painter.Draw(recorder =>
        {
            using var outer = recorder.Clip(clip);
            using var layer = recorder.Layer(new LayerOptions { ColorMatrix = matrix });
            recorder.FillRect(new(40, 30, 60, 50), Color.FromLinear(0.25, 0.5, 0));
        });
        CheckPixel(new Vector4(0.75f, 0.5f, 1, 1), pixels[40 * Width + 50], 0.001, "The shape");
        CheckPixel(filled, pixels[70 * Width + 50], 0.001, "Beside the shape");
        CheckPixel(default, pixels[100 * Width + 50], 0, "Outside of the clip");

        void DrawIn(PictureRecorder recorder, RectF64? area, LayerOptions options)
        {
            using var outer = area is { } rect ? recorder.Clip(rect) : default;
            using var layer = recorder.Layer(options with { ColorMatrix = matrix });
        }

        void Check(string name, Rect32 area, Vector4 expected, Action<PictureRecorder> draw, bool isOnlyInside = false)
        {
            var pixels = painter.Draw(draw);
            for (var i = 0; i < pixels.Length; i++)
            {
                var isInside = area.Contains(new Point32(i % Width, i / Width));
                if (isInside || !isOnlyInside)
                {
                    CheckPixel(isInside ? expected : default, pixels[i], 0.001, $"{name}, pixel {i % Width}, {i / Width}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AMaskByLuminance_KeepsTheEdgeOfItsShapes(PainterKind kind)
    {
        // A mask by luminance multiplies, so the edge of a white circle is the one of a mask by alpha. LuminanceToAlpha has lost it: white is opaque, however little of it there is.
        using var painter = new TestPainter(kind, Width, Height);
        var expected = Draw(new() { BlendMode = BlendMode.DestinationIn });
        Compare(expected, Draw(new() { BlendMode = BlendMode.DestinationIn, IsLuminanceMask = true }), 0.001, "A mask by luminance");
        Compare(expected, Draw(new() { BlendMode = BlendMode.DestinationIn, ColorMatrix = ColorMatrix.Identity, IsLuminanceMask = true, TintColor = Colors.Red }), 0.001, "With a color");
        var replaced = Draw(new() { BlendMode = BlendMode.DestinationIn, ColorMatrix = ColorMatrix.LuminanceToAlpha });
        var count = 0;
        for (var i = 0; i < expected.Length; i++)
        {
            if (expected[i].W is > 0.05f and < 0.95f)
            {
                count++;
                CheckPixel(Colors.Teal.ToPremultiplied(), replaced[i], 0.01, "LuminanceToAlpha");
            }
        }
        Assert.IsGreaterThan(100, count);

        Vector4[] Draw(LayerOptions options) => painter.Draw(recorder =>
        {
            using var group = recorder.Layer(1);
            recorder.FillRect(new(0, 0, Width, Height), Colors.Teal);
            using var mask = recorder.Layer(options);
            recorder.FillEllipse(new(20.3, 10.2, 130.6, 110.9), Colors.White);
        });
    }

    [TestMethod]
    public void AModeThatReadsWhatIsBelow_DoesNotCutTheNextFilter()
    {
        // The mode and a step of the blur are in the same page, so also in the same pass. Only the mode is limited to some of its pixels.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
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
        using var rented = RendererPool.Rent(out var renderer);
        using var rentedSmall = RendererPool.Rent(out var small);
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
            using (recorder.Layer(new LayerOptions { Blur = random.NextAny(), ColorMatrix = i % 2 == 0 ? new(CreateRow(), CreateRow(), CreateRow(), CreateRow(), CreateRow()) : null, IsLuminanceMask = i % 5 == 0, TintColor = i % 3 == 0 ? Color.FromLinear(CreateNumber(), CreateNumber(), CreateNumber(), CreateNumber()) : null, Opacity = CreateNumber(), BlendMode = (BlendMode)random.NextInt(30) }))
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
    public void BlursInASmallTarget_AreAllDrawn(PainterKind kind)
    {
        // Each blur needs a hundred times the pixels of the target. The shapes reach so far that the blurs change nothing, so the color can be computed.
        using var painter = new TestPainter(kind, 32, 24);
        var (expected, random) = (Vector4.Zero, new Random(1));
        var pixels = painter.Draw(recorder =>
        {
            for (var i = 0; i < 40; i++)
            {
                var color = new Vector4(random.NextSingle(), random.NextSingle(), random.NextSingle(), 1);
                using var layer = recorder.Layer(new LayerOptions { Blur = 100, Opacity = 0.25 });
                recorder.FillRect(new(-5000, -5000, 5000, 5000), Color.FromLinear(color));
                expected += (color - expected) * 0.25f;
            }
        });
        Assert.AreEqual(default, painter.Result);
        for (var i = 0; i < pixels.Length; i++)
        {
            CheckPixel(expected, pixels[i], 0.002, $"Pixel {i}");
        }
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
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels | RenderLimitKinds.Shapes }, painter.Result);
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void FastBlur_RoundsLargeCopiesBeforeTheSamplerBias(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var blur = new BlurFilter(new SizeF64(1024, 0)) { Quality = BlurQuality.Fast };
        foreach (var filter in (LayerFilter[])[blur, new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.75)) { Input = blur }])
        {
            var pixels = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { Filter = filter });
                recorder.FillRect(new(-8192, 0, 0, Height), Colors.White);
            });

            // After nine halvings the centers of columns 1 and 2 are 0.75 and 1.25 sampler steps
            // from the origin. Both should read step 1, not two different places on the edge.
            Assert.IsInRange(0.3f, 0.7f, pixels[1].W);
            Assert.AreEqual(pixels[1], pixels[2]);
        }
    }

    [TestMethod]
    public void FastBlur_MatchesCpuWithOneAxisHalvedAndFractionalOffsets()
    {
        using var gpu = new TestPainter(PainterKind.Gpu, Width, Height);
        using var cpu = new TestPainter(PainterKind.Cpu, Width, Height);
        var area = new RectF64(19, 13, 135, 107);
        foreach (var edges in (ImageTile[])[ImageTile.None, ImageTile.Clamp, ImageTile.Repeat, ImageTile.Mirror])
        {
            var input = new CropFilter(area);
            var horizontal = new BlurFilter(new SizeF64(20, 0)) { Quality = BlurQuality.Fast, Edges = edges, Input = input };
            var vertical = new BlurFilter(new SizeF64(0, 14)) { Quality = BlurQuality.Fast, Edges = edges, Input = input };
            var first = new OffsetFilter(new(2.375, -0.375)) { Input = horizontal };
            var second = new OffsetFilter(new(-0.625, 3.125)) { Input = vertical };
            var blend = new BlendFilter(BlendMode.Screen, second) { Input = first };
            var shadow = new DropShadowFilter(new(-2.25, 3.75), new SizeF64(16, 0), Colors.Navy) { Input = blend, Quality = BlurQuality.Fast };
            var recorder = new PictureRecorder();
            using (recorder.Layer(new LayerOptions { Filter = new ColorMatrixFilter(ColorMatrix.CreateSaturation(0.8)) { Input = shadow } }))
            {
                recorder.FillRect(new(14, 20, 75, 120), Colors.Red);
                recorder.FillRect(new(104, 0, 140, 62), Colors.Teal);
            }
            var options = new RenderOptions { Background = default(Color) };
            var whole = gpu.Draw(recorder, options);
            Compare(cpu.Draw(recorder, options), whole, 0.004, edges.ToString());

            var part = new Rect32(16, 97, 39, 114);
            var partial = gpu.Draw(recorder, options with { Area = part });
            for (var y = part.Top; y < part.Bottom; y++)
            {
                for (var x = part.Left; x < part.Right; x++)
                {
                    Assert.AreEqual(whole[y * Width + x], partial[y * Width + x], $"{edges}, {x}, {y}");
                }
            }
        }
    }

    [TestMethod]
    public void FastBlur_MatchesCpuAcrossLayersBackdropsSlantsAndGraphs()
    {
        using var gpu = new TestPainter(PainterKind.Gpu, Width, Height);
        using var cpu = new TestPainter(PainterKind.Cpu, Width, Height);

        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Colors.White);

        // Upright fast blur layer
        using (recorder.Layer(new LayerOptions { Blur = 24 }))
        {
            recorder.FillRoundedRect(new(new(14, 16, 74, 68), 8), Colors.Coral);
            recorder.FillEllipse(new(32, 24, 88, 76), Colors.Teal.WithAlpha(0.75));
        }

        // Slanted fast blur layer (non-uniform scale + rotation)
        var slant = Matrix3x2F64.CreateScale(4.5, 1.4) * Matrix3x2F64.CreateRotation(0.6) * Matrix3x2F64.CreateTranslation(110, 12);
        slant.TryInvert(out var toSlant);
        var content = new PictureRecorder();
        content.FillRect(new(90, 18, 138, 62), Colors.Navy);
        var contentPicture = content.Finish();
        var slanted = new PictureRecorder();
        using (slanted.Layer(new LayerOptions { Blur = 8 }))
        {
            slanted.Draw(contentPicture, toSlant);
        }
        recorder.Draw(slanted.Finish(), slant);

        // Fast blurred backdrop
        recorder.DrawBackdrop(new RectF64(18, 56, 112, 112), new Backdrop { Blur = 20 });
        recorder.FillRoundedRect(new(new(18, 56, 112, 112), 10), Colors.White.WithAlpha(0.35));

        // Filter graph with BlurFilter + ColorMatrixFilter + DropShadowFilter
        var blurStep = new BlurFilter(18) { Edges = ImageTile.Mirror };
        var graph = new ColorMatrixFilter(ColorMatrix.CreateSaturation(1.4f)) { Input = blurStep };
        using (recorder.Layer(new LayerOptions { Filter = graph }))
        {
            recorder.FillRect(new(100, 68, 148, 108), Colors.Crimson);
        }
        using (recorder.Layer(new LayerOptions { Filter = new DropShadowFilter(new SizeF64(4, 5), 16, Colors.Black.WithAlpha(0.6)) }))
        {
            recorder.FillEllipse(new(12, 8, 44, 38), Colors.Gold);
        }

        var picture = recorder.Finish();
        var fast = new RenderOptions { Background = Colors.White, BlurQuality = BlurQuality.Fast };
        var gpuPixels = gpu.Draw(r => r.Draw(picture), fast);
        var cpuPixels = cpu.Draw(r => r.Draw(picture), fast);
        Compare(cpuPixels, gpuPixels, 0.004, "GPU vs CPU fast blur");

        // Partial area redraw matches full frame on GPU
        var area = new Rect32(28, 24, 128, 102);
        var partial = gpu.Draw(r => r.Draw(picture), fast with { Area = area });
        for (var y = area.Top; y < area.Bottom; y++)
        {
            for (var x = area.Left; x < area.Right; x++)
            {
                var i = y * Width + x;
                CheckPixel(gpuPixels[i], partial[i], 0.001, $"Partial fast blur pixel {x}, {y}");
            }
        }

        // PictureImage invalidates when switching BlurQuality between Exact and Fast
        var card = new PictureRecorder();
        using (card.Layer(new LayerOptions { Blur = 18 }))
        {
            card.FillRect(new(16, 16, 64, 64), Colors.Blue);
        }
        var image = new PictureImage(card.Finish(), new(0, 0, 80, 80), new(80, 80));
        var imageRecorder = new PictureRecorder();
        imageRecorder.FillRect(new(0, 0, Width, Height), Colors.White);
        imageRecorder.DrawImage(image, new(10, 10, 90, 90));
        var imagePicture = imageRecorder.Finish();
        var exactImg = gpu.Draw(r => r.Draw(imagePicture), new RenderOptions { BlurQuality = BlurQuality.Exact });
        var fastImg = gpu.Draw(r => r.Draw(imagePicture), fast);
        var cpuFastImg = cpu.Draw(r => r.Draw(imagePicture), fast);
        Compare(cpuFastImg, fastImg, 0.004, "PictureImage fast blur GPU vs CPU");
        var diff = 0.0;
        for (var i = 0; i < exactImg.Length; i++)
        {
            diff = Math.Max(diff, Vector4D.GetError(exactImg[i], fastImg[i]));
        }
        Assert.IsGreaterThan(1e-5, diff, "PictureImage did not re-render when switching BlurQuality");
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
