using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Draws images that are larger than a texture. The renderers of these tests think that a texture has 256 pixels in each direction, or little memory.</summary>
[TestClass]
[TestCategory("Part5")]
public sealed class LargeImageRenderingTests
{
    private const int Width = 64;
    private const int Height = 48;
    private const int MaxSize = 256;
    private const long MaxBytes = 4 << 20;

    // Half a step of 255 is up to 0.0045 in linear light. A level that the GPU makes from one of the processor has it twice.
    private const double MaxError = 0.009;

    private static readonly RectF64 s_view = new(0, 0, Width, Height);

    private static readonly (BitmapFormat Format, BitmapAlpha Alpha)[] s_formats =
    [
        (BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), (BitmapFormat.Bgra8Srgb, BitmapAlpha.Straight), (BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear),
        (BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque), (BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque), (BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight),
        (BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Straight),
    ];

    private static GraphicsDevice Device => GpuDevice.Instance;

    [TestMethod]
    public void AWindowOfEncodedProducts_ConvertsEachPixelOnce()
    {
        // A window of a bitmap already holds linear products after upload. The shader must not decode them a second time.
        var bytes = new byte[1024 * 768 * 4];
        MemoryMarshal.Cast<byte, ColorRgba8>(bytes).Fill(new(64, 32, 16, 128));
        var bitmap = new Bitmap(new(1024, 768), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded, bytes);
        var recorder = new PictureRecorder();
        recorder.DrawImage(bitmap, s_view, new ImageOptions { Source = new(512, 384, 512 + Width, 384 + Height), Filter = ImageFilter.Nearest });
        using var gpu = new Painter<Vector4>();
        using var cpu = new TestPainter(PainterKind.Cpu, Width, Height);
        var expected = Color.FromEncodedSrgb(0.5, 0.25, 0.125, 128.0 / 255).ToPremultiplied();
        foreach (var pixels in new[] { cpu.Draw(recorder), gpu.Draw(recorder) })
        {
            foreach (var pixel in pixels)
            {
                Assert.IsLessThan(MaxError, (double)Vector4.Distance(expected, pixel));
            }
        }
        Assert.IsTrue(gpu.PagesOfFrame.Single().Window is { IsSmallCopy: false });
    }

    [TestMethod]
    public void AWindow_KeepsTheTintAndThePixelsBesideTheSource()
    {
        using var painter = new Painter<Vector4>();
        using var whole = new Painter<Vector4>(maxImageSize: 4096, maxImageBytes: 256 << 20);
        var bitmap = TestImages.CreateRandom(new Random(34), new(1024, 768), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        foreach (var filter in new[] { ImageFilter.Linear, ImageFilter.Pixelated })
        {
            foreach (var readsBeside in new[] { false, true })
            {
                var options = new ImageOptions { Source = new(504, 300, 520, 316), Filter = filter, ReadsBesideSource = readsBeside, TintColor = Colors.Teal };
                var (expected, actual) = (whole.Draw(Draw), painter.Draw(Draw));
                Assert.AreEqual(default, painter.Result);
                Assert.IsTrue(painter.PagesOfFrame.Any(static page => page.Window is { IsSmallCopy: false }));
                for (var i = 0; i < expected.Length; i++)
                {
                    Assert.IsLessThanOrEqualTo(MaxError, (double)Vector4.Distance(expected[i], actual[i]), $"{filter}, {readsBeside}, {i % Width}, {i / Width}");
                }

                void Draw(PictureRecorder recorder) => recorder.DrawImage(bitmap, s_view, options);
            }
        }
    }

    [TestMethod]
    public void AWindow_DoesNotRepeatThePixelsOfASmallerLevel()
    {
        // Four columns and one row per pixel. Neither direction grows, so Pixelated mixes levels 1 and 2 as LinearMipmap does.
        var bitmap = TestImages.CreateRandom(new Random(35), new(1024, 768), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var options = new ImageOptions { Source = new(0, 0, 4 * Width, Height), Filter = ImageFilter.Pixelated };
        using var painter = new Painter<Vector4>();
        using var whole = new Painter<Vector4>(maxImageSize: 4096, maxImageBytes: 256 << 20);
        var (expected, actual) = (whole.Draw(Draw), painter.Draw(Draw));
        Assert.AreEqual(default, painter.Result);
        Assert.IsTrue(painter.PagesOfFrame.Single().Window is { IsSmallCopy: false, Level: 1 });
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.IsLessThanOrEqualTo(MaxError, (double)Vector4.Distance(expected[i], actual[i]), $"Pixel {i % Width}, {i / Width}");
        }

        void Draw(PictureRecorder recorder) => recorder.DrawImage(bitmap, s_view, options);
    }

    [TestMethod]
    public void RandomParts_HaveTheColorsOfTheImage()
    {
        // The sides are multiples of all levels here, so the levels of the whole image have the same pixels.
        var random = new RandomNumbers(1);
        var size = new Size32(1024, 768);
        using var painter = new Painter<Vector4>();
        ImageRenderingTests.LeaveOldMemory(painter.Renderer);
        var (compared, reduced, windows, copies) = (0, 0, new int[3], 0);
        foreach (var (format, alpha) in s_formats)
        {
            var bitmap = CreateBitmap(random.NextInt(1000), size, format, alpha);
            var exact = new ExactImage(bitmap);
            for (var i = 0; i < 40; i++)
            {
                var filter = (ImageFilter)(i % 4);
                var part = random.NextInt(3) == 0 ? CreatePart(random, size) : new(0, 0, size.Width, size.Height);
                var place = new RectF64(0, 0, part.Width * random.Next(0.8, 1.2), part.Height * random.Next(0.8, 1.2));
                var scale = Math.Pow(2, random.Next(filter is ImageFilter.Nearest or ImageFilter.Linear ? -1.4 : -3.5, 1));
                var matrix = Matrix3x2F64.CreateTranslation(-random.Next(0, place.Width), -random.Next(0, place.Height)) * Matrix3x2F64.CreateScale(scale)
                    * Matrix3x2F64.CreateRotation(random.NextInt(2) * random.Next(0, 7)) * Matrix3x2F64.CreateTranslation(Width / 2, Height / 2);
                var options = new ImageOptions { Source = part, Filter = filter };
                var pixels = painter.Draw(recorder => recorder.DrawImage(bitmap, place, options, matrix));
                var text = $"{format}, {alpha}, {filter}, {part} in {place}, {matrix}";
                foreach (var page in painter.PagesOfFrame)
                {
                    copies += page.Window!.IsSmallCopy ? 1 : 0;
                    windows[page.Window.Level] += page.Window.IsSmallCopy ? 0 : 1;
                }
                if (painter.Result != default)
                {
                    // Without a smaller level, the visible part needs a larger texture.
                    Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.ImageSize }, painter.Result, text);
                    Assert.IsTrue(filter is ImageFilter.Nearest or ImageFilter.Linear, text);
                    reduced++;
                    continue;
                }

                compared++;
                var coverage = painter.Draw(recorder => recorder.FillRect(place, Colors.White, matrix));
                Assert.IsTrue(matrix.TryInvert(out var inverse));
                var toImage = inverse * Matrix3x2F64.CreateScale(part.Width / place.Width, part.Height / place.Height) * Matrix3x2F64.CreateTranslation(part.Left, part.Top);
                var read = exact.GetReader(part, filter, toImage, isRounded: true);
                for (var pixel = 0; pixel < pixels.Length; pixel++)
                {
                    // Exactly between two pixels, or between two steps of 1/256 of a pixel, both are right.
                    var (x, y) = (pixel % Width + 0.5, pixel / Width + 0.5);
                    if (!IsRight(0, 0) && !IsRight(-1e-3, -1e-3) && !IsRight(1e-3, -1e-3) && !IsRight(-1e-3, 1e-3) && !IsRight(1e-3, 1e-3))
                    {
                        Assert.Fail($"{text}, pixel {x}, {y}: {pixels[pixel]} and not {read(new(x, y)) * coverage[pixel].W}");
                    }

                    bool IsRight(double moveX, double moveY)
                    {
                        var expected = read(new(x + moveX, y + moveY)) * coverage[pixel].W;
                        var actual = pixels[pixel];
                        return Math.Max(Math.Max(Math.Abs(actual.X - expected.X), Math.Abs(actual.Y - expected.Y)), Math.Max(Math.Abs(actual.Z - expected.Z), Math.Abs(actual.W - expected.W))) <= MaxError;
                    }
                }
            }
        }
        Console.WriteLine($"{compared} compared, {reduced} with a smaller level, windows of the levels {string.Join(", ", windows)}, {copies} small copies");
        Assert.IsGreaterThan(5 * reduced, compared);
        Assert.IsGreaterThan(15, Math.Min(Math.Min(windows[0], windows[1]), copies));
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, false)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, true)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, false)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, true)]
    public void WindowsOfEarlierFrames_GiveTheSameBits(PixelFormat format, bool isLive)
    {
        if (format == PixelFormat.R32_G32_B32_A32_Float)
        {
            CheckWindowsOfEarlierFrames<Vector4>(format, isLive);
        }
        else
        {
            CheckWindowsOfEarlierFrames<uint>(format, isLive);
        }
    }

    private static void CheckWindowsOfEarlierFrames<T>(PixelFormat format, bool isLive) where T : unmanaged, IEquatable<T>
    {
        // A view that moves over an image, and one that begins at each place. Also a part of the frame alone has the same bits.
        using var painter = new Painter<T>(format);
        using var other = new Painter<T>(format);
        ImageRenderingTests.LeaveOldMemory(painter.Renderer);
        var random = new RandomNumbers(isLive ? 2 : 3);
        var size = new Size32(1501, 1027);
        var bitmaps = new[] { CreateBitmap(1, size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), CreateBitmap(2, size, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear) };
        var images = bitmaps.Select(bitmap => isLive ? new WritableBitmap(bitmap) : (ImageSource)bitmap).ToArray();
        var options = new RenderOptions { Background = Colors.Black };
        var (created, frames) = (0, 0);
        painter.Renderer.ImageStore.TextureCreated += _ => created++;
        for (var seed = 0; seed < 3; seed++)
        {
            var (x, y, scale, angle) = (random.Next(0, size.Width), random.Next(0, size.Height), 1.0, 0.0);
            for (var frame = 0; frame < 50; frame++)
            {
                switch (random.NextInt(6))
                {
                    case 0:
                        (x, y) = (random.Next(0, size.Width), random.Next(0, size.Height));
                        break;
                    case 1:
                        scale = Math.Clamp(scale * random.Next(0.6, 1.6), 0.05, 4);
                        break;
                    case 2:
                        // Pixels that are exactly those of the target, or some of them together
                        (scale, angle, x, y) = (Math.Pow(2, -random.NextInt(3)), 0, Math.Round(x), Math.Round(y));
                        break;
                    case 3:
                        angle = random.NextInt(2) * random.Next(0, 7);
                        break;
                    default:
                        (x, y) = (Math.Clamp(x + random.Next(-20, 20) / scale, 0, size.Width), Math.Clamp(y + random.Next(-20, 20) / scale, 0, size.Height));
                        break;
                }
                if (isLive)
                {
                    foreach (var image in images)
                    {
                        Change(random, (WritableBitmap)image);
                    }
                }
                var matrix = Matrix3x2F64.CreateTranslation(-x, -y) * Matrix3x2F64.CreateScale(scale) * Matrix3x2F64.CreateRotation(angle) * Matrix3x2F64.CreateTranslation(Width / 2, Height / 2);
                var filters = new[] { (ImageFilter)random.NextInt(4), (ImageFilter)random.NextInt(4) };
                var recorder = new PictureRecorder();
                recorder.DrawImage(images[0], new(0, 0, size.Width, size.Height), new ImageOptions { Filter = filters[0] }, matrix);
                using (recorder.Clip(new RectF64(10, 5, 40.5, 30.25)))
                {
                    recorder.DrawImage(images[1], new(0, 0, size.Width, size.Height), new ImageOptions { Filter = filters[1] }, matrix);
                }

                other.Renderer.Trim();
                var expected = other.Draw(recorder, options);
                var actual = painter.Draw(recorder, options);
                Assert.AreEqual(other.Result, painter.Result);
                var text = $"Walk {seed}, frame {frame}, {filters[0]}, {filters[1]}, {matrix}";
                AssertSame(expected, actual, new(0, 0, Width, Height), text);
                frames++;

                // The other renderer has only seen this frame, or nothing.
                var (left, top) = (random.NextInt(Width), random.NextInt(Height));
                var area = new Rect32(left, top, Math.Min(left + 1 + random.NextInt(40), Width), Math.Min(top + 1 + random.NextInt(30), Height));
                if (random.NextInt(2) == 0)
                {
                    other.Renderer.Trim();
                }
                AssertSame(expected, other.Draw(recorder, options with { Area = area }), area, $"{text}, only {area}");
            }
        }
        Console.WriteLine($"{frames} frames, {created} textures");
        Assert.IsGreaterThan(20, created);
        Assert.IsLessThan(frames * 2, created);
    }

    [TestMethod]
    public void ARecordingOnItsWay_KeepsItsPixels()
    {
        // Two frames are recorded before the first one runs. The second one adds to the window of the first one, or changes the image.
        var size = new Size32(1500, 1100);
        foreach (var isLive in new[] { false, true })
        {
            var bitmap = CreateBitmap(4, size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            var image = isLive ? new WritableBitmap(bitmap) : (ImageSource)bitmap;
            using var painter = new Painter<uint>(PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
            using var reference = new Painter<uint>(PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
            using var next = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
            var random = new RandomNumbers(5);
            var all = new Rect32(0, 0, Width, Height);
            for (var i = 0; i < 20; i++)
            {
                var (x, y) = (200 + i * 9, 300 + i * 9);
                painter.Target.Record(painter.Target.Commands, commands => painter.Render(commands, painter.Target.Framebuffer, Record(image, x, y, 0.9)));
                var expected = reference.Draw(Record(bitmap, x, y, 0.9));
                if (isLive)
                {
                    Change(random, (WritableBitmap)image, new(x - 30, y - 20, x + 30, y + 20));
                    bitmap = ((WritableBitmap)image).ToBitmap();
                }
                next.Record(next.Commands, commands => painter.Render(commands, next.Framebuffer, Record(image, x + 15, y + 10, 0.9)));
                AssertSame(expected, painter.Target.Submit<uint>(painter.Target.Commands), all, $"First frame, {i}");
                AssertSame(reference.Draw(Record(bitmap, x + 15, y + 10, 0.9)), next.Submit<uint>(next.Commands), all, $"Second frame, {i}");
            }
        }
    }

    [TestMethod]
    [DataRow(0.55, false)]
    [DataRow(0.55, true)]
    [DataRow(0.28, true)]
    [DataRow(0.012, true)]
    public void ANewTexture_TakesThePixelsThatHaveNotChanged(double scale, bool isLive)
    {
        // A scroll far enough to evict the last window. At the smallest scale a write needs another texture for the small copy instead.
        using var painter = new Painter<Vector4>(maxImageBytes: 300000);
        using var reference = new Painter<Vector4>(maxImageBytes: 300000);
        using var next = new GpuTarget(Width, Height);
        var bitmap = CreateBitmap(17, new(1501, 1027), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var live = isLive ? new WritableBitmap(bitmap) : null;
        ImageSource image = live ?? (ImageSource)bitmap;
        var step = scale < 0.1 ? 0 : scale < 0.5 ? 200 : 100;
        var all = new Rect32(0, 0, Width, Height);
        var first = Record(image, 600, 500, scale);
        var expected = reference.Draw(first);
        painter.Target.Record(painter.Target.Commands, commands => painter.Render(commands, painter.Target.Framebuffer, first));
        var old = painter.PagesOfFrame.Single();
        Assert.AreEqual(step == 0, old.Window!.IsSmallCopy);
        Assert.IsGreaterThan(1, old.Levels);
        var before = painter.Renderer.ImageStore.PixelsRead;
        if (live is not null)
        {
            Change(new RandomNumbers(18), live, new(590 + step, 484, 609 + step, 523));
        }
        var second = Record(image, 600 + step, 500, scale);
        var actual = next.Draw(commands => painter.Render(commands, next.Framebuffer, second));
        var page = painter.PagesOfFrame.Single();
        if (step > 0)
        {
            Assert.IsFalse(painter.Renderer.ImageCache.Pages.Contains(old));
        }
        var read = painter.Renderer.ImageStore.PixelsRead - before;
        var area = page.Texture!.WrittenArea;
        Assert.IsGreaterThan(0L, read);
        Assert.IsLessThan((long)area.Width * area.Height / 2, read, "Only the new strip and the changed pixels");
        reference.Renderer.Trim();
        AssertSame(reference.Draw(second), actual, all, "The new texture");
        painter.Renderer.Trim();
        AssertSame(expected, painter.Target.Submit<Vector4>(painter.Target.Commands), all, "The old recording");
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void AZoomOut_FindsTheSmallCopyAfterTheWindowsLeave()
    {
        using var painter = new Painter<Vector4>(maxImageBytes: 512 << 10);
        var bitmap = CreateBitmap(18, new(2048, 1536), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var overview = Record(bitmap, 1024, 768, 1.0 / 32);
        var expected = painter.Draw(overview);
        var copy = painter.PagesOfFrame.Single();
        Assert.IsTrue(copy.Window!.IsSmallCopy);
        for (var x = 200; x < 1900; x += 300)
        {
            painter.Draw(Record(bitmap, x, 500, 1));
            Assert.IsTrue(painter.Renderer.ImageCache.Pages.Contains(copy));
            Assert.IsLessThanOrEqualTo(512L << 10, painter.Renderer.ImageCache.Bytes);
        }
        // A new image needs room. Even when the last window has the same age as the overview, the overview stays.
        var other = CreateBitmap(19, new(256, 256), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        painter.Draw(Record(other, 128, 128, 1));
        Assert.IsTrue(painter.Renderer.ImageCache.Pages.Contains(copy));
        var before = painter.Renderer.ImageStore.PixelsRead;
        AssertSame(expected, painter.Draw(overview), new(0, 0, Width, Height), "Zoom out");
        Assert.AreEqual(before, painter.Renderer.ImageStore.PixelsRead);
    }

    [TestMethod]
    public void ChangedPixels_AreDrawnAgainWhereTheyAreSeen()
    {
        // A frame after a change only draws the area of the history. The rest of the target stays.
        using var painter = new Painter<uint>(PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var complete = new Painter<uint>(PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        var (random, size) = (new RandomNumbers(15), new Size32(1501, 1027));
        var image = new WritableBitmap(CreateBitmap(15, size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque));
        var options = new RenderOptions { Background = Colors.Black };
        var parts = 0;
        for (var view = 0; view < 40; view++)
        {
            var recorder = Record(image, random.Next(0, size.Width), random.Next(0, size.Height), Math.Pow(2, random.Next(-5, 1.5)));
            var history = new RedrawHistory();
            for (var frame = 0; frame < 4; frame++)
            {
                if (frame > 0)
                {
                    Change(random, image);
                }
                history.Update(recorder, options);
                var area = history.GetArea(new(Width, Height), 1);
                parts += area.IsEverything || area.IsEmpty ? 0 : 1;
                var actual = painter.Target.DrawOver<uint>(commands => painter.Render(commands, painter.Target.Framebuffer, recorder, options with { Area = area, History = history }));
                history.EndFrame(painter.Result);
                AssertSame(complete.Draw(recorder, options), actual, new(0, 0, Width, Height), $"View {view}, frame {frame}, {area}");
            }
        }
        Assert.IsGreaterThan(30, parts);
    }

    [TestMethod]
    [DataRow(4L << 20, 2.8284)] // The level changes where each one does
    [DataRow(64L << 10, 2.0)] // The view comes to the limit of a window
    public void ASlowZoomOverTheBorderOfTwoLevels_KeepsItsWindow(long maxBytes, double border)
    {
        using var painter = new Painter<Vector4>(maxImageSize: 1024, maxImageBytes: maxBytes);
        var bitmap = CreateBitmap(5, new(2048, 1536), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var (created, reads, pixels) = (0, 0, 0L);
        painter.Renderer.ImageStore.TextureCreated = _ => created++;
        for (var frame = 0; frame < 200; frame++)
        {
            // It begins with the smaller level, so the larger one needs a second window. This one has the levels of both sides.
            painter.Draw(Record(bitmap, 1000, 700, 1 / (border * (1 + 0.05 * Math.Cos(frame * 0.1)))));
            Assert.AreEqual(default, painter.Result);
            var written = painter.CountWrittenPixels();
            reads += written != pixels ? 1 : 0;
            pixels = written;
            Assert.IsFalse(painter.PagesOfFrame.Single().Window!.IsSmallCopy);
        }
        Assert.IsLessThanOrEqualTo(2, created);
        Assert.IsLessThanOrEqualTo(2, reads);
    }

    [TestMethod]
    public void AZoomToOnePixelAndBack_MakesFewWindows()
    {
        using var painter = new Painter<Vector4>();
        var bitmap = CreateBitmap(6, new(4096, 3072), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var created = 0;
        painter.Renderer.ImageStore.TextureCreated = _ => created++;

        // From the small copy, which has the level 4, to each larger one
        Zoom(0, 100);
        Assert.IsLessThanOrEqualTo(6, created);
        created = 0;
        Zoom(100, 0);
        Assert.IsLessThanOrEqualTo(8, created);

        void Zoom(int first, int last)
        {
            for (var i = first; i != last; i += Math.Sign(last - first))
            {
                painter.Draw(Record(bitmap, 1700, 1300, Math.Pow(64, i / 100.0 - 1)));
                Assert.AreEqual(default, painter.Result);
            }
        }
    }

    [TestMethod]
    public void WithoutMemoryForAWindow_TheNextSmallerCopyIsDrawn()
    {
        var maxHeight = 0u;
        using var device = Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = resource =>
            {
                if (resource is Texture { Format: PixelFormat.R8_G8_B8_A8_UNorm } texture && texture.Height > maxHeight) // Not the target
                {
                    throw new GraphicsException("There is no memory.");
                }
            },
        });
        using var painter = new Painter<Vector4>(maxImageSize: 1024, device: device);
        var bitmap = CreateBitmap(7, new(2048, 1536), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var recorder = Record(bitmap, 1000, 700, 1.1);

        // Nothing at all
        painter.Draw(recorder);
        Assert.AreEqual(RenderLimitKinds.Memory, painter.Result.OmittedBy);
        Assert.IsEmpty(painter.PagesOfFrame);

        // A temporary lack of memory, not the size of the image, forced the small copy.
        maxHeight = 384;
        painter.Draw(recorder);
        Assert.IsTrue(painter.PagesOfFrame.Single().Window!.IsSmallCopy);
        Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.Memory }, painter.Result);

        // The level 1 has 768 rows, and the small copy has fewer.
        maxHeight = 768;
        var (history, options, size) = (new RedrawHistory(), new RenderOptions { Background = Colors.Black }, new Size32(Width, Height));
        var less = Draw();
        Assert.IsTrue(less.All(static pixel => pixel is { X: > 0, W: 1 }), "Something is missing.");
        for (var i = 0; i < 2; i++)
        {
            Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.Memory }, painter.Result);
            Assert.AreEqual(1, painter.PagesOfFrame.Single().Window!.Level);

            // The same picture is no reason to try it again. The next change draws all of it.
            history.Update(recorder, options);
            Assert.IsTrue(history.GetArea(size, 1).IsEmpty);
            recorder.FillRect(new(0, 0, 1 + i, 1), Colors.White);
            history.Update(recorder, options);
            Assert.IsTrue(history.GetArea(size, 1).IsEverything);
            maxHeight = i == 0 ? maxHeight : uint.MaxValue;
            Assert.AreEqual(i == 0, less.AsSpan(Width).SequenceEqual(Draw().AsSpan(Width)));
        }
        Assert.AreEqual(default, painter.Result);
        var expected = painter.Draw(recorder, options);
        painter.Renderer.Trim();
        AssertSame(expected, painter.Draw(recorder, options), new(0, 0, Width, Height), "A new window");
        GpuDevice.CheckMessages();

        Vector4[] Draw()
        {
            history.Update(recorder, options);
            Assert.IsTrue(history.GetArea(size, 1).IsEverything);
            var pixels = painter.Draw(recorder, options);
            history.EndFrame(painter.Result);
            return pixels;
        }
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void AnArea_KeepsTheDetailOfDistantParts(bool inSlot, bool inPicture)
    {
        using var painter = new Painter<Vector4>();
        var bitmap = Bitmap.Create(new(8192, 32), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            pixels.Clear();
            for (var i = 16; i < pixels.Length; i += 32)
            {
                pixels[i] = 255;
            }
        });
        var slot = new ImageSlot(bitmap.Size);
        slot.SetContent(bitmap, new(0, 0, 8192, 16));
        var recorder = new PictureRecorder();
        for (var i = 0; i < 20; i++)
        {
            recorder.DrawImage(inSlot ? slot : bitmap, new(i, 0, i + 1, 1), new ImageOptions { Source = new(i * 320, 0, i * 320 + 1, 1), Filter = ImageFilter.Nearest });
        }
        if (inPicture)
        {
            var picture = recorder.Finish();
            using var layer = recorder.Layer(new LayerOptions { Opacity = 0.8 });
            recorder.Draw(picture);
        }
        // Each nearest pixel is white, even when the draw follows many distant parts.
        recorder.DrawImage(bitmap, new(40, 0, 44, 1), new ImageOptions { Source = new(7040, 0, 7168, 32), Filter = ImageFilter.Nearest });
        var options = new RenderOptions { Background = Colors.Black };
        var all = painter.Draw(recorder, options);
        var area = new Rect32(40, 0, 44, 1);
        var part = painter.Target.DrawOver<Vector4>(commands => painter.Render(commands, painter.Target.Framebuffer, recorder, options with { Area = area }));
        AssertSame(all, part, area, "The same part alone");
        Assert.AreEqual(1f, all[40].X);
        Assert.AreEqual(default, painter.Result);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFallback_StretchesToTheSizeOfTheTexture(bool inSlot)
    {
        using var painter = new Painter<Vector4>();
        using var texture = Device.CreateTexture(TextureDescription.Texture2D(128, 1, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        var fallback = Bitmap.Create(new(512, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            pixels.Clear();
            pixels[256..].Fill(255);
        });
        var image = new TextureImage(texture, BitmapAlpha.Opaque) { Fallback = fallback };
        texture.Dispose();
        var slot = new ImageSlot(image.Size);
        slot.SetContent(image, new(64, 0, 128, 1));
        foreach (var filter in new[] { ImageFilter.Nearest, ImageFilter.LinearMipmap })
        {
            var pixels = painter.Draw(recorder => recorder.DrawImage(inSlot ? slot : image, new(0, 0, Width, 1), new ImageOptions { Source = new(64, 0, 128, 1), Filter = filter }));
            Assert.IsTrue(pixels.Take(Width).All(static pixel => pixel.X > 0.99f), $"{filter}: {pixels[0]}");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NineParts_StretchALargeFallback(bool inSlot)
    {
        using var painter = new Painter<Vector4>();
        using var texture = Device.CreateTexture(TextureDescription.Texture2D(128, 128, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        var fallback = Bitmap.Create(new(512, 512), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            pixels.Clear();
            pixels[(256 * 512)..].Fill(255);
        });
        var image = new TextureImage(texture, BitmapAlpha.Opaque) { Fallback = fallback };
        texture.Dispose();
        var slot = new ImageSlot(image.Size);
        slot.SetContent(image);
        var pixels = painter.Draw(recorder => recorder.DrawImage(inSlot ? slot : image, s_view, new ImageOptions { NineSliceCenter = new(8, 8, 120, 120) }));
        Assert.AreEqual(0f, pixels[0].X);
        Assert.IsGreaterThan(0.99f, pixels[^1].X);
    }

    [TestMethod]
    public void AClippedSlot_UsesNoWindow()
    {
        using var painter = new Painter<Vector4>();
        var bitmap = CreateBitmap(22, new(512, 512), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var slot = new ImageSlot(bitmap.Size);
        slot.SetContent(bitmap, new(0, 0, 511, 512));
        painter.Draw(recorder => recorder.DrawImage(slot, new(Width + 0.25, 0, Width + 512.25, 512)));
        Assert.IsEmpty(painter.PagesOfFrame);
        Assert.AreEqual(0L, painter.Renderer.ImageStore.PixelsRead);
    }

    [TestMethod]
    public void AWindowAndAPattern_ShowOneRevision()
    {
        using var painter = new Painter<Vector4>(maxImageSize: 2048, maxImageBytes: 512 * 1024);
        var live = new WritableBitmap(new(1536, 128), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
        var changed = false;
        painter.Renderer.ImageStore.TextureCreated = texture =>
        {
            if (texture.Size == live.Size)
            {
                using var write = live.LockWrite();
                for (var y = 0; y < live.Height; y++)
                {
                    write.GetRow(y).Fill(255);
                }
                changed = true;
            }
        };
        var recorder = new PictureRecorder();
        recorder.DrawImage(live, new RectF64(0, 0, live.Width, live.Height));
        recorder.FillRect(new(32, 0, 64, 32), new ImagePattern(live));
        var pixels = painter.Draw(recorder);
        Assert.IsTrue(changed);
        Assert.AreEqual(pixels[0], pixels[32]);
        Assert.IsGreaterThan(0.99f, pixels[0].X);
    }

    [TestMethod]
    public void APictureImage_RetriesAWindowWhenThereIsMemory()
    {
        var fail = true;
        using var device = Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = resource =>
            {
                if (fail && resource is Texture { Format: PixelFormat.R8_G8_B8_A8_UNorm, Height: 1024 })
                {
                    throw new GraphicsException("There is no memory for the window.");
                }
            },
        });
        using var painter = new Painter<Vector4>(maxImageSize: 1024, device: device);
        var bitmap = Bitmap.Create(new(2048, 1536), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            pixels.Clear();
            for (var i = 0; i < pixels.Length; i += 2)
            {
                pixels[i] = 255;
            }
        });
        var inner = new PictureRecorder();
        inner.DrawImage(bitmap, new RectF64(0, 0, bitmap.Width, bitmap.Height));
        var picture = new PictureImage(inner.Finish(), s_view, new(Width, Height));
        var outer = new PictureRecorder();
        outer.DrawImage(picture, s_view);
        var first = painter.Draw(outer);
        Assert.AreEqual(RenderLimitKinds.Memory, painter.Result.ReducedBy);
        Assert.IsLessThan(0.6f, first[0].X);
        fail = false;
        var second = painter.Draw(outer);
        Assert.AreEqual(default, painter.Result);
        Assert.IsGreaterThan(0.99f, second[0].X);
        painter.Draw(outer);
        Assert.AreEqual(0, painter.Renderer.PictureDraws);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APartWiderThanATexture_NeverShowsTheRowsBesideIt(bool inSlot)
    {
        using var painter = new Painter<Vector4>();
        var bitmap = Bitmap.Create(new(512, 4), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            pixels.Fill(255);
            pixels[512..1024].Clear();
        });
        var slot = new ImageSlot(bitmap.Size);
        slot.SetContent(bitmap, new(0, 1, 512, 2));
        var pixels = painter.Draw(recorder => recorder.DrawImage(inSlot ? slot : bitmap, new(0, 0, Width, 1), new ImageOptions { Source = new(0, 1, 512, 2), Filter = ImageFilter.LinearMipmap }));
        for (var x = 0; x < Width; x++)
        {
            Assert.AreEqual(new Vector4(0, 0, 0, 1), pixels[x]);
        }
    }

    [TestMethod]
    public void MovingParts_LeavesTheOthersUnchanged()
    {
        using var painter = new Painter<Vector4>();
        using var complete = new Painter<Vector4>();
        var bitmap = CreateBitmap(18, new(2048, 1536), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var history = new RedrawHistory();
        var options = new RenderOptions { Background = Colors.Black };
        foreach (var together in new[] { true, false, true })
        {
            var recorder = new PictureRecorder();
            for (var i = 0; i < 24; i++)
            {
                // Switch between sharing one window and reading distant parts. The right edge never changes.
                var x = (together ? 0 : i % 8) * 256;
                var y = (together ? 0 : i / 8) * 256;
                recorder.DrawImage(bitmap, new(i, 0, i + 1, 1), new ImageOptions { Source = new(x, y, x + 1, y + 1) });
            }
            recorder.DrawImage(bitmap, new(55, 0, 63, 8), new ImageOptions { Source = new(1010, 1200, 1018, 1208) });
            history.Update(recorder, options);
            var area = history.GetArea(new(Width, Height), 1);
            var actual = painter.Target.DrawOver<Vector4>(commands => painter.Render(commands, painter.Target.Framebuffer, recorder, options with { Area = area, History = history }));
            history.EndFrame(painter.Result);
            AssertSame(complete.Draw(recorder, options), actual, new(0, 0, Width, Height), $"Together {together}, {area}");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnOmittedSlot_LeavesTheColorBelowIt(bool hasDepth)
    {
        using var painter = new Painter<Vector4>();
        using var target = new GpuTarget(Width, Height, hasDepth);
        var bitmap = Bitmap.Create(new(512, 4), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Clear());
        var slot = new ImageSlot(bitmap.Size);
        slot.SetContent(bitmap, new(0, 0, 512, 1));
        var recorder = new PictureRecorder();
        recorder.FillRect(new(36, 0, 50, 5), Colors.Red);
        // The offset is beyond the range of a window, and the small copy has no pixel of just the first row.
        recorder.DrawImage(slot, new(40, 0, 44, 1), new ImageOptions { Source = new(1e10, 0, 1e10 + 4, 1), Filter = ImageFilter.Nearest });
        var pixels = target.Draw(commands => painter.Render(commands, target.Framebuffer, recorder));
        Assert.AreEqual(RenderLimitKinds.ImageSize, painter.Result.OmittedBy);
        Assert.AreEqual(new Vector4(1, 0, 0, 1), pixels[40]);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnOddFallback_OnlyReadsPixelsOfTheSource(bool inSlot)
    {
        using var painter = new Painter<Vector4>();
        using var cpu = new TestPainter(PainterKind.Cpu, Width, Height);
        using var texture = Device.CreateTexture(TextureDescription.Texture2D(1026, 32, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        var fallback = Bitmap.Create(new(513, 16), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            pixels.Fill(255);
            for (var y = 0; y < 16; y++)
            {
                pixels.Slice(y * 513 + 4, 4).Clear();
            }
        });
        var image = new TextureImage(texture, BitmapAlpha.Opaque) { Fallback = fallback };
        texture.Dispose();
        var slot = new ImageSlot(image.Size);
        slot.SetContent(image, new(0, 0, 512, 32));
        var options = new ImageOptions { Source = new(8, 0, 16, 32), Filter = ImageFilter.LinearMipmap };
        var recorder = new PictureRecorder();
        recorder.DrawImage(inSlot ? slot : image, new(0, 0, 64, 2), options);
        var direct = painter.Draw(r => r.DrawImage(fallback, new(0, 0, 64, 2), options with { Source = new(4, 0, 8, 16) }));
        var cpuPixels = cpu.Draw(recorder);
        var pixels = painter.Draw(recorder);
        Assert.AreEqual(0f, cpuPixels[Width - 1].X);
        Assert.AreEqual(0f, direct[Width - 1].X);
        AssertSame(direct, pixels, new(0, 0, Width, 2), "The black strip of the fallback");
    }

    [TestMethod]
    [DataRow(4)]
    [DataRow(12)]
    public void ASlot_MapsTheSourceStraightToTheFallback(int height)
    {
        using var painter = new Painter<Vector4>(maxImageSize: 1024);
        using var cpu = new TestPainter(PainterKind.Cpu, Width, Height);
        using var texture = Device.CreateTexture(TextureDescription.Texture2D(4096, 16, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        var bitmap = Bitmap.Create(new(19001, 16), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            pixels.Clear();
            for (var y = 0; y < 16; y++)
            {
                pixels[y * 19001 + 47] = 255;
            }
        });
        var image = new TextureImage(texture, BitmapAlpha.Opaque) { Fallback = bitmap };
        texture.Dispose();
        var slot = new ImageSlot(bitmap.Size);
        slot.SetContent(image, new(0, 0, 2048, 16));
        // Through the 4,096 columns of the texture, the end of the source rounds up to just beyond 47.
        var recorder = new PictureRecorder();
        recorder.DrawImage(slot, new(0, 0, Width, 4), new ImageOptions { Source = new(15, 0, 47, height), Filter = ImageFilter.LinearMipmap });
        Assert.AreEqual(0f, painter.Draw(recorder)[Width - 1].X);
        Assert.AreEqual(0f, cpu.Draw(recorder)[Width - 1].X);
    }

    [TestMethod]
    public void AThinBorder_KeepsTheColumnsOfItsPart()
    {
        using var painter = new Painter<Vector4>();
        using var texture = Device.CreateTexture(TextureDescription.Texture2D(1026, 32, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        var bitmap = Bitmap.Create(new(513, 16), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            pixels.Fill(255);
            for (var y = 0; y < 16; y++)
            {
                pixels.Slice(y * 513 + 3, 32).Clear();
            }
        });
        var image = new TextureImage(texture, BitmapAlpha.Opaque) { Fallback = bitmap };
        texture.Dispose();
        var slot = new ImageSlot(image.Size);
        slot.SetContent(image);
        // No whole row fits in the top border. There are still seven whole columns.
        var pixels = painter.Draw(r => r.DrawImage(slot, s_view, new ImageOptions { Source = new(6, 0, 70, 32), NineSliceCenter = new(6, 2, 70, 30) }));
        Assert.AreEqual(0f, pixels[0].X);
        Assert.AreEqual(0f, pixels[Width - 1].X);
    }

    [TestMethod]
    public void ALongRow_OnlyReadsColumnsInsideTheSourceWithoutAGpu()
    {
        using var cpu = new TestPainter(PainterKind.Cpu, Width, Height);
        var bitmap = Bitmap.Create(new(65537, 4), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            pixels.Fill(255);
            for (var y = 0; y < 4; y++)
            {
                pixels.Slice(y * 65537 + 4, 8).Clear();
            }
        });
        var slot = new ImageSlot(bitmap.Size);
        slot.SetContent(bitmap, new(0, 0, 128, 4));
        foreach (ImageSource image in new ImageSource[] { slot, bitmap })
        {
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, new(0, 0, Width, 4), new ImageOptions { Source = new(4, 0, 12, 4) });
            var pixels = cpu.Draw(recorder);
            Assert.AreEqual(0f, pixels[0].X);
            Assert.AreEqual(0f, pixels[Width - 1].X);
        }
    }

    private static Bitmap Stripes(int width, int height) =>
        Bitmap.Create(new(width, height), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, width, static (pixels, stride) =>
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = (byte)((i % stride & 1) == 0 ? 255 : 0);
            }
        });

    [TestMethod]
    [DataRow(ImageFilter.Nearest, 16, 4096, 4352, 0.0, false)]
    [DataRow(ImageFilter.LinearMipmap, 2, 2048, 4352, 0.0, false)]
    // On a usual bitmap too. The Vulkan renderer rounds the translation before it tests the alignment.
    [DataRow(ImageFilter.LinearMipmap, 2, 2048, 4096, 0.0000051, false)]
    // Cutting a distant destination can round its width differently at each update.
    [DataRow(ImageFilter.LinearMipmap, 2, 1000, 2000, 0.0, true)]
    public void AnotherColumnInASlot_CanChangeTheLevelOfTheWholeDraw(ImageFilter filter, int step, int validWidth, int width, double move, bool distant)
    {
        var bitmap = Stripes(width, 8);
        var size = new Size32(width / step, 4);
        var slot = new ImageSlot(bitmap.Size);
        using var target = new GpuTarget(size.Width, size.Height);
        using var renderer = new VulkanRenderer(Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageSize: 4096) { HasExactPipelines = true };
        var recorder = new PictureRecorder();
        var destination = distant ? new RectF64(1000000, 0, 1000001, 4) : new RectF64(0, 0, size.Width, size.Height);
        var transform = distant ? new Matrix3x2F64(1000, 0, 0, 1, -1e9, 0) : Matrix3x2F64.CreateTranslation(move, 0);
        recorder.DrawImage(slot, destination, new ImageOptions { Filter = filter }, transform);
        var history = new RedrawHistory();
        var options = new RenderOptions { Background = Colors.Black };
        var result = default(RenderResult);
        slot.SetContent(bitmap, new(0, 0, validWidth, 8));
        history.Update(recorder, options);
        var firstArea = history.GetArea(size, 1);
        target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, recorder, options with { Area = firstArea, History = history }));
        history.EndFrame(result);
        Assert.AreEqual(default, result);
        foreach (var columns in new[] { validWidth + (distant ? 2 : 1), validWidth })
        {
            slot.SetContent(bitmap, new(0, 0, columns, 8));
            history.Update(recorder, options);
            var area = history.GetArea(size, 1);
            var actual = target.DrawOver<Vector4>(commands => result = renderer.Render(commands, target.Framebuffer, recorder, options with { Area = area, History = history }));
            history.EndFrame(result);
            renderer.Trim();
            var expected = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
            CollectionAssert.AreEqual(expected, actual, $"Area {area}, first pixel {actual[0]} instead of {expected[0]}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, 1e305)]
    [DataRow(PainterKind.Cpu, 1e305)]
    [DataRow(PainterKind.Gpu, 1e307)]
    [DataRow(PainterKind.Cpu, 1e307)]
    [DataRow(PainterKind.Gpu, -1.1e307)]
    [DataRow(PainterKind.Cpu, -1.1e307)]
    public void ADistantSource_InASlotStillShowsTheBorderOfTheFallback(PainterKind kind, double start)
    {
        using var texture = Device.CreateTexture(TextureDescription.Texture2D(512, 4, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        var image = new TextureImage(texture, BitmapAlpha.Opaque) { Fallback = Stripes(19001, 4) };
        texture.Dispose();
        var slot = new ImageSlot(image.Size);
        slot.SetContent(image);
        using var painter = new TestPainter(kind, 64, 4);
        var options = new ImageOptions { Source = new(start, 0, start + Math.Abs(start) * 0.1, 4), Filter = ImageFilter.Nearest };
        var direct = painter.Draw(r => r.DrawImage(image, new(0, 0, 64, 4), options));
        var throughSlot = painter.Draw(r => r.DrawImage(slot, new(0, 0, 64, 4), options));
        if (start > 0)
        {
            // The last column is white and stands alone even in the half-size copy.
            Assert.AreEqual(Vector4.One, direct[0]);
        }
        Assert.AreEqual(1f, direct[0].W);
        CollectionAssert.AreEqual(direct, throughSlot);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ALargeImage_ReleasesUnusedTexturesWithoutAnotherWrite(bool smallCopy, bool zoom)
    {
        using var painter = new Painter<Vector4>(maxImageSize: 2048, maxImageBytes: 512 << 10);
        var live = new WritableBitmap(new(1536, 128), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
        var recorder = new PictureRecorder();
        if (smallCopy)
        {
            recorder.DrawImage(live, new(0, 0, 48, 4));
        }
        else
        {
            recorder.FillRect(s_view, new ImagePattern(live));
        }
        var recordings = new List<CommandBuffer>();
        try
        {
            for (var i = 0; i < 6; i++)
            {
                using (var write = live.LockWrite(new(0, 0, 1, 1)))
                {
                    write.GetRow(0)[0] = (byte)i;
                }
                var commands = Device.CreateCommandBuffer();
                recordings.Add(commands);
                painter.Target.Record(commands, cmd => painter.Render(cmd, painter.Target.Framebuffer, recorder));
            }
            if (smallCopy)
            {
                var copy = painter.PagesOfFrame.Single();
                painter.Draw(static r => r.FillRect(s_view, Colors.Blue));
                Assert.HasCount(recordings.Count, copy.Textures); // The recordings can still be submitted
                painter.Draw(recorder);
            }
            foreach (var commands in recordings)
            {
                Device.Submit(commands).Wait();
            }
        }
        finally
        {
            foreach (var commands in recordings)
            {
                commands.Dispose();
            }
        }
        Device.WaitForIdle();
        var page = painter.PagesOfFrame.Single();
        Assert.AreEqual(smallCopy, page.Window is { IsSmallCopy: true });
        var current = page.Texture;
        if (smallCopy)
        {
            recorder.Clear();
            if (zoom)
            {
                recorder.DrawImage(live, new(0, 0, live.Width, live.Height));
            }
            else
            {
                recorder.FillRect(s_view, Colors.Blue);
            }
        }
        painter.Draw(recorder);
        Assert.IsTrue(painter.Renderer.ImageCache.Pages.Contains(page));
        Assert.AreSame(current, page.Texture);
        Assert.IsLessThanOrEqualTo(smallCopy ? 1 : 3, page.Textures.Count);
    }

    [TestMethod]
    public void ThousandsOfNarrowParts_DrawAndLeaveWithTheirImage()
    {
        using var painter = new Painter<Vector4>();
        DrawRows(painter);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        for (var i = 0; i < 120; i++)
        {
            painter.Draw(static recorder => recorder.FillRect(s_view, Colors.White));
        }
        Assert.IsEmpty(painter.Renderer.ImageCache.Pages);
        Assert.AreEqual(0, painter.Renderer.ImageCache.Bytes);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void DrawRows(Painter<Vector4> painter)
        {
            const int count = 2000;
            var bitmap = Bitmap.Create(new(512, count), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
            {
                for (var i = 0; i < count; i++)
                {
                    pixels.Slice(i * 512, 512).Fill((byte)((i & 1) * 255));
                }
            });
            var recorder = new PictureRecorder();
            for (var i = 0; i < count; i++)
            {
                var (x, y) = (i % Width, i / Width);
                recorder.DrawImage(bitmap, new(x, y, x + 1, y + 1), new ImageOptions { Source = new(0, i, 512, i + 1), Filter = ImageFilter.Nearest });
            }
            var pixels = painter.Draw(recorder);
            Assert.AreEqual(default, painter.Result);
            Assert.AreEqual(count, painter.PagesOfFrame.Count(static page => page.Window!.IsCrop && page.Texture is not null));
            for (var i = 0; i < count; i++)
            {
                Assert.AreEqual((float)(i & 1), pixels[i].X, $"Row {i}");
            }
        }
    }

    [TestMethod]
    public void ManyPartsInOneFrame_KeepTheirOwnPixels()
    {
        using var painter = new Painter<Vector4>();
        var size = new Size32(2048, 1536);
        var bitmap = CreateBitmap(8, size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        foreach (var count in new[] { 40, 8, 40 })
        {
            // Each part is so far from the others that no two of them share a window.
            var recorder = new PictureRecorder();
            for (var i = 0; i < count; i++)
            {
                recorder.DrawImage(bitmap, GetPlace(i), new ImageOptions { Source = GetPart(i) });
            }
            for (var frame = 0; frame < 2; frame++)
            {
                var pixels = painter.Draw(recorder);
                Assert.AreEqual(default, painter.Result);
                Assert.AreEqual(count, painter.PagesOfFrame.Count());
                for (var i = 0; i < count; i++)
                {
                    var (part, place) = (GetPart(i), GetPlace(i));
                    for (var j = 0; j < 36; j++)
                    {
                        var (x, y) = (j % 6, j / 6);
                        var expected = SrgbTexture.Light[bitmap.Pixels[(int)((part.Top + y) * size.Width + part.Left + x) * 4]];
                        Assert.AreEqual(expected, pixels[(int)((place.Top + y) * Width + place.Left + x)].X, 1e-6, $"Part {i} of {count}");
                    }
                }
            }
        }

        static RectF64 GetPart(int i) => new(100 + i % 8 * 256, 100 + i / 8 * 256, 106 + i % 8 * 256, 106 + i / 8 * 256);
        static RectF64 GetPlace(int i) => new(i % 8 * 8, i / 8 * 8, i % 8 * 8 + 6, i / 8 * 8 + 6);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PatternsAndNineParts_ReadAllOfTheImage(bool isLargerThanATexture)
    {
        // Above the budget, but not larger than a texture, they are as sharp as before.
        using var painter = new Painter<Vector4>(maxImageSize: isLargerThanATexture ? 512 : 1024, maxImageBytes: 1 << 20);
        using var whole = new Painter<Vector4>(maxImageSize: 1024);
        var bitmap = TestImages.CreateSmooth(new Random(9), new(1024, 768), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        foreach (var (scale, isEnlarged) in new[] { (1, true), (0.7, true), (0.05, false) })
        {
            Check(recorder => recorder.FillRect(s_view, new ImagePattern(bitmap) { TileX = ImageTile.Repeat, Transform = Matrix3x2F64.CreateTranslation(-900, -300) * Matrix3x2F64.CreateScale(scale) }), isEnlarged);
        }
        foreach (var (pixelsPerUnit, isEnlarged) in new[] { (1, true), (10, false) })
        {
            Check(recorder => recorder.DrawImage(bitmap, s_view, new() { NineSliceCenter = new(10, 10, 1014, 758), NineSlicePixelsPerUnit = pixelsPerUnit }), isEnlarged);
        }

        // One draw of each kind in the same frame
        Check(recorder =>
        {
            recorder.DrawImage(bitmap, new(-100, -100, 924, 668));
            recorder.FillRect(new(20, 0, 50, 40), new ImagePattern(bitmap) { TileX = ImageTile.Repeat, Transform = Matrix3x2F64.CreateScale(0.04) });
        }, isEnlarged: false);

        void Check(Action<PictureRecorder> draw, bool isEnlarged)
        {
            var (expected, actual) = (whole.Draw(draw), painter.Draw(draw));
            Assert.AreEqual(isLargerThanATexture && isEnlarged ? new() { ReducedBy = RenderLimitKinds.ImageSize } : default, painter.Result);
            for (var i = 0; i < expected.Length; i++)
            {
                if (Vector4.Distance(expected[i], actual[i]) is var distance && !(distance <= (isLargerThanATexture ? 0.25f : 0.001f)))
                {
                    Assert.Fail($"Pixel {i % Width}, {i / Width}: {actual[i]} and not {expected[i]}");
                }
            }
        }
    }

    [TestMethod]
    public void ScenesWithSlotsAndLayers_LookAsWithTheWholeTexture()
    {
        // The other renderer has a texture with the whole image, whose smaller levels come from the GPU. Its texture unit has shares of 1/256.
        using var painter = new Painter<Vector4>();
        using var whole = new Painter<Vector4>(maxImageSize: 4096, maxImageBytes: 256 << 20);
        ImageRenderingTests.LeaveOldMemory(painter.Renderer);
        var random = new RandomNumbers(10);
        var size = new Size32(1024, 768);
        var bitmaps = new[] { BitmapAlpha.Opaque, BitmapAlpha.Straight }.Select(alpha => TestImages.CreateSmooth(new Random(10), size, BitmapFormat.Rgba8Srgb, alpha)).ToArray();
        var windows = 0;
        for (var i = 0; i < 150; i++)
        {
            var (slot, valid) = (new ImageSlot(size), CreatePart(random, size));
            slot.SetContent(bitmaps[i % 5 / 4], i % 4 == 0 ? new(0, 0, size.Width, size.Height) : new((int)valid.Left, (int)valid.Top, (int)valid.Right, (int)valid.Bottom));
            var center = new PointF64(random.Next(valid.Left, valid.Right), random.Next(valid.Top, valid.Bottom));
            var matrix = Matrix3x2F64.CreateTranslation(-center.X, -center.Y) * Matrix3x2F64.CreateScale(Math.Pow(2, random.Next(-2.5, 1)))
                * Matrix3x2F64.CreateRotation(random.NextInt(2) * random.Next(0, 7)) * Matrix3x2F64.CreateTranslation(Width / 2, Height / 2);
            var layer = new LayerOptions { Blur = random.NextInt(3) * 1.5, Opacity = random.NextInt(2) == 0 ? 1 : 0.7 };
            var filter = i % 2 == 0 ? ImageFilter.LinearMipmap : ImageFilter.Cubic; // The others skip pixels, unless a window needs a smaller level
            void Draw(PictureRecorder recorder)
            {
                using (recorder.Clip(new RoundedRectF64(new(3, 4, 60, 44), 9)))
                using (recorder.Layer(layer))
                {
                    recorder.DrawImage(slot, new(0, 0, size.Width, size.Height), new ImageOptions { Filter = filter }, matrix);
                }
            }
            var (expected, actual) = (whole.Draw(Draw), painter.Draw(Draw));
            if (painter.Result != default)
            {
                Assert.IsGreaterThan(0, layer.Blur, "Without a blur, the visible part fits into a texture.");
                continue;
            }
            windows += painter.PagesOfFrame.Any(static page => !page.Window!.IsSmallCopy) ? 1 : 0;
            for (var pixel = 0; pixel < expected.Length; pixel++)
            {
                if (Vector4.Distance(expected[pixel], actual[pixel]) is var distance && !(distance <= 0.03f))
                {
                    Assert.Fail($"{i}, {filter}, blur {layer.Blur}, valid {valid}, {matrix}, pixel {pixel % Width}, {pixel / Width}: {actual[pixel]} and not {expected[pixel]}");
                }
            }
        }
        Assert.IsGreaterThan(80, windows);
    }

    [TestMethod]
    public void AViewThatMovesInItsWindow_AllocatesNothing()
    {
        using var painter = new Painter<uint>(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, maxImageSize: 512);
        var live = new WritableBitmap(CreateBitmap(11, new(1024, 768), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight));
        var images = new ImageSource[] { CreateBitmap(12, new(2048, 1536), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), live };
        var created = 0;
        painter.Renderer.ImageStore.TextureCreated = _ => created++;
        var recorder = new PictureRecorder();
        using var commands = Device.CreateCommandBuffer();
        Assert.AreEqual(0, AllocatedBytes.Count(DrawFrames, DrawFrames));
        var createdBefore = created;
        DrawFrames();
        Assert.AreEqual(createdBefore, created);
        GpuDevice.CheckMessages();

        void DrawFrames()
        {
            for (var frame = 0; frame < 100; frame++)
            {
                using (var writer = live.LockWrite(new(500 + frame, 300, 520 + frame, 310)))
                {
                    writer.GetRow(frame % 10).Fill((byte)frame);
                }
                recorder.Clear();
                foreach (var image in images)
                {
                    recorder.DrawImage(image, new(0, 0, 1024, 768), Matrix3x2F64.CreateTranslation(-500 - frame % 20, -290 - frame % 10));
                    recorder.DrawImage(image, new(0, 0, 32, 24));
                }
                commands.Begin(CommandBufferBeginFlags.OneTime);
                painter.Render(commands, painter.Target.Framebuffer, recorder);
                commands.End();
                Device.Submit(commands).Wait();
            }
        }
    }

    [TestMethod]
    public void Trim_ReleasesTheWorkersOfLargeImages()
    {
        using var painter = new Painter<Vector4>();
        var recorder = Record(CreateBitmap(23, new(2048, 1536), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), 1024, 768, 1.0 / 32);
        var expected = painter.Draw(recorder);
        var workers = painter.Renderer.ImageStore.Reducer;
        painter.Renderer.Trim();
        Assert.AreNotSame(workers, painter.Renderer.ImageStore.Reducer);
        AssertSame(expected, painter.Draw(recorder), new(0, 0, Width, Height), "After Trim");
    }

    [TestMethod]
    public void WindowsLeave_WhenNobodyDrawsThem()
    {
        using var painter = new Painter<Vector4>(maxImageSize: 512, maxImageBytes: 3 << 20);
        var bitmap = CreateBitmap(13, new(2048, 1536), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        for (var i = 0; i < 8; i++)
        {
            painter.Draw(Record(bitmap, 200 + i * 200, 700, 1));
            Assert.IsLessThanOrEqualTo(3L << 20, painter.Renderer.ImageCache.Bytes);
        }
        Assert.IsGreaterThan(1, painter.Renderer.ImageCache.Pages.Count);
        painter.Renderer.Trim();
        Assert.IsEmpty(painter.Renderer.ImageCache.Pages);

        // An image that is gone takes all of its windows with it.
        DrawOne(painter);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        for (var i = 0; i < 300; i++)
        {
            painter.Draw(static recorder => recorder.FillRect(s_view, Colors.White));
        }
        Assert.IsEmpty(painter.Renderer.ImageCache.Pages);
        Assert.AreEqual(0, painter.Renderer.ImageCache.Bytes);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void DrawOne(Painter<Vector4> painter)
        {
            var bitmap = CreateBitmap(14, new(2048, 1536), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            painter.Draw(recorder =>
            {
                recorder.DrawImage(bitmap, new(-500, -500, 1548, 1036));
                recorder.DrawImage(bitmap, new(0, 0, 32, 24));
            });
            Assert.HasCount(2, painter.Renderer.ImageCache.Pages);
        }
    }

    // Draws an image so that one of its pixels is in the middle of the view.
    private static PictureRecorder Record(ImageSource image, double x, double y, double scale)
    {
        var recorder = new PictureRecorder();
        recorder.DrawImage(image, new(0, 0, image.Size.Width, image.Size.Height), new ImageOptions { Filter = ImageFilter.LinearMipmap },
            Matrix3x2F64.CreateTranslation(-x, -y) * Matrix3x2F64.CreateScale(scale) * Matrix3x2F64.CreateTranslation(Width / 2, Height / 2));
        return recorder;
    }

    // Random pixels, so that a wrong one is seen. Random numbers with 16 bits are too large to compare.
    private static Bitmap CreateBitmap(int seed, Size32 size, BitmapFormat format, BitmapAlpha alpha)
    {
        var isFloat = format == BitmapFormat.RgbaF16Linear;
        var bitmap = TestImages.CreateRandom(new Random(seed), size, isFloat ? BitmapFormat.Rgba8Srgb : format, alpha);
        return isFloat ? bitmap.ConvertTo(format) : bitmap;
    }

    private static RectF64 CreatePart(RandomNumbers random, Size32 size)
    {
        var (width, height) = (random.Next(20, size.Width * 0.7), random.Next(20, size.Height * 0.7));
        var (left, top) = (random.Next(0, size.Width - width), random.Next(0, size.Height - height));
        return new(left, top, left + width, top + height);
    }

    private static void Change(RandomNumbers random, WritableBitmap image)
    {
        var (left, top) = (random.NextInt(image.Size.Width), random.NextInt(image.Size.Height));
        Change(random, image, new(left, top, Math.Min(left + 1 + random.NextInt(300), image.Size.Width), Math.Min(top + 1 + random.NextInt(300), image.Size.Height)));
    }

    private static void Change(RandomNumbers random, WritableBitmap image, Rect32 area)
    {
        using var writer = image.LockWrite(area);
        for (var y = 0; y < area.Height; y++)
        {
            writer.GetRow(y).Fill((byte)(random.NextInt(64) * 4 + 1)); // A half float with these bytes is a number
        }
    }

    private static void AssertSame<T>(T[] expected, T[] actual, Rect32 area, string text) where T : unmanaged, IEquatable<T>
    {
        for (var y = area.Top; y < area.Bottom; y++)
        {
            var first = expected.AsSpan(y * Width + area.Left, area.Width);
            var second = actual.AsSpan(y * Width + area.Left, area.Width);
            if (!MemoryMarshal.AsBytes(first).SequenceEqual(MemoryMarshal.AsBytes(second)))
            {
                var x = 0;
                while (first[x].Equals(second[x]) && x < area.Width - 1)
                {
                    x++;
                }
                Assert.Fail($"{text}, pixel {area.Left + x}, {y}: {second[x]:X} and not {first[x]:X}");
            }
        }
    }

    /// <summary>A renderer with little place for images, and its target.</summary>
    private sealed class Painter<T> : IDisposable where T : unmanaged
    {
        public Painter(PixelFormat format = PixelFormat.R32_G32_B32_A32_Float, int maxImageSize = MaxSize, long maxImageBytes = MaxBytes, GraphicsDevice? device = null)
        {
            Target = new(Width, Height, format: format, device: device);
            Renderer = new(device ?? Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageSize: maxImageSize, maxImageBytes: maxImageBytes) { HasExactPipelines = true };
        }

        public GpuTarget Target { get; }

        public VulkanRenderer Renderer { get; }

        public RenderResult Result { get; private set; }

        /// <summary>Gets the pages of images that the last frame has read.</summary>
        public IEnumerable<ImagePage> PagesOfFrame => Renderer.ImageCache.Pages.Where(Renderer.ImageCache.IsInFrame);

        public T[] Draw(Action<PictureRecorder> draw, RenderOptions options = default)
        {
            var recorder = new PictureRecorder();
            draw(recorder);
            return Draw(recorder, options);
        }

        public T[] Draw(PictureRecorder recorder, RenderOptions options = default) => Target.Draw<T>(commands => Render(commands, Target.Framebuffer, recorder, options));

        public void Render(CommandBuffer commands, Framebuffer framebuffer, PictureRecorder recorder, RenderOptions options = default)
            => Result = Renderer.Render(commands, framebuffer, recorder, options);

        /// <summary>Counts the pixels of the images that have been read for all pages that are there.</summary>
        public long CountWrittenPixels() => Renderer.ImageCache.Pages.Sum(static page => page.Texture is { WrittenArea: var area } ? (long)area.Width * area.Height : 0);

        public void Dispose()
        {
            Renderer.Dispose();
            Target.Dispose();
        }
    }
}
