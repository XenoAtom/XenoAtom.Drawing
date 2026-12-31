using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>A recording continues the last one. Only the rounding of the target may give away where it ended.</summary>
[TestClass]
[TestCategory("Part4")]
public sealed class ContinuedRenderingTests
{
    private const int Width = 37;
    private const int Height = 23;
    private static readonly Rect32 s_view = new(0, 0, Width, Height);
    private static readonly RenderOptions s_continue = new() { ContinuesTarget = true };

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    public void TheSameRecordingTwice_ChangesThePixelsTwice(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Colors.Red.WithAlpha(0.5));
        Check(painter, painter.Draw(recorder, s_continue), _ => new(0.5, 0, 0, 0.5));
        Check(painter, painter.DrawOver(recorder, s_continue), _ => new(0.75, 0, 0, 0.75));

        recorder.Clear();
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOut }))
        {
            recorder.FillRect(s_view, Colors.White.WithAlpha(0.5));
        }
        Check(painter, painter.DrawOver(recorder, s_continue), _ => new(0.375, 0, 0, 0.375));
        Check(painter, painter.DrawOver(recorder, s_continue), _ => new(0.1875, 0, 0, 0.1875));
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.GpuWithDepth, true)]
    public void AnEmptySource_ErasesTheWholeClip(PainterKind kind, bool hasSecondColor)
    {
        using var painter = new TestPainter(kind, Width, Height, renderer => renderer.HasSecondColor = hasSecondColor);
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RectF64(2, 1, 32.5, 18)))
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Source }))
        {
        }
        var ground = new Vector4(0.25f, 0.5f, 0, 0.5f);
        Check(painter, painter.Draw(recorder, s_continue, ground), i =>
        {
            var (x, y) = (i % Width, i / Width);
            return x < 2 || x > 32 || y < 1 || y >= 18 ? ground : x == 32 ? ground * 0.5f : default;
        });
    }

    /// <summary>A backdrop that only changes colors reads the old pixels too, also the one of a layer, and in an open layer.</summary>
    [TestMethod]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.GpuWithDepth, false)]
    [DataRow(PainterKind.Cpu, true)]
    [DataRow(PainterKind.Gpu, true)]
    [DataRow(PainterKind.GpuWithDepth, true)]
    public void ABackdropWithoutABlur_ReadsTheOldPixels(PainterKind kind, bool isOfLayer)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var matrix = ColorMatrix.CreateInversion(1);
        foreach (var isInOpenLayer in (bool[])[false, true])
        {
            var recorder = new PictureRecorder();
            using (isInOpenLayer ? recorder.Layer(new LayerOptions { IsOpenToBackdrops = true, IsCutOnce = true }) : default)
            {
                if (isOfLayer)
                {
                    var filter = new ColorMatrixFilter(matrix) { BlendSpace = BlendSpace.Linear };
                    recorder.Layer(new LayerOptions { BackdropFilter = filter, BackdropArea = new(s_view, 0) }).Dispose();
                }
                else
                {
                    recorder.DrawBackdrop((RectF64)s_view, new Backdrop { ColorMatrix = matrix });
                }
            }
            Check(painter, painter.Draw(recorder, s_continue, new(1, 0, 0.25f, 1)), static _ => new(0, 1, 0.75, 1));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.GpuWithDepth, false)]
    [DataRow(PainterKind.Cpu, true)]
    [DataRow(PainterKind.Gpu, true)]
    [DataRow(PainterKind.GpuWithDepth, true)]
    public void AFirstBackdrop_ReadsBeyondThePixelsItChanges(PainterKind kind, bool isOfLayer)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        var red = new Rect32(0, 0, 16, Height);
        recorder.FillRect(red, Colors.Red);
        Check(painter, painter.Draw(recorder, s_continue), i => i % Width < red.Right ? new(1, 0, 0, 1) : default);

        // Every red pixel is outside the backdrop. Even a row with no earlier draws has something to blur. The one of a layer only reads its own area.
        var area = new Rect32(isOfLayer ? 9 : 16, 3, 25, 21);
        var before = new Vector4[Width * Height];
        for (var y = 0; y < Height; y++)
        {
            before.AsSpan(y * Width, red.Width).Fill(new(1, 0, 0, 1));
        }
        var blurred = BlurReference.Blur(before, Width, isOfLayer ? area : s_view, area, new(3, 3), ImageTile.Clamp);
        recorder.Clear();
        AddBackdrop(recorder, area, 6, isOfLayer);
        var result = painter.DrawOver(recorder, s_continue);
        Check(painter, result, i =>
        {
            var (x, y) = (i % Width, i / Width);
            return area.Contains(new Point32(x, y)) ? GetResult(blurred[(y - area.Top) * area.Width + x - area.Left], before[i], isOfLayer) : before[i];
        }, 1.2 / 255);
        for (var i = 0; i < result.Length; i++)
        {
            if (!area.Contains(new Point32(i % Width, i / Width)))
            {
                Assert.AreEqual(before[i], result[i]);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.GpuWithDepth, true)]
    public void OneRecordingOrTen_HaveTheSamePixels(PainterKind kind, bool hasSecondColor)
    {
        using var painter = new TestPainter(kind, Width, Height, renderer => renderer.HasSecondColor = hasSecondColor);
        var whole = new PictureRecorder();
        var part = new PictureRecorder();
        var expected = new Vector4D[Width * Height];
        BlendMode[] modes =
        [
            BlendMode.SourceOver, BlendMode.Difference, BlendMode.DestinationOver, BlendMode.SourceAtop, BlendMode.Multiply,
            BlendMode.Xor, BlendMode.DestinationIn, BlendMode.Source, BlendMode.Screen, BlendMode.SourceOver,
        ];
        for (var n = 0; n < modes.Length; n++)
        {
            part.Clear();
            var mode = modes[n];
            var clip = new Rect32(n, n % 3, Width - n % 4, Height - n % 5);
            var shape = n == 0 ? s_view : new Rect32(3 + n % 5, n, Width - n, Height - n % 2);
            var color = Color.FromLinear(n % 2, n % 3 == 0 ? 1 : 0, n % 4 == 0 ? 0 : 1, 0.5);
            Record(part);
            Record(whole);

            // The clip cuts the result of the mode, not the source. Never round the reference at a recording boundary.
            var source = new Vector4D(color.R, color.G, color.B, 1) * color.A;
            for (var y = clip.Top; y < clip.Bottom; y++)
            {
                for (var x = clip.Left; x < clip.Right; x++)
                {
                    ref var pixel = ref expected[y * Width + x];
                    pixel = ReferenceBlender.Blend(shape.Contains(new Point32(x, y)) ? source : default, pixel, mode);
                }
            }
            var pixels = n == 0 ? painter.Draw(part, s_continue) : painter.DrawOver(part, s_continue);
            Check(painter, pixels, i => expected[i], 1.0 / 1024);

            void Record(PictureRecorder recorder)
            {
                using var cut = recorder.Clip((RectF64)clip);
                using var layer = recorder.Layer(new LayerOptions { BlendMode = mode });
                recorder.FillRect(shape, color);
            }
        }
        Check(painter, painter.Draw(whole, s_continue), i => expected[i], 1.0 / 1024);
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu, false, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, true, BlendSpace.Linear)]
    [DataRow(PainterKind.Gpu, false, BlendSpace.Linear)]
    [DataRow(PainterKind.Gpu, true, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, false, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, true, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, false, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, true, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Gpu, false, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Gpu, true, BlendSpace.EncodedSrgb)]
    public void OneRecordingOrTen_RandomDivisionsKeepTheSamePixels(PainterKind kind, bool opaque, BlendSpace space)
    {
        using var painter = new TestPainter(kind, Width, Height, renderer => renderer.HasSecondColor = kind == PainterKind.GpuWithDepth) { IsOpaque = opaque };
        // Keep the floating point targets for linear light. An encoded surface rounds each recording to bytes.
        var settings = new SurfaceOptions { BlendSpace = space, IsOpaque = opaque };
        using var canvas = space == BlendSpace.Linear ? null : painter.Renderer?.CreateSurface(s_view.Size, settings) ?? new BitmapRenderer().CreateSurface(s_view.Size, settings);
        var text = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Aa", 13);
        var options = s_continue with { SubpixelOrder = SubpixelOrder.Rgb };
        var random = new Random(765);
        var modes = Enum.GetValues<BlendMode>();
        var whole = new PictureRecorder();
        var part = new PictureRecorder();
        var call = new PictureRecorder();
        var ground = new Vector4(0.25f, 0.125f, 0.5f, opaque ? 1 : 0.5f);
        var background = new byte[Width * Height * 4];
        for (var i = 0; i < background.Length; i++)
        {
            background[i] = (byte)Math.Round(ground[i % 4] * 255);
        }
        for (var trial = 0; trial < 12; trial++)
        {
            whole.Clear();
            canvas?.Write(s_view, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded, background);
            var actual = canvas is null ? painter.Draw(part, options, ground) : [];
            for (var i = 0; i < 20; i++)
            {
                var x = random.Next(17);
                var y = random.Next(9);
                var rect = RectF64.FromSize(x + 0.5, y + 0.25, 16, 11);
                var color = Color.FromSrgb((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(32, 256));
                switch (random.Next(9))
                {
                    case 0:
                        call.FillEllipse(rect, color);
                        break;
                    case 1:
                        call.DrawGlyphs(text, color, Matrix3x2F64.CreateTranslation(x, y));
                        break;
                    case 2:
                        call.ClearRect(rect);
                        break;
                    case 3:
                        call.DrawBackdrop(rect, new Backdrop { Blur = random.Next(1, 7) });
                        break;
                    case 6:
                        AddBackdrop(call, rect, random.Next(1, 7), isOfLayer: true);
                        break;
                    case 8:
                        using (call.Layer(new LayerOptions { IsOpenToBackdrops = true, IsCutOnce = true }))
                        {
                            call.FillEllipse(rect, color);
                            AddBackdrop(call, rect, random.Next(1, 7), isOfLayer: true);
                        }
                        break;
                    case 7:
                        // The layer waits for its backdrop, because its own filter changes both.
                        using (call.Layer(new LayerOptions { BackdropFilter = new BlurFilter(random.Next(1, 4)), BackdropArea = rect, Filter = new DropShadowFilter(new(2, 3), 1, color) }))
                        {
                            call.FillEllipse(rect, color.WithAlpha(0.5));
                        }
                        break;
                    case 4:
                        using (call.Clip(new RoundedRectF64(rect, 3)))
                        using (call.Layer(new LayerOptions { BlendMode = modes[random.Next(modes.Length)] }))
                        {
                            call.FillRect(new(x, y, x + 12, y + 10), color);
                        }
                        break;
                    default:
                        using (call.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOver }))
                        {
                            call.FillRect(s_view, color);
                        }
                        break;
                }
                if (i % 7 == 3)
                {
                    call.FillRect(rect, new LinearGradient(rect.TopLeft, rect.BottomRight, color, color.WithAlpha(0)));
                }
                var picture = call.Finish();
                whole.Draw(picture);
                part.Draw(picture);
                if (i == 19 || random.Next(2) == 0)
                {
                    if (canvas is null)
                    {
                        actual = painter.DrawOver(part, options);
                        Assert.AreEqual(default(RenderResult), painter.Result);
                    }
                    else
                    {
                        Assert.AreEqual(default(RenderResult), canvas.Render(part));
                    }
                    part.Clear();
                }
            }
            Vector4[] expected;
            if (canvas is null)
            {
                expected = painter.Draw(whole, s_continue, ground);
                Assert.AreEqual(default(RenderResult), painter.Result);
            }
            else
            {
                actual = ReadProducts(canvas);
                canvas.Write(s_view, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded, background);
                Assert.AreEqual(default(RenderResult), canvas.Render(whole));
                expected = ReadProducts(canvas);
            }
            for (var i = 0; i < actual.Length; i++)
            {
                var message = $"Trial {trial}, pixel {i % Width}, {i / Width}, {actual[i]} instead of {expected[i]}";
                Assert.IsLessThanOrEqualTo(canvas is null ? 0.004f : 5f / 255, Vector4.Distance(expected[i], actual[i]), message);
                if (opaque)
                {
                    Assert.AreEqual(1f, actual[i].W, message);
                }
            }
        }
    }

    private static Vector4[] ReadProducts(DrawingSurface canvas)
    {
        using var read = canvas.BeginRead(s_view, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded);
        var bytes = new byte[Width * Height * 4];
        read.CopyTo(bytes);
        var products = new Vector4[Width * Height];
        for (var i = 0; i < products.Length; i++)
        {
            products[i] = new Vector4(bytes[i * 4], bytes[i * 4 + 1], bytes[i * 4 + 2], bytes[i * 4 + 3]) / 255;
        }
        return products;
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    public void ContinuedText_StaysGrayWithOrWithoutAClearBesideIt(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 160, 48);
        var text = new PictureRecorder();
        text.DrawGlyphs(GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "H a m", 15), Colors.Black, Matrix3x2F64.CreateTranslation(5, 20));
        var clear = new PictureRecorder();
        clear.ClearRect(new(150, 40, 151, 41));
        var options = s_continue with { SubpixelOrder = SubpixelOrder.Rgb };
        var gray = painter.Draw(text, s_continue, Vector4.One);
        Assert.IsTrue(gray.Any(pixel => pixel.X > 0 && pixel.X < 1));
        CollectionAssert.AreEqual(gray, painter.Draw(text, options, Vector4.One));
        var split = painter.DrawOver(clear, options);
        text.Draw(clear.Finish());
        var whole = painter.Draw(text, options, Vector4.One);
        for (var i = 0; i < whole.Length; i++)
        {
            Assert.AreEqual(whole[i].X, whole[i].Y);
            Assert.AreEqual(whole[i].X, whole[i].Z);
            Assert.IsLessThanOrEqualTo(0.001f, Vector4.Distance(whole[i], split[i]));
        }
    }

    [TestMethod]
    public void ASourceAtLowAlpha_ReplacesBlackInOneRecordingOrTwo()
    {
        // In linear light, the two premultiplied reds differ by less than 1/32768.
        var renderer = new BitmapRenderer();
        var ground = new PictureRecorder();
        ground.FillRect(s_view, Color.FromSrgb(0, 0, 0, 1));
        var part = new PictureRecorder();
        using (part.Layer(new LayerOptions { BlendMode = BlendMode.Source }))
        {
            part.FillRect(s_view, Color.FromSrgb(20, 0, 0, 1));
        }
        var pixels = new byte[4];
        var target = new BitmapSpan(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, pixels, 4);
        Assert.AreEqual(default(RenderResult), renderer.Render(target, ground, s_continue));
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 1 }, pixels);
        Assert.AreEqual(default(RenderResult), renderer.Render(target, part, s_continue));
        CollectionAssert.AreEqual(new byte[] { 20, 0, 0, 1 }, pixels);
        pixels.AsSpan().Clear();
        ground.Draw(part.Finish());
        Assert.AreEqual(default(RenderResult), renderer.Render(target, ground, s_continue));
        CollectionAssert.AreEqual(new byte[] { 20, 0, 0, 1 }, pixels);
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    public void OnAnOpaqueTarget_ErasingLeavesBlackBehindTheColor(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height) { IsOpaque = true };
        var erase = new PictureRecorder();
        erase.ClearRect(new(0, 0, 10, Height));
        using (erase.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOut }))
        {
            erase.FillRect(s_view, Colors.White.WithAlpha(0.5));
        }
        var behind = new PictureRecorder();
        using (behind.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOver }))
        {
            behind.FillRect(s_view, Colors.Red);
        }
        painter.Draw(erase, s_continue, Vector4.One);
        var split = painter.DrawOver(behind, s_continue);
        erase.Draw(behind.Finish());
        var whole = painter.Draw(erase, s_continue, Vector4.One);
        Check(painter, whole, i => i % Width < 10 ? new(0, 0, 0, 1) : new(0.5, 0.5, 0.5, 1));
        CollectionAssert.AreEqual(whole, split);
    }

    [TestMethod]
    [DataRow(PixelFormat.R11_G11_B10_Float)]
    [DataRow(PixelFormat.R5_G6_B5_UNorm)]
    public void ATargetWithoutAlpha_StaysOpaqueAfterEachRootMode(PixelFormat format)
    {
        if (!GpuTarget.Device.GetPixelFormatSupport(format, TextureKind.Texture2D, TextureUsage.RenderTarget | TextureUsage.Sampled))
        {
            Assert.Inconclusive($"The device does not have {format}.");
        }
        using var target = new GpuTarget(Width, Height, format: format);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.ClearRect(s_view);
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOver }))
        {
            recorder.FillRect(s_view, Colors.Red);
        }
        var options = s_continue with { BlendSpace = format == PixelFormat.R5_G6_B5_UNorm ? BlendSpace.EncodedSrgb : BlendSpace.Linear };
        void Draw(CommandBuffer commands) => Assert.AreEqual(default(RenderResult), renderer.Render(commands, target.Framebuffer, recorder, options));
        if (format == PixelFormat.R5_G6_B5_UNorm)
        {
            Assert.IsTrue(target.Draw<ushort>(Draw, RgbaFloat.White).All(pixel => pixel == 0));
        }
        else
        {
            Assert.IsTrue(target.Draw<uint>(Draw, RgbaFloat.White).All(pixel => pixel == 0));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    public void OnlyTheRootSeesTheOldTarget(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        using (recorder.Layer(1))
        {
            recorder.ClearRect(s_view);
        }
        var ground = new Vector4(0.5f, 0.125f, 0.25f, 0.5f);
        Check(painter, painter.Draw(recorder, s_continue, ground), _ => ground);
        recorder.Clear();
        recorder.DrawBackdrop((RectF64)s_view, new Backdrop { ColorMatrix = ColorMatrix.CreateBrightness(0.5) });
        Check(painter, painter.DrawOver(recorder, s_continue), _ => new(0.25, 0.0625, 0.125, 0.5));
        Check(painter, painter.Draw(recorder, default, ground), _ => ground);
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    public void CopiesReuseTheirMemoryBeyondTheOldLimit(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        for (var i = 0; i < 301; i++)
        {
            using var layer = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference });
            recorder.FillRect(s_view, Colors.Red);
        }
        Check(painter, painter.Draw(recorder, s_continue, new Vector4(1)), _ => new(0, 1, 1, 1));
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void AContinuationCannotAlsoReplaceAFrame(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        var history = new RedrawHistory();
        painter.CheckThrows<ArgumentException>(recorder, s_continue with { Background = default(Color) });
        painter.CheckThrows<ArgumentException>(recorder, s_continue with { Area = PixelArea.Empty });
        painter.CheckThrows<ArgumentException>(recorder, s_continue with { Area = s_view });
        painter.CheckThrows<ArgumentException>(recorder, s_continue with { History = history });
        Assert.ThrowsExactly<ArgumentException>(() => history.Update(recorder, s_continue));
        Assert.ThrowsExactly<ArgumentException>(() => history.Update(Picture.Empty, s_continue));
        Assert.ThrowsExactly<ArgumentException>(() => recorder.ToBitmap(new(1, 1), s_continue));
        if (painter.Renderer is { } renderer)
        {
            Assert.ThrowsExactly<ArgumentException>(() => renderer.RenderToBitmap(recorder, new(1, 1), s_continue));
            painter.CheckThrows<ArgumentException>(recorder, s_continue with { BlendSpace = BlendSpace.EncodedSrgb });
        }
    }

    [TestMethod]
    [DataRow(TextureUsage.RenderTarget, 1, 1)]
    [DataRow(TextureUsage.RenderTarget | TextureUsage.Sampled, 2, 1)]
    [DataRow(TextureUsage.RenderTarget | TextureUsage.Sampled, 1, 2)]
    public void TheFirstRecordingNeedsAReadableTargetEvenWithoutAMode(TextureUsage usage, int levels, int layers)
    {
        var device = GpuTarget.Device;
        using var rented = RendererPool.Rent(out var renderer);
        using var texture = device.CreateTexture(TextureDescription.Texture2D(Width, Height, (uint)levels, (uint)layers, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, usage));
        using var framebuffer = device.CreateFramebuffer(new FramebufferDescription(null, texture));
        using var commands = device.CreateCommandBuffer();
        commands.Begin();
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, framebuffer, Picture.Empty, s_continue));
        commands.End();
    }

    [TestMethod]
    [DataRow(PixelFormat.R16_G16_B16_A16_UNorm, false)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, false)]
    [DataRow(PixelFormat.R16_G16_B16_A16_UNorm, true)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, true)]
    public void AFirstBlurAndHardwareBlending_KeepTheFormatOfTheFrame(PixelFormat format, bool isOfLayer)
    {
        using var target = new GpuTarget(Width, Height, format: format);
        using var rented = RendererPool.Rent(out var renderer, maxTextures: 1);
        var options = s_continue with { BlendSpace = format == PixelFormat.R16_G16_B16_A16_UNorm ? BlendSpace.EncodedSrgb : BlendSpace.Linear };
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 16, Height), Colors.Red);
        var before = Draw(clear: true);
        var expected = BlurReference.Blur(before, Width, s_view, s_view, new(3, 3), ImageTile.Clamp);
        recorder.Clear();
        AddBackdrop(recorder, s_view, 6, isOfLayer);
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOut }))
        {
            recorder.FillRect(s_view, Colors.Black.WithAlpha(0.5));
        }
        var actual = Draw(clear: false);
        Assert.AreEqual(format, renderer.Layers.FramePage.Target!.Texture.Format);
        for (var i = 0; i < actual.Length; i++)
        {
            Assert.IsLessThanOrEqualTo(0.005, Vector4D.GetError(GetResult(expected[i], before[i], isOfLayer) * 0.5, actual[i]), $"Pixel {i}");
        }

        Vector4[] Draw(bool clear)
        {
            void Record(CommandBuffer commands) => Assert.AreEqual(default(RenderResult), renderer.Render(commands, target.Framebuffer, recorder, options));
            if (format == PixelFormat.R32_G32_B32_A32_Float)
            {
                return clear ? target.Draw(Record) : target.DrawOver<Vector4>(Record);
            }
            var words = clear ? target.Draw<ulong>(Record) : target.DrawOver<ulong>(Record);
            return Array.ConvertAll(words, static word =>
                new Vector4((ushort)word, (ushort)(word >> 16), (ushort)(word >> 32), (ushort)(word >> 48)) / ushort.MaxValue);
        }
    }

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(4, false)]
    [DataRow(40, false)]
    [DataRow(4, true)]
    [DataRow(40, true)]
    public void ABackdrop_OnlyFiltersBetweenPixelsOfHalfPrecisionPages(int blur, bool isOfLayer)
    {
        using var rented = RendererPool.Rent(out var renderer);
        using var half = new GpuTarget(Width, Height, format: PixelFormat.R16_G16_B16_A16_Float);
        using var wide = new GpuTarget(Width, Height);
        var recorder = new PictureRecorder();
        if (isOfLayer)
        {
            using (recorder.Layer(new LayerOptions { BackdropFilter = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.5)) { Input = new BlurFilter(blur) { Edges = ImageTile.Clamp } }, BackdropArea = (RectF64)s_view }))
            {
            }
        }
        else
        {
            recorder.DrawBackdrop((RectF64)s_view, new Backdrop { Blur = blur, ColorMatrix = ColorMatrix.CreateBrightness(0.5) });
        }
        half.Draw<ulong>(commands => Assert.AreEqual(default(RenderResult), renderer.Render(commands, half.Framebuffer, recorder, s_continue)), RgbaFloat.White);
        var passes = renderer.Layers.Passes.Length;
        var pixels = wide.Draw(commands => Assert.AreEqual(default(RenderResult), renderer.Render(commands, wide.Framebuffer, recorder, s_continue)), RgbaFloat.White);
        // A matrix alone already reads whole pixels. A blur or a halving needs an extra copy before the first linear sample.
        Assert.AreEqual(passes + (blur == 0 ? 0 : 1), renderer.Layers.Passes.Length);
        foreach (var pixel in pixels)
        {
            Assert.IsLessThanOrEqualTo(0.002f, Vector4.Distance(new(0.5f, 0.5f, 0.5f, 1), pixel));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    public void ContinuedFilters_IncludeTheirWholeReach(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 128, 96);
        using var reference = new TestPainter(kind, 128, 96);
        var view = new Rect32(0, 0, 128, 96);
        var shape = new Rect32(40, 35, 67, 55);
        var whole = new PictureRecorder();
        whole.FillRect(view, Colors.White);
        var previous = painter.Draw(whole, s_continue);
        LayerOptions[] layers =
        [
            new() { Blur = 8 },
            new() { Filter = new DropShadowFilter(new(28, -10), 5, Colors.Blue) },
            new() { Filter = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.75)) { Input = new BlurFilter(6) { Input = new DropShadowFilter(new(-22, 16), 4, Colors.Green) } } },
        ];
        var part = new PictureRecorder();
        foreach (var layer in layers)
        {
            part.Clear();
            Record(part);
            Record(whole);
            var area = part.Content.GetWrites(Matrix3x2F64.Identity, view);
            var expected = reference.Draw(whole, default);
            var actual = painter.DrawOver(part, s_continue);
            Assert.AreEqual(default(RenderResult), reference.Result);
            Assert.AreEqual(default(RenderResult), painter.Result);
            var outside = 0;
            for (var i = 0; i < expected.Length; i++)
            {
                var (x, y) = (i % view.Width, i / view.Width);
                if (Vector4.Distance(expected[i], previous[i]) > 0.002f)
                {
                    Assert.IsTrue(RedrawRenderingTests.Contains(area, x, y), $"Pixel {x}, {y} outside {area}");
                    if (!shape.Contains(new Point32(x, y)))
                    {
                        outside++;
                    }
                }
                Assert.IsLessThanOrEqualTo(0.002f, Vector4.Distance(expected[i], actual[i]), $"Pixel {x}, {y}");
            }
            Assert.IsGreaterThan(0, outside);
            previous = expected;

            void Record(PictureRecorder recorder)
            {
                using var scope = recorder.Layer(layer with { BlendMode = BlendMode.Difference });
                recorder.FillRect(shape, Colors.Red);
            }
        }
    }

    [TestMethod]
    public void AWorkingTarget_DoesNotRoundUntouchedNeighbors()
    {
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference }))
        {
            recorder.FillRect(new(10, 10, 11, 11), Colors.Red);
        }
        // Compare floating-point colors by value, including the two signs of zero.
        CheckNeighbors<Vector4>(PixelFormat.R32_G32_B32_A32_Float, new(0.123456789f, 100000f, -0f, 1), BlendSpace.Linear);
        CheckNeighbors<(Half, Half, Half, Half)>(PixelFormat.R16_G16_B16_A16_Float, new(0.125f, 2000, -0f, 1), BlendSpace.Linear);

        void CheckNeighbors<T>(PixelFormat format, RgbaFloat old, BlendSpace space) where T : unmanaged, IEquatable<T>
        {
            using var target = new GpuTarget(Width, Height, format: format);
            var options = s_continue with { BlendSpace = space };
            var before = target.Draw<T>(_ => { }, old);
            var after = target.DrawOver<T>(commands => Assert.AreEqual(default(RenderResult), renderer.Render(commands, target.Framebuffer, recorder, options)));
            const int changed = 10 * Width + 10;
            Assert.AreNotEqual(before[changed], after[changed], format.ToString());
            before[changed] = after[changed];
            Assert.IsTrue(before.AsSpan().SequenceEqual(after), format.ToString());
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.B8_G8_R8_A8_UNorm)]
    [DataRow(PixelFormat.B8_G8_R8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.R10_G10_B10_A2_UNorm)]
    [DataRow(PixelFormat.R16_G16_B16_A16_UNorm)]
    public void AWorkingTarget_KeepsEveryUntouchedUnormValue(PixelFormat format)
    {
        // Only the two corners change. The copy between them has every value of a channel, including with 16 bits.
        const int size = 257;
        using var target = new GpuTarget(size, size, hasDepth: true, format: format);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference }))
        {
            recorder.FillRect(new(0, 0, 1, 1), Colors.Red);
        }
        recorder.FillRect(new(size - 1, size - 1, size, size), Colors.White);
        recorder.Draw(recorder.Finish());
        var space = format is PixelFormat.R8_G8_B8_A8_UNorm_SRgb or PixelFormat.B8_G8_R8_A8_UNorm_SRgb ? BlendSpace.Linear : BlendSpace.EncodedSrgb;
        var options = s_continue with { BlendSpace = space };
        if (format == PixelFormat.R16_G16_B16_A16_UNorm)
        {
            CheckRamp(i => (ulong)(ushort)i * 0x0001000100010001UL);
        }
        else
        {
            CheckRamp(i => 0xff000000u | (uint)i);
        }

        void CheckRamp<T>(Func<int, T> make) where T : unmanaged, IEquatable<T>
        {
            var before = Enumerable.Range(0, size * size).Select(make).ToArray();
            GpuTarget.Device.UpdateTexture(target.Framebuffer.ColorTargets[0].Target, before, 0, 0, 0, size, size, 1, 0, 0);
            var after = target.DrawOver<T>(commands => Assert.AreEqual(default(RenderResult), renderer.Render(commands, target.Framebuffer, recorder, options)));
            for (var i = 1; i < before.Length - 1; i++)
            {
                if (!before[i].Equals(after[i]))
                {
                    Assert.Fail($"Pixel {i % size}, {i / size} changed from {before[i]} to {after[i]}.");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void NoWrites_StillReportAnOmittedPicture(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Colors.Red);
        for (var i = 0; i < Picture.MaxDepth; i++)
        {
            recorder.Draw(recorder.Finish());
        }
        recorder.ClearRect(new RectF64(100, 100, 120, 120));
        Assert.IsTrue(recorder.Content.GetWrites(Matrix3x2F64.CreateScale(double.NaN), s_view).IsEmpty);
        painter.Draw(recorder, s_continue);
        Assert.AreEqual(RenderLimitKinds.Nesting, painter.Result.OmittedBy);
    }

    [TestMethod]
    public void ReplayingGpuCommands_ReadsWhatIsThereAtExecution()
    {
        using var target = new GpuTarget(Width, Height, true, PixelFormat.R8_G8_B8_A8_UNorm);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference }))
        {
            recorder.FillRect(s_view, Colors.Red);
        }
        var picture = recorder.Finish();
        var options = s_continue with { BlendSpace = BlendSpace.EncodedSrgb };
        target.Draw<uint>(_ => { }, RgbaFloat.White);
        using var commands = GpuTarget.Device.CreateCommandBuffer();
        commands.Begin();
        Assert.AreEqual(default(RenderResult), renderer.Render(commands, target.Framebuffer, picture, options));
        commands.End();
        renderer.Trim();
        foreach (var color in new uint[] { 0xFFFFFF00, 0xFFFFFFFF })
        {
            GpuTarget.Device.Submit(commands);
            var pixels = target.DrawOver<uint>(_ => { });
            Assert.IsTrue(pixels.All(pixel => pixel == color));
        }
    }

    [TestMethod]
    public void WhenATargetIsDrawnInParts_BackdropsReadTheSameOldPixels()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 64, 32), Colors.Red);
        var target = new WritableBitmap(new(64, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var renderer = new BitmapRenderer();
        renderer.Render(target, recorder);
        var other = new WritableBitmap(target.ToBitmap());
        recorder.Clear();
        recorder.DrawBackdrop(new RectF64(0, 0, 64, 64), new Backdrop { Blur = 4 });
        // Four rows of cells need two parts. Each part can read one more row for the blur.
        var split = new BitmapRenderer(CellLimits.Default with { RowItems = 3 });
        Assert.AreEqual(default(RenderResult), renderer.Render(target, recorder, s_continue));
        Assert.AreEqual(default(RenderResult), split.Render(other, recorder, s_continue));
        CollectionAssert.AreEqual(target.ToBitmap().Pixels.ToArray(), other.ToBitmap().Pixels.ToArray());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ContinuedDrawing_AllocatesNothingAfterWarmup(bool gpu)
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Difference }))
        {
            recorder.FillRect(s_view, Colors.Red);
        }
        recorder.DrawBackdrop(new RectF64(2, 0, 20, Height), new Backdrop { Blur = 3 });
        AddBackdrop(recorder, new(12, 0, 30, Height), 3, isOfLayer: true);
        using (recorder.Layer(new LayerOptions { IsOpenToBackdrops = true, IsCutOnce = true }))
        {
            recorder.FillRect(new(4, 0, 8, Height), Colors.Gold);
            AddBackdrop(recorder, new(5, 0, 20, Height), 2, isOfLayer: true);
        }
        if (gpu)
        {
            using var target = new GpuTarget(Width, Height, true);
            using var rented = RendererPool.Rent(out var renderer);
            target.Draw(_ => { }, RgbaFloat.White);
            Measure(() =>
            {
                var commands = target.Commands;
                commands.Begin();
                var result = renderer.Render(commands, target.Framebuffer, recorder, s_continue);
                commands.End();
                GpuTarget.Device.Submit(commands).Wait();
                return result;
            });
        }
        else
        {
            var target = new WritableBitmap(s_view.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
            var renderer = new BitmapRenderer();
            Measure(() => renderer.Render(target, recorder, s_continue));
            renderer.MaxThreads = 1;
            Measure(() => renderer.Render(target, recorder, s_continue));
        }

        static void Measure(Func<RenderResult> draw)
        {
            for (var i = 0; i < 10; i++)
            {
                Assert.AreEqual(default(RenderResult), draw());
            }
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 4; i++)
            {
                draw();
            }
            Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }

    private static void AddBackdrop(PictureRecorder recorder, RectF64 area, double blur, bool isOfLayer)
    {
        if (!isOfLayer)
        {
            recorder.DrawBackdrop(area, new Backdrop { Blur = blur });
            return;
        }
        using (recorder.Layer(new LayerOptions { BackdropFilter = new BlurFilter(blur) { Edges = ImageTile.Clamp }, BackdropArea = area }))
        {
        }
    }

    // A backdrop replaces what is there. The one of a layer is drawn over it.
    private static Vector4D GetResult(Vector4D backdrop, Vector4D before, bool isOfLayer) => isOfLayer ? backdrop + before * (1 - backdrop.W) : backdrop;

    private static void Check(TestPainter painter, Vector4[] pixels, Func<int, Vector4D> expected, double tolerance = 0)
    {
        Assert.AreEqual(default(RenderResult), painter.Result);
        for (var i = 0; i < pixels.Length; i++)
        {
            var color = expected(i);
            Assert.IsLessThanOrEqualTo(tolerance, Vector4D.GetError(color, pixels[i]), $"Pixel {i % Width}, {i / Width}: {pixels[i]} instead of {color}");
        }
    }
}
