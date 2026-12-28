using System.Globalization;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Tests.Colors;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>
/// How the GPU of the tests reads and writes a texture with 8 bits in sRGB. A device may be wrong by a part of a step, and each vendor has other errors. A test
/// that knows them can be strict about everything else.
/// </summary>
internal static class SrgbTexture
{
    private static readonly Lazy<double[]> s_light = new(Measure);
    private static readonly Lazy<double> s_writeError = new(MeasureWriting);
    private static readonly Lazy<byte[]> s_straight = new(() => ImageStoreTests.MeasureProducts(BitmapAlpha.Straight));
    private static readonly Lazy<byte[]> s_encoded = new(() => ImageStoreTests.MeasureProducts(BitmapAlpha.PremultipliedEncoded));

    // The writer stores products in linear light. The texture unit decodes their stored bytes.
    public static double Read(byte number, byte alpha, BitmapAlpha kind) => Light[kind switch
    {
        BitmapAlpha.Straight => s_straight.Value[alpha * 256 + number],
        BitmapAlpha.PremultipliedEncoded => s_encoded.Value[alpha * 256 + number],
        _ => number,
    }];

    /// <summary>Gets the light that this GPU reads for each number from 0 to 255.</summary>
    public static ReadOnlySpan<double> Light => s_light.Value;

    /// <summary>Gets the largest distance between the exact number of a light and the one that this GPU stores for it. The best device has 0.5.</summary>
    public static double WriteError => s_writeError.Value;

    // A fragment can reach an 8-bit target through a half, rounded to nearest or toward zero.
    // Vulkan allows either neighbor on the last conversion. Only accept the nearest to the original
    // number or to one of these two exports, including both neighbors at a tie.
    public static bool IsUnorm8(double number, byte stored)
    {
        if (Math.Abs(number - stored) <= 0.5)
        {
            return true;
        }
        var half = (Half)(number / 255);
        var nearest = (double)half * 255;
        return Math.Abs(nearest - stored) <= 0.5
            || nearest > number && Math.Abs((double)Half.BitDecrement(half) * 255 - stored) <= 0.5;
    }

    /// <summary>Gets the number for which this GPU reads a light. It has a fraction if there is no such number.</summary>
    public static double GetNumber(double light)
    {
        var index = Light.BinarySearch(light);
        if (index >= 0)
        {
            return index;
        }
        var next = Math.Clamp(~index, 1, 255);
        return next - 1 + (light - Light[next - 1]) / (Light[next] - Light[next - 1]);
    }

    // Draws all grays at whole pixels, into a target that rounds nothing.
    private static double[] Measure()
    {
        var bitmap = Bitmap.Create(new(256, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = (byte)(i % 4 == 3 ? 255 : i / 4);
            }
        });
        using var target = new GpuTarget(256, 1);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.DrawImage(bitmap, new RectF64(0, 0, 256, 1), new() { Filter = ImageFilter.Nearest });
        var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        var light = Array.ConvertAll(pixels, static pixel => (double)pixel.X);
        var worst = 0.0;
        for (var i = 0; i < 256; i++)
        {
            Assert.AreEqual((pixels[i].X, pixels[i].X, 1f), (pixels[i].Y, pixels[i].Z, pixels[i].W), $"{i}");
            Assert.IsTrue(i == 0 || light[i] > light[i - 1], $"{i}");
            worst = Math.Max(worst, Math.Abs(ColorReference.Encode(light[i]) * 255 - i));
        }
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"The largest error of a texture with 8 bits: {worst:F3} of a step"));

        // With a larger error, another number would be nearer.
        Assert.IsLessThanOrEqualTo(0.5, worst);
        return light;
    }

    // Draws all half floats from 0 to 1.
    private static double MeasureWriting()
    {
        const int width = 256;
        const int one = 0x3C00; // As a half float
        const int height = one / width + 1;
        var bitmap = Bitmap.Create(new(width, height), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            var numbers = MemoryMarshal.Cast<byte, ushort>(pixels);
            for (var i = 0; i < numbers.Length; i++)
            {
                numbers[i] = (ushort)(i % 4 == 3 ? one : Math.Min(i / 4, one));
            }
        });
        using var target = new GpuTarget(width, height, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.DrawImage(bitmap, new RectF64(0, 0, width, height), new() { Filter = ImageFilter.Nearest });
        var pixels = target.Draw<ColorRgba8>(commands => renderer.Render(commands, target.Framebuffer, recorder, new() { BlendSpace = BlendSpace.Linear }));
        var worst = 0.0;
        for (var i = 0; i <= one; i++)
        {
            Assert.AreEqual(new ColorRgba8(pixels[i].R, pixels[i].R, pixels[i].R), pixels[i], $"{i}");
            worst = Math.Max(worst, Math.Abs(ColorReference.Encode((double)BitConverter.UInt16BitsToHalf((ushort)i)) * 255 - pixels[i].R));
        }
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"The largest error of a target with 8 bits: {worst:F3} of a step"));

        // Below 1, the number is always one of the two nearest. The GPU of an Apple M4 has 0.84 in the dark, where a step of 1/4096 of the light is 0.8 of a number.
        Assert.IsLessThan(1.0, worst);
        return worst;
    }
}
