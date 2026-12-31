using System.Buffers.Binary;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Tests.Colors;

namespace XenoAtom.Drawing.Tests.Video;

[TestClass]
public sealed class VideoConverterTests
{
    private static IEnumerable<VideoFormat> AllFormats =>
        from matrix in Enum.GetValues<VideoMatrix>()
        from subsampling in Enum.GetValues<ChromaSubsampling>()
        from position in Enum.GetValues<ChromaPosition>()
        from isFullRange in new[] { false, true }
        from bits in new[] { (8, false), (10, false), (10, true), (12, false), (12, true) }
        select new VideoFormat { Matrix = matrix, Subsampling = subsampling, ChromaPosition = position, IsFullRange = isFullRange, BitDepth = bits.Item1, UsesUpperBits = bits.Item2 };

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb)]
    [DataRow(BitmapFormat.Bgra8Srgb)]
    [DataRow(BitmapFormat.Rgb10Srgb)]
    public void EachFormat_FollowsTheFormulas(BitmapFormat targetFormat)
    {
        var random = new Random(1);
        foreach (var format in AllFormats)
        {
            var size = new Size32(random.Next(1, 41), random.Next(1, 8));
            var frame = new Frame(random, size, format, hasPairs: random.Next(2) == 0);
            var target = new WritableBitmap(size, targetFormat, BitmapAlpha.Opaque);
            new VideoConverter(size, format).Convert(frame.Planes, target);
            var bitmap = target.ToBitmap();
            for (var y = 0; y < size.Height; y++)
            {
                for (var x = 0; x < size.Width; x++)
                {
                    var (expected, (actual, largest)) = (frame.GetColor(x, y), GetNumbers(bitmap, x, y));

                    // 10 bits are rounded two times, because the numbers in between have 16.
                    AssertClose(expected.Red, actual.Red);
                    AssertClose(expected.Green, actual.Green);
                    AssertClose(expected.Blue, actual.Blue);

                    void AssertClose(double expected, int actual)
                        => Assert.IsLessThan(largest == 255 ? 0.501 : 0.51, Math.Abs(Math.Clamp(expected, 0, 1) * largest - actual), $"{format}, {size.Width} × {size.Height}, {x}, {y}: {actual} for {expected * largest}");
                }
            }
        }
    }

    [TestMethod]
    public void TheVisibleArea_FollowsTheFormulas()
    {
        // The numbers outside of the area are random, and the formulas do not use them.
        var random = new Random(5);
        foreach (var format in AllFormats)
        {
            var planeSize = new Size32(random.Next(1, 60), random.Next(1, 12));
            var (left, top) = (random.Next(planeSize.Width), random.Next(planeSize.Height));
            var visible = Rect32.FromSize(left, top, random.Next(1, planeSize.Width - left + 1), random.Next(1, planeSize.Height - top + 1));
            var frame = new Frame(random, planeSize, format, hasPairs: random.Next(2) == 0, visible: visible);
            var converter = new VideoConverter(planeSize, visible, format);
            Assert.AreEqual((planeSize, visible, visible.Size), (converter.PlaneSize, converter.VisibleArea, converter.Size));
            var target = new WritableBitmap(visible.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            converter.Convert(frame.Planes, target);
            var bitmap = target.ToBitmap();
            for (var y = 0; y < visible.Height; y++)
            {
                for (var x = 0; x < visible.Width; x++)
                {
                    var (expected, (actual, _)) = (frame.GetColor(visible.Left + x, visible.Top + y), GetNumbers(bitmap, x, y));
                    Assert.IsLessThan(0.501, Math.Abs(Math.Clamp(expected.Red, 0, 1) * 255 - actual.Red), $"{format}, {planeSize}, {visible}, {x}, {y}");
                    Assert.IsLessThan(0.501, Math.Abs(Math.Clamp(expected.Green, 0, 1) * 255 - actual.Green), $"{format}, {planeSize}, {visible}, {x}, {y}");
                    Assert.IsLessThan(0.501, Math.Abs(Math.Clamp(expected.Blue, 0, 1) * 255 - actual.Blue), $"{format}, {planeSize}, {visible}, {x}, {y}");
                }
            }
        }
    }

    [TestMethod]
    public void PinkOutsideOfTheVisibleArea_HasNoEffect()
    {
        var planeSize = new Size32(48, 32);
        var visible = new Rect32(3, 5, 40, 27);
        foreach (var subsampling in Enum.GetValues<ChromaSubsampling>())
        {
            foreach (var position in Enum.GetValues<ChromaPosition>())
            {
                // Gray inside, and pink around it. A sample of the differences is gray if one of its pixels is visible.
                var format = new VideoFormat { Subsampling = subsampling, ChromaPosition = position };
                var chromaSize = format.GetChromaSize(planeSize);
                var (columns, rows) = (planeSize.Width / chromaSize.Width, planeSize.Height / chromaSize.Height);
                var y = CreatePlane(planeSize, 1, 1, 126, 173);
                var u = CreatePlane(chromaSize, columns, rows, 128, 155);
                var v = CreatePlane(chromaSize, columns, rows, 128, 190);
                foreach (var targetFormat in new[] { BitmapFormat.Rgba8Srgb, BitmapFormat.RgbaF16Linear })
                {
                    var target = new WritableBitmap(visible.Size, targetFormat, BitmapAlpha.Straight);
                    new VideoConverter(planeSize, visible, format).Convert(new VideoPlanes(y, planeSize.Width, u, chromaSize.Width, v, chromaSize.Width)
                    {
                        Alpha = CreatePlane(planeSize, 1, 1, 200, 3), StrideAlpha = planeSize.Width,
                    }, target);
                    foreach (var pixel in MemoryMarshal.Cast<byte, ColorRgba8>(target.ToBitmap().ConvertTo(BitmapFormat.Rgba8Srgb).Pixels))
                    {
                        Assert.AreEqual(new ColorRgba8(128, 128, 128, 200), pixel, $"{subsampling}, {position}, {targetFormat}");
                    }
                }
            }
        }

        byte[] CreatePlane(Size32 size, int columns, int rows, byte inside, byte outside)
        {
            var plane = new byte[size.Width * size.Height];
            for (var i = 0; i < plane.Length; i++)
            {
                var pixels = Rect32.FromSize(i % size.Width * columns, i / size.Width * rows, columns, rows);
                plane[i] = pixels.IntersectsWith(visible) ? inside : outside;
            }
            return plane;
        }
    }

    [TestMethod]
    public void AnAlpha_GoesIntoTheBitmap()
    {
        var random = new Random(6);
        var size = new Size32(45, 6);
        foreach (var format in new VideoFormat[] { new(), new() { IsFullRange = true, Profile = ColorProfile.DisplayP3 }, new() { BitDepth = 10 }, new() { BitDepth = 12, UsesUpperBits = true, Profile = ColorProfile.FromCicp(9, 16) } })
        {
            var frame = new Frame(random, size, format, hasPairs: true, hasAlpha: true);
            var largest = (1 << format.BitDepth) - 1;
            var converter = new VideoConverter(size, format);
            foreach (var targetFormat in new[] { BitmapFormat.Rgba8Srgb, BitmapFormat.Bgra8Srgb, BitmapFormat.RgbaF16Linear })
            {
                // The colors are the same as without the alpha, and an opaque bitmap ignores it.
                var opaque = Convert(converter, frame.PlanesWithoutAlpha, targetFormat, BitmapAlpha.Straight);
                TestImages.AssertEqual(Convert(converter, frame.PlanesWithoutAlpha, targetFormat, BitmapAlpha.Opaque), Convert(converter, frame.Planes, targetFormat, BitmapAlpha.Opaque));
                var straight = Convert(converter, frame.Planes, targetFormat, BitmapAlpha.Straight);
                for (var i = 0; i < size.Width * size.Height; i++)
                {
                    var alpha = (double)frame.Alpha[i] / largest;
                    if (targetFormat == BitmapFormat.RgbaF16Linear)
                    {
                        var expected = MemoryMarshal.Cast<byte, Half>(opaque.Pixels).Slice(i * 4, 4);
                        var actual = MemoryMarshal.Cast<byte, Half>(straight.Pixels).Slice(i * 4, 4);
                        Assert.IsTrue(expected[..3].SequenceEqual(actual[..3]));
                        Assert.IsLessThan(6e-4, Math.Abs(alpha - (double)actual[3]));
                    }
                    else
                    {
                        Assert.IsTrue(opaque.Pixels.Slice(i * 4, 3).SequenceEqual(straight.Pixels.Slice(i * 4, 3)));
                        Assert.IsLessThan(0.501, Math.Abs(alpha * 255 - straight.Pixels[i * 4 + 3]));
                    }
                }
            }

            // Multiplied in linear light, from the numbers before they are rounded to the format
            var expectedPixels = Convert(converter, frame.Planes, BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight).ConvertTo(BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear);
            var actualPixels = Convert(converter, frame.Planes, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear);
            var expectedNumbers = MemoryMarshal.Cast<byte, Half>(expectedPixels.Pixels);
            var actualNumbers = MemoryMarshal.Cast<byte, Half>(actualPixels.Pixels);
            for (var i = 0; i < expectedNumbers.Length; i++)
            {
                var number = (double)expectedNumbers[i];
                Assert.IsLessThan(Math.Abs(number) / 400 + 1e-6, Math.Abs(number - (double)actualNumbers[i]), $"{format}, {i}");
            }

            // Or after they are encoded. Here they are rounded twice.
            var expectedBytes = Convert(converter, frame.Planes, BitmapFormat.Bgra8Srgb, BitmapAlpha.Straight).ConvertTo(BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded).Pixels;
            var actualBytes = Convert(converter, frame.Planes, BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded).Pixels;
            for (var i = 0; i < expectedBytes.Length; i++)
            {
                Assert.IsLessThanOrEqualTo(1, Math.Abs(expectedBytes[i] - actualBytes[i]), $"{format}, byte {i}");
            }
        }

        static Bitmap Convert(VideoConverter converter, VideoPlanes planes, BitmapFormat format, BitmapAlpha alpha)
        {
            var target = new WritableBitmap(converter.Size, format, alpha);
            converter.Convert(planes, target);
            return target.ToBitmap();
        }
    }

    // Green, blue and red are the planes, so each number is known.
    [TestMethod]
    public void ColorsMultipliedByTheAlpha_AreDividedFirst()
    {
        const int Count = 256;
        var size = new Size32(Count, 1);
        var format = new VideoFormat { Matrix = VideoMatrix.Identity, Subsampling = ChromaSubsampling.Chroma444, IsFullRange = true, IsAlphaPremultiplied = true };
        var converter = new VideoConverter(size, format);
        var (green, blue, red, alpha) = (new byte[Count], new byte[Count], new byte[Count], new byte[Count]);
        foreach (var opacity in new[] { 0, 1, 7, 128, 254, 255 })
        {
            for (var i = 0; i < Count; i++)
            {
                (green[i], blue[i], red[i], alpha[i]) = ((byte)i, (byte)(i / 2), (byte)(255 - i), (byte)opacity);
            }
            var straight = Convert(BitmapAlpha.Straight).Pixels;
            var multiplied = Convert(BitmapAlpha.PremultipliedEncoded).Pixels;
            var opaque = Convert(BitmapAlpha.Opaque).Pixels;
            for (var i = 0; i < Count; i++)
            {
                byte[] colors = [red[i], green[i], blue[i]];
                for (var channel = 0; channel < 3; channel++)
                {
                    // A color that is larger than its alpha does not exist, and becomes the brightest one.
                    var expected = opacity == 0 ? 0 : Math.Min(colors[channel] * 255.0 / opacity, 255);
                    Assert.IsLessThanOrEqualTo(0.51, Math.Abs(expected - straight[i * 4 + channel]), $"Alpha {opacity}, pixel {i}, channel {channel}");
                    Assert.IsLessThanOrEqualTo(1, Math.Abs(Math.Min(colors[channel], opacity) - multiplied[i * 4 + channel]), $"Alpha {opacity}, pixel {i}, channel {channel}");
                    Assert.AreEqual(colors[channel], opaque[i * 4 + channel]);
                }
                Assert.AreEqual(opacity, straight[i * 4 + 3]);
            }

            Bitmap Convert(BitmapAlpha kind)
            {
                var target = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, kind);
                converter.Convert(new VideoPlanes(green, Count, blue, Count, red, Count) { Alpha = alpha, StrideAlpha = Count }, target);
                return target.ToBitmap();
            }
        }
    }

    [TestMethod]
    public void TheFormatOfABitmap_KeepsTheColors()
    {
        // The primaries of sRGB, of both kinds of BT.601, and their curves
        foreach (var profile in new[] { ColorProfile.Srgb, ColorProfile.FromCicp(1, 1), ColorProfile.FromCicp(5, 6), ColorProfile.FromCicp(6, 6), ColorProfile.FromCicp(1, 4), ColorProfile.FromCicp(1, 8) })
        {
            Assert.AreEqual(BitmapFormat.Rgba8Srgb, new VideoFormat { Profile = profile }.BitmapFormat, profile.Name);
            Assert.AreEqual(BitmapFormat.RgbaF16Linear, new VideoFormat { Profile = profile, BitDepth = 10 }.BitmapFormat, profile.Name);
        }

        // The primaries of Display P3, also with the white of a cinema
        foreach (var profile in new[] { ColorProfile.DisplayP3, ColorProfile.FromCicp(12, 1), ColorProfile.FromCicp(11, 1) })
        {
            Assert.AreEqual(BitmapFormat.Rgba8DisplayP3, new VideoFormat { Profile = profile }.BitmapFormat, profile.Name);
            Assert.AreEqual(BitmapFormat.RgbaF16Linear, new VideoFormat { Profile = profile, BitDepth = 12 }.BitmapFormat, profile.Name);
        }

        // More colors, or brighter ones
        foreach (var profile in new[] { ColorProfile.FromCicp(9, 1), ColorProfile.FromCicp(1, 16), ColorProfile.FromCicp(12, 16), ColorProfile.FromCicp(9, 16), ColorProfile.FromCicp(9, 18) })
        {
            Assert.AreEqual(BitmapFormat.RgbaF16Linear, new VideoFormat { Profile = profile }.BitmapFormat, profile.Name);
        }
    }

    [TestMethod]
    [DataRow(8)]
    [DataRow(10)]
    public void Profiles_AreConverted(int bitDepth)
    {
        // The numbers of the planes are those of the colors here, so the result has to be the color of these numbers.
        var random = new Random(2);
        var size = new Size32(37, 5);
        foreach (var (profile, create) in new (ColorProfile, Func<double, double, double, Color>)[] { (ColorProfile.DisplayP3, Color.FromDisplayP3), (ColorProfile.FromCicp(9, 1), Color.FromRec2020) })
        {
            var format = new VideoFormat { Matrix = VideoMatrix.Identity, Subsampling = ChromaSubsampling.Chroma444, IsFullRange = true, BitDepth = bitDepth, Profile = profile };
            var frame = new Frame(random, size, format, hasPairs: false);
            var target = new WritableBitmap(size, BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
            new VideoConverter(size, format).Convert(frame.Planes, target);
            var pixels = MemoryMarshal.Cast<byte, Half>(target.ToBitmap().Pixels.ToArray());
            for (var i = 0; i < size.Width * size.Height; i++)
            {
                var (red, green, blue) = frame.GetColor(i % size.Width, i / size.Width);
                var expected = create(red, green, blue).ToLinear();
                for (var channel = 0; channel < 3; channel++)
                {
                    // The numbers have 16 bits before the curve, and a half float has 11. The curve is at most 2.4 times as steep as a line, and the matrix
                    // adds up to 1.7 of it.
                    Assert.IsLessThan(2.4 / 65535 + Math.Abs(expected[channel]) / 1024 + 1e-4, Math.Abs(expected[channel] - (double)pixels[i * 4 + channel]), $"{profile}, {i}, {channel}");
                }
                Assert.AreEqual(Half.One, pixels[i * 4 + 3]);
            }
        }
    }

    [TestMethod]
    public void DisplayP3_KeepsItsNumbers()
    {
        // The numbers of the video are those of the bitmap, and usual video gets the numbers that its colors have there.
        var random = new Random(9);
        var size = new Size32(53, 7);
        foreach (var profile in new[] { ColorProfile.DisplayP3, ColorProfile.Srgb })
        {
            var format = new VideoFormat { Profile = profile };
            var frame = new Frame(random, size, format, hasPairs: true);
            var target = new WritableBitmap(size, BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque);
            new VideoConverter(size, format).Convert(frame.Planes, target);
            var bitmap = target.ToBitmap();
            for (var i = 0; i < size.Width * size.Height; i++)
            {
                var (x, y) = (i % size.Width, i / size.Width);
                var (color, (actual, _)) = (frame.GetColor(x, y), GetNumbers(bitmap, x, y));
                var (red, green, blue) = (Math.Clamp(color.Red, 0, 1), Math.Clamp(color.Green, 0, 1), Math.Clamp(color.Blue, 0, 1));
                if (profile == ColorProfile.Srgb)
                {
                    (red, green, blue) = ColorReference.ToDisplayP3(ColorReference.Decode(red), ColorReference.Decode(green), ColorReference.Decode(blue));
                    (red, green, blue) = (ColorReference.Encode(red), ColorReference.Encode(green), ColorReference.Encode(blue));
                }
                Assert.AreEqual(red * 255, actual.Red, 0.52, $"{profile.Name}, {x}, {y}");
                Assert.AreEqual(green * 255, actual.Green, 0.52, $"{profile.Name}, {x}, {y}");
                Assert.AreEqual(blue * 255, actual.Blue, 0.52, $"{profile.Name}, {x}, {y}");
            }
        }
    }

    [TestMethod]
    [DataRow(8)]
    [DataRow(10)]
    [DataRow(12)]
    public void ACurveAlone_GivesTheSameAsAnyProfile(int bitDepth)
    {
        // The second profile has the same curve three times, but not as the same object, so its colors are converted one by one.
        var random = new Random(10);
        var size = new Size32(67, 9);
        var profile = ColorProfile.FromCicp(1, 1);
        var others = ColorProfile.Create("The same", [ToneCurve.CreateGamma(2.4), ToneCurve.CreateGamma(2.4), ToneCurve.CreateGamma(2.4)], null);
        Assert.IsTrue(profile.HasOnlyOneCurve);
        Assert.IsFalse(others.HasOnlyOneCurve);
        var format = new VideoFormat { BitDepth = bitDepth, Profile = profile };
        var frame = new Frame(random, size, format, hasPairs: true, hasAlpha: true);
        var (converter, otherConverter) = (new VideoConverter(size, format), new VideoConverter(size, format with { Profile = others }));
        foreach (var targetFormat in new[] { BitmapFormat.Rgba8Srgb, BitmapFormat.Bgra8Srgb })
        {
            foreach (var alpha in Enum.GetValues<BitmapAlpha>())
            {
                var (actual, expected) = (new WritableBitmap(size, targetFormat, alpha), new WritableBitmap(size, targetFormat, alpha));
                converter.Convert(frame.Planes, actual);
                otherConverter.Convert(frame.Planes, expected);
                TestImages.AssertEqual(expected.ToBitmap(), actual.ToBitmap());
            }
        }
    }

    [TestMethod]
    [DataRow(8)]
    [DataRow(10)]
    public void ColorsWithACurve_AreRoundedOnce(int bitDepth)
    {
        // BT.709 has the primaries of sRGB, and the curve of a display for television. In 8 bits, each color has to be the nearest one.
        var random = new Random(6);
        var size = new Size32(61, 9);
        foreach (var matrix in Enum.GetValues<VideoMatrix>())
        {
            var format = new VideoFormat { Matrix = matrix, BitDepth = bitDepth, Profile = ColorProfile.FromCicp(1, 1) };
            var frame = new Frame(random, size, format, hasPairs: true);
            var target = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            new VideoConverter(size, format).Convert(frame.Planes, target);
            var bitmap = target.ToBitmap();
            for (var y = 0; y < size.Height; y++)
            {
                for (var x = 0; x < size.Width; x++)
                {
                    var (color, (actual, _)) = (frame.GetColor(x, y), GetNumbers(bitmap, x, y));
                    AssertNearest(color.Red, actual.Red);
                    AssertNearest(color.Green, actual.Green);
                    AssertNearest(color.Blue, actual.Blue);

                    void AssertNearest(double number, int actual)
                    {
                        var expected = ColorReference.Encode(Math.Pow(Math.Clamp(number, 0, 1), 2.4)) * 255;
                        Assert.AreEqual(expected, actual, 0.51, $"{format}, {x}, {y}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void UsualVideo_HasTheColorsOfTheStandard()
    {
        // Black, white, red, green and blue of BT.709 and BT.601, and numbers beyond black and white
        Check(new(), 16, 128, 128, 0, 0, 0);
        Check(new(), 235, 128, 128, 255, 255, 255);
        Check(new(), 63, 102, 240, 255, 1, 0);
        Check(new(), 173, 42, 26, 0, 255, 1);
        Check(new(), 32, 240, 118, 1, 0, 255);
        Check(new(), 0, 128, 128, 0, 0, 0);
        Check(new(), 255, 128, 128, 255, 255, 255);
        Check(new() { Matrix = VideoMatrix.Bt601 }, 81, 90, 240, 254, 0, 0);
        Check(new() { Matrix = VideoMatrix.Bt601, IsFullRange = true }, 76, 85, 255, 254, 0, 0);
        Check(new() { Matrix = VideoMatrix.Identity, IsFullRange = true }, 20, 30, 10, 10, 20, 30);

        static void Check(VideoFormat format, byte y, byte u, byte v, byte red, byte green, byte blue)
        {
            var size = new Size32(18, 3);
            var target = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            byte[] chroma = [.. Enumerable.Repeat(new[] { u, v }, 9 * 2).SelectMany(static pair => pair)];
            new VideoConverter(size, format).Convert(new VideoPlanes(Enumerable.Repeat(y, 18 * 3).ToArray(), 18, chroma, 18), target);
            foreach (var pixel in MemoryMarshal.Cast<byte, ColorRgba8>(target.ToBitmap().Pixels))
            {
                Assert.AreEqual(new ColorRgba8(red, green, blue), pixel, $"{format}, {y}, {u}, {v}");
            }
        }
    }

    [TestMethod]
    public void OtherTargets_KeepWhatIsAroundThem()
    {
        var random = new Random(3);
        var size = new Size32(21, 4);
        var frame = new Frame(random, size, default, hasPairs: true);
        var converter = new VideoConverter(size, default);
        var target = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        converter.Convert(frame.Planes, target);
        var expected = target.ToBitmap();

        const int Stride = 21 * 4 + 5;
        var pixels = new byte[Stride * 3 + 21 * 4];
        pixels.AsSpan().Fill(77);
        converter.Convert(frame.Planes, new BitmapSpan(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, pixels, Stride));
        for (var y = 0; y < 4; y++)
        {
            Assert.IsTrue(expected.Pixels.Slice(y * 21 * 4, 21 * 4).SequenceEqual(pixels.AsSpan(y * Stride, 21 * 4)));
            Assert.IsTrue(y == 3 || pixels.AsSpan(y * Stride + 21 * 4, 5).IndexOfAnyExcept((byte)77) < 0);
        }
    }

    [TestMethod]
    public void GrayAndHalfFloats_HaveTheLightOfTheColors()
    {
        var size = new Size32(43, 6);
        var frame = new Frame(new Random(8), size, default, hasPairs: true);
        var converter = new VideoConverter(size, default);
        var (gray, floats) = (new WritableBitmap(size, BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque), new WritableBitmap(size, BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque));
        converter.Convert(frame.Planes, gray);
        converter.Convert(frame.Planes, floats);
        var (grayBitmap, floatBitmap) = (gray.ToBitmap(), floats.ToBitmap());
        for (var i = 0; i < size.Width * size.Height; i++)
        {
            var (x, y) = (i % size.Width, i / size.Width);
            var (red, green, blue) = frame.GetColor(x, y);
            var light = Array.ConvertAll(new[] { red, green, blue }, static number => ColorReference.Decode(Math.Clamp(number, 0, 1)));
            Assert.AreEqual(ColorReference.Encode(ColorReference.GetLuminance(light[0], light[1], light[2])) * 255, grayBitmap.GetRow(y)[x], 0.51, $"{x}, {y}");
            var pixel = MemoryMarshal.Cast<byte, Half>(floatBitmap.GetRow(y)).Slice(x * 4, 4);
            for (var channel = 0; channel < 3; channel++)
            {
                // Half a step of the 16 bits before the curve, which is at most 2.4 times as steep as a line, and half a step of a half float
                Assert.AreEqual(light[channel], (double)pixel[channel], 1.2 / 65535 + light[channel] / 2048 + 1e-6, $"{x}, {y}, {channel}");
            }
            Assert.AreEqual(Half.One, pixel[3]);
        }
    }

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb, 8)]
    [DataRow(BitmapFormat.Bgra8Srgb, 10)]
    [DataRow(BitmapFormat.Rgb10Srgb, 10)]
    [DataRow(BitmapFormat.RgbaF16Linear, 12)]
    public void AFrame_AllocatesNothing(BitmapFormat targetFormat, int bitDepth)
    {
        var random = new Random(4);
        var size = new Size32(100, 20);
        foreach (var profile in new[] { ColorProfile.Srgb, ColorProfile.FromCicp(9, 16) })
        {
            var format = new VideoFormat { BitDepth = bitDepth, Profile = profile };
            var frame = new Frame(random, size, format, hasPairs: true, hasAlpha: true);
            var converter = new VideoConverter(size, format);
            var target = new WritableBitmap(size, targetFormat, targetFormat == BitmapFormat.Rgb10Srgb ? BitmapAlpha.Opaque : BitmapAlpha.Straight);
            converter.Convert(frame.Planes, target);
            var before = GC.GetAllocatedBytesForCurrentThread();
            converter.Convert(frame.Planes, target);
            Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }

    [TestMethod]
    public void WrongArguments_AreRefused()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new VideoConverter(new(0, 1), default));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new VideoConverter(new(1, -1), default));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new VideoConverter(new(int.MaxValue, 1), default));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new VideoConverter(new(0, 1), new(0, 0, 1, 1), default));
        foreach (var area in new Rect32[] { new(0, 0, 0, 0), new(0, 0, 5, 0), new(3, 1, 2, 2), new(-1, 0, 5, 3), new(0, 0, 6, 3), new(0, 1, 5, 4), new(5, 0, 6, 1), new(int.MinValue, 0, int.MaxValue, 3) })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new VideoConverter(new(5, 3), area, default), area.ToString());
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new VideoFormat { BitDepth = 9 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new VideoConverter(new(1, 1), new() { Matrix = (VideoMatrix)4 }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new VideoConverter(new(1, 1), new() { Subsampling = (ChromaSubsampling)3 }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new VideoConverter(new(1, 1), new() { ChromaPosition = (ChromaPosition)3 }));
        Assert.ThrowsExactly<ArgumentException>(static () => new VideoConverter(new(1, 1), new() { Profile = ColorProfile.FromCicp(2, 2) }));
        Assert.AreEqual(new VideoFormat(), new() { BitDepth = 8, Profile = ColorProfile.Srgb });
        Assert.AreEqual(new VideoFormat().GetHashCode(), new VideoFormat { BitDepth = 8, Profile = ColorProfile.Srgb }.GetHashCode());
        Assert.AreEqual(new VideoFormat { Profile = ColorProfile.FromCicp(9, 16) }, new VideoFormat { Profile = ColorProfile.FromCicp(9, 16) });
        Assert.IsNull(default(VideoFormat).EffectivePeakLuminance);
        Assert.AreEqual(10_000, new VideoFormat { Profile = ColorProfile.FromCicp(9, 16) }.EffectivePeakLuminance);
        Assert.AreEqual(3.7743 * 203, new VideoFormat { Profile = ColorProfile.FromCicp(9, 18) }.EffectivePeakLuminance!.Value, 1e-6);
        Assert.AreEqual(4_000, new VideoFormat { Profile = ColorProfile.FromCicp(9, 16), PeakLuminance = 4_000 }.EffectivePeakLuminance);
        Assert.AreEqual(new Size32(3, 2), new VideoFormat().GetChromaSize(new(5, 3)));
        Assert.AreEqual(new Size32(3, 3), new VideoFormat { Subsampling = ChromaSubsampling.Chroma422 }.GetChromaSize(new(5, 3)));
        Assert.AreEqual(new Size32(5, 3), new VideoFormat { Subsampling = ChromaSubsampling.Chroma444 }.GetChromaSize(new(5, 3)));

        // 5 × 3 pixels, whose color differences have 3 × 2 samples
        Convert(15, 5, 12, 6, 0, 0, hasPairs: true);
        Convert(15, 5, 6, 3, 6, 3, hasPairs: false);
        Assert.ThrowsExactly<ArgumentException>(static () => Convert(14, 5, 12, 6, 0, 0, hasPairs: true));
        Assert.ThrowsExactly<ArgumentException>(static () => Convert(15, 5, 11, 6, 0, 0, hasPairs: true));
        Assert.ThrowsExactly<ArgumentException>(static () => Convert(15, 5, 6, 3, 5, 3, hasPairs: false));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => Convert(15, 4, 12, 6, 0, 0, hasPairs: true));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => Convert(15, 5, 12, 5, 0, 0, hasPairs: true));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => Convert(15, 5, 6, 3, 6, -3, hasPairs: false));
        Assert.ThrowsExactly<ArgumentException>(static () => Convert(15, 5, 12, 6, 0, 0, hasPairs: true, lengthAlpha: 14, strideAlpha: 5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => Convert(15, 5, 12, 6, 0, 0, hasPairs: true, lengthAlpha: 15, strideAlpha: 0));
        Assert.ThrowsExactly<ArgumentException>(static () => new VideoConverter(new(5, 3), default).Convert(default, new WritableBitmap(new(5, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque)));
        Assert.ThrowsExactly<ArgumentNullException>(static () => new VideoConverter(new(5, 3), default).Convert(default, null!));

        static void Convert(int lengthY, int strideY, int lengthU, int strideU, int lengthV, int strideV, bool hasPairs, int lengthAlpha = 0, int strideAlpha = 0)
        {
            var (y, u, v) = (new byte[lengthY], new byte[lengthU], new byte[lengthV]);
            var alpha = new byte[lengthAlpha];
            var planes = hasPairs ? new VideoPlanes(y, strideY, u, strideU) { Alpha = alpha, StrideAlpha = strideAlpha } : new VideoPlanes(y, strideY, u, strideU, v, strideV);
            new VideoConverter(new(5, 3), default).Convert(planes, new WritableBitmap(new(5, 3), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque));
        }
    }

    private static ((int Red, int Green, int Blue), int Largest) GetNumbers(Bitmap bitmap, int x, int y)
    {
        var pixel = BinaryPrimitives.ReadUInt32LittleEndian(bitmap.Pixels.Slice(y * bitmap.Stride + x * 4, 4));
        var bits = bitmap.Format == BitmapFormat.Rgb10Srgb ? 10 : 8;
        var mask = (1 << bits) - 1;
        Assert.AreEqual(uint.MaxValue >> (3 * bits), pixel >> (3 * bits)); // The alpha
        var (first, second, third) = ((int)pixel & mask, (int)(pixel >> bits) & mask, (int)(pixel >> (2 * bits)) & mask);
        return (bitmap.Format == BitmapFormat.Bgra8Srgb ? (third, second, first) : (first, second, third), mask);
    }

    // A frame with random numbers, and the formulas of H.273 with double.
    private sealed class Frame
    {
        private readonly Size32 _size;
        private readonly VideoFormat _format;
        private readonly bool _hasPairs;
        private readonly Size32 _chromaSize;
        private readonly Rect32 _visible;
        private readonly int[] _y;
        private readonly int[] _u;
        private readonly int[] _v;
        private readonly byte[] _planeY;
        private readonly byte[] _planeU;
        private readonly byte[] _planeV = [];
        private readonly byte[] _planeAlpha = [];
        private readonly int _strideY;
        private readonly int _strideU;
        private readonly int _strideV;
        private readonly int _strideAlpha;

        public Frame(Random random, Size32 size, VideoFormat format, bool hasPairs, bool hasAlpha = false, Rect32? visible = null)
        {
            (_size, _format, _hasPairs, _chromaSize, _visible) = (size, format, hasPairs, format.GetChromaSize(size), visible ?? new(Point32.Zero, size));
            _y = CreateSamples(size);
            _u = CreateSamples(_chromaSize);
            _v = CreateSamples(_chromaSize);
            _planeY = Store([_y], size, out _strideY);
            if (hasPairs)
            {
                _planeU = Store([_u, _v], _chromaSize, out _strideU);
            }
            else
            {
                _planeU = Store([_u], _chromaSize, out _strideU);
                _planeV = Store([_v], _chromaSize, out _strideV);
            }
            if (hasAlpha)
            {
                Alpha = CreateSamples(size);
                _planeAlpha = Store([Alpha], size, out _strideAlpha);
            }

            int[] CreateSamples(Size32 size)
            {
                var samples = new int[size.Width * size.Height];
                foreach (ref var sample in samples.AsSpan())
                {
                    sample = random.Next(8) switch { 0 => 0, 1 => (1 << format.BitDepth) - 1, _ => random.Next(1 << format.BitDepth) };
                }
                return samples;
            }

            // The bits that do not count, and what is between two rows, are random too.
            byte[] Store(int[][] samples, Size32 size, out int stride)
            {
                var sampleLength = format.BitDepth == 8 ? 1 : 2;
                var rowLength = size.Width * samples.Length * sampleLength;
                stride = rowLength + random.Next(4);
                var plane = new byte[stride * (size.Height - 1) + rowLength];
                random.NextBytes(plane);
                for (var i = 0; i < size.Width * size.Height * samples.Length; i++)
                {
                    var value = samples[i % samples.Length][i / samples.Length];
                    var row = i / (size.Width * samples.Length);
                    var place = plane.AsSpan(row * stride + i % (size.Width * samples.Length) * sampleLength);
                    if (sampleLength == 1)
                    {
                        place[0] = (byte)value;
                        continue;
                    }
                    var rest = 16 - format.BitDepth;
                    var noise = random.Next(1 << rest);
                    BinaryPrimitives.WriteUInt16LittleEndian(place, (ushort)(format.UsesUpperBits ? value << rest | noise : noise << format.BitDepth | value));
                }
                return plane;
            }
        }

        public int[] Alpha { get; } = [];

        public VideoPlanes PlanesWithoutAlpha => _hasPairs ? new(_planeY, _strideY, _planeU, _strideU) : new(_planeY, _strideY, _planeU, _strideU, _planeV, _strideV);

        public VideoPlanes Planes => PlanesWithoutAlpha with { Alpha = _planeAlpha, StrideAlpha = _strideAlpha };

        public (double Red, double Green, double Blue) GetColor(int x, int y)
        {
            double unit = 1 << (_format.BitDepth - 8), largest = (1 << _format.BitDepth) - 1;
            var luma = Scale(_y[y * _size.Width + x]);
            var (first, second) = (GetSample(_u, x, y), GetSample(_v, x, y));
            if (_format.Matrix == VideoMatrix.Identity)
            {
                return (Scale(second), luma, Scale(first));
            }
            var (cb, cr) = (Center(first), Center(second));
            var (red, blue) = _format.Matrix switch { VideoMatrix.Bt709 => (0.2126, 0.0722), VideoMatrix.Bt601 => (0.299, 0.114), _ => (0.2627, 0.0593) };
            var (r, b) = (luma + 2 * (1 - red) * cr, luma + 2 * (1 - blue) * cb);
            return (r, (luma - red * r - blue * b) / (1 - red - blue), b);

            double Scale(double value) => _format.IsFullRange ? value / largest : (value - 16 * unit) / (219 * unit);

            double Center(double value) => (value - 128 * unit) / (_format.IsFullRange ? largest : 224 * unit);
        }

        // Interpolates between the four samples around a pixel. Those that belong to no visible pixel do not exist.
        private double GetSample(int[] plane, int x, int y)
        {
            var (columns, rows) = (_format.Subsampling != ChromaSubsampling.Chroma444 ? 2 : 1, _format.Subsampling == ChromaSubsampling.Chroma420 ? 2 : 1);
            var column = columns == 1 ? x : (x - (_format.ChromaPosition == ChromaPosition.Center ? 0.5 : 0)) / 2;
            var row = rows == 1 ? y : (y - (_format.ChromaPosition == ChromaPosition.TopLeft ? 0 : 0.5)) / 2;
            var (left, top) = ((int)Math.Floor(column), (int)Math.Floor(row));
            var (partX, partY) = (column - left, row - top);
            return (Get(left, top) * (1 - partX) + Get(left + 1, top) * partX) * (1 - partY) + (Get(left, top + 1) * (1 - partX) + Get(left + 1, top + 1) * partX) * partY;

            double Get(int x, int y) => plane[Math.Clamp(y, _visible.Top / rows, (_visible.Bottom - 1) / rows) * _chromaSize.Width + Math.Clamp(x, _visible.Left / columns, (_visible.Right - 1) / columns)];
        }
    }
}
