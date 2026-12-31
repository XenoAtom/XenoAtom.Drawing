using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Compares gradients with their colors, computed with <see cref="double"/> for the middle of each pixel.</summary>
[TestClass]
[TestCategory("Part4")]
public sealed class GradientRenderingTests
{
    private const int Width = 160;
    private const int Height = 120;

    // The common ones, and one with a hue. A renderer only sees the pieces, and GradientPiecesTests has all spaces.
    private static readonly ColorSpace[] s_spaces = [ColorSpace.Linear, ColorSpace.EncodedSrgb, ColorSpace.Oklab, ColorSpace.Hsl];

    private static readonly RectF64 s_all = new(0, 0, Width, Height);

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void CssGradients_FitTheMixAndResolveHintsAndFineRepeats(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 200, 3);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 101, 1), new LinearGradient(default, new(101, 0), Color.Parse("#1a1"), Color.Parse("#23f"))
        {
            Interpolation = ColorSpace.Oklch,
            Gamut = ColorSpace.EncodedSrgb,
        });
        recorder.FillRect(new(30, 1, 198, 2), new LinearGradient(new(30, 0), new(198, 0), [new(0, Colors.Black) { MiddleOffset = 0.25 }, new(1, Colors.White)])
        {
            Interpolation = ColorSpace.EncodedSrgb,
        });
        recorder.FillRect(new(0, 2, 200, 3), new LinearGradient(default, new(0.25, 0), Colors.Black, Colors.White)
        {
            Interpolation = ColorSpace.EncodedSrgb,
            Spread = GradientSpread.Repeat,
        });

        var options = new RenderOptions { BlendSpace = BlendSpace.EncodedSrgb };
        var pixels = painter.Draw(recorder, options);
        Assert.AreEqual(new ColorRgba8(0, 137, 150), (ColorRgba8)Color.FromLinear(pixels[50]));
        // The exponent for a quarter hint is 1/2. At x = 32 the weight is sqrt(2.5 / 168).
        Assert.AreEqual(new ColorRgba8(31, 31, 31), (ColorRgba8)Color.FromLinear(pixels[200 + 32]));
        // A half-float target can store the half mix on either side of the rounding boundary at 127.5.
        Assert.AreEqual(127.5, ((ColorRgba8)Color.FromLinear(pixels[400])).R, 0.5);
        if (kind == PainterKind.Cpu)
        {
            Assert.AreEqual((byte)128, recorder.ToBitmap(new(200, 3), options).GetRow(2)[0]);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void Linear_HasTheColorsOfEachSpace(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(1);
        for (var i = 0; i < 90; i++)
        {
            var matrix = i % 2 == 0 ? Matrix3x2F64.Identity : CreateMatrix(random);
            var gradient = new LinearGradient(CreatePoint(random), CreatePoint(random), CreateColor(random), CreateColor(random))
            {
                Interpolation = (ColorSpace)(i % 3),
                Spread = (GradientSpread)(i / 3 % 3),
                Transform = i % 4 < 2 ? Matrix3x2F64.Identity : CreateMatrix(random),
            };
            var opacity = i % 5 == 0 ? 0.5f : 1;

            // A path that covers everything has the same matrix as its paint.
            var recorder = new PictureRecorder();
            recorder.Fill(new PathBuilder().AddRect(new(-1000, -1000, 1000, 1000)).Build(), new Paint(gradient).MultiplyOpacity(opacity), matrix);
            var pixels = painter.Draw(recorder);
            Check(pixels, 0.002 + painter.Error, $"Gradient {i}, {gradient.Interpolation}, {gradient.Spread}", GetReference(gradient, matrix, opacity), maxOthers: gradient.Spread == GradientSpread.Repeat ? 3 : 0);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AnyGradient_HasTheColorsOfTheReference(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(4);
        var error = 0.002f + (float)painter.Error;
        var (worst, wrong) = (0f, new List<string>());
        for (var i = 0; i < 400; i++)
        {
            var gradient = CreateGradient(random, i);
            var opacity = i % 5 == 0 ? 0.5f : 1;
            var recorder = new PictureRecorder();
            recorder.FillRect(s_all, new Paint(gradient).MultiplyOpacity(opacity));
            var pixels = painter.Draw(recorder);
            if (Compare(pixels, gradient, opacity, error, ref worst) is { } message)
            {
                wrong.Add($"{i}, {message}");
            }
        }
        Assert.IsEmpty(wrong, $"{wrong.Count} gradients, worst {worst}:\n{string.Join("\n", wrong.Take(15))}");
    }

    // Compares pixels with the reference. Returns what is wrong, or null.
    private static string? Compare(Vector4[] pixels, Gradient gradient, float opacity, float error, ref float worst)
    {
        Assert.IsTrue(gradient.Transform.TryInvert(out var toGradient));
        var (count, first) = (0, "");
        for (var pixel = 0; pixel < pixels.Length; pixel++)
        {
            // At a hard change, both sides are right, and also what is between two stops that are closer than a float can say where the pixel is.
            var point = new PointF64(pixel % Width + 0.5, pixel / Width + 0.5);
            if (gradient is SweepGradient sweep && (toGradient.Transform(point) - sweep.Center).Length < 1e-6)
            {
                continue; // The center has no angle, so every color is right.
            }
            var color = GradientReference.GetColor(gradient, toGradient.Transform(point)) * opacity;
            var (min, max) = (color, color);
            if (!(GetDistance(pixels[pixel], min, max) <= error))
            {
                // The larger step can jump over a color between such stops, and the smaller one finds it.
                for (var j = 0; j < 18; j++)
                {
                    var step = j < 9 ? 0.002 : 0.0001;
                    var other = GradientReference.GetColor(gradient, toGradient.Transform(new PointF64(point.X + (j % 3 - 1) * step, point.Y + (j / 3 % 3 - 1) * step))) * opacity;
                    (min, max) = (Vector4.Min(min, other), Vector4.Max(max, other));
                }
            }
            var distance = GetDistance(pixels[pixel], min, max);
            worst = Math.Max(worst, distance);
            if (!(distance <= error) && count++ == 0)
            {
                first = $"pixel {pixel % Width}, {pixel / Width}: {pixels[pixel]} and not {color}";
            }
        }
        return count == 0 ? null : $"{gradient.GetType().Name}, {gradient.Interpolation}, {gradient.Spread}, {gradient.Stops.Length} stops: {count} pixels, {first}";

        static float GetDistance(Vector4 color, Vector4 min, Vector4 max)
        {
            var distance = Vector4.Max(min - color, color - max);
            return Math.Max(Math.Max(distance.X, distance.Y), Math.Max(distance.Z, distance.W));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ASweepFromTheTop_IsTheOneOfCss(PainterKind kind)
    {
        // The example of site/docs/paints.md, and in the long way. It turns clockwise, as conic-gradient(red, lime 25%, blue).
        using var painter = new TestPainter(kind, Width, Height);
        PointF64 center = new(60, 60);
        GradientStop[] stops = [new(0, Colors.Red), new(0.25, Colors.Lime), new(1, Colors.Blue)];
        Vector4[] pixels = [];
        foreach (var fromTop in (SweepGradient[])
                 [
                     new(center, -Math.PI / 2, stops),
                     new(center, -Math.PI / 2, stops) { Spread = GradientSpread.Repeat },
                     new(center, 1.5 * Math.PI, 3.5 * Math.PI, stops),
                     new(center, -Math.PI / 2, 5.5 * Math.PI, [new(0, Colors.Red), new(0.25 / 3, Colors.Lime), new(1 / 3.0, Colors.Blue), new(1, Colors.Gold)]), // What is after the first turn
                 ])
        {
            pixels = Draw(fromTop);
            CheckColor(60, 2, Colors.Red);
            CheckColor(118, 60, Colors.Lime);
            CheckColor(59, 2, Colors.Blue);
        }

        // A part of the circle: the last color goes on up to the first one, also in the other direction.
        pixels = Draw(new(center, 1, 2, stops));
        CheckColor(60 + (int)(50 * Math.Cos(1.02)), 60 + (int)(50 * Math.Sin(1.02)), Colors.Red, 0.25f);
        CheckColor(2, 60, Colors.Blue);
        CheckColor(118, 60, Colors.Blue);
        pixels = Draw(new(center, 0, -Math.PI, stops));
        CheckColor(118, 59, Colors.Red);
        CheckColor(118, 60, Colors.Blue);
        CheckColor(60, 118, Colors.Blue);
        CheckColor(2, 59, Colors.Blue);

        Vector4[] Draw(SweepGradient gradient)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(s_all, gradient);
            return painter.Draw(recorder);
        }

        // Half a pixel beside the exact direction, the color is a little different.
        void CheckColor(int x, int y, Color color, float limit = 0.05f) => Assert.IsLessThan(limit, (pixels[y * Width + x] - color.ToPremultiplied()).Length(), $"{x}, {y}: {pixels[y * Width + x]}");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void TheFirstPixelOfAGradient_StaysOnItsStop(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 4, 2);
        PointF64 start = new(0.5, 0.5), end = new(1.5, 2.5);
        // In floats the two products at the start add up to 0.3. Adding the offset
        // to the second product first moves the point to the other side of the stop.
        Check(new LinearGradient(start, end, Colors.Red, Colors.Blue) { Spread = GradientSpread.Repeat }, 0, Colors.Red);
        Check(new LinearGradient(start, end, [new(0, Colors.Red), new(0, Colors.Lime), new(1, Colors.Blue)]), 0, Colors.Lime);
        Check(new SweepGradient(new(0, 0.3), [new(0, Colors.Red), new(1, Colors.Blue)]) { Transform = Matrix3x2F64.CreateScale(5) }, 4, Colors.Red);

        void Check(Gradient gradient, int pixel, Color color)
        {
            var pixels = painter.Draw(recorder => recorder.FillRect(new(0, 0, 4, 2), gradient));
            Assert.AreEqual((ColorRgba8)color, (ColorRgba8)Color.FromLinear(pixels[pixel]));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ASweep_HasOneColorAlongAStop(PainterKind kind)
    {
        // The points (x, x / 16384) are on one ray, and their ratio is the same number. Multiplying by a rounded reciprocal gives the number beside it for some
        // x, and which ones depends on the GPU. So the stop is once exactly on the ray, and once at the next number.
        const int size = 256;
        var ray = (kind == PainterKind.Cpu ? 0.15915494f : 0.159154324f) / 16384; // The first factor of VectorMath.GetTurns and of the shader
        using var painter = new TestPainter(kind, size, size);
        Check(ray, Colors.Lime);
        Check(MathF.BitIncrement(ray), Colors.Red);

        void Check(float stop, Color expected)
        {
            var gradient = new SweepGradient(new(0.5, 0.5 / 16384), [new(stop, Colors.Red), new(stop, Colors.Lime)])
            {
                Transform = Matrix3x2F64.CreateScale(1, 16384),
            };
            var pixels = painter.Draw(recorder => recorder.FillRect(new(0, 0, size, size), gradient));
            for (var x = 1; x < size; x++)
            {
                Assert.AreEqual((ColorRgba8)expected, (ColorRgba8)Color.FromLinear(pixels[x * size + x]), $"{x}");
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void NestedCircles_CompareBothRootsAtTheTip(PainterKind kind)
    {
        // Both roots are 3 in real arithmetic. With floats their order is reversed,
        // and choosing the smaller one puts this pixel just before the repeat.
        const double e = 7.0 / 32768;
        var gradient = new RadialGradient(new(0.5 + 3 * e, 0.5), 3, new(1.5 + 2 * e, 0.5), 2, Colors.Red, Colors.Blue)
        {
            Spread = GradientSpread.Repeat,
            Interpolation = ColorSpace.Linear,
        };
        using var painter = new TestPainter(kind, 4, 1);
        var pixels = painter.Draw(recorder => recorder.FillRect(new(0, 0, 4, 1), gradient));
        Assert.IsGreaterThan(0.99f, pixels[3].Z);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ATangentOfTwoEqualCircles_IsInsideTheGradient(PainterKind kind)
    {
        // At y = 1.5 both squares in the discriminant are 0.3f squared. Rounding just
        // the first one before subtracting the second makes the difference negative.
        using var painter = new TestPainter(kind, 5, 3);
        var gradient = new RadialGradient(new(0, 0), 1.5, new(5, 0), 1.5, Colors.Red, Colors.Blue);
        var pixels = painter.Draw(recorder => recorder.FillRect(new(0, 0, 5, 3), gradient));
        Assert.AreEqual(1f, pixels[1 * 5 + 2].W);
        Assert.AreEqual(0f, pixels[2 * 5 + 2].W);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void TheLastCircleOfAShrinkingGradient_HasRadiusZero(PainterKind kind)
    {
        // At place 10 the radius is 1 - 0.1 * 10. A fused multiply-add with 0.1f gives a negative radius.
        using var painter = new TestPainter(kind, 32, 1);
        Check(1, 1, 0.9, 10);
        // Here both roots can round to the float above 1.5, again giving a negative radius.
        Check(20, 21, 7, 30);

        void Check(double distance, double first, double last, int tip)
        {
            var gradient = new RadialGradient(new(0.5, 0.5), first, new(distance + 0.5, 0.5), last, Colors.Red, Colors.Blue);
            var pixels = painter.Draw(recorder => recorder.FillRect(new(0, 0, 32, 1), gradient));
            Assert.AreEqual(1f, pixels[tip].W, $"At {tip}");
            Assert.AreEqual(Vector4.Zero, pixels[tip + 1], $"Past {tip}");
        }
    }

    [TestMethod]
    [DataRow(1e180)]
    [DataRow(1e-180)]
    public void RadialGradients_KeepTheirCirclesAtExtremeScales(double scale)
    {
        using var painter = new TestPainter(PainterKind.GpuWithDepth, 16, 16);
        var expected = Draw(1);
        Assert.AreEqual(Colors.Lime.ToPremultiplied(), expected[0]); // No circle goes through this point.
        CollectionAssert.AreEqual(expected, Draw(scale));

        Vector4[] Draw(double unit) => painter.Draw(recorder =>
        {
            recorder.FillRect(s_all, Colors.Lime);
            recorder.FillRect(s_all, new RadialGradient(new(0, 8 * unit), unit, new(16 * unit, 8 * unit), 2 * unit, Colors.Red, Colors.Blue)
            {
                Transform = Matrix3x2F64.CreateScale(1 / unit),
            });
        });
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void CirclesThatTouch_LeaveWhatIsBehindThePoint(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);

        // 32.3 - 12.3 is less than 20 for a double.
        foreach (var gradient in (RadialGradient[])
                 [
                     new(new(12.3, 40), 0, new(32.3, 40), 20, Colors.Red, Colors.Blue),
                     new(new(32.3, 40), 20, new(12.3, 40), 0, Colors.Red, Colors.Blue),
                 ])
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(s_all, Colors.White);
            recorder.FillRect(s_all, gradient);
            var pixels = painter.Draw(recorder);
            for (var i = 0; i < pixels.Length; i++)
            {
                Assert.AreEqual(1, pixels[i].W, 1e-6f, $"Pixel {i % Width}, {i / Width}");
                if (i % Width < 12)
                {
                    Assert.AreEqual(Vector4.One, pixels[i], $"Pixel {i % Width}, {i / Width}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, 30.5, 0, 46.5, 16)]
    [DataRow(PainterKind.Cpu, 30.5, 0, 46.5, 16)]
    [DataRow(PainterKind.Gpu, 46.5, 16, 30.5, 0)]
    [DataRow(PainterKind.Cpu, 46.5, 16, 30.5, 0)]
    [DataRow(PainterKind.Gpu, 34.5, 4, 50.5, 20)]
    [DataRow(PainterKind.Cpu, 34.5, 4, 50.5, 20)]
    [DataRow(PainterKind.Gpu, 50.5, 20, 34.5, 4)]
    [DataRow(PainterKind.Cpu, 50.5, 20, 34.5, 4)]
    [DataRow(PainterKind.Gpu, 30.5, 0, 14.5, 16)]
    [DataRow(PainterKind.Cpu, 30.5, 0, 14.5, 16)]
    public void TheLineAcrossTheTouchingPoint_HasNoColor(PainterKind kind, double startX, double startRadius, double endX, double endRadius)
    {
        // The circles touch in the middle of a pixel, and the numbers are exact for a float.
        const int touchX = 30, touchY = 40;
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var spread in Enum.GetValues<GradientSpread>())
        {
            var gradient = new RadialGradient(new(startX, touchY + 0.5), startRadius, new(endX, touchY + 0.5), endRadius, Colors.Red, Colors.Blue) { Spread = spread };
            var recorder = new PictureRecorder();
            recorder.FillRect(s_all, gradient);
            var pixels = painter.Draw(recorder);
            for (var y = 0; y < Height; y++)
            {
                var expected = GradientReference.GetColor(gradient, new(touchX + 0.5, y + 0.5));
                Assert.AreEqual(y == touchY ? 1 : 0, expected.W);
                Assert.IsLessThan(0.002f + 2 * (float)painter.Error, (pixels[y * Width + touchX] - expected).Length(), $"{spread}, row {y}: {pixels[y * Width + touchX]} and not {expected}");
            }
            if (spread == GradientSpread.Pad)
            {
                Check(pixels, 0.002 + painter.Error, "Pad", (x, y) => GradientReference.GetColor(gradient, new(x + 0.5, y + 0.5)));
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void EveryRoute_HasTheSameColors(PainterKind kind)
    {
        // Rectangles, formulas, and tiles with their edges, in the atlas and with an inside. Where a pixel is covered, it has the color.
        using var painter = new TestPainter(kind, Width, Height);
        var path = new PathBuilder().MoveTo(new(5, 5)).QuadraticTo(new(150, 0), new(140, 100)).LineTo(new(20, 110)).Close().Build();
        foreach (var gradient in (LinearGradient[])[new(new(10, 10), new(140, 90), Colors.Red, Colors.Blue), new(new(10, 10), new(140, 90), Colors.Gold, Colors.Teal.WithAlpha(0.25f))])
        {
            foreach (var draw in (Action<PictureRecorder, Paint>[])
                     [
                         (recorder, paint) => recorder.FillRect(new(10, 10, 100, 90), paint),
                         (recorder, paint) => recorder.FillRect(new(10.4, 10.3, 100.2, 90.8), paint),
                         (recorder, paint) => recorder.FillEllipse(new(10, 10, 150, 110), paint),
                         (recorder, paint) => recorder.StrokeRoundedRect(new(new(20, 20, 130, 100), 20), new Stroke(9), paint),
                         (recorder, paint) => recorder.StrokeLine(new(10, 20), new(140, 80), new Stroke(12), paint),
                         (recorder, paint) => recorder.Fill(path, paint),
                         (recorder, paint) => recorder.Stroke(path, new Stroke(7), paint),
                         (recorder, paint) =>
                         {
                             using (recorder.Clip(new RoundedRectF64(new(20.5, 20.5, 120, 100), 15)))
                             {
                                 recorder.Fill(path, paint);
                             }
                         },
                     ])
            {
                // The tiles are in the atlas from the third frame on. The first two show that they need not be there.
                for (var frame = 0; frame < 3; frame++)
                {
                    var (recorder, white) = (new PictureRecorder(), new PictureRecorder());
                    draw(recorder, gradient);
                    draw(white, Colors.White);
                    var coverage = painter.Draw(white);
                    var pixels = painter.Draw(recorder);
                    var reference = GetReference(gradient, Matrix3x2F64.Identity);
                    Check(pixels, 0.006, "Shape", (x, y) => reference(x, y) * coverage[y * Width + x].W);
                    Assert.Contains(pixel => pixel.W > 0.2f, pixels);
                }
            }
        }
    }

    [TestMethod]
    public void OpaqueGradients_UseTheDepth()
    {
        var builder = new FrameBuilder(new(new()));
        var gradient = new LinearGradient(new(0, 0), new(100, 0), Colors.Red, Colors.Blue);
        Assert.AreEqual((1, 0), Count(gradient));
        Assert.AreEqual((0, 1), Count(new Paint(gradient).MultiplyOpacity(0.5f)));
        Assert.AreEqual((0, 1), Count(new LinearGradient(new(0, 0), new(100, 0), Colors.Red, Colors.Transparent)));

        (int Solids, int Others) Count(Paint paint)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(new(10, 10, 60, 60), paint);
            builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, Width, Height), hasDepth: true);
            return (builder.Solids.Count, builder.Instances.Count);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void OpaqueGradients_HideWhatIsBelow(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var gradient = new LinearGradient(new(0, 0), new(100, 0), Colors.Red, Colors.Blue);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_all, Colors.White);
        recorder.FillRect(new(0, 0, Width, 50), gradient);
        recorder.FillRect(new(0, 40, Width, 80), new Paint(gradient).MultiplyOpacity(0.5f));
        recorder.FillRect(new(0, 45, Width, 47), Colors.Black);
        var reference = GetReference(gradient, Matrix3x2F64.Identity);
        Check(painter.Draw(recorder), 0.002 + painter.Error, "Order", (x, y) => y switch
        {
            45 or 46 => new(0, 0, 0, 1),
            < 50 => reference(x, y),
            < 80 => reference(x, y) * 0.5f + Vector4.One * 0.5f,
            _ => Vector4.One,
        });
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.R10_G10_B10_A2_UNorm)]
    [DataRow(PixelFormat.B10_G10_R10_A2_UNorm)]
    public void TargetsWithFewBits_HaveAPatternAgainstBands(PixelFormat format)
    {
        if (!GpuTarget.Device.GetPixelFormatSupport(format, TextureKind.Texture2D, TextureUsage.RenderTarget | TextureUsage.Sampled))
        {
            Assert.Inconclusive($"The device does not have {format}.");
        }
        using var target = new GpuTarget(Width, Height, format: format);
        using var rented = RendererPool.Rent(out var renderer);

        // The pattern moves a pixel by less than half a step, and the rounding by half a step at most. A block of the whole pattern has the right mean:
        // without the pattern, it is up to 0.5 away. What is left comes from colors that are not black and have less than one step to take away. For
        // 10 bits, a step of the working target is up to 0.5.
        var (pixelLimit, blockLimit, max) = format switch
        {
            PixelFormat.R8_G8_B8_A8_UNorm => (1.3f, 0.3f, 255),
            PixelFormat.R8_G8_B8_A8_UNorm_SRgb => (1.5f, 0.4f, 255),
            _ => (1.5f, 0.4f, 1023),
        };
        CheckPattern(pixelLimit, blockLimit, max, Enum.GetValues<BlendSpace>(), isDisplayP3Target: false, (recorder, blendSpace) =>
        {
            var pixels = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, new() { BlendSpace = blendSpace }));
            if (format == PixelFormat.B10_G10_R10_A2_UNorm)
            {
                for (var i = 0; i < pixels.Length; i++)
                {
                    var p = pixels[i];
                    pixels[i] = (p & 0xC00FFC00u) | ((p >> 20) & 0x3FFu) | ((p & 0x3FFu) << 20);
                }
            }
            return pixels;
        });
        if (format == PixelFormat.R8_G8_B8_A8_UNorm)
        {
            var p3Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb };
            CheckPattern(pixelLimit, blockLimit, max, [BlendSpace.EncodedDisplayP3], isDisplayP3Target: true,
                (recorder, blendSpace) => target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, new() { BlendSpace = blendSpace, Output = p3Output })));
        }
    }

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb)]
    [DataRow(BitmapFormat.Rgba8DisplayP3)]
    [DataRow(BitmapFormat.Rgb10Srgb)]
    public void BitmapsWithFewBits_HaveAPatternAgainstBands(BitmapFormat format)
    {
        var isP3 = format == BitmapFormat.Rgba8DisplayP3;
        CheckPattern(1.5f, 0.4f, format == BitmapFormat.Rgb10Srgb ? 1023 : 255,
            isP3 ? [BlendSpace.EncodedDisplayP3] : Enum.GetValues<BlendSpace>(), isP3,
            (recorder, blendSpace) => DrawBitmap(recorder, format, blendSpace));
    }

    private static void CheckPattern(float pixelLimit, float blockLimit, int max, BlendSpace[] spaces, bool isDisplayP3Target, Func<PictureRecorder, BlendSpace, uint[]> draw)
    {
        // A gray that the target has: 128 of 255 is 513.5 of 1023, and 170 is 682.
        var gray = max == 255 ? Color.FromSrgb(128, 128, 128) : Color.FromSrgb(170, 170, 170);
        var results = new List<(string Name, bool IsSlow, BlendSpace BlendSpace, float Pixel, float Block, float PlainPixel, float PlainBlock)>();
        var colors = new Vector4[Width * Height];
        foreach (var (name, isSlow, from, to, background, opacity) in new[]
                 {
                     ("dark", true, Color.FromSrgb(60, 61, 62), Color.FromSrgb(63, 65, 61), Colors.Black, 1f),
                     ("bright", true, Color.FromSrgb(200, 190, 215), Color.FromSrgb(203, 195, 214), Colors.Black, 1),
                     ("fast", false, Colors.Orange, Colors.DarkBlue, Colors.Black, 1),
                     ("clipped", false, Color.FromLinear(1.4f, 0.2f, -0.2f), Color.FromLinear(-0.3f, 1.2f, 0.5f), Colors.Black, 1),
                     ("shadow on white", false, Colors.Black.WithAlpha(0.03f), Colors.Transparent, Colors.White, 1),
                     ("shadow on gray", false, Colors.Black.WithAlpha(0.05f), Colors.Transparent, gray, 1),
                     ("light on black", false, Colors.White.WithAlpha(0.02f), Colors.Transparent, Colors.Black, 1),
                     ("light on gray", false, Colors.White.WithAlpha(0.03f), Colors.Transparent, gray, 1),
                     ("red on white", false, Colors.Red.WithAlpha(0.03f), Colors.Transparent, Colors.White, 1),
                     ("half blue on gray", false, Colors.Blue.WithAlpha(0.5f), Colors.Navy.WithAlpha(0.48f), gray, 1),

                     // The size of a step depends on the opacity too.
                     ("bright with an opacity", true, Color.FromSrgb(200, 190, 215), Color.FromSrgb(204, 198, 213), Colors.Black, 0.4f),
                     ("opaque with an opacity on gray", false, Color.FromSrgb(200, 190, 215), Color.FromSrgb(204, 198, 213), gray, 0.5f),
                     ("opaque with an opacity on white", false, Color.FromSrgb(60, 61, 62), Color.FromSrgb(40, 30, 90), Colors.White, 0.1f),
                 })
        {
            // A step of 10 bits is a quarter of one of 8 bits. So a gradient is as slow there if it changes a quarter as much.
            var end = isSlow && max == 1023 ? Color.Lerp(from, to, 0.25, ColorSpace.EncodedSrgb) : to;
            foreach (var blendSpace in spaces)
            {
                var (worst, worstPlain) = ((Pixel: 0f, Block: 0f), (Pixel: 0f, Block: 0f));
                foreach (var interpolation in s_spaces)
                {
                    var gradient = new LinearGradient(new(0, 0), new(Width, Height), from, end) { Interpolation = interpolation };
                    var reference = GetReference(gradient, Matrix3x2F64.Identity);
                    var (recorder, plain) = (new PictureRecorder(), new PictureRecorder());
                    recorder.FillRect(s_all, background);
                    recorder.FillRect(s_all, new Paint(gradient).MultiplyOpacity(opacity));

                    // The same picture without the pattern: each pixel is a rectangle with a plain color.
                    plain.FillRect(s_all, background);
                    for (var i = 0; i < colors.Length; i++)
                    {
                        int x = i % Width, y = i / Width;
                        var color = colors[i] = reference(x, y) * opacity;
                        plain.FillRect(new RectF64(x, y, x + 1, y + 1), Color.FromPremultiplied(color));
                    }
                    AddErrors(recorder, ref worst);
                    AddErrors(plain, ref worstPlain);
                }
                results.Add((name, isSlow, blendSpace, worst.Pixel, worst.Block, worstPlain.Pixel, worstPlain.Block));

                void AddErrors(PictureRecorder recorder, ref (float Pixel, float Block) errors)
                {
                    var pixels = draw(recorder, blendSpace);
                    for (var top = 0; top < Height; top += 8)
                    {
                        for (var left = 0; left < Width; left += 8)
                        {
                            var sum = Vector3.Zero;
                            for (var i = 0; i < 64; i++)
                            {
                                var index = (top + i / 8) * Width + left + i % 8;
                                var pixel = pixels[index];
                                var numbers = max == 255 ? new Vector3(pixel & 0xFF, (pixel >> 8) & 0xFF, (pixel >> 16) & 0xFF) : new(pixel & 0x3FF, (pixel >> 10) & 0x3FF, (pixel >> 20) & 0x3FF);
                                var difference = numbers - GetNumbers(colors[index], background, blendSpace) * max;
                                errors.Pixel = Math.Max(errors.Pixel, GetLargest(difference));
                                sum += difference;
                            }
                            errors.Block = Math.Max(errors.Block, GetLargest(sum / 64));
                        }
                    }
                }
            }
        }

        // A target has errors of its own, which the pattern cannot repair: it may encode with an approximation (on an Apple M4 Pro, a dark plain color is
        // up to 0.84 away), and Lavapipe cuts numbers off for 10 bits and rounds a color to 8 bits before it mixes it. Plain colors show how large they
        // are: what is more than the half step of the rounding.
        var ownErrors = results.GroupBy(result => result.BlendSpace).ToDictionary(group => group.Key, group => Math.Max(0, group.Max(result => result.PlainPixel) - 0.5f));
        var wrong = 0;
        var lines = results.Select(result =>
        {
            // In a slow gradient, the pattern must be better than plain colors on every GPU.
            // On an sRGB target, EncodedDisplayP3 dithers in P3 (±0.5 step); DisplayP3ToSrgb plus the 12.92 linear sRGB slope
            // near 0 amplifies a single pixel by up to 12.92 * 1.05 * 0.5 = 6.78 steps (and clamping negative halves at 0 shifts the clipped block mean by ~6.78 / 8).
            var ownError = ownErrors[result.BlendSpace];
            var isP3OnSrgb = !isDisplayP3Target && result.BlendSpace == BlendSpace.EncodedDisplayP3;
            var maxPixel = isP3OnSrgb ? 7.3f : pixelLimit;
            var maxBlock = isP3OnSrgb && result.Name == "clipped" ? 0.85f : blockLimit;
            var isRight = result.Pixel < maxPixel + ownError && result.Block < maxBlock + ownError && (!result.IsSlow || result.Block < result.PlainBlock - 0.25f);
            wrong += isRight ? 0 : 1;
            return string.Create(CultureInfo.InvariantCulture, $"{(isRight ? "     " : "WRONG")} {result.Name}, {result.BlendSpace}: pixel {result.Pixel:0.000}, block {result.Block:0.000}; plain colors: pixel {result.PlainPixel:0.000}, block {result.PlainBlock:0.000}");
        }).ToArray();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"The error of the target itself, in steps of {max}: {string.Join(", ", ownErrors.Select(pair => $"{pair.Key} {pair.Value:0.000}"))}. The blocks of slow gradients are at least {results.Where(result => result.IsSlow).Min(result => result.PlainBlock - result.Block):0.000} better than plain colors, and must be 0.25"));
        Assert.AreEqual(0, wrong, string.Create(CultureInfo.InvariantCulture, $"Limits: pixel {pixelLimit}, block {blockLimit}, and the error of the target itself. Steps of {max}:\n{string.Join('\n', lines)}"));

        static float GetLargest(Vector3 value) => Math.Max(Math.Abs(value.X), Math.Max(Math.Abs(value.Y), Math.Abs(value.Z)));

        // The encoded numbers that the target should have for a color over the background
        Vector3 GetNumbers(Vector4 premultiplied, Color background, BlendSpace blendSpace)
        {
            var alpha = premultiplied.W;
            var below = background.ToPremultiplied().AsVector3();
            if (isDisplayP3Target)
            {
                var p3Below = Vector3.Clamp(ReferenceGlyphPainter.ToNumbers(new(below, 1), isEncoded: true, isDisplayP3: true).AsVector3(), Vector3.Zero, Vector3.One);
                if (alpha == 0)
                {
                    return p3Below;
                }
                var p3Top = Vector3.Clamp(ReferenceGlyphPainter.ToNumbers(new(premultiplied.AsVector3() / alpha, 1), isEncoded: true, isDisplayP3: true).AsVector3(), Vector3.Zero, Vector3.One);
                return p3Top * alpha + p3Below * (1 - alpha);
            }
            if (blendSpace == BlendSpace.EncodedDisplayP3)
            {
                if (alpha == 0)
                {
                    return Encode(below);
                }
                var p3Top = Vector3.Clamp(ReferenceGlyphPainter.ToNumbers(new(premultiplied.AsVector3() / alpha, 1), isEncoded: true, isDisplayP3: true).AsVector3(), Vector3.Zero, Vector3.One);
                var p3Below = Vector3.Clamp(ReferenceGlyphPainter.ToNumbers(new(below, 1), isEncoded: true, isDisplayP3: true).AsVector3(), Vector3.Zero, Vector3.One);
                var mixed = p3Top * alpha + p3Below * (1 - alpha);
                return Encode(Vector3.Clamp(Color.FromDisplayP3(mixed.X, mixed.Y, mixed.Z).ToLinear().AsVector3(), Vector3.Zero, Vector3.One));
            }
            var light = Vector3.Clamp(premultiplied.AsVector3() / alpha, Vector3.Zero, Vector3.One);
            return alpha == 0 ? Encode(below) : blendSpace == BlendSpace.EncodedSrgb ? Encode(light) * alpha + Encode(below) * (1 - alpha) : Encode(light * alpha + below * (1 - alpha));
        }

        static Vector3 Encode(Vector3 light)
        {
            var (red, green, blue) = Color.FromLinear(light.X, light.Y, light.Z).ToEncodedSrgb();
            return new(red, green, blue);
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void OnATransparentTarget_AColorIsAtMostOneStepAboveItsAlpha(BlendSpace blendSpace)
    {
        // The pattern changes the color and not the alpha, or a white would lose it over an opaque background. Each gradient can add a step.
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm);
        using var rented = RendererPool.Rent(out var renderer);
        var random = new RandomNumbers(12);
        for (var i = 0; i < 300; i++)
        {
            var recorder = new PictureRecorder();
            var count = 1 + i % 3;
            for (var j = 0; j < count; j++)
            {
                var opacity = (float)random.Next(0, 1);
                switch (random.NextInt(3))
                {
                    case 0:
                        recorder.FillRect(s_all, new Paint(CreateGradient(random, i)).MultiplyOpacity(opacity));
                        break;
                    case 1:
                        // The colors that are as large as their alpha
                        recorder.FillRect(s_all, new Paint(new LinearGradient(CreatePoint(random), CreatePoint(random), Colors.Transparent, random.NextInt(2) == 0 ? Colors.White : Colors.Yellow)).MultiplyOpacity(opacity));
                        break;
                    default:
                        recorder.DrawShadow(new(RectF64.FromPoints(CreatePoint(random), CreatePoint(random)), 5), new() { Color = Colors.White.WithAlpha(opacity), Blur = random.Next(1, 60) });
                        break;
                }
            }
            var pixels = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, new() { BlendSpace = blendSpace }));
            var largest = pixels.Max(static pixel => (int)Math.Max(pixel & 0xFF, Math.Max((pixel >> 8) & 0xFF, (pixel >> 16) & 0xFF)) - (int)(pixel >> 24));
            Assert.IsLessThanOrEqualTo(count, largest, $"Picture {i}");
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    public void ThePatternAgainstBands_KeepsColorsOfTheTarget(PixelFormat format)
    {
        using var target = new GpuTarget(Width, Height, format: format);
        using var rented = RendererPool.Rent(out var renderer);
        CheckColorsBesideAGradient((recorder, blendSpace) => target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, new() { BlendSpace = blendSpace })));
    }

    [TestMethod]
    public void ThePatternAgainstBands_KeepsColorsOfABitmap()
        => CheckColorsBesideAGradient((recorder, blendSpace) => DrawBitmap(recorder, BitmapFormat.Rgba8Srgb, blendSpace));

    private static void CheckColorsBesideAGradient(Func<PictureRecorder, BlendSpace, uint[]> draw)
    {
        // Where a gradient is over, its last color goes on. It must look like the plain color.
        var wrong = new List<string>();
        for (var i = 0; i < 256; i += 3)
        {
            var color = new ColorRgba8((byte)i, (byte)(255 - i), (byte)(i * 7), 255);
            foreach (var blendSpace in Enum.GetValues<BlendSpace>())
            {
                var expected = color;
                if (blendSpace == BlendSpace.EncodedDisplayP3)
                {
                    // An sRGB target with EncodedDisplayP3 converts through a half-float P3 buffer, so compare against the plain color itself.
                    var plain = new PictureRecorder();
                    plain.FillRect(s_all, color);
                    expected = MemoryMarshal.Cast<uint, ColorRgba8>(draw(plain, blendSpace))[0];
                }
                foreach (var interpolation in s_spaces)
                {
                    var recorder = new PictureRecorder();
                    recorder.FillRect(s_all, new LinearGradient(new(-20, 0), new(-10, 0), Colors.Gray, color) { Interpolation = interpolation });
                    var pixels = MemoryMarshal.Cast<uint, ColorRgba8>(draw(recorder, blendSpace));
                    var others = pixels.Length - pixels.Count(expected);
                    if (others > 0)
                    {
                        wrong.Add($"{color}, {interpolation}, {blendSpace}: {others} pixels");
                    }
                }
            }
        }
        Assert.IsEmpty(wrong, $"{wrong.Count}: {string.Join("; ", wrong.Take(12))}");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void StopsOutside_AreAColorForEachOffset(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        Color first = Colors.Tomato, second = Colors.SeaGreen.WithAlpha(0.4), third = Colors.RoyalBlue;
        PointF64 start = new(40, 30), end = new(60, 36);
        var way = end - start;
        foreach (var interpolation in s_spaces)
        {
            // Without a repetition, the same colors at the same places, with another start and end
            Check("Both sides", Create(start, end, GradientSpread.Pad, new(-1, first), new(0.5, second), new(2, third)),
                Create(start - way, end + way, GradientSpread.Pad, new(0, first), new(0.5, second), new(1, third)));
            Check("All before", Create(start, end, GradientSpread.Pad, new(-1.5, first), new(-1, second), new(-1, first), new(-0.5, third)),
                Create(start - way * 1.5, start - way * 0.5, GradientSpread.Pad, new(0, first), new(0.5, second), new(0.5, first), new(1, third)));
            Check("All after", Create(start, end, GradientSpread.Pad, new(1.5, first), new(1.5, second), new(3.5, third)),
                Create(start + way * 1.5, start + way * 3.5, GradientSpread.Pad, new(0, first), new(0, second), new(1, third)));
            Check("Far", Create(start, end, GradientSpread.Pad, new(-1e300, first), new(1e300, third)), Create(start, end, GradientSpread.Pad, new GradientStop(0, Mix(first, third, 0.5))));
            foreach (var spread in new[] { GradientSpread.Repeat, GradientSpread.Reflect })
            {
                // What is between 0 and 1 is repeated: also the part of a mix, and what goes on before the first stop and after the last one.
                Check("Inside", Create(start, end, spread, new(0.25, first), new(0.75, third)), Create(start, end, spread, new(0, first), new(0.25, first), new(0.75, third), new(1, third)));
                Check("Mix", Create(start, end, spread, new(-1, first), new(2, second)), Create(start, end, spread, new(0, Mix(first, second, 1 / 3.0)), new(1, Mix(first, second, 2 / 3.0))));
                Check("Half", Create(start, end, spread, new(-1, first), new(0.5, third), new(0.5, second), new(1.5, first)),
                    Create(start, end, spread, new(0, Mix(first, third, 2 / 3.0)), new(0.5, third), new(0.5, second), new(1, Mix(second, first, 0.5))));
                Check("Only before", Create(start, end, spread, new(-2, first), new(-1, third)), Create(start, end, spread, new GradientStop(0, third)));
            }

            // A color that is multiplied by its alpha, in the numbers of the gradient
            Color Mix(Color from, Color to, double amount) => Color.Lerp(from, to, amount, interpolation);

            LinearGradient Create(PointF64 start, PointF64 end, GradientSpread spread, params ReadOnlySpan<GradientStop> stops) => new(start, end, stops) { Interpolation = interpolation, Spread = spread };

            void Check(string name, Gradient gradient, Gradient expected)
            {
                var pixels = Draw(expected);
                GradientRenderingTests.Check(Draw(gradient), 0.001 + painter.Error, $"{name}, {interpolation}, {gradient.Spread}", (x, y) => pixels[y * Width + x], maxOthers: gradient.Spread == GradientSpread.Pad ? 0 : 3);
            }
        }

        Vector4[] Draw(Gradient gradient)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(s_all, gradient);
            return painter.Draw(recorder);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void StopsOutsideOfCircles_HaveTheColorsOfTheReference(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        PointF64 center = new(50.5, 40.5);
        foreach (var interpolation in s_spaces)
        {
            foreach (var spread in Enum.GetValues<GradientSpread>())
            {
                // No circle has a radius below 0, so the center has the color between two stops. The transparent one has a color, which does not count.
                ReadOnlySpan<GradientStop> tip = [new(-1, Colors.Lime.WithAlpha(0)), new(1, Colors.Blue), new(1.5, Colors.Orange)];
                CheckAll("Center", new RadialGradient(center, 30, tip) { Interpolation = interpolation, Spread = spread });
                CheckAll("Ring", new RadialGradient(center, 10, center, 20, tip) { Interpolation = interpolation, Spread = spread });
                CheckAll("To the center", new RadialGradient(center, 30, center, 10, [new(-0.5, Colors.Red), new(1, Colors.Gold), new(2, Colors.Blue.WithAlpha(0.2))]) { Interpolation = interpolation, Spread = spread });

                // Cones that shrink, to a point that is after the end, and with stops behind it
                ReadOnlySpan<GradientStop> cone = [new(-0.7, Colors.Red), new(0.5, Colors.Gold.WithAlpha(0.5)), new(1.2, Colors.SeaGreen), new(3, Colors.Blue)];
                CheckAll("Cone", new RadialGradient(new(20, 40), 16, new(60, 44), 6, cone) { Interpolation = interpolation, Spread = spread });
                CheckAll("Cone inside", new RadialGradient(center, 40, new(56, 44), 12, cone) { Interpolation = interpolation, Spread = spread });
                CheckAll("Same size", new RadialGradient(new(30, 40), 14, new(50, 42), 14, cone) { Interpolation = interpolation, Spread = spread });
                CheckAll("Sweep", new SweepGradient(center, 0.7, 3.1, cone) { Interpolation = interpolation, Spread = spread });
            }
        }

        // The color in the center: the middle of a transparent color and an opaque one
        var recorder = new PictureRecorder();
        recorder.FillRect(s_all, new RadialGradient(center, 30, [new(-1, Colors.Lime.WithAlpha(0)), new(1, Colors.Blue)]));
        Assert.IsLessThan(0.001f + (float)painter.Error, Vector4.Distance(Colors.Blue.ToPremultiplied() * 0.5f, painter.Draw(recorder)[40 * Width + 50]));

        void CheckAll(string name, Gradient gradient)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(s_all, gradient);
            var worst = 0f;
            Assert.IsNull(Compare(painter.Draw(recorder), gradient, 1, 0.002f + (float)painter.Error, ref worst), name);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ColorsThatRepeatWithinAPixel_AreTheirMean(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        PointF64 center = new(50.3, 40.7);
        ReadOnlySpan<GradientStop> stops = [new(0.1, Colors.Teal), new(0.4, Colors.Gold.WithAlpha(0.6)), new(0.4, Colors.Crimson), new(0.8, Colors.White)];
        foreach (var spread in new[] { GradientSpread.Repeat, GradientSpread.Reflect })
        {
            foreach (var length in new[] { 0.01, 0.3, 0.95 })
            {
                // Reflected, the colors are there twice
                var size = spread == GradientSpread.Reflect ? length / 2 : length;
                Matrix3x2F64 wide = Matrix3x2F64.CreateScale(size, 0.4 * size) * Matrix3x2F64.CreateRotation(0.4), turned = Matrix3x2F64.CreateRotation(1.1);
                foreach (var gradient in (Gradient[])
                         [
                             new LinearGradient(center, new(center.X + size, center.Y), stops) { Spread = spread },
                             new LinearGradient(new(5, 7), new(6, 7), stops) { Spread = spread, Transform = wide },
                             new LinearGradient(center, new(center.X, center.Y - size), stops) { Spread = spread, Interpolation = ColorSpace.EncodedSrgb, Transform = turned },
                             new RadialGradient(center, size, stops) { Spread = spread },
                             new RadialGradient(new(5, 7), 1, stops) { Spread = spread, Transform = wide },
                             new RadialGradient(center, size * 0.5, center, 0, stops) { Spread = spread },
                             new RadialGradient(center, 0, new(center.X + size * 0.1, center.Y), size * 0.5, stops) { Spread = spread },
                         ])
                {
                    var mean = Vector4.Zero;
                    const int count = 2000;
                    for (var i = 0; i < count; i++)
                    {
                        var color = GradientReference.GetColorAt(gradient, (i + 0.5) / count);
                        mean += new Vector4((float)color.X, (float)color.Y, (float)color.Z, 1) * (float)color.W / count;
                    }
                    Check(Draw(gradient), 0.002 + painter.Error, $"{gradient.GetType().Name}, {spread}, {length}", (_, _) => mean);
                }
            }
        }

        // Each circle is less than a pixel from the next one, although the matrix stretches them by 0.8 in one direction, and they move by 1.8 in another.
        var turnedCircles = new RadialGradient(default, 0, new(0.8, 0), 1, [new(0, Colors.Black), new(1, Colors.White)]) { Spread = GradientSpread.Repeat, Interpolation = ColorSpace.Linear, Transform = Matrix3x2F64.CreateScale(0.25, 0.8) };
        Check(Draw(turnedCircles), 0.002 + painter.Error, "Circles that move", (_, _) => new(0.5f, 0.5f, 0.5f, 1));

        // Within more than a pixel, there still are different colors.
        var pixels = Draw(new LinearGradient(center, new(center.X + 2.7, center.Y), stops) { Spread = GradientSpread.Repeat });
        Assert.IsGreaterThan(0.3f, Vector4.Distance(pixels[10], pixels[11]) + Vector4.Distance(pixels[11], pixels[12]));

        Vector4[] Draw(Gradient gradient)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(s_all, gradient);
            return painter.Draw(recorder);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AGradientWithoutALength_IsItsLastColor(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var spread in Enum.GetValues<GradientSpread>())
        {
            foreach (var gradient in (Gradient[])
                     [
                         new LinearGradient(new(50, 50), new(50, 50), Colors.Red, Colors.Lime) { Spread = spread },
                         new LinearGradient(new(50, 50), new(50, 50 + 1e-200), Colors.Red, Colors.Lime) { Spread = spread },
                         new LinearGradient(new(0, 0), new(50, 0), Colors.Red, Colors.Lime) { Spread = spread, Transform = Matrix3x2F64.CreateScale(0) },
                         new LinearGradient(new(0, 0), new(50, 0), Colors.Red, Colors.Lime) { Spread = spread, Transform = new(1, 1, 1, 1, 0, 0) },
                         new LinearGradient(new(0, 0), new(50, 0), Colors.Red, Colors.Lime) { Spread = spread, Transform = Matrix3x2F64.CreateScale(1e-60) },
                         new RadialGradient(new(50, 50), 0, Colors.Red, Colors.Lime) { Spread = spread },
                         new RadialGradient(new(50, 50), 20, new(50, 50), 20, Colors.Red, Colors.Lime) { Spread = spread },
                         new RadialGradient(new(50, 50), 1e9, new(51, 50), 1e9, Colors.Red, Colors.Lime) { Spread = spread },
                         new SweepGradient(new(50, 50), 1, 1, [new(0, Colors.Red), new(1, Colors.Lime)]) { Spread = spread },
                         new SweepGradient(new(50, 50), 1, 1 + 1e-300, [new(0, Colors.Red), new(1, Colors.Lime)]) { Spread = spread },
                         new SweepGradient(new(50, 50), [new(0.3, Colors.Lime)]) { Spread = spread },
                         new LinearGradient(new(50, 50), new(50, 50), [new(-5, Colors.Red), new(7, Colors.Blue), new(7, Colors.Lime)]) { Spread = spread },
                         new LinearGradient(new(50, 50), new(50, 50), [new(0, Colors.Red), new(1e300, Colors.Lime)]) { Spread = spread },
                         new RadialGradient(new(50, 50), 0, [new(-7, Colors.Red), new(-5, Colors.Lime)]) { Spread = spread },
                     ])
            {
                var recorder = new PictureRecorder();
                recorder.FillRect(s_all, gradient);
                var pixels = painter.Draw(recorder);
                Check(pixels, 0.0001 + painter.Error, "Gradient", (_, _) => new(0, 1, 0, 1));
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, 3)]
    [DataRow(PainterKind.Cpu, 3)]
    [DataRow(PainterKind.Gpu, 16)]
    [DataRow(PainterKind.Cpu, 16)]
    [DataRow(PainterKind.Gpu, 17)]
    [DataRow(PainterKind.Cpu, 17)]
    [DataRow(PainterKind.Gpu, 256)]
    [DataRow(PainterKind.Cpu, 256)]
    [DataRow(PainterKind.Gpu, -1)]
    [DataRow(PainterKind.Cpu, -1)]
    public void ValuesThatDoNotExist_DrawAsTheDefault(PainterKind kind, int value)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var path = new PathBuilder().AddRect(new(10, 10, 100, 100)).Build();
        CollectionAssert.AreEqual(Draw(FillRule.NonZero, GradientSpread.Pad), Draw((FillRule)value, (GradientSpread)value));

        Vector4[] Draw(FillRule fillRule, GradientSpread spread)
        {
            // The place in the gradient is far away on one side, where a repeated one would count it again.
            var recorder = new PictureRecorder();
            recorder.Fill(path, fillRule, Color.FromLinear(3, 0.5f, 0.2f));
            recorder.FillRect(new(50, 50, Width, Height), new LinearGradient(new(60, 0), new(60.01, 0), Colors.Orange, Colors.DarkBlue) { Spread = spread });
            return painter.Draw(recorder);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Gpu, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void TinyOpacitiesAndAlphas_DrawNothing(PainterKind kind, BlendSpace blendSpace)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var visible = new LinearGradient(new(0, 0), new(Width, 0), Colors.White, Colors.Red);
        foreach (var tiny in (float[])[1e-30f, 1.2e-38f, 1e-38f, 1e-40f, float.Epsilon])
        {
            foreach (var interpolation in s_spaces)
            {
                var recorder = new PictureRecorder();
                for (var i = 0; i < 3; i++)
                {
                    // Each has a paint of its own, and the index of the first one is 0.
                    recorder.FillRect(s_all, new Paint(visible).MultiplyOpacity(tiny));
                    recorder.FillRect(s_all, new LinearGradient(new(0, 0), new(Width, 0), Colors.White.WithAlpha(tiny), Colors.Red.WithAlpha(tiny)) { Interpolation = interpolation });
                    recorder.FillRect(s_all, new LinearGradient(new(0, 0), new(Width, 0), Colors.White.WithAlpha(tiny), Colors.Transparent) { Interpolation = interpolation });
                }
                var pixels = painter.Draw(recorder, new() { BlendSpace = blendSpace });
                Check(pixels, 1e-20, $"{tiny}, {interpolation}", (_, _) => Vector4.Zero);
            }
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void HugeColors_AreFinite(BlendSpace blendSpace)
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        foreach (var light in (float[])[1e10f, 1e20f, 1e30f, float.MaxValue])
        {
            foreach (var interpolation in s_spaces)
            {
                var recorder = new PictureRecorder();
                recorder.FillRect(s_all, new LinearGradient(new(0, 0), new(Width, 0), Color.FromLinear(light, 0, 0), Color.FromLinear(-light, light, light, 0.1f)) { Interpolation = interpolation });
                foreach (var pixel in target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, new() { BlendSpace = blendSpace })))
                {
                    Assert.IsTrue(Color.FromLinear(pixel).IsFinite, $"{light}, {interpolation}: {pixel}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void HugeAndFarGradients_AreRightOrFinite(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);

        // Far away, but with a color for each pixel. A repeated one starts again a million times before it gets here.
        CheckPixels(new(new(-1e9, 0), new(1e9, 3e8), Colors.Red, Colors.Blue), 0.002);
        CheckPixels(new(new(-1e7, 0), new(-1e7 + 32, 16), Colors.Red, Colors.Blue) { Spread = GradientSpread.Reflect }, 0.01);

        // Whatever these give, it is a color.
        foreach (var size in (double[])[1e-30, 1e-9, 1e-3, 1e12, 1e30, 1e100, 1e200, 1e300, double.MaxValue])
        {
            foreach (var spread in Enum.GetValues<GradientSpread>())
            {
                foreach (var matrix in (Matrix3x2F64[])[Matrix3x2F64.Identity, Matrix3x2F64.CreateScale(1e-9), Matrix3x2F64.CreateScale(1e9), Matrix3x2F64.CreateTranslation(size, -size)])
                {
                    var recorder = new PictureRecorder();
                    recorder.FillRect(s_all, new LinearGradient(new(-size, size * 0.3), new(size, size), Colors.Red, Colors.Blue) { Spread = spread, Transform = matrix });
                    recorder.FillRect(s_all, new SweepGradient(new(size, 0), [new(0, Colors.Red), new(1, Colors.Blue)]) { Spread = spread, Transform = matrix });
                    recorder.FillRect(s_all, new RadialGradient(new(size, 0), size, new(0, size), size * 0.5, Colors.Red, Colors.Blue) { Spread = spread, Transform = matrix });
                    recorder.FillRect(s_all, new RadialGradient(new(0, 0), size, Colors.Red, Colors.Blue) { Spread = spread, Transform = matrix });
                    foreach (var pixel in painter.Draw(recorder))
                    {
                        Assert.IsTrue(pixel is { X: >= -0.01f and <= 1.01f, Y: >= -0.01f and <= 1.01f, Z: >= -0.01f and <= 1.01f, W: >= 0.999f and <= 1.001f }, $"{pixel} for {size}, {spread}, {matrix}");
                    }
                }
            }
        }

        void CheckPixels(LinearGradient gradient, double error)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(s_all, gradient);
            Check(painter.Draw(recorder), error + painter.Error, "Gradient", GetReference(gradient, Matrix3x2F64.Identity));
        }
    }

    // An opaque picture
    private static uint[] DrawBitmap(PictureRecorder recorder, BitmapFormat format, BlendSpace blendSpace)
    {
        var pixels = new uint[Width * Height];
        var target = new BitmapSpan(new(Width, Height), format, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(pixels.AsSpan()), Width * sizeof(uint));
        new BitmapRenderer().Render(target, recorder, new() { BlendSpace = blendSpace });
        return pixels;
    }

    // The color of each pixel, multiplied by its alpha.
    private static Func<int, int, Vector4> GetReference(LinearGradient gradient, Matrix3x2F64 matrix, float opacity = 1)
    {
        Assert.IsTrue((gradient.Transform * matrix).TryInvert(out var toGradient));
        var way = gradient.End - gradient.Start;
        return (x, y) =>
        {
            var place = SizeF64.Dot(toGradient.Transform(new PointF64(x + 0.5, y + 0.5)) - gradient.Start, way) / way.LengthSquared;
            var part = place - Math.Floor(place);
            place = gradient.Spread switch
            {
                GradientSpread.Repeat => part == 0 && place > 0 ? 1 : part,
                GradientSpread.Reflect => Math.Floor(place) % 2 == 0 ? part : 1 - part,
                _ => Math.Clamp(place, 0, 1),
            };
            return Color.Lerp(gradient.Stops[0].Color, gradient.Stops[1].Color, (float)place, gradient.Interpolation).ToPremultiplied() * opacity;
        };
    }

    // Where a repeated gradient starts again, rounding can put a few pixels on the other side.
    private static void Check(Vector4[] pixels, double error, string message, Func<int, int, Vector4> expected, int maxOthers = 0)
    {
        var others = 0;
        for (var i = 0; i < pixels.Length; i++)
        {
            var color = expected(i % Width, i / Width);
            var difference = Vector4.Abs(pixels[i] - color);
            if (!(Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)) <= error) && ++others > maxOthers)
            {
                Assert.Fail($"{message}, pixel {i % Width}, {i / Width}: {pixels[i]} and not {color}");
            }
        }
    }

    private static Gradient CreateGradient(RandomNumbers random, int index)
    {
        // Some at the same place, some very close, some in the wrong order or outside.
        var stops = new GradientStop[index % 7 == 0 ? 1 : random.NextInt(12) + 2];
        for (var i = 0; i < stops.Length; i++)
        {
            var last = i == 0 ? 0 : stops[i - 1].Offset;
            stops[i] = new(random.NextInt(8) switch { 0 => last, 1 => last + 1e-5, 2 => random.Next(-0.2, 1.2), _ => (i + random.Next(0, 1)) / stops.Length }, CreateColor(random));
        }
        if (random.NextInt(4) == 0)
        {
            // Before the start and after the end
            var (first, length) = (random.Next(-2, 0), random.Next(0.5, 4));
            foreach (ref var stop in stops.AsSpan())
            {
                stop = stop with { Offset = first + stop.Offset * length };
            }
        }
        var (interpolation, spread) = ((ColorSpace)(index % 3), (GradientSpread)(index / 3 % 3));
        var transform = index % 4 < 2 ? Matrix3x2F64.Identity : CreateMatrix(random);
        PointF64 start = CreatePoint(random), end = CreatePoint(random);
        double radius = random.Next(0, 60), distance = (end - start).Length;
        return random.NextInt(9) switch
        {
            0 or 1 => new LinearGradient(start, end, stops) { Interpolation = interpolation, Spread = spread, Transform = transform },
            2 => new SweepGradient(start, stops) { Interpolation = interpolation, Spread = spread, Transform = transform },
            3 => new SweepGradient(start, random.Next(-3, 7), random.Next(-3, 7), stops) { Interpolation = interpolation, Spread = spread, Transform = transform },
            4 => new RadialGradient(start, radius + 1, stops) { Interpolation = interpolation, Spread = spread, Transform = transform },
            5 => new RadialGradient(start, radius, end, radius + distance * random.Next(1.05, 2), stops) { Interpolation = interpolation, Spread = spread, Transform = transform },
            6 => new RadialGradient(start, radius + distance * 1.5, end, radius, stops) { Interpolation = interpolation, Spread = spread, Transform = transform },
            7 => new RadialGradient(start, radius + 1, end, radius + 1, stops) { Interpolation = interpolation, Spread = spread, Transform = transform },
            _ => new RadialGradient(start, radius, end, random.Next(0, 60), stops) { Interpolation = interpolation, Spread = spread, Transform = transform },
        };
    }

    private static PointF64 CreatePoint(RandomNumbers random) => new(random.Next(-20, Width + 20), random.Next(-20, Height + 20));

    private static Matrix3x2F64 CreateMatrix(RandomNumbers random)
        => Matrix3x2F64.CreateScale(random.Next(0.4, 2), random.Next(0.4, 2)) * Matrix3x2F64.CreateRotation(random.Next(0, 6)) * Matrix3x2F64.CreateTranslation(random.Next(-50, 50), random.Next(-50, 50));

    private static Color CreateColor(RandomNumbers random)
        => Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), random.NextInt(3) switch { 0 => 1, 1 => 0, _ => (float)random.Next(0, 1) });
}
