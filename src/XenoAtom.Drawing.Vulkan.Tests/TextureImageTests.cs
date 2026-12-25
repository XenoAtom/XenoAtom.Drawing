using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Draws textures of the application.</summary>
[TestClass]
public sealed class TextureImageTests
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
        using var renderer = new VulkanRenderer(Device);
        using var viewCommands = Device.CreateCommandBuffer();
        var recorder = new PictureRecorder();
        recorder.DrawImage(new TextureImage(view, BitmapAlpha.Premultiplied), s_all);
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
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void Texture_IsDrawnAsABitmapWithTheSamePixels(int maxTextures)
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxTextures);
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
            CollectionAssert.AreEqual(Draw(bitmap, other), Draw(new TextureImage(texture, BitmapAlpha.Opaque), other), $"{format}");
        }

        // The texture has one level, so nothing gets smaller here.
        Vector4[] Draw(ImageSource image, Bitmap other)
        {
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, new(0, 0, 60, 40), new() { Center = new(10, 10, 30, 20) });
            recorder.DrawImage(other, new(0, 0, Width, 10));
            recorder.FillEllipse(new(5, 5, 60, 45), new ImagePattern(image) { TileX = ImageTile.Mirror, Transform = Matrix3x2F64.CreateRotation(1) });
            recorder.DrawImage(image, new(3, 3, 43, 43), new() { Filter = ImageFilter.Cubic, Opacity = 0.5f });
            return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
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
        using var renderer = new VulkanRenderer(Device);
        Assert.AreEqual(new Size32(8, 8), new TextureImage(texture, BitmapAlpha.Opaque).Size);
        Assert.AreEqual(new Size32(4, 4), new TextureImage(linear, BitmapAlpha.Opaque).Size);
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
        Assert.IsFalse(new TextureImage(layer, BitmapAlpha.Premultiplied).IsOpaque);
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void TheTargetItself_IsRefused()
    {
        using var texture = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var framebuffer = Device.CreateFramebuffer(new FramebufferDescription(null, texture));
        using var renderer = new VulkanRenderer(Device);
        using var commands = Device.CreateCommandBuffer();
        var recorder = new PictureRecorder();
        recorder.DrawImage(new TextureImage(texture, BitmapAlpha.Opaque), s_all);
        commands.Begin();
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, framebuffer, recorder, default));
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, framebuffer, recorder, new() { IsPrecise = true }));
        commands.End();
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void WithoutTheTexture_TheFallbackIsDrawn()
    {
        var fallback = TestImages.CreateRandom(new Random(1), new(30, 20), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device);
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
    public void ARecording_KeepsATextureThatIsDisposed()
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device);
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
            return image;
        }
    }

    [TestMethod]
    public void TheSameTexture_AllocatesNothing()
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device);
        using var texture = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm);
        using var commands = Device.CreateCommandBuffer();
        var image = new TextureImage(texture, BitmapAlpha.Opaque);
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
}
