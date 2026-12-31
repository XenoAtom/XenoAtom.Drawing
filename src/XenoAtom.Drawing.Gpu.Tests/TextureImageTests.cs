using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests;

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>Draws textures of the application.</summary>
[TestClass]
[TestCategory("Part2")]
internal sealed class TextureImageTests
{
    private const int Width = 64;
    private const int Height = 48;

    private static readonly RectF64 s_all = new(0, 0, Width, Height);

    private static GraphicsDevice Device => GpuDevice.Instance;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheSamePicture_ShowsWhatEachFrameWrites(bool isInTheSameCommands)
    {
        using var target = new GpuTarget(Width, Height);
        using var view = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var viewFramebuffer = Device.CreateFramebuffer(new FramebufferDescription(null, view));
        using var renderer = new GpuRenderer(Device);
        using var viewCommands = Device.CreateCommandBuffer();
        var recorder = new PictureRecorder();
        recorder.DrawImage(new TextureImage(view, BitmapAlpha.PremultipliedLinear), s_all);
        var picture = recorder.Finish();
        foreach (var color in new[] { Colors.Red, Colors.Teal.WithAlpha(0.5f), Colors.White, Colors.Transparent })
        {
            var pixels = target.Draw(commands =>
            {
                if (isInTheSameCommands)
                {
                    DrawView(commands, color);
                    commands.SetFramebuffer(target.Framebuffer);
                    renderer.Render(commands, target.Framebuffer, picture, default);
                }
                else
                {
                    // The view is submitted later than the picture is recorded, but before the picture is submitted.
                    renderer.Render(commands, target.Framebuffer, picture, default);
                    viewCommands.Begin();
                    DrawView(viewCommands, color);
                    viewCommands.End();
                    Device.Submit(viewCommands);
                }
            });
            foreach (var pixel in pixels)
            {
                Assert.IsLessThan(0.01f, Vector4.Distance(color.ToPremultiplied(), pixel), $"{color}: {pixel}");
            }
        }

        // Another renderer draws the 3D view as a picture.
        void DrawView(CommandBuffer commands, Color color)
        {
            commands.SetFramebuffer(viewFramebuffer);
            commands.ClearColorTarget(0, default);
            recorder.Clear();
            recorder.FillRect(s_all, color);
            renderer.Render(commands, viewFramebuffer, recorder, default);
        }
    }

    [TestMethod]
    [DataRow("image")]
    [DataRow("pattern")]
    [DataRow("picture")]
    [DataRow("layer")]
    [DataRow("mode")]
    [DataRow("blur")]
    [DataRow("matrix")]
    [DataRow("backdrop")]
    [DataRow("seamless")]
    public void CommandsThatWriteATexture_CanBeSubmittedLateTwiceOrNever(string place)
    {
        // Each command buffer writes the texture and then draws the same picture, which shows it somewhere inside. So whenever it is submitted, the picture
        // has its own color, whatever was recorded or submitted meanwhile.
        using var target = new GpuTarget(Width, Height);
        using var view = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var viewFramebuffer = Device.CreateFramebuffer(new FramebufferDescription(null, view));
        using var renderer = new GpuRenderer(Device);
        RgbaFloat[] colors = [RgbaFloat.Red, RgbaFloat.Green, RgbaFloat.Blue, RgbaFloat.White, RgbaFloat.Yellow];
        var picture = CreatePicture(new TextureImage(view, BitmapAlpha.Opaque), place);
        var recordings = Array.ConvertAll(colors, _ => Device.CreateCommandBuffer());
        for (var i = 0; i < colors.Length; i++)
        {
            target.Record(recordings[i], commands =>
            {
                commands.SetFramebuffer(viewFramebuffer);
                commands.ClearColorTarget(0, colors[i]);
                renderer.Render(commands, target.Framebuffer, picture, default);
            });
        }
        foreach (var i in Enumerable.Repeat(new[] { 3, 0, 2 }, GpuTarget.SubmitCount).SelectMany(static list => list)) // Never 1 and 4
        {
            var color = colors[i];
            byte[] bytes = [(byte)(color.R * 255), (byte)(color.G * 255), (byte)(color.B * 255), 255];
            var bitmap = Bitmap.Create(new(Width, Height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, bytes, static (pixels, bytes) =>
            {
                for (var j = 0; j < pixels.Length; j++)
                {
                    pixels[j] = bytes[j % 4];
                }
            });
            var pixels = target.Submit<Vector4>(recordings[i]);
            using var rented = RendererPool.Rent(out var other);
            var expected = target.Draw(commands => other.Render(commands, target.Framebuffer, CreatePicture(bitmap, place), default));
            Assert.IsGreaterThan(0.1f, expected.Max(pixel => pixel.W));
            for (var j = 0; j < pixels.Length; j++)
            {
                var difference = Vector4.Abs(expected[j] - pixels[j]);
                Assert.IsLessThan(1e-3f, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)), $"{color}, pixel {j}: {expected[j]}, {pixels[j]}");
            }
        }
        Array.ForEach(recordings, commands => commands.Dispose());
        GpuDevice.CheckMessages();

        static Picture CreatePicture(ImageSource image, string place)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, Width, Height / 2), Colors.Gray);
            var part = new RectF64(5, 6, Width - 7.5, Height - 8);
            switch (place)
            {
                case "pattern":
                    recorder.FillEllipse(part, new ImagePattern(image));
                    break;
                case "picture":
                    recorder.DrawImage(image, part);
                    var inner = recorder.Finish();
                    recorder.Draw(inner, Matrix3x2F64.CreateScale(0.5));
                    var outer = recorder.Finish();
                    recorder.Draw(outer, Matrix3x2F64.CreateTranslation(8, 4));
                    break;
                case "layer" or "mode" or "blur" or "matrix" or "seamless":
                    var options = place switch
                    {
                        "mode" => new LayerOptions { BlendMode = BlendMode.Multiply },
                        "blur" => new() { Blur = 3 },
                        "matrix" => new() { ColorMatrix = ColorMatrix.CreateSaturation(0.5f) },
                        "seamless" => new() { IsSeamless = true },
                        _ => new() { Opacity = 0.5 },
                    };
                    using (recorder.Layer(options))
                    {
                        recorder.DrawImage(image, part);
                        recorder.FillRect(new(20, 10, 30, 20), Colors.Orange);
                    }
                    break;
                case "backdrop":
                    recorder.DrawImage(image, part);
                    recorder.DrawBackdrop(new RectF64(10, 10, 50, 30), new Backdrop { Blur = 4 });
                    break;
                default:
                    recorder.DrawImage(image, part);
                    break;
            }
            return recorder.Finish();
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void Texture_IsDrawnAsABitmapWithTheSamePixels(int maxTextures)
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = new GpuRenderer(Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxTextures);
        var random = new Random(1);
        foreach (var (format, bitmapFormat) in new[]
                 {
                     (PixelFormat.R8_G8_B8_A8_UNorm_SRgb, BitmapFormat.Rgba8Srgb), (PixelFormat.B8_G8_R8_A8_UNorm_SRgb, BitmapFormat.Bgra8Srgb), (PixelFormat.R16_G16_B16_A16_Float, BitmapFormat.RgbaF16Linear),
                 })
        {
            var bytes = TestImages.CreateRandom(random, new(40, 30), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            var bitmap = bytes.ConvertTo(bitmapFormat);
            using var texture = CreateTexture(format, bitmap.Size, bitmap);
            var other = TestImages.CreateRandom(random, new(300, 5), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
            var (expected, pixels) = (Draw(bitmap, other), Draw(new TextureImage(texture, BitmapAlpha.Opaque), other));
            for (var i = 0; i < pixels.Length; i++)
            {
                // The bitmap is at another place, in a larger texture. So the place of a pixel in the texture is rounded in another way, and its
                // share can be in the next of the 256 steps of the texture unit, once for the columns and once for the rows.
                var difference = Vector4.Abs(pixels[i] - expected[i]);
                Assert.IsLessThan(2.01f / 256, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)), $"{format}, pixel {i % Width}, {i / Width}: {pixels[i]} and not {expected[i]}");
            }
        }

        // The texture has one level, so nothing gets smaller here.
        Vector4[] Draw(ImageSource image, Bitmap other)
        {
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, new(0, 0, 60, 40), new() { NineSliceCenter = new(10, 10, 30, 20) });
            recorder.DrawImage(other, new(0, 0, Width, 10));
            recorder.FillEllipse(new(5, 5, 60, 45), new ImagePattern(image) { TileX = ImageTile.Mirror, Transform = Matrix3x2F64.CreateRotation(1) });
            recorder.DrawImage(image, new(3, 3, 43, 43), new() { Filter = ImageFilter.Cubic, Opacity = 0.5f });
            return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        }
    }

    [TestMethod]
    [DataRow(BitmapAlpha.Opaque)]
    [DataRow(BitmapAlpha.PremultipliedEncoded)]
    public void ATextureWith10Bits_CanHaveBothOrders(BitmapAlpha alpha)
    {
        using var target = new GpuTarget(8, 1);
        using var renderer = new GpuRenderer(Device);
        var random = new Random(1);
        var (red, blue) = (new uint[8], new uint[8]);
        for (var i = 0; i < red.Length; i++)
        {
            var (first, green, last) = ((uint)random.Next(1024), (uint)random.Next(1024), (uint)random.Next(1024));
            (red[i], blue[i]) = (3u << 30 | last << 20 | green << 10 | first, 3u << 30 | first << 20 | green << 10 | last);
        }
        var pixels = Draw(PixelFormat.R10_G10_B10_A2_UNorm, red);
        CollectionAssert.AreEqual(pixels, Draw(PixelFormat.B10_G10_R10_A2_UNorm, blue));
        for (var i = 0; i < red.Length; i++)
        {
            var value = (red[i] & 1023) / 1023.0;
            Assert.AreEqual(alpha == BitmapAlpha.Opaque ? value : ExactImage.Decode(value), pixels[i].X, 0.002);
        }

        Vector4[] Draw(PixelFormat format, uint[] numbers)
        {
            using var texture = Device.CreateTexture(TextureDescription.Texture2D(8, 1, 1, 1, format, TextureUsage.Sampled));
            Device.UpdateTexture(texture, numbers, 0, 0, 0, 8, 1, 1, 0, 0);
            var recorder = new PictureRecorder();
            recorder.DrawImage(new TextureImage(texture, alpha), new(0, 0, 8, 1), new() { Filter = ImageFilter.Nearest });
            return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        }
    }

    [TestMethod]
    [DataRow(float.NaN)]
    [DataRow(65504f)]
    public void PixelsBesideTheSource_AreNeverRead(float beside)
    {
        // Many sources of one dark color, and all pixels that have a part of something else would be seen, also with a very small share. The size of
        // the texture is not a power of two, so the places in it are rounded.
        const int levels = 4;
        var size = new Size32(1400, 1000);
        var random = new RandomNumbers(6);
        var sources = new List<Rect32>();
        for (var y = 0; y + 50 <= size.Height; y += 50)
        {
            for (var x = 0; x + 50 <= size.Width; x += 50)
            {
                sources.Add(Rect32.FromSize(x + random.NextInt(10), y + random.NextInt(10), 1 + random.NextInt(sources.Count % 3 == 0 ? 3 : 40), 1 + random.NextInt(sources.Count % 5 == 0 ? 3 : 40)));
            }
        }
        using var texture = Device.CreateTexture(TextureDescription.Texture2D((uint)size.Width, (uint)size.Height, levels, 1, PixelFormat.R16_G16_B16_A16_Float, TextureUsage.Sampled));
        for (var level = 0; level < levels; level++)
        {
            var (width, height) = (size.Width >> level, size.Height >> level);
            var pixels = new Half[width * height * 4];
            Array.Fill(pixels, (Half)beside);
            foreach (var source in sources)
            {
                // Only the pixels of the level that have nothing else
                var last = (1 << level) - 1;
                for (var y = (source.Top + last) >> level; y < source.Bottom >> level; y++)
                {
                    var start = (source.Left + last) >> level;
                    pixels.AsSpan((y * width + start) * 4, Math.Max(0, (source.Right >> level) - start) * 4).Fill((Half)0.0625f);
                }
            }
            Device.UpdateTexture(texture, pixels, 0, 0, 0, (uint)width, (uint)height, 1, (uint)level, 0);
        }

        using var target = new GpuTarget(Width, Height);
        using var renderer = new GpuRenderer(Device);
        var image = new TextureImage(texture, BitmapAlpha.PremultipliedLinear);
        var recorder = new PictureRecorder();
        for (var i = 0; i < sources.Count; i++)
        {
            // Larger, smaller, and with its own size. The target is all inside of it, so each pixel has the same color.
            var filter = (ImageFilter)(i % 4);
            var source = sources[i];
            var matrix = i % 3 == 0 ? Matrix3x2F64.CreateRotation(random.Next(0, 6), new(Width / 2, Height / 2)) : Matrix3x2F64.Identity;
            var destination = (i % 5) switch
            {
                0 => RectF64.FromSize(Width / 2, Height / 2, source.Width, source.Height),
                1 => RectF64.FromSize(Width / 2, Height / 2, Math.Max(1, source.Width / 3), Math.Max(1, source.Height / 5)),
                _ => new(-20, -30, Width + 20, Height + 30),
            };
            recorder.Clear();
            recorder.DrawImage(image, destination, new() { Source = source, Filter = filter }, matrix);
            var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            Assert.Contains(static pixel => pixel.X > 0, pixels);
            foreach (var pixel in pixels)
            {
                // Coverage makes all four numbers smaller.
                Assert.IsTrue(pixel.X is >= 0 and <= 0.0626f && Vector4.Distance(pixel, new(pixel.X)) < 1e-4f, $"Source {i}, {source} into {destination}, {filter}: {pixel}");
            }
        }
    }

    [TestMethod]
    public void Views_ChooseTheFormatAndTheLevel()
    {
        // The largest level is black, and the next one is gray.
        using var texture = Device.CreateTexture(TextureDescription.Texture2D(8, 8, 2, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled | TextureUsage.MutableFormat));
        Device.UpdateTexture(texture, [.. Enumerable.Repeat(new ColorRgba8(0, 0, 0, 255), 64)], 0, 0, 0, 8, 8, 1, 0, 0);
        Device.UpdateTexture(texture, [.. Enumerable.Repeat(new ColorRgba8(128, 128, 128, 255), 16)], 0, 0, 0, 4, 4, 1, 1, 0);
        using var linear = Device.CreateTextureView(new TextureViewDescription(texture, PixelFormat.R8_G8_B8_A8_UNorm, 1, 1, 0, 1));
        using var encoded = Device.CreateTextureView(new TextureViewDescription(texture, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, 1, 1, 0, 1));
        using var target = new GpuTarget(Width, Height);
        using var renderer = new GpuRenderer(Device);
        Assert.AreEqual(new Size32(8, 8), new TextureImage(texture, BitmapAlpha.Opaque).Size);
        Assert.AreEqual(new Size32(4, 4), new TextureImage(linear, BitmapAlpha.Opaque).Size);
        Assert.IsNull(new TextureImage(texture, BitmapAlpha.Opaque).View);
        Assert.AreSame(linear, new TextureImage(linear, BitmapAlpha.Opaque).View);
        Assert.IsFalse(new TextureImage(texture, BitmapAlpha.Opaque).UsesExplicitInvalidation);
        Assert.IsTrue(new TextureImage(texture, BitmapAlpha.Opaque) { UsesExplicitInvalidation = true }.UsesExplicitInvalidation);
        Check(0, new TextureImage(texture, BitmapAlpha.Opaque), s_all);
        Check(128 / 255.0, new TextureImage(linear, BitmapAlpha.Opaque), s_all);
        Check(ExactImage.Decode(128 / 255.0), new TextureImage(encoded, BitmapAlpha.Opaque), s_all);

        // Half of the size: the next level
        Check(128 / 255.0, new TextureImage(texture, BitmapAlpha.Opaque), new(0, 0, 4, 4));

        void Check(double expected, TextureImage image, RectF64 rect)
        {
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, rect);
            var pixel = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default))[Width + 1];
            Assert.IsLessThan(0.003f, Vector4.Distance(new((float)expected, (float)expected, (float)expected, 1), pixel), $"{image}: {pixel} and not {expected}");
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    public void PixelsMultipliedAfterEncoding_AreThoseOfTheBitmap(PixelFormat format)
    {
        // A page with WebGL has such pixels, in a format without sRGB. The format changes nothing here. With each filter and tile, turned or not, and as a tint.
        var random = new Random(5);
        var bytes = TestImages.CreateRandom(random, new(20, 14), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var bitmap = bytes.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded);
        using var texture = CreateTexture(format, bitmap.Size, bitmap);
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var image = new TextureImage(texture, BitmapAlpha.PremultipliedEncoded);
        foreach (var filter in Enum.GetValues<ImageFilter>())
        {
            for (var i = 0; i < 6; i++)
            {
                var matrix = i % 2 == 0 ? Matrix3x2F64.Identity : Matrix3x2F64.CreateRotation(0.3, new(30, 20));
                var options = new ImageOptions { Filter = filter, TintColor = i == 4 ? Colors.Teal : null, Opacity = i == 5 ? 0.5 : 1 };
                var (expected, pixels) = (Draw(bitmap), Draw(image));
                for (var j = 0; j < pixels.Length; j++)
                {
                    var difference = Vector4.Abs(pixels[j] - expected[j]);
                    Assert.IsLessThan(0.012f, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)), $"{filter}, {i}, pixel {j}: {pixels[j]} and not {expected[j]}");
                }

                Vector4[] Draw(ImageSource source)
                {
                    // Smaller copies come from the program for a texture, and from the renderer for a bitmap, so the image never gets smaller here.
                    var recorder = new PictureRecorder();
                    recorder.DrawImage(source, i < 2 ? new(3, 4, 23, 18) : new(3, 4, 55, 40), options, matrix);
                    recorder.FillEllipse(new(20, 10, 60, 46), new ImagePattern(source) { Filter = filter, TileX = (ImageTile)(i % 4), TileY = ImageTile.Repeat, Transform = Matrix3x2F64.CreateScale(1.4) });
                    return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, new() { BlendSpace = i % 3 == 0 ? BlendSpace.EncodedSrgb : BlendSpace.Linear }));
                }
            }
        }

        // The formula, for one pixel: half transparent red of 200 has the number 100.
        using var one = CreateTexture(format, new(1, 1), new Bitmap(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded, [100, 0, 0, 128]));
        var simple = new PictureRecorder();
        simple.DrawImage(new TextureImage(one, BitmapAlpha.PremultipliedEncoded), s_all);
        var color = target.Draw(commands => renderer.Render(commands, target.Framebuffer, simple, default))[0];
        var exact = Color.FromSrgb(199, 0, 0).WithAlpha(128 / 255f).ToPremultiplied();
        Assert.IsLessThan(0.003f, Vector4.Distance(exact, color), $"{color} and not {exact}");
    }

    [TestMethod]
    public void EncodedProducts_UseAllTenBitsOfAChannelReadAsAlpha()
    {
        // A view reads the same number for white and alpha. At one step in ten bits the product is smaller than any nonzero byte.
        using var texture = Device.CreateTexture(TextureDescription.Texture2D(1, 1, 1, 1, PixelFormat.R10_G10_B10_A2_UNorm, TextureUsage.Sampled));
        Device.UpdateTexture(texture, new uint[] { 1 | (1 << 10) | (1 << 20) }, 0, 0, 0, 1, 1, 1, 0, 0);
        using var view = Device.CreateTextureView(new TextureViewDescription(texture)
        {
            Swizzle = new(TextureComponent.Identity, TextureComponent.Identity, TextureComponent.Identity, TextureComponent.Red),
        });
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.DrawImage(new TextureImage(view, BitmapAlpha.PremultipliedEncoded), s_all);
        var color = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default))[0];
        Assert.IsLessThan(0.00001f, Vector4.Distance(new(1f / 1023), color), $"{color}");
    }

    [TestMethod]
    public void EncodedProducts_KeepTheAlphaSeparateWithAnSrgbView()
    {
        const BitmapAlpha alpha = BitmapAlpha.PremultipliedEncoded;
        using var texture = Device.CreateTexture(TextureDescription.Texture2D(1, 1, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled | TextureUsage.MutableFormat));
        var description = new TextureViewDescription(texture, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, 0, 1, 0, 1);
        description.Swizzle = new(TextureComponent.Blue, TextureComponent.Identity, TextureComponent.Red, TextureComponent.Identity);
        using var colors = Device.CreateTextureView(description);
        Assert.AreEqual(alpha, new TextureImage(colors, alpha).Alpha);

        description.Swizzle = new(TextureComponent.Alpha, TextureComponent.Identity, TextureComponent.Identity, TextureComponent.Red);
        using var swapped = Device.CreateTextureView(description);
        Assert.ThrowsExactly<ArgumentException>(() => new TextureImage(swapped, alpha));
        using var numbers = Device.CreateTextureView(new TextureViewDescription(texture) { Swizzle = description.Swizzle });
        Assert.AreEqual(alpha, new TextureImage(numbers, alpha).Alpha);
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    public void EncodedProducts_UseTheAverageLightOfTheNextLevel(PixelFormat format)
    {
        // Black and white with the same alpha. Their average has half the light of white, or 188 in sRGB and 94 after multiplication.
        using var texture = Device.CreateTexture(TextureDescription.Texture2D(8, 8, 2, 1, format, TextureUsage.Sampled));
        var pixels = new ColorRgba8[64];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = i % 2 == 0 ? new(128, 128, 128, 128) : new(0, 0, 0, 128);
        }
        Device.UpdateTexture(texture, pixels, 0, 0, 0, 8, 8, 1, 0, 0);
        Device.UpdateTexture(texture, [.. Enumerable.Repeat(new ColorRgba8(94, 94, 94, 128), 16)], 0, 0, 0, 4, 4, 1, 1, 0);
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.DrawImage(new TextureImage(texture, BitmapAlpha.PremultipliedEncoded), new(0, 0, 4, 4), new() { Filter = ImageFilter.LinearMipmap });
        var color = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default))[Width + 1];
        Assert.IsLessThan(0.005f, Vector4.Distance(new(0.25f, 0.25f, 0.25f, 128 / 255f), color), $"{color}");
    }

    [TestMethod]
    public void WhatCannotBeDrawn_IsRefused()
    {
        using var good = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm);
        using var layers = Device.CreateTexture(TextureDescription.Texture2D(8, 8, 1, 2, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        using var layer = Device.CreateTextureView(new TextureViewDescription(layers, 0, 1, 1, 1));
        using var bothLayers = Device.CreateTextureView(new TextureViewDescription(layers));
        using var gray = CreateTexture(PixelFormat.R8_UNorm);
        using var numbers = Device.CreateTexture(TextureDescription.Texture2D(8, 8, 1, 1, PixelFormat.R8_G8_B8_A8_UInt, TextureUsage.Sampled));
        using var notSampled = Device.CreateTexture(TextureDescription.Texture2D(8, 8, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.RenderTarget));
        using var samples = Device.CreateTexture(TextureDescription.Texture2D(8, 8, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.RenderTarget | TextureUsage.Sampled, TextureSampleCount.Count4));
        using var volume = Device.CreateTexture(TextureDescription.Texture3D(8, 8, 8, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        Assert.ThrowsExactly<ArgumentNullException>(() => new TextureImage((Texture)null!, BitmapAlpha.Opaque));
        Assert.ThrowsExactly<ArgumentNullException>(() => new TextureImage((TextureView)null!, BitmapAlpha.Opaque));
        Assert.ThrowsExactly<ArgumentException>(() => new TextureImage(good, BitmapAlpha.Straight));
        Assert.ThrowsExactly<ArgumentException>(() => new TextureImage(good, (BitmapAlpha)17));
        Assert.ThrowsExactly<ArgumentException>(() => new TextureImage(bothLayers, BitmapAlpha.Opaque));
        foreach (var texture in new[] { layers, gray, numbers, notSampled, samples, volume })
        {
            Assert.ThrowsExactly<ArgumentException>(() => new TextureImage(texture, BitmapAlpha.Opaque), $"{texture.Format}, {texture.Kind}, {texture.SampleCount}");
        }
        Assert.IsTrue(new TextureImage(layer, BitmapAlpha.Opaque).IsOpaque);
        Assert.IsFalse(new TextureImage(layer, BitmapAlpha.PremultipliedLinear).IsOpaque);
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void TheTargetItself_IsRefused()
    {
        using var texture = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var framebuffer = Device.CreateFramebuffer(new FramebufferDescription(null, texture));
        using var renderer = new GpuRenderer(Device);
        using var commands = Device.CreateCommandBuffer();
        var recorder = new PictureRecorder();
        recorder.DrawImage(new TextureImage(texture, BitmapAlpha.Opaque), s_all);
        commands.Begin();
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, framebuffer, recorder, default));
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, framebuffer, recorder, new() { IsPrecise = true }));

        // Also where the picture does not show it itself, but another one in it, or a layer whose pixels the target gets later.
        var inner = recorder.Finish();
        using (recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            recorder.Draw(inner);
        }
        inner = recorder.Finish();
        recorder.Draw(inner);
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, framebuffer, recorder, default));
        commands.End();
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void Cubic_UsesTheRangeOfTheImageThatIsDrawn()
    {
        // The cubic goes beyond black and white. An unused fallback with a wider range must not change its colors.
        using var target = new GpuTarget(8, 1);
        using var renderer = new GpuRenderer(Device);
        var blackAndWhite = Bitmap.Create(new(2, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels[4..].Fill(255));
        using var texture = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm, blackAndWhite.Size, blackAndWhite);
        var image = new TextureImage(texture, BitmapAlpha.Opaque);
        var fallback = blackAndWhite.ConvertTo(BitmapFormat.RgbaF16Linear);
        CollectionAssert.AreEqual(Draw(image), Draw(new TextureImage(texture, BitmapAlpha.Opaque) { Fallback = fallback }));

        using var other = CreateTexture(PixelFormat.R16_G16_B16_A16_Float);
        other.Dispose();
        CollectionAssert.AreEqual(Draw(blackAndWhite), Draw(new TextureImage(other, BitmapAlpha.Opaque) { Fallback = blackAndWhite }));

        Vector4[] Draw(ImageSource source)
        {
            var recorder = new PictureRecorder();
            recorder.DrawImage(source, new(0, 0, 8, 1), new() { Filter = ImageFilter.Cubic });
            return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        }
    }

    [TestMethod]
    [DataRow(44, 30, true)]
    [DataRow(50, 14, false)]
    public void Fallback_AnExactSourceEdgeExcludesItsNeighbor(int width, int fallbackWidth, bool rightHalf)
    {
        // The middle of both images is a whole pixel. Rounding the scale first can put it a little to either side.
        using var target = new GpuTarget(Width, 1);
        using var renderer = new GpuRenderer(Device);
        using var texture = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm, new(width, 1));
        texture.Dispose();
        var fallback = Bitmap.Create(new(fallbackWidth, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, rightHalf,
            static (pixels, right) => (right ? pixels[(pixels.Length / 2)..] : pixels[..(pixels.Length / 2)]).Fill(255));
        var source = RectF64.FromSize(rightHalf ? width / 2 : 0, 0, width / 2, 1);
        var recorder = new PictureRecorder();
        recorder.DrawImage(new TextureImage(texture, BitmapAlpha.Opaque) { Fallback = fallback }, new(0, 0, Width, 1), new() { Source = source });
        var colors = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        Assert.IsTrue(colors.All(static color => Vector4.Distance(color, Vector4.One) < 0.001f));
    }

    [TestMethod]
    public void WithoutTheTexture_TheFallbackIsDrawn()
    {
        var fallback = TestImages.CreateRandom(new Random(1), new(30, 20), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        using var target = new GpuTarget(Width, Height);
        using var renderer = new GpuRenderer(Device);
        using var otherDevice = Device.Adapter.CreateDevice();
        var otherTexture = otherDevice.CreateTexture(TextureDescription.Texture2D(300, 200, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        var texture = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm, new(300, 200));
        texture.Dispose();

        // The source is in pixels of the texture, which has 10 times as many as the bitmap.
        var expected = Draw(fallback, new(20, 10, 25, 15));
        foreach (var other in new[] { texture, otherTexture })
        {
            var source = new RectF64(200, 100, 250, 150);
            CollectionAssert.AreEqual(expected, Draw(new TextureImage(other, BitmapAlpha.Opaque) { Fallback = fallback }, source));
            Assert.IsFalse(new TextureImage(other, BitmapAlpha.Opaque) { Fallback = fallback }.IsOpaque);
            var exception = Assert.Throws<Exception>(() => Draw(new TextureImage(other, BitmapAlpha.Opaque), source));
            Assert.AreEqual(other == texture ? typeof(ObjectDisposedException) : typeof(NotSupportedException), exception.GetType());
            target.Commands.Reset();
        }

        // The next frame is right.
        CollectionAssert.AreEqual(expected, Draw(fallback, new(20, 10, 25, 15)));
        otherTexture.Dispose();

        Vector4[] Draw(ImageSource image, RectF64 source)
        {
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, s_all, new() { Source = source });
            return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        }
    }

    [TestMethod]
    public void AFailedBinding_DoesNotKeepTheTexturesForTheNextFrame()
    {
        using var target = new GpuTarget(1, 1);
        using var renderer = new GpuRenderer(Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxTextures: 1);
        using var texture = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm);
        var white = Bitmap.Create(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(255));
        var recorder = new PictureRecorder();
        recorder.DrawImage(new TextureImage(texture, BitmapAlpha.PremultipliedLinear), s_all); // For an opaque one, the renderer has a view that is not disposed
        recorder.DrawImage(white, s_all);

        // Dispose the application texture after the frame is built, before its resources are bound.
        renderer.ImageStore.TextureCreated = _ => texture.Dispose();
        target.Commands.Begin();
        Assert.ThrowsExactly<ObjectDisposedException>(() => Render(target.Commands));
        target.Commands.Reset();
        renderer.ImageStore.TextureCreated = null;

        recorder.Clear();
        recorder.DrawImage(white, s_all);
        Assert.AreEqual(Vector4.One, target.Draw(Render)[0]);

        void Render(CommandBuffer commands) => renderer.Render(commands, target.Framebuffer, recorder, default);
    }

    [TestMethod]
    public void ARecording_KeepsATextureThatIsDisposed()
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = new GpuRenderer(Device);
        var white = Bitmap.Create(new(Width, Height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(255));
        var texture = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm, white.Size, white);
        var recorder = new PictureRecorder();
        recorder.DrawImage(new TextureImage(texture, BitmapAlpha.Opaque), s_all);
        target.Record(target.Commands, commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        texture.Dispose();
        CollectionAssert.AreEqual(Enumerable.Repeat(Vector4.One, Width * Height).ToArray(), target.Submit<Vector4>(target.Commands));
    }

    [TestMethod]
    public void Cache_DoesNotKeepTheImageAlive()
    {
        using var texture = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm);
        var cache = new ImageCache(4096, maxBytes: 1);
        var image = AddImages(cache, texture);
        Assert.AreEqual(2, cache.Count);
        Assert.AreEqual(0, cache.Bytes);
        GC.Collect();
        for (var frame = 0; frame < 300; frame++)
        {
            cache.BeginFrame();
            cache.GetTexture(image);
            cache.EndFrame();
            cache.OnUploaded();
        }
        Assert.AreEqual(1, cache.Count);
        Assert.HasCount(1, cache.Pages);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static TextureImage AddImages(ImageCache cache, Texture texture)
        {
            var image = new TextureImage(texture, BitmapAlpha.Opaque);
            cache.BeginFrame();
            cache.GetTexture(image);
            cache.GetTexture(new TextureImage(texture, BitmapAlpha.Opaque));
            cache.EndFrame();
            cache.OnUploaded();
            return image;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheSameTexture_AllocatesNothing(bool encodedP3)
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = new GpuRenderer(Device);
        using var texture = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm);
        using var commands = Device.CreateCommandBuffer();
        var image = new TextureImage(texture, BitmapAlpha.Opaque)
        {
            Primaries = encodedP3 ? ColorPrimaries.DisplayP3 : ColorPrimaries.Automatic,
            IsSrgbEncoded = encodedP3,
        };
        var recorder = new PictureRecorder();
        DrawFrames();
        Assert.AreEqual(0, DrawFrames());

        long DrawFrames()
        {
            var start = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < 150; frame++)
            {
                recorder.Clear();
                recorder.DrawImage(image, s_all);
                commands.Begin(CommandBufferBeginFlags.OneTime);
                renderer.Render(commands, target.Framebuffer, recorder, default);
                commands.End();
                Device.Submit(commands).Wait();
            }
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }
    }

    private static Texture CreateTexture(PixelFormat format, Size32? size = null, Bitmap? bitmap = null)
    {
        var (width, height) = size is { } value ? ((uint)value.Width, (uint)value.Height) : (Width, Height);
        var texture = Device.CreateTexture(TextureDescription.Texture2D(width, height, 1, 1, format, TextureUsage.Sampled | TextureUsage.RenderTarget));
        if (bitmap is not null)
        {
            Device.UpdateTexture(texture, bitmap.Pixels.ToArray(), 0, 0, 0, width, height, 1, 0, 0);
        }
        return texture;
    }

    // Such as a video of XenoAtom.Drawing.Vulkan with the renderer for Metal.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnImageOfAnotherBackend_HasItsFallback(bool isInSlot)
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var fallback = Bitmap.Create(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(255));
        Assert.IsTrue(Draw(new ForeignImage(fallback)).All(pixel => pixel == Vector4.One));
        Assert.Throws<NotSupportedException>(() => Draw(new ForeignImage(null)));

        Vector4[] Draw(ImageSource image)
        {
            if (isInSlot)
            {
                var slot = new ImageSlot(image.Size);
                slot.SetContent(image);
                image = slot;
            }
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, new RectF64(0, 0, Width, Height));
            return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        }
    }

    private sealed class ForeignImage(Bitmap? fallback) : ImageSource
    {
        public override Size32 Size => new(4, 4);

        internal override bool IsOpaque => true;

        internal override ImageColors Colors => ImageColors.Srgb;

        internal override Bitmap? FallbackBitmap => fallback;
    }
}
