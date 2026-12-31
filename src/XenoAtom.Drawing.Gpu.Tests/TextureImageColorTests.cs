using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Tests.Colors;

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>Explicit primaries and opaque encoded numbers of application textures, on both backends.</summary>
[TestClass]
[TestCategory("Part2")]
internal sealed class TextureImageColorTests
{
    private static GraphicsDevice Device => GpuDevice.Instance;
    private static readonly BitmapAlpha[] s_alphas = [BitmapAlpha.Opaque, BitmapAlpha.PremultipliedLinear, BitmapAlpha.PremultipliedEncoded];

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PixelFormat.B8_G8_R8_A8_UNorm)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.B8_G8_R8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.R10_G10_B10_A2_UNorm)]
    [DataRow(PixelFormat.B10_G10_R10_A2_UNorm)]
    public void NormalizedTextures_KeepAlphaAndTransferSeparateFromPrimaries(PixelFormat format)
    {
        using var texture = CreateTexture(format, 4, 1);
        using var target = new GpuTarget(4, 1);
        using var renderer = new GpuRenderer(Device);
        foreach (var alpha in s_alphas)
        {
            var words = MakePixels(format, 4, alpha);
            Device.UpdateTexture(texture, words, 0, 0, 0, 4, 1, 1, 0, 0);
            foreach (var primaries in new[] { ColorPrimaries.Srgb, ColorPrimaries.DisplayP3 })
            {
                foreach (var encoded in alpha == BitmapAlpha.Opaque ? new[] { false, true } : new[] { false })
                {
                    var image = new TextureImage(texture, alpha) { Primaries = primaries, IsSrgbEncoded = encoded };
                    var actual = Draw(renderer, target, image, new(0, 0, 4, 1), ImageFilter.Nearest);
                    var expected = Array.ConvertAll(words, word => ReadReference(format, word, alpha, encoded, primaries));
                    AssertColors(expected, actual, 0.003f, $"{format}, {alpha}, {primaries}, encoded={encoded}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.R10_G10_B10_A2_UNorm)]
    [DataRow(PixelFormat.B10_G10_R10_A2_UNorm)]
    public void OpaqueEncodedColors_AreDecodedBeforeEveryFilter(PixelFormat format)
    {
        using var texture = CreateTexture(format, 4, 4);
        var words = MakePixels(format, 16, BitmapAlpha.Opaque);
        Device.UpdateTexture(texture, words, 0, 0, 0, 4, 4, 1, 0, 0);
        var image = new TextureImage(texture, BitmapAlpha.Opaque) { Primaries = ColorPrimaries.DisplayP3, IsSrgbEncoded = true };
        // Cubic clamps in the source primaries before conversion. An extended sRGB float bitmap would allow different overshoot.
        // The small difference between 8-bit and 10-bit quantization is checked exactly by the nearest-pixel tests above.
        var reference = new Bitmap(new(4, 4), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque,
            MemoryMarshal.AsBytes(MakePixels(PixelFormat.R8_G8_B8_A8_UNorm, 16, BitmapAlpha.Opaque).AsSpan()));
        using var target = new GpuTarget(28, 24);
        using var renderer = new GpuRenderer(Device);
        foreach (var filter in Enum.GetValues<ImageFilter>())
        {
            var area = new RectF64(1.25, 2.5, 25.75, 22.25);
            AssertColors(Draw(renderer, target, reference, area, filter), Draw(renderer, target, image, area, filter), 0.012f, $"{format}, {filter}");
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, BitmapAlpha.Opaque)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, BitmapAlpha.PremultipliedLinear)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, BitmapAlpha.PremultipliedEncoded)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, BitmapAlpha.Opaque)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, BitmapAlpha.PremultipliedLinear)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, BitmapAlpha.PremultipliedEncoded)]
    [DataRow(PixelFormat.B10_G10_R10_A2_UNorm, BitmapAlpha.Opaque)]
    [DataRow(PixelFormat.B10_G10_R10_A2_UNorm, BitmapAlpha.PremultipliedLinear)]
    [DataRow(PixelFormat.B10_G10_R10_A2_UNorm, BitmapAlpha.PremultipliedEncoded)]
    public void DisplayP3Colors_UseEveryViewLevelAndBlendMipLevels(PixelFormat format, BitmapAlpha alpha)
    {
        using var texture = CreateTexture(format, 8, 8, 4);
        using var target = new GpuTarget(4, 4);
        using var renderer = new GpuRenderer(Device);
        var expected = new Vector4[4];
        for (var level = 0; level < 4; level++)
        {
            var size = 8u >> level;
            var scale = alpha == BitmapAlpha.Opaque ? 1 : level / 3f;
            var word = Pack(format, new((0.2f + level * 0.15f) * scale, (0.7f - level * 0.1f) * scale, (0.1f + level * 0.2f) * scale, level / 3f));
            Device.UpdateTexture(texture, Enumerable.Repeat(word, (int)(size * size)).ToArray(), 0, 0, 0, size, size, 1, (uint)level, 0);
            expected[level] = ReadReference(format, word, alpha, alpha == BitmapAlpha.Opaque, ColorPrimaries.DisplayP3);
            using var view = Device.CreateTextureView(new TextureViewDescription(texture, format, (uint)level, 1, 0, 1));
            var image = new TextureImage(view, alpha) { IsSrgbEncoded = alpha == BitmapAlpha.Opaque, Primaries = ColorPrimaries.DisplayP3 };
            Assert.AreEqual(new Size32((int)size, (int)size), image.Size);
            var pixels = Draw(renderer, target, image, new(0, 0, 4, 4), ImageFilter.Nearest);
            AssertColors(Enumerable.Repeat(expected[level], 16).ToArray(), pixels, 0.003f, $"{format}, level {level}");
        }
        var whole = new TextureImage(texture, alpha) { Primaries = ColorPrimaries.DisplayP3, IsSrgbEncoded = alpha == BitmapAlpha.Opaque };
        // An unaligned scale of 1/4 uses the half-level bias: mix levels 1 and 2, not their encoded numbers.
        var mixed = Draw(renderer, target, whole, new(0.25, 0.25, 2.25, 2.25), ImageFilter.LinearMipmap);
        Assert.IsLessThan(0.004f, Vector4.Distance((expected[1] + expected[2]) * 0.5f, mixed[5]), format.ToString());
    }

    [TestMethod]
    [DataRow(BitmapAlpha.Opaque)]
    [DataRow(BitmapAlpha.PremultipliedLinear)]
    [DataRow(BitmapAlpha.PremultipliedEncoded)]
    public void DisplayP3Floats_KeepLinearExtendedNumbers(BitmapAlpha alpha)
    {
        using var texture = CreateTexture(PixelFormat.R16_G16_B16_A16_Float, 4, 1);
        Half[] numbers = [(Half)1.5, (Half)(-0.25), (Half)0.5, (Half)1, (Half)0.75, (Half)0.125, (Half)0.25, (Half)0.5,
            (Half)0.5, (Half)0.25, (Half)(-0.125), (Half)0, (Half)0, (Half)1, (Half)0, (Half)1];
        Device.UpdateTexture(texture, numbers, 0, 0, 0, 4, 1, 1, 0, 0);
        using var target = new GpuTarget(4, 1);
        using var renderer = new GpuRenderer(Device);
        var image = new TextureImage(texture, alpha) { Primaries = ColorPrimaries.DisplayP3 };
        Assert.AreEqual(ImageColors.Extended | ImageColors.DisplayP3, image.Colors);
        var expected = new Vector4[4];
        for (var i = 0; i < expected.Length; i++)
        {
            expected[i] = ToSrgb(new((float)numbers[i * 4], (float)numbers[i * 4 + 1], (float)numbers[i * 4 + 2],
                alpha == BitmapAlpha.Opaque ? 1 : (float)numbers[i * 4 + 3]), ColorPrimaries.DisplayP3);
        }
        AssertColors(expected, Draw(renderer, target, image, new(0, 0, 4, 1), ImageFilter.Nearest), 0.003f, alpha.ToString());
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.B10_G10_R10_A2_UNorm)]
    public void DisplayP3Textures_WorkInSlotsSurfacesLayersAndP3Output(PixelFormat format)
    {
        using var texture = CreateTexture(format, 4, 4);
        using var target = new GpuTarget(12, 12);
        using var renderer = new GpuRenderer(Device);
        foreach (var alpha in s_alphas)
        {
            var words = MakePixels(format, 16, alpha);
            Device.UpdateTexture(texture, words, 0, 0, 0, 4, 4, 1, 0, 0);
            var image = new TextureImage(texture, alpha) { Primaries = ColorPrimaries.DisplayP3, IsSrgbEncoded = alpha == BitmapAlpha.Opaque };
            var reference = ReferenceBitmap(new(4, 4), Array.ConvertAll(words, word => ReadReference(format, word, alpha, alpha == BitmapAlpha.Opaque, ColorPrimaries.DisplayP3)));
            foreach (var place in new[] { "slot", "surface", "layer" })
            {
                foreach (var p3Output in new[] { false, true })
                {
                    AssertColors(Render(reference), Render(image), 0.012f, $"{format}, {alpha}, {place}, P3 output={p3Output}");

                    Vector4[] Render(ImageSource source)
                    {
                        using var surface = renderer.CreateSurface(new(12, 12), new() { IsFloat16 = true, BlendSpace = BlendSpace.EncodedDisplayP3 });
                        var recorder = new PictureRecorder();
                        var slot = new ImageSlot(source.Size);
                        slot.SetContent(source);
                        if (place == "layer")
                        {
                            using var layer = recorder.Layer(new() { Opacity = 0.7 });
                            recorder.DrawImage(source, new(0, 0, 12, 12));
                        }
                        else
                        {
                            recorder.DrawImage(place == "slot" ? slot : source, new(0, 0, 12, 12));
                        }
                        if (place == "surface")
                        {
                            Assert.AreEqual(default(RenderResult), surface.Render(recorder.Finish()));
                            recorder.DrawImage(surface.View, new(0, 0, 12, 12));
                        }
                        var options = new RenderOptions
                        {
                            Output = p3Output ? new() { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb } : default,
                        };
                        return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
                    }
                }
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Fallbacks_KeepTheirOwnColorsInTheSameSlot(bool floatFallback)
    {
        var fallback = new Bitmap(new(4, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight,
            [180, 90, 20, 128, 40, 190, 110, 0, 20, 10, 250, 255, 0, 240, 40, 85]);
        if (floatFallback)
        {
            fallback = fallback.ConvertTo(BitmapFormat.RgbaF16Linear);
        }
        using var texture = CreateTexture(PixelFormat.B10_G10_R10_A2_UNorm, 4, 1);
        var words = MakePixels(texture.Format, 4, BitmapAlpha.Opaque);
        Device.UpdateTexture(texture, words, 0, 0, 0, 4, 1, 1, 0, 0);
        var image = new TextureImage(texture, BitmapAlpha.Opaque) { Primaries = ColorPrimaries.DisplayP3, IsSrgbEncoded = true, Fallback = fallback };
        Assert.IsFalse(image.IsOpaque);
        var slot = new ImageSlot(new(4, 1));
        slot.SetContent(image);
        var recorder = new PictureRecorder();
        recorder.DrawImage(slot, new(0, 0, 4, 1));
        var picture = recorder.Finish();
        recorder.DrawImage(fallback, new(0, 0, 4, 1));
        var fallbackPicture = recorder.Finish();
        var cpu = new BitmapRenderer();
        var cpuTarget = new WritableBitmap(new(4, 1), BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear);
        var cpuReference = new WritableBitmap(new(4, 1), BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear);
        cpu.Render(cpuReference, fallbackPicture, default);
        cpu.Render(cpuTarget, picture, default);
        CollectionAssert.AreEqual(cpuReference.ToBitmap().Pixels.ToArray(), cpuTarget.ToBitmap().Pixels.ToArray());

        using var target = new GpuTarget(4, 1);
        using var renderer = new GpuRenderer(Device);
        var live = target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default));
        AssertColors(Array.ConvertAll(words, word => ReadReference(texture.Format, word, BitmapAlpha.Opaque, true, ColorPrimaries.DisplayP3)), live, 0.003f, "live");
        texture.Dispose();
        AssertColors(target.Draw(commands => renderer.Render(commands, target.Framebuffer, fallbackPicture, default)),
            target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default)), 0.001f, "disposed fallback");
    }

    [TestMethod]
    public void ColorOptions_RejectUnsupportedValuesAndKeepTheCommonPipeline()
    {
        using var texture = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm, 1, 1);
        var ordinary = new TextureImage(texture, BitmapAlpha.Opaque);
        Assert.AreEqual(ColorPrimaries.Automatic, ordinary.Primaries);
        Assert.IsFalse(ordinary.IsSrgbEncoded);
        Assert.AreEqual(ImageColors.Srgb, ordinary.Colors);
        Assert.IsFalse(GpuImage.IsRare(GpuImage.CreateFlags(GpuImageFilter.Linear, ordinary.Colors, default)));
        Assert.AreEqual(ordinary.Colors, new TextureImage(texture, BitmapAlpha.Opaque) { Primaries = ColorPrimaries.Srgb }.Colors);
        Assert.AreEqual(ImageColors.EncodedAlpha | ImageColors.DisplayP3,
            new TextureImage(texture, BitmapAlpha.Opaque) { Primaries = ColorPrimaries.DisplayP3, IsSrgbEncoded = true }.Colors);
        Assert.AreEqual(ImageColors.EncodedAlpha | ImageColors.DisplayP3,
            new TextureImage(texture, BitmapAlpha.Opaque) { IsSrgbEncoded = true, Primaries = ColorPrimaries.DisplayP3 }.Colors);
        foreach (var primaries in new[] { ColorPrimaries.Rec2020, (ColorPrimaries)255 })
        {
            Assert.ThrowsExactly<ArgumentException>(() => new TextureImage(texture, BitmapAlpha.Opaque) { Primaries = primaries });
        }
        foreach (var alpha in s_alphas.AsSpan(1))
        {
            Assert.ThrowsExactly<ArgumentException>(() => new TextureImage(texture, alpha) { Primaries = ColorPrimaries.DisplayP3, IsSrgbEncoded = true });
            Assert.ThrowsExactly<ArgumentException>(() => new TextureImage(texture, alpha) { IsSrgbEncoded = true, Primaries = ColorPrimaries.DisplayP3 });
        }
        foreach (var format in new[] { PixelFormat.R16_G16_B16_A16_Float, PixelFormat.R11_G11_B10_Float })
        {
            using var floats = CreateTexture(format, 1, 1);
            Assert.AreEqual(ImageColors.Extended | ImageColors.DisplayP3, new TextureImage(floats, BitmapAlpha.Opaque) { Primaries = ColorPrimaries.DisplayP3 }.Colors);
            Assert.ThrowsExactly<ArgumentException>(() => new TextureImage(floats, BitmapAlpha.Opaque) { IsSrgbEncoded = true });
        }
        using var srgb = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, 1, 1);
        Assert.AreEqual(ImageColors.Srgb, new TextureImage(srgb, BitmapAlpha.Opaque) { IsSrgbEncoded = true }.Colors);
        Assert.AreEqual(ImageColors.DecodedAlpha | ImageColors.DisplayP3,
            new TextureImage(srgb, BitmapAlpha.PremultipliedEncoded) { Primaries = ColorPrimaries.DisplayP3 }.Colors);
        Assert.AreEqual(ImageColors.Extended, new TextureImage(texture, BitmapAlpha.Opaque)
        {
            Primaries = ColorPrimaries.DisplayP3, IsSrgbEncoded = true, SurfaceColors = ImageColors.Extended,
        }.Colors);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SwizzleValidation_IsIndependentOfInitializerOrder(bool primariesFirst)
    {
        using var texture = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, 1, 1);
        var description = new TextureViewDescription(texture)
        {
            Swizzle = new(TextureComponent.Alpha, TextureComponent.Green, TextureComponent.Blue, TextureComponent.Red),
        };
        using var view = Device.CreateTextureView(description);
        Assert.ThrowsExactly<ArgumentException>(() => primariesFirst
            ? new TextureImage(view, BitmapAlpha.PremultipliedEncoded) { Primaries = ColorPrimaries.DisplayP3, IsSrgbEncoded = false }
            : new TextureImage(view, BitmapAlpha.PremultipliedEncoded) { IsSrgbEncoded = false, Primaries = ColorPrimaries.DisplayP3 });
        // Opaque sRGB is decoded by the texture unit, not undone in the shader. Both initializers remain valid.
        var opaque = primariesFirst
            ? new TextureImage(view, BitmapAlpha.Opaque) { Primaries = ColorPrimaries.DisplayP3, IsSrgbEncoded = true }
            : new TextureImage(view, BitmapAlpha.Opaque) { IsSrgbEncoded = true, Primaries = ColorPrimaries.DisplayP3 };
        Assert.AreEqual(ImageColors.DisplayP3, opaque.Colors);
        description.Swizzle = new(TextureComponent.Blue, TextureComponent.Green, TextureComponent.Red, TextureComponent.Alpha);
        using var colors = Device.CreateTextureView(description);
        Assert.AreEqual(ImageColors.DecodedAlpha | ImageColors.DisplayP3,
            new TextureImage(colors, BitmapAlpha.PremultipliedEncoded) { Primaries = ColorPrimaries.DisplayP3 }.Colors);
    }

    private static Texture CreateTexture(PixelFormat format, uint width, uint height, uint levels = 1)
        => Device.CreateTexture(TextureDescription.Texture2D(width, height, levels, 1, format, TextureUsage.Sampled));

    private static Vector4[] Draw(GpuRenderer renderer, GpuTarget target, ImageSource image, RectF64 area, ImageFilter filter)
    {
        var recorder = new PictureRecorder();
        recorder.DrawImage(image, area, new() { Filter = filter });
        return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
    }

    private static uint[] MakePixels(PixelFormat format, int count, BitmapAlpha alpha)
    {
        var pixels = new uint[count];
        for (var i = 0; i < count; i++)
        {
            var a = i % 4 / 3f;
            var scale = alpha == BitmapAlpha.Opaque ? 1 : a;
            pixels[i] = Pack(format, new((i % 2 == 0 ? 0.8f : 0.1f) * scale, (i % 3 == 0 ? 0.1f : 0.7f) * scale, 0.3f * scale, a));
        }
        return pixels;
    }

    private static uint Pack(PixelFormat format, Vector4 color)
    {
        if (format is PixelFormat.B8_G8_R8_A8_UNorm or PixelFormat.B8_G8_R8_A8_UNorm_SRgb or PixelFormat.B10_G10_R10_A2_UNorm)
        {
            (color.X, color.Z) = (color.Z, color.X);
        }
        var bits = format is PixelFormat.R10_G10_B10_A2_UNorm or PixelFormat.B10_G10_R10_A2_UNorm ? 10 : 8;
        var max = (1u << bits) - 1;
        var alphaMax = bits == 10 ? 3u : 255u;
        return (uint)MathF.Round(color.X * max) | (uint)MathF.Round(color.Y * max) << bits
            | (uint)MathF.Round(color.Z * max) << (bits * 2) | (uint)MathF.Round(color.W * alphaMax) << (bits * 3);
    }

    private static Vector4 ReadReference(PixelFormat format, uint word, BitmapAlpha alpha, bool encoded, ColorPrimaries primaries)
    {
        var bits = format is PixelFormat.R10_G10_B10_A2_UNorm or PixelFormat.B10_G10_R10_A2_UNorm ? 10 : 8;
        var max = (1u << bits) - 1;
        var a = alpha == BitmapAlpha.Opaque ? 1 : (word >> (bits * 3)) / (bits == 10 ? 3.0 : 255.0);
        var r = (word & max) / (double)max;
        var g = (word >> bits & max) / (double)max;
        var b = (word >> (bits * 2) & max) / (double)max;
        if (format is PixelFormat.B8_G8_R8_A8_UNorm or PixelFormat.B8_G8_R8_A8_UNorm_SRgb or PixelFormat.B10_G10_R10_A2_UNorm)
        {
            (r, b) = (b, r);
        }
        return ToSrgb(new((float)Read(r), (float)Read(g), (float)Read(b), (float)a), primaries);

        double Read(double value)
        {
            if (alpha == BitmapAlpha.PremultipliedEncoded)
            {
                return a == 0 ? 0 : OutputColorReference.DecodeMirrored(Math.Min(value, a) / a) * a;
            }
            return encoded || format is PixelFormat.R8_G8_B8_A8_UNorm_SRgb or PixelFormat.B8_G8_R8_A8_UNorm_SRgb
                ? OutputColorReference.DecodeMirrored(value) : value;
        }
    }

    private static Vector4 ToSrgb(Vector4 color, ColorPrimaries primaries)
    {
        if (primaries == ColorPrimaries.DisplayP3)
        {
            var (r, g, b) = OutputColorReference.ApplyMatrix(OutputColorReference.DisplayP3ToSrgb, color.X, color.Y, color.Z);
            return new((float)r, (float)g, (float)b, color.W);
        }
        return color;
    }

    private static Bitmap ReferenceBitmap(Size32 size, Vector4[] colors)
    {
        var halves = new Half[colors.Length * 4];
        for (var i = 0; i < colors.Length; i++)
        {
            halves[i * 4] = (Half)colors[i].X;
            halves[i * 4 + 1] = (Half)colors[i].Y;
            halves[i * 4 + 2] = (Half)colors[i].Z;
            halves[i * 4 + 3] = (Half)colors[i].W;
        }
        return new(size, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, MemoryMarshal.AsBytes(halves.AsSpan()));
    }

    private static void AssertColors(Vector4[] expected, Vector4[] actual, float tolerance, string message)
    {
        Assert.AreEqual(expected.Length, actual.Length, message);
        for (var i = 0; i < actual.Length; i++)
        {
            Assert.IsLessThan(tolerance, Vector4.Distance(expected[i], actual[i]), $"{message}, pixel {i}: expected {expected[i]}, actual {actual[i]}");
        }
    }
}
