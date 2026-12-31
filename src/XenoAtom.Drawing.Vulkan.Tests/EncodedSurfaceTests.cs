using System.Runtime.InteropServices;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

[TestClass]
[TestCategory("Part5")]
public sealed class EncodedSurfaceTests
{
    private const BitmapFormat Rgba = BitmapFormat.Rgba8Srgb;
    private const BitmapAlpha Product = BitmapAlpha.PremultipliedEncoded;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var area = new Rect32(0, 0, 8, 8);
        var gradient = new LinearGradient(new(0, 0), new(8, 0), Color.FromSrgb(100, 100, 100), Color.FromSrgb(104, 104, 104))
        {
            Interpolation = ColorSpace.EncodedSrgb,
        };
        var recorder = new PictureRecorder();
        recorder.FillRect(area, gradient);
        foreach (var continues in new[] { false, true })
        {
            var options = new RenderOptions { BlendSpace = BlendSpace.EncodedSrgb, ContinuesTarget = continues };
            ColorRgba8[] pixels;
            if (renderer is null)
            {
                var bitmap = new WritableBitmap(area.Size, Rgba, Product);
                Assert.AreEqual(default(RenderResult), new BitmapRenderer().Render(bitmap, recorder, options));
                pixels = MemoryMarshal.Cast<byte, ColorRgba8>(bitmap.ToBitmap().Pixels).ToArray();
            }
            else
            {
                using var target = new GpuTarget(8, 8, format: PixelFormat.R8_G8_B8_A8_UNorm);
                pixels = target.Draw<ColorRgba8>(commands => Assert.AreEqual(default(RenderResult), renderer.Render(commands, target.Framebuffer, recorder, options)));
            }
            Check(pixels, pattern: true);
        }
        using var canvas = Create(renderer, area.Size, opaque: true);
        for (var i = 0; i < 2; i++)
        {
            Assert.AreEqual(default(RenderResult), canvas.Render(recorder));
            Check(StoredPixels(canvas), pattern: false);
        }

        void Check(ColorRgba8[] pixels, bool pattern)
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                var (x, y) = (i % 8, i / 8);
                var exact = 100 + (x + 0.5) / 2;
                // At (1, 1) the pattern gives 100.5078125. As a half in [0, 1] it gives 100.48096 steps.
                var number = exact + (pattern ? GradientKernels.GetPattern(x, y) : 0);
                var shade = pixels[i].R;
                Assert.IsTrue(gpu ? SrgbTexture.IsUnorm8(number, shade) : shade == Math.Round(number), $"At {x}, {y} with pattern {pattern}: {number} gave {shade}");
                Assert.AreEqual(new ColorRgba8(shade, shade, shade), pixels[i], $"At {x}, {y} with pattern {pattern}");
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AGradientInTheSameLayer_DoesNotChangeACopy(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var source = Create(renderer, new(1, 1));
        source.Write(new(0, 0, 1, 1), Rgba, Product, [204, 204, 204, 255]);
        using var target = Create(renderer, new(8, 8));
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { IsCutOnce = true }))
        {
            recorder.DrawImage(source.View, new RectF64(0, 0, 1, 1));
            recorder.FillRect(new(1, 0, 8, 8), new LinearGradient(new(1, 0), new(8, 0), Colors.Red, Colors.Yellow));
        }
        Assert.AreEqual(default(RenderResult), target.Render(recorder));
        Assert.AreEqual(new ColorRgba8(204, 204, 204), StoredPixels(target)[0]);
    }

    [TestMethod]
    public void RedNearEitherEnd_StaysWithinItsAlpha()
    {
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        using var canvas = Create(renderer, new(2, 1));
        var recorder = new PictureRecorder();
        canvas.Write(new(1, 0, 2, 1), Rgba, Product, [30, 0, 0, 30]);
        recorder.FillRect(new(0, 0, 1, 1), Colors.Red.WithAlpha(0.5 / 255));
        recorder.FillRect(new(1, 0, 2, 1), Colors.Red.WithAlpha(1 - 0.55 / 255));
        Assert.AreEqual(default, canvas.Render(recorder));
        var pixels = StoredPixels(canvas);
        Assert.IsTrue(pixels[0].R <= pixels[0].A && pixels[0].A <= 1, $"{pixels[0]}");
        Assert.AreEqual(pixels[1].A, pixels[1].R, $"{pixels[1]}");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhereTheAlphaFades_TheStoredProductsStopAtTheAlpha(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var surface = Create(renderer, new(96, 32));
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 32, 32), new LinearGradient(new(0, 0), new(30, 0), Colors.Red, Colors.Red.WithAlpha(0)));
        recorder.DrawShadow(new RectF64(43, 11, 53, 21), new Shadow { Color = Colors.Red, Blur = 4 });
        using (recorder.Layer(new LayerOptions { Blur = 4 }))
        {
            recorder.FillRect(new(75, 11, 85, 21), Colors.Red);
        }
        Assert.AreEqual(default(RenderResult), surface.Render(recorder));
        var pixels = StoredPixels(surface);
        for (var start = 0; start < 96; start += 32)
        {
            var transparent = false;
            var partial = false;
            for (var y = 0; y < 32; y++)
            {
                for (var x = start; x < start + 32; x++)
                {
                    var color = pixels[y * 96 + x];
                    transparent |= color.A == 0;
                    partial |= color.A is > 0 and < 255;
                    Assert.IsTrue(color.R <= color.A && color.G <= color.A && color.B <= color.A, $"{x}, {y}: {color}");
                }
            }
            Assert.IsTrue(transparent && partial, $"At {start}");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AGradientThatRoundsToNothing_LeavesNoColorForTheNextDraw(bool gpu)
    {
        // A pattern against bands can round a product up while the alpha rounds down to zero.
        // Reading it would hide the color. Drawing black over it first makes the error visible.
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var area = new Rect32(0, 0, 8, 8);
        using var surface = Create(renderer, area.Size);
        var recorder = new PictureRecorder();
        var gradient = new LinearGradient(new(0, 0), new(8, 0), Colors.Red, Colors.Yellow);
        recorder.FillRect(area, new Paint(gradient).MultiplyOpacity(0.25 / 255));
        for (var i = 0; i < 8; i++)
        {
            Assert.AreEqual(default(RenderResult), surface.Render(recorder));
        }
        recorder.Clear();
        recorder.FillRect(area, Colors.Black.WithAlpha(0.5));
        Assert.AreEqual(default(RenderResult), surface.Render(recorder));
        var bytes = Read(surface, area, Product);
        for (var i = 0; i < bytes.Length; i += 4)
        {
            Assert.AreEqual((byte)0, bytes[i], $"Red at {i / 4}");
            Assert.AreEqual((byte)0, bytes[i + 1]);
            Assert.AreEqual((byte)0, bytes[i + 2]);
            Assert.IsInRange(gpu ? 127 : 128, 128, (int)bytes[i + 3]);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnOpaqueCanvas_KeepsEveryShadeWhenShown(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var area = new Rect32(0, 0, 256, 1);
        using var source = Create(renderer, area.Size, opaque: true);
        using var target = Create(renderer, area.Size);
        var bytes = new byte[256 * 4];
        for (var c = 0; c < 256; c++)
        {
            bytes[c * 4] = (byte)c;
            bytes[c * 4 + 1] = (byte)(255 - c);
            bytes[c * 4 + 2] = 92;
        }
        source.Write(area, Rgba, BitmapAlpha.Straight, bytes);
        var recorder = new PictureRecorder();
        recorder.DrawImage(source.View, area);
        Assert.AreEqual(default(RenderResult), target.Render(recorder));
        for (var i = 3; i < bytes.Length; i += 4)
        {
            bytes[i] = 255;
        }
        CollectionAssert.AreEqual(bytes, Read(target, area, Product));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AViewAndASnapshot_CopyEveryEncodedProduct(bool gpu)
    {
        // One pixel for each pair of a product and an alpha, including the last byte of a row.
        var area = new Rect32(0, 0, 257, 128);
        var bytes = new byte[area.Width * area.Height * 4];
        var i = 0;
        for (var a = 0; a <= 255; a++)
        {
            for (var p = 0; p <= a; p++)
            {
                bytes[i++] = (byte)p;
                bytes[i++] = (byte)(a - p);
                bytes[i++] = (byte)a;
                bytes[i++] = (byte)a;
            }
        }

        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var source = Create(renderer, area.Size);
        source.Write(area, Rgba, Product, bytes);
        using var snapshot = source.Snapshot();
        var recorder = new PictureRecorder();
        foreach (var image in new ImageSource[] { source.View, snapshot })
        {
            if (image == snapshot)
            {
                // A later erase takes another version and leaves this snapshot alone.
                recorder.ClearRect(area);
                Assert.AreEqual(default(RenderResult), source.Render(recorder.Finish()));
            }
            foreach (var mode in new[] { BlendMode.SourceOver, BlendMode.Source })
            {
                using var target = Create(renderer, area.Size);
                if (mode == BlendMode.SourceOver)
                {
                    recorder.DrawImage(image, area);
                }
                else
                {
                    // With two draws, the renderer must finish the layer before replacing the background.
                    recorder.FillRect(area, Colors.Teal);
                    using var layer = recorder.Layer(new LayerOptions { BlendMode = mode });
                    var left = new RectF64(0, 0, 128, area.Height);
                    var right = new RectF64(128, 0, area.Width, area.Height);
                    recorder.DrawImage(image, left, new ImageOptions { Source = left });
                    recorder.DrawImage(image, right, new ImageOptions { Source = right });
                }
                Assert.AreEqual(default(RenderResult), target.Render(recorder.Finish()));
                var result = Read(target, area, Product);
                CollectionAssert.AreEqual(bytes, result, $"{image.GetType().Name}, {mode}");
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void StraightBytesAndProducts_RoundOnce(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var area = new Rect32(0, 0, 256, 256);
        using var surface = Create(renderer, area.Size);
        var bytes = new byte[256 * 256 * 4];
        var products = new byte[bytes.Length];
        var clamped = new byte[bytes.Length];
        var straight = new byte[bytes.Length];
        for (var a = 0; a <= 255; a++)
        {
            for (var c = 0; c <= 255; c++)
            {
                var i = 4 * (a * 256 + c);
                for (var k = 0; k < 3; k++)
                {
                    var value = (c + 69 * k) & 255;
                    bytes[i + k] = (byte)value;
                    products[i + 2 - k] = (byte)((value * a + 127) / 255);
                    clamped[i + k] = (byte)Math.Min(value, a);
                    straight[i + 2 - k] = a == 0 ? (byte)0 : (byte)Math.Min(255, (255 * value + a / 2) / a);
                }
                bytes[i + 3] = products[i + 3] = clamped[i + 3] = straight[i + 3] = (byte)a;
            }
        }
        surface.Write(area, BitmapFormat.Bgra8Srgb, BitmapAlpha.Straight, bytes);
        CollectionAssert.AreEqual(products, Read(surface, area, Product));
        surface.Write(area, Rgba, Product, bytes);
        CollectionAssert.AreEqual(clamped, Read(surface, area, Product));
        CollectionAssert.AreEqual(straight, Read(surface, area, BitmapAlpha.Straight, BitmapFormat.Bgra8Srgb));
        using var opaque = Create(renderer, area.Size, opaque: true);
        opaque.Write(area, Rgba, Product, bytes);
        for (var i = 3; i < straight.Length; i += 4)
        {
            straight[i] = 255;
        }
        CollectionAssert.AreEqual(straight, Read(opaque, area, Product, BitmapFormat.Bgra8Srgb));
        CollectionAssert.AreEqual(straight, Read(surface, area, BitmapAlpha.Opaque, BitmapFormat.Bgra8Srgb));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WideRedAndPlus_KeepTheRedOfTheCanvas(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var area = new Rect32(0, 0, 2, 1);
        using var source = Create(renderer, area.Size);
        var recorder = new PictureRecorder();
        var red = Color.FromDisplayP3(1, 0, 0, 0.5);
        recorder.FillRect(new(0, 0, 1, 1), red);
        recorder.FillRect(new(1, 0, 2, 1), red.WithAlpha(0.25));
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Plus }))
        {
            recorder.FillRect(new(1, 0, 2, 1), red.WithAlpha(0.25));
        }
        Assert.AreEqual(default(RenderResult), source.Render(recorder.Finish()));
        using var copy = Create(renderer, area.Size);
        recorder.DrawImage(source.View, area);
        Assert.AreEqual(default(RenderResult), copy.Render(recorder.Finish()));
        var bytes = Read(source, area, Product);
        for (var i = 0; i < bytes.Length; i += 4)
        {
            Assert.IsInRange(gpu ? 127 : 128, 128, (int)bytes[i + 3]);
            Assert.AreEqual(bytes[i + 3], bytes[i]);
        }
        CollectionAssert.AreEqual(bytes, Read(copy, area, Product));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ReadingAndShowing_LimitAProductToItsAlpha(bool gpu)
    {
        using var painter = new TestPainter(gpu ? PainterKind.Gpu : PainterKind.Cpu, 2, 1);
        var area = new Rect32(0, 0, 2, 1);
        using var source = Create(painter.Renderer, area.Size);
        // Write the storage itself. A normal write would already have limited the products.
        byte[] bytes = [255, 0, 0, 64, 0, 255, 0, 0];
        var pixels = (SurfacePixels)source.View.ReadSlot().Content!;
        try
        {
            if (pixels.Image is WritableBitmap bitmap)
            {
                bitmap.Write(area, bytes, 8);
            }
            else
            {
                var texture = ((TextureImage)pixels.Image).Texture;
                GpuTarget.Device.UpdateTexture<byte>(texture, bytes, 0, 0, 0, 2, 1, 1, 0, 0);
            }
        }
        finally
        {
            pixels.EndRead();
        }
        Assert.AreEqual(new ColorRgba8(255, 0, 0, 64), StoredPixels(source)[0]);
        CollectionAssert.AreEqual(new byte[] { 64, 0, 0, 64, 0, 0, 0, 0 }, Read(source, area, Product));
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 64, 0, 0, 0, 0 }, Read(source, area, BitmapAlpha.Straight));
        var shown = painter.Draw(recorder => recorder.DrawImage(source.View, area));
        Assert.AreEqual(default(RenderResult), painter.Result);
        Assert.AreEqual(64f / 255, shown[0].X, 0.001f);
        Assert.AreEqual(64f / 255, shown[0].W, 0.001f);
        Assert.AreEqual(default, shown[1]);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void ScalingAVersion_MixesLightBeforeEncoding(bool gpu, bool opaque)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var area = new Rect32(0, 0, 2, 2);
        using var source = Create(renderer, area.Size, opaque);
        // Equal areas of red and blue. With transparency, blue has three times as much light.
        byte[] colors = [64, 0, 0, 64, 0, 0, 192, 192, 64, 0, 0, 64, 0, 0, 192, 192];
        source.Write(area, Rgba, Product, colors);
        using var snapshot = source.Snapshot();
        using var target = Create(renderer, new(3, 3));
        var recorder = new PictureRecorder();
        foreach (var image in new ImageSource[] { source.View, snapshot })
        {
            foreach (var size in new[] { 1, 3 })
            {
                recorder.ClearRect(new(0, 0, 3, 3));
                recorder.DrawImage(image, new RectF64(0, 0, size, size));
                Assert.AreEqual(default(RenderResult), target.Render(recorder.Finish()));
                var center = size / 2;
                var pixel = Read(target, new(center, center, center + 1, center + 1), Product);
                Assert.AreEqual(opaque ? 188 : 69, pixel[0], 1);
                Assert.AreEqual((byte)0, pixel[1]);
                Assert.AreEqual(opaque ? 188 : 113, pixel[2], 1);
                Assert.AreEqual(opaque ? (byte)255 : (byte)128, pixel[3]);
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnErasedOpaqueCanvas_ShowsBlackInALinearWindow(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var area = new Rect32(0, 0, 8, 8);
        using var surface = Create(renderer, area.Size, opaque: true);
        using var window = renderer?.CreateSurface(area.Size) ?? new BitmapRenderer().CreateSurface(area.Size);
        var recorder = new PictureRecorder();
        recorder.FillRect(area, Colors.White);
        recorder.ClearRect(new(0, 0, 4, 8));
        Assert.AreEqual(default(RenderResult), surface.Render(recorder.Finish()));
        recorder.DrawImage(surface.View, area);
        Assert.AreEqual(default(RenderResult), window.Render(recorder));
        var pixels = Read(window, area, BitmapAlpha.Straight);
        for (var i = 0; i < pixels.Length; i += 4)
        {
            Assert.AreEqual((byte)255, pixels[i + 3]);
            Assert.AreEqual(i / 4 % 8 < 4 ? (byte)0 : (byte)255, pixels[i]);
        }
    }

    // Inspect the storage itself. A read or a sampler would limit each product to its alpha.
    private static ColorRgba8[] StoredPixels(DrawingSurface surface)
    {
        var pixels = (SurfacePixels)surface.View.ReadSlot().Content!;
        try
        {
            if (pixels.Image is WritableBitmap bitmap)
            {
                using var reader = bitmap.LockRead();
                return MemoryMarshal.Cast<byte, ColorRgba8>(reader.Pixels).ToArray();
            }
            var texture = ((TextureImage)pixels.Image).Texture;
            using var target = new GpuTarget(surface.Size.Width, surface.Size.Height, format: texture.Format);
            return target.DrawOver<ColorRgba8>(commands => commands.CopyTexture(texture, target.Framebuffer.ColorTargets[0].Target));
        }
        finally
        {
            pixels.EndRead();
        }
    }

    private static DrawingSurface Create(VulkanRenderer? renderer, Size32 size, bool opaque = false)
    {
        var options = new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb, IsOpaque = opaque };
        return renderer is null ? new BitmapRenderer().CreateSurface(size, options) : renderer.CreateSurface(size, options);
    }

    private static byte[] Read(DrawingSurface surface, Rect32 area, BitmapAlpha alpha, BitmapFormat format = Rgba)
    {
        using var read = surface.BeginRead(area, format, alpha);
        var bytes = new byte[area.Width * area.Height * 4];
        read.CopyTo(bytes);
        return bytes;
    }
}
