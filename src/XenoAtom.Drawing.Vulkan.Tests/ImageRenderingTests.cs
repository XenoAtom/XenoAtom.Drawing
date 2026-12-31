using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests;
using XenoAtom.Drawing.Tests.Colors;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Compares images with <see cref="ExactImage"/> for the middle of each pixel.</summary>
[TestClass]
[TestCategory("Part4")]
public sealed class ImageRenderingTests
{
    private const int Width = 160;
    private const int Height = 120;

    // The texture unit mixes pixels with shares of 8 bits, which is up to 1/256 for the two directions if it takes the nearest one. A stored
    // number is rounded by half a step of 255, which is up to 0.0045 in linear light.
    private const double MaxError = 0.009;

    // What the shares of this device add in each of the two directions, beyond the nearest one and a color with 16 bits.
    private static readonly Lazy<double> s_shareError = new(() => Math.Max(0, MeasureShareError() - 1.0 / 512 - 1.0 / 4096));

    private static readonly RectF64 s_all = new(0, 0, Width, Height);

    private static readonly (BitmapFormat Format, BitmapAlpha Alpha)[] s_formats =
    [
        (BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), (BitmapFormat.Bgra8Srgb, BitmapAlpha.Straight), (BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear),
        (BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque), (BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque), (BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight),
        (BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Straight), (BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded), (BitmapFormat.Rgba8DisplayP3, BitmapAlpha.PremultipliedEncoded),
        (BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedEncoded),
    ];

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void NaNInAnImage_IsZero(PainterKind kind)
    {
        // As NaN, it would be in all pixels that a filter or a blur reads it for.
        using var painter = new TestPainter(kind, Width, Height);
        var size = new Size32(24, 18);
        foreach (var alpha in Enum.GetValues<BitmapAlpha>())
        {
            foreach (var isWritable in new[] { false, true })
            {
                ImageSource image = CreateHalves(Half.NaN), expectedImage = CreateHalves(Half.Zero);
                foreach (var filter in Enum.GetValues<ImageFilter>())
                {
                    foreach (var blur in new[] { 0, 6 })
                    {
                        var (expected, actual) = (Draw(expectedImage), Draw(image));
                        for (var i = 0; i < expected.Length; i++)
                        {
                            // A comparison with NaN is false.
                            Assert.IsTrue(Vector4.Distance(expected[i], actual[i]) < 0.001f, $"{alpha}, {filter}, blur {blur}, pixel {i % Width}, {i / Width}: {actual[i]} instead of {expected[i]}");
                        }

                        Vector4[] Draw(ImageSource source) => painter.Draw(recorder =>
                        {
                            using var layer = recorder.Layer(new LayerOptions { Blur = blur });
                            recorder.DrawImage(source, new RectF64(20, 15, 44, 33), new() { Filter = filter });
                            recorder.DrawImage(source, new RectF64(60, 10, 140, 70), new() { Filter = filter });
                            recorder.DrawImage(source, new RectF64(20, 60, 29, 67), new() { Filter = filter });
                        });
                    }
                }

                // One pixel is the number in all four, and in another one only its green.
                ImageSource CreateHalves(Half number)
                {
                    var bitmap = Bitmap.Create(size, BitmapFormat.RgbaF16Linear, alpha, number, (pixels, number) =>
                    {
                        var halves = MemoryMarshal.Cast<byte, Half>(pixels);
                        halves.Fill((Half)0.5);
                        halves.Slice((9 * size.Width + 12) * 4, 4).Fill(number);
                        halves[(4 * size.Width + 5) * 4 + 1] = number;
                    });
                    return isWritable ? new WritableBitmap(bitmap) : bitmap;
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, BlendSpace.Linear)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, BlendSpace.Linear)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, BlendSpace.EncodedSrgb)]
    public void AnImageWithItsSize_KeepsItsBytes(PixelFormat format, BlendSpace blendSpace)
    {
        // All numbers of a color, in a texture that images share and in one of its own, at whole pixels. A quarter turn shows whole pixels too.
        using var rented = RendererPool.Rent(out var renderer);
        const int all = 320;
        using var target = new GpuTarget(all, all, hasDepth: false, format);
        var first = CreateImage(1, new(37, 21), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        foreach (var size in new Size32[] { new(256, 8), new(300, 10) })
        {
            var bitmap = Bitmap.Create(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, size, static (pixels, size) =>
            {
                for (var i = 0; i < pixels.Length; i++)
                {
                    pixels[i] = (byte)(i % 4 == 3 ? 255 : i / 4 % size.Width + 37 * (i % 4) + i / 4 / size.Width);
                }
            });
            foreach (var filter in Enum.GetValues<ImageFilter>())
            {
                for (var turns = 0; turns < 4; turns++)
                {
                    var matrix = turns switch
                    {
                        0 => new Matrix3x2F64(1, 0, 0, 1, 7, 5),
                        1 => new(0, 1, -1, 0, size.Height + 7, 5),
                        2 => new(-1, 0, 0, -1, size.Width + 7, size.Height + 5),
                        _ => new(0, -1, 1, 0, 7, size.Width + 5),
                    };
                    var recorder = new PictureRecorder();
                    recorder.DrawImage(first, new(280, 310, 290, 320));
                    recorder.DrawImage(bitmap, new(0, 0, size.Width, size.Height), new() { Filter = filter }, matrix);
                    var pixels = target.Draw<ColorRgba8>(commands => renderer.Render(commands, target.Framebuffer, recorder, new() { BlendSpace = blendSpace }));
                    var expected = MemoryMarshal.Cast<byte, ColorRgba8>(bitmap.Pixels);
                    for (var i = 0; i < expected.Length; i++)
                    {
                        var place = matrix.Transform(new PointF64(i % size.Width + 0.5, i / size.Width + 0.5));
                        Assert.AreEqual(expected[i], pixels[(int)place.Y * all + (int)place.X], $"{size}, {filter}, {turns} quarter turns, pixel {i % size.Width}, {i / size.Width}");
                    }
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, BlendSpace.Linear)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, BlendSpace.EncodedSrgb)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, BlendSpace.Linear)]
    public void DisplayP3_BecomesSrgb(PixelFormat format, BlendSpace blendSpace)
    {
        // At whole pixels, nothing but the primaries keeps the bytes from being copied. Only floats keep the colors that sRGB does not have.
        using var rented = RendererPool.Rent(out var renderer);
        var isFloat = format == PixelFormat.R32_G32_B32_A32_Float;

        // The error of this GPU when it stores a light in sRGB, and a little for the light between two of those that are measured. It can be large, so the other two
        // targets check the colors more exactly.
        var limit = format == PixelFormat.R8_G8_B8_A8_UNorm_SRgb ? SrgbTexture.WriteError + 0.05 : 0;
        using var target = new GpuTarget(Width, Height, hasDepth: false, format);
        foreach (var size in new Size32[] { new(100, 80), new(300, 80) })
        {
            var bitmap = CreateImage(3, size, BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque);
            var recorder = new PictureRecorder();
            recorder.DrawImage(bitmap, RectF64.FromSize(16, 5, size.Width, size.Height));
            Action<CommandBuffer> draw = commands => renderer.Render(commands, target.Framebuffer, recorder, new() { BlendSpace = blendSpace });
            var floats = isFloat ? target.Draw(draw) : [];
            var bytes = isFloat ? [] : target.Draw<ColorRgba8>(draw);
            for (var y = 0; y < size.Height; y++)
            {
                for (var x = 0; x < Math.Min(size.Width, Width - 16); x++)
                {
                    // The light that this GPU reads for the three numbers, so that its own error in it does not count
                    var pixel = bitmap.GetRow(y).Slice(x * 4, 3);
                    var expected = ColorReference.FromDisplayP3(SrgbTexture.Light[pixel[0]], SrgbTexture.Light[pixel[1]], SrgbTexture.Light[pixel[2]]);
                    var index = (y + 5) * Width + x + 16;
                    for (var i = 0; i < 3; i++)
                    {
                        if (isFloat)
                        {
                            // The shader has the matrix as floats, and adds three products of up to 1.3.
                            Assert.AreEqual(expected[i], floats[index][i], 1e-6, $"{size}, {x}, {y}, {i}");
                            continue;
                        }

                        var actual = i == 0 ? bytes[index].R : i == 1 ? bytes[index].G : bytes[index].B;
                        var number = ColorReference.Encode(Math.Clamp(expected[i], 0, 1)) * 255;
                        if (blendSpace == BlendSpace.EncodedSrgb)
                        {
                            if (!SrgbTexture.IsUnorm8(number, actual))
                            {
                                // Vulkan permits either adjacent UNORM value. Require the device to make the
                                // same choice for an independent solid gray without a texture or a P3 matrix.
                                // On the RTX 4070 even 4.529 steps became 4 in both draws.
                                Assert.IsLessThan(1.0, Math.Abs(number - actual));
                                var gray = number / 255;
                                var control = new PictureRecorder();
                                control.FillRect(s_all, Color.FromEncodedSrgb(gray, gray, gray));
                                var stored = target.Draw<ColorRgba8>(commands => renderer.Render(commands, target.Framebuffer, control, new() { BlendSpace = blendSpace }));
                                Assert.AreEqual(stored[index].R, actual, $"{size}, {x}, {y}, {i}: {number} gave {actual}");
                            }
                        }
                        else
                        {
                            Assert.AreEqual(number, actual, limit, $"{size}, {x}, {y}, {i}");
                        }
                    }
                }
            }
        }
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void AnImageOnWholePixels_IsReadWithoutAFilter()
    {
        var builder = new FrameBuilder(new(new()));
        var image = CreateImage(1, new(40, 30), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var place = RectF64.FromSize(10, 12, 40, 30);
        Check(0, 1, recorder => recorder.DrawImage(image, place, new() { Filter = ImageFilter.Cubic }));
        foreach (var filter in new[] { ImageFilter.LinearMipmap, ImageFilter.Linear })
        {
            var options = new ImageOptions { Filter = filter };
            Check(1, 1, recorder => recorder.DrawImage(image, place, options));
            Check(1, 1, recorder => recorder.DrawImage(image, RectF64.FromSize(5, 6, 20, 15), options, Matrix3x2F64.CreateScale(2)));
            Check(1, 1, recorder => recorder.DrawImage(image, RectF64.FromSize(2, 4, 40 / 1.5, 20), options, Matrix3x2F64.CreateScale(1.5)));
            Check(1, 1, recorder => recorder.DrawImage(image, RectF64.FromSize(0.1, 0.7, 4, 3), options, Matrix3x2F64.CreateScale(10)));
            Check(1, 1, recorder => recorder.DrawImage(image, RectF64.FromSize(-7, 3, 10, 9), options with { Source = new(20, 10, 30, 19) }));
            Check(1, 1, recorder => recorder.FillEllipse(s_all, new ImagePattern(image) { Filter = filter, TileX = ImageTile.Repeat, TileY = ImageTile.Mirror, Transform = Matrix3x2F64.CreateTranslation(1e6, -7) }));

            Check(0, 1, recorder => recorder.DrawImage(image, place, options, Matrix3x2F64.CreateTranslation(0.5, 0)));
            Check(0, 1, recorder => recorder.DrawImage(image, place, options, Matrix3x2F64.CreateTranslation(0, 0.001)));
            Check(0, 1, recorder => recorder.DrawImage(image, RectF64.FromSize(10, 12, 40, 30.001), options));
            Check(0, 1, recorder => recorder.DrawImage(image, place, options with { Source = new(0.5, 0, 40.5, 30) }));
            Check(0, 1, recorder => recorder.DrawImage(image, place, options, Matrix3x2F64.CreateRotation(1e-6)));
            Check(0, 1, recorder => recorder.DrawImage(image, place, options, Matrix3x2F64.CreateRotation(Math.PI, new(40, 40))));
            Check(0, 1, recorder => recorder.FillEllipse(s_all, new ImagePattern(image) { Filter = filter, Transform = Matrix3x2F64.CreateTranslation(0.25, 0) }));

            // Of nine parts, only the corners have their size.
            Check(4, 9, recorder => recorder.DrawImage(image, RectF64.FromSize(10, 12, 100, 90), options with { NineSliceCenter = new(10, 10, 20, 20) }));
        }

        void Check(int count, int total, Action<PictureRecorder> draw)
        {
            var recorder = new PictureRecorder();
            draw(recorder);
            builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, Width, Height), hasDepth: false);
            var images = builder.Paints.Paints.ToArray().Where(paint => (paint.Flags & 0xFF) == (uint)GpuPaintKind.Image).ToArray();
            Assert.HasCount(total, images);
            Assert.AreEqual(count, images.Count(paint => (GpuImageFilter)(paint.Flags >> 20 & 0xF) == GpuImageFilter.Nearest));
        }
    }

    [TestMethod]
    public void AnImageOnWholePixels_LooksAsWithItsFilter()
    {
        // A source that is moved so little is not at a whole pixel any more. A color then changes by the share of a neighbor, which the texture
        // unit rounds to 1/256 in each direction. The edges of the destination stay where they are.
        const double shift = 2e-5;
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        LeaveOldMemory(renderer);
        var random = new RandomNumbers(6);
        for (var i = 0; i < 96; i++)
        {
            var (format, alpha) = s_formats[i % s_formats.Length];
            var bitmap = CreateImage(i, i % 5 == 0 ? new(300 + i, 200) : new(1 + random.NextInt(100), 1 + random.NextInt(80)), format, alpha);
            var all = new Rect32(0, 0, bitmap.Width, bitmap.Height);
            var source = i % 2 == 0 ? all : Rect32.FromSize(random.NextInt(bitmap.Width), random.NextInt(bitmap.Height), 1 + random.NextInt(bitmap.Width), 1 + random.NextInt(bitmap.Height));
            var destination = RectF64.FromSize(random.NextInt(40), random.NextInt(30), source.Width, source.Height);
            foreach (var filter in new[] { ImageFilter.LinearMipmap, ImageFilter.Linear })
            {
                var (pixels, filtered) = (Draw(0), Draw(shift));
                for (var j = 0; j < pixels.Length; j++)
                {
                    var error = Vector4.Abs(pixels[j] - filtered[j]);
                    Assert.IsLessThan(2.1f / 256, Math.Max(Math.Max(error.X, error.Y), Math.Max(error.Z, error.W)), $"Image {i}, {bitmap}, {filter}, {source}, pixel {j % Width}, {j / Width}: {pixels[j]} and {filtered[j]}");
                }

                Vector4[] Draw(double move)
                {
                    var recorder = new PictureRecorder();
                    recorder.DrawImage(bitmap, destination, new() { Source = new(source.Left + move, source.Top + move, source.Right + move, source.Bottom + move), Filter = filter });
                    return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
                }
            }
        }
    }

    [TestMethod]
    [DataRow(ImageFilter.LinearMipmap)]
    [DataRow(ImageFilter.Linear)]
    [DataRow(ImageFilter.Cubic)]
    public void AnImage_LooksTheSameAnywhereInItsTexture(ImageFilter filter)
    {
        // One of the two renderers has other images in the texture before.
        using var target = new GpuTarget(Width, Height);
        var random = new RandomNumbers(12);
        for (var i = 0; i < 12; i++)
        {
            using var rented = RendererPool.Rent(out var renderer);
            using var rentedOtherRenderer = RendererPool.Rent(out var otherRenderer);
            var (recorder, others) = (new PictureRecorder(), new PictureRecorder());
            for (var j = 0; j < 5; j++)
            {
                others.DrawImage(CreateImage(100 + i * 5 + j, new(1 + random.NextInt(256), 1 + random.NextInt(256)), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), s_all);
            }
            target.Draw(commands => otherRenderer.Render(commands, target.Framebuffer, others, default));

            var bitmap = CreateImage(i, new(1 + random.NextInt(256), 1 + random.NextInt(256)), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
            recorder.DrawImage(bitmap, s_all, new() { Filter = filter }, Matrix3x2F64.CreateRotation(random.Next(-0.3, 0.3)));
            var expected = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            var actual = target.Draw(commands => otherRenderer.Render(commands, target.Framebuffer, recorder, default));
            var wrong = expected.AsSpan().CommonPrefixLength(actual);
            Assert.AreEqual(expected.Length, wrong, $"Image {i}, {bitmap}, pixel {wrong % Width}, {wrong / Width}");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheEdgesOfAnImage_NeverShowWhatIsBesideThem(bool hasRarePaint)
    {
        // The pixels to show are red. Beside them are cyan ones of the same image, or other images in the texture, whose edges can be cyan too. So each share
        // of them is seen in green and blue. The rare paint, also in red, makes the other shader draw the images. Its own red has 7e-8 of the others.
        const double maxError = 1e-6;
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        LeaveOldMemory(renderer);
        var red = new LinearGradient(new(0, 0), new(5, 0), Colors.Red, Colors.Red.WithAlpha(0.5f)) { Spread = GradientSpread.Repeat };
        var random = new RandomNumbers(21);
        for (var i = 0; i < 240; i++)
        {
            var format = (i % 3) switch { 0 => BitmapFormat.Rgba8Srgb, 1 => BitmapFormat.Rgb10Srgb, _ => BitmapFormat.RgbaF16Linear };
            var size = (i / 3 % 3) switch
            {
                0 => new Size32(1 + random.NextInt(200), 1 + random.NextInt(200)), // Shares a texture
                1 => new Size32(512 << random.NextInt(3), 1 << random.NextInt(7)),
                _ => new Size32(257 + random.NextInt(3700), 1 + random.NextInt(60)),
            };
            var (left, top) = (random.NextInt(size.Width), random.NextInt(size.Height));
            var part = i % 4 == 0 ? new(0, 0, size.Width, size.Height) : Rect32.FromSize(left, top, 1 + random.NextInt(Math.Min(100, size.Width - left)), 1 + random.NextInt(size.Height - top));
            var bitmap = CreateRedPart(size, part, format);
            var source = new RectF64(part.Left + random.Next(0, 0.4), part.Top + random.Next(0, 0.4), part.Right - random.Next(0, 0.4), part.Bottom - random.Next(0, 0.4));
            var options = new ImageOptions { Source = source, Filter = i % 2 == 0 ? ImageFilter.Linear : ImageFilter.LinearMipmap };
            var destination = new RectF64(random.NextInt(40), random.NextInt(30), 80 + random.NextInt(70), 60 + random.NextInt(50));

            var recorder = new PictureRecorder();
            if (hasRarePaint)
            {
                recorder.FillRect(new(0, 0, 20, 20), red);
            }
            recorder.DrawImage(bitmap, destination, options, CreateMatrix(random, i / 9 % 3));
            var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            var isVisible = false;
            for (var j = 0; j < pixels.Length; j++)
            {
                var pixel = pixels[j];
                isVisible |= pixel.W == 1;
                Assert.IsTrue(Math.Max(Math.Abs(pixel.Y), Math.Abs(pixel.Z)) <= maxError && Math.Abs(pixel.X - pixel.W) <= maxError, $"Image {i}, {bitmap}, {options.Filter}, {source}, pixel {j % Width}, {j / Width}: {pixel}");
            }
            Assert.IsTrue(isVisible, $"Image {i}");
        }
        GpuDevice.CheckMessages();
    }

    // An image that is red in a part, and cyan around it
    private static Bitmap CreateRedPart(Size32 size, Rect32 part, BitmapFormat format)
    {
        var hasTenBits = format == BitmapFormat.Rgb10Srgb;
        var bitmap = Bitmap.Create(size, hasTenBits ? format : BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, (size, part, hasTenBits), static (bytes, state) =>
        {
            var (size, part, hasTenBits) = state;
            var (red, cyan) = hasTenBits ? (0xC00003FF, 0xFFFFFC00) : (0xFF0000FF, 0xFFFFFF00);
            var pixels = MemoryMarshal.Cast<byte, uint>(bytes);
            pixels.Fill(cyan);
            for (var y = part.Top; y < part.Bottom; y++)
            {
                pixels.Slice(y * size.Width + part.Left, part.Width).Fill(red);
            }
        });
        return format == BitmapFormat.RgbaF16Linear ? bitmap.ConvertTo(format) : bitmap;
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, BlendSpace.Linear)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, BlendSpace.EncodedSrgb)]
    public void ClippingALinearImage_KeepsSaturatedRedAtAHalfTie(PixelFormat format, BlendSpace blendSpace)
    {
        // Red equals alpha. Green exceeds it, so both products must clip to the same value.
        // The first pair averages to a half-float tie, the second tests truncation at a half.
        var bitmap = Bitmap.Create(new(4, 1), BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, 0, static (pixels, _) =>
        {
            var values = MemoryMarshal.Cast<byte, Half>(pixels);
            values.Clear();
            values[0] = values[3] = (Half)(2035f / 2048);
            values[4] = values[7] = (Half)(2036f / 2048);
            values[8] = values[11] = values[12] = values[15] = (Half)(41f / 64);
            values[1] = values[5] = values[9] = values[13] = Half.One;
        });
        var pattern = new ImagePattern(bitmap)
        {
            Filter = ImageFilter.Linear,
            TileX = ImageTile.Repeat,
            Transform = Matrix3x2F64.CreateTranslation(-0.5, 0),
        };
        // Either half is fine. If they differ, the matrix turns that step into a visible red.
        var matrix = new ColorMatrix(new(-2048, 2048, 0, 0), default, default, Vector4.UnitW, default);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { ColorMatrix = matrix }))
        {
            recorder.FillRect(new(0, 0, 3, 1), pattern);
        }
        using var rented = RendererPool.Rent(out var renderer);
        using var target = new GpuTarget(3, 1, hasDepth: false, format);
        var pixels = target.Draw<ColorRgba8>(commands => renderer.Render(commands, target.Framebuffer, recorder, new() { Background = default(Color), BlendSpace = blendSpace }));
        foreach (var pixel in pixels)
        {
            Assert.IsGreaterThan((byte)0, pixel.A);
            Assert.AreEqual(pixel.G, pixel.R);
        }
    }

    [TestMethod]
    public void SaturatedRed_StaysSaturatedInBothImageFormats()
    {
        var red = Bitmap.Create(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0,
            static (bytes, _) => MemoryMarshal.Cast<byte, ColorRgba8>(bytes)[0] = new(255, 0, 0));
        using var rented = RendererPool.Rent(out var renderer);
        using var target = new GpuTarget(1, 1, hasDepth: false, PixelFormat.R8_G8_B8_A8_UNorm);
        // A red just below one can round to a different half than the alpha after opacity.
        var matrix = new ColorMatrix(-2048 * Vector4.UnitX, default, default, Vector4.UnitW, 2047.5f * Vector4.UnitX);
        foreach (var opacity in new[] { 4071f / 4096, 41f / 64 })
        {
            var pixel = Draw(red);
            Assert.AreEqual(Draw(red.ConvertTo(BitmapFormat.RgbaF16Linear)), pixel);
            Assert.IsGreaterThan((byte)0, pixel.A);
            Assert.AreEqual(pixel.G, pixel.R);

            ColorRgba8 Draw(Bitmap image)
            {
                var recorder = new PictureRecorder();
                using (recorder.Layer(new LayerOptions { ColorMatrix = matrix }))
                {
                    recorder.DrawImage(image, new(0, 0, 1, 1), new() { Filter = ImageFilter.Nearest, Opacity = opacity });
                }
                var options = new RenderOptions { BlendSpace = BlendSpace.EncodedSrgb, Background = default(Color) };
                return target.Draw<ColorRgba8>(commands => renderer.Render(commands, target.Framebuffer, recorder, options))[0];
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.GpuWithoutTextureUnit)]
    public void TheFirstImageLevel_KeepsAHalfStepAtAnOddWidth(PainterKind kind)
    {
        // A tie must survive both a single read and the first contribution of a smaller level.
        // Multiplication by 41 and its rounded reciprocal can push the place below the tie.
        var bitmap = Bitmap.Create(new(41, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            pixels.Clear();
            pixels[2] = pixels[4] = 255;
        });
        using var painter = new TestPainter(kind, 1, 1);
        Check(1, 1, ImageFilter.Linear);
        // The second level contributes less than half an ulp at 1/256.
        Check(3, Math.Sqrt(2) * (1 + 1e-10), ImageFilter.LinearMipmap);

        void Check(int column, double scale, ImageFilter filter)
        {
            var pattern = new ImagePattern(bitmap)
            {
                Filter = filter,
                TileX = ImageTile.Repeat,
                Transform = Matrix3x2F64.CreateTranslation(-column - 0.5 - 1.0 / 512, 0)
                    * Matrix3x2F64.CreateScale(1 / scale, 1) * Matrix3x2F64.CreateTranslation(0.5, 0),
            };
            var pixels = painter.Draw(recorder => recorder.FillRect(new(0, 0, 1, 1), pattern));
            // The wrong side of the tie loses the whole share. How a device rounds the light is far below a quarter of it.
            Assert.AreEqual(1f / 256, pixels[0].X, 1f / 1024, $"{filter}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void TheFiltersPhoto_KeepsTheNearerShare(PainterKind kind)
    {
        // The horizontal transform at (232, 390) on the Filters page. Only column 355 is white.
        // 90 + (232.5 - 64) * 540 / 344 is 354.505814, just below the tie at 354.505859375.
        // In steps of 1/256 the two levels read 354 + 129/256 and 177 + 65/256.
        var bitmap = Bitmap.Create(new(720, 2), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            pixels.Clear();
            pixels[355] = pixels[720 + 355] = 255;
        }).ConvertTo(BitmapFormat.RgbaF16Linear);
        var pattern = new ImagePattern(bitmap)
        {
            Filter = ImageFilter.LinearMipmap,
            TileX = ImageTile.Repeat,
            Transform = Matrix3x2F64.CreateTranslation(-90, 0) * Matrix3x2F64.CreateScale(344.0 / 540, 1) * Matrix3x2F64.CreateTranslation(64, 0),
        };
        using var painter = new TestPainter(kind, 233, 1);
        var pixels = painter.Draw(recorder => recorder.FillRect(new(0, 0, 233, 1), pattern));
        // At level one column 177 is half white. The other side of the tie at level zero is a whole share away.
        var next = Math.Log2(540.0 / 344) - 0.5;
        var share = (1 - next) / 256;
        Assert.AreEqual(share + next * 193 / 512, pixels[232].X, share / 4);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.GpuWithoutTextureUnit)]
    public void AnExactHalfScale_SeparatesTheTwoSidesOfATie(PainterKind kind)
    {
        // Multiplication by the level width of 193 rounds both places to 69673.75.
        var bitmap = Bitmap.Create(new(386, 2), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            pixels.Clear();
            pixels[362] = pixels[363] = pixels[386 + 362] = pixels[386 + 363] = 255;
        });
        using var painter = new TestPainter(kind, 181, 1);
        Check(1.0 / 256, 1f / 512);
        Check(1.0 / 256 - 1.0 / 32768, 0);

        void Check(double offset, float expected)
        {
            var pattern = new ImagePattern(bitmap)
            {
                Filter = ImageFilter.LinearMipmap,
                TileX = ImageTile.Repeat,
                Transform = Matrix3x2F64.CreateScale(0.5) * Matrix3x2F64.CreateTranslation(-offset * 0.5, 0),
            };
            var pixels = painter.Draw(recorder => recorder.FillRect(new(0, 0, 181, 1), pattern));
            Assert.AreEqual(expected, pixels[180].X, 1f / 2048);
        }
    }

    [TestMethod]
    public void EqualTexels_KeepTheSameBitsAtEveryShare()
    {
        // A tiled image uses the shader's own weights. A uniform video frame must have one color,
        // even at the border where the shader takes over from the texture unit.
        using var painter = new TestPainter(PainterKind.Gpu, 256, 1);
        var image = Bitmap.Create(new(2, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0,
            static (bytes, _) => MemoryMarshal.Cast<byte, ColorRgba8>(bytes).Fill(new(40, 90, 140)));
        var pattern = new ImagePattern(image) { Filter = ImageFilter.Linear, TileX = ImageTile.Repeat, Transform = Matrix3x2F64.CreateScale(256) };
        var pixels = painter.Draw(recorder => recorder.FillRect(new(0, 0, 256, 1), pattern));
        Assert.AreEqual(1f, pixels[0].W);
        Assert.IsFalse(pixels.AsSpan().ContainsAnyExcept(pixels[0]));
    }

    [TestMethod]
    [DataRow(ImageFilter.LinearMipmap)]
    [DataRow(ImageFilter.Linear)]
    [DataRow(ImageFilter.Cubic)]
    public void AnImageBetweenTwoPixels_IsFiltered(ImageFilter filter)
    {
        // Black and white columns become gray.
        var bitmap = CreateColumns();
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.DrawImage(bitmap, RectF64.FromSize(10.5, 10, 40, 30), new() { Filter = filter });
        var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        for (var x = 13; x < 48; x++)
        {
            Assert.AreEqual(0.5f, pixels[20 * Width + x].X, 1.1f / 256, $"Pixel {x}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.GpuWithoutTextureUnit)]
    public void Images_HaveTheirColors(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height, LeaveOldMemory);
        var random = new RandomNumbers(1);
        for (var i = 0; i < 240; i++)
        {
            // The images are beside each other in the texture, so a wrong pixel is one of another image.
            var (format, alpha) = s_formats[i % s_formats.Length];
            var bitmap = CreateImage(i, CreateSize(random), format, alpha);
            var size = bitmap.Size;
            RectF64? source = random.NextInt(3) switch
            {
                0 => null,
                1 => Rect32.FromSize(random.NextInt(size.Width), random.NextInt(size.Height), 1 + random.NextInt(size.Width), 1 + random.NextInt(size.Height)),
                _ => RectF64.FromPoints(new(random.Next(-3, size.Width + 3), random.Next(-3, size.Height + 3)), new(random.Next(-3, size.Width + 3), random.Next(-3, size.Height + 3))),
            };
            var destination = new RectF64(random.NextInt(40), random.NextInt(30), 80 + random.NextInt(70), 60 + random.NextInt(50));
            var options = new ImageOptions
            {
                Source = source, Filter = (ImageFilter)(i / 7 % 5), Opacity = i % 5 == 0 ? 0.5f : 1, ReadsBesideSource = i % 4 == 1, TintColor = i % 11 < 2 ? Color.FromSrgb(200, 90, 30, (byte)(i % 2 == 0 ? 255 : 150)) : null,
            };
            var matrix = CreateMatrix(random, i % 3);
            var (pixels, all) = (source ?? new(0, 0, size.Width, size.Height), new RectF64(-1e6, -1e6, 1e6, 1e6));
            // The P3 matrix amplifies the rounding of the premultiplied bytes and the sRGB
            // read, even when only one texel contributes. Start with the independently
            // checked device values, as for nearest, then apply the reference filter.
            var deviceTexels = kind != PainterKind.Cpu && (options.Filter == ImageFilter.Nearest || format == BitmapFormat.Rgba8DisplayP3);
            var reader = GetReader(painter, new(bitmap, deviceTexels), pixels, destination, options.Filter, matrix, readable: options.ReadsBesideSource ? all : pixels);
            Check(painter, recorder => recorder.DrawImage(bitmap, destination, options, matrix), recorder => recorder.FillRect(destination, Colors.White, matrix), WithTint(reader, options.TintColor),
                options.Opacity, options.Filter, $"Image {i}, {bitmap}, {options.Filter}, {source}, beside it: {options.ReadsBesideSource}, {options.TintColor}");
        }
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.GpuWithoutTextureUnit)]
    public void NineParts_HaveTheirColors(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height, LeaveOldMemory);
        var random = new RandomNumbers(2);
        for (var i = 0; i < 200; i++)
        {
            var (format, alpha) = s_formats[i % s_formats.Length];
            var bitmap = CreateImage(i, new(3 + random.NextInt(60), 3 + random.NextInt(60)), format, alpha);
            var size = bitmap.Size;

            // Some have no part at a side, and some corners are larger than the destination.
            var source = i % 4 == 0 ? new RectF64(1, 1, size.Width - 0.5, size.Height) : new RectF64(0, 0, size.Width, size.Height);
            var (left, top) = (i % 5 == 0 ? source.Left : random.Next(source.Left, source.Right - 1), i % 7 == 0 ? source.Top : random.Next(source.Top, source.Bottom - 1));
            var (right, bottom) = (i % 6 == 0 ? source.Right : random.Next(left + 0.5, source.Right), i % 8 == 0 ? source.Bottom : random.Next(top + 0.5, source.Bottom));
            var destination = RectF64.FromSize(random.NextInt(20), random.NextInt(20), i % 3 == 0 ? random.Next(3, 30) : random.Next(60, 130), i % 9 == 0 ? random.Next(3, 20) : random.Next(40, 90));
            var options = new ImageOptions { Source = source, NineSliceCenter = new(left, top, right, bottom), NineSlicePixelsPerUnit = random.Next(0.5, 3), Filter = (ImageFilter)(i / 7 % 5), ReadsBesideSource = i / 3 % 3 == 0, TintColor = i % 13 == 1 ? Colors.Teal : null };
            var matrix = CreateMatrix(random, i % 3);

            // The corners keep their proportions.
            var scale = Math.Max(options.NineSlicePixelsPerUnit, Math.Max((source.Width - (right - left)) / destination.Width, (source.Height - (bottom - top)) / destination.Height));
            double[] columns = [destination.Left, destination.Left + (left - source.Left) / scale, destination.Right - (source.Right - right) / scale, destination.Right];
            double[] rows = [destination.Top, destination.Top + (top - source.Top) / scale, destination.Bottom - (source.Bottom - bottom) / scale, destination.Bottom];
            double[] sourceColumns = [source.Left, left, right, source.Right], sourceRows = [source.Top, top, bottom, source.Bottom];
            var image = new ExactImage(bitmap, kind != PainterKind.Cpu && options.Filter == ImageFilter.Nearest);
            var parts = new Func<PointF64, Vector4D>?[9];
            Assert.IsTrue(matrix.TryInvert(out var inverse));
            Check(painter, recorder => recorder.DrawImage(bitmap, destination, options, matrix), recorder => recorder.FillRect(destination, Colors.White, matrix), place =>
            {
                var position = inverse.Transform(place);
                var (column, row) = (Find(columns, position.X), Find(rows, position.Y));
                return (parts[row * 3 + column] ??= CreatePart(column, row))(place);
            }, 1, options.Filter, $"Image {i}, {bitmap}, {options.Filter}, {options.NineSliceCenter} into {destination}, beside it: {options.ReadsBesideSource}, {options.TintColor}");

            Func<PointF64, Vector4D> CreatePart(int column, int row)
            {
                // Beside the source, but never into the next part
                var pixels = new RectF64(sourceColumns[column], sourceRows[row], sourceColumns[column + 1], sourceRows[row + 1]);
                var readable = !options.ReadsBesideSource ? pixels
                    : new(pixels.Left == source.Left ? 0 : pixels.Left, pixels.Top == source.Top ? 0 : pixels.Top, pixels.Right == source.Right ? size.Width : pixels.Right, pixels.Bottom == source.Bottom ? size.Height : pixels.Bottom);
                return WithTint(GetReader(painter, image, pixels, new(columns[column], rows[row], columns[column + 1], rows[row + 1]), options.Filter, matrix, readable), options.TintColor);
            }
        }
        GpuDevice.CheckMessages();

        // The part in which a place is. The middle of a pixel can be outside of the destination.
        static int Find(double[] edges, double place)
        {
            var index = place < edges[1] ? 0 : place < edges[2] ? 1 : 2;
            var step = index == 0 ? 1 : -1;
            while (edges[index + 1] - edges[index] < 1e-9)
            {
                index += step;
            }
            return index;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void Paints_RepeatTheirImage(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height, LeaveOldMemory);
        var random = new RandomNumbers(3);
        var path = new PathBuilder().MoveTo(new(5, 5)).QuadraticTo(new(150, 0), new(140, 100)).LineTo(new(20, 110)).Close().Build();
        var glyphs = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "H O", 80); // No pixel has a part of both
        for (var i = 0; i < 240; i++)
        {
            var (format, alpha) = s_formats[i % s_formats.Length];
            var bitmap = CreateImage(i, CreateSize(random), format, alpha);
            var all = new RectF64(0, 0, bitmap.Width, bitmap.Height);
            var image = new ImagePattern(bitmap)
            {
                Transform = CreateMatrix(random, random.NextInt(3)),
                TileX = (ImageTile)random.NextInt(4),
                TileY = (ImageTile)random.NextInt(4),
                Filter = (ImageFilter)random.NextInt(5),
                Source = (i % 5) switch
                {
                    0 or 1 => null,
                    2 => Rect32.FromSize(random.NextInt(bitmap.Width), random.NextInt(bitmap.Height), 1 + random.NextInt(bitmap.Width), 1 + random.NextInt(bitmap.Height)),
                    _ => RectF64.FromSize(random.Next(-2, bitmap.Width - 0.5), random.Next(-2, bitmap.Height - 0.5), random.Next(2.1, bitmap.Width + 2), random.Next(2.1, bitmap.Height + 2)),
                },
            };
            var matrix = CreateMatrix(random, i % 3);
            var paint = i % 4 == 0 ? new Paint(image).MultiplyOpacity(0.5f) : image;
            Action<PictureRecorder, Paint> draw = (i % 7) switch
            {
                0 => (recorder, paint) => recorder.FillRect(new(10, 10, 150, 110), paint, matrix),
                1 => (recorder, paint) => recorder.FillEllipse(new(10, 10, 150, 110), paint, matrix),
                2 => (recorder, paint) => recorder.StrokeRoundedRect(new(new(20, 20, 130, 100), 20), new Stroke(12), paint, matrix),
                3 => (recorder, paint) => recorder.Fill(path, paint, matrix),
                4 => (recorder, paint) => recorder.Stroke(path, new Stroke(15), paint, matrix),
                _ => (recorder, paint) => recorder.DrawGlyphs(glyphs, paint, matrix),
            };
            Assert.IsTrue((image.Transform * matrix).TryInvert(out var toImage));
            var reader = new ExactImage(bitmap, kind != PainterKind.Cpu && image.Filter == ImageFilter.Nearest).GetReader(image.Source is { } source ? RectF64.Intersect(source, all) : all, image.Filter, toImage, image.TileX, image.TileY, IsRounded(painter), isPattern: true);
            Check(painter, recorder => draw(recorder, paint), recorder => draw(recorder, Colors.White), reader, i % 4 == 0 ? 0.5 : 1, image.Filter, $"Paint {i}, {bitmap}, {image.Filter}, {image.TileX}, {image.TileY}, {image.Source}");
        }
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void APartThatRepeats_LooksAsAnImageOfItsOwn(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(14);
        for (var i = 0; i < 200; i++)
        {
            // Either four pixels of the smaller levels of the image are also four of the ones of the part, or the part is anywhere.
            var (format, alpha) = s_formats[i / 2 % s_formats.Length];
            var isWhole = i % 2 == 0;
            var bitmap = CreateImage(i, isWhole ? new(8 * (4 + random.NextInt(30)), 8 * (4 + random.NextInt(30))) : new(2 + random.NextInt(300), 2 + random.NextInt(60)), format, alpha);
            var part = isWhole
                ? Rect32.FromSize(8 * random.NextInt(bitmap.Width / 8 - 2), 8 * random.NextInt(bitmap.Height / 8 - 2), 16, 16)
                : Rect32.FromSize(random.NextInt(bitmap.Width / 2), random.NextInt(bitmap.Height / 2), 1 + random.NextInt(bitmap.Width / 2), 1 + random.NextInt(bitmap.Height / 2));
            var copy = Bitmap.Create(part.Size, format, alpha, (bitmap, part), static (pixels, state) =>
            {
                var (bytes, stride) = (state.bitmap.Format.BytesPerPixel, state.part.Width * state.bitmap.Format.BytesPerPixel);
                for (var y = 0; y < state.part.Height; y++)
                {
                    state.bitmap.GetRow(state.part.Top + y).Slice(state.part.Left * bytes, stride).CopyTo(pixels[(y * stride)..]);
                }
            });
            var smallest = isWhole ? 0.55 : 0.05;
            var matrix = Matrix3x2F64.CreateScale(random.Next(smallest, isWhole ? 5 : 1), random.Next(smallest, isWhole ? 5 : 1)) * Matrix3x2F64.CreateRotation(random.Next(0, 6), new(80, 60));
            var pattern = new ImagePattern(bitmap) { Source = part, Transform = matrix, TileX = (ImageTile)random.NextInt(4), TileY = (ImageTile)(1 + random.NextInt(3)), Filter = (ImageFilter)(i / 3 % 5) };
            var own = new ImagePattern(copy) { Transform = Matrix3x2F64.CreateTranslation(part.Left, part.Top) * matrix, TileX = pattern.TileX, TileY = pattern.TileY, Filter = pattern.Filter };
            var (expected, actual) = (painter.Draw(recorder => recorder.FillRect(s_all, own)), painter.Draw(recorder => recorder.FillRect(s_all, pattern)));
            for (var j = 0; j < expected.Length; j++)
            {
                Assert.IsLessThan(0.01f, Vector4.Distance(expected[j], actual[j]), $"Pattern {i}, {bitmap}, {part}, {pattern.Filter}, {pattern.TileX}, {pattern.TileY}, pixel {j % Width}, {j / Width}: {actual[j]} instead of {expected[j]}");
            }
        }
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TheFirstColumnOfATile_IsIndependentOfOtherPatterns(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var size = new Size32(512, 32);
        var alone = Draw(0);
        Assert.AreEqual(0.25f, alone[0].X, 0.01f);
        CollectionAssert.AreEqual(alone, Draw(100));
        CollectionAssert.AreEqual(alone, Draw(1));

        Vector4[] Draw(int earlier)
        {
            var image = CreateRedPart(size, new(1, 0, 2, 16), BitmapFormat.Rgba8Srgb);
            if (earlier > 0)
            {
                painter.Draw(recorder =>
                {
                    for (var i = 0; i < earlier; i++)
                    {
                        var part = earlier == 1 ? new RectF64(1, 0, size.Width, size.Height) : RectF64.FromSize(2 * i + 1, 1, 8, 8);
                        recorder.FillRect(s_all, Tile(part));
                    }
                });
            }
            return painter.Draw(recorder => recorder.FillRect(s_all, Tile(new(1, 0, 17, 16))));

            ImagePattern Tile(RectF64 part) => new(image)
            {
                Source = part, TileX = ImageTile.Repeat, TileY = ImageTile.Repeat,
                Transform = Matrix3x2F64.CreateTranslation(-part.Left, -part.Top) * Matrix3x2F64.CreateScale(0.25),
            };
        }
    }

    [TestMethod]
    public void AFrameWithOneHundredPatterns_AllocatesNothing()
    {
        var bitmap = CreateImage(4, new(512, 32), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var recorder = new PictureRecorder();
        for (var i = 0; i < 100; i++)
        {
            var pattern = new ImagePattern(bitmap)
            {
                Source = RectF64.FromSize(2 * i + 1, 1, 8, 8), TileX = ImageTile.Repeat, TileY = ImageTile.Repeat,
                Transform = Matrix3x2F64.CreateScale(0.5),
            };
            recorder.FillRect(RectF64.FromSize(i % 10 * 8, i / 10 * 8, 8, 8), pattern);
        }
        var cpu = new BitmapRenderer { MaxThreads = 1 };
        var pixels = new WritableBitmap(new(80, 80), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        using var target = new GpuTarget(80, 80);
        using var renderer = new VulkanRenderer(GpuTarget.Device) { HasExactPipelines = true };
        Draw(); // Create the pipelines and upload the tiles before measuring.
        Assert.AreEqual(0, AllocatedBytes.Count(Draw, Draw));

        void Draw()
        {
            cpu.Render(pixels, recorder);
            target.Commands.Begin(CommandBufferBeginFlags.OneTime);
            renderer.Render(target.Commands, target.Framebuffer, recorder, default);
            target.Commands.End();
            GpuTarget.Device.Submit(target.Commands).Wait();
        }
    }

    [TestMethod]
    public void OneThousandChangingTiles_LeaveOnlyTheLastCopiesAndTheirPages()
    {
        // Each tile is wide enough to have its own texture. All the patterns go away, but the original bitmap stays.
        var bitmap = CreateImage(5, new(4096, 32), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var cache = new ImageCache(4096);
        var builder = new FrameBuilder(new(new()), images: cache);
        var parts = Enumerable.Range(0, 1000).Select(Draw).ToArray();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        for (var i = 0; i < 120; i++)
        {
            cache.BeginFrame();
            cache.EndFrame();
        }
        Assert.IsLessThanOrEqualTo(Bitmap.MaxParts, parts.Count(static part => part.IsAlive));
        Assert.IsLessThanOrEqualTo(Bitmap.MaxParts, cache.Count);
        Assert.IsLessThanOrEqualTo(Bitmap.MaxParts, cache.Pages.Count);
        GC.KeepAlive(bitmap);

        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference Draw(int i)
        {
            var pattern = new ImagePattern(bitmap)
            {
                Source = RectF64.FromSize(i, 1, 257, 4), TileX = ImageTile.Repeat, Transform = Matrix3x2F64.CreateScale(0.5),
            };
            var recorder = new PictureRecorder();
            recorder.FillRect(s_all, pattern);
            cache.BeginFrame();
            builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, Width, Height), hasDepth: false);
            cache.EndFrame();
            Assert.AreEqual(1, cache.NewImages.Length);
            var image = cache[cache.NewImages[0]];
            Assert.AreEqual(new Size32(257, 4), image.Size);
            cache.OnUploaded();
            return new(ImagePaints.GetImage(pattern, Matrix3x2F64.Identity));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ATileWithoutASharedCopy_KeepsBothEdges(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var bitmap = CreateRedPart(new(32, 16), new(1, 0, 2, 16), BitmapFormat.Rgba8Srgb);
        // There is no room in the bitmap for another shared copy. The writable bitmap cannot have one either.
        Assert.IsNotNull(bitmap.GetPart(new(0, 0, 17, 16)));
        foreach (var image in new ImageSource[] { bitmap, new WritableBitmap(bitmap) })
        {
            var pattern = new ImagePattern(image)
            {
                Source = new(1, 0, 17, 16), TileX = ImageTile.Repeat, TileY = ImageTile.Repeat,
                Transform = Matrix3x2F64.CreateTranslation(-1, 0) * Matrix3x2F64.CreateScale(0.5),
            };
            var pixels = painter.Draw(recorder => recorder.FillRect(s_all, pattern));
            for (var x = 0; x < Width; x++)
            {
                Assert.AreEqual(x % 8 == 0 ? 0.5f : 0, pixels[x].X, 0.01f, $"{image}, column {x}");
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ATileOfALargeBitmap_IsCutBeforeTheBitmapGetsSmaller(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var image = CreateRedPart(new(65536, 1), new(0, 0, 1, 1), BitmapFormat.Rgba8Srgb);
        foreach (var filter in new[] { ImageFilter.Nearest, ImageFilter.Linear, ImageFilter.LinearMipmap })
        {
            var pattern = new ImagePattern(image) { Source = new(0, 0, 1, 1), TileX = ImageTile.Repeat, Filter = filter };
            var pixels = painter.Draw(recorder => recorder.FillRect(s_all, pattern));
            Assert.AreEqual(1f, pixels[0].X, 0.001f, $"{filter}");
            Assert.AreEqual(default, painter.Result);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ATileThatClamps_KeepsThePixelItCoversMost(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var image = CreateRedPart(new(2, 1), new(0, 0, 1, 1), BitmapFormat.Rgba8Srgb);
        var pattern = new ImagePattern(image) { Source = new(0.6, 0, 1.1, 1), Filter = ImageFilter.Linear };
        var pixels = painter.Draw(recorder => recorder.FillRect(s_all, pattern));
        Assert.IsTrue(pixels.All(static pixel => pixel.X == 1));
    }

    [TestMethod]
    public void ATileJustBeforeAnEdge_BelongsToTheFirstPixel()
    {
        var tile = GpuImage.GetTile(new(Math.BitDecrement(1), 0, 1, 1), new(2, 1));
        Assert.AreEqual(new Rect32(0, 0, 1, 1), tile);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ATileFarFromItsOrigin_KeepsTheStartOfItsSource(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var image = CreateRedPart(new(4, 1), new(1, 0, 2, 1), BitmapFormat.Rgba8Srgb);
        var far = (double)(1L << 56);
        CollectionAssert.AreEqual(Draw(far % 6), Draw(far));

        Vector4[] Draw(double x)
        {
            var pattern = new ImagePattern(image) { Source = new(1, 0, 4, 1), TileX = ImageTile.Mirror, Transform = Matrix3x2F64.CreateTranslation(x, 0) };
            return painter.Draw(recorder => recorder.FillRect(s_all, pattern));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void PixelatedColumns_CanBeWiderThan65535Pixels(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var image = CreateRedPart(new(2, 1), new(1, 0, 2, 1), BitmapFormat.Rgba8Srgb);
        var pixels = painter.Draw(recorder => recorder.DrawImage(image, new(-131072, 0, 131072, 4), new ImageOptions { Filter = ImageFilter.Pixelated }));
        Assert.AreEqual(1f, pixels[0].X, 0.001f);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AnEdgeOfAPartThatRepeats_IsNotLost(PainterKind kind)
    {
        // The first of 16 columns is red. A smaller level of the whole image mixes it with the column beside the part.
        using var painter = new TestPainter(kind, Width, Height);
        var bitmap = CreateRedPart(new(32, 16), new(1, 0, 2, 16), BitmapFormat.Rgba8Srgb);
        var pattern = new ImagePattern(bitmap) { Source = new RectF64(1, 0, 17, 16), TileX = ImageTile.Repeat, TileY = ImageTile.Repeat, Transform = Matrix3x2F64.CreateTranslation(-1, 0) * Matrix3x2F64.CreateScale(0.25) };
        var pixels = painter.Draw(recorder => recorder.FillRect(s_all, pattern));
        for (var i = 0; i < pixels.Length; i++)
        {
            Assert.AreEqual(i % Width % 4 == 0 ? 0.25f : 0, pixels[i].X, 0.01f, $"{i % Width}, {i / Width}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TurningAnImage_DoesNotChangeAHalfwayMultiple(PainterKind kind)
    {
        // At 1.5 each column is repeated twice. Reading the smaller levels instead would turn all the columns gray.
        using var painter = new TestPainter(kind, 65, 65);
        var image = Bitmap.Create(new Size32(64, 64), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (bytes, _) =>
        {
            for (var i = 0; i < bytes.Length; i++)
            {
                bytes[i] = i % 2 == 0 ? byte.MaxValue : (byte)0;
            }
        });
        foreach (var degrees in new[] { 0, 2, 33, 75 })
        {
            var matrix = Matrix3x2F64.CreateTranslation(-32.5, -32.5) * Matrix3x2F64.CreateScale(1.5, 0.125)
                * Matrix3x2F64.CreateRotation(degrees * Math.PI / 180) * Matrix3x2F64.CreateTranslation(32.5, 32.5);
            var pixels = painter.Draw(recorder => recorder.DrawImage(image, new(0, 0, 64, 64), new() { Filter = ImageFilter.Pixelated }, matrix));
            Assert.AreEqual(1f, pixels[65 * 32 + 32].X, 0.01f, $"{degrees} degrees");
        }
    }

    [TestMethod]
    public void NoRoomForATint_LeavesTheDrawBelowItAlone()
    {
        // Leave room for another draw, but no stop for its tint. Even a transparent draw would hide the blue in the depth pass.
        GradientStop[] stops = [new(0, Colors.Red), new(0.5, Colors.Lime), new(0.7, Colors.Teal), new(1, Colors.Blue)];
        var count = new GradientPieces(new SweepGradient(default, stops), BlendSpace.Linear).RecordCount;
        var builder = new FrameBuilder(new(new()), maxBufferSize: (uint)(4 * count * Unsafe.SizeOf<GpuGradientStop>()));
        var recorder = new PictureRecorder();
        for (var i = 0; i < 4; i++)
        {
            recorder.FillRect(new(0, 0, 5, 5), new SweepGradient(new(i, 0), stops));
        }
        var rect = new RectF64(8, 8, 24, 24);
        recorder.FillRect(rect, Colors.Blue);
        builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, 32, 32), hasDepth: true);
        Assert.AreEqual(default, builder.GetResult());
        var draws = builder.Draws.Count;
        var image = new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [255]);
        recorder.DrawImage(image, rect, new() { TintColor = Colors.Red });
        builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, 32, 32), hasDepth: true);
        Assert.AreEqual(RenderLimitKinds.Shapes, builder.GetResult().OmittedBy);
        Assert.AreEqual(draws, builder.Draws.Count);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void PixelatedColumns_AreSharpHoweverTheyAreTurned(PainterKind kind)
    {
        // 8 times as wide and 0.8 times as high: only the pixels on the edges of the columns are mixed.
        using var painter = new TestPainter(kind, Width, Height);
        var image = Bitmap.Create(new Size32(14, 120), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (bytes, _) =>
        {
            var pixels = MemoryMarshal.Cast<byte, uint>(bytes);
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = i % 14 % 2 == 0 ? 0xFFFFFFFF : 0xFF000000;
            }
        });
        foreach (var angle in new[] { 0, 0.3, Math.PI / 4, Math.PI / 2, 2 })
        {
            var matrix = Matrix3x2F64.CreateScale(8, 0.8) * Matrix3x2F64.CreateTranslation(24, 12) * Matrix3x2F64.CreateRotation(angle, new(Width / 2, Height / 2));
            var pixels = painter.Draw(recorder => recorder.FillEllipse(new(35, 15, 125, 105), new ImagePattern(image) { Filter = ImageFilter.Pixelated, Transform = matrix }));
            var inside = pixels.Where((pixel, i) => double.Hypot(i % Width + 0.5 - 80, i / Width + 0.5 - 60) < 40).ToArray();
            Assert.IsLessThan(0.2, inside.Count(pixel => pixel.X is > 0.02f and < 0.98f) / (double)inside.Length, $"{angle}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TheEdgesOfATile_NeverShowWhatIsBesideThem(PainterKind kind)
    {
        // As above, for a part of an image that repeats: it is red, and everything around it is cyan.
        using var painter = new TestPainter(kind, Width, Height, LeaveOldMemory);
        var random = new RandomNumbers(22);
        for (var i = 0; i < 150; i++)
        {
            var format = (i % 3) switch { 0 => BitmapFormat.Rgba8Srgb, 1 => BitmapFormat.Rgb10Srgb, _ => BitmapFormat.RgbaF16Linear };
            var size = i / 3 % 2 == 0 ? new Size32(1 + random.NextInt(200), 1 + random.NextInt(200)) : new Size32(257 + random.NextInt(1500), 1 + random.NextInt(60));
            var (left, top) = (random.NextInt(size.Width), random.NextInt(size.Height));
            var part = Rect32.FromSize(left, top, 1 + random.NextInt(Math.Min(100, size.Width - left)), 1 + random.NextInt(size.Height - top));
            var pattern = new ImagePattern(CreateRedPart(size, part, format))
            {
                Source = new RectF64(part.Left + random.Next(0, 0.4), part.Top + random.Next(0, 0.4), part.Right - random.Next(0, 0.4), part.Bottom - random.Next(0, 0.4)),
                TileX = (ImageTile)random.NextInt(4), TileY = (ImageTile)random.NextInt(4), Filter = (ImageFilter)(i / 7 % 5),
                Transform = Matrix3x2F64.CreateTranslation(-left, -top) * CreateMatrix(random, i / 9 % 3),
            };
            var pixels = painter.Draw(recorder => recorder.FillRect(s_all, pattern));
            var maxError = 1e-6 + 2 * painter.Error;
            for (var j = 0; j < pixels.Length; j++)
            {
                var pixel = pixels[j];
                Assert.IsTrue(Math.Max(Math.Abs(pixel.Y), Math.Abs(pixel.Z)) <= maxError && Math.Abs(pixel.X - pixel.W) <= maxError, $"Pattern {i}, {pattern.Image}, {pattern.Filter}, {part}, {pattern.Source}, {pattern.TileX}, {pattern.TileY}, pixel {j % Width}, {j / Width}: {pixel}");
            }
        }
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void OpaqueImages_UseTheDepth()
    {
        var builder = new FrameBuilder(new(new()));
        var opaque = CreateImage(1, new(40, 30), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var other = CreateImage(1, new(40, 30), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        Assert.AreEqual((1, 0), Count(recorder => recorder.DrawImage(opaque, new(10, 10, 60, 60))));
        Assert.AreEqual((1, 0), Count(recorder => recorder.DrawImage(opaque, new(10, 10, 60, 60), new() { NineSliceCenter = new(10, 10, 20, 20) })));
        Assert.AreEqual((1, 0), Count(recorder => recorder.FillRect(new(10, 10, 60, 60), new ImagePattern(opaque) { TileX = ImageTile.Repeat })));
        Assert.AreEqual((0, 1), Count(recorder => recorder.DrawImage(opaque, new(10, 10, 60, 60), new() { Opacity = 0.5f })));
        Assert.AreEqual((0, 1), Count(recorder => recorder.DrawImage(other, new(10, 10, 60, 60))));
        Assert.AreEqual((0, 1), Count(recorder => recorder.FillRect(new(10, 10, 60, 60), new ImagePattern(opaque) { TileX = ImageTile.None })));

        (int Solids, int Others) Count(Action<PictureRecorder> draw)
        {
            var recorder = new PictureRecorder();
            draw(recorder);
            builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, Width, Height), hasDepth: true);
            return (builder.Solids.Count, builder.Instances.Count);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FewTextures_GiveTheSamePicture(bool hasDepth)
    {
        // Everything lies on something else, so a batch in the wrong order is seen.
        var recorder = new PictureRecorder();
        var random = new RandomNumbers(4);
        var images = Enumerable.Range(0, 12).Select(i => CreateImage(i, i % 3 == 0 ? new(30, 20) : new(257 + i, 9), BitmapFormat.Rgba8Srgb, i % 2 == 0 ? BitmapAlpha.Opaque : BitmapAlpha.Straight)).ToArray();
        var glyphs = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Text", 30);
        for (var i = 0; i < 120; i++)
        {
            var image = images[random.NextInt(images.Length)];
            var rect = RectF64.FromSize(random.NextInt(130), random.NextInt(90), 5 + random.NextInt(60), 5 + random.NextInt(60));
            switch (i % 6)
            {
                case 0:
                    recorder.FillRect(rect, Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1)));
                    break;
                case 1:
                    recorder.FillEllipse(rect, new ImagePattern(image) { TileX = ImageTile.Repeat, TileY = ImageTile.Mirror });
                    break;
                case 2:
                    recorder.DrawImage(image, rect, new() { NineSliceCenter = new(3, 3, 20, 6) });
                    break;
                case 3:
                    recorder.Fill(new PathBuilder().MoveTo(rect.TopLeft).QuadraticTo(rect.TopRight, rect.BottomRight).LineTo(rect.BottomLeft).Close().Build(), new ImagePattern(image));
                    break;
                case 4:
                    recorder.DrawGlyphs(glyphs, new ImagePattern(image) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat }, Matrix3x2F64.CreateTranslation(rect.Left, rect.Top));
                    break;
                default:
                    recorder.DrawImage(image, rect);
                    break;
            }
        }
        var expected = Draw(GpuTarget.Device, 0, out _);
        Assert.Contains(pixel => pixel.W > 0.5f, expected);
        foreach (var maxTextures in new[] { 1, 2, 3, 7 })
        {
            CheckSame(Draw(GpuTarget.Device, maxTextures, out var batches));
            Assert.IsGreaterThan(1, batches);
        }

        // A device that cannot choose a texture in the shader
        using var device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OptionalFeatures = GraphicsFeatures.Default & ~(GraphicsFeatures.SampledImageArrayNonUniformIndexing | GraphicsFeatures.RuntimeSizedArrays | GraphicsFeatures.PartiallyBoundArrays),
        });
        CheckSame(Draw(device, 0, out var count));
        Assert.IsGreaterThan(1, count);

        Vector4[] Draw(GraphicsDevice device, int maxTextures, out int batches)
        {
            using var target = new GpuTarget(Width, Height, hasDepth, device: device);
            using var renderer = new VulkanRenderer(device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxTextures);
            var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            batches = renderer.BatchCount;
            return pixels;
        }

        void CheckSame(Vector4[] pixels)
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                var difference = Vector4.Abs(pixels[i] - expected[i]);
                Assert.IsLessThan(1e-5f, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)), $"Pixel {i % Width}, {i / Width}: {pixels[i]} and not {expected[i]}");
            }
        }
    }

    [TestMethod]
    public void ColorsOutsideOfTheTarget_AreClippedBeforeTheyAreMixed()
    {
        // Red is 4 and blue is negative, with half an alpha.
        var bitmap = Bitmap.Create(new(4, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight, 0, static (pixels, _) =>
        {
            var values = MemoryMarshal.Cast<byte, Half>(pixels);
            for (var i = 0; i < values.Length; i += 4)
            {
                (values[i], values[i + 1], values[i + 2], values[i + 3]) = ((Half)4, (Half)0.25f, (Half)(-1), (Half)0.5f);
            }
        });
        using var rented = RendererPool.Rent(out var renderer);
        foreach (var filter in Enum.GetValues<ImageFilter>())
        {
            var recorder = new PictureRecorder();
            recorder.DrawImage(bitmap, s_all, new() { Filter = filter });
            using var floats = new GpuTarget(Width, Height);
            foreach (var pixel in floats.Draw(commands => renderer.Render(commands, floats.Framebuffer, recorder, default)))
            {
                Assert.IsLessThan(0.001f, Vector4.Distance(new(2, 0.125f, -0.5f, 0.5f), pixel), $"{filter}: {pixel}");
            }
            using var bytes = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm);
            foreach (var blendSpace in Enum.GetValues<BlendSpace>())
            {
                // The encoded number of 0.25 is 0.537. The numbers are multiplied by the alpha after that. Display P3 has the light (3.33, 0.375, -0.82), which is cut to
                // (1, 0.375, 0). The green of that in sRGB is 0.348, with the number 0.626.
                var expected = new ColorRgba8(128, (byte)(blendSpace == BlendSpace.EncodedDisplayP3 ? 80 : 68), 0, 128);
                foreach (var pixel in bytes.Draw<ColorRgba8>(commands => renderer.Render(commands, bytes.Framebuffer, recorder, new() { BlendSpace = blendSpace })))
                {
                    Assert.IsTrue(Math.Abs(pixel.R - expected.R) <= 1 && Math.Abs(pixel.G - expected.G) <= 1 && pixel.B == 0 && Math.Abs(pixel.A - expected.A) <= 1, $"{filter}, {blendSpace}: {pixel} and not {expected}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(false, PainterKind.Gpu)]
    [DataRow(true, PainterKind.Gpu)]
    [DataRow(false, PainterKind.Cpu)]
    [DataRow(true, PainterKind.Cpu)]
    public void AnyNumbers_GiveFiniteColors(bool isPaint, PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(5);
        var image = CreateImage(1, new(50, 40), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        for (var i = 0; i < 300; i++)
        {
            var recorder = new PictureRecorder();
            for (var j = 0; j < 20; j++)
            {
                var matrix = j % 2 == 0 ? Matrix3x2F64.Identity : new(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
                var rect = j % 5 == 0 ? s_all : CreateRect();
                if (isPaint)
                {
                    recorder.FillRect(rect, new ImagePattern(image)
                    {
                        Transform = new(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny()),
                        TileX = (ImageTile)(random.NextInt(8) - 1), TileY = (ImageTile)(random.NextInt(8) - 1), Filter = (ImageFilter)(random.NextInt(8) - 1),
                        Source = random.NextInt(2) == 0 ? null : random.NextInt(2) == 0 ? CreateRect() : new(random.Next(-5, 60), random.Next(-5, 50), random.Next(-5, 60), random.Next(-5, 50)),
                    }, matrix);
                }
                else
                {
                    recorder.DrawImage(image, rect, new()
                    {
                        Source = random.NextInt(2) == 0 ? null : CreateRect(), NineSliceCenter = random.NextInt(2) == 0 ? null : CreateRect(), NineSlicePixelsPerUnit = random.NextInt(2) == 0 ? 1 : random.NextAny(),
                        Filter = (ImageFilter)(random.NextInt(8) - 1), Opacity = random.NextInt(2) == 0 ? 1 : (float)random.NextAny(),
                        ReadsBesideSource = random.NextInt(2) == 0, TintColor = random.NextInt(3) == 0 ? Color.FromLinear(0.5f, 1, 0, (float)random.NextAny()) : null,
                    }, matrix);
                }
            }
            foreach (var pixel in painter.Draw(recorder))
            {
                Assert.IsTrue(pixel is { X: >= 0 and <= 1.001f, Y: >= 0 and <= 1.001f, Z: >= 0 and <= 1.001f, W: >= 0 and <= 1.001f }, $"Frame {i}: {pixel}");
            }
        }

        RectF64 CreateRect() => new(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
    }

    [TestMethod]
    public void LiveBitmap_KeepsItsPixelsInEachRecording()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var bitmap = new WritableBitmap(new(Width, Height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var recorder = new PictureRecorder();
        recorder.DrawImage(bitmap, s_all);
        var picture = recorder.Finish();

        // They are submitted later than they are recorded, so each needs a texture of its own.
        var waiting = new List<(CommandBuffer Commands, byte Value)>();
        for (byte frame = 1; frame <= 5; frame++)
        {
            using (var writer = bitmap.LockWrite())
            {
                for (var y = 0; y < Height; y++)
                {
                    writer.GetRow(y).Fill((byte)(frame * 40));
                }
            }
            var commands = GpuTarget.Device.CreateCommandBuffer();
            target.Record(commands, commands => renderer.Render(commands, target.Framebuffer, picture, default));
            waiting.Add((commands, (byte)(frame * 40)));
        }
        foreach (var (commands, value) in waiting)
        {
            var expected = (float)ExactImage.Decode(value / 255.0);
            foreach (var pixel in target.Submit<Vector4>(commands))
            {
                Assert.IsLessThan(0.002f, Vector4.Distance(new(expected, expected, expected, 1), pixel), $"{value}: {pixel}");
            }
            commands.Dispose();
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FailedUpload_LeavesOutOnlyTheBitmapThatFailed(bool failsTile)
    {
        // The odd edges give the repeating part smaller levels of its own. The bitmap and its part have different pages.
        var cache = new ImageCache(4096);
        var builder = new FrameBuilder(new(new()), images: cache);
        var bitmap = CreateImage(1, new(640, 480), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var pattern = new ImagePattern(bitmap) { Source = new(1, 1, 302, 202), TileX = ImageTile.Repeat, Filter = ImageFilter.LinearMipmap };
        var recorder = new PictureRecorder();
        recorder.DrawImage(bitmap, s_all);
        recorder.FillRect(s_all, pattern, Matrix3x2F64.CreateScale(0.5));

        cache.BeginFrame();
        Build();
        cache.EndFrame();
        var original = cache.Pages.Single(page => page.Size == bitmap.Size);
        var tile = cache.Pages.Single(page => page.Size == new Size32(301, 201));
        cache.Fail(failsTile ? tile : original);
        cache.OnUploaded();
        Build();
        Assert.AreEqual(RenderLimitKinds.Memory, builder.GetResult().OmittedBy);
        Assert.AreEqual(1, builder.Images.Uses.Length);
        Assert.AreSame(failsTile ? original : tile, builder.Images.Uses[0].Page);
        Assert.IsTrue(cache.NewImages.IsEmpty);

        void Build() => builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, Width, Height), hasDepth: false);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FailedUpload_DoesNotIntroduceUnpreparedImagesOnRebuild(bool isInSlot)
    {
        // Only the first command fits. Without it there is room for the second, but the upload has already ended.
        var cache = new ImageCache(4096);
        var builder = new FrameBuilder(new(new()), maxBufferSize: 640, images: cache);
        var first = CreateImage(1, new(3, 3), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
        var next = CreateImage(2, new(3, 3), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
        var recorder = new PictureRecorder();
        recorder.DrawImage(Get(first), s_all, new() { NineSliceCenter = new(1, 1, 2, 2) });
        recorder.DrawImage(Get(next), s_all);
        var picture = recorder.Finish();
        recorder.Draw(picture);

        cache.BeginFrame();
        Build();
        cache.EndFrame();
        Assert.AreEqual(10, builder.Paints.Paints.Length);
        cache.Fail(cache.Pages.Single());
        cache.OnUploaded();
        Build();
        Assert.IsTrue(cache.NewImages.IsEmpty);
        Assert.IsTrue(builder.Images.Uses.IsEmpty);
        Assert.AreEqual(RenderLimitKinds.Memory, builder.GetResult().OmittedBy & RenderLimitKinds.Memory);

        ImageSource Get(Bitmap image)
        {
            var slot = new ImageSlot(image.Size);
            slot.SetContent(image);
            return isInSlot ? slot : image;
        }

        void Build() => builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, Width, Height), hasDepth: false);
    }

    [TestMethod]
    [DataRow(ImageTile.Repeat, (double)(1L << 56))]
    [DataRow(ImageTile.Mirror, (double)(1L << 56))]
    [DataRow(ImageTile.Repeat, 1e100)]
    [DataRow(ImageTile.Clamp, 1e100)]
    [DataRow(ImageTile.None, 1e100)]
    public void APatternFarFromItsOrigin_KeepsItsPhase(ImageTile tile, double distance)
    {
        using var target = new GpuTarget(6, 1);
        using var rented = RendererPool.Rent(out var renderer);
        var image = Bitmap.Create(new(3, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            pixels[0] = 0;
            pixels[1] = 128;
            pixels[2] = 255;
        });
        var near = tile is ImageTile.Repeat or ImageTile.Mirror ? distance % 6 : 6;
        CollectionAssert.AreEqual(Draw(near), Draw(distance));

        Vector4[] Draw(double x)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(s_all, new ImagePattern(image) { TileX = tile, Transform = Matrix3x2F64.CreateTranslation(x, 0) });
            return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        }
    }

    [TestMethod]
    public void AfterAFrameThatFailed_TheNextOnesAreRight()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var live = new WritableBitmap(CreateImage(1, new(Width, Height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque));
        var picture = CreatePicture(live, CreateImage(2, new(Width, 40), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque));
        FailWithAnImageThatIsLost(target, renderer, live);
        GC.Collect();
        GC.WaitForPendingFinalizers();

        // The cache looks for lost images from time to time.
        var expected = Draw();
        for (var frame = 0; frame < 130; frame++)
        {
            target.Commands.Begin();
            renderer.Render(target.Commands, target.Framebuffer, picture, default);
            target.Commands.End();
        }
        CollectionAssert.AreEqual(expected, Draw());
        using (var other = new VulkanRenderer(GpuTarget.Device))
        {
            CollectionAssert.AreEqual(expected, target.Draw(commands => other.Render(commands, target.Framebuffer, picture, default)));
        }

        Vector4[] Draw() => target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default));

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void FailWithAnImageThatIsLost(GpuTarget target, VulkanRenderer renderer, WritableBitmap live)
        {
            var picture = CreatePicture(live, CreateImage(3, new(50, 40), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque));
            using var writer = live.LockWrite();
            target.Commands.Begin();
            Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Render(target.Commands, target.Framebuffer, picture, default));
            target.Commands.End();
        }

        static Picture CreatePicture(WritableBitmap live, Bitmap bitmap)
        {
            var recorder = new PictureRecorder();
            recorder.DrawImage(live, s_all);
            recorder.DrawImage(bitmap, new(0, 0, Width, 40));
            return recorder.Finish();
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    public void SameImages_AllocateNothing(int maxTextures)
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        // The first frame that changes between two pipelines makes a larger array in XenoAtom.Graphics, once. With the pipelines of the other thread, this
        // could come after the frames that are not counted.
        using var renderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxTextures) { HasExactPipelines = true };
        var images = Enumerable.Range(0, 10).Select(i => CreateImage(i, new(100 + i * 40, 30), BitmapFormat.Rgba8Srgb, i % 2 == 0 ? BitmapAlpha.Opaque : BitmapAlpha.Straight)).ToArray();
        var live = new WritableBitmap(new(300, 200), BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque);
        var paints = images.Select((image, i) => new ImagePattern(image) { TileX = ImageTile.Repeat, Filter = (ImageFilter)(i % 5), Source = i % 2 == 0 ? null : new(5, 5, 50.5, 20) }).ToArray();
        var recorder = new PictureRecorder();
        using var commands = GpuTarget.Device.CreateCommandBuffer();
        Assert.AreEqual(0, AllocatedBytes.Count(DrawFrames, DrawFrames)); // XenoAtom.Graphics takes arrays from the pool when it writes into textures
        GpuDevice.CheckMessages();

        void DrawFrames()
        {
            for (var frame = 0; frame < 100; frame++)
            {
                using (var writer = live.LockWrite(new(frame, frame, frame + 9, frame + 7)))
                {
                    writer.GetRow(0).Fill((byte)frame);
                }
                recorder.Clear();
                recorder.DrawImage(live, s_all);
                for (var i = 0; i < images.Length; i++)
                {
                    recorder.DrawImage(images[i], new(i * 10, frame % 50, i * 10 + 40, 100));
                    recorder.DrawImage(images[i], new(i * 10, 50, i * 10 + 30, 100), new() { NineSliceCenter = new(10, 10, 20, 20) });
                    recorder.DrawImage(images[i], new(i * 10, 10, i * 10 + 30, 40), new() { TintColor = Colors.Teal, Filter = ImageFilter.Pixelated, ReadsBesideSource = true });
                    recorder.FillEllipse(new(i * 10, 50, i * 10 + 30, 100), paints[i]);
                }
                commands.Begin(CommandBufferBeginFlags.OneTime);
                renderer.Render(commands, target.Framebuffer, recorder, default);
                commands.End();
                GpuTarget.Device.Submit(commands).Wait();
            }
        }
    }

    [TestMethod]
    public void LivePictureBeforeBitmapUnderSmallBudget_KeepsBitmapTexture()
    {
        // A PictureImage sub-pass under a small budget must not evict an ordinary bitmap drawn in the previous frame's main pass.
        var bitmap = CreateImage(1, new(512, 512), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var live = new WritableBitmap(new(256, 256), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var picRec = new PictureRecorder();
        picRec.DrawImage(live, new(0, 0, 256, 256));
        var livePic = new PictureImage(picRec.Finish(), new(0, 0, 256, 256), new(256, 256));

        var mainRec = new PictureRecorder();
        mainRec.DrawImage(livePic, new(0, 0, 128, 128));
        mainRec.DrawImage(bitmap, new(128, 0, 256, 128));
        var mainPic = mainRec.Finish();

        using var target = new GpuTarget(256, 128);
        // Budget 1.5 MiB: bitmap (1.33 MiB with levels) + live (256 KiB) + picture image (256 KiB) exceed 1.5 MiB during the picture sub-pass.
        using var renderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 1536 << 10);
        var created = 0;
        renderer.ImageStore.TextureCreated += _ => created++;

        for (var i = 0; i < 6; i++)
        {
            using (var w = live.LockWrite())
            {
                w.GetRow(0).Fill((byte)(i * 20));
            }
            target.Draw<uint>(c => renderer.Render(c, target.Framebuffer, mainPic, default));
        }

        created = 0;
        for (var i = 0; i < 6; i++)
        {
            using (var w = live.LockWrite())
            {
                w.GetRow(0).Fill((byte)(100 + i * 20));
            }
            target.Draw<uint>(c => renderer.Render(c, target.Framebuffer, mainPic, default));
        }
        Assert.AreEqual(0, created, "PictureImage sub-pass must not evict the main pass's bitmap page under budget pressure.");
    }

    // New textures have what a driver can leave in their memory: numbers that no color survives. Bytes cannot be NaN, so these are white.
    internal static void LeaveOldMemory(VulkanRenderer renderer)
        => renderer.ImageStore.TextureCreated = static texture => Fill(texture, texture.IsFloat ? BitConverter.GetBytes(Half.NaN) : [255]);

    private static void Fill(ImageTexture texture, ReadOnlySpan<byte> number)
    {
        for (var level = 0; level < texture.Levels; level++)
        {
            var (width, height) = (Math.Max(1, texture.Size.Width >> level), Math.Max(1, texture.Size.Height >> level));
            var pixels = new byte[width * height * (texture.IsFloat ? 8 : 4)];
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = number[i % number.Length];
            }
            GpuTarget.Device.UpdateTexture(texture.Texture, pixels, 0, 0, 0, (uint)width, (uint)height, 1, (uint)level, 0);
        }
    }

    // From a place of the target to the color of a part of an image. The filter can read other pixels than those of the part.
    private static Func<PointF64, Vector4D> GetReader(TestPainter? painter, ExactImage image, RectF64 source, RectF64 destination, ImageFilter filter, Matrix3x2F64 matrix, RectF64? readable = null)
    {
        var (x, y) = (source.Width / destination.Width, source.Height / destination.Height);
        Assert.IsTrue(matrix.TryInvert(out var inverse));
        return image.GetReader(readable ?? source, filter, inverse * Matrix3x2F64.CreateTranslation(-destination.Left, -destination.Top) * Matrix3x2F64.CreateScale(x, y) * Matrix3x2F64.CreateTranslation(source.Left, source.Top), isRounded: IsRounded(painter));
    }

    private static Func<PointF64, Vector4D> WithTint(Func<PointF64, Vector4D> reader, Color? tint)
    {
        if (tint is not { } color)
        {
            return reader;
        }
        var light = color.ToPremultiplied();
        return place => new Vector4D(light.X, light.Y, light.Z, light.W) * reader(place).W;
    }

    // Draws something, and the same shape in white. Each pixel has the color of the reference, multiplied by what the shape covers.
    // The weight of a text depends on its color, so it is not corrected here.
    private static void Check(TestPainter painter, Action<PictureRecorder> draw, Action<PictureRecorder> drawWhite, Func<PointF64, Vector4D> reference, double opacity, ImageFilter filter, string message)
    {
        var options = new RenderOptions { TextWeightCorrection = 0 };
        var maxError = GetMaxError(painter, filter);
        var (pixels, coverage) = (painter.Draw(draw, options), painter.Draw(drawWhite, options));
        for (var i = 0; i < pixels.Length; i++)
        {
            if (IsRight(i, 0, 0) || IsRightNear(i, 1e-4) || IsRightNear(i, 1e-3))
            {
                continue;
            }
            Assert.Fail($"{message}, pixel {i % Width}, {i / Width}: {pixels[i]} and not {GetExpected(i, 0, 0)}, coverage {coverage[i].W}");
        }

        // Exactly between two pixels of the image, between two parts, or between two steps of 1/256 of a pixel, both are right. In an image that is
        // much smaller, the larger distance is more than a step.
        bool IsRightNear(int i, double distance)
            => IsRight(i, -distance, -distance) || IsRight(i, distance, -distance) || IsRight(i, -distance, distance) || IsRight(i, distance, distance);

        bool IsRight(int i, double x, double y)
        {
            var (pixel, expected) = (pixels[i], GetExpected(i, x, y));
            return Math.Max(Math.Max(Math.Abs(pixel.X - expected.X), Math.Abs(pixel.Y - expected.Y)), Math.Max(Math.Abs(pixel.Z - expected.Z), Math.Abs(pixel.W - expected.W))) <= maxError;
        }

        Vector4D GetExpected(int i, double x, double y) => coverage[i].W == 0 ? default : reference(new(i % Width + 0.5 + x, i / Width + 0.5 + y)) * (coverage[i].W * opacity);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.GpuWithoutTextureUnit)]
    public void SmallShares_KeepTheirLight(PainterKind kind)
    {
        // The texture unit of an RTX 4070 makes the first one darker than all four pixels, and the others black.
        using var painter = new TestPainter(kind, 1, 1);
        Check([19, 248, 17, 242], 1, 94);
        Check([0, 255, 0, 0], 2, 195);
        Check([0, 255, 0, 0], 2, 195, scale: 8);
        Check([0, 255, 0, 0], 2, 195, scale: 2, ImageFilter.Pixelated);

        // The pixel of the target is between the four in the middle, with these 256ths of the way to the right and to the bottom.
        void Check(byte[] values, int x, int y, int scale = 1, ImageFilter filter = ImageFilter.Linear)
        {
            // At the edge of an image, the shader always mixes the pixels itself. So there are others around the four.
            byte[] bytes = [0, 0, 0, 0, 0, values[0], values[1], 0, 0, values[2], values[3], 0, 0, 0, 0, 0];
            var image = new Bitmap(new(4, 4), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, bytes);

            // Only the last half pixel of the target before the next one of the image mixes them if it is pixelated.
            var (left, top) = filter == ImageFilter.Pixelated ? (2 * scale - 0.5 + x / 256.0 - 0.5, 2 * scale - 0.5 + y / 256.0 - 0.5) : ((1.5 + x / 256.0) * scale - 0.5, (1.5 + y / 256.0) * scale - 0.5);
            var pixels = painter.Draw(recorder => recorder.DrawImage(image, RectF64.FromSize(-left, -top, 4 * scale, 4 * scale), new ImageOptions { Filter = filter }));
            var light = Array.ConvertAll(values, static value => ColorReference.Decode(value / 255.0));
            var (first, second) = (light[0] + (light[1] - light[0]) * x / 256, light[2] + (light[3] - light[2]) * x / 256);
            Assert.AreEqual(first + (second - first) * y / 256, pixels[0].X, 1.0 / 4096, $"{string.Join(", ", values)}, {x}, {y}, {scale}, {filter}");
        }
    }

    [TestMethod]
    [DataRow(ImageTile.Repeat)]
    [DataRow(ImageTile.Mirror)]
    public void SharesOfATiledImage_HaveTheStepsOfTheTextureUnit(ImageTile tile)
    {
        // The shader mixes the pixels of a tiled image itself. Between a black and a white column, the light is the share itself.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_all, new ImagePattern(CreateColumns()) { Filter = ImageFilter.Linear, TileX = tile, TileY = tile, Transform = Matrix3x2F64.CreateScale(4) * Matrix3x2F64.CreateRotation(0.1) });
        var shares = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default)).Select(pixel => pixel.X * 256).ToArray();
        foreach (var share in shares)
        {
            Assert.AreEqual(MathF.Round(share), share, 0.001f);
        }
        Assert.IsGreaterThan(200, shares.Select(share => (int)MathF.Round(share)).Distinct().Count());
    }

    // The renderer without a GPU rounds a place in one way on every computer. What a texture unit does depends on the device, so it is in the limit.
    private static bool IsRounded(TestPainter? painter) => painter?.Kind == PainterKind.Cpu;

    // The renderer without a GPU only rounds its smaller levels, to 255 steps too, and the other filters never read them.
    private static double GetMaxError(TestPainter painter, ImageFilter filter)
    {
        if (painter.Kind == PainterKind.Cpu)
        {
            return 4 * painter.Error + (filter is ImageFilter.Nearest or ImageFilter.Linear ? 0 : 0.0045);
        }
        // Nearest has no share error. ExactImage uses the measured sRGB read. The other textures
        // can lose a half-float step (1/2048 below one), followed by a matrix of row norm below two.
        return filter == ImageFilter.Nearest ? 1.0 / 1024 : MaxError + 2 * s_shareError.Value;
    }

    // Between a black and a white column, the light is the share itself. The conformance tests of Vulkan let the place in the texture be wrong by
    // 1/128 of a pixel, and the share is rounded after that.
    private static double MeasureShareError()
    {
        var bitmap = CreateColumns();

        // Turned a little, so that each pixel has another share.
        var matrix = Matrix3x2F64.CreateRotation(0.1, new(Width / 2, Height / 2));
        var options = new ImageOptions { Filter = ImageFilter.Linear };
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.DrawImage(bitmap, s_all, options, matrix);
        var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        var reference = GetReader(null, new(bitmap), new(0, 0, 40, 30), s_all, options.Filter, matrix);
        var error = pixels.Select((pixel, i) => pixel.W < 1 ? 0 : Math.Abs(pixel.X - reference(new(i % Width + 0.5, i / Width + 0.5)).X)).Max();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"The largest error of a share: {error * 256:F3} of 1/256"));
        Assert.IsLessThan(1.0 / 128 + 1.0 / 512 + 1.0 / 4096, error);
        return error;
    }

    // White and black columns
    private static Bitmap CreateColumns()
        => Bitmap.Create(new(40, 30), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = (byte)(i % 4 == 3 || i / 4 % 2 == 0 ? 255 : 0);
            }
        });

    /// <summary>Creates an image with random pixels, in any format and size.</summary>
    internal static Bitmap CreateImage(RandomNumbers random)
    {
        var (format, alpha) = s_formats[random.NextInt(s_formats.Length)];
        return CreateImage(random.NextInt(1_000_000), CreateSize(random), format, alpha);
    }

    private static Bitmap CreateImage(int seed, Size32 size, BitmapFormat format, BitmapAlpha alpha)
    {
        // Random numbers with 16 bits are too large to compare.
        var isFloat = format == BitmapFormat.RgbaF16Linear;
        var bitmap = TestImages.CreateRandom(new Random(seed), size, isFloat ? BitmapFormat.Rgba8Srgb : format, alpha);
        return isFloat ? bitmap.ConvertTo(format) : bitmap;
    }

    private static Size32 CreateSize(RandomNumbers random) => random.NextInt(4) switch
    {
        0 => new(1 + random.NextInt(6), 1 + random.NextInt(6)),
        1 => new(200 + random.NextInt(300), 200 + random.NextInt(300)),
        _ => new(1 + random.NextInt(120), 1 + random.NextInt(120)),
    };

    private static Matrix3x2F64 CreateMatrix(RandomNumbers random, int kind) => kind switch
    {
        0 => Matrix3x2F64.Identity,
        1 => Matrix3x2F64.CreateScale(random.Next(0.3, 2), random.Next(0.3, 2)) * Matrix3x2F64.CreateTranslation(random.Next(-20, 20), random.Next(-20, 20)),
        _ => Matrix3x2F64.CreateScale(random.Next(0.3, 2), random.Next(0.3, 2)) * Matrix3x2F64.CreateRotation(random.Next(0, 6), new(Width / 2, Height / 2)) * Matrix3x2F64.CreateTranslation(random.Next(-20, 20), random.Next(-20, 20)),
    };
}
