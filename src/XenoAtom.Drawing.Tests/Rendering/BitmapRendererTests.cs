using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors;

/// <summary>Draws pictures into memory: what it writes, what it leaves as it is, and how it uses the memory.</summary>
[TestClass]
public sealed class BitmapRendererTests
{
    private const BitmapFormat Rgba = BitmapFormat.Rgba8Srgb;

    private readonly BitmapRenderer _renderer = new();
    private readonly PictureRecorder _recorder = new();

    [TestMethod]
    public void ContinuedSource_ChangesFaintPixelsAndKeepsTheBytesBesideThem()
    {
        // Even red 20 at alpha 1 must replace black at alpha 1. In linear light the difference is less than 1/32768.
        foreach (var format in Enum.GetValues<BitmapFormat>())
        {
            foreach (var alpha in format.HasAlpha ? Enum.GetValues<BitmapAlpha>() : [BitmapAlpha.Opaque])
            {
                var name = $"{format}, {alpha}";
                var length = format.BytesPerPixel;
                var pixels = new byte[3 * length];
                // Colors behind zero alpha, or spare bits in the opaque formats, must stay as the caller wrote them.
                pixels[0] = 37;
                pixels[2 * length] = 53;
                ColorKernels.Write([Color.FromSrgb(0, 0, 0, 1)], format, alpha, pixels.AsSpan(length, length));
                var expected = (byte[])pixels.Clone();
                var source = Color.FromSrgb(alpha == BitmapAlpha.Straight ? (byte)20 : (byte)255, 0, 0, 1);
                var stored = alpha == BitmapAlpha.Opaque ? Color.FromLinear(source.ToPremultiplied() with { W = 1 }) : source;
                ColorKernels.Write([stored], format, alpha, expected.AsSpan(length, length));
                Assert.IsFalse(pixels.AsSpan().SequenceEqual(expected), name);
                _recorder.Clear();
                using (_recorder.Clip(new RectF64(1, 0, 2, 1)))
                using (_recorder.Layer(new LayerOptions { BlendMode = BlendMode.Source }))
                {
                    _recorder.FillRect(new(1, 0, 2, 1), source);
                }
                var target = new BitmapSpan(new(3, 1), format, alpha, pixels, pixels.Length);
                Assert.AreEqual(default(RenderResult), _renderer.Render(target, _recorder, new RenderOptions { ContinuesTarget = true }));
                CollectionAssert.AreEqual(expected, pixels, name);
            }
        }
    }

    [TestMethod]
    public void ContinuedSourceOver_KeepsAFaintEdgeWithOrWithoutAModeBesideIt()
    {
        // A little red over black. Neither its alpha nor the premultiplied difference reaches 1/32768.
        var options = new RenderOptions { ContinuesTarget = true };
        foreach (var split in new[] { false, true })
        {
            var target = new WritableBitmap(new(3, 1), Rgba, BitmapAlpha.Straight);
            target.Write(new(0, 0, 2, 1), [0, 0, 0, 1, 37, 1, 2, 0], 8);
            _recorder.Clear();
            _recorder.FillRect(new(0, 0, 0.007, 1), Color.FromSrgb(255, 0, 0, 1));
            if (split)
            {
                Assert.AreEqual(default(RenderResult), _renderer.Render(target, _recorder.Finish(), options));
            }
            _recorder.ClearRect(new(2, 0, 3, 1));
            Assert.AreEqual(default(RenderResult), _renderer.Render(target, _recorder, options));
            var bitmap = target.ToBitmap();
            Assert.AreEqual(new ColorRgba8(20, 0, 0, 1), GetPixel(bitmap, 0, 0));
            Assert.AreEqual(new ColorRgba8(37, 1, 2, 0), GetPixel(bitmap, 1, 0));
        }
    }

    [TestMethod]
    [DataRow(BitmapAlpha.Straight, true)]
    [DataRow(BitmapAlpha.Straight, false)]
    [DataRow(BitmapAlpha.PremultipliedLinear, true)]
    [DataRow(BitmapAlpha.PremultipliedLinear, false)]
    public void ContinuedSource_KeepsSmallHalfFloats(BitmapAlpha alpha, bool replace)
    {
        const float faint = 1f / 65536;
        var target = new WritableBitmap(new(1, 1), BitmapFormat.RgbaF16Linear, alpha);
        using (replace ? _recorder.Layer(new LayerOptions { BlendMode = BlendMode.Source }) : default)
        {
            _recorder.FillRect(new(0, 0, 1, 1), Colors.Red.WithAlpha(faint));
        }
        Assert.AreEqual(default(RenderResult), _renderer.Render(target, _recorder, new RenderOptions { ContinuesTarget = true }));
        var pixel = MemoryMarshal.Cast<byte, Half>(target.ToBitmap().Pixels);
        Assert.AreEqual((Half)faint, pixel[3]);
        Assert.AreEqual((Half)(alpha == BitmapAlpha.Straight ? 1 : faint), pixel[0]);
    }

    [TestMethod]
    public void ContinuedErase_OnAnOpaqueBitmapLeavesTheColorOverBlack()
    {
        var target = new WritableBitmap(new(2, 1), Rgba, BitmapAlpha.Opaque);
        target.Write(new(0, 0, 2, 1), [255, 255, 255, 255, 255, 255, 255, 255], 8);
        _recorder.ClearRect(new(0, 0, 1.5, 1));
        using (_recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOver }))
        {
            _recorder.FillRect(new(0, 0, 2, 1), Colors.Red);
        }
        var options = new RenderOptions { ContinuesTarget = true, BlendSpace = BlendSpace.EncodedSrgb };
        Assert.AreEqual(default(RenderResult), _renderer.Render(target, _recorder, options));
        Assert.AreEqual("000000FF808080FF", Convert.ToHexString(target.ToBitmap().Pixels));
    }

    [TestMethod]
    public void ToBitmap_HasAStraightAlpha()
    {
        // A quarter of the first pixel, then a half of the next ones. The color stays the same, also where little is left of it.
        _recorder.FillRect(new(0.5, 0.5, 10, 10), Color.FromSrgb(200, 100, 50));
        var bitmap = _recorder.Finish().ToBitmap(new(40, 20));
        Assert.AreEqual((new Size32(40, 20), Rgba, BitmapAlpha.Straight), (bitmap.Size, bitmap.Format, bitmap.Alpha));
        Assert.AreEqual(new ColorRgba8(200, 100, 50, 64), GetPixel(bitmap, 0, 0));
        Assert.AreEqual(new ColorRgba8(200, 100, 50, 128), GetPixel(bitmap, 5, 0));
        Assert.AreEqual(new ColorRgba8(200, 100, 50, 255), GetPixel(bitmap, 9, 9));
        Assert.AreEqual(default, GetPixel(bitmap, 10, 9));
        Assert.AreEqual(default, GetPixel(bitmap, 39, 19));
    }

    [TestMethod]
    public void ToBitmap_IsOpaque_IfAllPixelsAre()
    {
        _recorder.FillRect(new(0, 0, 40, 20), Colors.White);
        _recorder.FillEllipse(new(3, 3, 30, 18), Color.FromSrgb(200, 100, 50, 128));
        var picture = _recorder.Finish();
        Assert.AreEqual(BitmapAlpha.Opaque, picture.ToBitmap(new(40, 20)).Alpha);
        Assert.AreEqual(BitmapAlpha.Straight, picture.ToBitmap(new(41, 20)).Alpha);
    }

    [TestMethod]
    public void HalfOfWhiteOverBlack_IsHalfOfTheLight()
    {
        _recorder.FillRect(new(0, 0, 4, 4), Colors.Black);
        _recorder.FillRect(new(0, 0, 4, 4), Colors.White.WithAlpha(0.5f));
        Assert.AreEqual(new ColorRgba8(188, 188, 188), GetPixel(_recorder.Finish().ToBitmap(new(4, 4)), 1, 1));
    }

    [TestMethod]
    public void ARecorder_GivesTheBitmapOfItsPicture()
    {
        var options = new RenderOptions { Transform = Matrix3x2F64.CreateScale(2), Background = Colors.White };
        _recorder.FillEllipse(new(0.5, 0, 7, 4), Colors.Red.WithAlpha(0.5));
        _recorder.Layer(0.5); // It is still open
        _recorder.FillRect(new(2, 1, 5, 9), Colors.Blue);
        _recorder.FillRect(new(4, 1, 6, 9), Colors.Gold);
        var (bitmap, large) = (_recorder.ToBitmap(new(8, 4)), _recorder.ToBitmap(new(16, 9), options));
        Assert.AreEqual((new Size32(8, 4), new Size32(16, 9), BitmapAlpha.Straight, BitmapAlpha.Opaque), (bitmap.Size, large.Size, bitmap.Alpha, large.Alpha));

        var picture = _recorder.Finish();
        CollectionAssert.AreEqual(picture.ToBitmap(new(8, 4)).Pixels.ToArray(), bitmap.Pixels.ToArray());
        CollectionAssert.AreEqual(picture.ToBitmap(new(16, 9), options).Pixels.ToArray(), large.Pixels.ToArray());
    }

    [TestMethod]
    [DataRow(0.0, BlendMode.SourceOver)]
    [DataRow(1.0, BlendMode.Clear)]
    [DataRow(1.0, BlendMode.Destination)]
    public void AnOpenLayerThatIsNotDrawn_DoesNotReadItsImages(double opacity, BlendMode mode)
    {
        var image = new WritableBitmap(new(4, 4), Rgba, BitmapAlpha.Opaque);
        _recorder.Layer(new LayerOptions { Opacity = opacity, BlendMode = mode });
        _recorder.DrawImage(image, new(0, 0, 4, 4));
        using (image.LockWrite())
        {
            Assert.AreEqual(default, GetPixel(_recorder.ToBitmap(new(4, 4)), 1, 1));
        }
        Assert.IsTrue(_recorder.Finish().ToBitmap(new(4, 4)).Pixels.IndexOfAnyExcept((byte)0) < 0);
    }

    [TestMethod]
    public void EncodedBlendSpace_MixesTheNumbers()
    {
        _recorder.FillRect(new(0, 0, 4.5, 4), Colors.White.WithAlpha(0.5f));
        var options = new RenderOptions { BlendSpace = BlendSpace.EncodedSrgb };
        var target = new WritableBitmap(new(8, 4), Rgba, BitmapAlpha.Opaque);
        _renderer.Render(target, _recorder, options);
        var bitmap = target.ToBitmap();
        Assert.AreEqual(128, GetPixel(bitmap, 1, 1).R);
        Assert.AreEqual(64, GetPixel(bitmap, 4, 1).R);
        Assert.AreEqual(0, GetPixel(bitmap, 5, 1).R);

        // The same if what is below is in the picture.
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 8, 4), Colors.Black);
        recorder.Draw(_recorder.Finish());
        CollectionAssert.AreEqual(bitmap.Pixels.ToArray(), recorder.Finish().ToBitmap(new(8, 4), options).Pixels.ToArray());
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void CellsWithOneColorInARow_HaveTheSamePixels(BlendSpace space)
    {
        // One pixel stands for a row or a column of a cell where only straight sides go through it. A small triangle in each cell with the color of the
        // background changes nothing, but then all pixels are computed.
        var size = new Size32(150, 90);
        var triangles = new PathBuilder();
        for (var i = 0; i < 60; i++)
        {
            triangles.MoveTo(new(i % 10 * 16 + 2, i / 10 * 16 + 3)).LineTo(new(i % 10 * 16 + 9, i / 10 * 16 + 5)).LineTo(new(i % 10 * 16 + 5, i / 10 * 16 + 12)).Close();
        }
        var path = triangles.Build();
        var random = new RandomNumbers(8);
        BitmapFormat[] formats = [Rgba, BitmapFormat.Rgb10Srgb, BitmapFormat.RgbaF16Linear];
        for (var i = 0; i < 300; i++)
        {
            var seed = random.NextInt(int.MaxValue);
            var options = new RenderOptions { BlendSpace = space, Background = i % 2 == 0 ? Colors.White : Colors.Black };
            WritableBitmap expected = new(size, formats[i % 3], BitmapAlpha.Opaque), actual = new(size, formats[i % 3], BitmapAlpha.Opaque);
            _recorder.Clear();
            DrawSides(_recorder, new(seed));
            _renderer.Render(actual, _recorder, options);
            _recorder.Clear();
            _recorder.Fill(path, options.Background.Value);
            DrawSides(_recorder, new(seed));
            _renderer.Render(expected, _recorder, options);
            var expectedPixels = expected.ToBitmap().Pixels;
            var first = expectedPixels.CommonPrefixLength(actual.ToBitmap().Pixels);
            Assert.AreEqual(expectedPixels.Length, first, $"Picture {i}: byte {first} of {expectedPixels.Length}");
        }

        // Cards, frames and lines, in each other, with fractions of pixels or without.
        static void DrawSides(PictureRecorder recorder, RandomNumbers random)
        {
            for (var i = 2 + random.NextInt(12); i > 0; i--)
            {
                // A wide stroke covers some cells completely, and only a part of others in the same row.
                var rect = RectF64.FromSize(random.Next(-40, 120), random.Next(-40, 70), random.Next(0.2, 200), random.Next(0.2, 150));
                var stroke = new Stroke(random.Next(0.2, random.NextInt(2) == 0 ? 8 : 60));
                rect = random.NextInt(3) switch
                {
                    0 => new(Math.Floor(rect.Left), Math.Floor(rect.Top), Math.Ceiling(rect.Right), Math.Ceiling(rect.Bottom)),
                    1 => new(rect.Left, rect.Top, rect.Left + 300, rect.Top + random.Next(0.2, 2)),
                    _ => rect,
                };
                var color = Color.FromSrgb((byte)random.NextInt(256), (byte)random.NextInt(256), (byte)random.NextInt(256)).WithAlpha(random.NextInt(2) == 0 ? 1 : random.Next(0, 1));
                var shape = new RoundedRectF64(rect, random.Next(0, 12));
                switch (random.NextInt(4))
                {
                    case 0:
                        recorder.FillRect(rect, color);
                        break;
                    case 1:
                        recorder.FillRoundedRect(shape, color);
                        break;
                    case 2:
                        recorder.StrokeRoundedRect(shape, stroke, color);
                        break;
                    default:
                        recorder.StrokeRoundedRect(shape, stroke, color, Matrix3x2F64.CreateScale(random.Next(-1.5, 1.5), random.Next(-1.5, 1.5)));
                        break;
                }
            }
        }
    }

    [TestMethod]
    [DataRow(12)]
    [DataRow(40)]
    public void WideFrameOverARect_HasNothingInItsMiddle(double width)
    {
        // The left side of the wide frame covers a whole cell. In the next cells of the same row, only its upper side is there.
        _recorder.FillRect(new(-5, 20.5, 300, 200), Color.FromSrgb(200, 40, 40));
        _recorder.StrokeRoundedRect(new RoundedRectF64(new RectF64(10, 4, 250, 150), 0), new Stroke(width), Colors.Blue.WithAlpha(0.5));
        var bitmap = _recorder.ToBitmap(new(256, 64), new RenderOptions { Background = Colors.White });
        for (var x = 36; x < 230; x++)
        {
            Assert.AreEqual("C82828FF", Convert.ToHexString(bitmap.Pixels.Slice((28 * 256 + x) * 4, 4)), $"Pixel {x}");
        }
    }

    [TestMethod]
    public void PixelsThatNothingTouches_KeepTheirBytes()
    {
        // Also a color behind an alpha of 0, in cells that something touches and in others, and what is between two rows.
        const int width = 50, height = 40, stride = 210;
        var pixels = new byte[stride * height];
        new Random(1).NextBytes(pixels);
        for (var i = 3; i < pixels.Length; i += 8)
        {
            pixels[i] = 0;
        }
        var expected = pixels.ToArray();
        _recorder.FillEllipse(new(10.5, 4.25, 30, 20), Color.FromSrgb(10, 200, 30, 180));
        _renderer.Render(new BitmapSpan(new(width, height), Rgba, BitmapAlpha.Straight, pixels, stride), _recorder, default);
        var changes = 0;
        for (var i = 0; i < pixels.Length; i++)
        {
            int x = i % stride / 4, y = i / stride;
            if (x is < 10 or >= 30 || y is < 4 or >= 20)
            {
                Assert.AreEqual(expected[i], pixels[i], $"Byte {i} in row {y}");
            }
            changes += expected[i] != pixels[i] ? 1 : 0;
        }
        Assert.IsGreaterThan(500, changes);
    }

    [TestMethod]
    public void BitmapSpan_ShortConstructorAndGetRow()
    {
        var tight = new byte[3 * 2 * 4];
        for (var i = 0; i < tight.Length; i++)
        {
            tight[i] = (byte)i;
        }
        var span = new BitmapSpan(new(3, 2), Rgba, BitmapAlpha.Opaque, tight);
        Assert.AreEqual(12, span.Stride);
        Assert.IsTrue(span.GetRow(0).SequenceEqual(tight.AsSpan(0, 12)));
        Assert.IsTrue(span.GetRow(1).SequenceEqual(tight.AsSpan(12, 12)));

        // Strided buffer whose last row has no padding bytes after its pixels
        var strided = new byte[16 + 12];
        for (var i = 0; i < strided.Length; i++)
        {
            strided[i] = (byte)(100 + i);
        }
        var padded = new BitmapSpan(new(3, 2), Rgba, BitmapAlpha.Opaque, strided, 16);
        Assert.IsTrue(padded.GetRow(0).SequenceEqual(strided.AsSpan(0, 12)));
        Assert.IsTrue(padded.GetRow(1).SequenceEqual(strided.AsSpan(16, 12)));

        try
        {
            padded.GetRow(-1);
            Assert.Fail("Expected ArgumentOutOfRangeException.");
        }
        catch (ArgumentOutOfRangeException)
        {
        }
        try
        {
            padded.GetRow(2);
            Assert.Fail("Expected ArgumentOutOfRangeException.");
        }
        catch (ArgumentOutOfRangeException)
        {
        }
    }

    [TestMethod]
    public void PixelsBesideSlantedEdges_KeepTheirBytes()
    {
        // A tile has pixels beside the shape too, and there its edges add up to almost nothing. A color behind an alpha of 0 must survive that.
        const int width = 64, height = 48;
        var random = new RandomNumbers(6);
        var before = new ColorRgba8(250, 120, 60, 0);
        var pixels = new ColorRgba8[width * height];
        var points = new PointF64[3];
        var count = 0;
        for (var i = 0; i < 300; i++)
        {
            foreach (ref var point in points.AsSpan())
            {
                point = new(random.Next(-5, width + 5), random.Next(-5, height + 5));
            }
            _recorder.Clear();
            _recorder.Fill(new PathBuilder().AddPolygon(points).Build(), FillRule.NonZero, Color.FromSrgb(10, 200, 30));
            pixels.AsSpan().Fill(before);
            _renderer.Render(new BitmapSpan(new(width, height), Rgba, BitmapAlpha.Straight, MemoryMarshal.AsBytes(pixels.AsSpan()), width * 4), _recorder, default);
            for (var pixel = 0; pixel < pixels.Length; pixel++)
            {
                if (IsBeside(pixel % width, pixel / width))
                {
                    Assert.AreEqual(before, pixels[pixel], $"Triangle {i}, pixel {pixel % width}, {pixel / width}");
                    count++;
                }
            }
        }
        Assert.IsGreaterThan(100_000, count);

        // Whether a whole pixel is at the other side of one of the edges. The lines are rounded, so not if it almost touches one.
        bool IsBeside(int x, int y)
        {
            for (var i = 0; i < 3; i++)
            {
                var (from, to, other) = (points[i], points[(i + 1) % 3], points[(i + 2) % 3]);
                double normalX = to.Y - from.Y, normalY = from.X - to.X;
                if (normalX * (other.X - from.X) + normalY * (other.Y - from.Y) > 0)
                {
                    (normalX, normalY) = (-normalX, -normalY);
                }
                var nearest = normalX * (x + (normalX > 0 ? 0 : 1) - from.X) + normalY * (y + (normalY > 0 ? 0 : 1) - from.Y);
                if (nearest > Math.Sqrt(normalX * normalX + normalY * normalY) / 256)
                {
                    return true;
                }
            }
            return false;
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void OpaquePixelsOfSomebodyElse_CanHaveAnyAlpha(BlendSpace blendSpace)
    {
        // Shared memory of a window often has a 0 there.
        _recorder.FillEllipse(new(1, 1, 19, 15), Color.FromSrgb(10, 200, 30, 180));
        byte[] expected = Draw(255), pixels = Draw(0);
        for (var i = 0; i < pixels.Length; i++)
        {
            var isDrawn = pixels[i | 3] != 0;
            Assert.AreEqual(i % 4 == 3 && !isDrawn ? 0 : expected[i], pixels[i], $"Byte {i}");
        }
        Assert.AreEqual(255, pixels[(8 * 20 + 10) * 4 + 3]);
        Assert.AreEqual(0, pixels[3]);

        byte[] Draw(byte alpha)
        {
            var result = new byte[20 * 16 * 4];
            MemoryMarshal.Cast<byte, ColorRgba8>(result).Fill(new(250, 120, 60, alpha));
            _renderer.Render(new BitmapSpan(new(20, 16), BitmapFormat.Bgra8Srgb, BitmapAlpha.Opaque, result, 80), _recorder, new RenderOptions { BlendSpace = blendSpace });
            return result;
        }
    }

    [TestMethod]
    public void AllFormats_HaveTheSameColors()
    {
        // Opaque cells, cells with edges, and what is drawn over the pixels below.
        _recorder.FillRect(new(0, 0, 40, 30), Color.FromSrgb(200, 100, 50));
        _recorder.FillEllipse(new(3, 3, 60, 50), Color.FromSrgb(20, 180, 220, 150));
        var picture = _recorder.Finish();
        var size = new Size32(70, 53);
        var reference = Draw(BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight);
        foreach (var format in Enum.GetValues<BitmapFormat>())
        {
            foreach (var alpha in format.HasAlpha ? Enum.GetValues<BitmapAlpha>() : [BitmapAlpha.Opaque])
            {
                var expected = alpha == BitmapAlpha.Opaque ? Draw(BitmapFormat.RgbaF16Linear, alpha).ConvertTo(format) : reference.ConvertTo(format, alpha);
                var bitmap = Draw(format, alpha);
                for (var i = 0; i < expected.Pixels.Length; i += format.BytesPerPixel)
                {
                    var (left, right) = (Read(expected, i), Read(bitmap, i));
                    for (var channel = 0; channel < left.Length; channel++)
                    {
                        Assert.AreEqual(left[channel], right[channel], format.IsLinear ? 0.002 : 1, $"{format}, {alpha}, pixel {i / format.BytesPerPixel}, channel {channel}");
                    }
                }
            }
        }

        Bitmap Draw(BitmapFormat format, BitmapAlpha alpha)
        {
            var target = new WritableBitmap(size, format, alpha);
            _renderer.Render(target, picture);
            return target.ToBitmap();
        }

        static double[] Read(Bitmap bitmap, int index)
        {
            var pixel = bitmap.Pixels[index..];
            switch (bitmap.Format)
            {
                case BitmapFormat.Rgb10Srgb:
                    var bits = MemoryMarshal.Read<uint>(pixel);
                    return [bits & 1023, bits >> 10 & 1023, bits >> 20 & 1023, bits >> 30];
                case BitmapFormat.RgbaF16Linear:
                    return [.. MemoryMarshal.Cast<byte, Half>(pixel[..8]).ToArray().Select(half => (double)half)];
                default:
                    return [.. pixel[..bitmap.Format.BytesPerPixel].ToArray().Select(value => (double)value)];
            }
        }
    }

    [TestMethod]
    [DataRow(BitmapAlpha.PremultipliedLinear, BlendSpace.Linear)]
    [DataRow(BitmapAlpha.Straight, BlendSpace.Linear)]
    [DataRow(BitmapAlpha.Opaque, BlendSpace.EncodedSrgb)]
    public void ColorsThatAreTooBright_StayNumbers(BitmapAlpha alpha, BlendSpace blendSpace)
    {
        // The next frame reads what this one has written. An infinite number below something transparent would be no number.
        var target = new WritableBitmap(new(40, 20), BitmapFormat.RgbaF16Linear, alpha);
        var options = new RenderOptions { BlendSpace = blendSpace };
        _recorder.FillRect(new(0, 0, 20, 20), Color.FromLinear(1e6f, 65530, 2, 1));
        _recorder.FillRect(new(20, 0, 39.5, 20), Color.FromLinear(1e6f, 65530, 2, 1));
        _renderer.Render(target, _recorder, options);
        _recorder.Clear();
        _recorder.FillEllipse(new(2, 2, 38, 18), Colors.White.WithAlpha(0.25f));
        _renderer.Render(target, _recorder, options);
        var pixels = MemoryMarshal.Cast<byte, Half>(target.ToBitmap().Pixels).ToArray();
        Assert.IsTrue(pixels.All(Half.IsFinite));
        Assert.AreEqual(((Half)65504, (Half)65504, (Half)2), (pixels[0], pixels[1], pixels[2]));
        if (blendSpace == BlendSpace.Linear)
        {
            Assert.AreEqual(49128, (double)pixels[(10 * 40 + 20) * 4], 32);
        }
    }

    [TestMethod]
    public void TargetsWithMultipliedNumbers_HaveTheSameColors()
    {
        // As windows and canvases have them. The other way to the same pixels is a target with floats, which is converted at the end.
        Size32 size = new(90, 70);
        var random = new RandomNumbers(8);
        for (var i = 0; i < 60; i++)
        {
            var left = random.Next(0, 90);
            var color = Color.FromEncodedSrgb(random.Next(0, 1), random.Next(0, 1), random.Next(0, 1), random.NextInt(3) == 0 ? 1 : random.Next(0, 1));
            _recorder.FillEllipse(new(left - 12, i - 5, left + 12, i + 15), color);
        }
        var below = TestImages.CreateSmooth(new Random(3), size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        foreach (var format in (BitmapFormat[])[BitmapFormat.Rgba8Srgb, BitmapFormat.Bgra8Srgb, BitmapFormat.Rgba8DisplayP3, BitmapFormat.RgbaF16Linear])
        {
            foreach (var blendSpace in Enum.GetValues<BlendSpace>())
            {
                foreach (var isAbovePixels in (bool[])[false, true])
                {
                    var options = new RenderOptions { BlendSpace = blendSpace };
                    var target = Create(format, BitmapAlpha.PremultipliedEncoded);
                    var reference = Create(BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear);
                    _renderer.Render(target, _recorder, options);
                    _renderer.Render(reference, _recorder, options);
                    var (actual, expected) = (target.ToBitmap(), reference.ToBitmap().ConvertTo(format, BitmapAlpha.PremultipliedEncoded));
                    if (format == BitmapFormat.RgbaF16Linear)
                    {
                        TestImages.AssertEqual(expected, new Bitmap(size, format, BitmapAlpha.PremultipliedEncoded, actual.Pixels));
                        continue;
                    }
                    for (var j = 0; j < expected.Pixels.Length; j++)
                    {
                        Assert.IsLessThanOrEqualTo(1, Math.Abs(expected.Pixels[j] - actual.Pixels[j]), $"{format}, {blendSpace}, above pixels: {isAbovePixels}, byte {j}: {actual.Pixels[j]} instead of {expected.Pixels[j]}");
                    }

                    WritableBitmap Create(BitmapFormat format, BitmapAlpha alpha) => isAbovePixels ? new(below.ConvertTo(format, alpha)) : new(size, format, alpha);
                }
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AProductOfEncodedNumbers_CannotExceedTheAlpha(bool withMode)
    {
        // The red and blue of this source add more light than white at its alpha.
        var source = new Bitmap(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear, [200, 20, 230, 100]);
        _recorder.DrawImage(source, new(0, 0, 1, 1));
        if (withMode)
        {
            _recorder.ClearRect(new(1, 0, 2, 1));
        }
        foreach (var format in (BitmapFormat[])[BitmapFormat.Rgba8Srgb, BitmapFormat.Bgra8Srgb])
        {
            var target = new WritableBitmap(new(2, 1), format, BitmapAlpha.PremultipliedEncoded);
            _renderer.Render(target, _recorder, new RenderOptions { ContinuesTarget = true, BlendSpace = BlendSpace.EncodedSrgb });
            var expected = source.ConvertTo(format, BitmapAlpha.PremultipliedEncoded);
            CollectionAssert.AreEqual(expected.Pixels.ToArray(), target.ToBitmap().Pixels[..4].ToArray());
        }
    }

    [TestMethod]
    public void ContinuedEncodedTarget_KeepsProductsBetweenDraws()
    {
        var options = new RenderOptions { ContinuesTarget = true, BlendSpace = BlendSpace.EncodedSrgb };
        foreach (var format in (BitmapFormat[])[BitmapFormat.Rgba8Srgb, BitmapFormat.Bgra8Srgb])
        {
            foreach (var withMode in new[] { false, true })
            {
                var target = new WritableBitmap(new(2, 1), format, BitmapAlpha.PremultipliedEncoded);
                _recorder.Clear();
                _recorder.FillRect(new(0, 0, 2, 1), Colors.Red.WithAlpha(0.5));
                _renderer.Render(target, _recorder, options);
                _recorder.Clear();
                _recorder.FillRect(new(0, 0, 1, 1), Colors.Blue.WithAlpha(0.5));
                if (withMode)
                {
                    _recorder.ClearRect(new(1, 0, 2, 1));
                }
                _renderer.Render(target, _recorder, options);
                var pixels = target.ToBitmap().ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded).Pixels;
                Assert.AreEqual(withMode ? "400080C000000000" : "400080C080000080", Convert.ToHexString(pixels), $"{format}, mode {withMode}");
            }
        }
    }

    [TestMethod]
    public void PixelsWithMoreColorThanAlpha_AreCutOff()
    {
        // Such a pixel is no color. As in an image, no number of it is larger than its alpha.
        foreach (var format in (BitmapFormat[])[BitmapFormat.Rgba8Srgb, BitmapFormat.Bgra8Srgb, BitmapFormat.Rgba8DisplayP3])
        {
            foreach (var blendSpace in Enum.GetValues<BlendSpace>())
            {
                byte[] wrong = [255, 0, 255, 0, 200, 30, 9, 100], right = [0, 0, 0, 0, 100, 30, 9, 100];
                // Black adds no red in either space. Even the green of sRGB has red in Display P3.
                _recorder.FillRect(new(0, 0, 2, 1), Colors.Black.WithAlpha(0.5));
                foreach (var pixels in new[] { wrong, right })
                {
                    _renderer.Render(new BitmapSpan(new(2, 1), format, BitmapAlpha.PremultipliedEncoded, pixels, 8), _recorder, new RenderOptions { BlendSpace = blendSpace });
                }
                _recorder.Clear();
                CollectionAssert.AreEqual(right, wrong, $"{format}, {blendSpace}: {string.Join(' ', wrong)} instead of {string.Join(' ', right)}");
                Assert.AreEqual(0, wrong[0]);
            }
        }
    }

    [TestMethod]
    public void Render_WithoutOptions_IsTheDefault()
    {
        _recorder.FillEllipse(new(2, 1, 18.5, 9), Color.FromSrgb(200, 100, 50, 128));
        var expected = new byte[20 * 10 * 4];
        _renderer.Render(GetSpan(expected), _recorder, default);
        Assert.IsTrue(expected.Contains((byte)200));

        var pixels = new byte[expected.Length];
        _renderer.Render(GetSpan(pixels), _recorder);
        CollectionAssert.AreEqual(expected, pixels);
        var target = new WritableBitmap(new(20, 10), Rgba, BitmapAlpha.Straight);
        _renderer.Render(target, _recorder);
        CollectionAssert.AreEqual(expected, target.ToBitmap().Pixels.ToArray());

        var picture = _recorder.Finish();
        Array.Clear(pixels);
        _renderer.Render(GetSpan(pixels), picture);
        CollectionAssert.AreEqual(expected, pixels);
        target = new WritableBitmap(new(20, 10), Rgba, BitmapAlpha.Straight);
        _renderer.Render(target, picture);
        CollectionAssert.AreEqual(expected, target.ToBitmap().Pixels.ToArray());

        static BitmapSpan GetSpan(byte[] pixels) => new(new(20, 10), Rgba, BitmapAlpha.Straight, pixels, 20 * 4);
    }

    [TestMethod]
    public void WritableBitmap_ChangesWhereSomethingIsDrawn()
    {
        var target = new WritableBitmap(new(100, 80), Rgba, BitmapAlpha.Straight);
        var revision = target.Revision;
        _renderer.Render(target, Picture.Empty);
        _recorder.FillRect(new(200, 0, 300, 10), Colors.White);
        _renderer.Render(target, _recorder, default);
        Assert.AreEqual(revision, target.Revision);

        _recorder.FillEllipse(new(20.5, 10, 40, 30.5), Colors.White);
        _renderer.Render(target, _recorder, default);
        using var reader = target.LockRead();
        Assert.AreEqual(revision + 1, reader.Revision);
        Assert.AreEqual(new Rect32(20, 10, 40, 31), reader.GetChangesSince(revision));
    }

    [TestMethod]
    public void WritableBitmap_ThatThisThreadWrites_IsRefused()
    {
        var target = new WritableBitmap(new(10, 10), Rgba, BitmapAlpha.Straight);
        _recorder.FillRect(new(0, 0, 5, 5), Colors.White);
        using (target.LockWrite())
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => _renderer.Render(target, _recorder, default));
        }
        _renderer.Render(target, _recorder, default);
        Assert.AreEqual(Colors.White, (Color)GetPixel(target.ToBitmap(), 4, 4));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(1, true)]
    [DataRow(2, true)]
    [DataRow(3, true)]
    [DataRow(4, true)]
    [DataRow(5, true)]
    public void LittleMemory_GivesTheSamePixels(int limit, bool hasClips = false)
    {
        // Each of the four limits divides the area into two parts first, then into more and more of them, down to single cells. Every byte is the
        // same, also where contours overlap, and in curves and dashes that go through many parts. The last case has too many shapes for the whole
        // area, and then too many edges for each half of it. The edges of clips have a limit of the same size. Each part has its own background.
        DrawRandomShapes(new(3), 300, hasClips);
        var options = new RenderOptions { Background = hasClips ? Colors.Teal.WithAlpha(0.3f) : null };
        var target = new WritableBitmap(new(300, 200), Rgba, BitmapAlpha.Straight);
        _renderer.Render(target, _recorder, options);
        var expected = target.ToBitmap().Pixels.ToArray();

        var view = new Rect32(0, 0, 300, 200);
        var frame = new CellFrame(CellLimits.Default);
        Assert.IsTrue(frame.TryBuildCells(_recorder.Content, Matrix3x2F64.Identity, view, view, isEncoded: false, isClipped: true, ditheredBits: 8, default, isLimited: false));

        Assert.IsTrue(hasClips ? frame.Clips.Count > 100 : frame.Clips.Count == 2, $"{frame.Clips.Count} clips");
        var edgeCount = Enumerable.Range(0, frame.Batch.Count).Sum(i => frame.Batch.GetResult(i).Edges.Length);

        // Too many shapes divide the columns first, so these parts have several rows. There are many paths in them, and no tiles beside them.
        var half = new CellFrame(CellLimits.Default);
        Assert.IsTrue(half.TryBuildCells(_recorder.Content, Matrix3x2F64.Identity, new(0, 0, 160, 200), view, isEncoded: false, isClipped: true, ditheredBits: 8, default, isLimited: false));
        Assert.IsLessThan(frame.Items.Count, half.Items.Count);
        Assert.IsGreaterThan(50, half.Batch.Count);
        Assert.IsFalse(Enumerable.Range(0, half.Batch.Count).Any(i => half.Batch.GetResult(i).Tiles.ToArray().Any(tile => half.Batch.GetResult(i).Origin.X + tile.Column * 16 >= 160)));

        foreach (var divisor in (int[])[1, 2, 5, 20])
        {
            var limits = CellLimits.Default with { Divisions = int.MaxValue };
            limits = limit switch
            {
                1 => limits with { Items = Math.Max(frame.Items.Count / divisor, 250) }, // Each cell has fewer, and a place for the colors of its gradients
                2 => limits with { Edges = edgeCount / divisor },
                3 => limits with { RowItems = Math.Max((frame.RowItems.Count - 1) / divisor, 200) },
                4 => limits with { Entries = 800 / divisor },
                _ => limits with { Items = frame.Items.Count, Edges = edgeCount / 2 / divisor },
            };
            target = new WritableBitmap(new(300, 200), Rgba, BitmapAlpha.Straight);
            var result = new BitmapRenderer(limits).Render(target, _recorder, options);
            CollectionAssert.AreEqual(expected, target.ToBitmap().Pixels.ToArray(), $"{limits}");
            if (!hasClips)
            {
                Assert.AreEqual(default, result); // A clip without a place counts, also if nothing in it can be seen
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ClipOfWholePixels_CutsWhatReachesOutOfIt(bool hasCorners)
    {
        // Its sides are in the middle of cells that everything here covers completely. Its corners are too far away for these pixels.
        var clip = new Rect32(20, 9, 70, 54);
        var turned = Matrix3x2F64.CreateRotation(0.3, new(50, 30));
        var path = new PathBuilder().AddPolygon(new(-50, -40), new(160, -20), new(150, 120), new(-60, 90)).Build();
        var image = new Bitmap(new(2, 2), Rgba, BitmapAlpha.Opaque, Enumerable.Repeat((byte)99, 16).ToArray());
        Action<PictureRecorder>[] draws =
        [
            recorder => recorder.FillRect(new(-10, -10, 120, 100), Colors.Teal),
            recorder => recorder.FillRect(new(-60, -60, 160, 120), Colors.Teal, turned),
            recorder => recorder.FillEllipse(new(-60, -60, 160, 120), Colors.Teal),
            recorder => recorder.FillRoundedRect(new(new(-60, -60, 160, 120), 10), Colors.Teal.WithAlpha(0.5), turned),
            recorder => recorder.Fill(path, Colors.Teal),
            recorder => recorder.Fill(path, new LinearGradient(new(0, 0), new(100, 0), Colors.Red, Colors.Blue)),
            recorder => recorder.StrokeLine(new(-50, 30), new(150, 32), new Stroke(70), Colors.Teal),
            recorder => recorder.Stroke(path, new Stroke(150), Colors.Teal),
            recorder => recorder.DrawImage(image, new RectF64(-10, -10, 120, 100)),
            recorder => recorder.DrawImage(image, new RectF64(-60, -60, 160, 120), turned),
        ];
        for (var i = 0; i < draws.Length; i++)
        {
            _recorder.Clear();
            draws[i](_recorder);
            var expected = _recorder.ToBitmap(new(100, 64));
            _recorder.Clear();
            using (_recorder.Clip(clip))
            using (hasCorners ? _recorder.Clip(new RoundedRectF64(new(20, -100, 70, 200), 20)) : default)
            {
                draws[i](_recorder);
            }
            var bitmap = _recorder.ToBitmap(new(100, 64));
            for (var y = 0; y < 64; y++)
            {
                for (var x = 0; x < 100; x++)
                {
                    Assert.AreEqual(clip.Contains(new Point32(x, y)) ? GetPixel(expected, x, y) : default, GetPixel(bitmap, x, y), $"Shape {i}, pixel {x}, {y}");
                }
            }
        }
    }

    [TestMethod]
    public void OpaqueShapeInAClip_HidesOnlyWhatTheClipShows()
    {
        // The first cell is cut by the corner of the clip, the next ones are completely inside, and the last ones are outside.
        _recorder.FillRect(new(0, 0, 96, 32), Color.FromSrgb(200, 0, 0));
        using (_recorder.Clip(new RoundedRectF64(new(0, 0, 64, 200), 10)))
        {
            _recorder.FillRect(new(-10, -10, 100, 100), Color.FromSrgb(0, 0, 200));
        }
        var bitmap = _recorder.Finish().ToBitmap(new(96, 32));
        Assert.AreEqual(new ColorRgba8(200, 0, 0), GetPixel(bitmap, 0, 0));
        Assert.AreEqual(new ColorRgba8(0, 0, 200), GetPixel(bitmap, 15, 15));
        Assert.AreEqual(new ColorRgba8(0, 0, 200), GetPixel(bitmap, 40, 20));
        Assert.AreEqual(new ColorRgba8(200, 0, 0), GetPixel(bitmap, 63, 0));
        Assert.AreEqual(new ColorRgba8(200, 0, 0), GetPixel(bitmap, 70, 20));
    }

    [TestMethod]
    public void OpaqueGradient_HidesWhatIsBelow()
    {
        // The first cells are covered completely, the others in part. What is above the gradient stays.
        _recorder.FillRect(new(0, 0, 64, 32), Colors.White);
        _recorder.FillRect(new(-5, -5, 40, 20), new LinearGradient(new(0, 0), new(64, 0), Color.FromSrgb(200, 0, 0), Color.FromSrgb(0, 0, 200)) { Interpolation = ColorSpace.EncodedSrgb });
        _recorder.FillRect(new(4, 4, 6, 6), Color.FromSrgb(0, 200, 0));
        var bitmap = _recorder.Finish().ToBitmap(new(64, 32));
        for (var y = 0; y < 32; y++)
        {
            for (var x = 0; x < 64; x++)
            {
                var pixel = GetPixel(bitmap, x, y);
                if (x is 4 or 5 && y is 4 or 5)
                {
                    Assert.AreEqual(new ColorRgba8(0, 200, 0), pixel);
                }
                else if (x < 40 && y < 20)
                {
                    // The pattern against bands moves a number by less than half a step before it is rounded.
                    var place = (x + 0.5) / 64;
                    Assert.AreEqual(200 * (1 - place), pixel.R, 1.01, $"Pixel {x}, {y}");
                    Assert.AreEqual(200 * place, pixel.B, 1.01, $"Pixel {x}, {y}");
                    Assert.AreEqual((0, 255), (pixel.G, pixel.A), $"Pixel {x}, {y}");
                }
                else
                {
                    Assert.AreEqual(new ColorRgba8(255, 255, 255), pixel, $"Pixel {x}, {y}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void SlowGradient_HasNoBands(BlendSpace blendSpace)
    {
        // Three steps of gray in 192 pixels. The mean of each 8 x 8 pixels is the exact gray, which a band is up to half a step away from.
        var gradient = new LinearGradient(new(0, 0), new(192, 0), Color.FromSrgb(100, 100, 100), Color.FromSrgb(103, 103, 103)) { Interpolation = ColorSpace.EncodedSrgb };
        _recorder.FillRect(new(0, 0, 192, 16), gradient);
        var bitmap = _recorder.Finish().ToBitmap(new(192, 16), new RenderOptions { BlendSpace = blendSpace });
        for (var block = 0; block < 48; block++)
        {
            var (left, top, sum) = (block % 24 * 8, block / 24 * 8, 0);
            for (var i = 0; i < 64; i++)
            {
                sum += GetPixel(bitmap, left + i % 8, top + i / 8).G;
            }
            Assert.AreEqual(100 + 3 * (left + 4) / 192.0, sum / 64.0, 0.05, $"Block {block}");
        }
    }

    [TestMethod]
    public void PatternAgainstBands_HasEachNumberOnce()
    {
        var numbers = Enumerable.Range(0, 64).Select(i => GradientKernels.GetPattern(i % 8, i / 8)).Order().ToArray();
        CollectionAssert.AreEqual(Enumerable.Range(0, 64).Select(i => (i - 31.5f) / 64).ToArray(), numbers);
    }

    [TestMethod]
    public void ManyStops_HaveTheColorsOfFew()
    {
        // More copies of the last stop change nothing, because two stops at the same place have no piece between them.
        GradientStop[] few = [new(0, Colors.Red), new(0.1, Colors.Lime), new(0.1, Colors.White), new(0.4, Colors.Blue), new(0.45, Colors.Gold.WithAlpha(0.3f)), new(1, Colors.Black)];
        foreach (var spread in Enum.GetValues<GradientSpread>())
        {
            var expected = Draw(few);
            CollectionAssert.AreEqual(expected, Draw([.. few, .. Enumerable.Repeat(few[^1], 10)]));
            CollectionAssert.AreEqual(expected, Draw([.. few, .. Enumerable.Repeat(few[^1], 11)]));
            CollectionAssert.AreEqual(expected, Draw([.. few, .. Enumerable.Repeat(few[^1], 300)]));

            byte[] Draw(GradientStop[] stops)
            {
                _recorder.Clear();
                _recorder.FillEllipse(new(2, 3, 95, 68), new RadialGradient(new(40, 30), 25, stops) { Spread = spread });
                return _recorder.Finish().ToBitmap(new(100, 70)).Pixels.ToArray();
            }
        }
    }

    [TestMethod]
    public void GradientWithoutAPlace_IsLeftOut()
    {
        // A cell cannot be divided. A shape whose colors do not fit into its lists must not be a black one.
        var random = new RandomNumbers(6);
        var stops = Enumerable.Range(0, 64).Select(i => new GradientStop(i / 63.0, Color.FromLinear(random.Next(0, 1), random.Next(0, 1), random.Next(0, 1)))).ToArray();
        _recorder.FillRect(new(0, 0, 16, 16), Colors.Teal);
        _recorder.FillRect(new(2, 2, 14, 14), new LinearGradient(new(0, 0), new(16, 0), stops));
        var picture = _recorder.Finish();
        var target = new WritableBitmap(new(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var result = new BitmapRenderer(CellLimits.Default with { Items = 10 }).Render(target, picture);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, result);
        Assert.IsTrue(target.ToBitmap().Pixels.SequenceEqual(new PictureRecorder().Finish().ToBitmap(new(16, 16), new RenderOptions { Background = Colors.Teal }).Pixels));
        Assert.IsFalse(target.ToBitmap().Pixels.SequenceEqual(picture.ToBitmap(new(16, 16)).Pixels));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PathsWithoutEdgesInTheView_StillUseTileMemory(bool isClip)
    {
        var view = new Rect32(0, 0, 16, 128);
        var path = new PathBuilder().AddPolygon(new(-100, -100), new(200, -100), new(180, 300), new(-100, 300)).Build();
        for (var i = 0; i < 8; i++)
        {
            var color = Colors.Red.WithAlpha(0.1f);
            if (isClip)
            {
                using var clip = _recorder.Clip(path);
                _recorder.FillRect(view, color);
            }
            else
            {
                _recorder.Fill(path, color);
            }
        }

        // Each path has a span in each of the 8 rows of tiles, but no edge. Two of them reach the limit.
        var limits = CellLimits.Default with { Edges = 16 };
        var frame = new CellFrame(limits);
        var fits = frame.TryBuildCells(_recorder.Content, Matrix3x2F64.Identity, view, view, false, true, 8, default, isLimited: false);
        var batch = isClip ? frame.ClipBatch : frame.Batch;
        Assert.AreEqual(8, batch.Count);
        Assert.AreEqual(0, batch.GetResult(0).Edges.Length);
        Assert.AreEqual(8, batch.GetResult(0).Spans.Length);
        Assert.IsFalse(fits);
        Assert.IsTrue(batch.GetResult(batch.Count - 1).IsLeftOut);

        var target = new WritableBitmap(view.Size, Rgba, BitmapAlpha.Straight);
        Assert.AreEqual(default, new BitmapRenderer(limits).Render(target, _recorder), "The parts of the frame have a place for all of them");
        Assert.IsTrue(_recorder.ToBitmap(new(16, 128)).Pixels.SequenceEqual(target.ToBitmap().Pixels));
    }

    [TestMethod]
    public void CoverInAClip_KeepsTheClip()
    {
        // An opaque rectangle over everything removes what is below it, but the clips around it are still needed.
        var triangle = new PathBuilder().AddPolygon(new(0, 0), new(64, 0), new(0, 64)).Build();
        _recorder.FillRect(new(0, 0, 64, 64), Color.FromSrgb(200, 0, 0));
        using (_recorder.Clip(triangle))
        {
            _recorder.FillRect(new(0, 0, 64, 64), Color.FromSrgb(0, 200, 0));
        }
        using (_recorder.Clip(new RectF64(0, 0, 64, 64)))
        {
            using var scope = _recorder.Clip(triangle);
            var inner = new PictureRecorder();
            inner.FillRect(new(0, 0, 64, 64), Color.FromSrgb(0, 0, 200));
            _recorder.Draw(inner.Finish());
        }
        var bitmap = _recorder.Finish().ToBitmap(new(64, 64));
        Assert.AreEqual(new ColorRgba8(0, 0, 200), GetPixel(bitmap, 5, 5));
        Assert.AreEqual(new ColorRgba8(200, 0, 0), GetPixel(bitmap, 60, 60));

        _recorder.FillRect(new(0, 0, 64, 64), Color.FromSrgb(200, 0, 0));
        var clip = _recorder.ClipOut(triangle);
        _recorder.FillRect(new(0, 0, 64, 64), Colors.White);
        clip.Dispose();
        _recorder.FillRect(new(0, 0, 64, 64), Color.FromSrgb(200, 0, 0));
        clip = _recorder.ClipOut(triangle);
        _recorder.FillEllipse(new(-50, -50, 114, 114), Color.FromSrgb(0, 0, 200));
        clip.Dispose();
        bitmap = _recorder.Finish().ToBitmap(new(64, 64));
        Assert.AreEqual(new ColorRgba8(200, 0, 0), GetPixel(bitmap, 5, 5));
        Assert.AreEqual(new ColorRgba8(0, 0, 200), GetPixel(bitmap, 60, 60));
    }

    [TestMethod]
    [Timeout(300_000)]
    public void ManyClips_AreLimited()
    {
        // A million copies of a picture with a clip of its own. The ones beyond the limit hide what is in them, and nothing else.
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RoundedRectF64(new(10, 10, 40, 40), 5)))
        {
            recorder.FillRect(new(0, 0, 50, 50), Color.FromSrgb(200, 100, 50));
        }
        var picture = recorder.Finish();
        for (var i = 0; i < 20; i++)
        {
            recorder.Draw(picture);
            recorder.Draw(picture);
            picture = recorder.Finish();
        }
        _recorder.Draw(picture);
        _recorder.FillRect(new(60, 0, 70, 10), Colors.White);
        var target = new WritableBitmap(new(80, 50), Rgba, BitmapAlpha.Straight);
        var result = new BitmapRenderer(CellLimits.Default with { Clips = 1000 }).Render(target, _recorder, default);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, result);
        var bitmap = target.ToBitmap();
        Assert.AreEqual(new ColorRgba8(200, 100, 50), GetPixel(bitmap, 25, 25));
        Assert.AreEqual(default, GetPixel(bitmap, 5, 5));
        Assert.AreEqual(new ColorRgba8(255, 255, 255), GetPixel(bitmap, 65, 5));
    }

    [TestMethod]
    public void PartsOfAFrame_CountTheSameCommands()
    {
        // A picture that is only in the lower half has all commands that a frame can have. So the last shape is not drawn, whether the upper half is
        // a part of its own or not.
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 100, 5, 105), Colors.White);
        recorder.FillRect(new(-50, 0, -40, 10), Colors.White);
        var picture = recorder.Finish();
        for (var i = 0; i < 22; i++)
        {
            recorder.Draw(picture);
            recorder.Draw(picture);
            picture = recorder.Finish();
        }
        _recorder.Draw(picture);
        _recorder.FillRect(new(0, 0, 200, 200), Colors.Black);
        var frame = new CellFrame(CellLimits.Default);
        foreach (var bottom in (int[])[64, 200])
        {
            frame.TryBuildCells(_recorder.Content, Matrix3x2F64.Identity, new(0, 0, 200, bottom), new(0, 0, 200, 200), isEncoded: false, isClipped: true, ditheredBits: 8, default, isLimited: true);
            Assert.AreEqual(bottom == 64 ? 0 : CellLimits.Default.Items, frame.Items.Count);
            Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, frame.Result);
        }
    }

    [TestMethod]
    public void TooManyShapesInOneCell_LeavesOutTheLast()
    {
        for (var i = 0; i < 100; i++)
        {
            _recorder.FillRect(new(0, 0, 19, 19), Color.FromSrgb((byte)i, 0, 0)); // The pixels beside it are why the ones below it count
        }
        var target = new WritableBitmap(new(20, 20), Rgba, BitmapAlpha.Straight);
        var result = new BitmapRenderer(CellLimits.Default with { Items = 50 }).Render(target, _recorder, default);
        Assert.AreEqual(new ColorRgba8(49, 0, 0), GetPixel(target.ToBitmap(), 18, 18));
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, result);
    }

    [TestMethod]
    [Timeout(300_000)]
    public void ManyShapesBelowACover_AreNotDrawn()
    {
        // A million rectangles in every pixel, and three million commands. If they counted, each of the 32,000 cells would become a part of its own
        // and go through all of them.
        _recorder.Draw(CreateMany(new(0, 0, 4000, 4000), Color.FromSrgb(200, 100, 50, 60), 20));
        _recorder.FillRect(new(0, 0, 4000, 4000), Color.FromSrgb(10, 20, 30));
        _recorder.FillRect(new(8, 8, 20, 20), Color.FromSrgb(40, 50, 60));
        var target = new WritableBitmap(new(3840, 2160), Rgba, BitmapAlpha.Straight);
        Assert.AreEqual(default, _renderer.Render(target, _recorder, default));
        var bitmap = target.ToBitmap();
        Assert.AreEqual(new ColorRgba8(10, 20, 30), GetPixel(bitmap, 0, 0));
        Assert.AreEqual(new ColorRgba8(40, 50, 60), GetPixel(bitmap, 10, 10));
        Assert.AreEqual(new ColorRgba8(10, 20, 30), GetPixel(bitmap, 3839, 2159));
    }

    [TestMethod]
    public void ManyShapesInOnePlace_LeaveTheOthersAsTheyAre()
    {
        // More rectangles in one place than a part can have, and a few below them and in others.
        _recorder.FillRect(new(0, 0, 200, 200), Color.FromSrgb(10, 20, 30));
        _recorder.Draw(CreateMany(new(100, 100, 101, 101), Color.FromSrgb(200, 100, 50, 3), 14));
        _recorder.FillRect(new(150, 20, 170, 40), Color.FromSrgb(40, 50, 60));
        var target = new WritableBitmap(new(200, 200), Rgba, BitmapAlpha.Straight);
        var result = new BitmapRenderer(CellLimits.Default with { Items = 1 << 14 }).Render(target, _recorder, default);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, result);
        var bitmap = target.ToBitmap();
        Assert.AreEqual(new ColorRgba8(10, 20, 30), GetPixel(bitmap, 99, 100));
        Assert.AreEqual(new ColorRgba8(200, 100, 50), GetPixel(bitmap, 100, 100));
        Assert.AreEqual(new ColorRgba8(40, 50, 60), GetPixel(bitmap, 160, 30));
    }

    [TestMethod]
    [DataRow(3, false)]
    [DataRow(64, true)]
    public void Divisions_AreLimited(int divisions, bool isDivided)
    {
        // After three divisions, the first part has 64 x 32 pixels. It has too many shapes in its first cell, so it leaves out the one beside them. With
        // more divisions, this one is in another part. The part below has few shapes.
        for (var i = 0; i < 60; i++)
        {
            _recorder.FillRect(new(0, 0, 10, 10), Color.FromSrgb(200, 100, 50, 60));
        }
        _recorder.FillRect(new(40, 0, 50, 10), Colors.White);
        _recorder.FillRect(new(40, 40, 50, 50), Colors.White);
        var target = new WritableBitmap(new(128, 128), Rgba, BitmapAlpha.Straight);
        var result = new BitmapRenderer(CellLimits.Default with { Items = 50, Divisions = divisions }).Render(target, _recorder, default);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Shapes }, result);
        Assert.AreEqual(isDivided ? new ColorRgba8(255, 255, 255) : default, GetPixel(target.ToBitmap(), 45, 5));
        Assert.AreEqual(new ColorRgba8(255, 255, 255), GetPixel(target.ToBitmap(), 45, 45));
    }

    // A picture that draws a rectangle very often.
    private static Picture CreateMany(RectF64 rect, Color color, int levels)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(rect, color);
        var picture = recorder.Finish();
        for (var i = 0; i < levels; i++)
        {
            recorder.Draw(picture);
            recorder.Draw(picture);
            picture = recorder.Finish();
        }
        return picture;
    }

    [TestMethod]
    [DataRow(1, 70000)]
    [DataRow(70000, 1)]
    [DataRow(2000000, 3)]
    [DataRow(17, 33)]
    [DataRow(1, 1)]
    public void AnySize_HasAllItsPixels(int width, int height)
    {
        _recorder.FillRect(new(-5, -5, 1e9, 1e9), Color.FromSrgb(200, 100, 50));
        _recorder.StrokeLine(new(0, 0), new(width, height), new Stroke(3), Colors.White);
        var target = new WritableBitmap(new(width, height), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
        _renderer.Render(target, _recorder, default);
        Assert.IsTrue(target.ToBitmap().Pixels.IndexOf((byte)0) < 0);
        Assert.AreEqual(255, target.ToBitmap().Pixels[0]);
        Assert.AreEqual(255, target.ToBitmap().Pixels[^1]);
    }

    [TestMethod]
    public void AnyNumbers_DoNotFail()
    {
        var random = new RandomNumbers(4);
        var target = new WritableBitmap(new(90, 70), Rgba, BitmapAlpha.PremultipliedLinear);
        for (var i = 0; i < (Vector128.IsHardwareAccelerated ? 3000 : 1000); i++)
        {
            _recorder.Clear();
            var matrix = random.NextInt(3) == 0 ? new Matrix3x2F64(Next(), Next(), Next(), Next(), Next(), Next()) : Matrix3x2F64.Identity;
            var color = Color.FromLinear((float)Next(), (float)Next(), (float)Next(), (float)random.Next(0, 1.2));
            var rect = new RectF64(Next(), Next(), Next(), Next());
            var stroke = new Stroke(random.Next(0, 20)) { Join = (LineJoin)random.NextInt(3), Cap = (LineCap)random.NextInt(3) };
            using var clip = random.NextInt(6) switch
            {
                0 => _recorder.Clip(new RectF64(Next(), Next(), Next(), Next())),
                1 => _recorder.Clip(new RoundedRectF64(new(Next(), Next(), Next(), Next()), Math.Abs(Next())), matrix),
                2 => _recorder.ClipOut(new RoundedRectF64(new(Next(), Next(), Next(), Next()), Math.Abs(Next())), matrix),
                3 => _recorder.Clip(new PathBuilder().AddPolygon(new(Next(), Next()), new(Next(), Next()), new(Next(), Next())).Build(), matrix),
                4 => _recorder.ClipOut(new PathBuilder().AddPolygon(new(Next(), Next()), new(Next(), Next()), new(Next(), Next())).Build(), matrix),
                _ => default,
            };
            var stops = new GradientStop[1 + random.NextInt(20)];
            foreach (ref var stop in stops.AsSpan())
            {
                stop = new(random.NextInt(5) == 0 ? random.NextAny() : random.Next(0, 1), random.NextInt(5) == 0 ? color : Color.FromLinear((float)random.Next(0, 1), 0, 1, (float)random.Next(0, 1)));
            }
            var (spread, interpolation, toShape) = ((GradientSpread)random.NextInt(3), (ColorSpace)random.NextInt(3), random.NextInt(3) == 0 ? new Matrix3x2F64(Next(), Next(), Next(), Next(), Next(), Next()) : Matrix3x2F64.Identity);
            Gradient gradient = random.NextInt(3) switch
            {
                0 => new LinearGradient(new(Next(), Next()), new(Next(), Next()), stops) { Spread = spread, Interpolation = interpolation, Transform = toShape },
                1 => new RadialGradient(new(Next(), Next()), Next(), new(Next(), Next()), Next(), stops) { Spread = spread, Interpolation = interpolation, Transform = toShape },
                _ => new SweepGradient(new(Next(), Next()), Next(), Next(), stops) { Spread = spread, Interpolation = interpolation, Transform = toShape },
            };
            _recorder.FillRect(new(10, 10, 60, 50), gradient);
            _recorder.FillRect(rect, color, matrix);
            _recorder.FillEllipse(rect, gradient, matrix);
            _recorder.StrokeRoundedRect(new(rect, Math.Abs(Next())), stroke, color, matrix);
            _recorder.StrokeLine(new(Next(), Next()), new(Next(), Next()), stroke, color, matrix);
            _recorder.Fill(new PathBuilder().MoveTo(new(Next(), Next())).QuadraticTo(new(Next(), Next()), new(Next(), Next())).LineTo(new(Next(), Next())).Build(), FillRule.EvenOdd, color, matrix);
            _renderer.Render(target, _recorder, new RenderOptions
            {
                Transform = i % 7 == 0 ? new(Next(), Next(), Next(), Next(), Next(), Next()) : Matrix3x2F64.Identity,
                Background = i % 5 == 0 ? color : null,
            });
        }

        double Next() => random.NextInt(8) == 0 ? random.NextAny() : random.NextInt(3) == 0 ? random.NextFinite() : random.Next(-50, 150);
    }

    [TestMethod]
    public void NextFrames_AllocateNothing() => NewThread.Run(() =>
    {
        _renderer.MaxThreads = 1; // ThreadedDrawingTests has this test with more
        DrawRandomShapes(new(5), 500, hasClips: true);
        var picture = _recorder.Finish();
        var target = new WritableBitmap(new(300, 200), Rgba, BitmapAlpha.Straight);
        var options = new RenderOptions { Background = Colors.Teal.WithAlpha(0.5f) };
        _renderer.Render(target, picture);
        _renderer.Render(target, picture, options);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 5; i++)
        {
            _renderer.Render(target, picture);
            _renderer.Render(target, picture, options);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    });

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void Background_IsLikeAShapeOverNothing(BlendSpace blendSpace)
    {
        // Some cells are empty, and the last ones are only partly in the target. Any byte can be in the pixels before, and none of them must count.
        var size = new Size32(202, 107);
        DrawRandomShapes(new(7), 30, hasClips: true);
        var picture = _recorder.Finish();
        foreach (var format in Enum.GetValues<BitmapFormat>())
        {
            foreach (var alpha in format.HasAlpha ? Enum.GetValues<BitmapAlpha>() : [BitmapAlpha.Opaque])
            {
                foreach (var background in (Color[])[Color.FromSrgb(200, 100, 50), Color.FromSrgb(200, 100, 50).WithAlpha(0.3f), default])
                {
                    _recorder.Clear();
                    _recorder.FillRect(new(-100, -100, 400, 400), alpha == BitmapAlpha.Opaque ? Colors.Black : default);
                    _recorder.FillRect(new(-100, -100, 400, 400), background);
                    _recorder.Draw(picture);
                    var stride = size.Width * format.BytesPerPixel;
                    byte[] expected = new byte[stride * size.Height], actual = new byte[expected.Length];
                    new Random(1).NextBytes(actual);
                    _renderer.Render(new BitmapSpan(size, format, alpha, expected, stride), _recorder, new RenderOptions { BlendSpace = blendSpace });
                    _renderer.Render(new BitmapSpan(size, format, alpha, actual, stride), picture, new RenderOptions { BlendSpace = blendSpace, Background = background });
                    CollectionAssert.AreEqual(expected, actual, $"{format}, {alpha}, {background}");
                }
            }
        }
    }

    [TestMethod]
    public void PictureThatDrawsNothing_LeavesTheBackground()
    {
        var target = new WritableBitmap(new(50, 40), Rgba, BitmapAlpha.Straight);
        _recorder.FillRect(new(10, 10, 20, 20), Colors.White);
        var picture = _recorder.Finish();
        Check(Picture.Empty, Matrix3x2F64.Identity, new(200, 100, 50, 128));
        Check(picture, Matrix3x2F64.CreateTranslation(1000, 0), new(20, 30, 40, 255));
        Check(picture, Matrix3x2F64.CreateTranslation(double.NaN, 0), default);

        void Check(Picture nothing, Matrix3x2F64 matrix, ColorRgba8 background)
        {
            var options = new RenderOptions { Background = background, Transform = matrix };
            var revision = target.Revision;
            _renderer.Render(target, nothing, options);
            Assert.IsFalse(MemoryMarshal.Cast<byte, ColorRgba8>(target.ToBitmap().Pixels).ContainsAnyExcept(background), $"{background}");
            using var reader = target.LockRead();
            Assert.AreEqual(new Rect32(0, 0, 50, 40), reader.GetChangesSince(revision));
            Assert.AreEqual(background.A == 255 ? BitmapAlpha.Opaque : BitmapAlpha.Straight, nothing.ToBitmap(new(50, 40), options).Alpha);
        }
    }

    [TestMethod]
    public void WrongSpans_AreRefused()
    {
        var pixels = new byte[400];
        Assert.ThrowsExactly<ArgumentException>(() => new BitmapSpan(new(10, 11), Rgba, BitmapAlpha.Straight, pixels, 40));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BitmapSpan(new(10, 10), Rgba, BitmapAlpha.Straight, pixels, 39));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BitmapSpan(new(0, 10), Rgba, BitmapAlpha.Straight, pixels, 40));
        Assert.ThrowsExactly<ArgumentException>(() => new BitmapSpan(new(10, 10), BitmapFormat.Gray8Srgb, BitmapAlpha.Straight, pixels, 40));
        Assert.ThrowsExactly<ArgumentException>(() => _renderer.Render(default(BitmapSpan), Picture.Empty, default));
        Assert.AreEqual("size", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Picture.Empty.ToBitmap(new(0, 5))).ParamName);
        Assert.AreEqual("size", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _recorder.ToBitmap(new(5, -1))).ParamName);
    }

    [TestMethod]
    public void AFrameAfterAFullOne_IsComplete()
    {
        // The renderer keeps the images of the letters, also the ones of a frame that has no place for all of them.
        var renderer = new BitmapRenderer(CellLimits.Default with { Items = 30, Divisions = 0 });
        var target = new WritableBitmap(new(200, 60), Rgba, BitmapAlpha.Straight);
        var font = new InventedFont();
        for (var i = 0; i < 100; i++)
        {
            font.Add((uint)i, new PathBuilder().AddPolygon(new(0, 0), new(500, i * 5), new(300, 700)).Build());
        }
        foreach (var (count, limit) in new[] { (100, RenderLimitKinds.Shapes), (20, RenderLimitKinds.None), (100, RenderLimitKinds.Shapes), (30, RenderLimitKinds.None) })
        {
            _recorder.Clear();
            var letters = Enumerable.Range(0, count).ToArray();
            _recorder.DrawGlyphs(new(font, 14, [.. letters.Select(static i => (uint)i)], [.. letters.Select(static i => new PointF64(10 + i % 20 * 9, 20 + i / 20 * 9))]), Colors.Red);
            var result = renderer.Render(target, _recorder, new RenderOptions { Background = Colors.White });
            Assert.AreEqual(new RenderResult { OmittedBy = limit }, result, $"{count} letters");
            var expected = _recorder.ToBitmap(new(200, 60), new RenderOptions { Background = Colors.White });
            Assert.AreEqual(limit == RenderLimitKinds.None, target.ToBitmap().Pixels.SequenceEqual(expected.Pixels), $"{count} letters");
        }
    }

    private void DrawRandomShapes(RandomNumbers random, int count, bool hasClips = false)
    {
        // The clips and the gradients have random numbers of their own, so that the shapes stay the same.
        RandomNumbers randomClips = new(1), randomPaints = new(2);
        for (var i = 0; i < count; i++)
        {
            var color = Color.FromSrgb((byte)random.NextInt(256), (byte)random.NextInt(256), (byte)random.NextInt(256), (byte)(random.NextInt(2) == 0 ? 255 : random.NextInt(256)));
            double left = random.Next(-30, 290), top = random.Next(-30, 190);
            var rect = new RectF64(left, top, left + random.Next(1, 80), top + random.Next(1, 80));
            var matrix = random.NextInt(2) == 0 ? Matrix3x2F64.Identity : Matrix3x2F64.CreateRotation(random.Next(0, 6), rect.Center);
            Paint paint = randomPaints.NextInt(3) == 0 ? CreateGradient(randomPaints, rect, color) : color;
            using var first = hasClips ? AddClip(randomClips, rect) : default;
            using var second = hasClips ? AddClip(randomClips, rect) : default;
            switch (random.NextInt(7))
            {
                case 5:
                    _recorder.Fill(new PathBuilder().AddEllipse(rect.Inflate(random.Next(0, 600))).AddEllipse(rect).Build(), (FillRule)random.NextInt(2), paint, matrix);
                    break;
                case 6:
                    _recorder.StrokeEllipse(rect.Inflate(random.Next(0, 200)), new Stroke(random.Next(0.5, 9)) { Dashes = [12, 5, 1, 5], Cap = LineCap.Round }, paint, matrix);
                    break;
                case 0:
                    _recorder.FillRect(rect, paint, matrix);
                    break;
                case 1:
                    _recorder.FillEllipse(rect, paint, matrix);
                    break;
                case 2:
                    _recorder.StrokeRoundedRect(new(rect, 6), new Stroke(random.Next(0.5, 9)), paint, matrix);
                    break;
                case 3:
                    _recorder.StrokeLine(rect.TopLeft, rect.BottomRight, new Stroke(random.Next(0.5, 9)) { Cap = LineCap.Round }, paint, matrix);
                    break;
                default:
                    var path = new PathBuilder().MoveTo(rect.TopLeft).QuadraticTo(rect.TopRight, rect.BottomRight).LineTo(rect.BottomLeft).LineTo(rect.TopRight).Build();
                    _recorder.Fill(path, (FillRule)random.NextInt(2), paint, matrix);
                    break;
            }
        }
    }

    // As opaque as the color
    private static Gradient CreateGradient(RandomNumbers random, RectF64 rect, Color color)
    {
        var stops = new GradientStop[2 + random.NextInt(3) * 9];
        for (var i = 0; i < stops.Length; i++)
        {
            stops[i] = new((double)i / (stops.Length - 1), i == 0 ? color : Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), color.A));
        }
        var spread = (GradientSpread)random.NextInt(3);
        var interpolation = (ColorSpace)random.NextInt(3);
        return random.NextInt(3) switch
        {
            0 => new LinearGradient(rect.TopLeft, rect.Center, stops) { Spread = spread, Interpolation = interpolation },
            1 => new RadialGradient(rect.Center, 5, rect.TopLeft, 0.3 * rect.Width + 1, stops) { Spread = spread, Interpolation = interpolation },
            _ => new SweepGradient(rect.Center, 0.5, 3, stops) { Spread = spread, Interpolation = interpolation },
        };
    }

    // Often none, or one that cuts a rectangle.
    private RecordingScope AddClip(RandomNumbers random, RectF64 rect)
    {
        var center = rect.Center;
        double width = random.Next(5, 90), height = random.Next(5, 90);
        rect = new(center.X - width, center.Y - height, center.X + width, center.Y + height);
        var matrix = Matrix3x2F64.CreateRotation(random.Next(0, 6), center);
        return random.NextInt(28) switch
        {
            0 => _recorder.Clip(rect),
            1 => _recorder.Clip(rect.RoundOut()),
            2 => _recorder.Clip(rect, matrix),
            3 => _recorder.Clip(new RoundedRectF64(rect, 0.5 * Math.Min(width, height)), matrix),
            4 => _recorder.ClipOut(new RoundedRectF64(rect.Inflate(-0.4 * width), 5)),
            5 => _recorder.Clip(new PathBuilder().AddEllipse(rect).AddEllipse(rect.Inflate(-5)).Build(), FillRule.EvenOdd, matrix),
            6 => _recorder.ClipOut(new PathBuilder().AddPolygon(rect.TopLeft, center, rect.BottomLeft).Build(), matrix),
            _ => default,
        };
    }

    private static ColorRgba8 GetPixel(Bitmap bitmap, int x, int y) => MemoryMarshal.Cast<byte, ColorRgba8>(bitmap.Pixels)[y * bitmap.Width + x];
}
