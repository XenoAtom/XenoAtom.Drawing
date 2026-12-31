using System.Runtime.InteropServices;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests;
using XenoAtom.Graphics;
using static XenoAtom.Drawing.Vulkan.Tests.ExactImage;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Compares all levels of the textures with exact numbers.</summary>
[TestClass]
[TestCategory("Part3")]
public sealed class ImageStoreTests
{
    private static readonly (BitmapFormat Format, BitmapAlpha Alpha)[] s_formats =
    [
        .. from format in new[] { BitmapFormat.Rgba8Srgb, BitmapFormat.Bgra8Srgb, BitmapFormat.RgbaF16Linear, BitmapFormat.Rgba8DisplayP3 } from alpha in Enum.GetValues<BitmapAlpha>() select (format, alpha),
        (BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque), (BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque),
    ];

    private static GraphicsDevice Device => GpuDevice.Instance;

    [TestMethod]
    public void AllFormats_AreRightInAllLevels()
    {
        var random = new Random(1);
        var bitmaps = new List<Bitmap>();
        foreach (var (format, alpha) in s_formats)
        {
            foreach (var size in new Size32[] { new(1, 1), new(2, 1), new(1, 7), new(3, 3), new(16, 16), new(17, 31), new(64, 48), new(255, 129), new(256, 256), new(257, 5), new(333, 270) })
            {
                bitmaps.Add(TestImages.CreateRandom(random, size, format, alpha));
            }
        }

        // The large ones in many parts too.
        foreach (var maxLength in new[] { ImageWriter.DefaultMaxLength, 1 << 19 })
        {
            using var images = new Images(4096, maxLength);
            images.Draw([.. bitmaps]);
            Assert.IsTrue(images.Cache.NewImages.IsEmpty);
            foreach (var bitmap in bitmaps)
            {
                images.Check(bitmap, bitmap);
            }
        }
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void NewImages_LeaveTheOthersInTheirPage()
    {
        var random = new Random(2);
        using var images = new Images(4096);
        var bitmaps = new List<Bitmap>();
        for (var frame = 0; frame < 12; frame++)
        {
            for (var i = 0; i < 10; i++)
            {
                bitmaps.Add(TestImages.CreateRandom(random, new(1 + random.Next(100), 1 + random.Next(100)), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight));
            }
            images.Draw([.. bitmaps]);
        }
        foreach (var bitmap in bitmaps)
        {
            images.Check(bitmap, bitmap);
        }
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SmallerLevels_AreMadeWhenADrawReadsThem(bool isLive)
    {
        // What nobody has written stays white, which no other pixel is.
        var random = new Random(9);
        foreach (var format in new[] { BitmapFormat.Rgba8Srgb, BitmapFormat.RgbaF16Linear })
        {
            using var images = new Images(4096);
            var bitmaps = new Size32[] { new(40, 30), new(70, 20), new(256, 129), new(300, 200), new(20, 333), new(1, 1) }.Select(size => TestImages.CreateRandom(random, size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight).ConvertTo(format)).ToArray();
            var sources = bitmaps.Select(bitmap => isLive ? (ImageSource)new WritableBitmap(bitmap) : bitmap).ToArray();
            images.Draw(static _ => false, sources);
            foreach (var source in sources)
            {
                var image = images.Get(source);
                Assert.IsFalse(image.HasLevels);
                Assert.AreEqual(image.Page!.IsShared ? 7 : 1, image.Page.Texture!.Levels);
                Assert.AreEqual(ImageLevels.GetBytes(image.Page.Size, image.Page.Texture.Levels, format.NeedsFloat), image.Page.Bytes);
            }

            // Only the ones that need them get them, and keep them.
            foreach (var part in new[] { 2, 1 })
            {
                images.Draw(i => i % part == 0, sources);
                Assert.IsEmpty(images.Cache.OldPages);
                for (var i = 0; i < sources.Length; i++)
                {
                    var image = images.Get(sources[i]);
                    Assert.AreEqual((i % 2 == 0 || part == 1) && image.Levels > 1, image.HasLevels, $"{i}");
                    if (image.HasLevels)
                    {
                        images.Check(sources[i], bitmaps[i]);
                        Assert.HasCount(1, image.Page!.Textures);
                        Assert.AreEqual(ImageLevels.GetBytes(image.Page.Size, image.Page.Levels, format.NeedsFloat), image.Page.Bytes);
                    }
                }
            }

            // A new image gets them with its pixels, and one that changes keeps them right.
            if (isLive)
            {
                foreach (var source in sources)
                {
                    using var writer = ((WritableBitmap)source).LockWrite();
                    writer.GetRow(0).Clear();
                }
                images.Draw(static _ => false, sources);
                foreach (var source in sources)
                {
                    images.Check(source, ((WritableBitmap)source).ToBitmap());
                }
            }
        }
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void ShrinkingHalfFloats_CleansEachPixelBeforeMultiplyingItsAlpha()
    {
        var bitmap = Bitmap.Create(new(2, 1), BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight, 0, static (pixels, _) =>
        {
            Span<Half> values = MemoryMarshal.Cast<byte, Half>(pixels);
            values[0] = Half.PositiveInfinity;
            values[1] = Half.NegativeInfinity;
            values[2] = Half.NaN;
            values[3] = (Half)0.5;
            values[4..].Fill((Half)2);
        });
        var half = ImageShrinker.Halve(bitmap.Pixels, bitmap.Size, bitmap.Format, bitmap.Alpha);
        var small = Bitmap.FromArray(half.Bytes, half.Size, half.Format, half.Alpha);
        var expected = Reduce(ReadExact(bitmap), bitmap.Size);
        AssertNear(expected[0], ReadExact(small)[0], 0.26, "Half floats");
    }

    [TestMethod]
    [DataRow(75)]
    [DataRow(76)]
    public void WritableBitmap_HasItsNewPixels(int width)
    {
        var random = new Random(4);
        foreach (var (format, alpha) in s_formats)
        {
            using var images = new Images(4096);
            var size = new Size32(width, 53);
            var bitmap = new WritableBitmap(TestImages.CreateRandom(random, size, format, alpha));
            for (var frame = 0; frame < 25; frame++)
            {
                images.Draw(bitmap);
                images.Check(bitmap, bitmap.ToBitmap());
                Assert.IsLessThanOrEqualTo(3, images.Get(bitmap).Page!.Textures.Count);

                // Nothing, one area, or several ones. Some leave only a few pixels at a side.
                for (var i = random.Next(3); i > 0; i--)
                {
                    var isLarge = random.Next(2) == 0;
                    var (x, y) = (random.Next(isLarge ? 3 : size.Width), random.Next(size.Height));
                    var area = Rect32.FromSize(x, y, isLarge ? size.Width - x - random.Next(2) : 1 + random.Next(size.Width - x), 1 + random.Next(size.Height - y));
                    var part = TestImages.CreateRandom(random, area.Size, format, alpha);
                    bitmap.Write(area, part.Pixels, part.Stride);
                }
            }
        }
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void AreaAlmostAsWideAsTheBitmap_IsCopied()
    {
        // The rows of a batch begin at a multiple of 4 bytes. So with one byte for each pixel, the ones of a smaller area can be as long as the
        // ones of the bitmap, but they do not begin at the same place.
        using var images = new Images(4096);
        var random = new Random(8);
        var size = new Size32(76, 5);
        var bitmap = new WritableBitmap(TestImages.CreateRandom(random, size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque));
        images.Draw(bitmap);
        for (var left = 0; left < 4; left++)
        {
            for (var right = 73; right <= 76; right++)
            {
                var area = new Rect32(left, 1, right, 5);
                var part = TestImages.CreateRandom(random, area.Size, bitmap.Format, bitmap.Alpha);
                bitmap.Write(area, part.Pixels, part.Stride);
                images.Draw(bitmap);
                images.Check(bitmap, bitmap.ToBitmap());
            }
        }
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void RecordingOnItsWay_KeepsThePixelsOfAWritableBitmap()
    {
        var random = new Random(5);
        using var images = new Images(4096);
        var size = new Size32(40, 30);
        var bitmap = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var waiting = new List<(CommandBuffer Commands, Texture Staging, Bitmap Expected)>();
        for (var frame = 0; frame < 8; frame++)
        {
            var part = TestImages.CreateRandom(random, new(10, 10), bitmap.Format, bitmap.Alpha);
            bitmap.Write(Rect32.FromSize(random.Next(30), random.Next(20), 10, 10), part.Pixels, part.Stride);
            images.Draw(bitmap);
            var (commands, staging) = images.RecordCopy(bitmap);
            images.Store.AddReader(images.Cache, commands.CurrentRecording);
            commands.End();
            waiting.Add((commands, staging, bitmap.ToBitmap()));
        }

        waiting.Reverse();
        foreach (var (commands, staging, expected) in waiting)
        {
            Device.Submit(commands).Wait();
            var pixels = Images.Read(staging, 0, Point32.Zero, size, isFloat: false);
            var exact = ReadExact(expected);
            for (var i = 0; i < pixels.Length; i++)
            {
                AssertNear(exact[i], pixels[i], 0.01, $"Pixel {i}");
            }
            commands.Dispose();
            staging.Dispose();
        }

        // Nobody needs so many textures any more.
        Assert.IsGreaterThan(3, images.Get(bitmap).Page!.Textures.Count);
        images.Draw(bitmap); // Even when the last frame of the video stays on screen
        Assert.HasCount(3, images.Get(bitmap).Page!.Textures);
        bitmap.LockWrite().Dispose();
        images.Draw(bitmap);
        Assert.HasCount(3, images.Get(bitmap).Page!.Textures);
        images.Check(bitmap, bitmap.ToBitmap());
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void WritableBitmap_IsOnlyReadWhenItHasChanged()
    {
        using var images = new Images(4096);
        var bitmap = new WritableBitmap(new(40, 30), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        images.Draw(bitmap);
        var before = bitmap.ToBitmap();

        // Reading it would throw here, and would wait if another thread was writing.
        using (var writer = bitmap.LockWrite())
        {
            writer.GetRow(3).Fill(255);
            images.Draw(bitmap);
            images.Check(bitmap, before);
        }

        images.Draw(bitmap);
        images.Check(bitmap, bitmap.ToBitmap());
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb)]
    [DataRow(BitmapFormat.RgbaF16Linear)]
    public void PlacesWithoutAnImage_AreEmpty(BitmapFormat format)
    {
        // The driver can give the memory of the first page to the second one, with all its pixels.
        for (var i = 0; i < 2; i++)
        {
            using var images = new Images(4096);
            var small = Create(new(10, 10));
            images.Draw(i == 0 ? [Create(new(250, 250)), Create(new(250, 250))] : [small]);
            if (i == 1)
            {
                var (commands, staging) = images.RecordCopy(small);
                using (commands)
                using (staging)
                {
                    commands.End();
                    Device.Submit(commands).Wait();
                    for (var level = 0; level < staging.MipLevels; level++)
                    {
                        var pixels = Images.Read(staging, level, new(100 >> level, 0), new((int)(staging.Width >> level) - (100 >> level), (int)staging.Height >> level), format.NeedsFloat);
                        Assert.IsTrue(pixels.All(static pixel => pixel == default), $"Level {level}");
                    }
                }
            }
            Device.WaitForIdle();
        }

        Bitmap Create(Size32 size) => TestImages.CreateRandom(new Random(7), size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque).ConvertTo(format);
    }

    [TestMethod]
    public void Recording_KeepsItsSharedPageAfterGrowthAndEviction()
    {
        using var images = new Images(4096, maxBytes: 1);
        var white = Bitmap.Create(new(256, 256), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) => pixels.Fill(255));
        images.Draw(white);
        var page = images.Get(white).Page!;
        var (commands, staging) = images.RecordCopy(white);
        using (commands)
        using (staging)
        {
            commands.End();
            var others = Enumerable.Range(0, 4).Select(_ => Bitmap.Create(white.Size, white.Format, white.Alpha, 0, static (_, _) => { })).ToArray();
            images.Draw(others);
            Assert.HasCount(2, images.Cache.Pages);
            images.Draw(others[^1]);
            Assert.IsNull(page.Texture);

            Device.Submit(commands).Wait();
            var pixels = Images.Read(staging, 0, Point32.Zero, white.Size, isFloat: false);
            Assert.IsTrue(pixels.All(static pixel => pixel == new Vector4D(1, 1, 1, 1)));
        }
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void APatternAndAWindow_StillAgreeAfterDrawingAPicture()
    {
        using var images = new Images(2048, maxBytes: 512 << 10);
        using var commands = Device.CreateCommandBuffer();
        var live = new WritableBitmap(new(1536, 128), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
        var cache = images.Cache;
        cache.BeginFrame();
        for (var part = 0; part < 2; part++)
        {
            cache.BeginFrame(isPart: true);
            var image = images.Get(live).Large!;
            cache.Use(image);
            var whole = cache[cache.GetWholeImage(image)].Page!;
            Assert.IsTrue(LargeImageDraw.TryCreate(image, cache.WindowLimits, new(0, 0, 1536, 128), Matrix3x2F64.Identity, ImageFilter.Nearest,
                new(0, 0, 64, 32), new(64, 32), default, out var draw));
            var window = cache.GetWindow(image, draw);
            cache.EndFrame();
            images.Store.Upload(cache, commands);
            Assert.AreEqual(whole.Texture!.Revision, window.Texture!.Revision);
            using var write = live.LockWrite(new(0, 0, 1, 1));
            write.GetRow(0)[0] = 255;
        }
    }

    [TestMethod]
    public void OldPages_LoseTheirTextures()
    {
        using var images = new Images(4096, maxBytes: 40_000); // Each image takes 24,000 bytes, and 32,000 with all levels
        var bitmaps = Enumerable.Range(0, 3).Select(i => TestImages.CreateRandom(new Random(i), new(300, 20), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque)).ToArray();
        foreach (var bitmap in (Bitmap[])[.. bitmaps, .. bitmaps])
        {
            images.Draw(bitmap);
            images.Check(bitmap, bitmap);
            Assert.HasCount(1, images.Cache.Pages);
            Assert.IsEmpty(images.Cache.OldPages);
        }
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    public void PremultipliedDisplayP3_StoresTheNearestByteBeforeTheTextureIsRead()
    {
        // A straight red of one times 247/255 is 251.4506 in the texture. Read back the stored byte
        // without the device's sRGB conversion, which can make it look closer to 250.
        using var images = new Images(4096);
        var image = new Bitmap(new(1, 1), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.PremultipliedEncoded, [247, 0, 0, 247]);
        images.Draw(image);
        var pixel = images.ReadLevel(image, 0)[0];
        Assert.AreEqual(Decode(251 / 255.0), pixel.X);
        Assert.AreEqual(247 / 255.0, pixel.W);
    }

    [TestMethod]
    public void SameImages_AllocateNothing()
    {
        using var images = new Images(4096);
        var random = new Random(6);
        var bitmaps = Enumerable.Range(1, 40).Select(i => (ImageSource)TestImages.CreateRandom(random, new(i * 10, 20), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight)).ToArray();
        var live = new WritableBitmap(new(300, 200), BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque);
        ImageSource[] sources = [.. bitmaps, live];

        // XenoAtom.Graphics takes arrays from the pool when it writes into textures.
        Assert.AreEqual(0, AllocatedBytes.Count(() => DrawFrames(20), () => DrawFrames(50)));

        void DrawFrames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                using (var writer = live.LockWrite(new(i, i, i + 9, i + 7)))
                {
                    writer.GetRow(0).Fill((byte)i);
                }
                images.Draw(sources);
                Device.WaitForIdle();
            }
        }
    }

    // The tolerance is in steps of 255 of the encoded numbers. Larger numbers than 1 have a relative one.
    private static void AssertNear(Vector4D expected, Vector4D actual, double tolerance, string message)
    {
        var error = Math.Max(Math.Max(GetError(expected.X, actual.X), GetError(expected.Y, actual.Y)), Math.Max(GetError(expected.Z, actual.Z), Math.Abs(expected.W - actual.W) * 255));
        Assert.IsTrue(error <= tolerance, $"{message}: {actual} instead of {expected}, which is {error} steps");

        static double GetError(double expected, double actual) => 255 * Math.Abs(GetSteps(expected) - GetSteps(actual)) / Math.Max(1, Math.Abs(expected));

        static double GetSteps(double value) => Math.Abs(value) > 1 ? value : Math.CopySign(Encode(Math.Abs(value)), value);
    }

    // Check the bytes independently of the device's sRGB reads. A value very close to a tie
    // can go either way. For example green 80 with encoded alpha 110 gives 126.4999956 steps.
    internal static byte[] MeasureProducts(BitmapAlpha alpha)
    {
        var bitmap = Bitmap.Create(new(256, 256), BitmapFormat.Rgba8Srgb, alpha, 0, static (pixels, _) =>
        {
            var colors = MemoryMarshal.Cast<byte, ColorRgba8>(pixels);
            for (var i = 0; i < colors.Length; i++)
            {
                colors[i] = new((byte)i, 0, 0, (byte)(i >> 8));
            }
        });
        using var images = new Images(4096);
        images.Draw(static _ => false, bitmap);
        var expected = ReadExact(bitmap);
        var actual = images.ReadLevel(bitmap, 0);
        var numbers = new byte[actual.Length];
        for (var i = 0; i < actual.Length; i++)
        {
            AssertNear(expected[i], actual[i], 0.52, $"{alpha}, {i % 256} at alpha {i / 256}");
            numbers[i] = (byte)Math.Round(Encode(actual[i].X) * 255);
        }
        return numbers;
    }

    /// <summary>A cache and a store that work together as in the renderer.</summary>
    private sealed class Images(int maxTextureSize, int maxLength = ImageWriter.DefaultMaxLength, long maxBytes = ImageCache.DefaultMaxBytes) : IDisposable
    {
        public ImageCache Cache { get; } = new(maxTextureSize, maxBytes);

        // Of a frame that nobody records: only pictures need them.
        private readonly CommandBuffer _commands = Device.CreateCommandBuffer();

        public ImageStore Store { get; } = new(Device, maxLength);

        public void Draw(params ImageSource[] sources) => Draw(static _ => true, sources);

        /// <summary>Draws a frame in which some images are so small that their smaller levels are read.</summary>
        public void Draw(Func<int, bool> readsLevels, params ReadOnlySpan<ImageSource> sources)
        {
            Cache.BeginFrame();
            for (var i = 0; i < sources.Length; i++)
            {
                var index = GetIndex(sources[i]);
                if (Cache[index].Levels > 1 && readsLevels(i))
                {
                    Cache.UseLevels(index);
                }
            }
            Cache.EndFrame();
            Store.Upload(Cache, _commands);
        }

        public ref CachedImage Get(ImageSource source) => ref Cache[GetIndex(source)];

        /// <summary>Compares each level with the one before, as it is in the texture. So the roundings do not add up.</summary>
        public void Check(ImageSource source, Bitmap expected)
        {
            var image = Get(source);
            Assert.AreEqual(expected.Size, image.Size);
            var isFloat = image.Page!.IsFloat;
            var exact = ReadExact(expected);
            var size = expected.Size;
            for (var level = 0; level < image.Levels; level++)
            {
                var pixels = ReadLevel(source, level);
                Assert.HasCount(exact.Length, pixels);
                for (var i = 0; i < pixels.Length; i++)
                {
                    // Half a step is the rounding. A device can cut the last bit of a number with 16 bits, which is a quarter of a step. Without
                    // an alpha to multiply the light, the first level has the bytes of the bitmap.
                    var hasSameBytes = level == 0 && expected.Alpha is BitmapAlpha.Opaque or BitmapAlpha.PremultipliedLinear;
                    var tolerance = isFloat ? 0.26 : hasSameBytes ? 0.001 : 0.52;
                    AssertNear(exact[i], pixels[i], tolerance, $"{expected}, level {level}, pixel {i % size.Width}, {i / size.Width}");
                }
                exact = Reduce(pixels, size);
                size = new(Math.Max(1, size.Width / 2), Math.Max(1, size.Height / 2));
            }
        }

        public Vector4D[] ReadLevel(ImageSource source, int level)
        {
            var image = Get(source);
            var (commands, staging) = RecordCopy(source);
            using (commands)
            using (staging)
            {
                commands.End();
                Device.Submit(commands).Wait();
                var size = new Size32(Math.Max(1, image.Size.Width >> level), Math.Max(1, image.Size.Height >> level));
                return Read(staging, level, new(image.Place.X >> level, image.Place.Y >> level), size, image.Page!.IsFloat);
            }
        }

        public (CommandBuffer Commands, Texture Staging) RecordCopy(ImageSource source)
        {
            var texture = Get(source).Page!.Texture!.Texture;
            var staging = Device.CreateTexture(TextureDescription.Texture2D(texture.Width, texture.Height, texture.MipLevels, 1, texture.Format, TextureUsage.Staging));
            var commands = Device.CreateCommandBuffer();
            commands.Begin();
            commands.CopyTexture(texture, staging);
            return (commands, staging);
        }

        public static unsafe Vector4D[] Read(Texture staging, int level, Point32 place, Size32 size, bool isFloat)
        {
            var mapped = Device.Map(staging, MapMode.Read, (uint)level);
            var result = new Vector4D[size.Width * size.Height];
            for (var i = 0; i < result.Length; i++)
            {
                var pixel = (byte*)mapped.Data + (place.Y + i / size.Width) * mapped.RowPitch + (place.X + i % size.Width) * (isFloat ? 8 : 4);
                var halves = (Half*)pixel;
                result[i] = isFloat
                    ? new((double)halves[0], (double)halves[1], (double)halves[2], (double)halves[3])
                    : new(Decode(pixel[0] / 255.0), Decode(pixel[1] / 255.0), Decode(pixel[2] / 255.0), pixel[3] / 255.0);
            }
            Device.Unmap(staging, (uint)level);
            return result;
        }

        public void Dispose()
        {
            Cache.Clear();
            ImageStore.DisposeOldPages(Cache);
            Store.Dispose();
            _commands.Dispose();
        }

        private int GetIndex(ImageSource source)
            => source is Bitmap bitmap ? Cache.GetImage(bitmap, bitmap.Format.NeedsFloat, isLive: false) : Cache.GetImage(source, ((WritableBitmap)source).Format.NeedsFloat, isLive: true);
    }
}
