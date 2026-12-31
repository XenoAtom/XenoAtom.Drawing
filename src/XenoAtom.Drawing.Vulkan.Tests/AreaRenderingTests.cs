using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests <see cref="RenderOptions.Area"/>: what is in it has the pixels of a complete frame, and all others stay.</summary>
[TestClass]
[TestCategory("Part6")]
public sealed class AreaRenderingTests
{
    private const int Width = 256;
    private const int Height = 192;

    [TestMethod]
    [DataRow(RandomSceneParts.None, 16, true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.Gradients | RandomSceneParts.Shadows, 16, false, PixelFormat.B8_G8_R8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.LongPaths | RandomSceneParts.Clips, 16, true, PixelFormat.B8_G8_R8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.LongPaths | RandomSceneParts.Gradients | RandomSceneParts.Layers, 12, false, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.Text | RandomSceneParts.Pictures, 16, true, PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(RandomSceneParts.Text | RandomSceneParts.TextLooks | RandomSceneParts.Clips, 16, false, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.Images | RandomSceneParts.Pictures, 16, false, PixelFormat.R10_G10_B10_A2_UNorm)]
    [DataRow(RandomSceneParts.Clips | RandomSceneParts.Shadows, 16, true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.Layers | RandomSceneParts.Seamless | RandomSceneParts.Gradients, 12, false, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.Modes | RandomSceneParts.Gradients, 10, true, PixelFormat.B8_G8_R8_A8_UNorm)]
    [DataRow(RandomSceneParts.Seamless | RandomSceneParts.Modes | RandomSceneParts.Backdrops, 12, false, PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(RandomSceneParts.Filters | RandomSceneParts.Gradients | RandomSceneParts.Clips, 10, true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.Filters | RandomSceneParts.Text | RandomSceneParts.Images, 10, false, PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(RandomSceneParts.Backdrops | RandomSceneParts.Pictures | RandomSceneParts.Text, 12, true, PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(RandomSceneParts.Backdrops | RandomSceneParts.Filters | RandomSceneParts.Layers, 12, false, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.Backdrops | RandomSceneParts.Filters | RandomSceneParts.Modes | RandomSceneParts.Clips, 12, true, PixelFormat.B8_G8_R8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.All, 12, true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.All, 12, false, PixelFormat.R8_G8_B8_A8_UNorm)]
    public void Area_IsAsInACompleteFrame(RandomSceneParts parts, int count, bool hasDepth, PixelFormat format) => CheckScenes(parts, count, hasDepth, format, null);

    [TestMethod]
    [DataRow(RandomSceneParts.Gradients | RandomSceneParts.Images | RandomSceneParts.Layers, 16, true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.Gradients | RandomSceneParts.Images | RandomSceneParts.Layers | RandomSceneParts.Clips, 16, false, PixelFormat.R8_G8_B8_A8_UNorm)]
    public void LargeAreas_AreAsInACompleteFrame(RandomSceneParts parts, int count, bool hasDepth, PixelFormat format)
    {
        // Each rectangle of whole pixels that is blended has the pipeline for large areas, whose draw call is another one.
        Assert.IsGreaterThan(200, CheckScenes(parts, count, hasDepth, format, minAreaPixels: 1));
    }

    [TestMethod]
    [DataRow(RandomSceneParts.Gradients | RandomSceneParts.Images | RandomSceneParts.Clips, 16, true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, 1L)]
    [DataRow(RandomSceneParts.Gradients | RandomSceneParts.Images | RandomSceneParts.Clips, 16, false, PixelFormat.R8_G8_B8_A8_UNorm, 1000L)]
    [DataRow(RandomSceneParts.All, 12, true, PixelFormat.R8_G8_B8_A8_UNorm, 1L)]
    public void RareShapes_AreAsInACompleteFrame(RandomSceneParts parts, int count, bool hasDepth, PixelFormat format, long minCommonPixels)
        => CheckScenes(parts, count, hasDepth, format, null, minCommonPixels);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LargeAreaThatIsCutBelowTheLimit_KeepsItsPipeline(bool hasDepth)
    {
        // The pixels alone do not show it, because two shaders can give the same colors on one GPU and not on another one.
        using var target = new GpuTarget(Width, Height, hasDepth, PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer);
        (renderer.MinAreaPixels, renderer.WaitsForAreas) = (100 * 100, true);
        var gradient = new LinearGradient(new(0, 0), new(Width, Height), Colors.Red.WithAlpha(0.5f), Colors.Blue.WithAlpha(0.3f));
        var image = Bitmap.Create(new(20, 15), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => new Random(1).NextBytes(pixels));
        PixelArea small = new Rect32(60, 50, 80, 58);

        Check(1, small, recorder => recorder.FillRect(new(10, 10, 200, 150), gradient));
        Check(0, small, recorder => recorder.FillRect(new(10, 10, 200, 150), Colors.Teal.WithAlpha(0.5f)));
        Check(1, small, recorder => recorder.DrawImage(image, new(20, 5, 220, 170), new() { Opacity = 0.5f }));
        Check(1, small, recorder => recorder.FillRoundedRect(new(new RectF64(10.5, 10.5, 200.5, 150.5), 12), gradient));
        Check(2, small, recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Opacity = 0.7f });
            recorder.FillRect(new(10, 10, 200, 150), gradient);
            recorder.FillRect(new(30, 20, 190, 160), Colors.Gold.WithAlpha(0.4f));
        });
        Check(1, small, recorder =>
        {
            // The clip leaves enough pixels of the first one, and too few of the second one.
            using var clip = recorder.Clip(new RectF64(0, 0, 150, 120));
            recorder.FillRect(new(-50, -50, 500, 500), gradient);
            recorder.FillRect(new(55, 45, 500, 500), gradient);
        });

        // In the corner, only the edge can be seen.
        Check(1, new Rect32(10, 10, 12, 12), recorder => recorder.FillRoundedRect(new(new RectF64(10.5, 10.5, 200.5, 150.5), 12), gradient), expectedInPart: 0);

        void Check(int expected, PixelArea area, Action<PictureRecorder> draw, int? expectedInPart = null)
        {
            var recorder = new PictureRecorder();
            draw(recorder);
            var options = new RenderOptions { Background = Colors.White };
            var complete = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
            Assert.AreEqual(expected, LargeAreaTests.CountAreas(renderer, isInPage: null));
            var part = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options with { Area = area }));
            Assert.AreEqual(expectedInPart ?? expected, LargeAreaTests.CountAreas(renderer, isInPage: null));
            for (var i = 0; i < part.Length; i++)
            {
                if (RedrawRenderingTests.Contains(area, i % Width, i / Width))
                {
                    Assert.AreEqual(complete[i], part[i], $"Pixel {i % Width}, {i / Width}");
                }
            }
        }
    }

    [TestMethod]
    public void ClippedCornersAndShadows_KeepTheirBytesOnAPartialRedraw()
    {
        using var target = new GpuTarget(Width, Height, format: PixelFormat.B8_G8_R8_A8_UNorm);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var recorder = new PictureRecorder();
        var box = new RoundedRectF64(new RectF64(25, 16, 170, 109), 28);
        recorder.DrawShadow(box, new Shadow { Color = Color.FromEncodedSrgb(0.25, 0.8871907, 0.77), Blur = 6.25 });
        using (recorder.Clip(box))
        {
            recorder.FillRoundedRect(box, Colors.Teal, Matrix3x2F64.CreateRotation(0.3, new(80, 60)));
        }
        // The first sample of (13, 14) is at (3, 4) from the center, exactly on the circle.
        using (recorder.Clip(new RoundedRectF64(new RectF64(5.84375, 5.03125, 15.84375, 15.03125), 5)))
        {
            recorder.FillEllipse(new(13.1, 10, 21.1, 18), Colors.Red);
        }
        var options = new RenderOptions { BlendSpace = BlendSpace.EncodedSrgb, Background = Color.FromSrgb(142, 183, 179) };
        var whole = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
        var area = new Rect32(9, 5, 151, 114);
        var part = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options with { Area = area, SubpixelOrder = SubpixelOrder.Rgb }));
        for (var y = area.Top; y < area.Bottom; y++)
        {
            for (var x = area.Left; x < area.Right; x++)
            {
                Assert.AreEqual(whole[y * Width + x], part[y * Width + x], $"At {x}, {y}");
            }
        }
    }

    // Returns how many large areas the frames of a part had.
    private static int CheckScenes(RandomSceneParts parts, int count, bool hasDepth, PixelFormat format, long? minAreaPixels, long? minCommonPixels = null)
    {
        using var target = new GpuTarget(Width, Height, hasDepth, format);
        using var rentedComplete = RendererPool.Rent(out var complete);
        using var rented = RendererPool.Rent(out var renderer);
        var largeAreas = 0;
        if (minAreaPixels is { } pixels)
        {
            (complete.MinAreaPixels, complete.WaitsForAreas, renderer.MinAreaPixels, renderer.WaitsForAreas) = (pixels, true, pixels, true);
        }
        (complete.MinCommonPixels, renderer.MinCommonPixels) = (minCommonPixels, minCommonPixels);
        using var rentedOther = RendererPool.Rent(out var other);
        var (random, size, recorder, oldRecorder) = (new Random(1), new Size32(Width, Height), new PictureRecorder(), new PictureRecorder());
        new RandomScene(1000, size, 40, RandomSceneParts.Gradients).Record(oldRecorder);
        RenderOptions oldOptions = new() { Background = Colors.Fuchsia };
        var old = target.Draw<uint>(commands => other.Render(commands, target.Framebuffer, oldRecorder, oldOptions));
        for (var seed = 0; seed < 12; seed++)
        {
            var scene = new RandomScene(seed, size, count, parts);
            var options = RedrawRenderingTests.GetOptions(seed);
            for (var frame = 0; frame < 8; frame++)
            {
                if (frame % 2 != 0)
                {
                    scene.Change();
                }
                recorder.Clear();
                scene.Record(recorder);
                var area = CreateArea(random);
                var result = default(RenderResult);
                var expected = target.Draw<uint>(commands => result = complete.Render(commands, target.Framebuffer, recorder, options));
                Assert.AreEqual(default, result); // A limit that only the complete frame reaches would make the pixels different
                var actual = target.Draw<uint>(commands =>
                {
                    other.Render(commands, target.Framebuffer, oldRecorder, oldOptions);
                    renderer.Render(commands, target.Framebuffer, recorder, options with { Area = area });
                });
                Check(expected, old, actual, area, $"Scene {seed}, frame {frame}, area {area}");
                largeAreas += LargeAreaTests.CountAreas(renderer, isInPage: null);
            }
        }
        return largeAreas;
    }

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight)]
    [DataRow(BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque)]
    [DataRow(BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear)]
    public void WithoutAGpu_AreaIsAsInACompleteFrame(BitmapFormat format, BitmapAlpha alpha)
    {
        var (random, size, recorder, oldRecorder) = (new Random(3), new Size32(Width, Height), new PictureRecorder(), new PictureRecorder());
        new RandomScene(1000, size, 40, RandomSceneParts.Gradients).Record(oldRecorder);
        var (complete, renderer, stride) = (new BitmapRenderer(), new BitmapRenderer(), Width * format.BytesPerPixel);
        var (old, expected, actual) = (new byte[stride * Height], new byte[stride * Height], new byte[stride * Height]);
        complete.Render(new BitmapSpan(size, format, alpha, old, stride), oldRecorder, new() { Background = Colors.Fuchsia });
        for (var seed = 0; seed < 24; seed++)
        {
            var scene = new RandomScene(seed, size, 16, RandomSceneParts.All);
            var options = RedrawRenderingTests.GetOptions(seed);
            for (var frame = 0; frame < 4; frame++)
            {
                recorder.Clear();
                scene.Record(recorder);
                var area = CreateArea(random);
                old.CopyTo(actual, 0);
                Assert.AreEqual(default, complete.Render(new BitmapSpan(size, format, alpha, expected, stride), recorder, options));
                renderer.Render(new BitmapSpan(size, format, alpha, actual, stride), recorder, options with { Area = area });
                for (var i = 0; i < actual.Length; i++)
                {
                    var (x, y) = (i % stride / format.BytesPerPixel, i / stride);
                    var isInArea = RedrawRenderingTests.Contains(area, x, y);
                    if (actual[i] != (isInArea ? expected[i] : old[i]))
                    {
                        Assert.Fail($"Scene {seed}, frame {frame}, area {area}, pixel {x}, {y}, in the area: {isInArea}: {actual[i]} and not {(isInArea ? expected[i] : old[i])}");
                    }
                }
                scene.Change();
            }
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float)]
    public void Area_IsAsInACompleteFrame_WithNumbersOfAnyKind(PixelFormat format)
    {
        // These have more digits than a color needs, so they show each number that is rounded in another way. The complete frame is drawn twice, and has the
        // coverage of its paths from the atlas. The part is the first frame of its renderer with this scene, and computes the coverage from the edges.
        using var target = new GpuTarget(Width, Height, format: format);
        using var rentedComplete = RendererPool.Rent(out var complete);
        using var rented = RendererPool.Rent(out var renderer);
        var (random, size, recorder) = (new Random(2), new Size32(Width, Height), new PictureRecorder());
        var ground = new RgbaFloat(0.125f, 0.25f, 0.5f, 0.75f);
        var (count, tilesInAtlas, largest, text) = (0, 0, 0f, "");
        for (var seed = 0; seed < 12; seed++)
        {
            new RandomScene(seed, size, 12, RandomSceneParts.All).Record(recorder);
            var options = RedrawRenderingTests.GetOptions(seed);
            Draw(complete, options);
            var expected = Draw(complete, options);
            tilesInAtlas += complete.AtlasCount;
            var area = CreateArea(random);
            var actual = Draw(renderer, options with { Area = area });
            for (var i = 0; i < actual.Length; i++)
            {
                var isInArea = RedrawRenderingTests.Contains(area, i % Width, i / Width);
                var pixel = isInArea ? expected[i] : ground.ToVector4();
                if (pixel != actual[i])
                {
                    count++;
                    var error = Vector4.Abs(pixel - actual[i]);
                    if (Math.Max(Math.Max(error.X, error.Y), Math.Max(error.Z, error.W)) is var most && !(most <= largest))
                    {
                        (largest, text) = (most, $"scene {seed}, pixel {i % Width}, {i / Width}, in the area: {isInArea}, area {area}: {actual[i]} and not {pixel}");
                    }
                }
            }
            recorder.Clear();
        }
        Assert.IsGreaterThan(100, tilesInAtlas);
        Assert.AreEqual(0, count, $"{count} pixels differ, by up to {largest}: {text}");

        Vector4[] Draw(VulkanRenderer renderer, RenderOptions options) => format == PixelFormat.R32_G32_B32_A32_Float
            ? target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, options), ground)
            : [.. target.Draw<(Half X, Half Y, Half Z, Half W)>(commands => renderer.Render(commands, target.Framebuffer, recorder, options), ground)
                .Select(pixel => new Vector4((float)pixel.X, (float)pixel.Y, (float)pixel.Z, (float)pixel.W))];
    }

    [TestMethod]
    [DataRow(false, 0.0, true)]
    [DataRow(true, 0.0, false)]
    [DataRow(true, 6.0, true)]
    public void AreaThatTouchesABackdrop_OnlyChangesItsOwnPixels(bool isInLayer, double blurOfLayer, bool hasDepth)
    {
        // Something beside the area has changed. The blur in the area reads its new pixels, but the target keeps the old ones there. In a layer, the
        // backdrop reads the texture of this layer, and the picture is drawn into the target without a texture between them.
        using var target = new GpuTarget(Width, Height, hasDepth, PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer);
        var (before, after) = (Record(60, Colors.Red), Record(65, Colors.Blue));
        RenderOptions options = new() { Background = Colors.White };
        PixelArea area = new Rect32(110, 70, 130, 90);
        var drawn = BackdropArea.GetAreaToDraw(after.Content, Matrix3x2F64.Identity, area, new(0, 0, Width, Height));
        var expected = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, after, options));
        var old = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, before, options));
        var actual = target.DrawOver<uint>(commands => renderer.Render(commands, target.Framebuffer, after, options with { Area = area }));
        var (inArea, around) = (0, 0);
        for (var i = 0; i < expected.Length; i++)
        {
            var isInArea = RedrawRenderingTests.Contains(area, i % Width, i / Width);
            inArea += isInArea && expected[i] != old[i] ? 1 : 0;
            around += !isInArea && RedrawRenderingTests.Contains(drawn, i % Width, i / Width) && expected[i] != old[i] ? 1 : 0;
        }
        Assert.IsGreaterThan(100, inArea);
        Assert.IsGreaterThan(1000, around);
        Check(expected, old, actual, area, $"Drawn {drawn}");

        Picture Record(double left, Color color)
        {
            var recorder = new PictureRecorder();
            using (isInLayer ? recorder.Layer(new LayerOptions { Blur = blurOfLayer, Opacity = 0.9f }) : default)
            {
                recorder.FillRect(new(left, 20, left + 40, 170), color);
                recorder.DrawBackdrop(new RectF64(50, 40, 200, 150), new Backdrop { Blur = 10 });
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    public void SeamlessLayer_KeepsItsSamplesAcrossPages()
    {
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer, minAtlasCapacity: AtlasStore.MaxCapacity);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { IsSeamless = true }))
        {
            recorder.FillRect(new(10, 10, 40.5, 80), Colors.Teal);
            for (var i = 0; i < 5; i++)
            {
                using var layer = recorder.Layer(0.5f);
                recorder.FillRect(new(100, 10, 250, 180), Colors.Red);
                recorder.FillRect(new(110, 30, 240, 160), Colors.Blue);
            }
            recorder.FillRect(new(40.5, 10, 90, 80), Colors.Teal);
        }

        RenderOptions options = new() { Background = Colors.White };
        PixelArea area = new Rect32(35, 20, 45, 70);
        var expected = DrawTwice(target, renderer, recorder, options);
        var actual = DrawTwice(target, renderer, recorder, options with { Area = area });
        Check(expected, new uint[expected.Length], actual, area, "A fifth page beside the area");
    }

    [TestMethod]
    public void SeamlessLayer_MovingAModeChangesTheSharedEdge()
    {
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer, minAtlasCapacity: AtlasStore.MaxCapacity);
        var history = new RedrawHistory();
        var recorder = new PictureRecorder();
        RenderOptions options = new() { Background = Colors.White };
        var before = Draw(300);
        history.GetArea(new(Width, Height), 0);
        history.EndFrame(default);
        var after = Draw(200);
        var area = history.GetArea(new(Width, Height), 1);
        Check(after, before, after, area, $"The mode now separates two shapes, area {area}");

        uint[] Draw(int left)
        {
            recorder.Clear();
            using (recorder.Layer(new LayerOptions { IsSeamless = true }))
            {
                recorder.FillRect(new(10, 10, 40.5, 80), Colors.Teal);
                using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
                {
                    recorder.FillRect(new(left, 150, left + 40, 180), Colors.Red);
                }
                recorder.FillRect(new(40.5, 10, 90, 80), Colors.Teal);
            }
            history.Update(recorder, options);
            return DrawTwice(target, renderer, recorder, options);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SkewedShadow_IsTheSameInAnArea(bool nested)
    {
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer, minAtlasCapacity: AtlasStore.MaxCapacity);
        var recorder = new PictureRecorder();
        recorder.DrawShadow(new RectF64(0, 0, 20, 2), new Shadow { Color = Colors.Black, Blur = 0.02 }, new Matrix3x2F64(1, 0, 50, 1, 100, 50.4));
        if (nested)
        {
            var picture = recorder.Finish();
            recorder.Clear();
            recorder.Draw(picture);
        }

        RenderOptions options = new() { Background = Colors.White };
        PixelArea area = new Rect32(92, 50, 108, 51);
        var expected = DrawTwice(target, renderer, recorder, options);
        var actual = DrawTwice(target, renderer, recorder, options with { Area = area });
        Check(expected, new uint[expected.Length], actual, area, "The blur in a pixel of a skewed shadow");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EarlierLayers_DoNotMoveASharedEdge(bool nested)
    {
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer, minAtlasCapacity: AtlasStore.MaxCapacity);
        var recorder = new PictureRecorder();
        using (nested ? recorder.Layer(new LayerOptions { IsSeamless = true }) : default)
        using (nested ? recorder.Layer(0.75f) : default)
        {
            Record();
        }
        RenderOptions options = new() { Background = Colors.White };
        PixelArea area = new Rect32(35, 20, 45, 70);
        var expected = DrawTwice(target, renderer, recorder, options);
        var actual = DrawTwice(target, renderer, recorder, options with { Area = area });
        Check(expected, new uint[expected.Length], actual, area, "Earlier layers beside the area");

        void Record()
        {
            using (recorder.Layer(0.5f))
            {
                for (var i = 0; i < 4; i++)
                {
                    AddInner();
                }
            }
            using (recorder.Layer(new LayerOptions { IsSeamless = true }))
            {
                recorder.FillRect(new(10, 10, 40.5, 80), Colors.Teal);
                AddInner();
                recorder.FillRect(new(40.5, 10, 90, 80), Colors.Teal);
            }
        }

        void AddInner()
        {
            using var layer = recorder.Layer(0.5f);
            recorder.FillRect(new(100, 10, 250, 180), Colors.Red);
            recorder.FillRect(new(110, 30, 240, 160), Colors.Blue);
        }
    }

    [TestMethod]
    public void SkewedShadow_IsTheSameInAWiderLayer()
    {
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer, minAtlasCapacity: AtlasStore.MaxCapacity);
        var history = new RedrawHistory();
        var recorder = new PictureRecorder();
        RenderOptions options = new() { Background = Colors.White };
        var before = Draw(false);
        history.GetArea(new(Width, Height), 0);
        history.EndFrame(default);
        var after = Draw(true);
        var area = history.GetArea(new(Width, Height), 1);
        Check(after, before, after, area, $"The layer extends to the left, area {area}");
        PixelArea part = new Rect32(92, 50, 108, 51);
        var actual = DrawTwice(target, renderer, recorder, options with { Area = part });
        Check(after, new uint[after.Length], actual, part, "In the layer");

        uint[] Draw(bool wider)
        {
            recorder.Clear();
            using (recorder.Layer(0.75f))
            {
                recorder.DrawShadow(new RectF64(0, 0, 20, 2), new Shadow { Color = Colors.Black, Blur = 0.02 }, new Matrix3x2F64(1, 0, 50, 1, 100, 50.4));
                recorder.FillRect(new(100, 100, 110, 110), Colors.Teal);
                if (wider)
                {
                    recorder.FillRect(new(20, 100, 30, 110), Colors.Red);
                }
            }
            history.Update(recorder, options);
            return DrawTwice(target, renderer, recorder, options);
        }
    }

    [TestMethod]
    public void SkewedShadow_BlendedDirectlyIsTheSameInAnArea()
    {
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer, minAtlasCapacity: AtlasStore.MaxCapacity);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOver }))
        {
            recorder.DrawShadow(new RectF64(0, 0, 20, 2), new Shadow { Color = Colors.Black, Blur = 0.02 }, new Matrix3x2F64(1, 0, 50, 1, 100, 50.4));
        }
        RenderOptions options = new() { Background = Colors.White };
        PixelArea area = new Rect32(92, 50, 108, 51);
        var expected = DrawTwice(target, renderer, recorder, options);
        var actual = DrawTwice(target, renderer, recorder, options with { Area = area });
        Check(expected, new uint[expected.Length], actual, area, "A shadow mixed with a mode without its own page");
    }

    [TestMethod]
    public void BackdropInAClippedPicture_ReadsPastTheClip()
    {
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer, minAtlasCapacity: AtlasStore.MaxCapacity);
        var recorder = new PictureRecorder();
        recorder.DrawBackdrop(new RectF64(40, 30, 180, 160), new Backdrop { Blur = 20 });
        var picture = recorder.Finish();

        // The clip hides the left half of the glass, not the red below it.
        recorder.FillRect(new(0, 0, 100, Height), Colors.Red);
        using (recorder.Clip(new RectF64(100, 30, 180, 160)))
        {
            recorder.Draw(picture);
        }
        RenderOptions options = new() { Background = Colors.White };
        PixelArea area = new Rect32(100, 90, 110, 100);
        var expected = DrawTwice(target, renderer, recorder, options);
        var actual = DrawTwice(target, renderer, recorder, options with { Area = area });
        Check(expected, new uint[expected.Length], actual, area, "A blur reads the red through the left edge of the clip");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SeamlessLayer_KnowsTheModesBesideTheArea(bool isBackdrop)
    {
        // The two triangles have a common side. After a mode anywhere in the layer, the second one does not know the samples of the first one any more.
        // The area does not touch the mode, but its pixels must still be the ones of the complete frame.
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer);
        RenderOptions options = new() { Background = Colors.White };
        PixelArea area = new Rect32(40, 30, 80, 70);
        var expected = Draw(Record(hasMode: true), PixelArea.Everything);
        var withoutMode = Draw(Record(hasMode: false), PixelArea.Everything);
        var actual = Draw(Record(hasMode: true), area);
        Assert.IsGreaterThan(10, Enumerable.Range(0, expected.Length).Count(i => RedrawRenderingTests.Contains(area, i % Width, i / Width) && expected[i] != withoutMode[i]));
        Check(expected, new uint[expected.Length], actual, area, $"Backdrop: {isBackdrop}");

        uint[] Draw(Picture picture, PixelArea area) => target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, picture, options with { Area = area }));

        Picture Record(bool hasMode)
        {
            var recorder = new PictureRecorder();
            using (recorder.Layer(new LayerOptions { IsSeamless = true }))
            {
                recorder.FillRect(new(190, 140, 250, 185), Colors.Gold);
                recorder.Fill(new PathBuilder().MoveTo(new(20, 20)).LineTo(new(100, 90)).LineTo(new(20, 90)).Close().Build(), Colors.Teal);
                if (hasMode && isBackdrop)
                {
                    recorder.DrawBackdrop(new RectF64(200, 150, 240, 180), new Backdrop { ColorMatrix = ColorMatrix.CreateSaturation(0) });
                }
                else if (hasMode)
                {
                    using var mode = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply });
                    recorder.FillRect(new(200, 150, 240, 180), Colors.Red);
                }
                recorder.Fill(new PathBuilder().MoveTo(new(20, 20)).LineTo(new(100, 20)).LineTo(new(100, 90)).Close().Build(), Colors.Teal);
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.B8_G8_R8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.R10_G10_B10_A2_UNorm)]
    public void Background_IsTheOneOfACompleteFrame(PixelFormat format)
    {
        // The clear of a pass and a shape can round a color in another way.
        using var target = new GpuTarget(Width, Height, hasDepth: true, format);
        using var rented = RendererPool.Rent(out var renderer);
        var (random, empty) = (new Random(3), new PictureRecorder());
        PixelArea area = new Rect32(10, 10, 200, 100);
        for (var i = 0; i < 64; i++)
        {
            var color = Color.FromLinear(random.NextSingle(), random.NextSingle(), random.NextSingle(), i % 4 == 0 ? random.NextSingle() : 1);
            RenderOptions options = new() { Background = i == 8 ? default(Color) : color, BlendSpace = (BlendSpace)(i & 1), IsPrecise = i % 8 >= 6 };
            var expected = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, empty, options), RgbaFloat.Red);
            var actual = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, empty, options with { Area = area }), RgbaFloat.Red);
            Assert.AreEqual(expected[0], actual[50 * Width + 50], $"{color}, {options.BlendSpace}, precise: {options.IsPrecise}: {actual[50 * Width + 50]:X8} and not {expected[0]:X8}");
            Assert.AreNotEqual(expected[0], actual[0]);
            Assert.AreEqual(actual[0], actual[50 * Width + 9]);
        }
    }

    [TestMethod]
    public void EmptyArea_ChangesNothing()
    {
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Colors.White);
        foreach (var area in (PixelArea[])[PixelArea.Empty, new Rect32(Width, 0, Width + 10, 10), new Rect32(-10, -10, 0, 0), new Rect32(int.MinValue, 0, 0, int.MaxValue)])
        {
            foreach (var isPrecise in (bool[])[false, true])
            {
                var pixels = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, new() { Background = Colors.White, Area = area, IsPrecise = isPrecise }), RgbaFloat.Black);
                Assert.IsFalse(pixels.AsSpan().ContainsAnyExcept(0xFF000000u), $"{area}");
            }
        }
    }

    [TestMethod]
    public void AreaWithoutABackground_IsRefused()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Colors.White);
        var pixels = target.Draw(commands =>
        {
            foreach (var area in (PixelArea[])[PixelArea.Empty, new Rect32(0, 0, 10, 10), new Rect32(0, 0, Width, Height)])
            {
                var exception = Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, target.Framebuffer, recorder, new() { Area = area }));
                Assert.AreEqual("options", exception.ParamName);
            }
        });
        Assert.AreEqual(default, pixels[0]);
    }

    [TestMethod]
    public void WholeTargetAsAnArea_IsACompleteFrame()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        new RandomScene(1, new(Width, Height), 20, RandomSceneParts.All).Record(recorder);
        RenderOptions options = new() { Background = Colors.Gold };
        var expected = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
        foreach (var area in (PixelArea[])[new Rect32(0, 0, Width, Height), new Rect32(-5, -10, 10000, int.MaxValue), PixelArea.Everything])
        {
            Assert.IsTrue(expected.AsSpan().SequenceEqual(target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options with { Area = area }))), $"{area}");
        }
    }

    [TestMethod]
    [DataRow(10, false)]
    [DataRow(10, true)]
    [DataRow(200, false)]
    public void AfterAnArea_TheWholeTargetIsThereAgain(int size, bool isPrecise)
    {
        // The pass of a small area does not have the other pixels. What the program does next must reach them.
        using var target = new GpuTarget(Width, Height, hasDepth: true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Colors.White);
        var pixels = target.Draw<uint>(commands =>
        {
            renderer.Render(commands, target.Framebuffer, recorder, new() { Background = Colors.White, Area = new Rect32(20, 20, 20 + size, 20 + size), IsPrecise = isPrecise });
            commands.ClearColorTarget(0, RgbaFloat.Red);
        });
        Assert.IsFalse(pixels.AsSpan().ContainsAnyExcept(0xFF0000FFu));
    }

    [TestMethod]
    public void SmallTextWithoutPlaceInTheAtlas_StaysAsItWas()
    {
        // In a complete frame, text without an image is gray for once. In an area, this would stay beside letters with colors.
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rentedComplete = RendererPool.Rent(out var complete);
        using var rented = RendererPool.Rent(out var renderer, minEdgeCapacity: 1 << 10, minAtlasCapacity: 1 << 9);
        RenderOptions options = new() { Background = Colors.White, SubpixelOrder = SubpixelOrder.Rgb };
        var (recorder, random) = (new PictureRecorder(), new Random(4));
        for (var i = 0; i < 40; i++)
        {
            recorder.Clear();
            for (var j = 0; j < 6; j++)
            {
                recorder.DrawGlyphs(GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Hamburgefonstiv ABCDEFGH", 9 + i % 13 + j * 0.37), Colors.Black, Matrix3x2F64.CreateTranslation(5, 25 + j * 30));
            }
            var expected = target.Draw<uint>(commands => complete.Render(commands, target.Framebuffer, recorder, options));
            var area = i % 10 == 0 ? new Rect32(0, 0, Width, Height) : CreateArea(random);
            var actual = target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options with { Area = area }), RgbaFloat.Black);
            for (var pixel = 0; pixel < actual.Length; pixel++)
            {
                var isInArea = RedrawRenderingTests.Contains(area, pixel % Width, pixel / Width);
                Assert.AreEqual(isInArea ? expected[pixel] : 0xFF000000, actual[pixel], $"Frame {i}, pixel {pixel % Width}, {pixel / Width}, area {area}");
            }
        }
    }

    [TestMethod]
    public void ManyFramesOfAnArea_KeepTheirMemoryAndTheOtherTiles()
    {
        // A chart whose shapes are new in each frame, but not larger, beside a page that does not change. The target is never drawn completely again.
        using var target = new GpuTarget(Width, Height, hasDepth: true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var renderer = new VulkanRenderer(GpuTarget.Device, minEdgeCapacity: 1 << 17, minAtlasCapacity: 1 << 10);
        var (recorder, random) = (new PictureRecorder(), new Random(5));
        var page = Enumerable.Range(0, 60).Select(i => CreatePath(random, new(20 + i * 37 % 100, 10 + i * 53 % 170), 15)).ToArray();
        var text = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Hamburgefonstiv", 14);
        RenderOptions options = new() { Background = Colors.White, SubpixelOrder = SubpixelOrder.Rgb };
        PixelArea area = new Rect32(150, 0, 250, 180);
        Draw(0, PixelArea.Everything);
        Draw(0, PixelArea.Everything);
        var (allocated, maxCapacity, maxTaken, maxTiles) = (0L, 0, 0, 0);
        using (new ReuseTests.BusyThreadPool())
        {
            // This thread does all the work now. With many more shapes than later, its lists get larger than the chart ever needs.
            DrawFrames(1, 10, otherCount: 800);
            DrawFrames(10, 100);
        }
        DrawFrames(100, 1500);
        (allocated, maxCapacity, maxTaken, maxTiles) = (0, 0, 0, 0);
        DrawFrames(1500, 3001);
        GpuDevice.CheckMessages();
        Console.WriteLine($"{allocated} bytes allocated, at most {maxCapacity} edges, {maxTaken} slots of the atlas and tiles of {maxTiles} shapes");
        Assert.AreEqual(0, allocated);
        Assert.IsLessThanOrEqualTo(1 << 18, maxCapacity);
        Assert.IsLessThan(20_000, maxTaken);
        Assert.IsLessThan(6_000, maxTiles);

        // The paths of the page are still there: a complete frame only needs new edges for the chart, as the area does, and for the text of the page. The
        // images of small glyphs are in the atlas and nowhere else, and it was replaced.
        Draw(3000, area);
        var edges = renderer.NewEdgeCount;
        using (var textRenderer = new VulkanRenderer(GpuTarget.Device))
        {
            var textRecorder = new PictureRecorder();
            textRecorder.DrawGlyphs(text, Colors.Black, Matrix3x2F64.CreateTranslation(10, 100));
            target.Draw<uint>(commands => textRenderer.Render(commands, target.Framebuffer, textRecorder, options));
            edges += textRenderer.NewEdgeCount;
        }
        Draw(3000, PixelArea.Everything);
        Assert.IsLessThanOrEqualTo(edges, renderer.NewEdgeCount);

        void DrawFrames(int start, int end, int otherCount = 0)
        {
            for (var frame = start; frame < end; frame++)
            {
                allocated += Draw(frame, area, otherCount);
                (maxCapacity, maxTaken, maxTiles) = (Math.Max(maxCapacity, renderer.EdgeCapacity), Math.Max(maxTaken, renderer.AtlasTaken), Math.Max(maxTiles, renderer.TileCount));
            }
        }

        long Draw(int frame, PixelArea area, int otherCount = 0)
        {
            recorder.Clear();
            foreach (var path in page)
            {
                recorder.Fill(path, Colors.Teal);
            }
            recorder.DrawGlyphs(text, Colors.Black, Matrix3x2F64.CreateTranslation(10, 100));
            var step = frame % 500;
            for (var i = 0; i < 4; i++)
            {
                recorder.Fill(CreatePath(new(i), new(200, 40 + i * 30 + step % 10), 30), Colors.Gold);
                recorder.StrokeLine(new(160, 20 + i * 30 + step * 0.01), new(240, 40 + i * 30), new Stroke(2), Colors.Red);
            }
            for (var i = 0; i < otherCount; i++)
            {
                recorder.Fill(CreatePath(random, new(200, 90), 40), Colors.Silver);
            }
            recorder.DrawGlyphs(text, Colors.Black, Matrix3x2F64.CreateScale(0.5 + step * 0.001) * Matrix3x2F64.CreateTranslation(160, 100));
            var commands = target.Commands;
            commands.Begin(CommandBufferBeginFlags.OneTime);
            var start = GC.GetAllocatedBytesForCurrentThread();
            renderer.Render(commands, target.Framebuffer, recorder, options with { Area = area });
            var result = GC.GetAllocatedBytesForCurrentThread() - start;
            commands.End();
            GpuTarget.Device.Submit(commands).Wait();
            return result;
        }
    }

    private static uint[] DrawTwice(GpuTarget target, VulkanRenderer renderer, PictureRecorder recorder, RenderOptions options)
    {
        target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
        return target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
    }

    // Some rectangles, small and large ones. Some reach beyond the target.
    private static PixelArea CreateArea(Random random)
    {
        var area = PixelArea.Empty;
        for (var i = random.Next(1, 7); i > 0; i--)
        {
            var size = random.Next(3) == 0 ? 120 : 30;
            area = area.Union(Rect32.FromSize(random.Next(-10, Width), random.Next(-10, Height), random.Next(1, size), random.Next(1, size)));
        }
        return area;
    }

    private static GeometryPath CreatePath(Random random, PointF64 center, double size)
    {
        var path = new PathBuilder().MoveTo(Next());
        for (var i = 0; i < 4; i++)
        {
            path.CubicTo(Next(), Next(), Next());
        }
        return path.Close().Build();

        PointF64 Next() => new(center.X + (random.NextDouble() * 2 - 1) * size, center.Y + (random.NextDouble() * 2 - 1) * size);
    }

    private static void Check(uint[] expected, uint[] old, uint[] actual, PixelArea area, string message)
    {
        for (var i = 0; i < actual.Length; i++)
        {
            var isInArea = RedrawRenderingTests.Contains(area, i % Width, i / Width);
            if (actual[i] != (isInArea ? expected[i] : old[i]))
            {
                var count = Enumerable.Range(0, actual.Length).Count(i => actual[i] != (RedrawRenderingTests.Contains(area, i % Width, i / Width) ? expected[i] : old[i]));
                Assert.Fail($"{message}, pixel {i % Width}, {i / Width}, in the area: {isInArea}: {actual[i]:X8} and not {(isInArea ? expected[i] : old[i]):X8}. {count} pixels are wrong.");
            }
        }
    }
}
