using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests.Colors;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Draws the same pictures with the CPU and with the GPU, and compares the pixels.</summary>
[TestClass]
[TestCategory("Part4")]
public sealed class BitmapRendererTests
{
    private const int Width = 320;
    private const int Height = 240;

    // The GPU rounds the coverage of a pixel to a step of 8 bits, as its atlas has it, and the CPU does not: this is half a step. The other half is
    // for what the two compute in another way.
    private const float MaxCoverageError = 1f / 255;

    // What a color can differ by, in steps of 8 bits, if both read the same pixels of an image.
    private const int LargeDifference = 5;

    private static readonly RectF64 s_area = new(0, 0, Width, Height);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void RandomShapes_LookTheSame(BlendSpace blendSpace)
    {
        // Shapes turned and not, over each other, on an opaque ground: besides the coverage, no pixel differs by more than one step of 8 bits. All
        // pictures have the same renderer, because a software driver compiles the shaders for each new one.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        for (var seed = 0; seed < 20; seed++)
        {
            // The ground of every second one is the background.
            var options = new RenderOptions { BlendSpace = blendSpace, Background = seed % 2 == 0 ? null : Color.FromSrgb(200, 150, (byte)(seed * 10)) };
            var (_, largest, message) = Compare(target, renderer, CreatePicture(seed, hasOverlaps: false, hasGround: seed % 2 == 0), options);
            Assert.IsLessThanOrEqualTo(1, largest, $"Picture {seed}: {message}");
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void PicturesWithOverlaps_DifferInFewPixels(BlendSpace blendSpace)
    {
        // The same with paths whose contours overlap. See SingleShapesWithOverlaps_DifferInFewPixels for the reason of the limit.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var count = 0;
        const int pictureCount = 20;
        for (var seed = 0; seed < pictureCount; seed++)
        {
            var (differentCount, largest, message) = Compare(target, renderer, CreatePicture(seed, hasOverlaps: true), new RenderOptions { BlendSpace = blendSpace });
            count += differentCount;
            if (differentCount > 0)
            {
                TestContext.WriteLine($"Picture {seed}: {differentCount} pixels differ by more than 1. The largest: {message}");
            }
        }
        TestContext.WriteLine($"{count} of {pictureCount * Width * Height} pixels");
        Assert.IsLessThanOrEqualTo(pictureCount * Width * Height / 50_000, count);
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void ClipsByRectangles_LookTheSame(BlendSpace blendSpace)
    {
        // They cut pixels between their sides, but need no samples. So nothing can differ by more than one step.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        for (var seed = 0; seed < 20; seed++)
        {
            var (_, largest, message) = Compare(target, renderer, CreatePicture(100 + seed, hasOverlaps: false, ClipsOfAPicture.Rectangles), new RenderOptions { BlendSpace = blendSpace });
            Assert.IsLessThanOrEqualTo(1, largest, $"Picture {seed}: {message}");
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void ClipsByShapes_DifferInFewPixels(BlendSpace blendSpace)
    {
        // Where the edge of a shape and that of its clip go through the same pixel, its samples decide how much is in both. One that is almost on a
        // line can be on the other side of it, as in SingleShapesWithOverlaps_DifferInFewPixels.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var count = 0;
        const int pictureCount = 20;
        for (var seed = 0; seed < pictureCount; seed++)
        {
            var (differentCount, _, message) = Compare(target, renderer, CreatePicture(200 + seed, hasOverlaps: false, ClipsOfAPicture.All), new RenderOptions { BlendSpace = blendSpace });
            count += differentCount;
            if (differentCount > 0)
            {
                TestContext.WriteLine($"Picture {seed}: {differentCount} pixels differ by more than 1. The largest: {message}");
            }
        }
        TestContext.WriteLine($"{count} of {pictureCount * Width * Height} pixels");
        Assert.IsLessThanOrEqualTo(pictureCount * Width * Height / 50_000, count);
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void RandomGradients_LookTheSame(BlendSpace blendSpace)
    {
        // Without hard changes, because a pixel on one can get either color. The bitmap has floats, so that no pattern against bands is added.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        for (var seed = 0; seed < 20; seed++)
        {
            var picture = CreatePicture(300 + seed, hasOverlaps: false, hasGradients: true);
            var (_, largest, message) = Compare(target, renderer, picture, new RenderOptions { BlendSpace = blendSpace }, BitmapFormat.RgbaF16Linear);
            Assert.IsLessThanOrEqualTo(1, largest, $"Picture {seed}: {message}");
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void RandomShadows_LookTheSame(BlendSpace blendSpace)
    {
        // Small and large ones, with corners that are all different.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var random = new RandomNumbers(11);
        for (var i = 0; i < 40; i++)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(s_area, NextColor(random).WithAlpha(1));
            for (var j = 0; j < 6; j++)
            {
                var size = new SizeF64(Math.Exp(random.Next(1, 6)), Math.Exp(random.Next(1, 6)));
                var center = new PointF64(random.Next(0, Width), random.Next(0, Height));
                var rect = RectF64.FromSize(center.X - size.Width / 2, center.Y - size.Height / 2, size.Width, size.Height);
                var shape = j % 3 == 0 ? new RoundedRectF64(rect, 0)
                    : j % 3 == 1 ? new RoundedRectF64(rect, new SizeF64(random.Next(0, size.Width / 2), random.Next(0, size.Height / 2)))
                    : new RoundedRectF64(rect, NextRadius(size), NextRadius(size), NextRadius(size), NextRadius(size));
                var shadow = new Shadow { Color = NextColor(random), Blur = Math.Exp(random.Next(-1, 4.5)), Offset = new(random.Next(-9, 9), random.Next(-9, 9)), Spread = random.Next(-3, 6), IsInner = j % 2 == 1 };
                recorder.DrawShadow(shape, shadow, i % 2 == 0 ? Matrix3x2F64.Identity : Matrix3x2F64.CreateRotation(random.Next(0, 6), center));
            }
            var (_, largest, message) = Compare(target, renderer, recorder.Finish(), new RenderOptions { BlendSpace = blendSpace }, BitmapFormat.RgbaF16Linear);
            Assert.IsLessThanOrEqualTo(1, largest, $"Picture {i}: {message}");
        }

        SizeF64 NextRadius(SizeF64 size) => new(random.Next(0, size.Width / 2), random.Next(0, size.Height / 2));
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear, false)]
    [DataRow(BlendSpace.EncodedSrgb, false)]
    [DataRow(BlendSpace.Linear, true)]
    public void RandomImages_LookTheSame(BlendSpace blendSpace, bool filtersInShader)
    {
        // Each image covers the whole target, so only its colors count and no edge.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer, filtersInShader: filtersInShader);
        var random = new RandomNumbers(8);
        var (count, largeCount) = (0, 0);
        const int pictureCount = 96;
        for (var i = 0; i < pictureCount; i++)
        {
            // Enlarged, reduced, turned, and with their own size.
            var (bitmap, filter, scale) = (ImageRenderingTests.CreateImage(random), (ImageFilter)(i / 2 % 4), i % 8 < 2 ? 1 : Math.Pow(2, random.Next(-3, 3)));
            var center = new PointF64(random.Next(0, Width), random.Next(0, Height));
            var matrix = Matrix3x2F64.CreateScale(scale, scale * random.Next(0.7, 1.4)) * Matrix3x2F64.CreateRotation(i / 8 % 2 * random.Next(0, 6), center);
            var recorder = new PictureRecorder();
            recorder.FillRect(s_area, NextColor(random).WithAlpha(1));
            var paint = new ImagePattern(bitmap) { Transform = matrix, Filter = filter, TileX = (ImageTile)random.NextInt(4), TileY = (ImageTile)random.NextInt(4) };
            if (i % 2 == 0)
            {
                recorder.FillRect(s_area, new Paint(paint).MultiplyOpacity(i % 3 == 0 ? 0.5f : 1));
            }
            else
            {
                // Its middle is in the target, and its shorter side is longer than the diagonal of the target.
                recorder.DrawImage(bitmap, RectF64.FromSize(Width / 2 - 450, Height / 2 - 450, 900, 900), new() { Filter = filter }, Matrix3x2F64.CreateRotation(random.Next(0, 6), new(Width / 2, Height / 2)));
            }

            // An image in Display P3 is compared in its own numbers. Red can be nearly black in sRGB beside a bright green. The error with which a device
            // reads the green is then many steps of the red, although it is nothing in the light.
            var numbers = bitmap.Format == BitmapFormat.Rgba8DisplayP3 ? BitmapFormat.Rgba8DisplayP3 : BitmapFormat.Rgba8Srgb;
            var differences = Compare(target, renderer, recorder.Finish(), new RenderOptions { BlendSpace = blendSpace }, BitmapFormat.RgbaF16Linear, hasEdges: false, numbers);
            count += differences.Count - differences.LargeCount;
            largeCount += differences.LargeCount;
            if (differences.Count > 0)
            {
                TestContext.WriteLine($"Image {i}, {bitmap}, {filter}, {(i % 2 == 0 ? $"pattern {paint.TileX} {paint.TileY}" : "image")}: {differences.Count} pixels differ by more than 1, "
                    + $"{differences.LargeCount} of them by more than {LargeDifference}, and {differences.Largest} at most: {differences.Message}");
            }
        }
        TestContext.WriteLine($"{count} of {pictureCount * Width * Height} pixels differ by 2 to {LargeDifference}, and {largeCount} by more");

        // Large differences: neighbors in these images have nothing in common. A place that is nearly between two pixels, or between two of the 256 steps
        // of a pixel, can be rounded to the other one on the GPU, because it multiplies and adds in another order. That happens to very few pixels.
        Assert.IsLessThanOrEqualTo(20, largeCount);

        // Small ones: a cubic curve makes an error of its pixels larger, most of all in a dark color. The GPU keeps an image with a straight alpha
        // multiplied by it and rounded to 8 bits. And a driver can convert sRGB with a formula that is not exact: the one of Lavapipe is wrong by up to a
        // third of a step. With the new alpha format in the mix, Lavapipe gave 2,094 of 7,372,800 pixels in encoded sRGB,
        // mostly in enlarged images with a straight alpha.
        var divisor = blendSpace == BlendSpace.EncodedSrgb ? 3000 : 4000;
        Assert.IsLessThanOrEqualTo(pictureCount * Width * Height / divisor, count);
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear, SubpixelOrder.None)]
    [DataRow(BlendSpace.Linear, SubpixelOrder.Rgb)]
    [DataRow(BlendSpace.Linear, SubpixelOrder.Bgr)]
    [DataRow(BlendSpace.EncodedSrgb, SubpixelOrder.None)]
    public void RandomTexts_LookTheSame(BlendSpace blendSpace, SubpixelOrder order)
    {
        // Small and large, upright, turned by quarters and by any angle, fitted and not, with and without the correction of their weight.
        using var target = new GpuTarget(Width, Height);
        if (order != SubpixelOrder.None && (GpuTarget.Device.Features & GraphicsFeatures.DualSourceBlend) == 0)
        {
            Assert.Inconclusive("The device cannot blend with two colors.");
        }
        // Without a place for all glyphs, this renderer draws some of them gray.
        using var rented = RendererPool.Rent(out var renderer, minAtlasCapacity: 8 * AtlasStore.DefaultMinCapacity);
        var random = new RandomNumbers(11);
        (string Font, string Text)[] texts = [(TestFonts.NotoSans, "Hamburgefonstiv 0123456789 (@&%)"), (TestFonts.Arabic, "مرحبا بالعالم"), (TestFonts.Japanese, "日本語の文字")];
        const int pictureCount = 24;
        var count = 0;
        for (var i = 0; i < pictureCount; i++)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(s_area, NextColor(random).WithAlpha(1));
            for (var j = 0; j < 12; j++)
            {
                var (font, text) = texts[random.NextInt(texts.Length)];
                var run = GlyphRenderingTests.CreateRun(font, text, random.NextInt(6) == 0 ? random.Next(65, 120) : random.Next(5, 40));
                var turn = random.NextInt(6) switch
                {
                    0 => Matrix3x2F64.CreateRotation(random.Next(-3, 3)),
                    1 => new Matrix3x2F64(0, -1, 1, 0, 0, 0),
                    _ => Matrix3x2F64.Identity,
                };
                var matrix = turn * Matrix3x2F64.CreateTranslation(random.Next(-30, Width - 60), random.Next(0, Height - 20));
                recorder.DrawGlyphs(run, random.NextInt(3) == 0 ? CreateGradient(random) : NextColor(random), matrix);
            }
            var options = new RenderOptions { BlendSpace = blendSpace, SubpixelOrder = order, IsSmallTextFitted = i % 2 == 0, TextWeightCorrection = (i % 3) / 2.0 };
            var (differentCount, largest, message) = Compare(target, renderer, recorder.Finish(), options, BitmapFormat.RgbaF16Linear);
            count += differentCount;
            if (differentCount > 0)
            {
                TestContext.WriteLine($"Picture {i}: {differentCount} pixels differ by more than 1, {largest} at most: {message}");
            }
        }
        TestContext.WriteLine($"{count} of {pictureCount * Width * Height} pixels");
        Assert.IsLessThanOrEqualTo(pictureCount * Width * Height / 50_000, count);
    }

    [TestMethod]
    [DataRow(0)] // Any size
    [DataRow(0.3)]
    [DataRow(1)]
    [DataRow(4)]
    [DataRow(30)]
    [DataRow(200)]
    public void SingleShapes_HaveTheSameCoverage(double size)
    {
        // One shape on nothing, so that each error can be seen. The renderer decides for each cell whether a formula is needed in it, so the
        // shapes begin anywhere.
        CompareCoverage(size, hasOverlaps: false, out _, out var count);
        Assert.AreEqual(0, count);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    [DataRow(30)]
    [DataRow(200)]
    public void SingleShapesWithOverlaps_DifferInFewPixels(double size)
    {
        // Where contours overlap in a pixel, its 16 samples decide. The two renderers round a line to 1/2048 of a pixel at different places: where
        // it leaves a tile, because the tiles of the CPU lie on the grid of the target, and the ones of the GPU begin at the shape, so that they
        // can be kept. And the GPU rounds the place of the shape. So if a line almost goes through a sample, the sample can be on the other side
        // of it. If no other one has its winding number, the pixel may also take its area in place of the samples, or the other way round.
        CompareCoverage(size, hasOverlaps: true, out var edgeCount, out var count);
        TestContext.WriteLine($"{count} of {edgeCount} pixels at edges differ");
        Assert.IsLessThanOrEqualTo(edgeCount / 5000 + 4, count);
    }

    // Draws many shapes, none over another. Without overlaps, all pixels must have the same coverage. Otherwise it counts the ones that differ, by
    // three samples at most: one that is on the other side, and what the area and the samples of a pixel differ by.
    private void CompareCoverage(double size, bool hasOverlaps, out int edgeCount, out int differentCount)
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var bitmap = new WritableBitmap(new(Width, Height), BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear);
        var random = new RandomNumbers(7);
        var largest = 0f;
        (edgeCount, differentCount) = (0, 0);

        // Small shapes have places of their own in the same picture. They reach less than 16 pixels from their center.
        const int columns = 5, rows = 5;
        var areSmall = size is > 0 and <= 4;
        for (var i = 0; i < (areSmall ? 12 : 100); i++)
        {
            var recorder = new PictureRecorder();
            for (var place = 0; place < (areSmall ? columns * rows : 1); place++)
            {
                double x = place % columns * (Width / columns), y = place / columns * (Height / rows);
                AddShape(recorder, random, Colors.White, hasOverlaps, areSmall ? new(x + 16, y + 16, x + Width / columns - 16, y + Height / rows - 16) : s_area, size);
            }
            var picture = recorder.Finish();
            var expected = target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, default));
            using (var writer = bitmap.LockWrite())
            {
                for (var y = 0; y < Height; y++)
                {
                    writer.GetRow(y).Clear();
                }
            }
            new BitmapRenderer().Render(bitmap, picture);
            using var reader = bitmap.LockRead();
            var pixels = MemoryMarshal.Cast<byte, Half>(reader.Pixels);
            for (var pixel = 0; pixel < expected.Length; pixel++)
            {
                float left = expected[pixel].W, right = (float)pixels[pixel * 4 + 3], difference = Math.Abs(left - right);
                edgeCount += left is > 0 and < 1 ? 1 : 0;
                var isDifferent = difference > MaxCoverageError;
                if (isDifferent)
                {
                    var message = $"Picture {i}, pixel {pixel % Width}, {pixel / Width}: {right} instead of {left}";
                    TestContext.WriteLine(message);
                    differentCount++;
                    Assert.IsLessThanOrEqualTo(hasOverlaps ? 3f / TileCoverage.SampleCount : MaxCoverageError, difference, message);
                }
                largest = Math.Max(largest, difference);
            }
        }
        TestContext.WriteLine($"Largest difference: {largest * 255} of 255");
    }

    private enum ClipsOfAPicture
    {
        None,
        Rectangles,
        All,
    }

    private static Picture CreatePicture(int seed, bool hasOverlaps, ClipsOfAPicture clips = ClipsOfAPicture.None, bool hasGradients = false, bool hasGround = true)
    {
        var random = new RandomNumbers(seed);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), NextColor(random).WithAlpha(hasGround ? 1 : 0));
        for (var i = 0; i < 100; i++)
        {
            using var first = AddClip(recorder, random, clips);
            using var second = AddClip(recorder, random, clips);
            AddShape(recorder, random, hasGradients ? CreateGradient(random) : NextColor(random), hasOverlaps && i % 2 == 0, s_area);
        }
        return recorder.Finish();
    }

    // A large clip, which cuts most shapes without hiding all of them.
    private static RecordingScope AddClip(PictureRecorder recorder, RandomNumbers random, ClipsOfAPicture clips)
    {
        if (clips == ClipsOfAPicture.None)
        {
            return default;
        }
        var center = new PointF64(random.Next(60, Width - 60), random.Next(60, Height - 60));
        double halfWidth = random.Next(30, 150), halfHeight = random.Next(30, 120), radius = random.Next(0, 1) * Math.Min(halfWidth, halfHeight);
        var rect = new RectF64(center.X - halfWidth, center.Y - halfHeight, center.X + halfWidth, center.Y + halfHeight);
        var matrix = Matrix3x2F64.CreateRotation(random.Next(0, 6), center);
        var kind = random.NextInt(9);
        if (clips == ClipsOfAPicture.Rectangles || kind < 2)
        {
            return recorder.Clip(rect);
        }
        return kind switch
        {
            2 => recorder.Clip(rect, matrix),
            3 => recorder.Clip(new RoundedRectF64(rect, radius)),
            4 => recorder.Clip(new RoundedRectF64(rect, radius), matrix),
            5 => recorder.ClipOut(new RoundedRectF64(rect.Inflate(-0.5 * Math.Min(halfWidth, halfHeight)), 0.4 * radius), matrix),
            6 => recorder.Clip(new PathBuilder().AddPolygon(rect.TopLeft, rect.TopRight, new(center.X, rect.Bottom)).Build(), matrix),
            7 => recorder.ClipOut(new PathBuilder().MoveTo(rect.TopLeft).QuadraticTo(rect.TopRight, center).LineTo(rect.BottomLeft).Close().Build(), matrix),
            _ => default,
        };
    }

    /// <summary>How two pictures differ: the number of pixels that do by more than one step of 8 bits, and by how many at most.</summary>
    internal readonly record struct Differences(int Count, int Largest, string Message)
    {
        /// <summary>The number of pixels that differ by more than <see cref="LargeDifference"/>.</summary>
        public int LargeCount { get; init; }
    }

    /// <summary>Draws a picture that covers all of a target with both renderers.</summary>
    /// <remarks>
    /// If there are edges, a step of the coverage does not count: in linear light, it is several steps of a dark color. The steps are those of
    /// <paramref name="numbers"/>, which has 8 bits.
    /// </remarks>
    internal static Differences Compare(GpuTarget target, VulkanRenderer renderer, Picture picture, RenderOptions options, BitmapFormat format = BitmapFormat.Rgba8Srgb, bool hasEdges = true,
        BitmapFormat numbers = BitmapFormat.Rgba8Srgb)
    {
        // The GPU gets floats, so that it rounds as late as the CPU. Its colors are not clipped, and here none has to be.
        var colors = target.Draw(commands => renderer.Render(commands, target.Framebuffer, picture, options));
        if (numbers == BitmapFormat.Rgba8DisplayP3)
        {
            foreach (ref var color in colors.AsSpan())
            {
                var (red, green, blue) = ColorReference.ToDisplayP3(color.X, color.Y, color.Z);
                color = new((float)red, (float)green, (float)blue, color.W);
            }
        }
        var expected = Round(0);
        var (lowest, highest) = hasEdges && options.BlendSpace == BlendSpace.Linear ? (Round(-MaxCoverageError), Round(MaxCoverageError)) : (expected, expected);

        var size = new Size32((int)target.Framebuffer.Width, (int)target.Framebuffer.Height);
        var bitmap = picture.ToBitmap(size, options);
        Assert.AreEqual(BitmapAlpha.Opaque, bitmap.Alpha);
        if (format != bitmap.Format)
        {
            var drawn = new WritableBitmap(size, format, BitmapAlpha.Opaque);
            new BitmapRenderer().Render(drawn, picture, options);
            bitmap = drawn.ToBitmap();
        }
        if (numbers != bitmap.Format)
        {
            bitmap = bitmap.ConvertTo(numbers);
        }
        var pixels = MemoryMarshal.Cast<byte, ColorRgba8>(bitmap.Pixels);
        var (count, largeCount, largest, place) = (0, 0, 0, 0);
        for (var i = 0; i < expected.Length; i++)
        {
            var (low, high, right) = (lowest[i], highest[i], pixels[i]);
            var difference = Math.Max(GetDistance(low.R, high.R, right.R), Math.Max(GetDistance(low.G, high.G, right.G), GetDistance(low.B, high.B, right.B)));
            count += difference > 1 ? 1 : 0;
            largeCount += difference > LargeDifference ? 1 : 0;
            if (difference > largest)
            {
                (largest, place) = (difference, i);
            }
        }
        return new(count, largest, $"pixel {place % size.Width}, {place / size.Width} is {pixels[place]} instead of {expected[place]}") { LargeCount = largeCount };

        ColorRgba8[] Round(float change)
        {
            var result = new ColorRgba8[colors.Length];
            Color.ToSrgb([.. colors.Select(color => Color.FromLinear(color + new Vector4(change, change, change, 0)))], result);
            return result;
        }

        static int GetDistance(byte low, byte high, byte value) => Math.Max(Math.Max(low - value, value - high), 0);
    }

    private static Color NextColor(RandomNumbers random)
        => Color.FromSrgb((byte)random.NextInt(256), (byte)random.NextInt(256), (byte)random.NextInt(256), (byte)(random.NextInt(2) == 0 ? 255 : random.NextInt(256)));

    // A gradient in the coordinates of the picture, whose colors change without a jump.
    private static Gradient CreateGradient(RandomNumbers random)
    {
        var stops = new GradientStop[random.NextInt(2) == 0 ? 2 : 3 + random.NextInt(20)];
        for (var i = 0; i < stops.Length; i++)
        {
            stops[i] = new((double)i / (stops.Length - 1), NextColor(random));
        }
        PointF64 start = NextPoint(), end = NextPoint();
        var (interpolation, spread) = ((ColorSpace)random.NextInt(3), random.NextInt(2) == 0 ? GradientSpread.Pad : GradientSpread.Reflect);
        var transform = random.NextInt(2) == 0 ? Matrix3x2F64.Identity : Matrix3x2F64.CreateRotation(random.Next(0, 6), start);
        switch (random.NextInt(3))
        {
            case 0:
                return new LinearGradient(start, end, stops) { Interpolation = interpolation, Spread = spread, Transform = transform };
            case 1:
                // The first circle is in the last one.
                var radius = random.Next(0, 60);
                return new RadialGradient(start, radius, end, radius + (end - start).Length * random.Next(1.1, 2) + 5, stops) { Interpolation = interpolation, Spread = spread, Transform = transform };
            default:
                stops[^1] = new(1, stops[0].Color);
                return new SweepGradient(start, stops) { Interpolation = interpolation, Transform = transform };
        }

        PointF64 NextPoint() => new(random.Next(0, Width), random.Next(0, Height));
    }

    // The center of the shape is in the area.
    private static void AddShape(PictureRecorder recorder, RandomNumbers random, Paint paint, bool hasOverlaps, RectF64 area, double size = 0)
    {
        if (size == 0)
        {
            size = Math.Pow(10, random.Next(-0.5, 2));
        }
        var center = new PointF64(random.Next(area.Left, area.Right), random.Next(area.Top, area.Bottom));
        double halfWidth = size * random.Next(0.3, 1), halfHeight = size * random.Next(0.3, 1), radius = random.Next(0, 1) * Math.Min(halfWidth, halfHeight);
        var rect = new RectF64(center.X - halfWidth, center.Y - halfHeight, center.X + halfWidth, center.Y + halfHeight);
        var corners = radius < 0.6 * Math.Min(halfWidth, halfHeight)
            ? new RoundedRectF64(rect, radius, 0, radius * 0.5, Math.Min(halfWidth, halfHeight))
            : new RoundedRectF64(rect, 0, radius * 2, radius * 0.3, 0); // One of them reaches beyond the middle
        var matrix = random.NextInt(3) switch
        {
            0 => Matrix3x2F64.CreateRotation(random.Next(0, 6), center),
            1 => Matrix3x2F64.CreateTranslation(-center.X, -center.Y) * new Matrix3x2F64(random.Next(0.5, 1.5), random.Next(-0.5, 0.5), random.Next(-0.5, 0.5), random.Next(0.5, 1.5), center.X, center.Y),
            _ => Matrix3x2F64.Identity,
        };
        var stroke = new Stroke(size * random.Next(0.05, 0.5)) { Join = (LineJoin)random.NextInt(3), Cap = (LineCap)random.NextInt(3) };
        if (hasOverlaps)
        {
            switch (random.NextInt(4))
            {
                case 0:
                    recorder.StrokeEllipse(rect, stroke, paint, matrix);
                    break;
                case 1:
                    recorder.StrokeLine(rect.TopLeft, rect.BottomRight, stroke with { Dashes = [size * 0.2, size * 0.1] }, paint, matrix);
                    break;
                case 2:
                    recorder.Fill(new PathBuilder().AddEllipse(rect).AddEllipse(rect.Inflate(-0.2 * Math.Min(halfWidth, halfHeight))).Build(), (FillRule)random.NextInt(2), paint, matrix);
                    break;
                default:
                    var crossed = new PathBuilder().MoveTo(rect.TopLeft).QuadraticTo(rect.TopRight, rect.BottomRight).LineTo(rect.BottomLeft).LineTo(rect.TopRight).Close().Build();
                    recorder.Fill(crossed, (FillRule)random.NextInt(2), paint, matrix);
                    break;
            }
            return;
        }

        switch (random.NextInt(8))
        {
            case 0:
                recorder.FillRect(rect, paint, matrix);
                break;
            case 1:
                recorder.FillRoundedRect(corners, paint, matrix);
                break;
            case 2:
                recorder.FillEllipse(rect, paint, matrix);
                break;
            case 3:
                recorder.StrokeRect(rect, stroke with { Join = LineJoin.Round }, paint, matrix);
                break;
            case 4:
                recorder.StrokeRoundedRect(radius < 0.6 * Math.Min(halfWidth, halfHeight) ? new(rect, radius) : corners, stroke with { Join = LineJoin.Round }, paint, matrix);
                break;
            case 5:
                recorder.StrokeLine(rect.TopLeft, rect.BottomRight, stroke, paint, matrix);
                break;
            case 6:
                // Two curves and a dent
                var leaf = new PathBuilder().MoveTo(rect.TopLeft).QuadraticTo(rect.TopRight, rect.BottomRight).QuadraticTo(rect.Center, rect.TopLeft).Close().Build();
                recorder.Fill(leaf, (FillRule)random.NextInt(2), paint, matrix);
                break;
            default:
                var points = new PointF64[14];
                for (var i = 0; i < points.Length; i++)
                {
                    var (sin, cos) = Math.SinCos(i * Math.Tau / points.Length);
                    points[i] = new(center.X + halfWidth * cos * (1 - 0.6 * (i & 1)), center.Y + halfHeight * sin * (1 - 0.6 * (i & 1)));
                }
                recorder.Fill(new PathBuilder().AddPolygon(points).Build(), (FillRule)random.NextInt(2), paint, matrix);
                break;
        }
    }
}
