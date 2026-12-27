using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests.Colors;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors;

/// <summary>Tests what only the renderer without a GPU does with images. <c>ImageRenderingTests</c> compares the colors of both renderers with exact ones.</summary>
[TestClass]
public sealed class ImageDrawingTests
{
    private const BitmapFormat Rgba = BitmapFormat.Rgba8Srgb;

    private static readonly Size32 s_size = new(200, 150);

    private readonly BitmapRenderer _renderer = new();
    private readonly PictureRecorder _recorder = new();

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, BlendSpace.Linear)]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, BlendSpace.EncodedSrgb)]
    [DataRow(BitmapFormat.Bgra8Srgb, BitmapAlpha.Straight, BlendSpace.Linear)]
    [DataRow(BitmapFormat.Bgra8Srgb, BitmapAlpha.Straight, BlendSpace.EncodedSrgb)]
    [DataRow(BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, BlendSpace.Linear)]
    [DataRow(BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque, BlendSpace.Linear)]
    [DataRow(BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque, BlendSpace.EncodedSrgb)]
    [DataRow(BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, BlendSpace.Linear)]
    [DataRow(BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque, BlendSpace.Linear)]
    [DataRow(BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Straight, BlendSpace.EncodedSrgb)]
    public void AnImageWithItsSize_KeepsItsBytes(BitmapFormat format, BitmapAlpha alpha, BlendSpace blendSpace)
    {
        var bitmap = CreateImage(1, new(150, 97), format, alpha);
        if (alpha == BitmapAlpha.Straight)
        {
            // Nobody can see the color of a transparent pixel, so it is not kept.
            bitmap = Bitmap.Create(bitmap.Size, format, alpha, bitmap, static (pixels, bitmap) =>
            {
                bitmap.Pixels.CopyTo(pixels);
                foreach (ref var pixel in MemoryMarshal.Cast<byte, uint>(pixels))
                {
                    pixel = pixel >> 24 == 0 ? 0 : pixel;
                }
            });
        }
        foreach (var filter in Enum.GetValues<ImageFilter>())
        {
            var target = new byte[bitmap.Pixels.Length];
            _recorder.Clear();
            _recorder.DrawImage(bitmap, new(0, 0, bitmap.Width, bitmap.Height), new() { Filter = filter });
            _renderer.Render(new BitmapSpan(target, bitmap.Size, bitmap.Stride, format, alpha), _recorder, new() { BlendSpace = blendSpace });
            CollectionAssert.AreEqual(bitmap.Pixels.ToArray(), target, $"{filter}");
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void ImageOnWholePixels_HasTheSameBytesAlone(BlendSpace blendSpace)
    {
        // Where an opaque image is alone in a cell, its bytes are copied, or looked up if it has an opacity. Below a shape, all pixels are converted, also
        // below one that changes nothing.
        var formats = Enum.GetValues<BitmapFormat>();
        var random = new RandomNumbers(5);
        foreach (var format in formats)
        {
            // The fourth byte of an opaque image can be anything.
            var image = CreateImage(3, new(170, 131), format, BitmapAlpha.Opaque);
            var imageWithAlpha = CreateImage(3, new(170, 131), format, format.HasAlpha ? BitmapAlpha.Straight : BitmapAlpha.Opaque);
            var slot = new ImageSlot(image.Size);
            slot.SetContent(image, new Rect32(10, 5, 163, 125));
            for (var i = 0; i < 12; i++)
            {
                // Some parts of the image are drawn, so its other pixels are beside them and may not be read. The last ones are not on whole pixels.
                int left = random.NextInt(60), top = random.NextInt(50), width = 60 + random.NextInt(50), height = 40 + random.NextInt(40);
                var (x, y) = (random.NextInt(90) - 20 + (i >= 10 ? 0.25 : 0), random.NextInt(80) - 20);
                var options = new ImageOptions { Source = i % 3 == 0 ? null : RectF64.FromSize(left, top, width, height), Filter = (ImageFilter)(i % 5), Opacity = i % 2 == 0 ? 1 : 0.05f + i * 0.07f };
                ImageSource shown = (i % 4) switch { 1 => slot, 2 => imageWithAlpha, _ => image }; // Only a part of the slot is valid
                _recorder.Clear();
                _recorder.DrawImage(shown, i % 3 == 0 ? RectF64.FromSize(x, y, image.Width, image.Height) : RectF64.FromSize(x, y, width, height), options);
                _recorder.FillRoundedRect(new(new RectF64(150, 20, 190, 60), 12), new ImagePattern(image) { Transform = Matrix3x2F64.CreateTranslation(100, i), TileX = ImageTile.Repeat });
                var picture = _recorder.Finish();
                _recorder.Draw(picture);
                _recorder.FillRect(new(-10, -10, 400, 400), Colors.Black.WithAlpha(1e-30f));
                var pictureBelowAShape = _recorder.Finish();
                foreach (var target in formats)
                {
                    var alpha = target.HasAlpha ? BitmapAlpha.Straight : BitmapAlpha.Opaque;
                    var stride = s_size.Width * target.BytesPerPixel + 8 * (i % 2);
                    var area = i % 4 == 3 ? new PixelArea(new Rect32(5, 9, 183, 121)) : PixelArea.Everything;
                    byte[] actual = Render(picture), expected = Render(pictureBelowAShape);
                    var first = actual.AsSpan().CommonPrefixLength(expected);
                    Assert.AreEqual(expected.Length, first, $"{format} to {target}, image {i}: byte {first % stride} of row {first / stride}");

                    byte[] Render(Picture picture)
                    {
                        var pixels = new byte[stride * s_size.Height];
                        _renderer.Render(new BitmapSpan(pixels, s_size, stride, target, alpha), picture, new() { BlendSpace = blendSpace, Background = i % 3 == 0 ? Colors.White : Colors.CornflowerBlue, Area = area });
                        return pixels;
                    }
                }
            }
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void ImagesThatFadeBesideEachOther_HaveTheirOwnPixels(BlendSpace blendSpace)
    {
        // What was looked up for one image is wrong for the next one with another opacity, and for the same opacity over another color.
        var image = CreateImage(3, new(48, 100), Rgba, BitmapAlpha.Opaque);
        _recorder.Clear();
        _recorder.FillRect(new(0, 0, 96, 128), Colors.CornflowerBlue);
        _recorder.FillRect(new(96, 0, 200, 128), Colors.Orange);
        foreach (var (left, opacity) in ((double, float)[])[(0, 0.3f), (48, 0.6f), (96, 0.6f)])
        {
            _recorder.DrawImage(image, RectF64.FromSize(left, 3, 48, 100), new() { Opacity = opacity });
        }
        var picture = _recorder.Finish();
        _recorder.Draw(picture);
        _recorder.FillRect(new(-10, -10, 400, 400), Colors.Black.WithAlpha(1e-30f));
        byte[] actual = Render(picture), expected = Render(_recorder.Finish());
        Assert.AreEqual(expected.Length, actual.AsSpan().CommonPrefixLength(expected));

        byte[] Render(Picture picture)
        {
            var pixels = new byte[s_size.Width * s_size.Height * 4];
            _renderer.Render(new BitmapSpan(pixels, s_size, s_size.Width * 4, Rgba, BitmapAlpha.Straight), picture, new() { BlendSpace = blendSpace, Background = Colors.White });
            return pixels;
        }
    }

    [TestMethod]
    public void OtherPrimaries_AreConverted()
    {
        // At whole pixels, nothing but the primaries keeps the bytes from being copied.
        BitmapFormat[] formats = [Rgba, BitmapFormat.Bgra8Srgb, BitmapFormat.Rgb10Srgb, BitmapFormat.RgbaF16Linear, BitmapFormat.Rgba8DisplayP3];
        foreach (var format in formats)
        {
            foreach (var targetFormat in formats)
            {
                if (format != BitmapFormat.Rgba8DisplayP3 && targetFormat != BitmapFormat.Rgba8DisplayP3)
                {
                    continue;
                }
                var bitmap = CreateImage(2, new(150, 97), format, BitmapAlpha.Opaque);
                foreach (var blendSpace in Enum.GetValues<BlendSpace>())
                {
                    var target = new WritableBitmap(new(170, 110), targetFormat, BitmapAlpha.Opaque);
                    _recorder.Clear();
                    _recorder.DrawImage(bitmap, RectF64.FromSize(16, 5, 150, 97));
                    _renderer.Render(target, _recorder, new() { BlendSpace = blendSpace });
                    var pixels = target.ToBitmap();

                    // The tolerance is for the curve of the blend space. After the one of Display P3, the primaries change, and the numbers in a row of that matrix are
                    // together at most 1.45.
                    var share = blendSpace == BlendSpace.EncodedDisplayP3 ? 1.45 : 0;
                    for (var y = 0; y < bitmap.Height; y++)
                    {
                        for (var x = 0; x < bitmap.Width; x++)
                        {
                            ColorReference.AssertNearest(ColorReference.Read(bitmap, x, y), pixels, x + 16, y + 5, $"{format} into {targetFormat}, {blendSpace}", tolerance: 0.02, share);
                        }
                    }
                }
            }
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void ScaledImage_HasTheSameBytesInEachWay(BlendSpace blendSpace)
    {
        // An image that is not turned is read row by row. With a turn that is too small to move a pixel, each pixel is read alone. And an opaque image that is
        // alone in a cell needs no numbers between it and the target. Below a shape that changes nothing, it does.
        (BitmapFormat Format, BitmapAlpha Alpha)[] formats =
        [
            (BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), (BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque), (BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), (BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque),
            (BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque), (BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque), (BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque), (BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Straight),
        ];
        var random = new RandomNumbers(6);
        foreach (var (format, alpha) in formats)
        {
            var image = CreateImage(4, new(90, 70), format, alpha);
            if (format == BitmapFormat.RgbaF16Linear)
            {
                // Numbers from -0.5 to 1.5. Most targets cut some of them off.
                Half[] numbers = [.. MemoryMarshal.Cast<byte, Half>(image.Pixels).ToArray().Select(x => (Half)((float)x * 2 - 0.5f))];
                image = new Bitmap(image.Size, format, alpha, MemoryMarshal.AsBytes(numbers.AsSpan()));
            }
            for (var i = 0; i < 15; i++)
            {
                double scaleX = Math.Exp(random.Next(-1.8, 1.2)), scaleY = i % 3 == 0 ? scaleX : Math.Exp(random.Next(-1.8, 1.2));
                double x = random.Next(-10, 30), y = random.Next(-10, 30);
                var rect = i % 2 == 0 ? new RectF64(-5, -5, 300, 300) : new RectF64(10.5, 7.25, 170.75, 131);
                var pictures = new List<Picture>();
                foreach (var turn in (double[])[0, 1e-30])
                {
                    var matrix = new Matrix3x2F64(i % 5 == 4 ? -scaleX : scaleX, turn, turn, i % 5 == 3 ? -scaleY : scaleY, x, y);
                    var pattern = new ImagePattern(image) { Transform = matrix, Filter = (ImageFilter)(i % 5), TileX = (ImageTile)(i % 3), TileY = (ImageTile)(i / 3 % 3) };
                    _recorder.Clear();
                    Fill();
                    pictures.Add(_recorder.Finish());
                    Fill();
                    _recorder.FillRect(new(-10, -10, 400, 400), Colors.Black.WithAlpha(1e-30f));
                    pictures.Add(_recorder.Finish());

                    // A layer with one shape gives it its opacity.
                    void Fill()
                    {
                        using (_recorder.Layer(new() { Opacity = i % 2 == 0 ? 1 : 0.05 + i * 0.06 }))
                        {
                            _recorder.FillRect(rect, pattern);
                        }
                    }
                }
                foreach (var target in Enum.GetValues<BitmapFormat>())
                {
                    var expected = Render(pictures[^1]);
                    for (var way = 0; way < pictures.Count - 1; way++)
                    {
                        var actual = Render(pictures[way]);
                        var first = actual.AsSpan().CommonPrefixLength(expected);
                        Assert.AreEqual(expected.Length, first, $"{format} to {target}, image {i}, way {way}: byte {first % (s_size.Width * target.BytesPerPixel)} of row {first / (s_size.Width * target.BytesPerPixel)}");
                    }

                    byte[] Render(Picture picture)
                    {
                        var pixels = new byte[s_size.Width * s_size.Height * target.BytesPerPixel];
                        var alphaOfTarget = target.HasAlpha ? BitmapAlpha.PremultipliedLinear : BitmapAlpha.Opaque;
                        _renderer.Render(new BitmapSpan(pixels, s_size, s_size.Width * target.BytesPerPixel, target, alphaOfTarget), picture, new() { BlendSpace = blendSpace, Background = i % 3 == 0 ? Colors.White : Colors.CornflowerBlue });
                        return pixels;
                    }
                }
            }
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void ATint_KeepsOnlyTheAlpha(BlendSpace blendSpace)
    {
        // The same as the color through a mask with the alpha of the image, which is a white image with this alpha here.
        var image = CreateImage(11, new(90, 60), Rgba, BitmapAlpha.Straight);
        var white = Bitmap.Create(image.Size, Rgba, BitmapAlpha.Straight, image, static (pixels, image) =>
        {
            image.Pixels.CopyTo(pixels);
            foreach (ref var pixel in MemoryMarshal.Cast<byte, uint>(pixels))
            {
                pixel |= 0xFFFFFF;
            }
        });
        var color = Color.FromSrgb(200, 40, 90).WithAlpha(0.6f);
        foreach (var filter in Enum.GetValues<ImageFilter>())
        {
            foreach (var matrix in (Matrix3x2F64[])[Matrix3x2F64.Identity, Matrix3x2F64.CreateScale(1.7, 0.4), Matrix3x2F64.CreateRotation(0.4)])
            {
                var expected = Draw(white, tint: null);
                var actual = Draw(image, color);
                for (var i = 0; i < expected.Length; i++)
                {
                    // The alpha is mixed as it is, and all light is the one of the color.
                    var exact = color.ToLinear() * new System.Numerics.Vector4(new System.Numerics.Vector3(expected[i].W), expected[i].W);
                    Assert.AreEqual(exact.W, actual[i].W, 0.001f, $"{filter}, {matrix}, pixel {i}");
                    Assert.AreEqual(0.6f * expected[i].W, actual[i].W, 0.001f);
                    Assert.IsTrue(actual[i].W == 0 || Math.Abs(color.ToLinear().X - actual[i].X / actual[i].W) < 0.01f || actual[i].W < 0.05f, $"{filter}, {matrix}, pixel {i}: {actual[i]}");
                }

                System.Numerics.Vector4[] Draw(Bitmap image, Color? tint)
                {
                    var pixels = new byte[s_size.Width * s_size.Height * 8];
                    _recorder.Clear();
                    _recorder.DrawImage(image, new(10, 10, 100, 70), new() { Filter = filter, TintColor = tint }, matrix);
                    _renderer.Render(new BitmapSpan(pixels, s_size, s_size.Width * 8, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear), _recorder, new() { BlendSpace = blendSpace });
                    return [.. MemoryMarshal.Cast<byte, Half>(pixels).ToArray().Chunk(4).Select(x => new System.Numerics.Vector4((float)x[0], (float)x[1], (float)x[2], (float)x[3]))];
                }
            }
        }
    }

    [TestMethod]
    public void PixelatedImage_HasSharpSquares()
    {
        // At 3 times its size, each pixel is a square of 3 × 3. At 2.5 times, it is 5 pixels for two, and the one between them has both.
        var image = new Bitmap(new(4, 1), Rgba, BitmapAlpha.Opaque, MemoryMarshal.AsBytes((uint[])[0xFF000000, 0xFFFFFFFF, 0xFF000000, 0xFFFFFFFF]));
        _recorder.Clear();
        _recorder.DrawImage(image, new(0, 0, 12, 3), new() { Filter = ImageFilter.Pixelated });
        _recorder.DrawImage(image, new(0, 10, 10, 20), new() { Filter = ImageFilter.Pixelated });
        var pixels = MemoryMarshal.Cast<byte, uint>(Render(_recorder).AsSpan());
        for (var x = 0; x < 12; x++)
        {
            Assert.AreEqual(x / 3 % 2 == 0 ? 0xFF000000 : 0xFFFFFFFF, pixels[s_size.Width + x], $"{x}");
        }
        var row = pixels.Slice(s_size.Width * 15, 10);
        for (var x = 0; x < 10; x++)
        {
            if (x % 5 != 2)
            {
                Assert.AreEqual((int)(x / 2.5) % 2 == 0 ? 0xFF000000 : 0xFFFFFFFF, row[x], $"{x}");
            }
            else
            {
                Assert.IsTrue(row[x] is > 0xFF000000 and < 0xFFFFFFFF, $"{x}: {row[x]:X}");
            }
        }
    }

    [TestMethod]
    [DataRow(0.8, 0.9, 0xFF0000FF)]
    [DataRow(0.6, 1.1, 0xFF0000FF)]
    [DataRow(0.9, 1.3, 0xFFFF0000)]
    [DataRow(1.1, 1.2, 0xFFFF0000)]
    public void AVeryNarrowTile_IsThePixelItCoversMost(double left, double right, uint expected)
    {
        var image = new Bitmap(new(2, 1), Rgba, BitmapAlpha.Opaque, MemoryMarshal.AsBytes((uint[])[0xFF0000FF, 0xFFFF0000]));
        _recorder.Clear();
        _recorder.FillRect(new(0, 0, 20, 20), new ImagePattern(image) { Source = new RectF64(left, 0, right, 1), TileX = ImageTile.Repeat, TileY = ImageTile.Repeat });
        var pixels = MemoryMarshal.Cast<byte, uint>(Render(_recorder).AsSpan());
        for (var x = 0; x < 20; x++)
        {
            Assert.AreEqual(expected, pixels[s_size.Width * 5 + x], $"{x}");
        }
    }

    [TestMethod]
    public void OpaqueImage_HidesWhatIsBelow()
    {
        // The fourth byte of somebody else means nothing. All pixels are opaque then, also if some are mixed.
        var pixels = new byte[40 * 40 * 4];
        var image = new Bitmap(new(40, 40), Rgba, BitmapAlpha.Opaque, pixels);
        foreach (var filter in Enum.GetValues<ImageFilter>())
        {
            _recorder.Clear();
            _recorder.FillEllipse(new(0, 0, 200, 150), Colors.White);
            _recorder.DrawImage(image, new(-3.5, -2.5, 210, 170), new() { Filter = filter });
            var frame = new CellFrame(CellLimits.Default);
            var view = new Rect32(Point32.Zero, s_size);
            Assert.IsTrue(frame.TryBuildCells(_recorder.Content, Matrix3x2F64.Identity, view, view, isEncoded: false, isClipped: true, ditheredBits: 8, default, isLimited: false));
            Assert.AreEqual(1, frame.Items.Count);
            Assert.AreEqual(1, frame.Images.Length);
            Assert.IsTrue(MemoryMarshal.Cast<byte, uint>(Render(_recorder).AsSpan()).IndexOfAnyExcept(0xFF000000) < 0, $"{filter}");
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public void ColorsLargerThanTheirAlpha_AreNotClippedAsNumbersOfSrgb(int size)
    {
        // Light that is added to what is below, such as a glow. Its neighbors have less than their alpha, or no alpha at all.
        var random = new Random(9);
        var bitmap = Bitmap.Create(new(size, size), Rgba, BitmapAlpha.PremultipliedLinear, random, static (pixels, random) => random.NextBytes(pixels));
        var source = bitmap.Pixels.ToArray();
        (source[0], source[1], source[2], source[3]) = (200, 20, 230, 100);
        if (size > 1)
        {
            source[^1] = 0;
        }
        bitmap = new Bitmap(bitmap.Size, Rgba, BitmapAlpha.PremultipliedLinear, source);
        var target = new byte[size * size * 16];
        _recorder.DrawImage(bitmap, new(0, 0, size * 2, size * 2), new() { Filter = ImageFilter.Nearest });
        _renderer.Render(new BitmapSpan(target, new(size * 2, size * 2), size * 8, Rgba, BitmapAlpha.Opaque), _recorder, new() { Background = Colors.Black, BlendSpace = BlendSpace.EncodedSrgb });
        for (var i = 0; i < target.Length; i++)
        {
            if (i % 4 == 3)
            {
                continue;
            }
            var from = i / (size * 8) / 2 * size * 4 + i / 4 % (size * 2) / 2 * 4;
            var (light, alpha) = (ColorReference.Decode(source[from + i % 4] / 255.0), source[from + 3] / 255.0);
            var expected = alpha == 0 ? 0 : 255 * Math.Min(1, ColorReference.Encode(light / alpha) * alpha);
            Assert.AreEqual(expected, target[i], 0.51, $"{i}");
        }
    }

    [TestMethod]
    public void LightWithoutAnAlpha_IsAdded()
    {
        // Such a pixel hides nothing. It is no pixel that nothing has touched.
        var light = new Bitmap(new(1, 1), Rgba, BitmapAlpha.PremultipliedLinear, new byte[] { 188, 0, 0, 0 });
        _recorder.DrawImage(light, new(0, 0, 1, 1));
        foreach (var alpha in Enum.GetValues<BitmapAlpha>())
        {
            var pixels = new byte[] { 0, 99, 0, 255 };
            _renderer.Render(new BitmapSpan(pixels, new(1, 1), 4, Rgba, alpha), _recorder, default);
            CollectionAssert.AreEqual(new byte[] { 188, 99, 0, 255 }, pixels, $"{alpha}");
        }

        // Only such a target can keep it without anything below it.
        var target = new byte[4];
        _renderer.Render(new BitmapSpan(target, new(1, 1), 4, Rgba, BitmapAlpha.PremultipliedLinear), _recorder, default);
        CollectionAssert.AreEqual(new byte[] { 188, 0, 0, 0 }, target);
    }

    [TestMethod]
    public void LittleMemory_GivesTheSamePixels()
    {
        // The last limit has a place for all commands, but not for the ten paints of each image in nine parts.
        var random = new RandomNumbers(4);
        var live = new WritableBitmap(new(90, 70), Rgba, BitmapAlpha.Straight);
        Write(live, 1, new(0, 0, 90, 70));
        DrawRandomImages(random, _recorder, 300, live);
        var expected = Render(_recorder);
        foreach (var limits in new[]
        {
            CellLimits.Default with { Items = 150 }, CellLimits.Default with { Edges = 100 }, CellLimits.Default with { RowItems = 500 }, CellLimits.Default with { Entries = 100 },
            CellLimits.Default with { Items = 310 },
        })
        {
            var view = new Rect32(Point32.Zero, s_size);
            var shared = new CellShared(limits);
            shared.Begin(_recorder.Content, view, view, default);
            var frame = new CellFrame(limits, shared);
            Assert.AreEqual(limits.Entries == 100, frame.TryBuildCells(_recorder.Content, Matrix3x2F64.Identity, view, view, isEncoded: false, isClipped: true, ditheredBits: 8, default, isLimited: false), $"{limits}");
            CollectionAssert.AreEqual(expected, Render(_recorder, renderer: new(limits with { Divisions = int.MaxValue })), $"{limits}");
        }
    }

    [TestMethod]
    public void ManyThreads_ShareTheLevelsOfABitmap()
    {
        for (var i = 0; i < 20; i++)
        {
            var bitmap = CreateImage(i, new(333, 250), Rgba, BitmapAlpha.Straight);
            var recorder = new PictureRecorder();
            for (var scale = 1; scale <= 64; scale *= 2)
            {
                recorder.DrawImage(bitmap, RectF64.FromSize(scale, scale, 270.0 / scale, 190.0 / scale));
            }
            var picture = recorder.Finish();
            var results = new (Bitmap Bitmap, object? Levels)[4];
            Parallel.For(0, results.Length, index => results[index] = (picture.ToBitmap(s_size.Width, s_size.Height), bitmap.Levels));
            foreach (var result in results)
            {
                Assert.IsTrue(result.Bitmap.Pixels.SequenceEqual(results[0].Bitmap.Pixels));
                Assert.AreSame(results[0].Levels, result.Levels);
            }
        }
    }

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque)]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight)]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded)]
    [DataRow(BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque)]
    public void APreview_DoesNotMakeTheLargerLevels(BitmapFormat format, BitmapAlpha alpha)
    {
        // Odd edges: the last square of a level can have fewer rows or columns.
        var bitmap = CreateImage(37, new(49153, 19), format, alpha);
        _recorder.DrawImage(bitmap, new(0, 0, bitmap.Width / 8.0, bitmap.Height / 8.0));
        _renderer.MaxThreads = 1;
        var first = Render(_recorder);
        var levels = bitmap.Levels;
        Assert.IsNull(levels.GetLevel(1).Bytes);
        var area = new Rect32(Point32.Zero, bitmap.Size);
        var expected = new byte[ImageReducer.GetLength(format, area, 2, 1)];
        new ImageReducer().Reduce(bitmap.Pixels, bitmap.Size, format, alpha, area, 2, 1, 3, expected);
        Assert.IsTrue(expected.AsSpan().SequenceEqual(levels.GetLevel(2).Bytes));
        Assert.IsNotNull(levels.GetLevel(3).Bytes);

        // A later zoom can fill a hole without changing the preview.
        var zoom = new PictureRecorder();
        zoom.DrawImage(bitmap, new(0, 0, bitmap.Width / 2.0, bitmap.Height / 2.0));
        Render(zoom);
        Assert.IsNotNull(levels.GetLevel(1).Bytes);
        CollectionAssert.AreEqual(first, Render(_recorder));
    }

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque)]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight)]
    [DataRow(BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded)]
    [DataRow(BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque)]
    [DataRow(BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear)]
    public void LargeLevels_HaveTheSameBytesTogetherOrInEitherOrder(BitmapFormat format, BitmapAlpha alpha)
    {
        var bitmap = CreateImage(39, new(49153, 19), format, alpha);
        var area = new Rect32(Point32.Zero, bitmap.Size);
        var bytes = new byte[ImageReducer.GetLength(format, area, 1, 2)];
        // The GPU uploads the two levels one after the other from the same buffer.
        new ImageReducer().Reduce(bitmap.Pixels, bitmap.Size, format, alpha, area, 1, 2, 3, bytes);
        var first = (int)ImageReducer.GetLength(format, area, 1, 1);
        var original = new ImagePixels(bitmap.Pixels.ToArray(), bitmap.Size, format, alpha);
        foreach (var helpers in new[] { 0, 3 })
        {
            var reducer = new ImageReducer(costPerHelper: 1) { MaxHelpers = helpers };
            foreach (var order in new[] { 0, 1, 2 })
            {
                var levels = new ImagePyramid(original, isLive: false);
                Assert.AreEqual(2, levels.PartialLevels);
                var gainMaps = new GainMapRows();
                if (order != 0)
                {
                    levels.Prepare(order, false, reducer, gainMaps);
                }
                levels.Prepare(1, true, reducer, gainMaps);
                Assert.IsTrue(bytes.AsSpan(0, first).SequenceEqual(levels.GetLevel(1).Bytes));
                Assert.IsTrue(bytes.AsSpan(first).SequenceEqual(levels.GetLevel(2).Bytes));
            }
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public void LargeLevels_AreSharedBetweenThreadsAndRenewedAfterAWrite(int threads)
    {
        _renderer.MaxThreads = threads;
        var bitmap = CreateImage(38, new(49156, 20), Rgba, BitmapAlpha.Opaque);
        _recorder.DrawImage(bitmap, new(0, 0, bitmap.Width / 4.0, bitmap.Height / 4.0));
        var picture = _recorder.Finish();
        var results = new Bitmap[4];
        Parallel.For(0, results.Length, i => results[i] = picture.ToBitmap(200, 5));
        Assert.IsNull(bitmap.Levels.GetLevel(1).Bytes);
        foreach (var result in results)
        {
            Assert.IsTrue(results[0].Pixels.SequenceEqual(result.Pixels));
        }
        var live = new WritableBitmap(bitmap);
        var target = new WritableBitmap(new(200, 5), Rgba, BitmapAlpha.PremultipliedLinear);
        _recorder.DrawImage(live, new(0, 0, live.Width / 4.0, live.Height / 4.0));
        var value = (byte)0;
        Update();
        Assert.AreEqual(0, target.ToBitmap().Pixels[0]);
        value = 255;
        Assert.AreEqual(0, AllocatedBytes.Count(Update, Update));
        Assert.AreEqual(255, target.ToBitmap().Pixels[0]);
        var before = target.ToBitmap();
        _renderer.Trim();
        _renderer.Render(target, _recorder);
        Assert.IsTrue(before.Pixels.SequenceEqual(target.ToBitmap().Pixels));

        void Update()
        {
            using (var write = live.LockWrite(new(0, 0, 4, 4)))
            {
                for (var y = 0; y < 4; y++)
                {
                    write.GetRow(y).Fill(value);
                }
            }
            _renderer.Render(target, _recorder);
        }
    }

    [TestMethod]
    public void AValidPairOutsideTheSource_LeavesTheSlotEmpty()
    {
        var bitmap = Bitmap.Create(new(65537, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            pixels.Clear();
            pixels[2..4].Fill(255);
        });
        var slot = new ImageSlot(bitmap.Size);
        slot.SetContent(bitmap, new(1, 0, 4, 1));
        var target = new byte[4];
        _recorder.DrawImage(slot, new(0, 0, 1, 1), new ImageOptions { Source = new(1.25, 0, 1.75, 1), Filter = ImageFilter.Nearest });
        var result = _renderer.Render(new BitmapSpan(target, new(1, 1), 4, Rgba, BitmapAlpha.Straight), _recorder, default);
        Assert.AreEqual(0, target[3]);
        Assert.AreEqual(RenderLimitKinds.ImageSize, result.OmittedBy);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APattern_RepeatsOnlyInItsOwnDirection(bool turn)
    {
        var size = turn ? new Size32(3, 16385) : new Size32(16385, 3);
        var image = Bitmap.Create(size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, turn, static (pixels, vertical) =>
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = (vertical ? i % 3 : i / 16385) == 2 ? (byte)255 : (byte)0;
            }
        });
        Assert.AreEqual(Draw(ImageTile.Clamp), Draw(ImageTile.Repeat));

        byte Draw(ImageTile tile)
        {
            var scale = 1 / Math.Sqrt(8);
            var pattern = new ImagePattern(image)
            {
                Filter = ImageFilter.LinearMipmap,
                TileX = turn ? ImageTile.Clamp : tile,
                TileY = turn ? tile : ImageTile.Clamp,
                Transform = Matrix3x2F64.CreateScale(turn ? 1 : scale, turn ? scale : 1),
            };
            _recorder.Clear();
            _recorder.FillRect(new(0, 0, 8, 8), pattern);
            return _recorder.ToBitmap(8, 8).Pixels[4 * (turn ? 4 * 8 + 1 : 8 + 4)];
        }
    }

    [TestMethod]
    public void ALargeGrayBitmap_KeepsTheOriginalWhenItsHalfWouldOverflow()
    {
        // Only the dimensions matter. No need for a two gigabyte array.
        var size = new Size32(65535, 32768);
        Assert.IsGreaterThan((long)Array.MaxLength, ImageReducer.GetLength(BitmapFormat.Gray8Srgb, new(Point32.Zero, size), 1, 1));
        var levels = new ImagePyramid(new([], size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque), isLive: false);
        Assert.AreEqual(size, levels.Size);
        Assert.AreEqual(0, levels.Reduction);
    }

    [TestMethod]
    public void APattern_StillRepeatsAfterTheOriginalWidth()
    {
        const int width = 65537;
        var image = Bitmap.Create(new(width, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            pixels.Clear();
            pixels[..8].Fill(255);
        });
        var pattern = new ImagePattern(image)
        {
            Filter = ImageFilter.Nearest,
            TileX = ImageTile.Repeat,
            Transform = Matrix3x2F64.CreateTranslation(-width, 0),
        };
        _recorder.FillRect(new(0, 0, 1, 1), pattern);
        Assert.AreEqual(255, _recorder.ToBitmap(1, 1).Pixels[0]);
    }

    [TestMethod]
    public void ALongGrayLine_KeepsOneBytePerPixelUntilItFits()
    {
        // At the array limit, even half a line would not fit in four bytes per pixel.
        foreach (var size in new[] { new Size32(1, 131072), new Size32(131072, 1) })
        {
            var pixels = new byte[size.Width * size.Height];
            pixels.AsSpan().Fill(255);
            var first = ImageShrinker.Halve(pixels, size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
            Assert.AreEqual(BitmapFormat.Gray8Srgb, first.Format);
            Assert.AreEqual(pixels.Length / 2, first.Bytes.Length);
            Assert.IsFalse(first.Bytes.AsSpan().ContainsAnyExcept((byte)255));
            var levels = new ImagePyramid(new(pixels, size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque), isLive: false);
            levels.Prepare(0, false, new(), new());
            Assert.AreEqual(Rgba, levels.GetLevel(0).Format);
            Assert.IsFalse(levels.GetLevel(0).Bytes.AsSpan().ContainsAnyExcept((byte)255));
        }
    }

    [TestMethod]
    public void Levels_AreHalvesOfEachOther()
    {
        foreach (var (size, isLive) in new[] { (new Size32(100, 37), false), (new(100, 37), true), (new(300, 1), false), (new(1, 1), false), (new(3, 2), false), (new(3, 2), true), (new(16384, 3), false), (new(16383, 19), true) })
        {
            var bitmap = CreateImage(1, size, Rgba, BitmapAlpha.Straight);
            var levels = new ImagePyramid(new(bitmap.Pixels.ToArray(), size, Rgba, BitmapAlpha.Straight), isLive);
            var last = Math.ILogB(Math.Max(size.Width, size.Height));
            Assert.AreEqual(size, levels.Size);

            // The ones that share a texture on a GPU end earlier.
            Assert.AreEqual(isLive || size.Width > 256 ? last + 1 : Math.Max(1, last - 1), levels.LevelCount, $"{size}, {isLive}");
            levels.Prepare(levels.LevelCount - 1, false, new(), new());
            var expected = new ImagePixels(bitmap.Pixels.ToArray(), size, Rgba, BitmapAlpha.Straight);
            for (var level = 1; level < levels.LevelCount; level++)
            {
                var newSize = new Size32(Math.Max(1, size.Width >> level), Math.Max(1, size.Height >> level));
                ref readonly var pixels = ref levels.GetLevel(level);
                Assert.AreEqual(newSize, pixels.Size);
                expected = ImageShrinker.Halve(expected.Bytes, expected.Size, expected.Format, expected.Alpha);
                for (var y = 0; y < newSize.Height; y++)
                {
                    Assert.IsTrue(expected.GetRow(y).SequenceEqual(pixels.GetRow(y)), $"{size}, level {level}, row {y}");
                }
            }
        }
    }

    [TestMethod]
    public void Halve_GivesTheMeanOfWhatAPixelCovers()
    {
        // A row is made in parts of 512 new pixels.
        var random = new Random(3);
        foreach (var width in new[] { 1, 2, 3, 100, 1023, 1024, 1025, 1026, 1027, 2047, 2049, 3000 })
        {
            foreach (var height in new[] { 1, 2, 3, 6 })
            {
                var size = new Size32(width, height);
                var numbers = new Half[4 * width * height];
                foreach (ref var number in numbers.AsSpan())
                {
                    number = (Half)random.NextDouble();
                }
                var result = ImageShrinker.Halve(MemoryMarshal.AsBytes(numbers.AsSpan()), size, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear);
                Assert.AreEqual(new(Math.Max(1, width / 2), Math.Max(1, height / 2)), result.Size);
                for (var y = 0; y < result.Size.Height; y++)
                {
                    var row = MemoryMarshal.Cast<byte, Half>(result.GetRow(y));
                    for (var i = 0; i < row.Length; i++)
                    {
                        var expected = 0.0;
                        foreach (var (oldY, shareOfRow) in GetShares(y, height, result.Size.Height))
                        {
                            foreach (var (oldX, share) in GetShares(i / 4, width, result.Size.Width))
                            {
                                expected += shareOfRow * share * (double)numbers[(oldY * width + oldX) * 4 + i % 4];
                            }
                        }
                        Assert.AreEqual(expected, (double)row[i], 0.0005, $"{size}, pixel {i / 4}, {y}");
                    }
                }
            }
        }

        // The old pixels that a new one covers, and how much of it each of them is.
        static IEnumerable<(int Index, double Share)> GetShares(int index, int oldCount, int newCount)
        {
            var length = (double)oldCount / newCount;
            var (start, end) = (index * length, (index + 1) * length);
            for (var i = (int)start; i < Math.Min(oldCount, end); i++)
            {
                yield return (i, Math.Max(0, Math.Min(i + 1, end) - Math.Max(i, start)) / length);
            }
        }
    }

    [TestMethod]
    public void AVeryWideImage_IsDrawnSmaller()
    {
        // No renderer has places for so many pixels in a row, so all of them begin with a smaller level.
        var bitmap = Bitmap.Create(new(140_000, 2), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, 0, static (pixels, _) =>
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = (byte)(i % 140_000 < 70_000 ? 40 : 200);
            }
        });
        Assert.AreEqual(new(35_000, 1), bitmap.Levels.Size);
        _recorder.DrawImage(bitmap, new(0, 0, 200, 150));
        _recorder.DrawImage(bitmap, new(0, 100, 200, 150), new() { Source = new(69_900, 0, 70_100, 2), Filter = ImageFilter.Nearest });
        var pixels = MemoryMarshal.Cast<byte, ColorRgba8>(Render(_recorder).AsSpan());
        foreach (var y in new[] { 0, 99, 100, 149 })
        {
            Assert.AreEqual(new ColorRgba8(40, 40, 40), pixels[y * 200]);
            Assert.AreEqual(new ColorRgba8(40, 40, 40), pixels[y * 200 + 95]);
            Assert.AreEqual(new ColorRgba8(200, 200, 200), pixels[y * 200 + 104]);
            Assert.AreEqual(new ColorRgba8(200, 200, 200), pixels[y * 200 + 199]);
        }
    }

    [TestMethod]
    public void LiveImage_HasItsPixelsInEachFrame()
    {
        // Also reduced, so that its smaller levels change with it.
        var live = new WritableBitmap(new(230, 170), BitmapFormat.Bgra8Srgb, BitmapAlpha.Straight);
        var random = new RandomNumbers(2);
        for (var frame = 0; frame < 30; frame++)
        {
            if (frame % 3 != 2)
            {
                Write(live, frame, frame == 0 ? new(0, 0, 230, 170) : Rect32.FromSize(random.NextInt(200), random.NextInt(150), 1 + random.NextInt(30), 1 + random.NextInt(20)));
            }
            var actual = Render(Record(live));
            CollectionAssert.AreEqual(Render(Record(CreateLiveCopy(live)), renderer: new()), actual, $"Frame {frame}");
        }

        static PictureRecorder Record(ImageSource image)
        {
            var inner = new PictureRecorder();
            inner.DrawImage(image, new(0, 0, 60, 50));
            inner.FillEllipse(new(60, 0, 120, 50), new ImagePattern(image) { TileX = ImageTile.Repeat, Transform = Matrix3x2F64.CreateScale(0.1) });
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, new(0, 0, 200, 150));
            recorder.Draw(inner.Finish(), Matrix3x2F64.CreateTranslation(20, 70));
            return recorder;
        }
    }

    [TestMethod]
    public void AnImage_CanBeDrawnIntoItself()
    {
        var target = new WritableBitmap(s_size, Rgba, BitmapAlpha.Straight);
        Write(target, 1, new(0, 0, 200, 150));
        var before = target.ToBitmap();
        _recorder.DrawImage(target, new(10, 20, 150, 130));
        _recorder.DrawImage(target, new(100, 100, 200, 150), new() { Opacity = 0.5f });
        _renderer.Render(target, _recorder, default);

        var expected = new WritableBitmap(s_size, Rgba, BitmapAlpha.Straight);
        Write(expected, 1, new(0, 0, 200, 150));
        var copy = CreateLiveCopy(before);
        _recorder.Clear();
        _recorder.DrawImage(copy, new(10, 20, 150, 130));
        _recorder.DrawImage(copy, new(100, 100, 200, 150), new() { Opacity = 0.5f });
        _renderer.Render(expected, _recorder, default);
        CollectionAssert.AreEqual(expected.ToBitmap().Pixels.ToArray(), target.ToBitmap().Pixels.ToArray());
        CollectionAssert.AreNotEqual(before.Pixels.ToArray(), target.ToBitmap().Pixels.ToArray());
    }

    [TestMethod]
    public void TwoThreads_CanDrawTwoImagesIntoEachOther()
    {
        var (first, second) = (new WritableBitmap(s_size, Rgba, BitmapAlpha.Opaque), new WritableBitmap(s_size, Rgba, BitmapAlpha.Opaque));
        var tasks = new[] { Start(first, second), Start(second, first) };
        Assert.IsTrue(Task.WaitAll(tasks, TimeSpan.FromMinutes(2)));

        static Task Start(WritableBitmap image, WritableBitmap target) => Task.Factory.StartNew(() =>
        {
            var renderer = new BitmapRenderer();
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, new(5, 5, 100, 100));
            var picture = recorder.Finish();
            for (var i = 0; i < 200; i++)
            {
                renderer.Render(target, picture);
            }
        }, TaskCreationOptions.LongRunning);
    }

    [TestMethod]
    public void AnImageThatThisThreadWrites_IsRefused()
    {
        var live = new WritableBitmap(new(8, 8), Rgba, BitmapAlpha.Opaque);
        _recorder.FillRect(new(0, 0, 200, 150), Colors.White);
        _recorder.DrawImage(live, new(0, 0, 20, 20));
        var pixels = new byte[200 * 150 * 4];
        using (live.LockWrite())
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => _renderer.Render(new BitmapSpan(pixels, s_size, 800, Rgba, BitmapAlpha.Straight), _recorder, default));
        }
        Assert.IsFalse(pixels.AsSpan().ContainsAnyExcept((byte)0));
        _renderer.Render(new BitmapSpan(pixels, s_size, 800, Rgba, BitmapAlpha.Straight), _recorder, default);
        Assert.IsTrue(pixels.AsSpan().ContainsAnyExcept((byte)0));
    }

    [TestMethod]
    public void ImageOfAGpu_IsDrawnWithItsFallback()
    {
        var fallback = CreateImage(1, new(60, 60), Rgba, BitmapAlpha.Straight);
        var image = new GpuOnlyImage(new(30, 20), fallback);
        foreach (var filter in Enum.GetValues<ImageFilter>())
        {
            var (first, second) = (new PictureRecorder(), new PictureRecorder());
            first.DrawImage(image, new(10, 10, 100, 100), new() { Filter = filter });
            second.DrawImage(fallback, new(10, 10, 100, 100), new() { Filter = filter });
            first.DrawImage(image, new(110, 10, 140, 40), new() { Filter = filter, Source = new(10, 5, 25, 15) });
            second.DrawImage(fallback, new(110, 10, 140, 40), new() { Filter = filter, Source = new(20, 15, 50, 45) });
            first.FillEllipse(new(10, 110, 190, 140), new ImagePattern(image) { Filter = filter, TileX = ImageTile.Mirror, TileY = ImageTile.None, Transform = Matrix3x2F64.CreateTranslation(3, 113) });
            second.FillEllipse(new(10, 110, 190, 140), new ImagePattern(fallback)
            {
                Filter = filter, TileX = ImageTile.Mirror, TileY = ImageTile.None, Transform = Matrix3x2F64.CreateScale(0.5, 1.0 / 3) * Matrix3x2F64.CreateTranslation(3, 113),
            });
            CollectionAssert.AreEqual(Render(second), Render(first), $"{filter}");
        }
    }

    [TestMethod]
    public void WithoutAFallback_NothingIsDrawn()
    {
        var image = new GpuOnlyImage(new(30, 20), null);
        var rect = new RectF64(2, 2, 150, 100);
        Check("Image", recorder => recorder.DrawImage(image, rect));
        Check("Pattern", recorder => recorder.FillEllipse(rect, new ImagePattern(image)));
        Check("Outside", recorder => recorder.DrawImage(image, new(-100, -100, -10, -10)));
        Check("Hidden", recorder =>
        {
            recorder.DrawImage(image, rect);
            recorder.FillRect(new(0, 0, 200, 150), Colors.Black);
        });
        Check("Picture", recorder =>
        {
            var inner = new PictureRecorder();
            inner.FillRect(rect, new ImagePattern(image));
            recorder.Draw(inner.Finish());
        });
        Check("Layer", recorder =>
        {
            using (recorder.Layer(0.5f))
            {
                recorder.FillRect(rect, Colors.White);
                recorder.DrawImage(image, rect);
            }
        });

        void Check(string name, Action<PictureRecorder> draw)
        {
            _recorder.Clear();
            _recorder.FillRect(rect, Colors.White);
            draw(_recorder);
            var pixels = new byte[200 * 150 * 4];
            Assert.ThrowsExactly<NotSupportedException>(() => new BitmapRenderer(CellLimits.Default with { Items = 1 }).Render(new BitmapSpan(pixels, s_size, 800, Rgba, BitmapAlpha.Straight), _recorder, default), name);
            Assert.IsFalse(pixels.AsSpan().ContainsAnyExcept((byte)0), name);
            var target = new WritableBitmap(s_size, Rgba, BitmapAlpha.Straight);
            var revision = target.Revision;
            Assert.ThrowsExactly<NotSupportedException>(() => _renderer.Render(target, _recorder, default), name);
            Assert.AreEqual(revision, target.Revision, name);
        }
    }

    [TestMethod]
    public void APictureThatDrawsAnotherVeryOften_IsVisitedOnce()
    {
        // 2^40 copies of an image. The limit of the commands ends the frame, but looking for its live images must not take longer.
        var live = new WritableBitmap(new(4, 4), Rgba, BitmapAlpha.Opaque);
        _recorder.DrawImage(live, new(-10, -10, -5, -5));
        var picture = _recorder.Finish();
        for (var i = 0; i < 40; i++)
        {
            var recorder = new PictureRecorder();
            recorder.Draw(picture);
            recorder.Draw(picture);
            picture = recorder.Finish();
        }
        var view = new Rect32(0, 0, 100, 100);
        var images = new LiveImages();
        images.Update(picture.Content, view, view, default);
        Assert.AreEqual(1, images.Count);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ImageInVeryManyLayers_NeedsNoStack(bool isOpen)
    {
        // Pictures are 64 deep in each other at most, but a recorder takes any number of layers. With a stack for each, they would end the process.
        const int count = 100_000;
        var scopes = new Stack<RecordingScope>();
        for (var i = 0; i < count; i++)
        {
            scopes.Push(_recorder.Layer(new LayerOptions { Opacity = 0.5f }));
            _recorder.FillRect(new(0, 0, 10, 10), Colors.White);
        }
        _recorder.DrawImage(new WritableBitmap(new(4, 4), Rgba, BitmapAlpha.Opaque), new(0, 0, 10, 10));
        while (!isOpen && scopes.TryPop(out var scope))
        {
            scope.Dispose();
        }
        var view = new Rect32(0, 0, 100, 100);
        var images = new LiveImages();
        images.Update(_recorder.Content, view, view, default);
        Assert.AreEqual(1, images.Count);
    }

    [TestMethod]
    public void CopiesThatNobodyNeeds_Leave()
    {
        var images = new LiveImages();
        var (first, second, empty) = (new PictureRecorder(), new PictureRecorder(), new PictureRecorder());
        var bitmap = new WritableBitmap(new(4, 4), Rgba, BitmapAlpha.Opaque);
        first.DrawImage(bitmap, new(0, 0, 4, 4));
        first.DrawImage(new WritableBitmap(new(5, 5), Rgba, BitmapAlpha.Opaque), new(0, 0, 4, 4));
        second.DrawImage(bitmap, new(0, 0, 4, 4));
        var view = new Rect32(0, 0, 100, 100);
        images.Update(first.Content, view, view, default);
        Assert.AreEqual(2, images.Count);
        for (var i = 0; i < 16; i++)
        {
            images.Update(second.Content, view, view, default);
        }
        Assert.AreEqual(2, images.Count);
        images.Update(second.Content, view, view, default);
        Assert.AreEqual(1, images.Count);
        for (var i = 0; i < 17; i++)
        {
            images.Update(empty.Content, view, view, default);
        }
        Assert.AreEqual(0, images.Count);
    }

    [TestMethod]
    public void Renderer_DoesNotKeepABitmapAlive()
    {
        var bitmap = Draw(_renderer);
        for (var i = 0; i < 10 && bitmap.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(bitmap.IsAlive);
        GC.KeepAlive(_renderer);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference Draw(BitmapRenderer renderer)
        {
            var bitmap = CreateImage(1, new(100, 100), Rgba, BitmapAlpha.Straight);
            var recorder = new PictureRecorder();
            recorder.DrawImage(bitmap, new(0, 0, 30, 30));
            recorder.FillEllipse(new(0, 0, 100, 100), new ImagePattern(bitmap));
            renderer.Render(new WritableBitmap(s_size, Rgba, BitmapAlpha.Straight), recorder, default);
            return new(bitmap);
        }
    }

    [TestMethod]
    public void NextFrames_AllocateNothing()
    {
        _renderer.MaxThreads = 1; // ThreadedDrawingTests has this test with more
        var live = new WritableBitmap(new(90, 70), Rgba, BitmapAlpha.Straight);
        Write(live, 1, new(0, 0, 90, 70));
        DrawRandomImages(new(8), _recorder, 200, live);
        var picture = _recorder.Finish();
        var target = new WritableBitmap(s_size, Rgba, BitmapAlpha.Straight);
        Assert.AreEqual(0, AllocatedBytes.Count(() => DrawFrames(3), () => DrawFrames(5))); // The smaller levels of the live image need rows from the pool

        void DrawFrames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                using (var writer = live.LockWrite(new(i, i, i + 9, i + 7)))
                {
                    writer.GetRow(0).Fill((byte)i);
                }
                _renderer.Render(target, picture);
            }
        }
    }

    [TestMethod]
    public void PhotosThatComeBack_AllocateNothing()
    {
        // A list of photos at 0.4 of their size. Their smaller copies belong to the bitmaps, so they are only made when the list goes down for the first time.
        _renderer.MaxThreads = 1;
        var photos = Enumerable.Range(1, 12).Select(i => CreateImage(i, new(300, 200), Rgba, BitmapAlpha.Opaque)).ToArray();
        var target = new WritableBitmap(s_size, Rgba, BitmapAlpha.Opaque);
        Assert.IsGreaterThan(photos.Length * 150 * 100 * 4, GetAllocatedBytes(() => Scroll(1)));
        Assert.AreEqual(0, AllocatedBytes.Count(() => Scroll(-1), () => Scroll(1)));

        void Scroll(int direction)
        {
            for (var i = 0; i < 100; i++)
            {
                Draw((direction > 0 ? i : 99 - i) * 10);
            }

            // Then nobody sees them for longer than a renderer keeps what it does not need.
            for (var i = 0; i < 2 * ListUse.FrameCount; i++)
            {
                Draw(5000);
            }
        }

        void Draw(int top)
        {
            _recorder.Clear();
            _recorder.FillRect(new(0, 0, 200, 150), Colors.White);
            for (var i = 0; i < photos.Length; i++)
            {
                _recorder.DrawImage(photos[i], RectF64.FromSize(40, 10 + i * 90 - top, 120, 80));
            }
            _renderer.Render(target, _recorder, default);
        }

        static long GetAllocatedBytes(Action action)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            action();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    // Images, patterns and images in nine parts, of all formats and with all filters, turned or not. Few of them touch the same cell.
    // Half of them have nine parts.
    private static void DrawRandomImages(RandomNumbers random, PictureRecorder recorder, int count, WritableBitmap live)
    {
        BitmapFormat[] formats = [Rgba, BitmapFormat.Bgra8Srgb, BitmapFormat.Gray8Srgb, BitmapFormat.Rgb10Srgb, BitmapFormat.RgbaF16Linear, BitmapFormat.Rgba8DisplayP3];
        var images = Enumerable.Range(0, 12).Select(ImageSource (i) =>
        {
            var format = formats[i % formats.Length];
            var size = i % 4 == 0 ? new Size32(260 + i, 100) : new(3 + random.NextInt(70), 3 + random.NextInt(70));
            return CreateImage(i, size, format, i % 2 == 0 || !format.HasAlpha ? BitmapAlpha.Opaque : i % 4 == 1 ? BitmapAlpha.Straight : BitmapAlpha.PremultipliedEncoded);
        }).Append(live).ToArray();
        for (var i = 0; i < count; i++)
        {
            var image = images[random.NextInt(images.Length)];
            var size = image.Size;
            var rect = RectF64.FromSize(random.Next(-10, 190), random.Next(-10, 140), random.Next(1, 40), random.Next(1, 30));
            var matrix = random.NextInt(3) == 0 ? Matrix3x2F64.CreateRotation(random.Next(0, 6), rect.Center) : Matrix3x2F64.Identity;
            var filter = (ImageFilter)random.NextInt(5);
            Color? tint = random.NextInt(4) == 0 ? Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0.2, 1)) : null;
            RectF64? source = random.NextInt(3) == 0 ? new(random.Next(-1, 1), random.Next(0, 1), size.Width * random.Next(0.6, 1), size.Height - 0.5) : null;
            var readsBesideSource = random.NextInt(2) == 0;
            switch (i % 4)
            {
                case 0:
                    recorder.DrawImage(image, rect, new() { Filter = filter, Opacity = random.NextInt(2) == 0 ? 1 : 0.6f, TintColor = tint, Source = source, ReadsBesideSource = readsBesideSource }, matrix);
                    break;
                case 1 or 2:
                    recorder.DrawImage(image, rect, new() { Filter = filter, NineSliceCenter = new(1, 1, size.Width - 1, size.Height - 1), TintColor = tint, ReadsBesideSource = readsBesideSource }, matrix);
                    break;
                default:
                    var paint = new ImagePattern(image)
                    {
                        Source = source, Filter = filter, TileX = (ImageTile)random.NextInt(4), TileY = (ImageTile)random.NextInt(4), Transform = Matrix3x2F64.CreateScale(random.Next(0.1, 2)) * matrix,
                    };
                    if (i % 8 == 3)
                    {
                        recorder.FillEllipse(rect, paint, matrix);
                    }
                    else
                    {
                        recorder.Fill(new PathBuilder().MoveTo(rect.TopLeft).LineTo(rect.BottomRight).LineTo(new(rect.Right, rect.Top)).LineTo(new(rect.Left, rect.Bottom)).Close().Build(), paint, matrix);
                    }
                    break;
            }
        }
    }

    private byte[] Render(PictureRecorder recorder, BitmapRenderer? renderer = null)
    {
        var pixels = new byte[s_size.Width * s_size.Height * 4];
        (renderer ?? _renderer).Render(new BitmapSpan(pixels, s_size, s_size.Width * 4, Rgba, BitmapAlpha.Straight), recorder, default);
        return pixels;
    }

    private static void Write(WritableBitmap bitmap, int seed, Rect32 area)
    {
        using var writer = bitmap.LockWrite(area);
        var random = new Random(seed);
        for (var y = 0; y < area.Height; y++)
        {
            random.NextBytes(writer.GetRow(y));
        }
    }

    // A live image has more levels than a small one that does not change, so the copy is a live one too.
    private static WritableBitmap CreateLiveCopy(WritableBitmap image) => CreateLiveCopy(image.ToBitmap());

    private static WritableBitmap CreateLiveCopy(Bitmap image)
    {
        var result = new WritableBitmap(image.Size, image.Format, image.Alpha);
        using var writer = result.LockWrite();
        for (var y = 0; y < image.Height; y++)
        {
            image.GetRow(y).CopyTo(writer.GetRow(y));
        }
        return result;
    }

    // Random halves can be NaN or very large, so the ones here come from bytes.
    private static Bitmap CreateImage(int seed, Size32 size, BitmapFormat format, BitmapAlpha alpha)
    {
        var isByte = format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb or BitmapFormat.Gray8Srgb or BitmapFormat.Rgba8DisplayP3;
        var bitmap = TestImages.CreateRandom(new Random(seed), size, isByte ? format : Rgba, alpha);
        return isByte ? bitmap : bitmap.ConvertTo(format);
    }

    /// <summary>An image that a renderer without a GPU cannot read. It says that its pixels change in each frame.</summary>
    internal sealed class GpuOnlyImage(Size32 size, Bitmap? fallback) : ImageSource
    {
        public override Size32 Size => size;

        internal override bool IsOpaque => false;

        internal override ImageColors Colors => ImageColors.Extended;

        internal override Bitmap? FallbackBitmap => fallback;

        internal override bool CanBeKept => false;
    }
}
