using System.Globalization;
using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Backdrops: what is below them, with a blur and other colors, against a convolution with <see cref="double"/>.</summary>
[TestClass]
[TestCategory("Part5")]
public sealed class BackdropRenderingTests
{
    private const int Width = 160;
    private const int Height = 120;

    // One step of a target with 8 bits.
    private const double Step = 1 / 255.0;

    private static readonly RectF64 s_view = new(0, 0, Width, Height);

    [TestMethod]
    [DataRow(PainterKind.Gpu, "Frame")]
    [DataRow(PainterKind.GpuWithDepth, "Frame")]
    [DataRow(PainterKind.GpuWithDepth, "Layer")]
    [DataRow(PainterKind.GpuWithDepth, "SeamlessLayer")]
    [DataRow(PainterKind.GpuWithDepth, "FilteredLayer")]
    [DataRow(PainterKind.Cpu, "Frame")]
    [DataRow(PainterKind.Cpu, "Layer")]
    [DataRow(PainterKind.Cpu, "SeamlessLayer")]
    [DataRow(PainterKind.Cpu, "FilteredLayer")]
    public void RandomBackdrops_AreCloseToTheConvolution(PainterKind kind, string place)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(place.Length + (kind == PainterKind.GpuWithDepth ? 1 : 0));
        var worst = (Error: 0.0, Text: "");
        for (var i = 0; i < 16; i++)
        {
            // Beyond the pixels of the target or of the clip around the layer, the ones at the edge are repeated, also if nothing is there.
            var area = place == "Frame" ? new Rect32(0, 0, Width, Height) : Rect32.FromSize(random.NextInt(40), random.NextInt(30), 40 + random.NextInt(80), 40 + random.NextInt(50));
            var actions = new List<Action<PictureRecorder>>();
            for (var j = 0; j < 4; j++)
            {
                // Shapes, sometimes in a picture of their own, and a backdrop that sees all of it: also the backdrops before it.
                var content = LayerFilterRenderingTests.CreateContent(random);
                actions.Add(recorder => recorder.Draw(content));
                var before = DrawAll();
                var rect = new RoundedRectF64(RectF64.FromPoints(new(random.Next(-20, 180), random.Next(-20, 140)), new(random.Next(-20, 180), random.Next(-20, 140))), random.Next(0, 30));
                var matrix = (j % 3) switch
                {
                    0 => Matrix3x2F64.Identity,
                    1 => Matrix3x2F64.CreateScale(random.Next(0.5, 1.5), random.Next(0.5, 1.5)),
                    _ => Matrix3x2F64.CreateRotation(random.Next(0, 6), new(Width / 2, Height / 2)),
                };
                var blur = Math.Exp(random.Next(Math.Log(0.5), Math.Log(i % 4 == 0 ? 300 : 40)));
                var picture = Record(recorder => recorder.DrawBackdrop(rect, new Backdrop { Blur = blur }));
                actions.Add(i % 2 == 0 ? recorder => recorder.Draw(picture, matrix) : recorder => recorder.DrawBackdrop(rect, new Backdrop { Blur = blur }, matrix));
                var actual = DrawAll();

                // In a seamless layer, a corner is a path of lines and no formula: with a second contour, it is one here too. The backdrop is mixed there
                // like a blend mode, so without samples.
                var coverage = painter.Draw(recorder =>
                {
                    using var view = recorder.Clip(new RectF64(area.Left, area.Top, area.Right, area.Bottom));
                    using var clip = place == "SeamlessLayer"
                        ? recorder.Clip(new PathBuilder().AddRoundedRect(rect).AddRect(new(0, -2000, 1, -1999)).Build(), matrix)
                        : recorder.Clip(rect, matrix);
                    recorder.FillRect(s_view, Colors.White);
                });
                var deviation = new SizeF64(blur / 2 * Math.Sqrt(matrix.M11 * matrix.M11 + matrix.M21 * matrix.M21), blur / 2 * Math.Sqrt(matrix.M12 * matrix.M12 + matrix.M22 * matrix.M22));
                var blurred = BlurReference.Blur(before, Width, area, area, deviation, ImageTile.Clamp);
                for (var k = 0; k < actual.Length; k++)
                {
                    var (x, y) = (k % Width, k / Width);
                    var share = area.Contains(new Point32(x, y)) ? coverage[k].W : 0;
                    var behind = share > 0 ? blurred[(y - area.Top) * area.Width + x - area.Left] : default;
                    var expected = (Vector4D)before[k] * (1 - share) + behind * share;
                    var error = Vector4D.GetError(expected, actual[k]);
                    if (!(error <= worst.Error))
                    {
                        worst = (error, string.Create(CultureInfo.InvariantCulture, $"Picture {i}, backdrop {j} {rect}, blur {blur:F3}, {matrix}, area {area}, pixel {x}, {y}: {actual[k]} instead of {(Vector4)expected}, {error / Step:F3} steps"));
                    }
                }
            }

            Vector4[] DrawAll() => painter.Draw(recorder =>
            {
                using var clip = place == "Frame" ? default : recorder.Clip(new RectF64(area.Left, area.Top, area.Right, area.Bottom));
                using var layer = place == "Frame" ? default : recorder.Layer(place switch
                {
                    "FilteredLayer" => new LayerOptions { Blur = 1e-6 }, // Less than what changes a pixel
                    _ => new LayerOptions { BlendMode = BlendMode.Plus, IsSeamless = place == "SeamlessLayer" }, // With another mode, it stays a layer
                });
                foreach (var action in actions)
                {
                    action(recorder);
                }
            });
        }
        Assert.IsLessThan(1.2 * Step, worst.Error, worst.Text);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlurQuality.Fast)]
    [DataRow(PainterKind.Cpu, BlurQuality.Fast)]
    [DataRow(PainterKind.Gpu, BlurQuality.Exact)]
    [DataRow(PainterKind.Cpu, BlurQuality.Exact)]
    public void SlantedBackdrop_RepeatsInputPixelsBeforeBothPasses(PainterKind kind, BlurQuality quality)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var matrix = new Matrix3x2F64(1, 1, 0, 1, 0, 0);
        foreach (var blur in (double[])[2, 12])
        {
            // Moving the left edge into the picture adds 64 copies of the black pixel at the edge.
            var edge = Draw(0);
            var extended = Draw(64);
            for (var x = 0; x < 12; x++)
            {
                var i = Width * (Height / 2) + x;
                Assert.AreEqual(extended[i + 64].X, edge[i].X, 0.001f, $"Blur {blur}, column {x}");
            }

            Vector4[] Draw(int offset) => painter.Draw(recorder =>
            {
                recorder.FillRect(s_view, Colors.Black);
                recorder.FillRect(new(1 + offset, 0, Width, Height), Colors.White);
                recorder.DrawBackdrop(new RectF64(-500, -500, 500, 500), new Backdrop { Blur = blur, BlurQuality = quality }, matrix);
            });
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void SlantedBackdrops_AreCloseToTheConvolution(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(3);
        var worst = (Error: 0.0, Text: "");
        for (var i = 0; i < 20; i++)
        {
            var content = LayerFilterRenderingTests.CreateContent(random);
            var (matrix, blur) = (LayerFilterRenderingTests.CreateSlantedMatrix(random), random.Next(10, 40));
            var before = painter.Draw(recorder => recorder.Draw(content));
            var actual = painter.Draw(recorder =>
            {
                recorder.Draw(content);
                recorder.DrawBackdrop(new RectF64(-1000, -1000, 1000, 1000), new Backdrop { Blur = blur }, matrix);
            });
            var kernel = BlurReference.CreateKernel(blur / 2, matrix);
            for (var j = random.NextInt(97); j < actual.Length; j += 97)
            {
                var expected = BlurReference.GetPixel(before, Width, new(0, 0, Width, Height), j % Width, j / Width, kernel, ImageTile.Clamp);
                if (Vector4D.GetError(expected, actual[j]) is var error && !(error <= worst.Error))
                {
                    worst = (error, string.Create(CultureInfo.InvariantCulture, $"Picture {i}, blur {blur:F3}, {matrix}, pixel {j % Width}, {j / Width}: {actual[j]} instead of {(Vector4)expected}, {error / Step:F3} steps"));
                }
            }
        }
        Assert.IsLessThan(1.5 * Step, worst.Error, worst.Text);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Gpu, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void Colors_AreTheOnesOfALayerWithThisMatrix(PainterKind kind, BlendSpace space)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(6);
        foreach (var matrix in new[] { ColorMatrix.CreateSaturation(0), ColorMatrix.CreateSaturation(1.8f), ColorMatrix.CreateBrightness(0.4f), ColorMatrix.LuminanceToAlpha, default })
        {
            foreach (var blur in new[] { 0, 6 })
            {
                var content = LayerFilterRenderingTests.CreateContent(random);
                var expected = DrawIn(recorder =>
                {
                    recorder.FillRect(s_view, Colors.SlateGray);
                    recorder.Draw(content);
                    if (blur > 0)
                    {
                        recorder.DrawBackdrop(s_view, new Backdrop { Blur = blur });
                    }
                }, new LayerOptions { ColorMatrix = matrix });
                var actual = DrawIn(recorder =>
                {
                    recorder.FillRect(s_view, Colors.SlateGray);
                    recorder.Draw(content);
                    recorder.DrawBackdrop(s_view, new Backdrop { Blur = blur, ColorMatrix = matrix });
                }, null);

                // One step of a 16-bit float in a page can differ, which is more for a larger number. The matrix makes it larger, and so does the way back
                // from sRGB.
                var error = space == BlendSpace.Linear ? 0.002 : 0.004;
                for (var i = 0; i < expected.Length; i++)
                {
                    CheckPixel(expected[i], actual[i], error * Math.Max(1, Vector4D.GetError(default, expected[i])), $"{matrix}, blur {blur}, pixel {i % Width}, {i / Width}");
                }
            }
        }

        Vector4[] DrawIn(Action<PictureRecorder> draw, LayerOptions? options)
        {
            var recorder = new PictureRecorder();
            using (options is { } layer ? recorder.Layer(layer) : default)
            {
                draw(recorder);
            }
            return painter.Draw(recorder, new() { BlendSpace = space });
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void OnlyWhatThePictureDrewBefore_IsSeen(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var backdrop = new Backdrop { Blur = 20 };
        Action<PictureRecorder> below = static recorder => recorder.FillRect(new(0, 0, 80, Height), Colors.Red);
        var expected = painter.Draw(recorder =>
        {
            below(recorder);
            recorder.DrawBackdrop(s_view, backdrop);
        });
        Assert.IsTrue(expected[60 * Width + 84].W is > 0.1f and < 0.45f);

        // Not what was in the target before the picture: it is mixed with the finished picture.
        var recorder = new PictureRecorder();
        below(recorder);
        recorder.DrawBackdrop(s_view, backdrop);
        var pixels = painter.Draw(recorder, ground: new(0, 1, 0, 1));
        for (var i = 0; i < pixels.Length; i++)
        {
            CheckPixel(expected[i] + new Vector4(0, 1, 0, 1) * (1 - expected[i].W), pixels[i], 0.001, $"Over a target, pixel {i % Width}, {i / Width}");
        }

        // Not what comes later, which is also not below it in the depth.
        pixels = painter.Draw(recorder =>
        {
            below(recorder);
            recorder.DrawBackdrop(s_view, backdrop);
            recorder.FillRect(new(100, 0, 140, Height), Colors.Blue);
        });
        for (var i = 0; i < pixels.Length; i++)
        {
            CheckPixel(i % Width is >= 100 and < 140 ? new(0, 0, 1, 1) : expected[i], pixels[i], 1e-5, $"With a later shape, pixel {i % Width}, {i / Width}");
        }

        // Not what is around a layer, also if this one has no option. There is nothing in it, so nothing changes.
        pixels = painter.Draw(recorder =>
        {
            below(recorder);
            using var layer = recorder.Layer(1);
            recorder.DrawBackdrop(s_view, backdrop);
        });
        CollectionAssert.AreEqual(painter.Draw(below), pixels);

        // In a clip and with a hole, only the rest changes.
        var hole = new RectF64(70, 40, 90, 80);
        pixels = painter.Draw(recorder =>
        {
            below(recorder);
            using var clip = recorder.ClipOut(hole);
            recorder.DrawBackdrop(s_view, backdrop);
        });
        for (var i = 0; i < pixels.Length; i++)
        {
            var isBelow = i % Width is >= 70 and < 90 && i / Width is >= 40 and < 80;
            CheckPixel(isBelow ? i % Width < 80 ? new(1, 0, 0, 1) : default : expected[i], pixels[i], 0.001, $"With a hole, pixel {i % Width}, {i / Width}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.Gpu, true)]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Cpu, true)]
    public void BesideTheTarget_WhatABlurShowsSeesWhatIsBelowIt(PainterKind kind, bool isBackdrop)
    {
        // A blur also needs what is up to some deviations beside the target, so the page of its layer is larger than the target. Here the backdrop, or the
        // shape with a mode, is only there. In a target of twice the height, it is in the target.
        using var painter = new TestPainter(kind, Width, Height);
        using var high = new TestPainter(kind, Width, 2 * Height);
        var actual = painter.Draw(recorder => Record(recorder, hasChange: true));
        var expected = high.Draw(recorder => Record(recorder, hasChange: true));
        var unchanged = high.Draw(recorder => Record(recorder, hasChange: false));
        Assert.IsGreaterThan(0.05, actual.Select((_, i) => Vector4D.GetError(expected[i], unchanged[i])).Max());
        Compare(expected[..actual.Length], actual, 0.001, $"Backdrop: {isBackdrop}");

        void Record(PictureRecorder recorder, bool hasChange)
        {
            using var layer = recorder.Layer(new LayerOptions { Blur = 40 });
            recorder.FillRect(new(20, -60, 140, 200), Colors.Orange);
            if (hasChange && isBackdrop)
            {
                recorder.DrawBackdrop(new RectF64(0, Height + 10, Width, 200), new Backdrop { ColorMatrix = ColorMatrix.CreateSaturation(0) });
            }
            else if (hasChange)
            {
                using var mode = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Darken });
                recorder.FillRect(new(0, Height + 10, Width, 200), Colors.Teal);
            }
        }
    }

    [TestMethod]
    [DataRow("Nothing")]
    [DataRow("Samples")]
    [DataRow("Layer")]
    [DataRow("Blur")]
    public void BesideWhatABlurNeeds_BothRenderersSeeTheSame(string between)
    {
        // A backdrop repeats the last pixels that the blur around it needs, also from a layer in between. The light ends near them, on each side. A blurred
        // layer with samples has a layer for these in its picture.
        using var gpu = new TestPainter(PainterKind.Gpu, Width, Height);
        using var cpu = new TestPainter(PainterKind.Cpu, Width, Height);
        foreach (var distance in (ReadOnlySpan<double>)[3, 9, 13, 17])
        {
            var (left, top, right, bottom) = (-distance, -distance, Width + distance, Height + distance);
            foreach (var light in (ReadOnlySpan<RectF64>)[new(-60, -60, left, 200), new(-60, -60, 220, top), new(right, -60, 220, 200), new(-60, bottom, 220, 200)])
            {
                var recorder = new PictureRecorder();
                Record(recorder, light);
                Compare(gpu.Draw(recorder), cpu.Draw(recorder), 0.5 * Step, $"Light {light}");
            }
        }

        void Record(PictureRecorder recorder, RectF64 light)
        {
            using var blurred = recorder.Layer(new LayerOptions { Blur = 4, IsSeamless = between == "Samples" });
            using var layer = between is "Layer" or "Blur" ? recorder.Layer(new LayerOptions { Blur = between == "Blur" ? 1 : 0, IsCutOnce = true }) : default;
            recorder.FillRect(new(-60, -60, 220, 200), Colors.Black);
            recorder.FillRect(light, Colors.White);
            recorder.DrawBackdrop(new RectF64(-30, -30, Width + 30, Height + 30), new Backdrop { Blur = 13 });
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void NothingBelow_GivesNothing(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var pixels = painter.Draw(recorder =>
        {
            recorder.DrawBackdrop(s_view, new Backdrop { Blur = 20 });
            recorder.FillRect(new(10, 10, 30, 30), Colors.Red);

            // Too far away from the only shape
            recorder.DrawBackdrop(new RectF64(100, 80, 150, 110), new Backdrop { Blur = 10, ColorMatrix = ColorMatrix.CreateSaturation(0) });
        });
        for (var i = 0; i < pixels.Length; i++)
        {
            Assert.AreEqual(i % Width is >= 10 and < 30 && i / Width is >= 10 and < 30 ? new Vector4(1, 0, 0, 1) : default, pixels[i]);
        }
        Assert.IsLessThanOrEqualTo(2, painter.Renderer?.TargetChanges ?? 0);
    }

    [TestMethod]
    public void ManyBesideEachOther_ShareTheirPasses()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var rented = RendererPool.Rent(out var renderer);
        using var rentedSmall = RendererPool.Rent(out var small);
        small.Layers.MaxPagesPerLevel = 1;
        var one = CreatePicture(1);
        target.Draw(commands => renderer.Render(commands, target.Framebuffer, one, default));
        var changes = renderer.TargetChanges;
        var many = CreatePicture(20);
        var expected = target.Draw(commands => renderer.Render(commands, target.Framebuffer, many, default));
        Assert.AreEqual(changes, renderer.TargetChanges);

        var actual = target.Draw(commands => small.Render(commands, target.Framebuffer, many, default));
        CollectionAssert.AreEqual(expected, actual, "One page for each depth");

        // Without a segment for what is below, they are not drawn.
        renderer.Layers.MaxInterrupts = 0;
        CollectionAssert.AreEqual(Draw(target, renderer, recorder => AddShapes(recorder)), target.Draw(commands => renderer.Render(commands, target.Framebuffer, many, default)));

        static Picture CreatePicture(int count)
        {
            var recorder = new PictureRecorder();
            AddShapes(recorder);
            for (var i = 0; i < count; i++)
            {
                // The builder knows what was drawn in cells of 32 pixels.
                recorder.DrawBackdrop(new(RectF64.FromSize(10 + i % 5 * 32, 10 + i / 5 * 32, 12, 10), 3), new Backdrop { Blur = 4 });
            }
            return recorder.Finish();
        }

        static void AddShapes(PictureRecorder recorder)
        {
            recorder.FillRect(s_view, Colors.White);
            for (var i = 0; i < 40; i++)
            {
                recorder.FillRect(new(i * 4, 0, i * 4 + 2, Height), i % 2 == 0 ? Colors.Red : Colors.Blue);
            }
        }
    }

    [TestMethod]
    public void WithoutMemory_ABackdropIsNotDrawn()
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
        Record(with, hasBackdrop: true);
        Record(without, hasBackdrop: false);
        var all = Draw(other, with);
        var count = textures.Count;
        Assert.IsGreaterThan(3, count);
        var expected = Draw(other, without);
        CollectionAssert.AreNotEqual(all, expected);

        // The first two are the working target of the whole frame and its depth. Without them, there is an exception.
        for (var i = 2; i < count; i++)
        {
            using var renderer = new VulkanRenderer(device);
            isFailing = index => index == i;
            Compare(expected, Draw(renderer, with), 0.0005, $"Texture {i}"); // It still goes through a working target
            isFailing = static _ => false;
            CollectionAssert.AreEqual(all, Draw(renderer, with), $"After texture {i}");
        }

        Vector4[] Draw(VulkanRenderer renderer, PictureRecorder recorder)
        {
            textures.Clear();
            return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        }

        static void Record(PictureRecorder recorder, bool hasBackdrop)
        {
            recorder.FillRect(s_view, Colors.White);
            recorder.FillRect(new(30, 30, 90, 90), Colors.Red);
            if (hasBackdrop)
            {
                recorder.DrawBackdrop(new RectF64(60, 20, 120, 100), new Backdrop { Blur = 20 });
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
        var random = new RandomNumbers(8);
        var reference = new PictureRecorder();
        reference.FillRect(new(10, 10, 60, 60), Colors.Red);
        reference.DrawBackdrop(new RectF64(30, 20, 130, 90), new Backdrop { Blur = 12 });
        var expected = painter.Draw(reference);
        for (var i = 0; i < 300; i++)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, 90, 80), Colors.White);
            for (var j = 0; j < 4; j++)
            {
                using var layer = random.NextInt(3) == 0 ? recorder.Layer(new LayerOptions { Blur = random.NextInt(20), IsSeamless = random.NextInt(2) == 0, Opacity = 0.7f }) : default;
                recorder.FillEllipse(new(20, 10, random.NextFinite(), 90), Colors.Red.WithAlpha(0.5f));
                var rect = random.NextInt(2) == 0 ? s_view : new RectF64(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
                var backdrop = new Backdrop { Blur = random.NextInt(3) == 0 ? 10 : random.NextAny(), ColorMatrix = random.NextInt(2) == 0 ? new(CreateRow(), CreateRow(), CreateRow(), CreateRow(), CreateRow()) : null };
                recorder.DrawBackdrop(new(rect, random.NextInt(2) == 0 ? 5 : random.NextAny()), backdrop, random.NextInt(3) == 0 ? CreateMatrix() : Matrix3x2F64.Identity);
            }
            var picture = recorder.Finish();
            recorder.Draw(picture, i % 4 == 0 ? CreateMatrix() : Matrix3x2F64.Identity);
            painter.Draw(recorder);
        }

        // The device is not lost, and nothing stays from these frames.
        CollectionAssert.AreEqual(expected, painter.Draw(reference));

        Matrix3x2F64 CreateMatrix() => new(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());

        Vector4 CreateRow() => new(CreateNumber(), CreateNumber(), CreateNumber(), CreateNumber());

        float CreateNumber() => random.NextInt(8) == 0 ? (float)random.NextAny() : (float)random.Next(-1, 2);
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void CopiesOfABackdrop_HaveALimit(PainterKind kind)
    {
        // 4^12 backdrops as large as the target. The frame ends, and what was drawn before the limit is right.
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        recorder.DrawBackdrop(s_view, new Backdrop { Blur = 60 });
        var picture = recorder.Finish();
        for (var i = 0; i < 12; i++)
        {
            for (var j = 0; j < 4; j++)
            {
                recorder.Draw(picture);
            }
            picture = recorder.Finish();
        }
        var pixels = painter.Draw(recorder =>
        {
            recorder.FillRect(s_view, Color.FromLinear(0, 1, 0));
            recorder.Draw(picture);
        });
        CheckPixel(new(0, 1, 0, 1), pixels[Width * 50 + 50], 0.01, "Middle");
        CheckPixel(new(0, 1, 0, 1), pixels[0], 0.01, "Corner");
        // A copy is used again, but the pictures of the blurs still have a limit.
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels | RenderLimitKinds.Shapes }, painter.Result);
    }

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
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
