using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests;
using XenoAtom.Drawing.Tests.Colors;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Draws the frames of a video.</summary>
[TestClass]
[TestCategory("Part6")]
public sealed class VideoImageTests
{
    private const int Width = 64;
    private const int Height = 48;

    private static readonly Size32 s_size = new(Width, Height);
    private static readonly RectF64 s_all = new(0, 0, Width, Height);

    private static GraphicsDevice Device => GpuDevice.Instance;

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void EachFormat_HasTheColorsOfTheConverter(bool hasTextures, bool hasAlpha)
    {
        var random = new Random(1);
        var profiles = new[]
        {
            ColorProfile.Srgb, ColorProfile.FromCicp(1, 1), ColorProfile.FromCicp(5, 6), ColorProfile.DisplayP3, ColorProfile.FromCicp(12, 1), ColorProfile.FromCicp(11, 13),
            ColorProfile.FromCicp(9, 1), ColorProfile.FromCicp(9, 16), ColorProfile.FromCicp(9, 18),
        };
        using var rented = RendererPool.Rent(out var renderer);
        using var target = new GpuTarget(Width, Height);
        var (count, seen) = (0, new HashSet<BitmapFormat>());
        foreach (var matrix in Enum.GetValues<VideoMatrix>())
        {
            foreach (var subsampling in Enum.GetValues<ChromaSubsampling>())
            {
                foreach (var position in Enum.GetValues<ChromaPosition>())
                {
                    foreach (var (bitDepth, usesUpperBits) in new[] { (8, false), (10, false), (10, true), (12, false), (12, true) })
                    {
                        Check(new()
                        {
                            Matrix = matrix, Subsampling = subsampling, ChromaPosition = position, BitDepth = bitDepth, UsesUpperBits = usesUpperBits,
                            IsFullRange = random.Next(2) == 0, Profile = profiles[count++ % profiles.Length],
                        });
                    }
                }
            }
        }

        CollectionAssert.AreEquivalent(new[] { BitmapFormat.Rgba8Srgb, BitmapFormat.Rgba8DisplayP3, BitmapFormat.RgbaF16Linear }, seen.ToArray());

        void Check(VideoFormat format)
        {
            var planeSize = new Size32(random.Next(1, Width + 1), random.Next(1, Height + 1));
            var (left, top) = (random.Next(planeSize.Width), random.Next(planeSize.Height));
            var visible = Rect32.FromSize(left, top, random.Next(1, planeSize.Width - left + 1), random.Next(1, planeSize.Height - top + 1));
            using var frame = TestVideo.CreateRandom(random, planeSize, format, hasPairs: random.Next(2) == 0, hasAlpha);
            var video = new VideoImage(planeSize, visible, format) { HasAlpha = hasAlpha };
            Assert.AreEqual((visible.Size, planeSize, visible, format), (video.Size, video.PlaneSize, video.VisibleArea, video.Format));
            if (hasTextures)
            {
                video.SetTextures(frame.CreateTextures(Device, extraSize: random.Next(3)));
            }
            else
            {
                video.SetPlanes(frame.Planes);
            }
            var bitmap = new WritableBitmap(visible.Size, BitmapFormat.RgbaF16Linear, hasAlpha ? BitmapAlpha.PremultipliedLinear : BitmapAlpha.Opaque);
            new VideoConverter(planeSize, visible, format).Convert(frame.Planes, bitmap);

            var (expected, actual) = (Draw(renderer, target, bitmap), Draw(renderer, target, video));
            var is8Bits = format.BitDepth == 8 && format.BitmapFormat != BitmapFormat.RgbaF16Linear;
            Assert.AreEqual(format.BitmapFormat.Colors, video.Colors);
            seen.Add(format.BitmapFormat);
            for (var i = 0; i < expected.Length; i++)
            {
                if (video.Colors == ImageColors.DisplayP3)
                {
                    // The texture has these primaries, so its steps are steps of their numbers.
                    (expected[i], actual[i]) = (ToDisplayP3(expected[i]), ToDisplayP3(actual[i]));
                }
                // The expected color was rounded twice to half floats, in the bitmap and in the target. In the numbers of Display P3, a bright green so changes a dark
                // red: by at most 0.18 of its own error, the largest factor of another channel in this matrix.
                var rounding = video.Colors == ImageColors.DisplayP3 ? 2 * 0.18 * GetLargest(expected[i]) / 2048 : 0;
                for (var channel = 0; channel < 4; channel++)
                {
                    var (first, second) = ((double)expected[i][channel], (double)actual[i][channel]);
                    if (is8Bits)
                    {
                        // The video is in a texture with 8 bits, which has the nearest number: 0.5 steps. The expected color was rounded too, to half floats:
                        // 1/4096 of it, or 0.03 steps. The rest is for the numbers with 16 bits before the curve, and for the floats of the shader.
                        // BT.601 has colors that sRGB does not have. A half float keeps them, and 8 bits have the nearest color of sRGB. The same is true for the
                        // white of cinemas and Display P3.
                        var (low, high) = (Math.Clamp(first - rounding, 0, expected[i].W), Math.Clamp(first + rounding, 0, expected[i].W));
                        first = Math.Clamp(first, 0, expected[i].W);
                        if (channel == 3)
                        {
                            (low, first, high, second) = (first * 255, first * 255, first * 255, second * 255);
                        }
                        else
                        {
                            (low, first, high) = (ExactImage.Encode(low) * 255, ExactImage.Encode(first) * 255, ExactImage.Encode(high) * 255);
                            second = SrgbTexture.GetNumber(second);
                        }
                        if (second >= low - 0.55 && second <= high + 0.55)
                        {
                            continue;
                        }
                    }

                    // Both are half floats with 11 bits, and a color near 0 can be the difference of larger ones.
                    else if (Math.Abs(first - second) <= 2e-5 + Math.Max(Math.Abs(first), GetLargest(expected[i])) / 700)
                    {
                        continue;
                    }
                    Assert.Fail($"{format}, {planeSize}, {visible}, pixel {i % Width}, {i / Width}, {channel}: {actual[i]} instead of {expected[i]}, or {second} instead of {first}");
                }
            }
        }

        static Vector4 ToDisplayP3(Vector4 color)
        {
            var (red, green, blue) = ColorReference.ToDisplayP3(color.X, color.Y, color.Z);
            return new((float)red, (float)green, (float)blue, color.W);
        }

        static float GetLargest(Vector4 color) => Math.Max(Math.Abs(color.X), Math.Max(Math.Abs(color.Y), Math.Abs(color.Z)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PinkOutsideOfTheVisibleArea_IsNeverSeen(bool hasTextures)
    {
        // A video has a gray picture in planes that are larger, as decoders give them. At all sizes, no filter and no smaller level may see what is around it.
        var (planeSize, visible) = (new Size32(96, 80), new Rect32(3, 5, 83, 72));
        using var rented = RendererPool.Rent(out var renderer);
        using var target = new GpuTarget(Width, Height);
        foreach (var subsampling in Enum.GetValues<ChromaSubsampling>())
        {
            foreach (var bitDepth in new[] { 8, 10 })
            {
                var format = new VideoFormat { Subsampling = subsampling, BitDepth = bitDepth };
                var chromaSize = format.GetChromaSize(planeSize);
                var (columns, rows, unit) = (planeSize.Width / chromaSize.Width, planeSize.Height / chromaSize.Height, 1 << (bitDepth - 8));
                using var frame = new TestVideo(planeSize, format, hasPairs: true, hasAlpha: false, (plane, x, y) =>
                {
                    var pixels = plane == 0 ? Rect32.FromSize(x, y, 1, 1) : Rect32.FromSize(x * columns, y * rows, columns, rows);
                    return unit * (pixels.IntersectsWith(visible) ? plane == 0 ? 126 : 128 : plane switch { 0 => 173, 1 => 155, _ => 190 });
                });
                var video = new VideoImage(planeSize, visible, format);
                if (hasTextures)
                {
                    video.SetTextures(frame.CreateTextures(Device));
                }
                else
                {
                    video.SetPlanes(frame.Planes);
                }
                var gray = (float)ExactImage.Decode((126 - 16) / 219.0);
                foreach (var scale in new[] { 1, 0.7, 0.5, 0.3, 0.11, 0.02 })
                {
                    foreach (var filter in new[] { ImageFilter.LinearMipmap, ImageFilter.Cubic })
                    {
                        var destination = new RectF64(0, 0, Width, Height);
                        var source = new RectF64(visible.Width - Width / scale, visible.Height - Height / scale, visible.Width, visible.Height);
                        source = scale >= 0.7 ? source : new(0, 0, visible.Width, visible.Height);
                        destination = scale >= 0.7 ? destination : new(0, 0, Math.Max(1, visible.Width * scale), Math.Max(1, visible.Height * scale));
                        var pixels = Draw(renderer, target, video, destination, new() { Source = source, Filter = filter });
                        for (var y = 0; y < (int)destination.Height; y++)
                        {
                            for (var x = 0; x < (int)destination.Width; x++)
                            {
                                Assert.IsLessThan(0.004f, Vector4.Distance(new(gray, gray, gray, 1), pixels[y * Width + x]), $"{subsampling}, {bitDepth}, {scale}, {filter}, {x}, {y}");
                            }
                        }
                    }
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.NV12, 8)]
    [DataRow(PixelFormat.P010, 10)]
    public void PlanesOfOneTexture_AreLikeTwoTextures(PixelFormat textureFormat, int bitDepth)
    {
        if (!Device.GetPixelFormatSupport(textureFormat, TextureKind.Texture2D, TextureUsage.Sampled, out var properties))
        {
            Assert.Inconclusive($"The device does not have {textureFormat}.");
        }
        var random = new Random(3);
        var format = new VideoFormat { BitDepth = bitDepth, UsesUpperBits = bitDepth > 8 };
        using var rented = RendererPool.Rent(out var renderer);
        using var target = new GpuTarget(Width, Height);
        foreach (var size in new Size32[] { new(2, 2), new(30, 18), s_size })
        {
            using var frame = TestVideo.CreateRandom(random, size, format, hasPairs: true, hasAlpha: false);
            var video = new VideoImage(size, format);
            video.SetTextures(frame.CreateTextures(Device));
            var expected = Draw(renderer, target, video);
            video.SetTextures(frame.CreatePlanarTexture(Device, textureFormat, Math.Min(2, properties.MaxArrayLayers)));
            CollectionAssert.AreEqual(expected, Draw(renderer, target, video), $"{size}");
        }
    }

    [TestMethod]
    public void TexturesFromElsewhere_AreReadOnlyByTheCommandsOfAFrame()
    {
        // The images stand for those of a decoder. XenoAtom.Graphics refuses any submission that uses them without acquiring them, such as one of the renderer.
        var description = TextureDescription.Texture2D(Width, Height, 1, 1, PixelFormat.R8_UNorm, TextureUsage.Sampled | TextureUsage.RenderTarget);
        var descriptionUV = description with { Width = Width / 2, Height = Height / 2, Format = PixelFormat.R8_G8_UNorm };
        using var imageY = Device.CreateTexture(description);
        using var imageUV = Device.CreateTexture(descriptionUV);
        using var y = Device.WrapTexture(description, imageY.Handle);
        using var uv = Device.WrapTexture(descriptionUV, imageUV.Handle);
        using var viewY = Device.CreateTextureView(y);
        using var viewUV = Device.CreateTextureView(uv);
        using var framebufferY = Device.CreateFramebuffer(new FramebufferDescription(null, y));
        using var framebufferUV = Device.CreateFramebuffer(new FramebufferDescription(null, uv));
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device);
        var (video, outside) = (new VideoImage(s_size, default), new ExternalTextureState(TextureLayout.General));
        ExternalTextureTransfer[] transfers = [new(y, outside), new(uv, outside)];
        foreach (var value in new[] { 60, 180 })
        {
            using var decoder = Device.CreateCommandBuffer();
            decoder.Begin();
            decoder.SetFramebuffer(framebufferY);
            decoder.ClearColorTarget(0, new(value / 255f, 0, 0, 1));
            decoder.SetFramebuffer(framebufferUV);
            decoder.ClearColorTarget(0, new(128 / 255f, 128 / 255f, 0, 1));
            decoder.End();
            Device.Submit(new SubmitDescription
            {
                CommandBuffers = [decoder],
                AcquiredTextures = [new(y, ExternalTextureState.Discarded), new(uv, ExternalTextureState.Discarded)],
                ReleasedTextures = transfers,
            });
            video.SetTextures(new(viewY, viewUV));

            // The second frame shows the same planes, and needs smaller levels.
            var recorder = new PictureRecorder();
            recorder.DrawImage(video, s_all);
            for (var i = 0; i < 2; i++)
            {
                target.Record(target.Commands, commands => renderer.Render(commands, target.Framebuffer, recorder, default));
                AssertGray(value, target.Submit<Vector4>(new SubmitDescription { CommandBuffers = [target.Commands], AcquiredTextures = transfers, ReleasedTextures = transfers }));
                recorder.DrawImage(video, new(0, 0, 8, 6), new() { Filter = ImageFilter.LinearMipmap });
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SmallVideos_HaveSmallerLevels(bool hasTextures)
    {
        // The same pixels in a bitmap have all levels, and a video has those that a frame needs.
        var size = new Size32(100, 80);
        var random = new Random(2);
        using var frame = TestVideo.CreateRandom(random, size, default, hasPairs: true, hasAlpha: false);
        using var nextFrame = TestVideo.CreateRandom(random, size, default, hasPairs: true, hasAlpha: false);
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device);
        var (video, bitmap, converter) = (new VideoImage(size, default), new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), new VideoConverter(size, default));
        foreach (var isNext in new[] { false, true })
        {
            var shown = isNext ? nextFrame : frame;
            if (hasTextures)
            {
                video.SetTextures(shown.CreateTextures(Device));
            }
            else
            {
                video.SetPlanes(shown.Planes);
            }
            converter.Convert(shown.Planes, bitmap);
            foreach (var scale in new[] { 1, 0.8, 0.6, 0.5, 0.4, 0.2, 0.6, 0.05 })
            {
                var destination = new RectF64(0, 0, size.Width * scale, size.Height * scale);
                var expected = Draw(renderer, target, bitmap, destination, new() { Filter = ImageFilter.LinearMipmap });
                var actual = Draw(renderer, target, video, destination, new() { Filter = ImageFilter.LinearMipmap });
                for (var i = 0; i < expected.Length; i++)
                {
                    Assert.IsLessThan(0.012f, Vector4.Distance(expected[i], actual[i]), $"{scale}, {i % Width}, {i / Width}: {actual[i]} instead of {expected[i]}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void BeforeTheFirstPlanes_ThePictureIsEmpty(bool hasAlpha)
    {
        using var rented = RendererPool.Rent(out var renderer);
        using var target = new GpuTarget(Width, Height);
        foreach (var bitDepth in new[] { 8, 10 })
        {
            var video = new VideoImage(new(30, 20), new() { BitDepth = bitDepth }) { HasAlpha = hasAlpha };
            Assert.AreEqual(!hasAlpha, video.IsOpaque);
            CollectionAssert.AreEqual(Enumerable.Repeat(hasAlpha ? default : new Vector4(0, 0, 0, 1), Width * Height).ToArray(), Draw(renderer, target, video, s_all));

            // An alpha plane is accepted only when HasAlpha is true.
            using var frame = new TestVideo(video.Size, video.Format, hasPairs: false, hasAlpha: true, (plane, _, _) => (plane is 0 or 3 ? 0 : 128) << (bitDepth - 8));
            if (hasAlpha)
            {
                video.SetPlanes(frame.Planes);
                CollectionAssert.AreEqual(Enumerable.Repeat(default(Vector4), Width * Height).ToArray(), Draw(renderer, target, video, s_all));
            }
            else
            {
                Assert.ThrowsExactly<ArgumentException>(() => video.SetPlanes(frame.Planes));
                Assert.ThrowsExactly<ArgumentException>(() => video.SetTextures(frame.CreateTextures(Device)));
                CollectionAssert.AreEqual(Enumerable.Repeat(new Vector4(0, 0, 0, 1), Width * Height).ToArray(), Draw(renderer, target, video, s_all));
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Recordings_KeepTheirFrame(bool hasTextures)
    {
        // They are submitted later than the video goes on, and not in their order.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var video = new VideoImage(s_size, default);
        var picture = Record(video, s_all);
        var frames = new List<TestVideo>();
        var recordings = Enumerable.Range(1, 6).Select(i => (Commands: RecordFrame(i * 30), Value: i * 30)).ToArray();
        foreach (var (commands, value) in recordings.OrderBy(static recording => recording.Value % 60))
        {
            AssertGray(value, target.Submit<Vector4>(commands));
            commands.Dispose();
        }
        frames.ForEach(static frame => frame.Dispose());

        CommandBuffer RecordFrame(int value)
        {
            var frame = CreateGray(s_size, value);
            frames.Add(frame);
            var commands = Device.CreateCommandBuffer();
            target.Record(commands, commands =>
            {
                // Another frame in the same commands, which nobody sees at the end
                Set(value / 2);
                renderer.Render(commands, target.Framebuffer, picture, default);
                Set(value);
                renderer.Render(commands, target.Framebuffer, picture, default);
                renderer.Render(commands, target.Framebuffer, picture, default);
            });
            return commands;

            void Set(int value)
            {
                var other = CreateGray(s_size, value);
                frames.Add(other);
                if (hasTextures)
                {
                    video.SetTextures(other.CreateTextures(Device));
                }
                else
                {
                    video.SetPlanes(other.Planes);
                }
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PlanesOnTheGpu_CanBeWrittenByTheSameCommands(bool isSubmittedLater)
    {
        // A decoder writes the same textures for each frame. What counts is what they have when the GPU executes the commands of the renderer.
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device);
        using var frame = CreateGray(s_size, 0);
        using var decoderCommands = Device.CreateCommandBuffer();
        var textures = frame.CreateTextures(Device, usage: TextureUsage.RenderTarget);
        using var framebuffer = Device.CreateFramebuffer(new FramebufferDescription(null, textures.Y!.Target));
        var video = new VideoImage(s_size, default);
        var picture = Record(video, s_all);
        video.SetTextures(textures);
        foreach (var value in new[] { 200, 40, 90 })
        {
            // Also without another call of SetPlanes, because nothing else is recorded again.
            AssertGray(value, target.Draw(commands =>
            {
                if (isSubmittedLater)
                {
                    renderer.Render(commands, target.Framebuffer, picture, default);
                    decoderCommands.Begin();
                    Decode(decoderCommands, value);
                    decoderCommands.End();
                    Device.Submit(decoderCommands);
                }
                else
                {
                    Decode(commands, value);
                    commands.SetFramebuffer(target.Framebuffer);
                    renderer.Render(commands, target.Framebuffer, picture, default);
                }
            }));
        }

        void Decode(CommandBuffer commands, int value)
        {
            commands.SetFramebuffer(framebuffer);
            commands.ClearColorTarget(0, new(value / 255f, 0, 0, 1));
        }
    }

    [TestMethod]
    public void PlanesWrittenBetweenTwoFrames_AreConvertedAgain()
    {
        // Both frames are in the same recording, so the second one uses the texture of the first one. The picture image needs other levels than the frame.
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device);
        using var frame = CreateGray(s_size, 0);
        var textures = frame.CreateTextures(Device, usage: TextureUsage.RenderTarget);
        using var framebuffer = Device.CreateFramebuffer(new FramebufferDescription(null, textures.Y!.Target));
        var (video, created) = (new VideoImage(s_size, default), 0);
        video.SetTextures(textures);
        renderer.ImageStore.TextureCreated = _ => created++;
        var recorder = new PictureRecorder();
        recorder.DrawImage(video, s_all);
        recorder.DrawImage(video, new(0, 0, 8, 6), new() { Filter = ImageFilter.LinearMipmap });
        recorder.DrawImage(new PictureImage(Record(video, s_all), s_all, s_size), new(32, 0, 64, 24));
        var picture = recorder.Finish();
        AssertGray(180, target.Draw(commands =>
        {
            foreach (var value in new[] { 60, 180 })
            {
                commands.SetFramebuffer(framebuffer);
                commands.ClearColorTarget(0, new(value / 255f, 0, 0, 1));
                commands.SetFramebuffer(target.Framebuffer);
                renderer.Render(commands, target.Framebuffer, picture, default);
            }
        }));
        Assert.AreEqual(3, created); // One for the video, one for the picture image, and a larger one in its place once a frame needs its smaller levels
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AVideoWithOneColor_NeedsNoMoreLevels(bool hasTextures)
    {
        // The place of the color is in the same number as the level, and far from 0 after some gradients.
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device);
        using var frame = CreateGray(s_size, 200);
        var (video, textures, recorder) = (new VideoImage(s_size, default), new List<ImageTexture>(), new PictureRecorder());
        renderer.ImageStore.TextureCreated = textures.Add;
        if (hasTextures)
        {
            video.SetTextures(frame.CreateTextures(Device));
        }
        else
        {
            video.SetPlanes(frame.Planes);
        }
        for (var i = 0; i < 9; i++)
        {
            recorder.FillRect(s_all, new LinearGradient(new(0, 0), new(i + 1, 0), [new(0, Colors.Red), new(0.5, Colors.Lime), new(1, Colors.Blue)]));
        }
        recorder.DrawImage(video, s_all, new() { TintColor = Color.FromLinear(0, 0.5f, 1) });
        var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        Assert.IsLessThan(0.001f, Vector4.Distance(new(0, 0.5f, 1, 1), pixels[5 * Width + 5]));
        Assert.AreEqual(1, textures.Single().WrittenLevels);
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void SmallerLevels_AreAddedToTheFrame()
    {
        // The first recording is submitted last, and reads the texture that gets more levels until then.
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device);
        using var frame = CreateGray(s_size, 200);
        using var nextFrame = CreateGray(s_size, 90);
        using var late = Device.CreateCommandBuffer();
        var (video, textures) = (new VideoImage(s_size, default), new List<ImageTexture>());
        renderer.ImageStore.TextureCreated = textures.Add;
        video.SetPlanes(frame.Planes);
        target.Record(late, commands => renderer.Render(commands, target.Framebuffer, Record(video, s_all), default));
        Assert.AreEqual(1, textures.Single().WrittenLevels);
        var pixels = Draw(renderer, target, video, new(0, 0, 8, 6), new() { Filter = ImageFilter.LinearMipmap });
        AssertGray(200, [pixels[0], pixels[5 * Width + 7]]);
        Assert.AreEqual(4, textures.Single().WrittenLevels);
        AssertGray(200, target.Submit<Vector4>(late));

        // A new frame only has the levels that it needs.
        video.SetPlanes(nextFrame.Planes);
        AssertGray(90, Draw(renderer, target, video, s_all));
        Assert.AreEqual(1, textures.MaxBy(static texture => texture.Revision)!.WrittenLevels);
    }

    [TestMethod]
    public void AFrame_NeverShowsTwoPictures()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var video = new VideoImage(new(200, 100), default);
        var recorder = new PictureRecorder();
        for (var i = 0; i < 4; i++)
        {
            recorder.DrawImage(video, new(i * Width / 4.0, 0, (i + 1) * Width / 4.0, Height)); // Each one with another part of the time
        }
        var picture = recorder.Finish();
        var frames = Enumerable.Range(0, 4).Select(i => CreateGray(video.Size, 40 + i * 50)).ToArray();
        video.SetPlanes(frames[0].Planes);
        var isDone = false;
        var decoder = Task.Run(() =>
        {
            for (var i = 0; !Volatile.Read(ref isDone); i++)
            {
                video.SetPlanes(frames[i % frames.Length].Planes);
            }
        });

        // Until several frames of the other thread were seen, which can take a while on a busy computer
        var (seen, start) = (new HashSet<Vector4>(), Stopwatch.GetTimestamp());
        try
        {
            for (var i = 0; i < 100 || seen.Count < 3; i++)
            {
                var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default));
                Assert.AreEqual(1, pixels.Distinct().Count());
                seen.Add(pixels[0]);
                Assert.IsLessThan(30, Stopwatch.GetElapsedTime(start).TotalSeconds);
            }
        }
        finally
        {
            Volatile.Write(ref isDone, true);
            decoder.Wait();
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WithAHistory_TheFrameOfItsUpdateIsDrawn(bool hasTextures)
    {
        // Another thread can show the next planes at any time. This frame has those of the update, and the next update finds the others.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var (video, history, options) = (new VideoImage(s_size, default), new RedrawHistory(), new RenderOptions { Background = Colors.White });
        var picture = Record(video, s_all);
        var frames = new[] { 60, 120, 180, 220 }.Select(static value => CreateGray(s_size, value)).ToArray();
        var textures = frames.Select(frame => hasTextures ? frame.CreateTextures(Device) : default).ToArray();
        Set(0);
        for (var i = 0; i < 12; i++)
        {
            history.Update(picture, options);
            Set(i + 1);
            if (i % 3 == 0)
            {
                Set(i + 2); // One that nobody ever sees
                Set(i + 1);
            }
            var area = history.GetArea(s_size, 1);
            Assert.IsTrue(area.IsEverything || (area.Count == 1 && area[0] == new Rect32(Point32.Zero, s_size)), $"{i}: {area}");
            AssertGray(60 * (i % 4) + (i % 4 == 3 ? 40 : 60), target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, options with { History = history, Area = area })));
            history.EndFrame(default);
        }

        // Without new planes, nothing changes.
        history.Update(picture, options);
        Assert.IsFalse(history.GetArea(s_size, 1).IsEmpty);
        history.EndFrame(default);
        history.Update(picture, options);
        Assert.IsTrue(history.GetArea(s_size, 1).IsEmpty);
        history.EndFrame(default);
        foreach (var frame in frames)
        {
            frame.Dispose();
        }

        void Set(int index)
        {
            if (hasTextures)
            {
                video.SetTextures(textures[index % textures.Length]);
            }
            else
            {
                video.SetPlanes(frames[index % frames.Length].Planes);
            }
        }
    }

    [TestMethod]
    public void WithTwoHistories_TheFramesAreUsedAgain()
    {
        // Two windows have a frame each, both draw another one, and then all of them are free at the same time.
        using var frame = CreateGray(s_size, 100);
        var (video, first, second) = (new VideoImage(s_size, default), new RedrawHistory(), new RedrawHistory());
        var (picture, empty, tables) = (Record(video, s_all), new PictureRecorder().Finish(), new[] { new FrameSlots(), new FrameSlots() });
        Assert.AreEqual(0, AllocatedBytes.Count(ShowFrames, ShowFrames));

        void ShowFrames()
        {
            for (var i = 0; i < 10; i++)
            {
                video.SetPlanes(frame.Planes);
                first.Update(picture, default);
                video.SetPlanes(frame.Planes);
                second.Update(picture, default);
                video.SetPlanes(frame.Planes);
                foreach (var slots in tables)
                {
                    slots.Get(video);
                }
                video.SetPlanes(frame.Planes);
                foreach (var slots in tables)
                {
                    slots.Clear();
                }
                first.Update(empty, default);
                second.Update(empty, default);
            }
        }
    }

    [TestMethod]
    [DataRow(false, ImageTile.None)]
    [DataRow(false, ImageTile.Repeat)]
    [DataRow(true, ImageTile.None)]
    [DataRow(true, ImageTile.Repeat)]
    public void InSlotsPicturesAndPatterns_AVideoIsAsABitmap(bool hasTextures, ImageTile tile)
    {
        // The picture image is drawn before the frame, and needs other levels of the video than this.
        var random = new Random(5);
        var size = new Size32(60, 40);
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device);
        var (video, bitmap, converter) = (new VideoImage(size, default), new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), new VideoConverter(size, default));
        var (picture, expectedPicture) = (Create(video), Create(bitmap));
        for (var i = 0; i < 4; i++)
        {
            using var frame = TestVideo.CreateRandom(random, size, default, hasPairs: true, hasAlpha: false);
            if (hasTextures)
            {
                video.SetTextures(frame.CreateTextures(Device));
            }
            else
            {
                video.SetPlanes(frame.Planes);
            }
            converter.Convert(frame.Planes, bitmap);
            for (var j = 0; j < 2; j++)
            {
                RenderResult result = default;
                var expected = target.Draw(commands => renderer.Render(commands, target.Framebuffer, expectedPicture, default));
                var actual = target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, picture, default));
                Assert.IsTrue(result.IsComplete);
                for (var k = 0; k < expected.Length; k++)
                {
                    Assert.IsLessThan(0.012f, Vector4.Distance(expected[k], actual[k]), $"{i}, {j}, {k % Width}, {k / Width}: {actual[k]} instead of {expected[k]}");
                }
            }
        }

        Picture Create(ImageSource image)
        {
            var slot = new ImageSlot(new(30, 20));
            slot.SetContent(image, new(6, 4, 48, 40));
            var (inner, outer) = (new PictureRecorder(), new PictureRecorder());
            inner.DrawImage(image, new(0, 0, 12, 8));
            inner.DrawImage(slot, new(12, 0, 24, 8));
            outer.DrawImage(new PictureImage(inner.Finish(), new(0, 0, 24, 8), new(24, 8)), new(0, 0, 24, 8));
            outer.DrawImage(slot, new(30, 0, 60, 20));
            outer.FillRect(new(0, 20, 64, 48), new ImagePattern(image) { TileX = tile, TileY = tile, Transform = Matrix3x2F64.CreateScale(0.4) });
            return outer.Finish();
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PicturesWithAVideo_AllocateNothing(bool hasTextures)
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device) { HasExactPipelines = true };
        var random = new Random(6);
        var (video, history, options) = (new VideoImage(s_size, default), new RedrawHistory(), new RenderOptions { Background = Colors.White });
        var frames = Enumerable.Range(0, 5).Select(_ => TestVideo.CreateRandom(random, s_size, default, hasPairs: true, hasAlpha: false)).ToArray();
        var textures = frames.Select(frame => hasTextures ? frame.CreateTextures(Device) : default).ToArray();
        var picture = Record(new PictureImage(Record(video, s_all), s_all, s_size), new(0, 0, 32, 24));
        var recorder = new PictureRecorder();
        recorder.Draw(picture);
        recorder.DrawImage(video, new(32, 24, 40, 30)); // From a small level, which the picture does not need
        picture = recorder.Finish();
        var created = 0;
        renderer.ImageStore.TextureCreated = _ => created++;
        Assert.AreEqual(0, CountAllocations(DrawFrame, 150));
        Assert.AreEqual(3, created); // One for the video, one for the picture image, and a larger one in its place once a frame needs its smaller levels
        GpuDevice.CheckMessages();
        foreach (var frame in frames)
        {
            frame.Dispose();
        }

        void DrawFrame(CommandBuffer commands, int index)
        {
            if (hasTextures)
            {
                video.SetTextures(textures[index % textures.Length]);
            }
            else
            {
                video.SetPlanes(frames[index % frames.Length].Planes);
            }
            history.Update(picture, options);
            renderer.Render(commands, target.Framebuffer, picture, options with { History = history, Area = history.GetArea(s_size, 1) });
            history.EndFrame(default);
        }
    }

    [TestMethod]
    [DataRow(false, 8, 1.0)]
    [DataRow(false, 10, 0.3)]
    [DataRow(true, 8, 0.3)]
    [DataRow(true, 10, 1.0)]
    public void NextFrames_AllocateNothing(bool hasTextures, int bitDepth, double scale)
    {
        // A decoder on the GPU goes around with many textures.
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device) { HasExactPipelines = true };
        var format = new VideoFormat { BitDepth = bitDepth, Profile = bitDepth == 8 ? ColorProfile.Srgb : ColorProfile.FromCicp(9, 16) };
        var random = new Random(3);
        var video = new VideoImage(s_size, format) { HasAlpha = true };
        var frames = Enumerable.Range(0, 12).Select(i => TestVideo.CreateRandom(random, s_size, format, hasPairs: true, hasAlpha: true)).ToArray();
        var textures = frames.Select(frame => hasTextures ? frame.CreateTextures(Device) : default).ToArray();
        var picture = Record(video, new(0, 0, Width * scale, Height * scale));
        Assert.AreEqual(0, CountAllocations(DrawFrame, 300));
        GpuDevice.CheckMessages();
        foreach (var frame in frames)
        {
            frame.Dispose();
        }

        // Each frame of the video is there for two frames.
        void DrawFrame(CommandBuffer commands, int index)
        {
            if (index % 2 == 0 && hasTextures)
            {
                video.SetTextures(textures[index / 2 % textures.Length]);
            }
            else if (index % 2 == 0)
            {
                video.SetPlanes(frames[index / 2 % frames.Length].Planes);
            }
            renderer.Render(commands, target.Framebuffer, picture, default);
        }
    }

    [TestMethod]
    public void OnlyNewPlanes_AreAChange()
    {
        using var first = CreateGray(new(20, 10), 50);
        using var second = CreateGray(new(20, 10), 100);
        var video = new VideoImage(new(20, 10), default) { Fallback = TestImages.CreateSmooth(new(1), new(2, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque) };
        var slot = new ImageSlot(new(40, 20));
        slot.SetContent(video);
        var picture = Record(slot, new(10, 10, 50, 30));
        var (history, options) = (new RedrawHistory(), new RenderOptions { Background = Colors.White });
        Assert.IsTrue(Update().IsEverything);
        Assert.IsTrue(Update().IsEmpty);
        video.SetPlanes(first.Planes);
        AssertAll();
        video.SetPlanes(first.Planes);
        video.SetPlanes(second.Planes);
        AssertAll();

        // Without its textures, the fallback is there, which does not change.
        var textures = second.CreateTextures(Device);
        video.SetTextures(textures);
        AssertAll();
        second.Dispose();
        AssertAll();

        PixelArea Update()
        {
            history.Update(picture, options);
            var area = history.GetArea(s_size, 1);
            history.EndFrame(default);
            return area;
        }

        void AssertAll()
        {
            var area = Update();
            Assert.AreEqual(1, area.Count);
            Assert.IsTrue(area[0].Contains(new Rect32(10, 10, 50, 30)) && new Rect32(8, 8, 52, 32).Contains(area[0]), $"{area[0]}");
            Assert.IsTrue(Update().IsEmpty);
        }
    }

    [TestMethod]
    public void WithoutThePlanes_TheFallbackIsDrawn()
    {
        var fallback = TestImages.CreateRandom(new Random(1), new(30, 20), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device);
        using var otherDevice = Device.Adapter.CreateDevice();
        var expected = Draw(renderer, target, fallback, s_all);
        foreach (var isDisposed in new[] { true, false })
        {
            using var frame = CreateGray(new(60, 40), 100);
            var textures = frame.CreateTextures(isDisposed ? Device : otherDevice);
            var (video, other) = (new VideoImage(new(60, 40), default) { Fallback = fallback }, new VideoImage(new(60, 40), default));
            video.SetTextures(textures);
            other.SetTextures(textures);
            if (isDisposed)
            {
                AssertGray(100, Draw(renderer, target, video, s_all));
                frame.Dispose();
                Assert.ThrowsExactly<ObjectDisposedException>(() => video.SetTextures(textures));
            }
            Assert.IsFalse(video.IsOpaque);
            CollectionAssert.AreEqual(expected, Draw(renderer, target, video, s_all));
            var exception = Assert.Throws<Exception>(() => Draw(renderer, target, other, s_all));
            Assert.AreEqual(isDisposed ? typeof(ObjectDisposedException) : typeof(NotSupportedException), exception.GetType());
            target.Commands.Reset();

            // The next frame can come from memory again.
            using var next = CreateGray(new(60, 40), 180);
            other.SetPlanes(next.Planes);
            AssertGray(180, Draw(renderer, target, other, s_all));
        }

        // A renderer without a GPU
        var bitmap = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        Assert.ThrowsExactly<NotSupportedException>(() => new BitmapRenderer().Render(bitmap, Record(new VideoImage(new(4, 4), default), s_all), default));
        Assert.IsTrue(new BitmapRenderer().Render(bitmap, Record(new VideoImage(new(4, 4), default) { Fallback = fallback }, s_all), default).IsComplete);
    }

    [TestMethod]
    public void AVideoLargerThanATexture_IsOmitted()
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device);
        var size = new Size32((int)Device.Adapter.Limits.MaxTextureSize + 2, 2);
        var picture = Record(new VideoImage(size, default), s_all);
        RenderResult result = default;
        var pixels = target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, picture, default));
        Assert.AreEqual(RenderLimitKinds.Memory, result.OmittedBy);
        CollectionAssert.AreEqual(new Vector4[Width * Height], pixels);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void AVideoWithoutMemory_ComesBack(bool hasTextures, bool failsForCurves)
    {
        var (hasMemory, size) = (false, new Size32(1024, 600));
        using var device = Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = resource =>
            {
                // The curves have 65,536 floats. A plane of a texture is as large as the target of the video, but the shader does not write to it.
                if (!hasMemory && (failsForCurves ? resource is DeviceBuffer { SizeInBytes: 65536 * sizeof(float), Usage: BufferUsage.StructuredBufferReadOnly }
                    : resource is Texture { Width: 1024, Height: 600 } texture && (texture.Usage & TextureUsage.Storage) != 0))
                {
                    throw new GraphicsException("There is no memory.");
                }
            },
        });
        using var target = new GpuTarget(Width, Height, device: device);
        using var renderer = new VulkanRenderer(device);
        using var frame = CreateGray(size, 235);
        var video = new VideoImage(size, new() { Profile = ColorProfile.FromCicp(1, 1) });
        if (hasTextures)
        {
            video.SetTextures(frame.CreateTextures(device));
        }
        else
        {
            video.SetPlanes(frame.Planes);
        }
        var (picture, result) = (Record(video, s_all), default(RenderResult));
        var pixels = target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, picture, default));
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Memory }, result);
        CollectionAssert.AreEqual(new Vector4[Width * Height], pixels);

        hasMemory = true;
        pixels = target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, picture, default));
        Assert.IsTrue(result.IsComplete);
        AssertGray(235, pixels);
    }

    [TestMethod]
    public void WhatAnImageWithoutMemoryHides_HasAllItsLevels()
    {
        // The parts of the image take all paints that are left, so the small draw of the video is not there. Without the image, there is a place for it, and it
        // needs smaller levels than the frame did before.
        using var device = Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = static resource =>
            {
                if (resource is Texture { Width: 300, Height: 200 })
                {
                    throw new GraphicsException("There is no memory.");
                }
            },
        });
        using var target = new GpuTarget(Width, Height, device: device);
        using var renderer = new VulkanRenderer(device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxBufferSize: (1 + PaintTable.PaintsOfParts) * (uint)Unsafe.SizeOf<GpuPaint>());
        using var frame = CreateGray(s_size, 200);
        var (video, textures, result) = (new VideoImage(s_size, default), new List<ImageTexture>(), default(RenderResult));
        renderer.ImageStore.TextureCreated = textures.Add;
        video.SetPlanes(frame.Planes);
        var recorder = new PictureRecorder();
        recorder.DrawImage(video, s_all);
        recorder.DrawImage(Bitmap.Create(new(300, 200), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(byte.MaxValue)), s_all, new() { NineSliceCenter = new(1, 1, 299, 199) });
        recorder.DrawImage(video, new(0, 0, 8, 6), new() { Filter = ImageFilter.LinearMipmap });
        var picture = recorder.Finish();
        var pixels = target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, picture, default));
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Memory }, result);
        AssertGray(200, [pixels[0], pixels[5 * Width + 7], pixels[^1]]);
        Assert.AreEqual(4, textures.Single().WrittenLevels);
    }

    [TestMethod]
    public void Curves_AreCreatedOnce()
    {
        var curves = new List<DeviceBuffer>();
        using var device = Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = resource =>
            {
                if (resource is DeviceBuffer { SizeInBytes: 65536 * sizeof(float), Usage: BufferUsage.StructuredBufferReadOnly } buffer)
                {
                    curves.Add(buffer);
                }
            },
        });

        // Twelve videos have curves of their own, and the others share one.
        using (var target = new GpuTarget(Width, Height, device: device))
        using (var renderer = new VulkanRenderer(device))
        {
            using var frame = CreateGray(new(4, 4), 235);
            var recorder = new PictureRecorder();
            for (var i = 0; i < 16; i++)
            {
                var video = new VideoImage(new(4, 4), new() { Profile = i < 12 ? CreateProfile(2 + i * 0.1) : ColorProfile.FromCicp(1, 1) });
                video.SetPlanes(frame.Planes);
                recorder.DrawImage(video, new(i * 4, 0, i * 4 + 4, Height));
            }
            var picture = recorder.Finish();
            for (var i = 0; i < 3; i++)
            {
                AssertGray(235, target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default)));
            }
            Assert.HasCount(13, curves);
            renderer.Trim();
            Assert.IsTrue(curves.TrueForAll(static buffer => buffer.IsDisposed));
            curves.Clear();
            AssertGray(235, target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default)));
            Assert.HasCount(13, curves);
        }

        // With ever new profiles, the old ones leave.
        curves.Clear();
        using (var images = new ImageWriter(device))
        using (var pipelines = new PipelineSet<VideoPipelines>(i => new(device, hasRollOff: i != 0), 2, isChain: false))
        using (var writer = new VideoWriter(device, images, pipelines))
        {
            for (var i = 1; i <= 200; i++)
            {
                writer.Prepare(new() { Profile = CreateProfile(1 + i * 0.01) }, i);
            }
            Assert.HasCount(200, curves);
            Assert.IsLessThan(130, curves.Count(static buffer => !buffer.IsDisposed));
        }
        Assert.IsTrue(curves.TrueForAll(static buffer => buffer.IsDisposed));

        static ColorProfile CreateProfile(double gamma)
        {
            var curve = ToneCurve.CreateGamma(gamma);
            return ColorProfile.Create("test", [curve, curve, curve], ColorSpaceMatrix.DisplayP3ToSrgb);
        }
    }

    [TestMethod]
    public void AVideo_IsNotKeptAlive()
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device);
        var video = Create();
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(video.TryGetTarget(out _));

        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference<VideoImage> Create()
        {
            using var frame = CreateGray(s_size, 100);
            var video = new VideoImage(s_size, default);
            video.SetTextures(frame.CreateTextures(Device));
            Draw(renderer, target, video, s_all);
            Draw(renderer, target, TestImages.CreateSmooth(new(1), new(2, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), s_all);
            return new(video);
        }
    }

    [TestMethod]
    public void WrongArguments_AreRefused()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new VideoImage(new(0, 1), default));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new VideoImage(new(5, 3), new(0, 0, 6, 3), default));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new VideoImage(new(1, 1), new() { Matrix = (VideoMatrix)4 }));
        Assert.ThrowsExactly<ArgumentException>(static () => new VideoImage(new(1, 1), new() { Profile = ColorProfile.FromCicp(2, 2) }));

        var size = new Size32(16, 10);
        var video = new VideoImage(size, default);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => video.SetPlanes(default(VideoPlanes)));
        Assert.ThrowsExactly<ArgumentException>(() => video.SetTextures(default(VideoTextures)));
        using var usual = CreateGray(size, 100);
        using var small = CreateGray(new(14, 10), 100);
        using var deep = TestVideo.CreateRandom(new Random(1), size, new() { BitDepth = 10 }, hasPairs: true, hasAlpha: false);
        using var three = TestVideo.CreateRandom(new Random(1), size, default, hasPairs: false, hasAlpha: true);
        using var otherDevice = Device.Adapter.CreateDevice();
        using var elsewhere = CreateGray(size, 100);
        var (right, planes) = (usual.CreateTextures(Device), three.CreateTextures(Device));
        Assert.IsFalse(default(VideoTextures).HasPairs);
        Assert.IsTrue(right.HasPairs);
        Assert.IsFalse(planes.HasPairs);
        Assert.ThrowsExactly<ArgumentNullException>(() => new VideoTextures(null!, right.U!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new VideoTextures(right.Y!, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new VideoTextures(null!, planes.U!, planes.V!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new VideoTextures(planes.Y!, null!, planes.V!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new VideoTextures(planes.Y!, planes.U!, null!));

        video.SetTextures(right);
        Assert.ThrowsExactly<ArgumentException>(() => video.SetTextures(planes));
        Assert.ThrowsExactly<ArgumentException>(() => video.SetTextures(right with { Alpha = planes.Alpha }));

        var videoWithAlpha = new VideoImage(size, default) { HasAlpha = true };
        videoWithAlpha.SetTextures(right);
        videoWithAlpha.SetTextures(planes);
        videoWithAlpha.SetTextures(right with { Alpha = planes.Alpha });

        foreach (var wrong in new[]
                 {
                     small.CreateTextures(Device), deep.CreateTextures(Device), new(right.Y!, planes.U!), new(right.U!, right.U!),
                     new(planes.Y!, planes.U!, right.U!), new(right.Y!, elsewhere.CreateTextures(otherDevice).U!), right with { Alpha = right.U }, right with { Alpha = small.CreateTextures(Device).Y },
                 })
        {
            Assert.ThrowsExactly<ArgumentException>(() => videoWithAlpha.SetTextures(wrong));
        }
        using var unsampled = Device.CreateTexture(TextureDescription.Texture2D(16, 10, 1, 1, PixelFormat.R8_UNorm, TextureUsage.RenderTarget));
        using var layers = Device.CreateTexture(TextureDescription.Texture2D(16, 10, 1, 2, PixelFormat.R8_UNorm, TextureUsage.Sampled));
        using var layersView = Device.CreateTextureView(layers);
        Assert.ThrowsExactly<ArgumentException>(() => video.SetTextures(new VideoTextures(layersView, right.U!)));

        // One layer of several is right.
        using var layerView = Device.CreateTextureView(new TextureViewDescription(layers, 0, 1, 1, 1));
        video.SetTextures(new VideoTextures(layerView, right.U!));
    }

    // Black is 0 and white is 255 in these frames.
    // Draws frames, and counts what the last ones allocate.
    private static long CountAllocations(Action<CommandBuffer, int> draw, int count)
    {
        // XenoAtom.Graphics has a few recordings for the commands of a frame and for those that write into textures. They come back in the order in which the
        // GPU has finished them, and each one allocates its lists when it does something for the first time. This can happen late, but not in each run.
        using var commands = Device.CreateCommandBuffer();
        var allocated = 1L;
        for (var i = 0; i < 10 && allocated != 0; i++)
        {
            allocated = AllocatedBytes.Count(DrawFrames, DrawFrames);
        }
        return allocated;

        void DrawFrames()
        {
            for (var i = 0; i < count; i++)
            {
                commands.Begin(CommandBufferBeginFlags.OneTime);
                draw(commands, i);
                commands.End();
                Device.Submit(commands).Wait();
            }
        }
    }

    private static TestVideo CreateGray(Size32 size, int value) => new(size, new() { IsFullRange = true }, hasPairs: true, hasAlpha: false, (plane, _, _) => plane == 0 ? value : 128);

    private static void AssertGray(int value, Vector4[] pixels)
    {
        // The videos have the limited range, so less than black is black.
        var expected = Math.Clamp(Math.Round((value - 16) * 255 / 219.0), 0, 255);
        foreach (var pixel in pixels)
        {
            var (red, green, blue) = (SrgbTexture.GetNumber(pixel.X), SrgbTexture.GetNumber(pixel.Y), SrgbTexture.GetNumber(pixel.Z));
            var worst = Math.Max(Math.Abs(red - expected), Math.Max(Math.Abs(green - expected), Math.Abs(blue - expected)));
            Assert.IsTrue(worst < 0.1 && Math.Abs(pixel.W - 1) < 0.001, $"{value}: {red}, {green}, {blue} with an alpha of {pixel.W} instead of {expected}");
        }
    }

    private static Picture Record(ImageSource image, RectF64 destination, ImageOptions options = default)
    {
        var recorder = new PictureRecorder();
        recorder.DrawImage(image, destination, options);
        return recorder.Finish();
    }

    // With its own size
    private static Vector4[] Draw(VulkanRenderer renderer, GpuTarget target, ImageSource image) => Draw(renderer, target, image, new(0, 0, image.Size.Width, image.Size.Height));

    private static Vector4[] Draw(VulkanRenderer renderer, GpuTarget target, ImageSource image, RectF64 destination, ImageOptions options = default)
    {
        var picture = Record(image, destination, options);
        return target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default));
    }
}
