using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Draws slots with the GPU, and textures of the application that say when they change.</summary>
[TestClass]
[TestCategory("Part4")]
public sealed class ImageSlotRenderingTests
{
    private const int Width = 128;
    private const int Height = 96;

    // A pixel with 16 bits for each number: a dark blue, and the brightest pink that there is.
    private const ulong Blue = 0x3C00_3800_0000_0000;
    private const ulong Pink = 0x3C00_7BFF_0000_7BFF;

    private static readonly Size32 s_size = new(Width, Height);
    private static readonly RectF64 s_all = new(0, 0, Width, Height);

    private static GraphicsDevice Device => GpuDevice.Instance;

    [TestMethod]
    [DataRow(ContentKind.Bitmap, 240)]
    [DataRow(ContentKind.LiveBitmap, 240)]
    [DataRow(ContentKind.Texture, 120)]
    [DataRow(ContentKind.LargeBitmap, 48)]
    public void PixelsOutsideOfTheValidArea_AreNeverSeen(ContentKind kind, int count)
    {
        // The pixels around the valid ones are so bright that even a very small share of one would be seen, also in a smaller copy of the image.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var (bitmapRenderer, random) = (new BitmapRenderer(), new Random((int)kind));
        var (seenByGpu, seenByCpu) = (0, 0);
        for (var i = 0; i < count; i++)
        {
            var size = (kind, i % 3) switch
            {
                (ContentKind.LargeBitmap, 0) => new Size32(20_001, random.Next(20, 41)), // Larger than a texture
                (ContentKind.LargeBitmap, 1) => new(random.Next(5, 20), 33_333),
                (ContentKind.LargeBitmap, _) => new(70_001, random.Next(5, 20)), // Larger than the renderer without a GPU can read
                (_, 0) => new(random.Next(2, 20), random.Next(2, 20)),
                (_, 1) => new(random.Next(10, 300), random.Next(10, 300)),
                _ => new(random.Next(200, 1200), random.Next(200, 800)),
            };
            var (left, top) = (random.Next(size.Width), random.Next(size.Height));
            var valid = random.Next(3) == 0 ? new(0, 0, size.Width, top + 1) : new Rect32(left, top, random.Next(left + 1, size.Width + 1), random.Next(top + 1, size.Height + 1));
            using var texture = kind == ContentKind.Texture ? CreateMarkedTexture(size, valid) : null;
            ImageSource content = texture is null ? CreateMarkedBitmap(size, valid) : new TextureImage(texture, BitmapAlpha.Opaque)
            {
                Fallback = CreateMarkedBitmap(size, valid, new(random.Next(1, size.Width + 10), random.Next(1, size.Height + 10))),
            };
            content = kind == ContentKind.LiveBitmap ? new WritableBitmap((Bitmap)content) : content;
            var slot = new ImageSlot(random.Next(2) == 0 ? size : new(random.Next(1, 500), random.Next(1, 500)));
            slot.SetContent(content, valid);

            // A corner of the valid pixels is somewhere in the target.
            var scale = 0.1 * Math.Pow(30, random.NextDouble());
            var corner = new PointF64(random.NextDouble() * Width, random.NextDouble() * Height);
            var destination = RectF64.FromSize(corner.X - (random.Next(2) == 0 ? valid.Left : valid.Right) * scale, corner.Y - (random.Next(2) == 0 ? valid.Top : valid.Bottom) * scale, size.Width * scale, size.Height * scale);
            var matrix = random.Next(2) == 0 ? Matrix3x2F64.Identity : Matrix3x2F64.CreateRotation(random.NextDouble() * 6, corner);
            var filter = (ImageFilter)random.Next(Enum.GetValues<ImageFilter>().Length);
            var picture = Record(recorder => recorder.DrawImage(slot, destination, new() { Filter = filter }, matrix));

            var message = $"Image {i}, {valid} of {size}, scale {scale}, {filter}, {(matrix.IsIdentity ? "not turned" : "turned")}";
            seenByGpu += Check(target.Draw(commands => Assert.IsTrue(renderer.Render(commands, target.Framebuffer, picture, default).IsComplete)), "GPU: " + message);
            var pixels = new byte[Width * Height * 8];
            var result = bitmapRenderer.Render(new BitmapSpan(s_size, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, pixels, Width * 8), picture, default);
            var seen = Check(ToColors(pixels), "CPU: " + message);
            // Only the 70,001-column case needs a smaller copy on the CPU. At least one row and one column must be wholly valid.
            if (size.Width > ushort.MaxValue && (!HasPair(valid.Left, valid.Right, size.Width) || !HasPair(valid.Top, valid.Bottom, size.Height)))
            {
                Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.ImageSize }, result, message);
                Assert.AreEqual(0, seen, message);
            }
            else
            {
                Assert.IsTrue(result.IsComplete, message);
            }
            seenByCpu += seen;
        }

        // Or the test shows nothing. A few valid rows of an image with a smaller copy often have no pixel of it for themselves.
        var fewest = kind == ContentKind.LargeBitmap ? count / 4 : count / 2;
        Assert.IsGreaterThan(fewest, seenByGpu);
        Assert.IsGreaterThan(fewest, seenByCpu);

        // A last pixel on its own also counts when the side is odd.
        static bool HasPair(int start, int end, int length) => (end == length && (length & 1) != 0) || (start + 1 & ~1) + 2 <= end;

        // Returns 1 if some pixels show the image.
        static int Check(Vector4[] pixels, string message)
        {
            var isSeen = 0;
            for (var i = 0; i < pixels.Length; i++)
            {
                var pixel = pixels[i];
                Assert.IsTrue(pixel is { X: 0, Y: 0 } && Math.Abs(pixel.Z - pixel.W * 0.5f) < 0.002f, $"{message}: pixel {i % Width}, {i / Width} is {pixel}");
                isSeen |= pixel.W > 0 ? 1 : 0;
            }
            return isSeen;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Slot_ShowsItsContent(bool hasDepth)
    {
        // With a depth, an opaque image hides what is below. That must not stay so when the next one is not opaque.
        using var target = new GpuTarget(Width, Height, hasDepth);
        using var rented = RendererPool.Rent(out var renderer);
        var (random, slot, outer) = (new Random(1), new ImageSlot(new(60, 40)), new ImageSlot(new(60, 40)));
        outer.SetContent(slot);
        var slots = CreatePicture(slot, outer);
        var empty = Draw(Record(static recorder => recorder.FillEllipse(s_all, Colors.Teal)));
        using var texture = CreateMarkedTexture(new(60, 40), new(0, 0, 60, 40));
        for (var i = 0; i < 12; i++)
        {
            ImageSource? content = (i % 6) switch
            {
                0 => CreateImage(random, BitmapAlpha.Opaque),
                1 or 4 => CreateImage(random, BitmapAlpha.Straight),
                2 => new WritableBitmap(CreateImage(random, BitmapAlpha.Opaque)),
                3 => new TextureImage(texture, BitmapAlpha.Opaque),
                _ => null,
            };
            slot.SetContent(content);
            CollectionAssert.AreEqual(content is null ? empty : Draw(CreatePicture(content, content)), Draw(slots), $"Content {i}");
        }

        static Picture CreatePicture(ImageSource image, ImageSource other) => Record(recorder =>
        {
            recorder.FillEllipse(s_all, Colors.Teal);
            recorder.DrawImage(image, new(10, 10, 100, 80));
            recorder.DrawImage(other, new(50, 40, 80, 60), new() { Source = new(3, 4, 50, 30), Filter = ImageFilter.Cubic, Opacity = 0.6 }, Matrix3x2F64.CreateRotation(0.2));
            recorder.DrawImage(image, new(60, 5, 125, 40), new() { NineSliceCenter = new(10, 10, 30, 20) });
            recorder.FillEllipse(new(5, 50, 60, 90), new ImagePattern(other) { TileX = ImageTile.Mirror, Transform = Matrix3x2F64.CreateRotation(1) });
        });

        Vector4[] Draw(Picture picture) => target.Draw(commands => Assert.IsTrue(renderer.Render(commands, target.Framebuffer, picture, default).IsComplete));
    }

    [TestMethod]
    public void SlotsThatContainThemselves_DrawNothing()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var (slot, outer) = (new ImageSlot(new(10, 10)), new ImageSlot(new(10, 10)));
        outer.SetContent(slot);
        var recorder = new PictureRecorder();
        recorder.DrawImage(outer, s_all);
        recorder.FillRect(s_all, new ImagePattern(slot));
        recorder.DrawImage(slot, s_all, new() { NineSliceCenter = new(2, 2, 8, 8) });
        var result = default(RenderResult);
        foreach (var content in (ImageSlot[])[slot, outer, slot])
        {
            slot.SetContent(content);
            Assert.IsTrue(Draw().All(static pixel => pixel == Vector4.Zero));
            Assert.AreEqual(RenderLimitKinds.Nesting, result.OmittedBy);
            renderer.Trim();
        }

        slot.SetContent(CreateMarkedBitmap(new(10, 10), new(0, 0, 10, 10)));
        Assert.IsTrue(Draw().All(static pixel => pixel.W == 1));
        Assert.IsTrue(result.IsComplete);

        Vector4[] Draw() => target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, recorder, default));
    }

    [TestMethod]
    public void LayersWithAMode_SeeWhereASlotIsEmpty()
    {
        // Some modes remove what is below the transparent pixels of a layer, also if the only shape in it seems to cover everything.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var (bitmapRenderer, valid) = (new BitmapRenderer(), new Rect32(20, 10, 70, 60));
        var (part, empty, cyclic) = (new ImageSlot(s_size), new ImageSlot(s_size), new ImageSlot(s_size));
        part.SetContent(CreateMarkedBitmap(s_size, valid), valid);
        cyclic.SetContent(cyclic);
        var (shown, nothing) = (CreateBlueBitmap(valid), CreateBlueBitmap(Rect32.Empty));
        foreach (var mode in Enum.GetValues<BlendMode>())
        {
            Check(mode, "a part", shown, recorder => recorder.DrawImage(part, s_all));
            Check(mode, "empty", nothing, recorder => recorder.DrawImage(empty, s_all));
            Check(mode, "cyclic", nothing, recorder => recorder.DrawImage(cyclic, s_all));
            Check(mode, "pattern", nothing, recorder => recorder.FillRect(s_all, new ImagePattern(part)));
        }

        void Check(BlendMode mode, string name, Bitmap image, Action<PictureRecorder> draw)
        {
            var (expected, actual) = (CreatePicture(recorder => recorder.DrawImage(image, s_all)), CreatePicture(draw));
            AssertSame(DrawWithGpu(expected), DrawWithGpu(actual), "GPU");
            AssertSame(DrawWithCpu(expected), DrawWithCpu(actual), "CPU");

            Picture CreatePicture(Action<PictureRecorder> draw) => Record(recorder =>
            {
                recorder.FillRect(new(10, 5, 100, 80), Colors.Red);
                using var layer = recorder.Layer(new LayerOptions { BlendMode = mode });
                draw(recorder);
            });

            void AssertSame(Vector4[] expected, Vector4[] actual, string renderer)
            {
                for (var i = 0; i < expected.Length; i++)
                {
                    Assert.IsLessThan(0.002f, Vector4.Distance(expected[i], actual[i]), $"{renderer}, {mode}, {name}: pixel {i % Width}, {i / Width} is {actual[i]} instead of {expected[i]}");
                }
            }
        }

        Vector4[] DrawWithGpu(Picture picture) => target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default));

        Vector4[] DrawWithCpu(Picture picture)
        {
            var pixels = new byte[Width * Height * 8];
            bitmapRenderer.Render(new BitmapSpan(s_size, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, pixels, Width * 8), picture, default);
            return ToColors(pixels);
        }

        // Transparent outside of the area
        static Bitmap CreateBlueBitmap(Rect32 area) => Bitmap.Create(s_size, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, area, static (pixels, area) =>
        {
            for (var y = area.Top; y < area.Bottom; y++)
            {
                MemoryMarshal.Cast<byte, ulong>(pixels).Slice(y * Width + area.Left, area.Width).Fill(Blue);
            }
        });
    }

    [TestMethod]
    public void Recordings_ShowTheContentOfTheirFrame()
    {
        // They are submitted later than the slot gets another content. Nobody else has the old ones any more.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var slot = new ImageSlot(s_size);
        var picture = Record(recorder => recorder.DrawImage(slot, s_all));
        var recordings = Enumerable.Range(1, 5).Select(i => (Commands: RecordFrame((byte)(i * 40)), Value: (byte)(i * 40))).ToArray();
        slot.SetContent(null);
        renderer.Trim();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        foreach (var (commands, value) in recordings)
        {
            var expected = (float)ExactImage.Decode(value / 255.0);
            foreach (var pixel in target.Submit<Vector4>(commands))
            {
                Assert.IsLessThan(0.002f, Vector4.Distance(new(expected, expected, expected, 1), pixel), $"{value}: {pixel}");
            }
            commands.Dispose();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        CommandBuffer RecordFrame(byte value)
        {
            slot.SetContent(Bitmap.Create(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, value, static (pixels, value) => pixels.Fill(value)));
            var commands = Device.CreateCommandBuffer();
            target.Record(commands, commands => renderer.Render(commands, target.Framebuffer, picture, default));
            return commands;
        }
    }

    [TestMethod]
    public void History_ShowsTheContentOfItsUpdate()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var random = new Random(1);
        var (first, second) = (CreateImage(random, BitmapAlpha.Opaque), CreateImage(random, BitmapAlpha.Straight));
        var slot = new ImageSlot(first.Size);
        var (picture, history, options) = (Record(recorder => recorder.DrawImage(slot, s_all)), new RedrawHistory(), new RenderOptions { Background = Colors.White });
        slot.SetContent(second);
        var shownSecond = Draw(options);
        slot.SetContent(first);
        var shownFirst = Draw(options);
        CollectionAssert.AreNotEqual(shownFirst, shownSecond);

        history.Update(picture, options);
        slot.SetContent(second);
        CollectionAssert.AreEqual(shownFirst, Draw(options with { History = history, Area = history.GetArea(s_size, 1) }));
        CollectionAssert.AreEqual(shownSecond, Draw(options));
        history.EndFrame(default);
        history.Update(picture, options);
        Assert.IsFalse(history.GetArea(s_size, 1).IsEmpty);
        CollectionAssert.AreEqual(shownSecond, Draw(options with { History = history, Area = history.GetArea(s_size, 1) }));
        history.EndFrame(default);

        // A bitmap also shows what the last update has read.
        var recorder = new PictureRecorder();
        recorder.DrawImage(slot, s_all);
        var bitmap = renderer.RenderToBitmap(picture, new(Width, Height));
        history.Update(picture, options);
        slot.SetContent(first);
        Assert.IsTrue(bitmap.Pixels.SequenceEqual(renderer.RenderToBitmap(picture, new(Width, Height), options with { Background = null, History = history }).Pixels));
        Assert.IsFalse(bitmap.Pixels.SequenceEqual(renderer.RenderToBitmap(recorder, new(Width, Height), options with { Background = null, History = history }).Pixels));
        slot.SetContent(second);
        history.Update(recorder, options);
        slot.SetContent(first);
        Assert.IsTrue(bitmap.Pixels.SequenceEqual(renderer.RenderToBitmap(recorder, new(Width, Height), options with { Background = null, History = history }).Pixels));

        Vector4[] Draw(RenderOptions options) => target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, options));
    }

    [TestMethod]
    public void ContentThatCannotBeDrawn_IsAnErrorOfItsFrameOnly()
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device);
        var texture = CreateMarkedTexture(new(10, 10), new(0, 0, 10, 10));
        var (slot, bitmapRenderer) = (new ImageSlot(new(10, 10)), new BitmapRenderer());
        var picture = Record(recorder => recorder.DrawImage(slot, s_all));
        var bitmap = CreateMarkedBitmap(new(10, 10), new(0, 0, 10, 10));
        var output = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);

        // Without a GPU, a texture needs its fallback, and after it is disposed also with one.
        slot.SetContent(new TextureImage(texture, BitmapAlpha.Opaque));
        Assert.ThrowsExactly<NotSupportedException>(() => bitmapRenderer.Render(output, picture, default));
        var expected = Draw();
        texture.Dispose();
        target.Commands.Begin();
        Assert.ThrowsExactly<ObjectDisposedException>(() => renderer.Render(target.Commands, target.Framebuffer, picture, default));
        target.Commands.Reset();

        // One that nobody sees is no error, also without a slot.
        var outside = new RectF64(Width + 50, 0, Width + 100, 50);
        var hidden = Record(recorder =>
        {
            recorder.DrawImage(slot, outside);
            recorder.DrawImage(slot.GetContent(out _)!, outside);
        });
        target.Draw(commands => Assert.IsTrue(renderer.Render(commands, target.Framebuffer, hidden, default).IsComplete));

        foreach (var content in new ImageSource[] { bitmap, new TextureImage(texture, BitmapAlpha.Opaque) { Fallback = bitmap } })
        {
            slot.SetContent(content);
            Assert.IsTrue(bitmapRenderer.Render(output, picture, default).IsComplete);
            CollectionAssert.AreEqual(expected, Draw());
        }

        Vector4[] Draw() => target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnimationOfTwoBitmaps_AllocatesNothing(bool usesHistory)
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new VulkanRenderer(Device) { HasExactPipelines = true };
        using var commands = Device.CreateCommandBuffer();
        var random = new Random(1);
        var frames = Enumerable.Range(0, 2).Select(_ => new WritableBitmap(CreateImage(random, BitmapAlpha.Straight))).ToArray();
        var (slot, outer, history) = (new ImageSlot(new(120, 80)), new ImageSlot(new(30, 20)), new RedrawHistory());
        outer.SetContent(slot);
        var picture = Record(recorder =>
        {
            recorder.DrawImage(slot, new(10, 10, 110, 90));
            recorder.DrawImage(outer, new(5, 5, 90, 80), Matrix3x2F64.CreateRotation(0.2));
        });
        var options = new RenderOptions { Background = Colors.White };
        Assert.AreEqual(0, AllocatedBytes.Count(DrawFrames, DrawFrames)); // XenoAtom.Graphics takes arrays from the pool when it writes into textures
        GpuDevice.CheckMessages();

        void DrawFrames()
        {
            for (var i = 0; i < 150; i++)
            {
                var frame = frames[i % 2];
                using (var writer = frame.LockWrite(new(5, 5, 20, 20)))
                {
                    writer.GetRow(i % 15)[0] = (byte)i;
                }
                slot.SetContent(frame, new(0, 0, 60, 1 + i % 40));
                history.Update(picture, options);
                commands.Begin(CommandBufferBeginFlags.OneTime);
                renderer.Render(commands, target.Framebuffer, picture, options with { Area = history.GetArea(s_size, 1), History = usesHistory ? history : null });
                commands.End();
                history.EndFrame(default);
                Device.Submit(commands).Wait();
            }
        }
    }

    [TestMethod]
    public void AnAreaThatGrows_CanShowALargePixelOfAFallbackAnew()
    {
        // The fallback has one pixel for ten of the texture. The fourth one comes when the area reaches its end.
        using var texture = Device.CreateTexture(TextureDescription.Texture2D(100, 50, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        var image = new TextureImage(texture, BitmapAlpha.Opaque)
        {
            UsesExplicitInvalidation = true,
            Fallback = TestImages.CreateSmooth(new(1), new(10, 5), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque),
        };
        var slot = new ImageSlot(new(100, 50));
        var picture = Record(recorder => recorder.DrawImage(slot, s_all, new() { Filter = ImageFilter.Nearest }));
        var (history, renderer, options) = (new RedrawHistory(), new BitmapRenderer(), new RenderOptions { Background = Colors.White });
        var (target, expected) = (new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque));
        for (var width = 1; width <= 100; width++)
        {
            slot.SetContent(image, new(0, 0, width, 50));
            history.Update(picture, options);
            renderer.Render(target, picture, options with { Area = history.GetArea(s_size, 1) });
            history.EndFrame(default);
            renderer.Render(expected, picture, options);
            Assert.IsTrue(expected.ToBitmap().Pixels.SequenceEqual(target.ToBitmap().Pixels), $"{width}");
        }
    }

    [TestMethod]
    public void TextureWithExplicitChanges_IsOnlyDrawnAgainAfterThem()
    {
        using var texture = Device.CreateTexture(TextureDescription.Texture2D(100, 50, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        var image = new TextureImage(texture, BitmapAlpha.Opaque) { UsesExplicitInvalidation = true };
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => image.Invalidate(new Rect32(0, 0, 101, 50)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => image.Invalidate(new Rect32(-1, 0, 10, 50)));

        var (all, slot) = (new Rect32(10, 20, 110, 70), new ImageSlot(new(100, 50)));
        slot.SetContent(image);
        foreach (var source in new ImageSource[] { image, slot })
        {
            var picture = Record(recorder => recorder.DrawImage(source, new(10, 20, 110, 70)));
            var (history, other) = (new RedrawHistory(), new RedrawHistory());
            Assert.IsTrue(Update(history).IsEverything);
            Assert.IsTrue(Update(history).IsEmpty);
            image.Invalidate(new Rect32(50, 10, 60, 20));
            image.Invalidate(new Rect32(5, 5, 5, 30)); // Empty
            AssertNear(new(60, 30, 70, 40), Update(history));
            Assert.IsTrue(Update(history).IsEmpty);

            // Another window, which has seen one change less. Nobody knows any more where the first one was.
            Assert.IsTrue(Update(other).IsEverything);
            image.Invalidate(new Rect32(0, 0, 1, 1));
            AssertNear(new(10, 20, 11, 21), Update(history));
            image.Invalidate(new Rect32(20, 30, 30, 50));
            AssertNear(new(30, 50, 40, 70), Update(history));
            AssertNear(all, Update(other));
            image.Invalidate();
            AssertNear(all, Update(other));

            // Another thread, after a frame has looked for changes: this is one of the next frame.
            Update(history);
            history.Update(picture, default);
            Task.Run(() => image.Invalidate(new Rect32(1, 2, 3, 4))).Wait();
            Assert.IsTrue(history.GetArea(new(200, 200), 1).IsEmpty);
            history.EndFrame(default);
            AssertNear(new(11, 22, 13, 24), Update(history));

            PixelArea Update(RedrawHistory history)
            {
                history.Update(picture, default);
                var area = history.GetArea(new(200, 200), 1);
                history.EndFrame(default);
                return area;
            }
        }

        // The default: each frame has new pixels.
        var always = Record(recorder => recorder.DrawImage(new TextureImage(texture, BitmapAlpha.Opaque), new(10, 20, 110, 70)));
        var last = new RedrawHistory();
        for (var i = 0; i < 3; i++)
        {
            last.Update(always, default);
            var area = last.GetArea(new(200, 200), 1);
            last.EndFrame(default);
            if (i == 0)
            {
                Assert.IsTrue(area.IsEverything);
            }
            else
            {
                AssertNear(all, area);
            }
        }

        // The filter and the edge of a shape can reach some pixels further.
        static void AssertNear(Rect32 expected, PixelArea area)
        {
            Assert.AreEqual(1, area.Count);
            Assert.IsFalse(area.IsEverything);
            Assert.IsTrue(area[0].Contains(expected) && expected.Inflate(20).Contains(area[0]), $"{area} for {expected}");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DisposedTexture_IsDrawnAgainOnce(bool hasExplicitChanges)
    {
        // From then on, everybody sees the fallback, which never changes.
        var texture = Device.CreateTexture(TextureDescription.Texture2D(100, 50, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        var image = new TextureImage(texture, BitmapAlpha.Opaque) { UsesExplicitInvalidation = hasExplicitChanges, Fallback = CreateImage(new(1), BitmapAlpha.Opaque) };
        var picture = Record(recorder => recorder.DrawImage(image, s_all));
        var history = new RedrawHistory();
        Update();
        Assert.AreEqual(hasExplicitChanges, Update().IsEmpty);
        texture.Dispose();
        Assert.IsTrue(Update().IsEverything);
        Assert.IsTrue(Update().IsEmpty);

        PixelArea Update()
        {
            history.Update(picture, default);
            var area = history.GetArea(s_size, 1);
            history.EndFrame(default);
            return area;
        }
    }

    /// <summary>What a slot has.</summary>
    public enum ContentKind
    {
        Bitmap,
        LiveBitmap,
        Texture,
        LargeBitmap,
    }

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }

    // The colors of pixels with four half floats
    private static Vector4[] ToColors(byte[] pixels)
    {
        var halves = MemoryMarshal.Cast<byte, Half>(pixels);
        var colors = new Vector4[halves.Length / 4];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = new((float)halves[i * 4], (float)halves[i * 4 + 1], (float)halves[i * 4 + 2], (float)halves[i * 4 + 3]);
        }
        return colors;
    }

    private static Bitmap CreateImage(Random random, BitmapAlpha alpha) => TestImages.CreateSmooth(random, new(60, 40), BitmapFormat.Rgba8Srgb, alpha);

    // Blue where an image is valid, and pink elsewhere. It can have another size, with the pixels that cover only blue ones being blue.
    private static Bitmap CreateMarkedBitmap(Size32 size, Rect32 valid, Size32? newSize = null)
    {
        var (columns, rows) = (GetValid(size.Width, valid.Left, valid.Right), GetValid(size.Height, valid.Top, valid.Bottom));
        var bitmapSize = newSize ?? size;
        return Bitmap.Create(bitmapSize, BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, (Columns: Resize(columns, bitmapSize.Width), Rows: Resize(rows, bitmapSize.Height)),
            static (pixels, valid) => FillMarked(MemoryMarshal.Cast<byte, ulong>(pixels), valid.Columns, valid.Rows));
    }

    // The same with all levels.
    private static Texture CreateMarkedTexture(Size32 size, Rect32 valid)
    {
        var (columns, rows) = (GetValid(size.Width, valid.Left, valid.Right), GetValid(size.Height, valid.Top, valid.Bottom));
        var levels = BitOperations.Log2((uint)Math.Max(size.Width, size.Height)) + 1;
        var texture = Device.CreateTexture(TextureDescription.Texture2D((uint)size.Width, (uint)size.Height, (uint)levels, 1, PixelFormat.R16_G16_B16_A16_Float, TextureUsage.Sampled));
        for (var level = 0; level < levels; level++)
        {
            var pixels = new ulong[columns.Length * rows.Length];
            FillMarked(pixels, columns, rows);
            Device.UpdateTexture(texture, pixels, 0, 0, 0, (uint)columns.Length, (uint)rows.Length, 1, (uint)level, 0);
            (columns, rows) = (Resize(columns, Math.Max(1, columns.Length / 2)), Resize(rows, Math.Max(1, rows.Length / 2)));
        }
        return texture;
    }

    private static bool[] GetValid(int length, int start, int end) => [.. Enumerable.Range(0, length).Select(i => i >= start && i < end)];

    private static bool[] Resize(bool[] valid, int length)
    {
        var result = new bool[length];
        for (var i = 0; i < length; i++)
        {
            var (start, end) = ((int)((long)i * valid.Length / length), (int)(((long)(i + 1) * valid.Length + length - 1) / length));
            result[i] = !valid.AsSpan(start, end - start).Contains(false);
        }
        return result;
    }

    private static void FillMarked(Span<ulong> pixels, bool[] columns, bool[] rows)
    {
        for (var y = 0; y < rows.Length; y++)
        {
            for (var x = 0; x < columns.Length; x++)
            {
                pixels[y * columns.Length + x] = columns[x] && rows[y] ? Blue : Pink;
            }
        }
    }
}
