using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Draws images that say they are opaque, but whose pixels have any alpha. Nobody looks at it.</summary>
[TestClass]
[TestCategory("Part6")]
public sealed class OpaqueImageTests
{
    private const int Width = 64;
    private const int Height = 48;

    private static readonly Size32 s_size = new(32, 24);

    private static GraphicsDevice Device => GpuDevice.Instance;

    private static (string Name, Action<PictureRecorder, ImageSource> Draw)[] Pictures { get; } =
    [
        ("Own size", static (recorder, image) => recorder.DrawImage(image, new(8, 8, 40, 32))),
        ("Between pixels", static (recorder, image) => recorder.DrawImage(image, new(8.3, 8.6, 40.3, 32.6))),
        ("Enlarged", static (recorder, image) => recorder.DrawImage(image, new(2, 2, 60, 44))),
        ("Reduced", static (recorder, image) => recorder.DrawImage(image, new(8, 8, 19, 15))),
        ("Reduced without levels", static (recorder, image) => recorder.DrawImage(image, new(8, 8, 19, 15), new() { Filter = ImageFilter.Linear })),
        ("Nearest", static (recorder, image) => recorder.DrawImage(image, new(2, 2, 60, 44), new() { Filter = ImageFilter.Nearest })),
        ("Cubic", static (recorder, image) => recorder.DrawImage(image, new(2, 2, 60, 44), new() { Filter = ImageFilter.Cubic })),
        ("In parts", static (recorder, image) => recorder.DrawImage(image, new(2, 2, 60, 44), new() { NineSliceCenter = new RectF64(8, 8, 24, 16) })),
        ("Half transparent", static (recorder, image) => recorder.DrawImage(image, new(2, 2, 60, 44), new() { Opacity = 0.5f })),
        ("Pattern", static (recorder, image) => recorder.FillEllipse(new(2, 2, 60, 44), new ImagePattern(image) { TileX = ImageTile.Mirror, TileY = ImageTile.Repeat, Transform = Matrix3x2F64.CreateRotation(1) })),
        ("Pattern without tiles", static (recorder, image) => recorder.FillEllipse(new(2, 2, 60, 44), new ImagePattern(image) { TileX = ImageTile.None, TileY = ImageTile.None, Transform = Matrix3x2F64.CreateRotation(0.3) })),
        ("In a layer", static (recorder, image) =>
        {
            using (recorder.Layer(0.7f))
            {
                recorder.DrawImage(image, new(8.3, 8.6, 40, 30));
            }
        }),
    ];

    [TestMethod]
    [DataRow(false, 1)]
    [DataRow(false, 3)]
    [DataRow(true, 1)]
    [DataRow(true, 3)]
    public void AlphaOfATexture_IsNotLookedAt(bool hasDepth, int levels)
    {
        using var target = new GpuTarget(Width, Height, hasDepth);
        using var renderer = new VulkanRenderer(Device);
        foreach (var format in new[] { PixelFormat.R8_G8_B8_A8_UNorm_SRgb, PixelFormat.B8_G8_R8_A8_UNorm, PixelFormat.R16_G16_B16_A16_Float })
        {
            Check(target, renderer, format.ToString(), (alpha, random) =>
            {
                var texture = Device.CreateTexture(TextureDescription.Texture2D((uint)s_size.Width, (uint)s_size.Height, (uint)levels, 1, format, TextureUsage.Sampled));
                for (var level = 0; level < levels; level++)
                {
                    var size = new Size32(s_size.Width >> level, s_size.Height >> level);
                    var pixels = CreatePixels(random, size, format == PixelFormat.R16_G16_B16_A16_Float, alpha);
                    Device.UpdateTexture(texture, pixels, 0, 0, 0, (uint)size.Width, (uint)size.Height, 1, (uint)level, 0);
                }
                return (new TextureImage(texture, BitmapAlpha.Opaque), texture);
            });
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AlphaOfABitmap_IsNotLookedAt(bool hasDepth)
    {
        using var target = new GpuTarget(Width, Height, hasDepth);
        using var renderer = new VulkanRenderer(Device);
        foreach (var format in new[] { BitmapFormat.Rgba8Srgb, BitmapFormat.Bgra8Srgb, BitmapFormat.RgbaF16Linear })
        {
            Check(target, renderer, format.ToString(), (alpha, random) =>
            {
                // Only this way leaves the bytes as they are.
                var bitmap = new WritableBitmap(s_size, format, BitmapAlpha.Opaque);
                var pixels = CreatePixels(random, s_size, format == BitmapFormat.RgbaF16Linear, alpha);
                using (var writer = bitmap.LockWrite())
                {
                    for (var y = 0; y < s_size.Height; y++)
                    {
                        pixels.AsSpan(y * bitmap.Stride, bitmap.Stride).CopyTo(writer.GetRow(y));
                    }
                }
                return (bitmap, null);
            });
        }
    }

    [TestMethod]
    public void ViewOfTheApplication_KeepsItsPart()
    {
        // The view has the second layer without its largest level, another format, and red and blue in the other order. Its own alpha is 0.
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(Device);
        using var texture = Device.CreateTexture(TextureDescription.Texture2D((uint)s_size.Width * 2, (uint)s_size.Height * 2, 3, 2, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled | TextureUsage.MutableFormat));
        using var expectedTexture = Device.CreateTexture(TextureDescription.Texture2D((uint)s_size.Width, (uint)s_size.Height, 2, 1, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, TextureUsage.Sampled));
        var random = new Random(1);
        for (var layer = 0; layer < 2; layer++)
        {
            for (var level = 0; level < 3; level++)
            {
                var size = new Size32(s_size.Width * 2 >> level, s_size.Height * 2 >> level);
                var pixels = CreatePixels(random, size, isFloat: false, alpha: 0.5f);
                Device.UpdateTexture(texture, pixels, 0, 0, 0, (uint)size.Width, (uint)size.Height, 1, (uint)level, (uint)layer);
                if (layer == 1 && level > 0)
                {
                    for (var i = 0; i < pixels.Length; i += 4)
                    {
                        (pixels[i], pixels[i + 2], pixels[i + 3]) = (pixels[i + 2], pixels[i], 255);
                    }
                    Device.UpdateTexture(expectedTexture, pixels, 0, 0, 0, (uint)size.Width, (uint)size.Height, 1, (uint)level - 1, 0);
                }
            }
        }
        using var view = Device.CreateTextureView(new TextureViewDescription(texture, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, 1, 2, 1, 1)
        {
            Swizzle = new(TextureComponent.Blue, TextureComponent.Identity, TextureComponent.Red, TextureComponent.Zero),
        });
        foreach (var (name, draw) in Pictures)
        {
            var (expected, pixels) = (Draw(new(expectedTexture, BitmapAlpha.Opaque)), Draw(new(view, BitmapAlpha.Opaque)));
            for (var i = 0; i < pixels.Length; i++)
            {
                Assert.AreEqual(expected[i], pixels[i], $"{name}, pixel {i % Width}, {i / Width}");
            }

            Vector4[] Draw(TextureImage image)
            {
                var recorder = new PictureRecorder();
                draw(recorder, image);
                return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            }
        }
    }

    [TestMethod]
    public void OnlyTexturesWithAnAlpha_GetAView()
    {
        var views = new List<TextureView>();
        using var device = CreateDevice(views.Add);
        using var target = new GpuTarget(Width, Height, device: device);
        using var renderer = new VulkanRenderer(device);
        using var texture = CreateTexture(PixelFormat.R8_G8_B8_A8_UNorm);
        using var textureWithoutAlpha = CreateTexture(PixelFormat.R11_G11_B10_Float);
        using var opaqueView = device.CreateTextureView(new TextureViewDescription(texture) { Swizzle = TextureSwizzle.Opaque });
        Check(0, new(texture, BitmapAlpha.PremultipliedLinear));
        Check(0, new(textureWithoutAlpha, BitmapAlpha.Opaque));
        Check(0, new(opaqueView, BitmapAlpha.Opaque));
        Check(1, new(texture, BitmapAlpha.Opaque));

        Texture CreateTexture(PixelFormat format) => device.CreateTexture(TextureDescription.Texture2D(8, 8, 1, 1, format, TextureUsage.Sampled));

        void Check(int count, TextureImage image)
        {
            views.Clear();
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, new(0, 0, Width, Height));
            for (var frame = 0; frame < 3; frame++)
            {
                target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            }
            Assert.HasCount(count, views, image.ToString());
        }
    }

    [TestMethod]
    [DataRow(false, "Other picture")]
    [DataRow(true, "Other picture")]
    [DataRow(false, "Same picture")]
    [DataRow(true, "Same picture")]
    [DataRow(false, "No renderer")]
    [DataRow(true, "No renderer")]
    public void DisposedTexture_GivesItsMemoryBack(bool hasView, string next)
    {
        const int size = 1024;
        const ulong bytes = size * size * 4;
        TextureView? viewOfRenderer = null;
        using var device = CreateDevice(view => viewOfRenderer = view);
        using var target = new GpuTarget(Width, Height, device: device);
        using var renderer = new VulkanRenderer(device);
        var texture = device.CreateTexture(TextureDescription.Texture2D(size, size, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        var view = hasView ? device.CreateTextureView(new TextureViewDescription(texture)) : null;
        var image = view is null ? new TextureImage(texture, BitmapAlpha.Opaque) : new TextureImage(view, BitmapAlpha.Opaque);
        var (recorder, other) = (new PictureRecorder(), new PictureRecorder());
        recorder.DrawImage(image, new(0, 0, Width, Height));
        other.FillRect(new(0, 0, Width, Height), Colors.Orange);
        Draw(other);
        for (var frame = 0; frame < 3; frame++)
        {
            Draw(recorder);
        }
        var used = device.GetMemoryStatistics().UsedBytes;
        view?.Dispose();
        texture.Dispose();
        Assert.IsFalse(viewOfRenderer!.IsDisposed);

        for (var frame = 0; frame < 3; frame++)
        {
            switch (next)
            {
                case "Other picture":
                    Draw(other);
                    break;
                case "Same picture":
                    Assert.ThrowsExactly<ObjectDisposedException>(() => Draw(recorder));
                    target.Commands.Reset();
                    break;
                default:
                    renderer.Dispose();
                    target.Commands.Reset();
                    break;
            }
            Assert.IsTrue(viewOfRenderer.IsDisposed, $"Frame {frame}");
            if (frame == 0)
            {
                // The last submission holds the texture until the next one, or until this call.
                device.Refresh();

                // The image is still there, but not the memory. The rest is about the same now. After a frame that fails, the next one takes
                // buffers of its own, which would count here.
                Assert.IsLessThan(used - bytes / 2, device.GetMemoryStatistics().UsedBytes);
            }
        }
        GC.KeepAlive(image);

        void Draw(PictureRecorder picture) => target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default));
    }

    [TestMethod]
    public void WithoutMemoryForTheView_TheRestIsDrawn()
    {
        var hasMemory = false;
        using var device = CreateDevice(_ =>
        {
            if (!hasMemory)
            {
                throw new GraphicsException("There is no memory.");
            }
        });
        using var target = new GpuTarget(Width, Height, device: device);
        using var renderer = new VulkanRenderer(device);
        using var texture = device.CreateTexture(TextureDescription.Texture2D(1, 1, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Sampled));
        device.UpdateTexture(texture, [new ColorRgba8(255, 255, 255, 0)], 0, 0, 0, 1, 1, 1, 0, 0);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Colors.Black);
        recorder.DrawImage(new TextureImage(texture, BitmapAlpha.Opaque), new(0, 0, Width, Height));
        Check(new(0, 0, 0, 1), RenderLimitKinds.Memory);
        Check(new(0, 0, 0, 1), RenderLimitKinds.Memory);
        hasMemory = true; // The next frame tries again
        Check(Vector4.One, RenderLimitKinds.None);
        Check(Vector4.One, RenderLimitKinds.None);

        void Check(Vector4 expected, RenderLimitKinds limits)
        {
            var result = default(RenderResult);
            var pixels = target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, recorder, default));
            Assert.AreEqual(new RenderResult { OmittedBy = limits }, result);
            Assert.IsTrue(pixels.All(pixel => pixel == expected), $"{pixels[0]} and not {expected}");
        }
    }

    // Nobody else uses this device, so its memory is the one of a single test. Calls something for each view that reads an alpha of 1.
    private static GraphicsDevice CreateDevice(Action<TextureView> onCreated) => Device.Adapter.CreateDevice(new GraphicsDeviceOptions
    {
        OnResourceCreated = resource =>
        {
            if (resource is TextureView { Swizzle.Alpha: TextureComponent.One } view)
            {
                onCreated(view);
            }
        },
    });

    // Draws all pictures with the full alpha, and then with others. A NaN gives random ones.
    private static void Check(GpuTarget target, VulkanRenderer renderer, string message, Func<float, Random, (ImageSource Image, IDisposable? Owner)> create)
    {
        foreach (var (name, draw) in Pictures)
        {
            var expected = Draw(1);
            Assert.IsGreaterThan(50, expected.Count(pixel => pixel != expected[0]), name);
            foreach (var alpha in new[] { 0, 0.5f, float.NaN })
            {
                var pixels = Draw(alpha);
                for (var i = 0; i < pixels.Length; i++)
                {
                    if (pixels[i] != expected[i])
                    {
                        Assert.Fail($"{message}, {name}, alpha {alpha}, pixel {i % Width}, {i / Width}: {pixels[i]} and not {expected[i]}");
                    }
                }
            }

            Vector4[] Draw(float alpha)
            {
                var (image, owner) = create(alpha, new Random(1));
                using (owner)
                {
                    var recorder = new PictureRecorder();
                    recorder.FillRect(new(0, 0, Width, Height), Colors.Orange);
                    draw(recorder, image);
                    return target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
                }
            }
        }
        GpuDevice.CheckMessages();
    }

    // The same colors for each alpha.
    private static byte[] CreatePixels(Random random, Size32 size, bool isFloat, float alpha)
    {
        var count = size.Width * size.Height;
        var others = new Random(2);
        var pixels = new byte[count * (isFloat ? 8 : 4)];
        for (var i = 0; i < count; i++)
        {
            var value = float.IsNaN(alpha) ? others.NextSingle() : alpha;
            if (isFloat)
            {
                var numbers = MemoryMarshal.Cast<byte, Half>(pixels).Slice(i * 4, 4);
                (numbers[0], numbers[1], numbers[2], numbers[3]) = ((Half)random.NextSingle(), (Half)random.NextSingle(), (Half)random.NextSingle(), (Half)value);
            }
            else
            {
                random.NextBytes(pixels.AsSpan(i * 4, 3));
                pixels[i * 4 + 3] = (byte)Math.Round(value * 255);
            }
        }
        return pixels;
    }
}
