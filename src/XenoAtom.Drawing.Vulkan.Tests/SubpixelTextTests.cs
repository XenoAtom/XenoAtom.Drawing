using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests text whose red, green and blue have a coverage of their own, for the places where a screen shows them.</summary>
[TestClass]
[TestCategory("Part4")]
public sealed class SubpixelTextTests
{
    private const int Width = 200;
    private const int Height = 150;
    private const double AreaError = 1 / 255.0;

    private static readonly Rect32 s_view = new(0, 0, Width, Height);
    private static readonly RgbaFloat s_ground = new(0.9f, 0.6f, 0.1f, 1);
    private static readonly Vector4 s_black = new(0, 0, 0, 1);

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void EachColor_HasTheExactCoverageAroundItsPlace(PainterKind kind)
    {
        using var painter = CreatePainter(kind);
        var random = new RandomNumbers(1);
        var textsWithoutOverlaps = 0;
        for (var i = 0; i < 24; i++)
        {
            var order = i % 2 == 0 ? SubpixelOrder.Rgb : SubpixelOrder.Bgr;
            var run = i % 3 == 0 ? GlyphRenderingTests.CreateRun(TestFonts.Japanese, "日本語の文字", random.Next(8, 40)) : GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Hamburgefonstiv (@&%)", random.Next(8, 30));
            var color = Color.FromLinear(0.1f, 0.2f, 0.8f, i % 4 == 0 ? 0.5f : 1);
            var matrix = Matrix3x2F64.CreateScale(i % 5 == 0 ? -1 : 1, i % 7 == 0 ? -1 : 1)
                         * Matrix3x2F64.CreateTranslation(i % 5 == 0 ? Width - 10 : random.Next(0, 20), random.Next(30, Height / 2));
            var (expected, evenOdd) = (DrawReference(run, color, matrix, order, FillRule.NonZero), DrawReference(run, color, matrix, order, FillRule.EvenOdd));
            var hasOverlaps = !expected.SequenceEqual(evenOdd); // There, 16 samples decide
            textsWithoutOverlaps += hasOverlaps ? 0 : 1;

            // The first frames look for each glyph, and the third one copies the run.
            for (var frame = 0; frame < 3; frame++)
            {
                CheckPixels(expected, Draw(painter, Record(run, color, matrix), Exact(order)), hasOverlaps ? 0.17 : AreaError, $"Text {i}, {order}, frame {frame}");
            }
        }
        Assert.IsInRange(4, 24, textsWithoutOverlaps);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void EachColor_HasTheWeightOfItsOwnValue(PainterKind kind)
    {
        using var painter = CreatePainter(kind);
        var run = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "H a m b u r g", 15); // Letters that do not touch each other
        var coverage = Draw(painter, Record(run, Colors.White), Exact(SubpixelOrder.Rgb), s_black);
        foreach (var color in (Color[])[Colors.Black, Colors.White, Color.FromSrgb(0, 60, 160), Color.FromLinear(0.7f, 0.1f, 0, 0.5f)])
        {
            var pixels = Draw(painter, Record(run, color), new() { SubpixelOrder = SubpixelOrder.Rgb, IsSmallTextFitted = false });
            for (var i = 0; i < pixels.Length; i++)
            {
                for (var j = 0; j < 3; j++)
                {
                    var weighted = TextWeightTests.GetWeighted(coverage[i][j], j == 0 ? color.R : j == 1 ? color.G : color.B);
                    var expected = color.ToPremultiplied()[j] * weighted + GetGround()[j] * (1 - weighted * color.A);
                    Assert.AreEqual(expected, pixels[i][j], 0.02, $"{color}, number {j}, coverage {coverage[i][j]}");
                }
                Assert.AreEqual(1, pixels[i].W, 1e-5);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void Paint_ReachesAllColors(PainterKind kind)
    {
        using var painter = CreatePainter(kind);
        var run = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "M M M M", 30);
        var coverage = Draw(painter, Record(run, Colors.White), Exact(SubpixelOrder.Bgr), s_black);
        var gradient = new LinearGradient(new(0, 0), new(Width, 0), Color.FromLinear(1, 0, 0), Color.FromLinear(0, 0, 1)) { Interpolation = ColorSpace.Linear };
        var image = new ImagePattern(new Bitmap(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, [255, 0, 255, 255]));
        foreach (var (paint, opacity) in ((Paint, float)[])[(gradient, 1), (image, 1), (new Paint(image).MultiplyOpacity(0.5f), 0.5f)])
        {
            var pixels = Draw(painter, Record(run, paint), Exact(SubpixelOrder.Bgr));
            for (var i = 0; i < pixels.Length; i++)
            {
                // The gradient is moved with the text.
                var place = Math.Clamp((i % Width + 0.5f - 5) / Width, 0, 1);
                var color = paint.Source == gradient ? new Vector4(1 - place, 0, place, 1) : new Vector4(1, 0, 1, 1) * opacity;
                CheckPixel(color * coverage[i] + GetGround() * (Vector4.One - coverage[i] * color.W), pixels[i], 0.005, "Paint", i);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void Text_IsGray_WhereTheColorsAreNotInTheirPlace(PainterKind kind)
    {
        using var painter = CreatePainter(kind);
        var run = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Hamburg", 16);
        var large = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Ham", 65);
        var place = Matrix3x2F64.CreateTranslation(40, 30);
        Assert.IsTrue(HasColors(run, place, default));
        Assert.IsTrue(HasColors(run, place, new() { IsPrecise = true }), "The float target needs no conversion");
        Assert.IsTrue(HasColors(GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Ham", 63), place, default));
        Assert.IsFalse(HasColors(large, place, default), "A large text");
        Assert.IsFalse(HasColors(run, new Matrix3x2F64(0, 1, -1, 0, 40, 30), default), "Turned by a quarter");
        Assert.IsFalse(HasColors(run, Matrix3x2F64.CreateRotation(0.1) * place, default), "Turned");
        Assert.IsFalse(HasColors(run, new Matrix3x2F64(1, 0, 0.2, 1, 40, 30), default), "Slanted");
        Assert.AreEqual(kind == PainterKind.Cpu, HasColors(run, place, new() { BlendSpace = BlendSpace.EncodedSrgb }), "On a GPU, it is drawn into another target first");
        Assert.IsFalse(HasColors(run, place, new() { SubpixelOrder = (SubpixelOrder)7 }, isOrderSet: true), "No such order");
        Assert.IsTrue(HasColors(run, place, new() { SubpixelOrder = SubpixelOrder.Bgr }, isOrderSet: true));

        bool HasColors(GlyphRun run, Matrix3x2F64 matrix, RenderOptions options, bool isOrderSet = false)
        {
            var pixels = Draw(painter, Record(run, Colors.Black, matrix), isOrderSet ? options : options with { SubpixelOrder = SubpixelOrder.Rgb }, Vector4.One);
            Assert.IsTrue(pixels.Any(pixel => pixel.X < 0.1f), "Nothing is drawn");
            return pixels.Any(pixel => Math.Abs(pixel.X - pixel.Z) > 0.01f);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void GrayText_IsTheOneOfAFrameWithoutSubpixels(PainterKind kind)
    {
        // One run with both looks in turns, side by side.
        using var painter = CreatePainter(kind);
        using var other = CreatePainter(kind);
        var run = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Hamburg", 16);
        for (var frame = 0; frame < 4; frame++)
        {
            var isFirstGray = frame % 2 == 0;
            var pixels = Draw(painter, Record(isFirstGray, !isFirstGray), new() { SubpixelOrder = SubpixelOrder.Rgb });
            var gray = Draw(other, Record(false, false), default);
            for (var i = 0; i < pixels.Length; i++)
            {
                if (i % Width < Width / 2 == isFirstGray)
                {
                    CheckPixel(gray[i], pixels[i], 1e-5, $"Frame {frame}", i);
                }
            }
            Assert.IsTrue(pixels.Where((pixel, i) => i % Width < Width / 2 != isFirstGray).Any(static pixel => Math.Abs(pixel.X / s_ground.R - pixel.Z / s_ground.B) > 0.1f), "The other one has colors");
        }

        PictureRecorder Record(bool isFirstGray, bool isSecondGray)
        {
            var recorder = new PictureRecorder();
            recorder.DrawGlyphs(run, Colors.Black, new() { IsGray = isFirstGray }, Matrix3x2F64.CreateTranslation(5.3, 30));
            recorder.DrawGlyphs(run, Colors.Black, new() { IsGray = isSecondGray }, Matrix3x2F64.CreateTranslation(Width / 2 + 5.3, 30));
            return recorder;
        }
    }

    [TestMethod]
    public void Text_IsGray_InATargetOfTheRenderer()
    {
        // With 8 bits, both options draw into another target first. With floats, IsPrecise changes nothing.
        using var target = CreateTarget(format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = Record(GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Hamburg", 16), Colors.Black);
        Assert.IsTrue(HasColors(new() { SubpixelOrder = SubpixelOrder.Rgb }));
        Assert.IsFalse(HasColors(new() { SubpixelOrder = SubpixelOrder.Rgb, IsPrecise = true }));
        Assert.IsFalse(HasColors(new() { SubpixelOrder = SubpixelOrder.Rgb, BlendSpace = BlendSpace.EncodedSrgb }));

        bool HasColors(RenderOptions options)
        {
            var pixels = target.Draw<ColorRgba8>(commands => renderer.Render(commands, target.Framebuffer, recorder, options), RgbaFloat.White);
            Assert.IsTrue(pixels.Any(pixel => pixel.R < 100), "Nothing is drawn");
            return pixels.Any(pixel => pixel.R != pixel.B);
        }
    }

    [TestMethod]
    public void FullSizeAtlas_MakesRoomForTheNextArea()
    {
        using var target = CreateTarget();
        using var rented = RendererPool.Rent(out var renderer, minAtlasCapacity: AtlasStore.MaxCapacity);
        var font = new InventedFont();
        var outline = new PathBuilder().AddRect(new(0, 0, 3800, 1400)).Build();
        // Five glyphs of three parts per row, and 42 rows of 96 pixels. One more needs a new atlas, not a larger one.
        const int count = 5 * 42;
        for (uint i = 0; i <= count; i++)
        {
            font.Add(i, outline);
        }
        var options = Exact(SubpixelOrder.Rgb) with { Background = Colors.Black };
        var first = Record(new GlyphRun(font, 64, [.. Enumerable.Range(0, count).Select(i => (uint)i)], new PointF64[count]), Colors.White);
        Draw(target, renderer, first, options with { Area = new Rect32(0, 0, 20, 20) });
        var next = Record(new GlyphRun(font, 64, [count], [new(50, 100)]), Colors.White);
        using var rentedOther = RendererPool.Rent(out var other, minAtlasCapacity: AtlasStore.MaxCapacity);
        Draw(target, other, next, options);
        var expected = Draw(target, other, next, options);
        var part = options with { Area = new Rect32(40, 50, 80, 90) };
        Draw(target, renderer, next, part);
        var actual = Draw(target, renderer, next, part);
        var pixel = 60 * Width + 55;
        Assert.AreNotEqual(expected[pixel].X, expected[pixel].Z);
        Assert.AreEqual(expected[pixel], actual[pixel]);
    }

    [TestMethod]
    public void KeptRun_AndLateRecording_SurviveAtlasReplacement()
    {
        using var target = CreateTarget();
        using var rented = RendererPool.Rent(out var renderer, 1024, AtlasStore.Columns); // One row of 16 pixels
        var font = new InventedFont();
        var square = new PathBuilder().AddRect(new(0, 0, 1000, 1000)).Build();
        for (uint i = 0; i < 10; i++)
        {
            font.Add(i, square);
        }
        var text = Record(new GlyphRun(font, 12, [0], [new(10, 12)]), Colors.White);
        var options = Exact(SubpixelOrder.Rgb);
        var expected = Draw(target, renderer, text, options, RgbaFloat.Black);
        Assert.IsTrue(expected.Any(pixel => pixel.X != pixel.Z));
        using var late = GpuTarget.Device.CreateCommandBuffer();
        target.Record(late, commands => renderer.Render(commands, target.Framebuffer, text, options), RgbaFloat.Black);

        // These glyphs need more than the first atlas. It grows before the frame is recorded, so they never look different.
        var large = Record(new GlyphRun(font, 64, [0, 1, 2, 3, 4, 5, 6, 7, 8, 9], new PointF64[10]), Colors.White);
        var first = Draw(target, renderer, large, options, RgbaFloat.Black);
        Assert.IsTrue(first.Any(pixel => pixel.X == 1));
        Assert.IsTrue(first.Any(pixel => pixel.X != pixel.Z));
        CollectionAssert.AreEqual(first, Draw(target, renderer, large, options, RgbaFloat.Black));
        CollectionAssert.AreEqual(first, Draw(target, renderer, large, options, RgbaFloat.Black));

        CollectionAssert.AreEqual(expected, Draw(target, renderer, text, options, RgbaFloat.Black));
        CollectionAssert.AreEqual(expected, target.Submit<Vector4>(late));
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void PictureAtTheEdge_IncludesTheLastSubpixel(PainterKind kind)
    {
        using var painter = CreatePainter(kind);
        var font = new InventedFont().Add(1, new PathBuilder().AddRect(new(0, 0, 1000, 1000)).Build());
        var recorder = Record(new GlyphRun(font, 10, [1], [new(-10, 20)]), Colors.White, Matrix3x2F64.Identity);
        var expected = Draw(painter, recorder, Exact(SubpixelOrder.Rgb), s_black);
        var picture = recorder.Finish();
        recorder.Draw(picture);
        var actual = Draw(painter, recorder, Exact(SubpixelOrder.Rgb), s_black);
        Assert.IsGreaterThan(0.3f, expected[Width * 15].X);
        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void JoinedClip_CutsOneSideOfAGlyph(PainterKind kind)
    {
        using var painter = CreatePainter(kind);
        var font = new InventedFont().Add(1, new PathBuilder().AddRect(new(0, 0, 1000, 1000)).Build());
        var recorder = new PictureRecorder();
        using (recorder.Clip([new(new PathBuilder().AddRect(new(0, 0, 42.5, 80))), new(new PathBuilder().AddRect(new(70, 0, 100, 80)))]))
        {
            recorder.DrawGlyphs(new GlyphRun(font, 32, [1], [new(20.5, 56)]), Colors.White);
        }
        var pixels = Draw(painter, recorder, Exact(SubpixelOrder.Rgb), s_black);
        var (left, right) = (pixels[Width * 40 + 20], pixels[Width * 40 + 42]);
        // The CPU keeps the colors at the left edge, in a cell wholly inside the clip. The GPU draws the whole glyph from its outline.
        Assert.AreEqual(kind == PainterKind.Cpu, Math.Abs(left.X - left.Z) > 0.1f);
        Assert.AreEqual(0.5f, right.X, 0.01f);
        Assert.AreEqual(right.X, right.Z);
    }

    [TestMethod]
    public void Device_WithoutTheFeature_DrawsGrayText()
    {
        using var device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions { OptionalFeatures = GraphicsFeatures.Default & ~GraphicsFeatures.DualSourceBlend });
        using var target = new GpuTarget(Width, Height, device: device);
        using var renderer = new VulkanRenderer(device);
        var recorder = Record(GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Hamburg", 16), Colors.Black);
        CollectionAssert.AreEqual(Draw(target, renderer, recorder, default), Draw(target, renderer, recorder, new() { SubpixelOrder = SubpixelOrder.Rgb }));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EverythingElse_IsTheSame(bool hasDepth)
    {
        using var target = CreateTarget(hasDepth);
        using var rented = RendererPool.Rent(out var renderer);
        using var rentedOther = RendererPool.Rent(out var other);
        var path = new PathBuilder().MoveTo(new(5, 5)).QuadraticTo(new(150, 0), new(140, 100)).LineTo(new(20, 110)).Close().Build();
        var gradient = new LinearGradient(new(0, 0), new(Width, 0), Colors.Red, Colors.Blue);
        var image = new Bitmap(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, [255, 0, 255, 100]);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(10.5, 10.5, 60, 60), Colors.Blue);
        recorder.FillEllipse(new(30, 30, 90, 80), Color.FromLinear(0, 1, 0, 0.5f));
        recorder.Fill(path, gradient);
        recorder.Stroke(path, new Stroke(5), Color.FromLinear(1, 1, 0, 0.3f));
        recorder.DrawImage(image, new(100.5, 20, 180, 90));
        using (recorder.Clip(new RoundedRectF64(new(20.5, 90, 150, 140), 20)))
        {
            recorder.Fill(path, Colors.White, Matrix3x2F64.CreateTranslation(3, 30));
        }

        // The tiles of the first frame have edges, and later they come from the atlas.
        for (var frame = 0; frame < 3; frame++)
        {
            CheckPixels(Draw(target, renderer, recorder, default), Draw(target, other, recorder, new() { SubpixelOrder = SubpixelOrder.Rgb }), 1e-5, $"Frame {frame}");
        }
    }

    [TestMethod]
    public void Order_CanChangeInEachFrame()
    {
        using var target = CreateTarget();
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = Record(GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Hamburgefonstiv", 14), Colors.Black);
        foreach (var order in (SubpixelOrder[])[SubpixelOrder.Rgb, SubpixelOrder.Rgb, SubpixelOrder.Rgb, SubpixelOrder.Bgr, SubpixelOrder.None, SubpixelOrder.None, SubpixelOrder.Rgb, SubpixelOrder.Bgr])
        {
            using var rentedOther = RendererPool.Rent(out var other);
            CollectionAssert.AreEqual(Draw(target, other, recorder, new() { SubpixelOrder = order }), Draw(target, renderer, recorder, new() { SubpixelOrder = order }), $"{order}");
        }
    }

    private static TestPainter CreatePainter(PainterKind kind)
    {
        if (kind != PainterKind.Cpu)
        {
            CheckDevice();
        }
        return new(kind, Width, Height);
    }

    private static GpuTarget CreateTarget(bool hasDepth = false, PixelFormat format = PixelFormat.R32_G32_B32_A32_Float)
    {
        CheckDevice();
        return new(Width, Height, hasDepth, format);
    }

    private static void CheckDevice()
    {
        if ((GpuTarget.Device.Features & GraphicsFeatures.DualSourceBlend) == 0)
        {
            Assert.Inconclusive("The device cannot blend with two colors.");
        }
    }

    private static RenderOptions Exact(SubpixelOrder order) => new() { SubpixelOrder = order, TextWeightCorrection = 0, IsSmallTextFitted = false };

    private static Vector4 GetGround() => new(s_ground.R, s_ground.G, s_ground.B, 1);

    private static PictureRecorder Record(GlyphRun run, Paint paint, Matrix3x2F64? matrix = null)
    {
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(run, paint, matrix ?? Matrix3x2F64.CreateTranslation(5, 20));
        return recorder;
    }

    private static Vector4[] Draw(TestPainter painter, PictureRecorder recorder, RenderOptions options, Vector4? ground = null)
        => painter.Draw(recorder, options, ground ?? GetGround());

    private static Vector4[] Draw(GpuTarget target, VulkanRenderer renderer, PictureRecorder recorder, RenderOptions options, RgbaFloat? ground = null)
        => target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, options), ground ?? s_ground);

    // One glyph over the other. A screen shows red a third of a pixel at the left of green, or at its right.
    private static Vector4[] DrawReference(GlyphRun run, Color color, in Matrix3x2F64 matrix, SubpixelOrder order, FillRule fillRule)
    {
        var pixels = new Vector4[Width * Height];
        pixels.AsSpan().Fill(GetGround());
        var source = color.ToPremultiplied();
        for (var i = 0; i < run.Count; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                var shift = (order == SubpixelOrder.Rgb ? 1 - j : j - 1) / 3.0;
                var coverage = GlyphRenderingTests.Flatten(run, i, matrix, shift: shift).ToRasterizer().Rasterize(s_view, fillRule);
                for (var k = 0; k < pixels.Length; k++)
                {
                    var share = (float)coverage[k % Width, k / Width];
                    pixels[k][j] = source[j] * share + pixels[k][j] * (1 - source.W * share);
                }
            }
        }
        return pixels;
    }

    private static void CheckPixels(Vector4[] expected, Vector4[] actual, double error, string message)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            CheckPixel(expected[i], actual[i], error, message, i);
        }
    }

    private static void CheckPixel(Vector4 expected, Vector4 actual, double error, string message, int index)
    {
        var difference = Vector4.Abs(expected - actual);
        Assert.IsLessThanOrEqualTo(error, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)), $"{message}, pixel {index % Width}, {index / Width}: {actual} instead of {expected}");
    }
}
