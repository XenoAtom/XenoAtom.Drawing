using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests;
using XenoAtom.Drawing.Tests.Colors;

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>Draws pictures as images with the GPU: which ones are drawn, when, and with which commands.</summary>
[TestClass]
[TestCategory("Part2")]
internal sealed class PictureImageRenderingTests
{
    private const int Width = 160;
    private const int Height = 120;

    // The same shapes at another place of a texture can differ in the last bits of a half.
    private const float Tolerance = 0.004f;

    private static readonly RectF64 s_all = new(0, 0, Width, Height);

    private static GraphicsDevice Device => GpuDevice.Instance;

    [TestMethod]
    [DataRow(RandomSceneParts.Gradients | RandomSceneParts.Images | RandomSceneParts.Shadows | RandomSceneParts.Clips | RandomSceneParts.Pictures)]
    [DataRow(RandomSceneParts.Layers | RandomSceneParts.Filters | RandomSceneParts.Backdrops | RandomSceneParts.Clips)]
    [DataRow(RandomSceneParts.All)]
    public void Image_IsTheSameAsABitmapOfItsPicture(RandomSceneParts parts)
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var rented = RendererPool.Rent(out var renderer);
        var images = new List<ImageSource>(); // If the GC took them, their texture could go, and then what is left on it is drawn again
        for (var seed = 0; seed < 24; seed++)
        {
            var random = new Random(seed);
            var picture = Record(new RandomScene(seed, new(100, 80), 8, parts).Record);
            var area = RectF64.FromSize(random.NextDouble() * 20 - 10, random.NextDouble() * 20 - 10, 20 + random.NextDouble() * 90, 20 + random.NextDouble() * 90);
            var size = seed % 4 == 0 ? new Size32(300, 270) : new Size32(random.Next(1, 200), random.Next(1, 200)); // The large ones are drawn alone
            var options = RedrawRenderingTests.GetOptions(seed);
            var bitmap = DrawBitmap(renderer, picture, area, size, options);
            var (image, other) = (new PictureImage(picture, area, size), new PictureImage(CreateEllipse(Colors.Red), new(0, 0, 10, 10), new(20, 20)));
            images.AddRange([bitmap, image, other]);
            var actual = Draw(CreateFrame(image, other));
            Assert.AreEqual(seed % 4 == 0 || (picture.Content.Effects & PictureEffects.Blends) != 0 ? 2 : 1, renderer.PictureDraws, $"Scene {seed}");
            AssertSame(Draw(CreateFrame(bitmap, other)), actual, $"Scene {seed}, {size}");
            Assert.AreEqual(0, renderer.PictureDraws, $"Scene {seed}");

            Vector4[] Draw(Picture frame) => target.Draw(commands =>
            {
                var result = renderer.Render(commands, target.Framebuffer, frame, options);
                Assert.IsTrue(result.IsComplete, $"Scene {seed}, {size}: {result}");
            });
        }
        GC.KeepAlive(images);

        static Picture CreateFrame(ImageSource image, ImageSource other) => Record(recorder =>
        {
            var (width, height) = (image.Size.Width, image.Size.Height);
            recorder.DrawImage(other, new(100, 10, 150, 60));
            recorder.DrawImage(image, RectF64.FromSize(3, 5, width, height));
            recorder.DrawImage(image, new(60, 30, 150, 90), new() { Filter = ImageFilter.Cubic, Opacity = 0.6 }, Matrix3x2F64.CreateRotation(0.3));
            recorder.FillEllipse(new(5, 50, 80, 115), new ImagePattern(image) { TileX = ImageTile.Repeat, TileY = ImageTile.Mirror, Transform = Matrix3x2F64.CreateScale(25.0 / width, 20.0 / height) });
        });
    }

    [TestMethod]
    public void Image_IsTheSameWithoutAGpu()
    {
        // With floats, because a target with bytes in sRGB loses light when the GPU blends. An RTX 4070 leaves out the white below a color that covers all but
        // half a step of 255 of it. That makes 25 of a dark 28.
        using var gpu = new TestPainter(PainterKind.Gpu, Width, Height);
        using var cpu = new TestPainter(PainterKind.Cpu, Width, Height);
        for (var seed = 0; seed < 12; seed++)
        {
            var random = new Random(seed);
            var scene = Record(new RandomScene(seed, new(100, 80), 8, RandomSceneParts.Gradients | RandomSceneParts.Clips | RandomSceneParts.Layers | RandomSceneParts.Pictures).Record);
            var image = new PictureImage(scene, new(0, 0, 100, 80), new(random.Next(20, 300), random.Next(20, 300)));
            var outer = new PictureImage(Record(recorder => recorder.DrawImage(image, new(5, 5, 60, 60), Matrix3x2F64.CreateRotation(0.1))), new(0, 0, 70, 70), new(110, 110));
            var options = new RenderOptions { Background = Colors.White, BlendSpace = (BlendSpace)(seed % 2) };
            var (expected, actual) = (Draw(cpu), Draw(gpu));
            for (var i = 0; i < expected.Length * 4; i++)
            {
                var (first, second) = (GetStep(expected), GetStep(actual));
                Assert.IsLessThanOrEqualTo(2, Math.Abs(first - second), $"Scene {seed}: pixel {i / 4 % Width}, {i / 4 / Width} is {second} instead of {first}");

                double GetStep(Vector4[] pixels) => 255 * (i % 4 == 3 ? pixels[i / 4].W : ColorReference.Encode(Math.Clamp(pixels[i / 4][i % 4], 0, 1)));
            }

            Vector4[] Draw(TestPainter painter)
            {
                var pixels = painter.Draw(recorder =>
                {
                    recorder.DrawImage(image, new(10, 10, 90, 100));
                    recorder.DrawImage(outer, new(70, 10, 150, 90));
                }, options);
                Assert.IsTrue(painter.Result.IsComplete);
                return pixels;
            }
        }
    }

    [TestMethod]
    public void AnImageThatNobodySees_IsNotDrawn()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        Action<PictureRecorder, ImageSource>[] hidden =
        [
            static (recorder, image) => recorder.DrawImage(image, new(Width + 10, 10, Width + 60, 60)),
            static (recorder, image) => recorder.FillRect(new(10, -60, 60, -10), new ImagePattern(image)),
            static (recorder, image) =>
            {
                using var clip = recorder.Clip(new RectF64(20, 20, 60, 60));
                recorder.DrawImage(image, new(100, 20, 140, 60));
            },
            static (recorder, image) =>
            {
                using var clip = recorder.Clip(new RectF64(20, 20, 60, 60));
                using var layer = recorder.Layer(new LayerOptions { Opacity = 0.5 });
                recorder.Draw(Record(inner => inner.DrawImage(image, new(0, 0, 40, 40))), Matrix3x2F64.CreateTranslation(100, 20));
            },
        ];
        foreach (var draw in hidden)
        {
            Assert.AreEqual(0, Draw(Record(recorder => draw(recorder, CreateImage())), default));
        }

        // One that is only visible in the part of another image that this one does not show.
        var outer = new PictureImage(Record(static recorder => recorder.DrawImage(CreateImage(), new(50, 0, 60, 10))), new(0, 0, 40, 40), new(40, 40));
        Assert.AreEqual(1, Draw(Record(recorder => recorder.DrawImage(outer, new(10, 10, 50, 50))), default));

        // Between two parts of an area, and then in one of them.
        var visible = CreateImage();
        var picture = Record(recorder => recorder.DrawImage(visible, new(60, 40, 80, 60)));
        var (left, right) = (new PixelArea(new Rect32(0, 0, 4, Height)), new Rect32(Width - 4, 0, Width, Height));
        Assert.AreEqual(2, left.Union(right).Count); // With fewer pixels between them, it would be one
        Assert.AreEqual(0, Draw(picture, new() { Background = Colors.White, Area = left.Union(right) }));
        Assert.AreEqual(1, Draw(picture, new() { Background = Colors.White, Area = left.Union(new Rect32(70, 0, Width, Height)) }));
        Assert.AreEqual(0, Draw(picture, new() { Background = Colors.White })); // Its pixels are there

        // A blur brings something from beside the target into it, and so does a backdrop from beside the area.
        Assert.AreEqual(1, Draw(Record(static recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Blur = 8 });
            recorder.DrawImage(CreateImage(), new(Width + 5, 10, Width + 60, 60));
        }), default));
        Assert.AreEqual(1, Draw(Record(static recorder =>
        {
            recorder.DrawImage(CreateImage(), new(60, 40, 80, 60));
            recorder.DrawBackdrop(new RoundedRectF64(new(30, 30, 58, 70), 0), new Backdrop { Blur = 8 });
        }), new() { Background = Colors.White, Area = new Rect32(40, 40, 50, 50) }));

        static PictureImage CreateImage() => new(CreateEllipse(Colors.Red), new(0, 0, 10, 10), new(20, 20));

        int Draw(Picture picture, RenderOptions options)
        {
            target.Draw(commands => Assert.IsTrue(renderer.Render(commands, target.Framebuffer, picture, options).IsComplete));
            return renderer.PictureDraws;
        }
    }

    [TestMethod]
    public void ManySmallImages_AreDrawnTogether()
    {
        // The images of the second level show the ones of the first level, so there are two passes. Then all pixels are there.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var pictures = Enumerable.Range(0, 100).Select(i => CreateEllipse(Color.FromEncodedSrgb(i % 10 / 9.0, i / 99.0, 0.5, 1 - i % 3 * 0.3))).ToArray();
        var (area, size) = (new RectF64(0, 0, 10, 10), new Size32(41, 37));
        var images = pictures.Select(picture => (ImageSource)new PictureImage(picture, area, size)).ToArray();
        var bitmaps = pictures.Select(picture => DrawBitmap(renderer, picture, area, size, default)).ToArray();
        var (first, second) = (CreateFrame(images, static (picture, area, size) => new PictureImage(picture, area, size)), CreateFrame(bitmaps, (picture, area, size) => DrawBitmap(renderer, picture, area, size, default)));
        var actual = Draw(first);
        Assert.AreEqual(2, renderer.PictureDraws);
        AssertSame(Draw(second), actual, "First frame");
        CollectionAssert.AreEqual(actual, Draw(first));
        Assert.AreEqual(0, renderer.PictureDraws);

        // More pixels than one pass can have
        var larger = Record(recorder =>
        {
            for (var i = 0; i < pictures.Length; i++)
            {
                recorder.DrawImage(new PictureImage(pictures[i], area, new(250, 250)), RectF64.FromSize(i % 10 * 16, i / 10 * 12, 16, 12));
            }
        });
        Draw(larger);
        Assert.AreEqual(2, renderer.PictureDraws); // 64 in the first one

        Vector4[] Draw(Picture picture) => target.Draw(commands => Assert.IsTrue(renderer.Render(commands, target.Framebuffer, picture, default).IsComplete));

        static Picture CreateFrame(ImageSource[] images, Func<Picture, RectF64, Size32, ImageSource> createImage) => Record(recorder =>
        {
            for (var i = 0; i < images.Length; i++)
            {
                recorder.DrawImage(images[i], RectF64.FromSize(i % 10 * 16, i / 10 * 6, 15, 6));
            }
            for (var i = 0; i < 20; i++)
            {
                var inner = Record(recorder =>
                {
                    for (var j = 0; j < 5; j++)
                    {
                        recorder.DrawImage(images[i * 5 + j], RectF64.FromSize(j * 8, j * 5, 12, 12));
                    }
                });
                recorder.DrawImage(createImage(inner, new(0, 0, 50, 40), new(60, 50)), RectF64.FromSize(i % 10 * 16, 60 + i / 10 * 30, 15, 28));
            }
        });
    }

    [TestMethod]
    [DataRow(40)]
    [DataRow(300)]
    public void AnImageWithATexture_ShowsThePixelsWhenTheGpuDrawsIt(int length)
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        using var texture = Device.CreateTexture(TextureDescription.Texture2D(4, 4, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        var slot = new ImageSlot(new(4, 4));
        slot.SetContent(new TextureImage(texture, BitmapAlpha.Opaque));
        var still = new PictureImage(CreateEllipse(Colors.Red), new(0, 0, 10, 10), new(length, length));
        var inner = new PictureImage(Record(recorder => recorder.DrawImage(slot, new(0, 0, 10, 10))), new(0, 0, 10, 10), new(length, length));
        var outer = new PictureImage(Record(recorder => recorder.DrawImage(inner, new(0, 0, 10, 10))), new(0, 0, 10, 10), new(length, length));
        var picture = Record(recorder =>
        {
            recorder.DrawImage(still, new(100, 10, 150, 60));
            recorder.DrawImage(outer, new(0, 0, 80, Height));
        });

        // In each frame, both are drawn again, and the third one only in the first.
        Fill(0);
        RecordFrame(target.Commands);
        Assert.AreEqual(3, renderer.PictureDraws);
        RecordFrame(target.Commands);
        Assert.AreEqual(2, renderer.PictureDraws);

        // The application writes the texture after the recording, also before it submits the same one again.
        foreach (var value in (byte[])[255, 51, 204])
        {
            for (var i = 0; i < GpuTarget.SubmitCount; i++)
            {
                Fill((byte)(value - i));
                Check(target.Submit<Vector4>(target.Commands), (value - i) / 255f);
            }
            RecordFrame(target.Commands);
        }

        // Two recordings that are submitted in the other order
        using var other = Device.CreateCommandBuffer();
        RecordFrame(other);
        Fill(102);
        Check(target.Submit<Vector4>(target.Commands), 102 / 255f);
        Fill(153);
        Check(target.Submit<Vector4>(other), 153 / 255f);

        // Another content of the slot can be kept.
        slot.SetContent(Bitmap.Create(new(4, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, 0, static (pixels, _) => MemoryMarshal.Cast<byte, Half>(pixels).Fill((Half)1)));
        foreach (var draws in (int[])[2, 0])
        {
            RecordFrame(target.Commands);
            Assert.AreEqual(draws, renderer.PictureDraws);
            Check(target.Submit<Vector4>(target.Commands), 1);
        }
        slot.SetContent(new TextureImage(texture, BitmapAlpha.Opaque));
        RecordFrame(target.Commands);
        Assert.AreEqual(2, renderer.PictureDraws);
        Check(target.Submit<Vector4>(target.Commands), 153 / 255f);

        void RecordFrame(CommandBuffer commands) => target.Record(commands, commands => Assert.IsTrue(renderer.Render(commands, target.Framebuffer, picture, default).IsComplete));

        void Fill(byte value) => Device.UpdateTexture(texture, Enumerable.Repeat(value, 64).ToArray(), 0, 0, 0, 4, 4, 1, 0, 0);

        static void Check(Vector4[] pixels, float value)
        {
            Assert.IsLessThan(Tolerance, Vector4.Distance(new(value, value, value, 1), pixels[Height / 2 * Width + 40]), $"{pixels[Height / 2 * Width + 40]} instead of {value}");
            Assert.IsGreaterThan(0.5f, pixels[35 * Width + 125].X); // The ellipse
        }
    }

    [TestMethod]
    [DataRow(40)]
    [DataRow(300)]
    public void Recordings_ShowThePicturesOfTheirFrame(int length)
    {
        // The first recording never gets to the GPU, and the others in another order, two of them again if the backend can. The pixels never depend on it.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var live = new WritableBitmap(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var inner = new PictureImage(Record(recorder => recorder.DrawImage(live, new(0, 0, 10, 10))), new(0, 0, 10, 10), new(length, length));
        var image = new PictureImage(Record(recorder => recorder.DrawImage(inner, new(0, 0, 10, 10))), new(0, 0, 10, 10), new(length, length));
        var still = new PictureImage(CreateEllipse(Colors.Red), new(0, 0, 10, 10), new(length, length));
        var picture = Record(recorder =>
        {
            recorder.DrawImage(image, new(0, 0, 80, Height));
            recorder.DrawImage(still, new(100, 10, 150, 60));
        });
        var recordings = Enumerable.Range(1, 6).Select(i => (Commands: RecordFrame((byte)(i * 40)), Value: (byte)(i * 40))).ToArray();
        recordings[0].Commands.Dispose();
        renderer.Trim();
        foreach (var i in GpuTarget.SubmitCount > 1 ? (int[])[3, 1, 5, 2, 3, 4, 1] : [3, 1, 5, 2, 4])
        {
            var pixels = target.Submit<Vector4>(recordings[i].Commands);
            var expected = (float)ExactImage.Decode(recordings[i].Value / 255.0);
            Assert.IsLessThan(Tolerance, Vector4.Distance(new(expected, expected, expected, 1), pixels[Height / 2 * Width + 40]), $"Recording {i}: {pixels[Height / 2 * Width + 40]} instead of {expected}");
            Assert.IsGreaterThan(0.5f, pixels[35 * Width + 125].X);
        }
        foreach (var (commands, _) in recordings.Skip(1))
        {
            commands.Dispose();
        }

        CommandBuffer RecordFrame(byte value)
        {
            using (var writer = live.LockWrite(new(0, 0, 4, 4)))
            {
                for (var y = 0; y < 4; y++)
                {
                    writer.GetRow(y).Fill(value);
                }
            }
            var commands = Device.CreateCommandBuffer();
            target.Record(commands, commands => renderer.Render(commands, target.Framebuffer, picture, default));
            Assert.AreEqual(value == 40 && length > 256 ? 3 : 2, renderer.PictureDraws); // The small ones of one level are drawn together
            return commands;
        }
    }

    [TestMethod]
    public void WindowsWithOtherOptions_HaveTheirOwnPixels()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        using var rentedOther = RendererPool.Rent(out var other);
        var image = new PictureImage(Record(new RandomScene(1, new(100, 80), 10, RandomSceneParts.Gradients | RandomSceneParts.Text).Record), new(0, 0, 100, 80), new(100, 80));
        var picture = Record(recorder => recorder.DrawImage(image, s_all));
        for (var i = 0; i < 6; i++)
        {
            var options = new RenderOptions { Background = Colors.White, BlendSpace = (BlendSpace)(i % 2) };
            other.Trim();
            var expected = Draw(other, options);
            AssertSame(expected, Draw(renderer, options), $"Frame {i}");
            Assert.AreEqual(1, renderer.PictureDraws);
            Draw(renderer, options with { Background = Colors.Teal, Transform = Matrix3x2F64.CreateScale(0.5) });
            Assert.AreEqual(0, renderer.PictureDraws);
        }

        Vector4[] Draw(GpuRenderer renderer, RenderOptions options) => target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, options));
    }

    [TestMethod]
    public void AnImageWithABlendSpace_DoesNotTakeTheOneOfTheFrame()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var picture = Record(new RandomScene(1, new(100, 80), 10, RandomSceneParts.Gradients).Record);
        var (area, size) = (new RectF64(0, 0, 100, 80), new Size32(100, 80));
        var images = new[] { BlendSpace.Linear, BlendSpace.EncodedSrgb }.Select(space => new PictureImage(picture, area, size) { BlendSpace = space }).ToArray();
        var shown = images.Select(image => Record(recorder => recorder.DrawImage(image, s_all))).ToArray();
        var both = Record(recorder =>
        {
            recorder.DrawImage(images[0], new(0, 0, 80, Height));
            recorder.DrawImage(images[1], new(80, 0, Width, Height));
        });
        Draw(both, BlendSpace.Linear);
        Assert.AreEqual(2, renderer.PictureDraws); // Small, but one pass mixes in one way
        for (var i = 0; i < 4; i++)
        {
            var (frameSpace, space) = ((BlendSpace)(i / 2), (BlendSpace)(i % 2));
            var bitmap = DrawBitmap(renderer, picture, area, size, new() { BlendSpace = space });
            var expected = Draw(Record(recorder => recorder.DrawImage(bitmap, s_all)), frameSpace);
            AssertSame(expected, Draw(shown[i % 2], frameSpace), $"{space} in {frameSpace}");
            Assert.AreEqual(0, renderer.PictureDraws); // The frame changes nothing
        }

        Vector4[] Draw(Picture picture, BlendSpace space)
            => target.Draw(commands => Assert.IsTrue(renderer.Render(commands, target.Framebuffer, picture, new() { Background = Colors.White, BlendSpace = space }).IsComplete));
    }

    [TestMethod]
    [DataRow(40)]
    [DataRow(300)]
    public void ColorsOutsideOfSrgb_Stay(int length)
    {
        // The red of Display P3 has less than no green in sRGB. A small image shares its texture, and a large one has its own.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var size = new Size32(length, length);
        var bitmap = new Bitmap(size, BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(Enumerable.Repeat(0xFF0000FF, length * length).ToArray().AsSpan()));
        var area = RectF64.FromSize(0, 0, length, length);
        var image = new PictureImage(Record(recorder => recorder.DrawImage(bitmap, area)), area, size);
        var expected = Draw(bitmap);
        Assert.IsLessThan(-0.04f, expected[0].Y);
        AssertSame(expected, Draw(image), "Display P3");

        Vector4[] Draw(ImageSource source)
            => target.Draw(commands => Assert.IsTrue(renderer.Render(commands, target.Framebuffer, Record(recorder => recorder.DrawImage(source, area))).IsComplete));
    }

    [TestMethod]
    public void AfterATrim_AnImageIsDrawnAgain()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var image = new PictureImage(CreateEllipse(Colors.Red), new(0, 0, 10, 10), new(300, 300));
        var picture = Record(recorder => recorder.DrawImage(image, s_all));
        var expected = Draw(1);
        for (var i = 0; i < 3; i++)
        {
            CollectionAssert.AreEqual(expected, Draw(0));
            renderer.Trim();
            CollectionAssert.AreEqual(expected, Draw(1));
        }

        Vector4[] Draw(int draws)
        {
            var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default));
            Assert.AreEqual(draws, renderer.PictureDraws);
            return pixels;
        }
    }

    [TestMethod]
    public void AnImageWhoseTextureIsMostlyEmpty_IsDrawnOnceMore()
    {
        // Small images share a texture. Every 120 frames, the renderer looks for images that nobody has any more. When they had most of a texture, it goes, and
        // the ones that are left get a place in another one.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var image = new PictureImage(CreateEllipse(Colors.Red), new(0, 0, 10, 10), new(20, 20));
        var picture = Record(recorder => recorder.DrawImage(image, s_all));
        DrawWithLostImages();
        var expected = Draw();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var draws = 0;
        for (var i = 0; i < 240; i++)
        {
            AssertSame(expected, Draw(), $"Frame {i}");
            draws += renderer.PictureDraws;
        }
        Assert.AreEqual(1, draws);

        Vector4[] Draw() => target.Draw(commands => Assert.IsTrue(renderer.Render(commands, target.Framebuffer, picture, default).IsComplete));

        [MethodImpl(MethodImplOptions.NoInlining)]
        void DrawWithLostImages()
        {
            var recorder = new PictureRecorder();
            recorder.Draw(picture);
            for (var i = 0; i < 50; i++)
            {
                recorder.DrawImage(new PictureImage(CreateEllipse(Colors.Teal), new(0, 0, 10, 10), new(64, 64)), new(0, 0, 10, 10));
            }
            target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            Assert.AreEqual(1, renderer.PictureDraws);
        }
    }

    [TestMethod]
    public void ImagesThatContainThemselves_DrawNothing()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var slot = new ImageSlot(new(20, 20));
        var image = new PictureImage(Record(recorder => recorder.DrawImage(slot, new(0, 0, 40, 40))), new(0, 0, 40, 40), new(20, 20));
        var outer = new PictureImage(Record(recorder =>
        {
            recorder.FillRect(new(0, 0, 20, 40), Colors.Teal);
            recorder.DrawImage(image, new(20, 0, 40, 40));
        }), new(0, 0, 40, 40), new(20, 20));
        var picture = Record(recorder => recorder.DrawImage(outer, s_all));
        slot.SetContent(image);
        for (var i = 0; i < 2; i++)
        {
            var pixels = Draw(out var result);
            Assert.AreEqual(RenderLimitKinds.Nesting, result.OmittedBy);
            Assert.AreEqual(1, pixels[60 * Width + 20].W, Tolerance);
            Assert.AreEqual(Vector4.Zero, pixels[60 * Width + 140]);
        }
        slot.SetContent(TestImages.CreateSmooth(new(1), new(20, 20), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque));
        Assert.AreEqual(1, Draw(out var complete)[60 * Width + 140].W, Tolerance);
        Assert.IsTrue(complete.IsComplete);

        Vector4[] Draw(out RenderResult result)
        {
            var output = default(RenderResult);
            var pixels = target.Draw(commands => output = renderer.Render(commands, target.Framebuffer, picture, default));
            result = output;
            return pixels;
        }
    }

    [TestMethod]
    public void AnImageThatIsTooLarge_HasFewerPixels()
    {
        // One has more pixels than the renderer draws, and the texture of the other one would be too wide for the device.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        foreach (var size in (Size32[])[new(70_001, 3), new(3, 40_000)])
        {
            var image = new PictureImage(Record(static recorder => recorder.FillRect(new(0, 0, 10, 10), Colors.White)), new(0, 0, 10, 10), size);
            var picture = Record(recorder => recorder.DrawImage(image, s_all));
            for (var i = 0; i < 2; i++)
            {
                var result = default(RenderResult);
                var pixels = target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, picture, default));
                Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.ImageSize }, result);
                Assert.IsTrue(pixels.All(static pixel => Vector4.Distance(pixel, Vector4.One) < Tolerance));
                Assert.AreEqual(i == 0 ? 1 : 0, renderer.PictureDraws);
            }
        }
    }

    [TestMethod]
    public void WithoutMemory_TheImageIsMissing_AndTheNextFrameTriesAgain()
    {
        using var device = new TrackedDevice();
        using var target = new GpuTarget(Width, Height, device: device.Device);
        using var renderer = new GpuRenderer(device.Device) { HasExactPipelines = true };
        var images = new[] { 40, 60, 300 }.Select(static length => new PictureImage(CreateEllipse(Colors.Red), new(0, 0, 10, 10), new(length, length))).ToArray();
        var picture = Record(recorder =>
        {
            for (var i = 0; i < images.Length; i++)
            {
                recorder.DrawImage(images[i], RectF64.FromSize(10 + i * 50, 10, 45, 100));
            }
        });
        var expected = Draw(out _);
        var (count, missing, hasFailed) = (0, 0, true);
        while (hasFailed)
        {
            renderer.Trim();
            var result = default(RenderResult);
            hasFailed = device.Fail(count, () => Draw(out result));
            target.Commands.Reset();
            Assert.IsTrue(result.OmittedBy is RenderLimitKinds.None or RenderLimitKinds.Memory, $"Creation {count}: {result}");
            missing += result.IsComplete ? 0 : 1;
            var actual = Draw(out result);
            Assert.IsTrue(result.IsComplete, $"Creation {count}: {result}");
            AssertSame(expected, actual, $"Creation {count}");
            count++;
        }
        Assert.IsGreaterThan(2, missing);
        GpuDevice.CheckMessages();

        Vector4[] Draw(out RenderResult result)
        {
            var output = default(RenderResult);
            var pixels = target.Draw(commands => output = renderer.Render(commands, target.Framebuffer, picture, default));
            result = output;
            return pixels;
        }
    }

    [TestMethod]
    [DataRow(40)]
    [DataRow(300)]
    public void AnImageThatCannotBeDrawn_IsAnErrorOfItsFrameOnly(int length)
    {
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R16_G16_B16_A16_Float); // An image can have this format
        using var renderer = new GpuRenderer(Device);
        var texture = Device.CreateTexture(TextureDescription.Texture2D(4, 4, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        var disposed = new TextureImage(texture, BitmapAlpha.Opaque);
        texture.Dispose();
        var slot = new ImageSlot(new(4, 4));
        var image = new PictureImage(Record(recorder => recorder.DrawImage(slot, new(0, 0, 10, 10))), new(0, 0, 10, 10), new(length, length));
        var still = new PictureImage(CreateEllipse(Colors.Red), new(0, 0, 10, 10), new(length, length));
        var picture = Record(recorder =>
        {
            recorder.DrawImage(still, new(100, 10, 150, 60));
            recorder.DrawImage(image, new(0, 0, 80, Height));
        });
        var content = TestImages.CreateSmooth(new(1), new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        slot.SetContent(content);
        var expected = Draw();

        // A texture that is gone, and the one into which the frame is drawn
        slot.SetContent(disposed);
        Fail<ObjectDisposedException>();
        slot.SetContent(new TextureImage(target.Framebuffer.ColorTargets[0].Target, BitmapAlpha.Opaque));
        Fail<ArgumentException>();

        void Fail<T>() where T : Exception
        {
            target.Commands.Begin();
            Assert.ThrowsExactly<T>(() => renderer.Render(target.Commands, target.Framebuffer, picture, default));
            target.Commands.Reset();
            var failed = slot.GetContent(out _);
            slot.SetContent(content);
            CollectionAssert.AreEqual(expected, Draw(), typeof(T).Name);
            slot.SetContent(failed);
        }

        ulong[] Draw() => target.Draw<ulong>(commands => Assert.IsTrue(renderer.Render(commands, target.Framebuffer, picture, default).IsComplete));
    }

    [TestMethod]
    [DataRow(AnimationKind.Matrix)]
    [DataRow(AnimationKind.Pixels)]
    [DataRow(AnimationKind.Texture)]
    public void AnAnimation_AllocatesNothing(AnimationKind kind)
    {
        // The same pixels move over tiles, or all are drawn again in each frame, by the commands of the renderer or of the frame.
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new GpuRenderer(Device) { HasExactPipelines = true };
        using var commands = Device.CreateCommandBuffer();
        using var texture = Device.CreateTexture(TextureDescription.Texture2D(4, 4, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        Device.UpdateTexture(texture, new byte[64], 0, 0, 0, 4, 4, 1, 0, 0);
        var live = new WritableBitmap(TestImages.CreateSmooth(new(1), new(30, 20), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight));
        ImageSource source = kind == AnimationKind.Texture ? new TextureImage(texture, BitmapAlpha.Opaque) : live;
        var inner = new PictureImage(Record(recorder => recorder.DrawImage(source, new(0, 0, 30, 20))), new(0, 0, 30, 30), new(30, 30));
        var second = new PictureImage(Record(recorder => recorder.DrawImage(source, new(0, 0, 30, 20))), new(0, 0, 30, 30), new(50, 50));
        var image = new PictureImage(Record(recorder =>
        {
            recorder.FillEllipse(new(0, 0, 60, 50), Colors.Teal);
            recorder.DrawImage(inner, new(10, 10, 50, 50));
            recorder.DrawImage(second, new(20, 10, 60, 50));
        }), new(0, 0, 60, 60), new(300, 300));
        var tiles = Record(recorder => recorder.FillRect(new RectF64(0, 0, Width, Height), new ImagePattern(inner) { TileX = ImageTile.Repeat, TileY = ImageTile.Mirror }));
        var recorder = new PictureRecorder();
        MakeRoomInDevice();
        DrawFrames(200);
        Assert.AreEqual(0, DrawFrames(200));
        Assert.AreEqual(kind == AnimationKind.Matrix ? 0 : 2, renderer.PictureDraws);
        GpuDevice.CheckMessages();

        long DrawFrames(int count)
        {
            var start = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < count; i++)
            {
                if (kind == AnimationKind.Pixels)
                {
                    using var writer = live.LockWrite(new(5, 5, 20, 20));
                    writer.GetRow(5)[0] = (byte)i;
                }
                recorder.Clear();
                recorder.Draw(tiles);
                recorder.DrawImage(image, new(10, 10, 130, 90), Matrix3x2F64.CreateRotation(i % 50 * 0.01));
                commands.Begin(CommandBufferBeginFlags.OneTime);
                renderer.Render(commands, target.Framebuffer, recorder, new() { Background = Colors.White });
                commands.End();
                Device.Submit(commands).Wait();
            }
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }
    }

    /// <summary>What changes in each frame.</summary>
    public enum AnimationKind
    {
        Matrix,
        Pixels,
        Texture,
    }

    // Gives the device more chunks of memory than a frame here can need. The last submission of a frame can use the chunk of the first one again only if the GPU
    // is done with that. If not, the device takes another chunk, and a new one allocates. It keeps a chunk that nobody uses for 10 seconds.
    private static void MakeRoomInDevice()
    {
        const int count = 8;
        const int size = 256 * 1024;
        var buffers = new CommandBuffer[count];
        foreach (ref var commands in buffers.AsSpan())
        {
            commands = Device.CreateCommandBuffer();
            commands.Begin(CommandBufferBeginFlags.OneTime);
            for (var i = 0; i < count; i++)
            {
                commands.AllocateTransient(size, out _);
            }
        }
        foreach (var commands in buffers)
        {
            commands.Reset();
            commands.Dispose();
        }
    }

    [TestMethod]
    public void FailedLayerAllocation_KeepsThePreviousFramesPictureLayers()
    {
        var fail = false;
        using var device = Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = resource =>
            {
                if (fail && resource is Texture { Format: LayerTargets.Format })
                {
                    throw new GraphicsException("There is no memory.");
                }
            },
        });
        using var target = new GpuTarget(Width, Height, hasDepth: true, device: device);
        using var renderer = new GpuRenderer(device);
        var picture = Record(r =>
        {
            using var layer = r.Layer(0.5f);
            r.FillRect(s_all, Colors.Red);
            r.FillRect(new(10, 10, 80, 80), Colors.Blue);
        });
        var image = new PictureImage(picture, s_all, new(40, 30));
        var first = Record(r => r.DrawImage(image, new RectF64(0, 0, 40, 30)));
        var result = default(RenderResult);
        target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, first, default));
        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(1, renderer.LayerTargetCount);

        // Only the image used a layer in the first frame. The second frame needs a larger one.
        fail = true;
        target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, picture, default));
        Assert.AreEqual(RenderLimitKinds.Memory, result.OmittedBy);
        Assert.AreEqual(1, renderer.LayerTargetCount);
    }

    [TestMethod]
    public void TwelveChangingPictureImages_150Frames_AllocatesNothingAndKeepsLayerTargets()
    {
        // Only the caller's frame may advance internal clocks (LayerTargets, TileCache, EdgeStore, AtlasStore, FrameBuilder).
        // With 12 changing PictureImages per frame, each using a layer, 150 warm frames must allocate 0 bytes and never evict/recreate layer targets.
        const int imageCount = 12;
        const int imageSize = 280; // > MaxPackedLength (256) so each PictureImage runs its own sub-frame
        using var target = new GpuTarget(320, 320, hasDepth: true);
        using var renderer = new GpuRenderer(GpuTarget.Device);
        using var commands = GpuTarget.Device.CreateCommandBuffer();

        var bmpA = Bitmap.Create(new Size32(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0xFF3050C0u, static (span, c) => MemoryMarshal.Cast<byte, uint>(span).Fill(c));
        var bmpB = Bitmap.Create(new Size32(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0xFFC05030u, static (span, c) => MemoryMarshal.Cast<byte, uint>(span).Fill(c));
        var slots = new ImageSlot[imageCount];
        var images = new PictureImage[imageCount];
        var area = new RectF64(0, 0, imageSize, imageSize);
        for (var i = 0; i < imageCount; i++)
        {
            var slot = new ImageSlot(new Size32(16, 16));
            slot.SetContent(bmpA);
            slots[i] = slot;
            images[i] = new PictureImage(Record(r =>
            {
                r.DrawImage(slot, new RectF64(0, 0, 64, 64));
                // Two overlapping shapes prevent opacity folding so this layer allocates a real LayerTarget.
                using (r.Layer(0.8f))
                {
                    r.FillRect(new RectF64(10, 10, 74, 74), Colors.Gold);
                    r.FillRect(new RectF64(30, 30, 90, 90), Colors.Crimson);
                }
            }), area, new Size32(imageSize, imageSize));
        }

        var picture = Record(r =>
        {
            for (var i = 0; i < imageCount; i++)
            {
                var x = (i % 4) * 76;
                var y = (i / 4) * 76;
                r.DrawImage(images[i], new RectF64(x, y, x + 70, y + 70));
            }
            // Main frame uses a layer of a distinct size (200x200) whose WorkingTarget must stay alive across 150 frames.
            using (r.Layer(0.9f))
            {
                r.FillRect(new RectF64(20, 20, 220, 220), Colors.SteelBlue);
                r.FillRect(new RectF64(60, 60, 200, 200), Colors.Coral);
            }
        });

        var frame = 0;
        var options = new RenderOptions { Background = Colors.White };

        void DrawOneFrame()
        {
            var bmp = (frame++ & 1) == 0 ? bmpA : bmpB;
            for (var i = 0; i < imageCount; i++)
            {
                slots[i].SetContent(bmp);
            }
            commands.Begin(CommandBufferBeginFlags.OneTime);
            var result = renderer.Render(commands, target.Framebuffer, picture, options);
            commands.End();
            GpuTarget.Device.Submit(commands);
            GpuTarget.Device.WaitForIdle();
            commands.Reset();
            if (!result.IsComplete)
            {
                Assert.Fail($"Frame {frame}: {result}");
            }
            if (renderer.PictureDraws != imageCount)
            {
                Assert.Fail($"Frame {frame}: expected all {imageCount} PictureImages to redraw, got {renderer.PictureDraws}");
            }
        }

        // Warm up both bitmap states and all pooled targets.
        for (var i = 0; i < 6; i++)
        {
            DrawOneFrame();
        }

        var layerTargetsBefore = renderer.LayerTargetCount;
        Assert.IsGreaterThan(0, layerTargetsBefore);

        var bytes = AllocatedBytes.Count(
            fillPools: () =>
            {
                for (var i = 0; i < 4; i++)
                {
                    DrawOneFrame();
                }
            },
            action: () =>
            {
                for (var i = 0; i < 150; i++)
                {
                    DrawOneFrame();
                }
            });

        Assert.AreEqual(0L, bytes, $"12 changing PictureImages over 150 warm frames allocated {bytes} B.");
        Assert.AreEqual(layerTargetsBefore, renderer.LayerTargetCount, "LayerTargetCount changed during 150 warm frames.");
    }

    // What an image has to show: its picture, drawn alone on nothing, with 16 bits for each number. If its pixels can change, it has more of the smaller
    // copies than a small image that never changes.
    private static ImageSource DrawBitmap(GpuRenderer renderer, Picture picture, RectF64 area, Size32 size, RenderOptions options)
    {
        using var target = new GpuTarget(size.Width, size.Height, hasDepth: true, PixelFormat.R16_G16_B16_A16_Float);
        var pixels = target.Draw<ulong>(commands =>
        {
            var result = renderer.Render(commands, target.Framebuffer, picture, new()
            {
                Transform = Matrix3x2F64.CreateFromRects(area, new(0, 0, size.Width, size.Height)),
                BlendSpace = options.BlendSpace,
                TextWeightCorrection = options.TextWeightCorrection,
            });
            Assert.IsTrue(result.IsComplete, $"{size}: {result}");
        });
        var bitmap = Bitmap.Create(size, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, pixels, static (span, pixels) => MemoryMarshal.AsBytes(pixels.AsSpan()).CopyTo(span));
        return picture.HasLiveImages ? new WritableBitmap(bitmap) : bitmap;
    }

    private static Picture CreateEllipse(Color color) => Record(recorder => recorder.FillEllipse(new(0, 0, 10, 10), color));

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }

    // A color matrix can make numbers that are much larger than 1, and those have fewer digits.
    private static void AssertSame(Vector4[] expected, Vector4[] actual, string message)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            var most = Tolerance * Math.Max(1, expected[i].Length());
            Assert.IsLessThanOrEqualTo(most, Vector4.Distance(expected[i], actual[i]), $"{message}: pixel {i % Width}, {i / Width} is {actual[i]} instead of {expected[i]}");
        }
    }
}
