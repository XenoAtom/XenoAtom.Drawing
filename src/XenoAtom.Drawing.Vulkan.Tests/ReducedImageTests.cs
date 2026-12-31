using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests;
using XenoAtom.Graphics;
using static XenoAtom.Drawing.Vulkan.Tests.ExactImage;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Images that are drawn smaller: how close they are to exact ones, and when they get their smaller levels.</summary>
[TestClass]
[TestCategory("Part4")]
public sealed class ReducedImageTests
{
    private const int Width = 200;
    private const int Height = 130;

    // Between these scales, only the image itself is read, and both levels.
    private const double Fine = 0.72;
    private const double Small = 0.6;

    private static readonly Size32 s_target = new(Width, Height);

    /// <summary>What shows the pixels of an image.</summary>
    public enum SourceKind
    {
        /// <summary>A bitmap that shares its texture.</summary>
        SmallBitmap,

        /// <summary>A bitmap with a texture of its own.</summary>
        Bitmap,

        /// <summary>A bitmap whose pixels change.</summary>
        WritableBitmap,

        /// <summary>A small picture.</summary>
        SmallPicture,

        /// <summary>A picture with a texture of its own.</summary>
        Picture,

        /// <summary>A picture that is drawn again by the commands of each frame.</summary>
        PictureOfTexture,

        /// <summary>A slot with a bitmap.</summary>
        Slot,

        /// <summary>A picture that shows another one, which is smaller there.</summary>
        PictureInPicture,
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SmallerImages_AreCloseToExactOnes(PainterKind kind)
    {
        // The mean differences in steps of 255: to the mean of the area that a pixel covers, and to the filter of Lanczos with three lobes, which is as sharp
        // as possible. Each limit is one that the levels with the size of the target do not reach.
        (string Name, Bitmap Image, (double Scale, double Area, double Lanczos)[] Limits)[] images =
        [
            ("Lines", CreateLines(), [(0.9, 0.85, 3.7), (0.8, 1.8, 3.9), (0.71, 2.7, 4.2), (0.6, 3.5, 4.6), (0.35, 4.5, 5.2)]),
            ("Smooth", CreateSmooth(), [(0.9, 0.53, 2.7), (0.8, 1.1, 2.8), (0.71, 1.63, 3.1), (0.6, 2.1, 3.5), (0.35, 2.7, 4.3)]),
        ];
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var (name, image, limits) in images)
        {
            var exact = ReadExact(image);
            foreach (var (scale, areaLimit, lanczosLimit) in limits)
            {
                var pixels = painter.Draw(recorder => recorder.DrawImage(image, new(0, 0, image.Width, image.Height), default(ImageOptions), Matrix3x2F64.CreateScale(scale)));
                var area = GetMeanError(pixels, Resample(exact, image.Size, scale, 0.5, static _ => 1));
                var lanczos = GetMeanError(pixels, Resample(exact, image.Size, scale, 3, static x => x == 0 ? 1 : 3 * Math.Sin(Math.PI * x) * Math.Sin(Math.PI * x / 3) / (Math.PI * Math.PI * x * x)));
                Assert.IsLessThan(areaLimit, area, $"{name}, {scale}, area");
                Assert.IsLessThan(lanczosLimit, lanczos, $"{name}, {scale}, Lanczos");
            }
        }

        // Without the pixels at the border, where Lanczos also reads beside the image.
        static double GetMeanError(Vector4[] pixels, (Size32 Size, Vector4D[] Pixels) expected)
        {
            var (sum, count) = (0.0, 0);
            for (var y = 4; y < expected.Size.Height - 4; y++)
            {
                for (var x = 4; x < expected.Size.Width - 4; x++)
                {
                    var (pixel, right) = (pixels[y * Width + x], expected.Pixels[y * expected.Size.Width + x]);
                    sum += Math.Abs(GetSteps(pixel.X) - GetSteps(right.X)) + Math.Abs(GetSteps(pixel.Y) - GetSteps(right.Y)) + Math.Abs(GetSteps(pixel.Z) - GetSteps(right.Z));
                    count += 3;
                }
            }
            return sum / count;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.GpuWithoutTextureUnit)]
    public void AtExactHalves_OneLevelIsAsGoodAsTwo(PainterKind kind)
    {
        // A picture that is made smaller and smaller must not jump there. If it is moved by a very small part of a pixel, two levels are mixed.
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var size in new Size32[] { new(128, 96), new(640, 384) })
        {
            foreach (var alpha in new[] { BitmapAlpha.Opaque, BitmapAlpha.Straight })
            {
                var image = TestImages.CreateRandom(new Random(4), size, BitmapFormat.Rgba8Srgb, alpha);
                for (var step = 2; step <= 8; step *= 2)
                {
                    var (one, two) = (Draw(0), Draw(0.0001 / step));
                    var largest = 0.0;
                    for (var i = 0; i < one.Length; i++)
                    {
                        largest = Math.Max(largest, Math.Max(Math.Max(GetError(one[i].X, two[i].X), GetError(one[i].Y, two[i].Y)), Math.Max(GetError(one[i].Z, two[i].Z), 255 * Math.Abs(one[i].W - two[i].W))));
                    }
                    Assert.IsLessThan(0.75, largest, $"{size}, {alpha}, 1/{step}");

                    Vector4[] Draw(double way) => painter.Draw(recorder => recorder.DrawImage(image, new(0, 0, size.Width, size.Height), default(ImageOptions), Matrix3x2F64.CreateScale(1.0 / step) * Matrix3x2F64.CreateTranslation(16 + way, 8)));
                }
            }
        }

        static double GetError(float one, float two) => Math.Abs(GetSteps(one) - GetSteps(two));
    }

    [TestMethod]
    [DataRow(SourceKind.SmallBitmap)]
    [DataRow(SourceKind.Bitmap)]
    [DataRow(SourceKind.WritableBitmap)]
    [DataRow(SourceKind.SmallPicture)]
    [DataRow(SourceKind.Picture)]
    [DataRow(SourceKind.PictureOfTexture)]
    [DataRow(SourceKind.Slot)]
    [DataRow(SourceKind.PictureInPicture)]
    public void SmallerLevels_AreMadeForTheFirstDrawThatReadsThem(SourceKind kind)
    {
        // What nobody has written is white or NaN. The frames of another renderer begin with the smaller image.
        var isSmall = kind is SourceKind.SmallBitmap or SourceKind.SmallPicture;
        var bitmap = TestImages.CreateSmooth(new Random(5), isSmall ? new(120, 90) : new(300, 200), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        using var texture = GpuTarget.Device.CreateTexture(TextureDescription.Texture2D((uint)bitmap.Width, (uint)bitmap.Height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.Sampled));
        GpuTarget.Device.UpdateTexture(texture, bitmap.Pixels.ToArray(), 0, 0, 0, (uint)bitmap.Width, (uint)bitmap.Height, 1, 0, 0);
        var (source, shown) = CreateSource();

        using var painter = new TestPainter(PainterKind.Gpu, Width, Height, ImageRenderingTests.LeaveOldMemory);
        using var other = new TestPainter(PainterKind.Gpu, Width, Height, ImageRenderingTests.LeaveOldMemory);
        var isNested = kind == SourceKind.PictureInPicture;
        for (var frame = 0; frame < 6; frame++)
        {
            if (source is WritableBitmap live && frame > 0)
            {
                using var writer = live.LockWrite(new(frame * 20, 10, frame * 20 + 15, 90));
                writer.GetRow(0).Fill(200);
            }
            var scale = frame is 0 or 1 or 4 ? Fine : Small;
            var pixels = Draw(painter, scale);
            var image = painter.Renderer!.ImageCache.Find(shown);

            // They stay for the next frames. A picture that is drawn again only gets them again if this frame reads them.
            Assert.AreEqual(kind == SourceKind.PictureOfTexture ? scale == Small : frame > 1 || isNested, image.HasLevels, $"Frame {frame}");
            Assert.AreEqual(isSmall ? 7 : frame > 1 || isNested ? 9 : 1, image.Page!.Texture!.Levels, $"Frame {frame}");
            Assert.IsTrue(pixels.AsSpan().SequenceEqual(Draw(other, scale)), $"Frame {frame}");
        }

        Vector4[] Draw(TestPainter painter, double scale)
        {
            if (painter == other)
            {
                painter.Renderer!.Trim(); // Each frame is its first one
            }
            var pixels = painter.Draw(recorder => recorder.DrawImage(source, new(0, 0, bitmap.Width, bitmap.Height), default(ImageOptions), Matrix3x2F64.CreateScale(scale)), new() { Background = Colors.Black });
            Assert.AreEqual(default, painter.Result);
            return pixels;
        }

        (ImageSource Source, ImageSource Shown) CreateSource()
        {
            switch (kind)
            {
                case SourceKind.WritableBitmap:
                    var live = new WritableBitmap(bitmap);
                    return (live, live);
                case SourceKind.SmallPicture or SourceKind.Picture:
                    return Twice(CreatePicture(bitmap, 1));
                case SourceKind.PictureOfTexture:
                    return Twice(CreatePicture(new TextureImage(texture, BitmapAlpha.Opaque), 1));
                case SourceKind.PictureInPicture:
                    var inner = CreatePicture(bitmap, 1);
                    return (CreatePicture(inner, Small), inner);
                case SourceKind.Slot:
                    var slot = new ImageSlot(bitmap.Size);
                    slot.SetContent(bitmap);
                    return (slot, bitmap);
                default:
                    return (bitmap, bitmap);
            }
        }

        static (ImageSource, ImageSource) Twice(ImageSource image) => (image, image);

        PictureImage CreatePicture(ImageSource image, double scale)
        {
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, new(0, 0, bitmap.Width, bitmap.Height), default(ImageOptions), Matrix3x2F64.CreateScale(scale));
            return new(recorder.Finish(), new(0, 0, bitmap.Width, bitmap.Height), bitmap.Size);
        }
    }

    [TestMethod]
    public void WithoutAGpu_SmallerLevelsAreMadeForTheFirstDrawThatReadsThem()
    {
        var bitmap = TestImages.CreateSmooth(new Random(6), new(150, 100), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        using var painter = new TestPainter(PainterKind.Cpu, Width, Height);
        foreach (var scale in new[] { 1.3, 1, 0.9, Fine, Small })
        {
            painter.Draw(recorder => recorder.DrawImage(bitmap, new(0, 0, 150, 100), default(ImageOptions), Matrix3x2F64.CreateScale(scale)));
            Assert.AreEqual(scale == Small, bitmap.Levels.GetLevel(1).Bytes is not null, $"{scale}");
        }
    }

    [TestMethod]
    public void WithoutMemoryForSmallerLevels_AnImageIsDrawnWithoutThem()
    {
        var hasMemory = false;
        using var device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = resource =>
            {
                if (!hasMemory && resource is Texture { Width: 300, Height: 200, MipLevels: > 1 })
                {
                    throw new GraphicsException("There is no memory.");
                }
            },
        });
        using var target = new GpuTarget(Width, Height, device: device);
        using var renderer = new VulkanRenderer(device);
        var image = TestImages.CreateSmooth(new Random(7), new(300, 200), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        Draw(Fine, ImageFilter.LinearMipmap, out _);
        var expected = Draw(Small, ImageFilter.Linear, out _);
        for (var i = 0; i < 2; i++)
        {
            Assert.IsTrue(expected.AsSpan().SequenceEqual(Draw(Small, ImageFilter.LinearMipmap, out var result)));
            Assert.AreEqual(new() { ReducedBy = RenderLimitKinds.Memory }, result);
            Assert.AreEqual(300 * 200 * 4, renderer.ImageCache.Bytes);
        }

        hasMemory = true;
        var pixels = Draw(Small, ImageFilter.LinearMipmap, out var last);
        Assert.AreEqual(default, last);
        Assert.IsFalse(expected.AsSpan().SequenceEqual(pixels));
        renderer.Trim();
        Assert.IsTrue(pixels.AsSpan().SequenceEqual(Draw(Small, ImageFilter.LinearMipmap, out _)));

        Vector4[] Draw(double scale, ImageFilter filter, out RenderResult result)
        {
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, new(0, 0, 300, 200), new ImageOptions { Filter = filter }, Matrix3x2F64.CreateScale(scale));
            var frameResult = default(RenderResult);
            var pixels = target.Draw(commands => frameResult = renderer.Render(commands, target.Framebuffer, recorder, default));
            result = frameResult;
            return pixels;
        }
    }

    private static double GetSteps(double light) => 255 * Encode(Math.Clamp(light, 0, 1));

    // Pixels whose light is a sum around their middle, first in each row and then in each column.
    private static (Size32 Size, Vector4D[] Pixels) Resample(Vector4D[] pixels, Size32 size, double scale, double radius, Func<double, double> getShare)
    {
        var next = new Size32((int)(size.Width * scale), (int)(size.Height * scale));
        var rows = new Vector4D[next.Width * size.Height];
        var result = new Vector4D[next.Width * next.Height];
        for (var x = 0; x < next.Width; x++)
        {
            foreach (var (from, share) in GetShares(x, size.Width))
            {
                for (var y = 0; y < size.Height; y++)
                {
                    rows[y * next.Width + x] += pixels[y * size.Width + from] * share;
                }
            }
        }
        for (var y = 0; y < next.Height; y++)
        {
            foreach (var (from, share) in GetShares(y, size.Height))
            {
                for (var x = 0; x < next.Width; x++)
                {
                    result[y * next.Width + x] += rows[from * next.Width + x] * share;
                }
            }
        }
        return (next, result);

        // The area of a pixel of the image that is in the filter, times the filter at its middle.
        (int From, double Share)[] GetShares(int index, int count)
        {
            double middle = (index + 0.5) / scale, reach = radius / scale;
            var shares = new List<(int From, double Share)>();
            for (var i = (int)Math.Floor(middle - reach); i < middle + reach; i++)
            {
                var length = Math.Min(i + 1, middle + reach) - Math.Max(i, middle - reach);
                shares.Add((Math.Clamp(i, 0, count - 1), length * getShare((i + 0.5 - middle) * scale)));
            }
            var sum = shares.Sum(static share => share.Share);
            return [.. shares.Select(share => (share.From, share.Share / sum))];
        }
    }

    // Thin dark lines on white, as text has them.
    private static Bitmap CreateLines()
    {
        var random = new RandomNumbers(11);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Colors.White);
        for (var row = 0; row < 11; row++)
        {
            for (var x = 6.0; x < Width - 10; x += random.Next(6, 12))
            {
                var (top, height) = (6 + row * 11, random.NextInt(3) == 0 ? 8 : 5);
                recorder.StrokeLine(new(x, top + 8 - height), new(x + (random.NextInt(3) == 0 ? 3 : 0), top + 8), new Stroke(1.1), Colors.Black);
                recorder.StrokeLine(new(x, top + random.Next(3, 8)), new(x + 4, top + random.Next(3, 8)), new Stroke(0.9), Colors.Black);
            }
        }
        return recorder.ToBitmap(new(Width, Height));
    }

    // Soft light with some edges and a little noise, as a photo has them.
    private static Bitmap CreateSmooth()
    {
        var random = new Random(12);
        return Bitmap.Create(s_target, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, random, static (pixels, random) =>
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                var (x, y, color) = (i / 4 % Width, i / 4 / Width, i % 4);
                var light = 120 + 60 * Math.Sin(x * 0.05 * (color + 1) + y * 0.03) + (((x * 3 + y * 2) / 45 + (x - y + 500) / 31) % 2 == 0 ? 35 : -20) + random.Next(-12, 13);
                pixels[i] = color == 3 ? byte.MaxValue : (byte)Math.Clamp(light, 0, 255);
            }
        });
    }
}
