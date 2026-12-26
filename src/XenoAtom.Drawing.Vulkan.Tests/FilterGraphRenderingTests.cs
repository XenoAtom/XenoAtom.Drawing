using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Testing.Filters;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Layers with a <see cref="LayerOptions.Filter"/>, against the formulas of the specification with <see cref="double"/>.</summary>
[TestClass]
public sealed class FilterGraphRenderingTests
{
    private const int Width = 120;
    private const int Height = 90;

    // What the reference knows around the target: no graph of these tests reaches farther.
    private const int Margin = 110;

    // One step of a target with 8 bits.
    private const double Step = 1 / 255.0;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void StepsWithoutABlur_GiveTheNumbersOfTheSpecification(PainterKind kind, BlendSpace space)
    {
        var random = new RandomNumbers(11);
        var error = GetLargestError(kind, space, 60, random, () => RandomFilters.Create(() => random.Next(0, 1), 5, maxBlur: 0, maxOffset: 12), out var text);
        TestContext.WriteLine(text);
        Assert.IsLessThan(Step, error, text); // Without a GPU, the pixels are floats with 16 bits, and matrices make their error larger
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void StepsWithBlurs_AreCloseToTheReference(PainterKind kind, BlendSpace space)
    {
        var random = new RandomNumbers(12);
        var error = GetLargestError(kind, space, 60, random, () => RandomFilters.Create(() => random.Next(0, 1), 4, maxBlur: 16, maxOffset: 10), out var text);
        TestContext.WriteLine(text);
        Assert.IsLessThan(2 * Step, error, text);
    }

    // Draws random contents with random filters, and compares each pixel. The matrix can only stretch, because the reference blurs along the pixels.
    private static double GetLargestError(PainterKind kind, BlendSpace space, int count, RandomNumbers random, Func<LayerFilter> createFilter, out string text)
    {
        const int stride = Width + 2 * Margin, rows = Height + 2 * Margin;
        using var painter = new TestPainter(kind, stride, rows);
        var options = new RenderOptions { BlendSpace = space };
        var worst = 0.0;
        text = "";
        for (var i = 0; i < count; i++)
        {
            var content = LayerFilterRenderingTests.CreateContent(random);
            var (filter, scale) = (createFilter(), i % 3 == 0 ? new SizeF64(random.Next(0.6, 1.2), random.Next(0.6, 1.2)) : new SizeF64(1, 1));
            var matrix = Matrix3x2F64.CreateScale(scale.Width, scale.Height) * Matrix3x2F64.CreateTranslation(Margin, Margin);

            // At the same place as for the reference. Elsewhere, an edge can be rounded to another part of a pixel.
            var actual = painter.Draw(recorder =>
            {
                using var clip = recorder.Clip(new RectF64(Margin, Margin, Margin + Width, Margin + Height));
                using var layer = recorder.Layer(new LayerOptions { Filter = filter }, matrix);
                recorder.Draw(content);
            }, options);
            Assert.AreEqual(default, painter.Result);

            // A layer of its own, or the content of an encoded frame would be mixed with nothing in another way.
            var pixels = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { IsCutOnce = true }, matrix);
                recorder.Draw(content);
            }, options);
            var source = new FilterPixels(stride, rows, (x, y) => FilterReference.Convert(pixels[y * stride + x], BlendSpace.Linear, space));
            var expected = new GraphReference(source, space, scale).Apply(filter);
            for (var j = 0; j < Width * Height; j++)
            {
                var (x, y) = (Margin + j % Width, Margin + j / Width);
                var (color, pixel) = (FilterReference.Convert(expected[x, y], space, BlendSpace.Linear), actual[y * stride + x]);
                var error = Vector4D.GetError(color, pixel);
                if (!(error <= worst))
                {
                    worst = error;
                    text = string.Create(CultureInfo.InvariantCulture, $"Picture {i}, {GetText(filter)}, scale {scale}, pixel {j % Width}, {j / Width}: {pixel} instead of {(Vector4)color}, {error / Step:F3} steps");
                }
            }
        }
        return worst;
    }

    internal static string GetText(LayerFilter filter) => filter switch
    {
        BlurFilter blur => string.Create(CultureInfo.InvariantCulture, $"{GetText(blur.Input)} > Blur({blur.Blur}, {blur.Space}, {blur.Edges})"),
        ColorMatrixFilter matrix => $"{GetText(matrix.Input)} > Matrix({matrix.Matrix}, {matrix.Space})",
        DropShadowFilter shadow => string.Create(CultureInfo.InvariantCulture, $"{GetText(shadow.Input)} > Shadow({shadow.Offset}, {shadow.Blur}, {shadow.Color}, {shadow.Space})"),
        _ => "Source",
    };

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AShadow_LooksLikeALayerBelowItsPicture(PainterKind kind)
    {
        // With any matrix. The shadow is moved by whole pixels, or the edges of the other layer would be at other parts of a pixel. Even so, a few are rounded to
        // the next one.
        using var painter = new TestPainter(kind, Width, Height);
        var (random, worst, text) = (new RandomNumbers(13), 0.0, "");
        for (var i = 0; i < 40; i++)
        {
            var content = LayerFilterRenderingTests.CreateContent(random);
            var (blur, matrix, color) = (Math.Exp(random.Next(0, 3.5)), CreateMatrix(random, i), Color.FromLinear(0.1f, 0.2f, 0.7f, 0.6f));
            var way = new SizeF64(random.NextInt(31) - 15, random.NextInt(31) - 15);
            Assert.IsTrue(matrix.TryInvert(out var toLayer));
            var origin = toLayer.Transform(default(PointF64));
            var end = toLayer.Transform(new PointF64(way.Width, way.Height));
            var filter = new DropShadowFilter(new(end.X - origin.X, end.Y - origin.Y), blur, color);
            var actual = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { Filter = filter, Opacity = 0.8 }, matrix);
                recorder.Draw(content);
            });
            var expected = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { Opacity = 0.8 });
                using (recorder.Layer(new LayerOptions { Blur = blur, TintColor = color }, matrix * Matrix3x2F64.CreateTranslation(way.Width, way.Height)))
                {
                    recorder.Draw(content);
                }
                using (recorder.Layer(new LayerOptions { IsCutOnce = true }, matrix))
                {
                    recorder.Draw(content);
                }
            });
            for (var j = 0; j < actual.Length; j++)
            {
                var error = Vector4D.GetError(expected[j], actual[j]);
                if (!(error <= worst))
                {
                    worst = error;
                    text = string.Create(CultureInfo.InvariantCulture, $"Picture {i}, blur {blur}, {matrix}, pixel {j % Width}, {j / Width}: {actual[j]} instead of {expected[j]}, {error / Step:F3} steps");
                }
            }
        }
        TestContext.WriteLine(text);
        Assert.IsLessThan(Step, worst, text);

        static Matrix3x2F64 CreateMatrix(RandomNumbers random, int i) => (i % 4) switch
        {
            0 => Matrix3x2F64.Identity,
            1 => Matrix3x2F64.CreateScale(random.Next(0.5, 1.5), random.Next(0.5, 1.5)),
            2 => Matrix3x2F64.CreateRotation(random.Next(0, 6), new(Width / 2, Height / 2)),
            _ => Matrix3x2F64.CreateScale(random.Next(0.5, 1.5), random.Next(0.5, 1.5)) * Matrix3x2F64.CreateRotation(random.Next(0, 6), new(Width / 2, Height / 2)),
        };
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Gpu, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void ColorsOutsideOfSrgb_AreOnlyCutByAStepThatMakesThem(PainterKind kind, BlendSpace space)
    {
        // A photo in Display P3 has light below 0 and above 1. A shadow below it must not make it duller.
        uint[] colors = [0xFF0000FF, 0xFF00FF00, 0xFFFF0000, 0xFF00FFFF, 0xFFFFFF00, 0xFFFF00FF, 0xFF3010E0, 0xFF20F010];
        var image = new Bitmap(new(8, 1), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(colors.AsSpan()));
        using var painter = new TestPainter(kind, Width, Height);
        var plain = Draw(null);
        Assert.IsTrue(plain.Any(static color => color.X < -0.01) && plain.Any(static color => color.X > 1.05), "Not outside of sRGB");
        foreach (var other in (BlendSpace[])[BlendSpace.Linear, BlendSpace.EncodedSrgb])
        {
            Check(plain, Draw(new DropShadowFilter(new(0, 40), 0, Colors.Black) { Space = other }), 40, 0.002, $"Shadow, {other}");
            var both = new DropShadowFilter(new(0, 40), 3, Colors.Black) { Space = other, Input = new DropShadowFilter(new(0, 40), 3, Colors.Black) { Space = 1 - other } };
            Check(plain, Draw(both), 40, 0.004, $"Two shadows, {other}");

            // In the middle of a color that is larger than the blur
            Check(plain, Draw(new BlurFilter(new SizeF64(0, 4)) { Space = other }), 20, 0.01, $"Blur, {other}");

            // The matrix changes nothing, but its numbers are new ones.
            var cut = plain.Select(static color => Vector4.Clamp(color, Vector4.Zero, Vector4.One)).ToArray();
            Check(cut, Draw(new ColorMatrixFilter(ColorMatrix.Identity) { Space = other }), 40, 0.002, $"Matrix, {other}");
        }

        Vector4[] Draw(LayerFilter? filter) => painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = filter, IsCutOnce = true });
            recorder.DrawImage(image, new(0, 0, 80, 40), new ImageOptions { Filter = ImageFilter.Nearest });
        }, new() { BlendSpace = space });

        void Check(Vector4[] expected, Vector4[] actual, int height, double error, string text)
        {
            for (var y = 40 - height; y < height; y++)
            {
                for (var x = 0; x < 80; x++)
                {
                    Assert.IsLessThan(error, Vector4D.GetError(expected[y * Width + x], actual[y * Width + x]), $"{text}, pixel {x}, {y}: {actual[y * Width + x]} instead of {expected[y * Width + x]}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void TheSourceAsAFilter_IsAGroupThatChangesNothing(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var content = LayerFilterRenderingTests.CreateContent(new(14));
        foreach (var mode in (BlendMode[])[BlendMode.SourceOver, BlendMode.Multiply, BlendMode.DestinationIn])
        {
            var expected = Draw(new() { IsCutOnce = true, Opacity = 0.7, BlendMode = mode });
            CollectionAssert.AreEqual(expected, Draw(new() { Filter = LayerFilter.Source, Opacity = 0.7, BlendMode = mode }), $"{mode}");
        }

        Vector4[] Draw(LayerOptions options) => painter.Draw(recorder =>
        {
            recorder.FillRect(new(0, 0, Width, 50), Colors.Teal);
            using var clip = recorder.Clip(new RoundedRectF64(new(10.5, 10.5, 100, 80), 9));
            using var layer = recorder.Layer(options);
            recorder.Draw(content);
        });
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ChangedNumbers_AreTheOnesOfAnotherFilter(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var content = LayerFilterRenderingTests.CreateContent(new(15));
        var (blur, matrix) = (new BlurFilter(3), ColorMatrix.CreateSepia(1));
        var colors = new ColorMatrixFilter(ColorMatrix.CreateInversion(1)) { Input = blur, Space = BlendSpace.EncodedSrgb };
        var shadow = new DropShadowFilter(new(2, 2), 0, Colors.Red) { Input = colors };
        var expected = Draw(new DropShadowFilter(new(-5, 7), new SizeF64(8, 2), Colors.Blue)
        {
            Input = new ColorMatrixFilter(matrix) { Input = new BlurFilter(new SizeF64(1, 6)), Space = BlendSpace.EncodedSrgb },
        });
        CollectionAssert.AreEqual(expected, Draw(shadow, new(colors, matrix), new(shadow, new(-5, 7), new SizeF64(8, 2), Colors.Blue), new(blur, new SizeF64(1, 6))));

        // The last change for a step counts, and a default one is none.
        CollectionAssert.AreNotEqual(expected, Draw(shadow));
        CollectionAssert.AreEqual(expected, Draw(shadow, new(blur, 50), new(shadow, new(-5, 7), new SizeF64(8, 2), Colors.Blue), new(colors, matrix), new(blur, new SizeF64(1, 6))));

        Vector4[] Draw(LayerFilter filter, params ReadOnlySpan<FilterChange> changes)
        {
            var recorder = new PictureRecorder();
            using (recorder.Layer(new LayerOptions { Filter = filter }, changes))
            {
                recorder.Draw(content);
            }
            return painter.Draw(recorder);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ALongChain_IsDrawnInParts(PainterKind kind)
    {
        // It is longer than the program of a pass, and each step changes the colors a little.
        using var painter = new TestPainter(kind, Width, Height);
        var filter = LayerFilter.Source;
        for (var i = 0; i < 200; i++)
        {
            filter = i % 50 == 49 ? new DropShadowFilter(new(0, 0), 0, Colors.Black) { Input = filter } : new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.995)) { Input = filter };
        }
        var pixels = painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = filter });
            recorder.FillRect(new(10, 10, 60, 60), Color.FromLinear(1, 0.5f, 0.25f));
        });
        Assert.AreEqual(default, painter.Result);
        var expected = (float)Math.Pow(0.995, 196);
        Assert.IsLessThan(0.004, Vector4D.GetError(new Vector4D(expected, expected * 0.5, expected * 0.25, 1), pixels[30 * Width + 30]), $"{pixels[30 * Width + 30]}, {expected}");
        Assert.AreEqual(Vector4.Zero, pixels[70 * Width + 30]);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void FewTextures_AreEnough(int maxTextures)
    {
        using var painter = new TestPainter(PainterKind.Gpu, Width, Height);
        using var small = new TestPainter(PainterKind.Gpu, Width, Height, maxTextures: maxTextures);
        var random = new RandomNumbers(16);
        for (var i = 0; i < 10; i++)
        {
            var recorder = new PictureRecorder();
            for (var j = 0; j < 4; j++)
            {
                using var layer = recorder.Layer(new LayerOptions { Filter = RandomFilters.Create(() => random.Next(0, 1), 4, 20, 10), Opacity = 0.8 });
                recorder.Draw(LayerFilterRenderingTests.CreateContent(random));
            }
            var picture = recorder.Finish();
            CollectionAssert.AreEqual(painter.Draw(recorder => recorder.Draw(picture)), small.Draw(recorder => recorder.Draw(picture)), $"Picture {i}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void CopiesOfAFilter_HaveALimit(PainterKind kind)
    {
        // 4^12 layers as large as the target. The frame ends, and what was drawn before the limit is right.
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { Filter = new ColorMatrixFilter(ColorMatrix.CreateInversion(1)) { Input = new BlurFilter(8) } }))
        {
            recorder.FillRect(new(-100, -100, 2 * Width, 2 * Height), Colors.White);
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
        Assert.IsLessThan(0.02, Vector4D.GetError(new Vector4D(0, 0, 0, 1), pixels[Width * 50 + 50]), $"{pixels[Width * 50 + 50]}");
        Assert.AreNotEqual(RenderLimitKinds.None, painter.Result.OmittedBy);
        TestContext.WriteLine($"{painter.Result}");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AHugeLayer_HasLargerPixels(PainterKind kind)
    {
        // The blur needs what is far away, and what is above it would need as many sharp pixels. So all of it is drawn smaller, and the result says so.
        using var painter = new TestPainter(kind, Width, Height);
        var filter = new DropShadowFilter(new(0, 0), 2500, Colors.Black);
        var pixels = painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = filter });
            recorder.FillRect(new(-9000, -9000, 9000, 40), Colors.Red);
        });
        Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.LayerPixels }, painter.Result);
        Assert.IsLessThan(0.01, Vector4D.GetError(new Vector4D(1, 0, 0, 1), pixels[10 * Width + 60]), $"{pixels[10 * Width + 60]}");
        Assert.IsInRange(0.4f, 0.6f, pixels[80 * Width + 60].W);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void LayersWithoutAnEnd_KeepTheirPixelsInEachOther(PainterKind kind)
    {
        // Both fill all that is empty, so nobody knows an end of what is in them. A renderer still only needs what is near the target.
        using var painter = new TestPainter(kind, Width, Height);
        var filter = new BlurFilter(3) { Input = new ColorMatrixFilter(new(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, Vector4.UnitW, new(0, 0, 0, 0.5f))) };
        painter.Draw(recorder =>
        {
            using var outer = recorder.Layer(new LayerOptions { Filter = filter });
            recorder.FillRect(new(20, 10, 90, 50), Colors.Orange);
            using var inner = recorder.Layer(new LayerOptions { Filter = filter });
            recorder.FillRect(new(40, 10, 100, 50), Colors.Red);
        });
        Assert.AreEqual(default, painter.Result);
    }
}
