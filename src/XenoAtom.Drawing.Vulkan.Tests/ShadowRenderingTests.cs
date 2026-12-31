using System.Globalization;
using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Compares shadows with a numeric integral.</summary>
[TestClass]
[TestCategory("Part3")]
public sealed class ShadowRenderingTests
{
    private const int Width = 160;
    private const int Height = 120;

    // The shader ends a shadow at 3 standard deviations, where 0.0016 of it is left, and uses an approximation. One step of 255 is 0.0039. A few
    // pixels beside long corners are less exact.
    private const double Error = 0.003;
    private const double LargestError = 0.0055;

    private static readonly Color s_color = Color.FromLinear(1, 0.5f, 0.25f, 0.8f);

    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.GpuWithDepth, false)]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.GpuWithDepth, true)]
    [DataRow(PainterKind.Cpu, true)]
    public void RandomShadows_AreCloseToTheIntegral(PainterKind kind, bool isInner)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(isInner ? 6 : 5);
        var (worst, count, wrong) = (0.0, 0, new List<string>());
        for (var i = 0; i < 300; i++)
        {
            var move = Matrix3x2F64.CreateTranslation(random.Next(20, 140), random.Next(20, 100));
            var matrix = (i % 5) switch
            {
                0 => move,
                1 => Matrix3x2F64.CreateScale(random.Next(0.5, 2), random.Next(0.5, 2)) * move,
                2 => Matrix3x2F64.CreateRotation(random.Next(0, 6)) * move,
                3 => new Matrix3x2F64(0, i % 2 * 2 - 1, 1, 0, 0, 0) * move,
                _ => new Matrix3x2F64(random.Next(0.6, 1.5), random.Next(-0.5, 0.5), random.Next(-0.5, 0.5), random.Next(0.6, 1.5), 0, 0) * move,
            };
            var shape = CreateShape(random, i);
            var shadow = new Shadow
            {
                Color = s_color,
                Blur = Math.Exp(random.Next(Math.Log(2), Math.Log(60))), // At least half a pixel for each standard deviation
                Offset = i % 3 == 0 ? default : new(random.Next(-20, 20), random.Next(-20, 20)),
                Spread = i % 4 == 0 ? random.Next(-10, 10) : 0,
                IsInner = isInner,
            };
            var source = ShadowReference.GetSource(shape, shadow);
            var recorder = new PictureRecorder();
            recorder.DrawShadow(shape, shadow, matrix);
            var pixels = painter.Draw(recorder);
            Assert.IsTrue(matrix.TryInvert(out var toShape));
            for (var j = 0; j < 200; j++)
            {
                int x = random.NextInt(Width), y = random.NextInt(Height);
                var share = source.IsEmpty ? 0 : ShadowReference.GetShare(source, shadow.Blur * 0.5, toShape, x, y);
                if (isInner)
                {
                    // The clip has tests of its own, so only what it does not cut.
                    var inside = Enumerable.Range(0, 4).Count(corner => shape.Contains(toShape.Transform(new PointF64(x - 0.1 + corner % 2 * 1.2, y - 0.1 + corner / 2 * 1.2))));
                    if (inside is > 0 and < 4 || (inside == 0 && shape.Contains(toShape.Transform(new PointF64(x + 0.5, y + 0.5)))))
                    {
                        continue;
                    }
                    share = inside == 4 ? 1 - share : pixels[y * Width + x].W == 0 ? 0 : -1;
                    if (share < 0)
                    {
                        continue; // Near a corner that is sharper than a pixel
                    }
                }
                var error = Vector4D.GetError(s_color.ToPremultiplied() * (float)share, pixels[y * Width + x]);
                count++;
                worst = error <= worst ? worst : error;
                if (!(error <= Error))
                {
                    wrong.Add(string.Create(CultureInfo.InvariantCulture, $"Shadow {i}, pixel {x}, {y}: {pixels[y * Width + x].W / s_color.A:F5} instead of {share:F5}, {shape}, blur {shadow.Blur:F2}, spread {shadow.Spread:F1}, {matrix}"));
                }
            }
        }
        var message = string.Create(CultureInfo.InvariantCulture, $"Largest error {worst:F5}, {wrong.Count} of {count} pixels:\n{string.Join('\n', wrong.Take(12))}\n");
        Assert.IsLessThanOrEqualTo(LargestError, worst, message);
        Assert.IsLessThanOrEqualTo(count / 500, wrong.Count, message);
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void CornerSizesNearTheNodeLimits_AreCloseToTheIntegral(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height, renderer => renderer.WaitsForAreas = true);
        const double deviation = 6;
        var unit = Math.Sqrt(deviation * deviation + 1.0 / 12);
        var shadow = new Shadow { Color = Colors.White, Blur = 2 * deviation };
        foreach (var size in new[] { 0.599, 0.601, 1.199, 1.201, 2.599, 2.601 })
        {
            // The left corner is circular; the right one is narrower. Sample across the straight edge too.
            var radius = size * unit;
            var round = new SizeF64(radius, radius);
            var narrow = new SizeF64(radius * 0.4, radius);
            var shape = new RoundedRectF64(new(20, 20, 140, 100), round, narrow, narrow, round);
            var pixels = painter.Draw(recorder => recorder.DrawShadow(shape, shadow));
            for (var y = 4; y <= 48; y += 2)
            {
                for (var x = 4; x < Width; x += 2)
                {
                    var expected = ShadowReference.GetShare(shape, deviation, Matrix3x2F64.Identity, x, y);
                    var error = Math.Abs(pixels[y * Width + x].W - expected);
                    Assert.IsLessThanOrEqualTo(LargestError, error, $"Size {size}, pixel {x}, {y}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void EllipsesOfDifferentSizes_AreLessExact(PainterKind kind)
    {
        // The corner next to a pixel decides whether the formula adds up seven rows or seven columns. Another corner near the pixel can need the other
        // direction, and then seven are too few.
        using var painter = new TestPainter(kind, Width, Height);
        SizeF64 sharp = default, round = new(40, 40);
        Check(new(new(60, 65, 140, 265), new(16, 80), round, round, round), 0.013);
        Check(new(new(20, 45, 1020, 73), new(12, 14), sharp, sharp, new(500, 13)), 0.032);

        void Check(RoundedRectF64 shape, double limit)
        {
            var recorder = new PictureRecorder();
            recorder.DrawShadow(shape, new Shadow { Color = Colors.White, Blur = 16 });
            var pixels = painter.Draw(recorder);
            var (worst, place) = (0.0, 0);
            for (var i = 0; i < pixels.Length; i++)
            {
                var error = Math.Abs(pixels[i].W - ShadowReference.GetShare(shape, 8, Matrix3x2F64.Identity, i % Width, i / Width));
                (worst, place) = error > worst || double.IsNaN(error) ? (error, i) : (worst, place);
            }
            var message = string.Create(CultureInfo.InvariantCulture, $"{shape}, pixel {place % Width}, {place / Width}: {worst:F5}");
            Assert.IsLessThan(limit, worst, message);
            Assert.IsGreaterThan(LargestError, worst, $"The formula is better now, so this shape needs no limit of its own: {message}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Gpu, true)]
    [DataRow(PainterKind.Cpu, true)]
    public void HugeShapes_HaveTheSameEdges(PainterKind kind, bool isInner)
    {
        // A long page. Only what is near a pixel may count, or a float has too few digits.
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var (left, top, right, bottom) in new[] { (30, 20, 1e7, 2e7), (-1e7, -1e9, 90, 70), (40, -3e6, 80, 4e6), (-1e12, 50, 1e12, 51), (-1e9, -1e9, 1e9, 1e9) })
        {
            foreach (var radius in new[] { 0, 15 })
            {
                var source = new RoundedRectF64(new(left, top, right, bottom), radius);
                var shadow = new Shadow { Color = s_color, Blur = 12, IsInner = isInner };
                var recorder = new PictureRecorder();
                if (isInner)
                {
                    // The hole is the source, and what has it is larger.
                    recorder.DrawShadow(source.Inflate(1e4), shadow with { Spread = 1e4 });
                    source = source.Inflate(1e4).Deflate(1e4);
                }
                else
                {
                    recorder.DrawShadow(source, shadow);
                }
                var pixels = painter.Draw(recorder);
                for (var i = 0; i < pixels.Length; i += 7)
                {
                    var share = ShadowReference.GetShare(source, 6, Matrix3x2F64.Identity, i % Width, i / Width);
                    var error = Vector4D.GetError(s_color.ToPremultiplied() * (float)(isInner ? 1 - share : share), pixels[i]);
                    Assert.IsLessThanOrEqualTo(Error, error, $"{source}, pixel {i % Width}, {i / Width}: {pixels[i].W / s_color.A} instead of {(isInner ? 1 - share : share)}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void WithoutBlur_TheEdgeIsSharp(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var shape = new RoundedRectF64(new(20.25, 10.5, 90, 70), 12);
        Check(new Shadow { Color = s_color, Offset = new(4, 7), Spread = 3 }, recorder => recorder.FillRoundedRect(new(new RectF64(21.25, 14.5, 97, 80), 15), s_color));
        Check(new Shadow { Color = s_color, Offset = new(4, 7), Spread = 3, Blur = -1, IsInner = true }, recorder =>
        {
            using var hole = recorder.ClipOut(new RoundedRectF64(new(27.25, 20.5, 91, 74), 9));
            recorder.FillRoundedRect(shape, s_color);
        });

        // Nothing is left of the source: an inner shadow is everywhere, an outer one nowhere.
        Check(new Shadow { Color = s_color, Blur = 5, Spread = 40, IsInner = true }, recorder => recorder.FillRoundedRect(shape, s_color));
        Check(new Shadow { Color = s_color, Blur = 5, Spread = -40 }, static _ => { });

        void Check(Shadow shadow, Action<PictureRecorder> draw)
        {
            var (actual, expected) = (new PictureRecorder(), new PictureRecorder());
            actual.DrawShadow(shape, shadow);
            draw(expected);
            CheckSame(Draw(expected), Draw(actual), 1e-5 + painter.Error, shadow.IsInner ? "Inner" : "Outer");
        }

        Vector4[] Draw(PictureRecorder recorder) => painter.Draw(recorder);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Gpu, true)]
    [DataRow(PainterKind.Cpu, true)]
    public void AShapeOutsideOfTheWindow_StillThrowsItsShadow(PainterKind kind, bool isInLayer)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var shape = new RoundedRectF64(new(-100, 20, -10, 100), 10);
        foreach (var shadow in new[] { new Shadow { Color = s_color, Blur = 20 }, new Shadow { Color = s_color, Offset = new(60, 0), Blur = 2 }, new Shadow { Color = s_color, Spread = 30, Blur = 1 } })
        {
            var inner = new PictureRecorder();
            inner.DrawShadow(shape, shadow);
            var picture = inner.Finish();
            var recorder = new PictureRecorder();
            using (isInLayer ? recorder.Layer(0.5f) : default)
            {
                recorder.Draw(picture);
                recorder.FillRect(new(150, 0, 160, 10), Colors.Black); // Two objects need a page
            }
            var pixels = painter.Draw(recorder);
            var source = ShadowReference.GetSource(shape, shadow);
            var count = 0;
            for (var y = 20; y < Height; y++)
            {
                for (var x = 0; x < Width; x += 3)
                {
                    var share = ShadowReference.GetShare(source, shadow.Blur * 0.5, Matrix3x2F64.Identity, x, y) * (isInLayer ? 0.5 : 1);
                    count += share > 0.03 ? 1 : 0;
                    Assert.IsLessThanOrEqualTo(LargestError, Vector4D.GetError(s_color.ToPremultiplied() * (float)share, pixels[y * Width + x]), $"Pixel {x}, {y}");
                }
            }
            Assert.IsGreaterThan(10, count);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ASlantedShadow_EndsAtItsBounds(PainterKind kind)
    {
        // A pixel is 50 units wide in the space of the shadow. The blur of a pixel is made there, so it would reach far beyond the bounds, which begin at 38,
        // and only a layer, a clip or a picture around the shadow would cut it. A layer that shows its shape directly must be the same as one with a page,
        // which it gets by a second shape that nobody sees.
        using var painter = new TestPainter(kind, 96, 64);
        var everything = new RectF64(-1000, -1000, 1000, 1000);
        var below = Color.FromLinear(0.2f, 0.7f, 0.4f, 0.8f);
        foreach (var mode in Enum.GetValues<BlendMode>())
        {
            foreach (var clipRect in new[] { everything, new RectF64(0, 0, 36, 64) })
            {
                var (alone, withPage) = (Draw(isAlone: true), Draw(isAlone: false));
                var isChanged = false;
                for (var i = 0; i < alone.Length; i++)
                {
                    var (x, y) = (i % 96, i / 96);
                    var message = $"{mode}, clip {clipRect}, pixel {x}, {y}";
                    Assert.IsLessThanOrEqualTo(0.004f, Vector4.Distance(withPage[i], alone[i]), message);
                    if (mode == BlendMode.SourceOver)
                    {
                        var isInside = x >= 38 && y is >= 30 and < 33 && clipRect == everything;
                        Assert.IsTrue(isInside || Vector4.Distance(new(0.16f, 0.56f, 0.32f, 0.8f), alone[i]) < 0.001f, $"{message}: {alone[i]}");
                        isChanged |= alone[i].W > 0.82f;
                    }
                }
                Assert.AreEqual(mode == BlendMode.SourceOver && clipRect == everything, isChanged);

                Vector4[] Draw(bool isAlone) => painter.Draw(recorder =>
                {
                    recorder.FillRect(everything, below);
                    using var clip = recorder.Clip(clipRect);
                    using var layer = recorder.Layer(new LayerOptions { BlendMode = mode });
                    recorder.DrawShadow(new RectF64(0, 0, 20, 2), new Shadow { Color = Colors.Orange, Blur = 0.02 }, new Matrix3x2F64(1, 0, 50, 1, 40, 30.4));
                    if (!isAlone)
                    {
                        recorder.FillRect(everything, Colors.Black.WithAlpha(1e-6f));
                    }
                });
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AClip_CutsTheShadow(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var shape = new RoundedRectF64(new(30, 20, 120, 90), 14);
        var shadow = new Shadow { Color = s_color, Blur = 24 };
        var path = new PathBuilder().AddPolygon(new(10.5, 5), new(150, 40.3), new(60, 118)).Build();
        var all = new RectF64(0, 0, Width, Height);
        var whole = Draw(recorder => recorder.DrawShadow(shape, shadow));
        foreach (var (name, clip) in new (string, Func<PictureRecorder, RecordingScope>)[]
                 {
                     ("Rectangle", recorder => recorder.Clip(new RectF64(40.5, 10.25, 130, 80.75))),
                     ("Rounded rectangle", recorder => recorder.Clip(new RoundedRectF64(new(20, 10, 130, 80), 20))),
                     ("The shape", recorder => recorder.ClipOut(shape)),
                     ("Path", recorder => recorder.Clip(path)),
                     ("Outside of a path", recorder => recorder.ClipOut(path)),
                 })
        {
            var share = Draw(recorder =>
            {
                using var scope = clip(recorder);
                recorder.FillRect(all, Colors.White);
            });
            var actual = Draw(recorder =>
            {
                using var scope = clip(recorder);
                recorder.DrawShadow(shape, shadow);
            });

            // For the CPU, all three pictures are rounded to numbers of 16 bits.
            CheckSame(whole.Zip(share, static (pixel, clip) => pixel * clip.W).ToArray(), actual, 1e-5 + 3 * painter.Error, name);
        }

        Vector4[] Draw(Action<PictureRecorder> draw)
        {
            var recorder = new PictureRecorder();
            draw(recorder);
            return painter.Draw(recorder);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void WrongNumbers_DoNoHarm(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        double[] numbers = [double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.MaxValue, -1e300, 1e30, -1e15, 1e-300, 0, 1, 50];
        var random = new RandomNumbers(3);
        for (var i = 0; i < 60; i++)
        {
            var recorder = new PictureRecorder();
            for (var j = 0; j < 100; j++)
            {
                var shape = new RoundedRectF64(new(GetNumber(10), GetNumber(10), GetNumber(90), GetNumber(90)), new SizeF64(GetNumber(5), GetNumber(9)));
                var matrix = j % 4 == 0 ? new Matrix3x2F64(GetNumber(1), GetNumber(0), GetNumber(0), GetNumber(1), GetNumber(0), GetNumber(0)) : Matrix3x2F64.Identity;
                recorder.DrawShadow(shape, new() { Color = s_color, Offset = new(GetNumber(3), GetNumber(3)), Blur = GetNumber(12), Spread = GetNumber(2), IsInner = j % 2 == 0 }, matrix);
            }
            var pixels = painter.Draw(recorder, new() { Transform = i % 3 == 0 ? Matrix3x2F64.CreateScale(1e-12, 1e12) : Matrix3x2F64.Identity });
            Assert.IsTrue(pixels.All(static pixel => Vector4.AllWhereAllBitsSet(Vector4.IsFinite(pixel)) && pixel.W is >= 0 and <= 1.0001f), $"Picture {i}");
        }

        foreach (var shadow in new[]
                 {
                     new Shadow { Color = s_color, Blur = double.NaN }, new Shadow { Color = s_color, Blur = double.PositiveInfinity }, new Shadow { Color = s_color, Spread = double.NaN },
                     new Shadow { Color = s_color, Offset = new(0, double.NegativeInfinity) }, default,
                 })
        {
            var recorder = new PictureRecorder();
            recorder.DrawShadow(new(new RectF64(10, 10, 90, 90), 5), shadow);
            Assert.IsTrue(recorder.IsEmpty);
        }

        double GetNumber(double usual) => random.NextInt(8) == 0 ? numbers[random.NextInt(numbers.Length)] : usual;
    }

    [TestMethod]
    [DataRow(1e180)]
    [DataRow(1e-180)]
    public void Shadows_KeepTheirBlurAtExtremeScales(double scale)
    {
        using var painter = new TestPainter(PainterKind.Gpu, Width, Height);
        var expected = Draw(1);
        Assert.IsGreaterThan(0.7f, expected[50 * Width + 50].W);
        CheckSame(expected, Draw(scale), Error, "Scaled shadow");

        Vector4[] Draw(double unit) => painter.Draw(recorder =>
            recorder.DrawShadow(new RectF64(20 * unit, 20 * unit, 80 * unit, 80 * unit),
                new Shadow { Color = s_color, Blur = 8 * unit }, Matrix3x2F64.CreateScale(1 / unit)));
    }

    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, true)]
    [DataRow(true, false)]
    public void PartialShadows_KeepTheSameLightWithSubpixelText(bool isInner, bool isRotated)
    {
        // For eligible shadows, force the fallback for the whole frame and the specialized pipeline for the part.
        // Asking for LCD text also changes the outputs on a device with dual-source blending.
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(GpuTarget.Device) { HasExactPipelines = true };
        var recorder = new PictureRecorder();
        var box = new RoundedRectF64(new RectF64(25, 30, 130, 90), isRotated ? new SizeF64(18, 12) : default(SizeF64));
        var shadow = new Shadow { Color = s_color, Blur = isInner ? 7 : 13, IsInner = isInner };
        recorder.DrawShadow(box, shadow, isRotated ? Matrix3x2F64.CreateRotation(0.1, new(80, 60)) : Matrix3x2F64.Identity);
        var options = new RenderOptions { Background = default(Color) };
        var way = isInner && isRotated ? BlendWay.Effect : BlendWay.Area;
        var whole = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
        Assert.AreEqual(way, renderer.Layers.GetUses(renderer.Layers.Passes[0])[^1].Way);
        renderer.WaitsForAreas = true;
        // Even a part with fewer than 64 * 64 pixels must keep the same choice. Its background has a use before the shadow.
        var area = isRotated ? new Rect32(11, 12, 144, 105) : new Rect32(11, 12, 75, 65);
        var part = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, options with { Area = area, SubpixelOrder = SubpixelOrder.Rgb }));
        Assert.AreEqual(way, renderer.Layers.GetUses(renderer.Layers.Passes[0])[^1].Way);
        Assert.IsTrue(whole.Any(pixel => pixel.W is > 0 and < 1));
        for (var y = area.Top; y < area.Bottom; y++)
        {
            for (var x = area.Left; x < area.Right; x++)
            {
                Assert.AreEqual(whole[y * Width + x], part[y * Width + x], $"At {x}, {y}");
            }
        }
    }

    [TestMethod]
    public void BeyondTheReachOfTheCorners_TheShadowUsesTheFullRow()
    {
        using var painter = new TestPainter(PainterKind.Gpu, Width, Height);
        var rect = new RectF64(20.5, 10.5, 140.5, 110.5);
        var shadow = new Shadow { Color = Colors.White, Blur = 8 };
        var square = painter.Draw(recorder => recorder.DrawShadow(rect, shadow));
        var round = Draw(32);
        var smaller = Draw(16);

        // The right corners keep both bands 32 pixels high. On the left, 10 pixels beyond each band is just
        // past the reach of 2.4 deviations. The tails still count, but both shapes use exactly the same rows.
        for (var y = 52; y <= 68; y++)
        {
            for (var x = 10; x <= 30; x++)
            {
                var i = y * Width + x;
                Assert.AreEqual(round[i], smaller[i], $"At {x}, {y}");
                Assert.AreEqual(square[i].W, round[i].W, 1e-6f, $"At {x}, {y}");
            }
        }
        Assert.AreNotEqual(round[51 * Width + 20], smaller[51 * Width + 20]);
        Assert.AreNotEqual(round[69 * Width + 20], smaller[69 * Width + 20]);

        Vector4[] Draw(double radius)
        {
            var left = new SizeF64(radius, radius);
            var shape = new RoundedRectF64(rect, left, new(32, 32), new(32, 32), left);
            return painter.Draw(recorder => recorder.DrawShadow(shape, shadow));
        }
    }

    [TestMethod]
    public void TheMiddle_IsOneColor()
    {
        var shape = new RoundedRectF64(new(50, 50, 450, 450), 30);
        Assert.AreEqual((0, 5, 2), Count(new() { Color = s_color, Blur = 20 }));
        Assert.AreEqual((1, 4, 2), Count(new() { Color = Colors.Teal, Blur = 20 })); // An opaque middle uses the depth
        Assert.AreEqual((0, 4, 1), Count(new() { Color = Colors.Teal, Blur = 20, IsInner = true }));
        Assert.AreEqual((0, 1, 1), Count(new() { Color = Colors.Teal, Blur = 200 }));
        Assert.AreEqual((0, 1, 1), Count(new() { Color = Colors.Teal, Blur = 20 }, Matrix3x2F64.CreateRotation(0.1)));

        (int Solids, int Instances, int Draws) Count(Shadow shadow, Matrix3x2F64? matrix = null)
        {
            var recorder = new PictureRecorder();
            recorder.DrawShadow(shape, shadow, matrix ?? Matrix3x2F64.Identity);
            var builder = new FrameBuilder(new TileCache(new()));
            builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, 512, 512), hasDepth: true);

            // Only the edge has the pipeline for shadows, not the middle or another shape of the frame.
            builder.Layers.Complete(builder.Draws.Count);
            var use = builder.Layers.GetUses(builder.Layers.Passes[0])[0];
            var expectedWay = shadow.IsInner ? BlendWay.Effect : BlendWay.Area;
            Assert.AreEqual((1, expectedWay, 0, 1), (builder.Layers.GetUses(builder.Layers.Passes[0]).Length, use.Way, use.FirstDraw, use.EndDraw));
            Assert.IsFalse(builder.Paints.HasGradients);
            return (builder.Solids.Count, builder.Instances.Count, builder.Draws.Count);
        }
    }

    [TestMethod]
    public void ShadowArea_UsesTheVisibleSizeAndAnExplicitLimit()
    {
        var recorder = new PictureRecorder();
        recorder.DrawShadow(new RectF64(12, 12, 52, 52), new Shadow { Color = s_color, Blur = 8 });
        var builder = new FrameBuilder(new TileCache(new()));
        Check(64, BlendWay.Area);
        Check(63, BlendWay.Effect);
        builder.MinAreaPixels = 63 * 64;
        Check(63, BlendWay.Area);
        builder.MinAreaPixels = FrameBuilder.DefaultMinAreaPixels;
        Check(64, BlendWay.Effect);

        void Check(int width, BlendWay expected)
        {
            builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, width, 64), hasDepth: false);
            builder.Layers.Complete(builder.Draws.Count);
            Assert.AreEqual(expected, builder.Layers.GetUses(builder.Layers.Passes[0])[0].Way);
        }
    }

    [TestMethod]
    [DataRow(false, 24)]
    [DataRow(true, 0)]
    [DataRow(true, 24)]
    public void ShadowAreaAndEffect_DrawTheSamePixels(bool isInner, double radius)
    {
        var shape = new RoundedRectF64(new(40, 40, 220, 200), radius);
        var shadow = new Shadow { Color = s_color, Blur = 32, IsInner = isInner };
        var recorder = new PictureRecorder();
        recorder.DrawShadow(shape, shadow);

        using var target = new GpuTarget(256, 256, format: PixelFormat.R16_G16_B16_A16_Float);
        using var rented = RendererPool.Rent(out var renderer);
        renderer.MinAreaPixels = long.MaxValue;
        var withEffect = Draw(BlendWay.Effect);
        renderer.MinAreaPixels = 1;
        // A rounded inner shadow has a clip that cuts pixels, even at the lowest threshold.
        var way = isInner && radius > 0 ? BlendWay.Effect : BlendWay.Area;
        CollectionAssert.AreEqual(withEffect, Draw(way));
        renderer.WaitsForAreas = true;
        CollectionAssert.AreEqual(withEffect, Draw(way));

        ulong[] Draw(BlendWay expected)
        {
            var pixels = target.Draw<ulong>(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            Assert.AreEqual(expected, renderer.Layers.GetUses(renderer.Layers.Passes[0])[0].Way);
            return pixels;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ShadowArea_CanUseThePipelineForAllPaints(bool isInner)
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(GpuTarget.Device) { HasExactPipelines = true, WaitsForAreas = true, MinAreaPixels = 1 };
        var recorder = new PictureRecorder();
        // A repeating gradient creates the general area pipeline, but no specialized shadow pipeline.
        recorder.FillRect(new(0, 0, Width, Height), new LinearGradient(new(0, 0), new(10, 0), Colors.Red, Colors.Blue) { Spread = GradientSpread.Repeat });
        Draw(BlendWay.Area);
        recorder.Clear();
        recorder.DrawShadow(new RectF64(25, 30, 130, 90), new Shadow { Color = s_color, Blur = 13, IsInner = isInner });
        renderer.MinAreaPixels = long.MaxValue;
        var expected = Draw(BlendWay.Effect);
        renderer.MinAreaPixels = 1;
        renderer.WaitsForAreas = renderer.HasExactPipelines = false;
        CollectionAssert.AreEqual(expected, Draw(BlendWay.Area));

        Vector4[] Draw(BlendWay expectedWay)
        {
            var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            Assert.AreEqual(expectedWay, renderer.Layers.GetUses(renderer.Layers.Passes[0])[0].Way);
            return pixels;
        }
    }

    [TestMethod]
    public void MoreShadowsThanABufferHas_AreNotDrawn()
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < 100; i++)
        {
            recorder.DrawShadow(new RectF64(0, 0, 10, 10), new() { Color = s_color, Blur = 5 });
        }
        var builder = new FrameBuilder(new TileCache(new()), maxBufferSize: 2048);
        for (var i = 0; i < 2; i++)
        {
            builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, 100, 100), hasDepth: true);
            Assert.AreEqual((32, 64, 32), (builder.Paints.Paints.Length, builder.Paints.Stops.Count, builder.Draws.Count)); // 64 bytes for a paint, 32 for a stop
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, BlendSpace.EncodedSrgb, false)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, BlendSpace.Linear, false)]
    [DataRow(PixelFormat.R10_G10_B10_A2_UNorm, BlendSpace.EncodedSrgb, false)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, BlendSpace.EncodedSrgb, true)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, BlendSpace.Linear, true)]
    [DataRow(PixelFormat.R10_G10_B10_A2_UNorm, BlendSpace.EncodedSrgb, true)]
    public void AWideShadow_HasAPatternAgainstBands(PixelFormat format, BlendSpace blendSpace, bool isLayer)
    {
        // A shadow with less than 4 steps of the target, by the formula or as a layer with a blur. Without the pattern, each one is a band of many pixels.
        using var target = new GpuTarget(Width, Height, format: format);
        using var exactTarget = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var mask = format == PixelFormat.R10_G10_B10_A2_UNorm ? 0x3FFu : 0xFFu; // Also the largest number
        var step = blendSpace == BlendSpace.Linear ? 1 - ExactImage.Decode(1 - 1.0 / mask) : 1.0 / mask; // Of the numbers that are mixed, near white
        var alpha = (float)(4 * step);

        // How much of the shadow each pixel has. The final colors would go through a target with 16-bit floats, whose steps are half a step of 10 bits.
        var share = new PictureRecorder();
        Record(share, Colors.White);
        var alphas = Array.ConvertAll(exactTarget.Draw(commands => renderer.Render(commands, exactTarget.Framebuffer, share, default)), color => (double)alpha * color.W);

        // A target has errors of its own: Lavapipe cuts numbers off for 10 bits, so there all pixels are half a step darker. Pictures without the
        // pattern of the shader show them: each pixel is a rectangle with a plain color, once with a pattern that is known to be right.
        var actual = GetErrors(recorder => Record(recorder, Colors.Black.WithAlpha(alpha)));
        var plain = GetErrors(recorder => FillPixels(recorder, hasPattern: false));
        var expected = GetErrors(recorder => FillPixels(recorder, hasPattern: true));
        var message = string.Create(CultureInfo.InvariantCulture, $"Errors {actual}; plain colors {plain}, and with a pattern {expected}");
        Console.WriteLine(message);
        Assert.IsLessThan(expected.Pixel + 0.1, actual.Pixel, message);
        Assert.IsLessThan(expected.Blocks + 0.08, actual.Blocks, message);
        Assert.IsLessThan(plain.Blocks - 0.1, actual.Blocks, message);
        Assert.IsLessThan(0.1, Math.Abs(actual.Mean - expected.Mean), message);

        void Record(PictureRecorder recorder, Color color)
        {
            var shape = new RoundedRectF64(new(10, 10, 150, 110), 10);
            if (isLayer)
            {
                using var layer = recorder.Layer(new LayerOptions { Blur = 60, TintColor = color });
                recorder.FillRoundedRect(shape, Colors.White);
            }
            else
            {
                recorder.DrawShadow(shape, new() { Color = color, Blur = 60 });
            }
        }

        void FillPixels(PictureRecorder recorder, bool hasPattern)
        {
            for (var i = 0; i < alphas.Length; i++)
            {
                var (x, y, pattern) = (i % Width, i / Width, 0.0);
                if (hasPattern)
                {
                    // An ordered pattern of 8 x 8 pixels, which are moved by -63/128 to 63/128 of a step
                    var order = 0;
                    for (var bit = 0; bit < 3; bit++)
                    {
                        order = order * 4 + ((x ^ y) >> bit & 1) * 2 + (x >> bit & 1);
                    }
                    pattern = (order - 31.5) / 64 * step;
                }

                // A darker pixel has more of the black. In the numbers of sRGB, a brighter one gets some light, as in the shader: a device can lose it.
                var light = blendSpace == BlendSpace.Linear ? 0 : Math.Max(pattern, 0);
                var pixelAlpha = alphas[i] - pattern + light;
                var gray = (float)ExactImage.Decode(light / pixelAlpha);
                recorder.FillRect(RectF64.FromSize(x, y, 1, 1), Color.FromLinear(gray, gray, gray, (float)pixelAlpha));
            }
        }

        // The errors in steps of the target: the largest one of a pixel, how far the means of the blocks are from the one in their middle, and the
        // mean of all pixels. What all blocks have in common is no band.
        (double Pixel, double Blocks, double Mean) GetErrors(Action<PictureRecorder> draw)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, Width, Height), Colors.White);
            draw(recorder);
            var pixels = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, new() { BlendSpace = blendSpace }));
            var (worst, all, min, max) = (0.0, 0.0, double.MaxValue, double.MinValue);
            for (var block = 0; block < Width * Height / 64; block++)
            {
                var sum = 0.0;
                for (var i = 0; i < 64; i++)
                {
                    var index = (block / (Width / 8) * 8 + i / 8) * Width + block % (Width / 8) * 8 + i % 8;
                    var number = blendSpace == BlendSpace.Linear ? ExactImage.Encode(1 - alphas[index]) : 1 - alphas[index];
                    var difference = (pixels[index] & mask) - number * mask;
                    worst = Math.Max(worst, Math.Abs(difference));
                    sum += difference;
                }
                (all, min, max) = (all + sum, Math.Min(min, sum / 64), Math.Max(max, sum / 64));
            }
            return (worst, (max - min) / 2, all / (Width * Height));
        }
    }

    private static RoundedRectF64 CreateShape(RandomNumbers random, int index)
    {
        double width = Math.Exp(random.Next(Math.Log(3), Math.Log(150))), height = Math.Exp(random.Next(Math.Log(3), Math.Log(150)));
        var rect = RectF64.FromSize(random.Next(-width, 0), random.Next(-height, 0), width, height);
        return (index % 7) switch
        {
            0 => new RoundedRectF64(rect, 0),
            1 => new RoundedRectF64(rect, random.Next(0, 40)),
            2 => new RoundedRectF64(rect, rect.Size * 0.5),
            _ => new RoundedRectF64(rect, CreateRadius(), CreateRadius(), CreateRadius(), CreateRadius()),
        };

        SizeF64 CreateRadius() => random.NextInt(4) == 0 ? default : new(random.Next(0, width * 0.7), random.Next(0, height * 0.7));
    }

    private static void CheckSame(Vector4[] expected, Vector4[] actual, double error, string name)
    {
        Assert.IsTrue(expected.Length == actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.IsLessThanOrEqualTo(error, Vector4D.GetError(expected[i], actual[i]), $"{name}, pixel {i % Width}, {i / Width}: {actual[i]} instead of {expected[i]}");
        }
    }
}
