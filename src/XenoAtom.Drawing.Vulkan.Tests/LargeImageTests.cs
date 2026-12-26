using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Which level and which part of a large image a draw reads, and the windows that have them.</summary>
[TestClass]
public sealed class LargeImageTests
{
    private const long Budget = ImageCache.DefaultMaxBytes;

    private static readonly ImageWindowLimits s_limits = new(16384, Budget);

    [TestMethod]
    [DataRow(1920, 1080, false, 2.8284)] // Each level begins where the one of a usual image does
    [DataRow(3840, 2160, false, 2.0)] // The view comes to the limit of a window
    [DataRow(5120, 2880, false, 2.0)]
    [DataRow(1920, 1080, true, 2.7030)] // 16 bits for each number
    public void ALevelBegins_WhereItsWindowWouldBeTooLarge(int width, int height, bool isFloat, double border)
    {
        var (image, view) = (CreateImage(new(23000, 23000), isFloat), new Size32(width, height));
        var maxBytes = LargeImageDraw.GetMaxBytes(view, image.BytesPerPixel, Budget);
        for (var level = 0; level < image.SmallLevel - 1; level++)
        {
            foreach (var (scale, expected) in new[] { (border * 0.99, level), (border * 1.01, level + 1) })
            {
                Assert.IsTrue(TryCreate(image, view, scale * (1 << level), out var draw));
                Assert.AreEqual((expected, false), (draw.Level, draw.IsReduced), $"{scale}");
                Assert.IsLessThanOrEqualTo(maxBytes, GetBytes(image, draw), $"{scale}");

                // A part of the view, or of the image, has the same level.
                Assert.IsTrue(TryCreate(image, view, scale * (1 << level), out var other, new(100, 100, 120, 130)));
                Assert.AreEqual(draw.Level, other.Level);
            }
        }
    }

    [TestMethod]
    public void NoWindow_IsLargerThanItsLimit()
    {
        var random = new RandomNumbers(1);
        for (var i = 0; i < 2000; i++)
        {
            var image = CreateImage(new(8000 + random.NextInt(15000), 8000 + random.NextInt(15000)), random.NextInt(2) == 0);
            var view = new Size32(500 + random.NextInt(5000), 500 + random.NextInt(3000));
            var limits = new ImageWindowLimits(4096 << random.NextInt(3), Budget >> random.NextInt(3));
            var filter = (ImageFilter)random.NextInt(4);

            // A view that is turned needs the rectangle around its corners.
            var angle = random.NextInt(3) == 0 ? random.Next(0, 7) : 0;
            var (cos, sin) = (Math.Abs(Math.Cos(angle)), Math.Abs(Math.Sin(angle)));
            var around = new Size32((int)Math.Ceiling(view.Width * cos + view.Height * sin), (int)Math.Ceiling(view.Width * sin + view.Height * cos));
            var maxBytes = LargeImageDraw.GetMaxBytes(around, image.BytesPerPixel, limits.Budget);
            if (!TryCreate(image, view, Math.Pow(2, random.Next(-3, 5)), out var draw, filter: filter, limits: limits, angle: angle))
            {
                continue;
            }
            Assert.IsLessThanOrEqualTo(maxBytes, GetBytes(image, draw));
            Assert.IsTrue(image.TryGetWindow(draw, limits, i, out var page, out var window));
            Assert.IsNull(page);
            Assert.IsTrue(window.Area.Contains(draw.Area));
            Assert.IsTrue(new Rect32(Point32.Zero, image.Size).Contains(window.Area));

            // The edges are at multiples of four pixels of the level, or at the end of the image. So two more levels have whole pixels.
            Assert.AreEqual(window.Area, ImageWindow.Align(window.Area, window.Level, image.Size));
            var size = ImageWindow.GetTextureSize(window.Area, window.Level);
            Assert.AreEqual((0, 0), (size.Width % 4, size.Height % 4));
            Assert.IsLessThanOrEqualTo(limits.MaxTextureSize, Math.Max(size.Width, size.Height));

            // The room around the view becomes smaller before a window takes a quarter of the memory.
            var needed = ImageWindow.GetTextureSize(ImageWindow.Align(draw.Area, draw.Level, image.Size), draw.Level);
            var bytes = (double)size.Width * size.Height * image.BytesPerPixel * LargeImageDraw.BytesOfLevels;
            if (bytes > limits.Budget / 4 * 1.05 && Math.Min(size.Width, size.Height) > 1024)
            {
                Assert.IsLessThanOrEqualTo(Math.Max(needed.Width, needed.Height) * (1 + 2 * LargeImageDraw.MinMargin) + 8, Math.Max(size.Width, size.Height));
            }

            // All that is left out is written before somebody reads it.
            var page2 = new ImageWindow(image, window.Level, window.Area, isSmallCopy: false);
            page2.Need(draw.Area, isFirst: true);
            var written = page2.GetAreaToWrite(default);
            Assert.IsTrue(written.Contains(draw.Area));
            Assert.IsTrue(window.Area.Contains(written));
            Assert.AreEqual(written, page2.GetAreaToWrite(written));
        }
    }

    [TestMethod]
    public void AViewThatMovesALittle_StaysInItsWindow()
    {
        var image = CreateImage(new(23000, 23000), isFloat: false);
        var view = new Size32(1920, 1080);
        Assert.IsTrue(image.TryGetWindow(Move(0), s_limits, 1, out _, out var window));
        for (var i = 0; i < 100; i++)
        {
            Assert.IsTrue(window.Area.Contains(Move(i).Area), $"{i}");
        }

        LargeImageDraw Move(int i)
        {
            Assert.IsTrue(LargeImageDraw.TryCreate(image, s_limits, new(0, 0, 23000, 23000), Matrix3x2F64.CreateTranslation(10000 + i * 2, 10000 - i), ImageFilter.LinearMipmap, new(0, 0, 1920, 1080), view, default, out var draw));
            return draw;
        }
    }

    [TestMethod]
    public void AnAreaWithUsualImages_SkipsPicturesOutsideIt()
    {
        var images = new ImageCache(256);
        var builder = new FrameBuilder(new(new()), images: images);
        var slot = new ImageSlot(new(8, 8));
        slot.SetContent(new WritableBitmap(slot.Size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque));
        var recorder = new PictureRecorder();
        recorder.DrawImage(slot, new(0, 0, 8, 8));
        var item = recorder.Finish();
        recorder.Draw(item);
        var page = recorder.Finish();
        DrawArea(0);

        // Only a cache with a large image needs the window count. Trim clears that cache.
        images.GetImage(new WritableBitmap(new(512, 16), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque), false, true);
        DrawArea(1);
        images.Clear();
        DrawArea(0);

        void DrawArea(int slots)
        {
            images.BeginFrame();
            builder.Build(page.Content, Matrix3x2F64.Identity, new(0, 0, 64, 64), hasDepth: false, area: new Rect32(40, 0, 41, 12));
            Assert.AreEqual(slots, builder.Slots.Count);
            builder.Slots.Clear();
        }
    }

    [TestMethod]
    public void ManyParts_AreCountedWithoutThePagesOfEarlierFrames()
    {
        var image = CreateImage(new(23000, 23000), isFloat: false);
        for (var build = 0; build < 3; build++)
        {
            for (var i = 0; i < LargeImage.MaxWindows + 4; i++)
            {
                Assert.IsTrue(TryCreate(image, new(100, 100), 1, out var draw, x: i * 1200));
                Assert.AreEqual(i < LargeImage.MaxWindows, image.TryGetWindow(draw, s_limits, build, out _, out _), $"{build}, {i}");
            }
            Assert.IsTrue(TryCreate(image, new(100, 100), 1, out var again, x: 1210));
            Assert.IsTrue(image.TryGetWindow(again, s_limits, build, out _, out _), "The second window has it.");
        }
    }

    [TestMethod]
    public void WithoutMemoryForALevel_TheNextOneIsUsed()
    {
        var image = CreateImage(new(23000, 23000), isFloat: false);
        image.BeginFrame(1);
        for (var level = 0; level < image.SmallLevel; level++)
        {
            Assert.IsTrue(TryCreate(image, new(1920, 1080), 1.1, out var draw));
            Assert.AreEqual((level, false), (draw.Level, draw.IsReduced)); // The memory is another reason
            image.Fail(level);
        }
        Assert.IsFalse(TryCreate(image, new(1920, 1080), 1.1, out _));
        image.BeginFrame(2);
        Assert.IsTrue(TryCreate(image, new(1920, 1080), 1.1, out var last));
        Assert.AreEqual(0, last.Level);
    }

    [TestMethod]
    public void NumbersThatAreNoPlace_GiveTheSmallCopy()
    {
        var random = new RandomNumbers(2);
        var image = CreateImage(new(23000, 20000), isFloat: false);
        for (var i = 0; i < 20000; i++)
        {
            var matrix = new Matrix3x2F64(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
            var view = new Size32(1 + random.NextInt(3000), 1 + random.NextInt(3000));
            var part = new RectF64(random.Next(0, 11000), random.Next(0, 9000), random.Next(11001, 23000), random.Next(9001, 20000));
            if (LargeImageDraw.TryCreate(image, s_limits, part, matrix, (ImageFilter)random.NextInt(4), new(0, 0, view.Width, view.Height), view, default, out var draw))
            {
                Assert.IsFalse(draw.Area.IsEmpty);
                Assert.IsTrue(new Rect32(Point32.Zero, image.Size).Contains(draw.Area), $"{matrix}: {draw.Area}");
                Assert.IsLessThan(image.SmallLevel, draw.Level);
            }
        }
    }

    [TestMethod]
    public void AFractionOfAPixel_ReadsItsCenter()
    {
        var image = CreateImage(new(23000, 23000), isFloat: false);
        var matrix = Matrix3x2F64.CreateScale(128, 1);
        Assert.IsTrue(LargeImageDraw.TryCreate(image, s_limits, new(0, 0, 512, 1), matrix, ImageFilter.Nearest,
            new(0.75, 0, 1, 1), new(4, 1), default, out var draw));
        Assert.IsTrue(draw.Area.Contains(new Rect32(64, 0, 65, 1)), $"{draw.Area}");
    }

    [TestMethod]
    public void AWindow_StaysInTheRangeOfShaderCoordinates()
    {
        var image = CreateImage(new(23000, 23000), isFloat: false);
        foreach (var x in new[] { -2147483647.5, -1.5e9, 1.5e9 })
        {
            var matrix = new Matrix3x2F64(-x / 1500, 0, 0, 1, x, 0);
            Assert.IsFalse(LargeImageDraw.TryCreate(image, s_limits, new(0, 0, 100, 100), matrix, ImageFilter.Nearest,
                new(1499, 0, 1501, 1), new(2000, 1), default, out _), $"{x}");
        }
    }

    [TestMethod]
    public void ALongRow_HasItsLastPixels()
    {
        foreach (var width in new[] { 65535, 65536, 1 << 30, Array.MaxLength })
        {
            var image = new LargeImage(new ImageSlot(new(width, 1)), default, isFloat: false, smallLevel: 19);
            var part = new Rect32(width - 16, 0, width, 1);
            Assert.IsTrue(LargeImageDraw.TryCreate(image, s_limits, part, Matrix3x2F64.CreateTranslation(part.Left, 0), ImageFilter.Nearest,
                new(0, 0, 16, 1), new(16, 1), default, out var draw), $"{width}");
            Assert.AreEqual(part, draw.Area);
            Assert.IsTrue(image.TryGetWindow(draw, s_limits, 1, out _, out var window));
            Assert.IsTrue(window.Area.Contains(part));
            Assert.AreEqual(0, draw.Level);
        }
    }

    [TestMethod]
    public void ANarrowPart_StaysAtALevelWithItsPixels()
    {
        // The small copy has the level 3. A part with three rows has a whole pixel of the level 1, and none of the level 2.
        var image = CreateImage(new(23000, 23000), isFloat: false);
        Assert.AreEqual(3, image.SmallLevel);
        var view = new Size32(1920, 1080);
        foreach (var (height, level) in new[] { (3, 1), (1, 0), (8, 3) })
        {
            var result = LargeImageDraw.TryCreate(image, s_limits, new(0, 1000, 10000, 1000 + height), Matrix3x2F64.CreateScale(40), ImageFilter.LinearMipmap, new(0, 0, 1920, 1080), view, default, out var draw);
            Assert.AreEqual(level < image.SmallLevel, result, $"{height}");
            if (result)
            {
                Assert.AreEqual((level, false), (draw.Level, draw.IsReduced), $"{height}");
                Assert.IsTrue(draw.Area is { Top: >= 1000 } area && area.Bottom <= 1000 + height, $"{height}: {draw.Area}");
            }
        }
    }

    // An image is never read here, so it needs no pixels. Its small copy has at most a quarter of the budget.
    private static LargeImage CreateImage(Size32 size, bool isFloat)
    {
        var smallLevel = 0;
        while ((long)(size.Width >> smallLevel) * (size.Height >> smallLevel) * (isFloat ? 8 : 4) * 4 / 3 > Budget / 4)
        {
            smallLevel++;
        }
        return new(new ImageSlot(size), default, isFloat, smallLevel);
    }

    // A view that is full of the image
    private static bool TryCreate(
        LargeImage image, Size32 view, double scale, out LargeImageDraw draw, RectF64? visible = null, ImageFilter filter = ImageFilter.LinearMipmap, ImageWindowLimits? limits = null, double angle = 0, double x = 0)
        => LargeImageDraw.TryCreate(image, limits ?? s_limits, new(0, 0, image.Size.Width, image.Size.Height),
            Matrix3x2F64.CreateRotation(angle, new(view.Width / 2.0, view.Height / 2.0)) * Matrix3x2F64.CreateScale(scale * 1.00001) * Matrix3x2F64.CreateTranslation(x, 0.25),
            filter, visible ?? new(0, 0, view.Width, view.Height), view, default, out draw);

    // What a window needs for the draw, with all of its levels and the least room around it
    private static double GetBytes(LargeImage image, in LargeImageDraw draw)
    {
        // Some pixels are only for the filter, and for the multiples of four. They do not count.
        const int around = 32;
        var size = ImageWindow.GetTextureSize(draw.Area, draw.Level);
        var levels = draw.LevelCount > 1 ? LargeImageDraw.BytesOfLevels : 1;
        return Math.Max(0, size.Width - around) * (double)Math.Max(0, size.Height - around) * image.BytesPerPixel * levels;
    }
}
