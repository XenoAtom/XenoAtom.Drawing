using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using static XenoAtom.Drawing.Testing.InventedFont;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors;

/// <summary>
/// Tests what only the renderer without a GPU does with text. <c>GlyphRenderingTests</c>, <c>SubpixelTextTests</c>, <c>TextWeightTests</c> and
/// <c>ColorGlyphTests</c> compare the pixels of both renderers with exact ones.
/// </summary>
[TestClass]
public sealed class TextDrawingTests
{
    private const BitmapFormat Rgba = BitmapFormat.Rgba8Srgb;

    // Glyphs 1 to 9 are outlines, 10 is made of them, 11 is a bitmap, and 12 is a rectangle that fills all of its box.
    private const int OutlineCount = 9;
    private const uint Emoji = 10, Picture = 11, Cover = 12, Shaded = 13;

    private static readonly Size32 s_size = new(300, 200);

    private readonly BitmapRenderer _renderer = new();
    private readonly PictureRecorder _recorder = new();
    private readonly InventedFont _font = CreateFont();

    [TestMethod]
    [DataRow(1, SubpixelOrder.None)]
    [DataRow(2, SubpixelOrder.None)]
    [DataRow(3, SubpixelOrder.None)]
    [DataRow(1, SubpixelOrder.Rgb)]
    [DataRow(2, SubpixelOrder.Rgb)]
    [DataRow(3, SubpixelOrder.Rgb)]
    public void LittleMemory_GivesTheSamePixels(int limit, SubpixelOrder order)
    {
        // As in BitmapRendererTests: each limit divides the area into more and more parts, and here also the one of the images of glyphs.
        DrawRandomTexts(new(3), 60);
        var options = new RenderOptions { SubpixelOrder = order };
        var expected = Render(_renderer, options);
        var frame = Build(CellLimits.Default, order);
        Assert.IsGreaterThan(150, frame.GlyphPlaces.Count);
        Assert.IsGreaterThan(20, frame.Batch.Count);
        var edgeCount = Enumerable.Range(0, frame.Batch.Count).Sum(i => frame.Batch.GetResult(i).Edges.Length);
        foreach (var divisor in (int[])[1, 2, 3])
        {
            var limits = CellLimits.Default with { Divisions = int.MaxValue };
            limits = limit switch
            {
                1 => limits with { Items = frame.Items.Count / divisor },
                2 => limits with { Edges = edgeCount / divisor },
                _ => limits with { GlyphBytes = (int)frame.Glyphs.Size / divisor - 1 },
            };

            // The second frame begins with the glyphs of the first one.
            var renderer = new BitmapRenderer(limits);
            CollectionAssert.AreEqual(expected, Render(renderer, options), $"{limits}");
            CollectionAssert.AreEqual(expected, Render(renderer, options), $"{limits}, again");
        }
    }

    [TestMethod]
    public void FullCache_DoesNotChangeTheNextFrames()
    {
        // There is a place for the glyphs of one or two texts, and each frame draws another one.
        using var random = new RandomTexts(this);
        var size = random.GetLargestSize(20);
        var renderer = new BitmapRenderer(CellLimits.Default with { GlyphBytes = size, Divisions = 0 });
        for (var i = 0; i < 20; i++)
        {
            random.Draw(i);
            CollectionAssert.AreEqual(Render(new BitmapRenderer(), default), Render(renderer, default), $"Text {i}");
        }
    }

    [TestMethod]
    public void GlyphsOfOtherParts_TakeNoPlace()
    {
        // Each text has a size of its own, so nothing is shared. There is a place for a quarter of them, and for all in one of eight parts.
        var size = new Size32(6400, 32);
        for (var i = 0; i < 320; i++)
        {
            _recorder.DrawGlyphs(new(_font, 10 + i / 100.0, [1, Emoji], [new(4 + i * 20, 20), new(12 + i * 20, 20)]), Colors.Teal);
        }
        var target = new WritableBitmap(size, Rgba, BitmapAlpha.Straight);
        _renderer.Render(target, _recorder);
        var expected = target.ToBitmap();
        var frame = new CellFrame(CellLimits.Default);
        var view = new Rect32(Point32.Zero, size);
        frame.TryBuildCells(_recorder.Content, Matrix3x2F64.Identity, view, view, isEncoded: false, isClipped: true, ditheredBits: 8, default, isLimited: true);
        var other = new WritableBitmap(size, Rgba, BitmapAlpha.Straight);
        new BitmapRenderer(CellLimits.Default with { GlyphBytes = (int)frame.Glyphs.Size / 4 }).Render(other, _recorder);
        Assert.IsTrue(expected.Pixels.SequenceEqual(other.ToBitmap().Pixels));
    }

    [TestMethod]
    public void GlyphsBelowACover_TakeNoPlace()
    {
        // The cache has a place for one of the texts.
        using var random = new RandomTexts(this);
        var size = random.GetLargestSize(20);
        _recorder.Clear();
        for (var i = 0; i < 20; i++)
        {
            random.Add(i);
            _recorder.FillRect(new(-5, -5, 400, 400), Color.FromSrgb(10, 20, (byte)i));
        }
        random.Add(7);
        var expected = Render(_renderer, default);
        CollectionAssert.AreEqual(expected, Render(new BitmapRenderer(CellLimits.Default with { GlyphBytes = size, Divisions = 0 }), default));
    }

    [TestMethod]
    public void WithoutAPlaceForAllGlyphs_TheFirstOnesAreDrawn()
    {
        // One cell cannot be divided. What it has no place for is left out, and everything after it.
        for (var i = 0; i < 40; i++)
        {
            _recorder.DrawGlyphs(new(_font, 10 + i / 10.0, [1], [new(2, 14)]), Color.FromSrgb((byte)(i * 6), 0, 0));
        }
        var target = new WritableBitmap(new(16, 16), Rgba, BitmapAlpha.Straight);
        new BitmapRenderer(CellLimits.Default with { GlyphBytes = 6000 }).Render(target, _recorder);
        var red = MemoryMarshal.Cast<byte, ColorRgba8>(target.ToBitmap().Pixels)[10 * 16 + 6].R;
        Assert.IsInRange(6, 38 * 6, red);
    }

    [TestMethod]
    [DataRow(1, SubpixelOrder.None)]
    [DataRow(12, SubpixelOrder.None)]
    [DataRow(400, SubpixelOrder.None)]
    [DataRow(1, SubpixelOrder.Bgr)]
    [DataRow(12, SubpixelOrder.Rgb)]
    [DataRow(400, SubpixelOrder.Rgb)]
    public void TablesOfColors_GiveTheSamePixels(int colorCount, SubpixelOrder order)
    {
        // The pixels of small text over one color come from tables. In each cell below a shape, all is mixed and converted, also below one that
        // changes nothing. Some glyphs overlap, some have a shape over a part of them or are in a layer, and with many colors the tables take each
        // other's place.
        var random = new RandomNumbers(colorCount);
        var colors = Enumerable.Range(0, colorCount).Select(_ => Color.FromSrgb((byte)random.NextInt(256), (byte)random.NextInt(256), (byte)random.NextInt(256))).ToArray();
        _recorder.FillRect(new(-10, -10, 400, 400), Colors.White);
        for (var i = 0; i < 12; i++)
        {
            double left = random.Next(-50, 250), top = random.Next(-50, 150);
            _recorder.FillRect(new(left, top, left + random.Next(20, 200), top + random.Next(20, 100)), colors[random.NextInt(colorCount)]);
        }
        for (var i = 0; i < 90; i++)
        {
            var size = random.Next(5, 20);
            var color = colors[random.NextInt(colorCount)].WithAlpha(i % 5 == 0 ? 0.6f : 1);
            var (start, advance) = (new PointF64(random.Next(-20, 280), random.Next(0, 210)), size * random.Next(0.4, 1.2));
            var glyphs = Enumerable.Range(0, 12).Select(_ => (uint)random.NextInt(OutlineCount) + 1).ToArray();
            using var layer = i % 8 == 1 ? _recorder.Layer(i % 16 == 1 ? 1 : 0.7) : default;
            using var clip = i % 6 == 0 ? _recorder.Clip(new PathBuilder().AddPolygon(new(start.X, start.Y - 20), new(start.X + 90, start.Y), new(start.X, start.Y + 9)).Build()) : default;
            _recorder.DrawGlyphs(new(_font, size, glyphs, [.. glyphs.Select((_, j) => new PointF64(start.X + j * advance, start.Y))]), color);
            if (i % 7 == 3)
            {
                _recorder.FillRect(new(start.X + 2 * advance, start.Y - size, start.X + 3 * advance, start.Y), colors[random.NextInt(colorCount)].WithAlpha(0.5f));
            }
        }
        var picture = _recorder.Finish();
        _recorder.Draw(picture);
        _recorder.FillRect(new(-10, -10, 400, 400), Colors.Black.WithAlpha(1e-30f));
        var pictureBelowAShape = _recorder.Finish();

        // A row of the target does not have to begin at a multiple of 4 bytes, and an area not at a cell.
        var stride = s_size.Width * 4 + 3;
        foreach (var format in (BitmapFormat[])[BitmapFormat.Rgba8Srgb, BitmapFormat.Bgra8Srgb, BitmapFormat.Rgb10Srgb])
        {
            foreach (var blendSpace in Enum.GetValues<BlendSpace>())
            {
                foreach (var options in (RenderOptions[])[new(), new() { TextWeightCorrection = 0.3 }, new() { Background = Colors.White, Area = new Rect32(5, 9, 283, 187) }])
                {
                    byte[] actual = Render(picture), expected = Render(pictureBelowAShape);
                    var first = actual.AsSpan().CommonPrefixLength(expected);
                    Assert.AreEqual(expected.Length, first, $"{format}, {blendSpace}, area {options.Area}, weight {options.TextWeightCorrection}: byte {first % stride} of row {first / stride}");

                    byte[] Render(Picture picture)
                    {
                        var pixels = new byte[stride * s_size.Height];
                        _renderer.Render(new BitmapSpan(pixels, s_size, stride, format, format == BitmapFormat.Rgb10Srgb ? BitmapAlpha.Opaque : BitmapAlpha.Straight), picture, options with { BlendSpace = blendSpace, SubpixelOrder = order });
                        return pixels;
                    }
                }
            }
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void TextOfSquares_LooksLikeRectangles(BlendSpace blendSpace)
    {
        // On whole pixels, a glyph that is a square covers the same as a rectangle, and only the glyph is drawn over all of its cells at once. Most colors
        // around it end at the borders of cells. So a glyph is over several of them, or something hides only the cells in its middle. A clip by a path around a
        // layer hides cells in which nothing else says so.
        const int cell = TileBuilder.TileSize;
        var font = new InventedFont(Colors.Red) { Heights = (1000, 1000) }.Add(1, new PathBuilder().AddRect(new(0, 0, 1000, 1000)).Build());
        for (var seed = 0; seed < 150; seed++)
        {
            byte[] expected = Draw(areGlyphs: false), actual = Draw(areGlyphs: true);
            for (var i = 0; i < expected.Length; i++)
            {
                if (Math.Abs(expected[i] - actual[i]) > 1) // A half transparent glyph can be rounded in another way
                {
                    Assert.Fail($"Picture {seed}: pixel {i / 4 % s_size.Width}, {i / 4 / s_size.Width} is {actual[i]} instead of {expected[i]}");
                }
            }

            byte[] Draw(bool areGlyphs)
            {
                var random = new RandomNumbers(seed);
                _recorder.Clear();
                _recorder.FillRect(new(0, 0, s_size.Width, s_size.Height), GetColor());
                for (var i = 0; i < 24; i++)
                {
                    using var clip = random.NextInt(6) switch
                    {
                        0 => _recorder.Clip(GetCells()),
                        1 => _recorder.Clip(new PathBuilder().AddRect(GetCells()).AddRect(GetCells()).Build()),
                        _ => default,
                    };
                    using var layer = random.NextInt(6) switch
                    {
                        0 => _recorder.Layer(0.7),
                        1 => _recorder.Layer(1),
                        _ => default,
                    };
                    var color = GetColor().WithAlpha(random.NextInt(3) == 0 ? 0.5f : 1);
                    if (random.NextInt(2) == 0)
                    {
                        _recorder.FillRect(GetCells(), color);
                        continue;
                    }
                    int left = random.NextInt(s_size.Width) - 20, top = random.NextInt(s_size.Height) - 20, size = 5 + random.NextInt(56);
                    if (areGlyphs)
                    {
                        _recorder.DrawGlyphs(new(font, size, [1], [new(left, top + size)]), color);
                    }
                    else
                    {
                        _recorder.FillRect(RectF64.FromSize(left, top, size, size), color);
                    }
                }
                return Render(_renderer, new() { BlendSpace = blendSpace });

                Color GetColor() => Color.FromSrgb((byte)random.NextInt(256), (byte)random.NextInt(256), (byte)random.NextInt(256));

                RectF64 GetCells() => RectF64.FromSize(random.NextInt(19) * cell, random.NextInt(13) * cell, (1 + random.NextInt(3)) * cell, (1 + random.NextInt(3)) * cell);
            }
        }
    }

    [TestMethod]
    [DataRow(30.0)]
    [DataRow(90.0)]
    public void EmojiThatCoversEverything_KeepsTheRestOfItsText(double size)
    {
        // A rectangle over the whole target removes what is below it. The paint of the text is there before, and the next letters need it,
        // also after a glyph that has a gradient of its own.
        var gradient = new LinearGradient(new(0, 0), new(60, 0), Colors.White, Colors.Yellow);
        var target = new Size32(40, 40);
        uint[] glyphs = [1, Cover, 1, 2, Emoji, Shaded, 3];
        PointF64[] positions = [new(0, 30), new(5, 30), new(2, 30), new(10, 35), new(20, 30), new(8, 20), new(25, 38)];
        _recorder.FillEllipse(new(0, 0, 40, 40), Colors.Red);
        _recorder.DrawGlyphs(new(_font, size, glyphs, positions), gradient);
        var actual = _recorder.Finish().ToBitmap(target.Width, target.Height);
        _recorder.FillEllipse(new(0, 0, 40, 40), Colors.Red);
        for (var i = 0; i < glyphs.Length; i++)
        {
            _recorder.DrawGlyphs(new(_font, size, [glyphs[i]], [positions[i]]), gradient);
        }
        var expected = _recorder.Finish().ToBitmap(target.Width, target.Height);
        CollectionAssert.AreEqual(expected.Pixels.ToArray(), actual.Pixels.ToArray());
        Assert.AreEqual(BitmapAlpha.Opaque, actual.Alpha);
        Assert.IsTrue(MemoryMarshal.Cast<byte, ColorRgba8>(actual.Pixels).ToArray().Any(static pixel => pixel is { R: 255, G: 255 }), "The letters after it");
    }

    [TestMethod]
    [DataRow(BitmapAlpha.Straight, 0)]
    [DataRow(BitmapAlpha.Straight, 102)]
    [DataRow(BitmapAlpha.Straight, 255)]
    [DataRow(BitmapAlpha.PremultipliedLinear, 0)]
    [DataRow(BitmapAlpha.PremultipliedLinear, 255)]
    [DataRow(BitmapAlpha.PremultipliedEncoded, 0)]
    [DataRow(BitmapAlpha.PremultipliedEncoded, 255)]
    [DataRow(BitmapAlpha.Opaque, 255)]
    public void TextWithSubpixels_SeesThePixelsOfTheTarget(BitmapAlpha alpha, int groundAlpha)
    {
        // Each color of the text hides another share of the same color in the target. A background is in the renderer, and the pixels of the target
        // have to be read. Both give the same, also where other shapes lie between the text and the target.
        var ground = groundAlpha == 0 ? default : new ColorRgba8(200, 100, 50, (byte)groundAlpha);
        foreach (var hasShapes in (bool[])[false, true])
        {
            _recorder.Clear();
            if (hasShapes)
            {
                _recorder.FillEllipse(new(10, 10, 120, 80), Color.FromSrgb(0, 100, 200, 100));
            }
            DrawRandomTexts(new(5), 30, clear: false);
            if (hasShapes)
            {
                _recorder.FillEllipse(new(50, 10, 220, 180), Color.FromSrgb(0, 200, 100, 100));
            }
            foreach (var blendSpace in Enum.GetValues<BlendSpace>())
            {
                var options = new RenderOptions { SubpixelOrder = SubpixelOrder.Rgb, BlendSpace = blendSpace };
                var actual = new byte[s_size.Width * s_size.Height * 4];
                MemoryMarshal.Cast<byte, ColorRgba8>(actual.AsSpan()).Fill(ground);
                _renderer.Render(GetSpan(actual, alpha), _recorder, options);
                var expected = new byte[actual.Length];
                _renderer.Render(GetSpan(expected, alpha), _recorder, options with { Background = (Color)ground });
                for (var i = 0; i < actual.Length; i++)
                {
                    // Below a small alpha, the numbers of a color without it are not exact.
                    var limit = i % 4 == 3 || actual[i | 3] == 255 ? 1 : 2;
                    Assert.IsLessThanOrEqualTo(limit, Math.Abs(expected[i] - actual[i]), $"{blendSpace}, shapes: {hasShapes}, pixel {i / 4 % s_size.Width}, {i / 4 / s_size.Width}, byte {i % 4}: {actual[i]} instead of {expected[i]}");
                }
            }
        }
    }

    [TestMethod]
    public void PixelsBesideTextWithSubpixels_KeepTheirBytes()
    {
        // The cells of the text are read and written, but not the pixels that it does not touch. A color behind an alpha of 0 stays too.
        _recorder.DrawGlyphs(new(_font, 12, [1, 2, 3], [new(20, 30), new(40, 30), new(60, 30)]), Colors.White);
        var random = new Random(3);
        var before = new byte[s_size.Width * s_size.Height * 4];
        random.NextBytes(before);
        for (var i = 3; i < before.Length; i += 4)
        {
            before[i] = (byte)(random.Next(2) == 0 ? 0 : before[i]);
        }
        var after = before.ToArray();
        _renderer.Render(GetSpan(after, BitmapAlpha.Straight), _recorder, new() { SubpixelOrder = SubpixelOrder.Rgb });
        // The least coverage changes a byte of a dark color, but not one of an alpha. So the alphas are half floats.
        var touched = new WritableBitmap(s_size, BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight);
        _renderer.Render(touched, _recorder, new() { SubpixelOrder = SubpixelOrder.Rgb });
        var alphas = MemoryMarshal.Cast<byte, Half>(touched.ToBitmap().Pixels);
        var (changed, kept) = (0, 0);
        for (var i = 0; i < before.Length; i += 4)
        {
            if (alphas[i + 3] == Half.Zero)
            {
                Assert.IsTrue(before.AsSpan(i, 4).SequenceEqual(after.AsSpan(i, 4)), $"Pixel {i / 4 % s_size.Width}, {i / 4 / s_size.Width}");
                kept++;
            }
            else
            {
                changed += before.AsSpan(i, 4).SequenceEqual(after.AsSpan(i, 4)) ? 0 : 1;
            }
        }
        Assert.IsGreaterThan(100, changed);
        Assert.IsGreaterThan(50_000, kept);
    }

    [TestMethod]
    [DataRow(SubpixelOrder.None)]
    [DataRow(SubpixelOrder.Rgb)]
    public void TextInATargetWithOtherPrimaries_HasItsColors(SubpixelOrder order)
    {
        // The coverage of a subpixel belongs to a primary of sRGB, so it changes more than one number of a pixel in Display P3.
        _recorder.FillRect(new(0, 0, 60, 60), Color.FromSrgb(200, 30, 90));
        _recorder.DrawGlyphs(new(_font, 12, [1, 2, 3], [new(20, 30), new(40, 30), new(60, 30)]), Colors.Lime);
        var targets = new WritableBitmap[] { new(s_size, BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque), new(s_size, BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque) };
        foreach (var target in targets)
        {
            _renderer.Render(target, _recorder, new() { SubpixelOrder = order });
        }
        var expected = targets[1].ToBitmap().ConvertTo(BitmapFormat.Rgba8DisplayP3);
        var actual = targets[0].ToBitmap();
        for (var i = 0; i < expected.Pixels.Length; i++)
        {
            Assert.IsLessThanOrEqualTo(1, Math.Abs(expected.Pixels[i] - actual.Pixels[i]), $"Byte {i}: {actual.Pixels[i]} instead of {expected.Pixels[i]}");
        }
    }

    [TestMethod]
    public void ClipByAPath_MakesOnlyTheCellsThatItCutsGray()
    {
        // The parts of a pixel have no samples. So a letter in a cell that such a clip cuts is gray there, and nothing is missing beside it.
        var run = new GlyphRun(_font, 14, [.. Enumerable.Range(0, 200).Select(static i => (uint)i % 3 + 1)], [.. Enumerable.Range(0, 200).Select(static i => new PointF64(i % 25 * 11.3, i / 25 * 20 + 25))]);
        var clip = new PathBuilder().AddPolygon(new(20, 0), new(290, 60), new(150, 190), new(5, 120)).Build();
        var colors = new RenderOptions { SubpixelOrder = SubpixelOrder.Rgb, Background = Colors.White };
        _recorder.DrawGlyphs(run, Colors.Black);
        var whole = Render(_renderer, colors);
        _recorder.Clear();
        using (_recorder.Clip(clip))
        {
            _recorder.DrawGlyphs(run, Colors.Black);
        }
        var gray = Render(_renderer, new() { Background = Colors.White });
        var actual = Render(_renderer, colors);
        var (wholeCells, grayCells) = (0, 0);
        for (var top = 0; top < s_size.Height; top += 16)
        {
            for (var left = 0; left < s_size.Width; left += 16)
            {
                var cell = GetCell(actual, left, top);
                var isGray = cell.SequenceEqual(GetCell(gray, left, top));
                var isWhole = cell.SequenceEqual(GetCell(whole, left, top));
                Assert.IsTrue(isGray || isWhole, $"Cell {left}, {top}");
                wholeCells += isGray ? 0 : 1;
                grayCells += isWhole ? 0 : 1;
            }
        }
        Assert.IsGreaterThan(40, wholeCells);
        Assert.IsGreaterThan(20, grayCells);

        static byte[] GetCell(byte[] pixels, int left, int top)
            => [.. Enumerable.Range(top, Math.Min(16, s_size.Height - top)).SelectMany(y => pixels.AsSpan((y * s_size.Width + left) * 4, Math.Min(16, s_size.Width - left) * 4).ToArray())];
    }

    [TestMethod]
    [DataRow(SubpixelOrder.None)]
    [DataRow(SubpixelOrder.Bgr)]
    public void NextFrames_AllocateNothing(SubpixelOrder order)
    {
        _renderer.MaxThreads = 1; // ThreadedDrawingTests has this test with more
        // The text moves, but it has the same images.
        DrawRandomTexts(new(5), 60);
        var picture = _recorder.Finish();
        var target = new WritableBitmap(s_size, Rgba, BitmapAlpha.Straight);
        var options = new RenderOptions { SubpixelOrder = order };
        Render(0);
        Render(16);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 5; i++)
        {
            Render(0);
            Render(16);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Render(int move) => _renderer.Render(target, picture, options with { Transform = Matrix3x2F64.CreateTranslation(move, 0) });
    }

    [TestMethod]
    [DataRow(SubpixelOrder.None)]
    [DataRow(SubpixelOrder.Bgr)]
    public void GlyphsThatAreNewInEachFrame_AllocateNothing(SubpixelOrder order) => NewThread.Run(() =>
    {
        _renderer.MaxThreads = 1;
        var target = new WritableBitmap(s_size, Rgba, BitmapAlpha.Straight);
        var options = new RenderOptions { SubpixelOrder = order };
        var random = new RandomNumbers(1);
        var glyphs = new uint[20];
        var positions = new PointF64[glyphs.Length];
        for (var i = 0; i < 100; i++)
        {
            Draw(); // Until each glyph was at each quarter of a pixel
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 50; i++)
        {
            Draw();
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Draw()
        {
            for (var i = 0; i < glyphs.Length; i++)
            {
                glyphs[i] = (uint)random.NextInt(OutlineCount) + 1;
                positions[i] = new(i * 14 + random.NextInt(8) / 8.0, 100 + random.NextInt(4));
            }
            _recorder.Clear();
            _recorder.DrawGlyphs(new GlyphSpan(_font, 15, glyphs, positions), Colors.White);
            _renderer.Render(target, _recorder, options);
        }
    });

    [TestMethod]
    public void OneGlyph_AllocatesNothingWhenItsColorsGetATable()
    {
        _renderer.MaxThreads = 1;
        _recorder.DrawGlyphs(new(_font, 10, [1], [new(2, 12)]), Colors.Black);
        var target = new WritableBitmap(new(16, 16), Rgba, BitmapAlpha.Straight);
        var options = new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.Rgb };
        _renderer.Render(target, _recorder, options);

        // Its colors are used once in each frame, so they get their table in a later one.
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 5; i++)
        {
            _renderer.Render(target, _recorder, options);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    public void ManyLevelsOfPictures_CountEachGlyph()
    {
        // Two copies of a picture in another one, 20 times. Without a limit for the glyphs, a billion of them would take minutes.
        var glyphs = new uint[1000];
        glyphs.AsSpan().Fill(1);
        var positions = new PointF64[1000];
        positions.AsSpan().Fill(new(20, 50));
        _recorder.DrawGlyphs(new(_font, 10, glyphs, positions), Colors.White);
        for (var i = 0; i < 20; i++)
        {
            var picture = _recorder.Finish();
            _recorder.Draw(picture);
            _recorder.Draw(picture);
        }
        _recorder.FillRect(new(0, 0, 300, 200), Colors.Black);
        var frame = new CellFrame(CellLimits.Default with { Items = 1000 });
        var view = new Rect32(Point32.Zero, s_size);
        frame.TryBuildCells(_recorder.Content, Matrix3x2F64.Identity, view, view, isEncoded: false, isClipped: true, ditheredBits: 8, default, isLimited: true);
        Assert.AreEqual(1000, frame.Items.Count); // The black rectangle comes too late
    }

    private CellFrame Build(CellLimits limits, SubpixelOrder order = SubpixelOrder.None)
    {
        var frame = new CellFrame(limits);
        var view = new Rect32(Point32.Zero, s_size);
        frame.TryBuildCells(_recorder.Content, Matrix3x2F64.Identity, view, view, isEncoded: false, isClipped: true, ditheredBits: 8, new(1, new(order, IsFitted: true)), isLimited: true);
        return frame;
    }

    private byte[] Render(BitmapRenderer renderer, RenderOptions options)
    {
        var pixels = new byte[s_size.Width * s_size.Height * 4];
        renderer.Render(GetSpan(pixels, BitmapAlpha.Straight), _recorder, options);
        return pixels;
    }

    private static BitmapSpan GetSpan(byte[] pixels, BitmapAlpha alpha) => new(pixels, s_size, s_size.Width * 4, Rgba, alpha);

    // Small and large texts, some turned as a whole or glyph by glyph, some with a gradient, some cut by a clip, and with emoji.
    private void DrawRandomTexts(RandomNumbers random, int count, bool clear = true)
    {
        if (clear)
        {
            _recorder.Clear();
        }
        for (var i = 0; i < count; i++)
        {
            var size = i % 6 == 0 ? random.Next(65, 150) : random.Next(5, 40);
            var center = new PointF64(random.Next(0, s_size.Width), random.Next(0, s_size.Height));
            var matrix = random.NextInt(4) switch
            {
                0 => Matrix3x2F64.CreateRotation(random.Next(-3, 3)),
                1 => new Matrix3x2F64(0, 1, -1, 0, 0, 0),
                _ => Matrix3x2F64.Identity,
            } * Matrix3x2F64.CreateTranslation(center.X, center.Y);
            var color = Color.FromSrgb((byte)random.NextInt(256), (byte)random.NextInt(256), (byte)random.NextInt(256), 255);
            var isTransparent = i % 5 == 0;
            Paint paint = i % 4 == 0 ? new LinearGradient(new(0, 0), new(100, 0), color, Colors.White) : color.WithAlpha(isTransparent ? 0.6f : 1);
            var glyphs = new uint[12];
            var positions = new PointF64[glyphs.Length];
            var rotations = new GlyphRotation[glyphs.Length];
            for (var j = 0; j < glyphs.Length; j++)
            {
                rotations[j] = i % 8 == 3 ? new(j * 0.5) : default;

                // A transparent emoji needs a layer.
                glyphs[j] = (uint)random.NextInt(isTransparent ? OutlineCount : OutlineCount + 2) + 1;
                positions[j] = new((j - 6) * size * 0.9, random.Next(-1, 1));
            }
            using var clip = (i % 7) switch
            {
                0 => _recorder.Clip(new RectF64(center.X - 40.3, center.Y - 20.7, center.X + 30.2, center.Y + 10.1)),
                1 => _recorder.Clip(new PathBuilder().AddPolygon(new(center.X - 60, center.Y), new(center.X, center.Y - 50), new(center.X + 80, center.Y + 30)).Build()),
                _ => default,
            };
            _recorder.DrawGlyphs(new(_font, size, glyphs, positions, rotations), paint, matrix);
        }
    }

    private static InventedFont CreateFont()
    {
        var random = new RandomNumbers(1);
        var font = new InventedFont(Colors.Red, Color.FromSrgb(255, 200, 0), Colors.Black) { Heights = (540, 710) };
        for (uint i = 1; i <= OutlineCount; i++)
        {
            // An arc with a hole, and a bar beside it. None overlap.
            var (width, height) = (random.Next(200, 500), i % 2 == 0 ? 540 : 710);
            font.Add(i, new PathBuilder().AddEllipse(new(50, 0, 50 + width, height)).MoveTo(new(120, height / 2)).QuadraticTo(new(50 + width / 2, height - 60), new(width - 20, height / 2))
                .QuadraticTo(new(50 + width / 2, 60), new(120, height / 2)).Close().AddRect(new(80 + width, 0, 80 + width + random.Next(40, 90), height)).Build());
        }
        return font
            .Add(Emoji, new Layers(new Shape(1, new Solid(1, 1)), new Shape(2, new Solid(TextColor, 0.75f)), new Shape(3, new Solid(0, 0.5f))))
            .Add(Picture, [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 80, 80, 80, 80], new(2, 2), new(0, -100, 1000, 900))
            .Add(100, new PathBuilder().AddRect(new(-10_000, -10_000, 10_000, 10_000)).Build())
            .Add(Cover, new Shape(100, new Solid(2, 1)))
            .Add(Shaded, new Shape(2, new Linear(new(0, 0), new(600, 0), new(0, 600), GradientSpread.Pad, (0, 0, 1), (1, 1, 1))));
    }

    /// <summary>Texts of which each one has glyphs that no other has.</summary>
    private sealed class RandomTexts(TextDrawingTests test) : IDisposable
    {
        public int GetLargestSize(int count)
        {
            var size = 0L;
            for (var i = 0; i < count; i++)
            {
                Draw(i);
                size = Math.Max(size, test.Build(CellLimits.Default).Glyphs.Size);
            }
            return (int)size;
        }

        public void Draw(int index)
        {
            test._recorder.Clear();
            Add(index);
        }

        public void Add(int index)
        {
            for (var row = 0; row < 8; row++)
            {
                var glyphs = Enumerable.Range(0, 20).Select(i => (uint)((i + row) % OutlineCount + 1)).ToArray();
                test._recorder.DrawGlyphs(new(test._font, 10 + index / 4.0 + row / 16.0, glyphs, [.. glyphs.Select((_, i) => new PointF64(i * 14.3, row * 22 + 20))]), Colors.Orange);
            }
        }

        public void Dispose() => test._recorder.Clear();
    }
}
