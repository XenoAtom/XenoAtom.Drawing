using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>The public methods of the renderer. What they draw is tested in the other classes.</summary>
[TestClass]
[TestCategory("Part5")]
public sealed class VulkanRendererTests
{
    [TestMethod]
    public void Render_WithoutOptions_IsTheDefault()
    {
        using var target = new GpuTarget(32, 16);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var recorder = new PictureRecorder();
        recorder.FillEllipse(new RectF64(2, 1, 28, 14), Colors.Orange);
        var expected = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        CollectionAssert.AreEqual(expected, target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder)));
        var picture = recorder.Finish();
        CollectionAssert.AreEqual(expected, target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture)));
        Assert.AreNotEqual(Vector4.Zero, expected[8 * 32 + 16]);
    }

    /// <summary>The table of the formats in <c>site/docs/vulkan.md</c>.</summary>
    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear)]
    [DataRow(PixelFormat.B8_G8_R8_A8_UNorm_SRgb, BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque)]
    [DataRow(PixelFormat.B8_G8_R8_A8_UNorm_SRgb, BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedLinear)]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float, BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque)]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque)]
    [DataRow(PixelFormat.B8_G8_R8_A8_UNorm, BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque)]
    [DataRow(PixelFormat.R10_G10_B10_A2_UNorm, BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque)]
    public void Render_DrawsThePixelsOfABitmap(PixelFormat textureFormat, BitmapFormat format, BitmapAlpha alpha)
    {
        using var target = new GpuTarget(32, 20, format: textureFormat);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var recorder = new PictureRecorder();
        if (alpha == BitmapAlpha.Opaque)
        {
            recorder.FillRect(new RectF64(0, 0, 32, 20), Colors.White);
        }
        recorder.FillEllipse(new RectF64(2, 1, 20, 18), Color.FromSrgb(200, 100, 50));
        recorder.FillRect(new RectF64(10, 5, 30, 12), Color.FromSrgb(20, 90, 200).WithAlpha(0.6f));
        var picture = recorder.Finish();

        void Draw(CommandBuffer commands) => renderer.Render(commands, target.Framebuffer, picture);
        ReadOnlySpan<byte> pixels = format == BitmapFormat.RgbaF16Linear ? MemoryMarshal.AsBytes<ulong>(target.Draw<ulong>(Draw)) : MemoryMarshal.AsBytes<uint>(target.Draw<uint>(Draw));
        if (alpha == BitmapAlpha.Opaque)
        {
            // The bitmap would fill in an alpha that is missing
            for (var i = 0; i < pixels.Length; i += format.BytesPerPixel)
            {
                Assert.AreEqual(1, format switch
                {
                    BitmapFormat.RgbaF16Linear => (double)MemoryMarshal.Read<Half>(pixels[(i + 6)..]),
                    BitmapFormat.Rgb10Srgb => (MemoryMarshal.Read<uint>(pixels[i..]) >> 30) / 3.0,
                    _ => pixels[i + 3] / 255.0,
                });
            }
        }
        var expected = picture.ToBitmap(new(32, 20));
        var actual = new Bitmap(new Size32(32, 20), format, alpha, pixels).ConvertTo(expected.Format, expected.Alpha);
        var lightError = alpha == BitmapAlpha.Opaque && textureFormat is PixelFormat.R8_G8_B8_A8_UNorm_SRgb or PixelFormat.B8_G8_R8_A8_UNorm_SRgb ? BlendingTests.GetLightError(textureFormat) : 0;
        var largest = 0;
        for (var i = 0; i < expected.Pixels.Length; i++)
        {
            // Where the alpha is small, 8 bits do not say a premultiplied color exactly
            if (i % 4 == 3 || expected.Pixels[i | 3] >= 127)
            {
                largest = Math.Max(largest, CheckByte(expected.Pixels[i], actual.Pixels[i], i % 4 == 3 ? 0 : lightError, i));
            }
        }
        Console.WriteLine($"The largest difference: {largest} of 255");
    }

    [TestMethod]
    [DataRow(false, BlendSpace.Linear)]
    [DataRow(true, BlendSpace.Linear)]
    [DataRow(false, BlendSpace.EncodedSrgb)]
    [DataRow(true, BlendSpace.EncodedSrgb)]
    public void RenderToBitmap_IsTheBitmapOfTheCpu(bool isOpaque, BlendSpace blendSpace)
    {
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var recorder = new PictureRecorder();
        if (isOpaque)
        {
            recorder.FillRect(new RectF64(0, 0, 40, 20), Colors.White);
        }
        recorder.FillEllipse(new RectF64(2, 1, 20, 18), Color.FromSrgb(200, 100, 50));
        recorder.FillRect(new RectF64(10, 5.25, 33.5, 12), Color.FromSrgb(20, 90, 200).WithAlpha(0.5f));
        var options = new RenderOptions { Transform = Matrix3x2F64.CreateScale(1.5), BlendSpace = blendSpace };
        var actual = renderer.RenderToBitmap(recorder, new(53, 29), options); // Most devices have a gap after each row of this width
        var picture = recorder.Finish();
        var expected = picture.ToBitmap(new(53, 29), options);
        Assert.AreEqual((expected.Size, expected.Format, expected.Alpha), (actual.Size, actual.Format, actual.Alpha));
        Assert.AreEqual(isOpaque ? BitmapAlpha.Opaque : BitmapAlpha.Straight, actual.Alpha);
        var lightError = isOpaque && blendSpace == BlendSpace.Linear ? BlendingTests.GetLightError(PixelFormat.R8_G8_B8_A8_UNorm_SRgb) : 0;
        var largest = 0;
        for (var i = 0; i < expected.Pixels.Length; i++)
        {
            // The target has the colors multiplied by their alpha. Where this is small, 8 bits do not say them exactly.
            var isAlpha = i % 4 == 3;
            if (isAlpha || expected.Pixels[i | 3] >= 127)
            {
                largest = Math.Max(largest, CheckByte(expected.Pixels[i], actual.Pixels[i], isAlpha ? 0 : lightError, i));
            }
        }
        Console.WriteLine($"The largest difference: {largest} of 255");
        CollectionAssert.AreEqual(actual.Pixels.ToArray(), renderer.RenderToBitmap(picture, new(53, 29), options).Pixels.ToArray());
        GpuDevice.CheckMessages();
    }

    // The renderers may differ by one step. A device that rounds the alpha, as an RTX 4070 does, also moves the light before it is stored.
    private static int CheckByte(byte expected, byte actual, double lightError, int index)
    {
        var (least, most) = ((double)expected, (double)expected);
        if (lightError > 0)
        {
            var light = ExactImage.Decode(expected / 255.0);
            least = Math.Floor(ExactImage.Encode(Math.Max(0, light - lightError)) * 255);
            most = Math.Ceiling(ExactImage.Encode(Math.Min(1, light + lightError)) * 255);
        }
        Assert.IsInRange(least - 1, most + 1, (double)actual, $"Byte {index}: {actual} and not {expected}, with an error of the light of {lightError}");
        return Math.Abs(expected - actual);
    }

    [TestMethod]
    public void RenderToBitmap_HasTheBackground()
    {
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var recorder = new PictureRecorder();
        var empty = renderer.RenderToBitmap(recorder, new(3, 2));
        Assert.AreEqual(BitmapAlpha.Straight, empty.Alpha);
        CollectionAssert.AreEqual(new byte[24], empty.Pixels.ToArray());
        CollectionAssert.AreEqual(empty.Pixels.ToArray(), renderer.RenderToBitmap(Picture.Empty, new(3, 2)).Pixels.ToArray());

        var opaque = renderer.RenderToBitmap(recorder, new(1, 1), new RenderOptions { Background = Color.FromSrgb(200, 100, 50) });
        Assert.AreEqual(BitmapAlpha.Opaque, opaque.Alpha);
        CollectionAssert.AreEqual(new byte[] { 200, 100, 50, 255 }, opaque.Pixels.ToArray());

        var half = renderer.RenderToBitmap(recorder, new(1, 1), new RenderOptions { Background = Colors.White.WithAlpha(0.6f) });
        Assert.AreEqual(BitmapAlpha.Straight, half.Alpha);
        Assert.AreEqual(153, half.Pixels[3]);
        Assert.IsGreaterThanOrEqualTo(254, half.Pixels[0]); // The target has it multiplied by its alpha, and rounded
        GpuDevice.CheckMessages();
    }

    // A new bitmap has no old pixels, so an area needs no background there. Both renderers must agree on it.
    [TestMethod]
    public void NewBitmap_IsTransparentAroundAnArea()
    {
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var recorder = new PictureRecorder();
        recorder.FillRect(new RectF64(0, 0, 64, 20), Colors.Blue);
        var picture = recorder.Finish();
        foreach (var background in new Color?[] { Color.FromSrgb(200, 100, 50), null })
        {
            foreach (var area in (PixelArea[])[new Rect32(10, 15, 40, 30), new PixelArea(new Rect32(0, 0, 3, 48)).Union(new Rect32(60, 10, 90, 30)), PixelArea.Empty, new Rect32(0, 0, 64, 48)])
            {
                var options = new RenderOptions { Background = background, Area = area };
                var expected = new byte[64 * 48 * 4];
                for (var i = 0; i < 64 * 48; i++)
                {
                    if (RedrawRenderingTests.Contains(area, i % 64, i / 64))
                    {
                        ReadOnlySpan<byte> color = i / 64 < 20 ? [0, 0, 255, 255] : background is null ? [0, 0, 0, 0] : [200, 100, 50, 255];
                        color.CopyTo(expected.AsSpan(i * 4));
                    }
                }
                var (gpu, cpu) = (renderer.RenderToBitmap(picture, new(64, 48), options), picture.ToBitmap(new(64, 48), options));
                CollectionAssert.AreEqual(expected, gpu.Pixels.ToArray(), $"GPU, {background}, {area}");
                CollectionAssert.AreEqual(expected, cpu.Pixels.ToArray(), $"CPU, {background}, {area}");
                Assert.AreEqual(gpu.Alpha, cpu.Alpha, $"{background}, {area}");
            }
        }
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void RenderToBitmap_ChecksItsArguments()
    {
        var renderer = new VulkanRenderer(GpuTarget.Device);
        var tooLarge = (int)GpuTarget.Device.Adapter.Limits.MaxRenderTargetSize + 1;
        foreach (var (width, height, expected) in new[] { (0, 0, 0), (0, 1, 0), (1, 0, 0), (1, -1, -1), (tooLarge, 1, tooLarge), (1, tooLarge, tooLarge), (tooLarge, tooLarge + 1, tooLarge) })
        {
            var exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => renderer.RenderToBitmap(Picture.Empty, new(width, height)));
            Assert.AreEqual("size", exception.ParamName);
            Assert.AreEqual(expected, exception.ActualValue);
            Assert.AreEqual(width == tooLarge || height == tooLarge, exception.Message.Contains($"at most {tooLarge - 1} pixels", StringComparison.Ordinal), exception.Message);
        }
        Assert.ThrowsExactly<ArgumentNullException>(() => renderer.RenderToBitmap((Picture)null!, new(1, 1)));
        Assert.ThrowsExactly<ArgumentNullException>(() => renderer.RenderToBitmap((PictureRecorder)null!, new(1, 1)));
        renderer.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => renderer.RenderToBitmap(Picture.Empty, new(1, 1)));
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void RenderToBitmap_KeepsNoTexture()
    {
        // Also when it throws: here, the picture has a texture that is disposed
        var device = GpuTarget.Device;
        using var renderer = new VulkanRenderer(device);
        var texture = device.CreateTexture(TextureDescription.Texture2D(4, 4, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        var recorder = new PictureRecorder();
        recorder.DrawImage(new TextureImage(texture, BitmapAlpha.Opaque), new RectF64(0, 0, 4, 4));
        var picture = recorder.Finish();
        texture.Dispose();
        recorder.FillEllipse(new RectF64(0, 0, 40, 40), Colors.Orange);

        // After a failure, the renderer replaces its own buffers, and the old ones stay until the GPU has finished. So the first rounds do not count
        var sizes = new List<(int Count, ulong Bytes)>();
        for (var i = 0; i < 12; i++)
        {
            Assert.AreEqual(new Size32(500, 400), renderer.RenderToBitmap(recorder, new(500, 400)).Size);
            Assert.ThrowsExactly<ObjectDisposedException>(() => renderer.RenderToBitmap(picture, new(500, 400)));
            device.WaitForIdle();
            var memory = device.GetMemoryStatistics();
            sizes.Add((memory.AllocationCount, memory.UsedBytes));
        }
        Assert.IsLessThanOrEqualTo(sizes.Take(4).Max(), sizes.Skip(4).Max(), string.Join(", ", sizes));
        GpuDevice.CheckMessages();
    }
}
