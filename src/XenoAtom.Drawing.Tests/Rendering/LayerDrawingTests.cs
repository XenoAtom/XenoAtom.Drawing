using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Testing.Filters;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors;

/// <summary>
/// Tests what only the renderer without a GPU does with layers. <c>LayerRenderingTests</c>, <c>BlendModeRenderingTests</c>,
/// <c>LayerFilterRenderingTests</c> and <c>BackdropRenderingTests</c> compare the pixels of both renderers with exact ones.
/// </summary>
[TestClass]
public sealed class LayerDrawingTests
{
    private const BitmapFormat Rgba = BitmapFormat.Rgba8Srgb;

    private static readonly Size32 s_size = new(300, 200);
    private static readonly RectF64 s_view = new(0, 0, 300, 200);
    private static readonly RectF64 s_everything = new(-1000, -1000, 1000, 1000);
    private static readonly BlendMode[] s_modes = Enum.GetValues<BlendMode>();

    private readonly BitmapRenderer _renderer = new();
    private RenderResult _result; // Of the last frame
    private readonly PictureRecorder _recorder = new();

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void LittleMemory_GivesTheSamePixels(int limit)
    {
        // As in BitmapRendererTests: each limit divides the area into more and more parts. A layer that is not in one of them still counts there.
        DrawRandomLayers(_recorder, new(3), 400);
        var options = new RenderOptions { Background = Colors.Teal.WithAlpha(0.3f) };
        var expected = Render(_renderer, options);
        var frame = Build(CellLimits.Default);
        Assert.IsGreaterThan(40, frame.Items.ToArray().Count(static item => item.Kind == CellItemKind.LayerStart));
        Assert.IsGreaterThan(5, frame.LayerDepth);
        Assert.IsTrue(frame.HasBackdrops);
        var edgeCount = Enumerable.Range(0, frame.Batch.Count).Sum(i => frame.Batch.GetResult(i).Edges.Length);
        var most = GetMostItemsOfACell(_recorder, Matrix3x2F64.Identity);
        Assert.IsLessThan(frame.Items.Count, most);
        foreach (var divisor in (int[])[1, 2, 5])
        {
            var limits = CellLimits.Default with { Divisions = int.MaxValue };
            limits = limit switch
            {
                1 => limits with { Items = Math.Max(frame.Items.Count / divisor, most) },
                2 => limits with { Edges = edgeCount / divisor },
                3 => limits with { RowItems = frame.RowItems.Count * 9 / 10 / divisor }, // The end of a layer gets its items also without room for them
                _ => limits with { Entries = 2000 / divisor },
            };
            Assert.IsTrue(limits.AreReached(_recorder.Content, Matrix3x2F64.Identity, s_size), $"{limits}");
            CollectionAssert.AreEqual(expected, Render(new BitmapRenderer(limits), options), $"{limits}");
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void WhatIsHidden_IsNotMissing(BlendSpace blendSpace)
    {
        // The painter leaves out what an opaque item covers in a cell. A shape with a little less alpha hides nothing, so all is drawn. The layers keep
        // their opacity: the recorder leaves out one that is opaque, and then a clip cuts each of its shapes.
        var options = new RenderOptions { BlendSpace = blendSpace };
        for (var i = 0; i < 40; i++)
        {
            DrawRandomLayers(_recorder, new(i), 40, opaque: 1);
            var actual = RenderFloats(options);
            DrawRandomLayers(_recorder, new(i), 40, opaque: 0.9999f);
            var expected = RenderFloats(options);
            for (var pixel = 0; pixel < expected.Length; pixel++)
            {
                // Some modes divide by small numbers, so not every pixel can be compared as closely.
                var error = Vector4D.GetError(expected[pixel], actual[pixel]);
                Assert.IsLessThan(0.02, error, $"Picture {i}, pixel {pixel % s_size.Width}, {pixel / s_size.Width}: {actual[pixel]} instead of {expected[pixel]}");
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AHoleInALayer_ShowsWhatIsBelow(bool isSeamless)
    {
        // The rectangle in the layer is opaque, but a mode above it removes a part of it.
        _recorder.FillRect(s_view, Colors.Red);
        using (_recorder.Layer(new LayerOptions { IsSeamless = isSeamless }))
        {
            _recorder.FillRect(s_view, Colors.Blue);
            Mix(BlendMode.DestinationOut, new(0, 0, 50, 50), Colors.Black);
        }
        var pixels = RenderFloats(default);
        Assert.AreEqual(new(1, 0, 0, 1), pixels[0]);
        Assert.AreEqual(new(0, 0, 1, 1), pixels[60]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AModeOrABackdropFarAway_LeavesNoSeam(bool isBackdrop)
    {
        // Two rectangles share an edge in the middle of a pixel, and something between them ends the samples, but only in its own cells.
        using (_recorder.Layer(new LayerOptions { IsSeamless = true }))
        {
            _recorder.FillRect(new(0, 0, 4.5, 200), Colors.Red);
            if (isBackdrop)
            {
                _recorder.DrawBackdrop(new RectF64(200, 100, 260, 140), new Backdrop { Blur = 4 });
            }
            else
            {
                Mix(BlendMode.Multiply, new(200, 100, 260, 140), Colors.Blue);
            }
            _recorder.FillRect(new(4.5, 0, 300, 200), Colors.Red);
        }
        var pixels = RenderFloats(default);
        for (var row = 0; row < 200; row++)
        {
            Assert.AreEqual(new(1, 0, 0, 1), pixels[row * 300 + 4], $"Row {row}");
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    public void SeamlessLayer_CanBeInLayersThatChangeNothing(int count)
    {
        // Where such a layer covers a whole cell, what is in it is drawn there as if it was not in a layer. At its edge, it is in one.
        DrawInLayers(count);
        var pixels = RenderFloats(default);
        for (var row = 0; row < 150; row++)
        {
            Assert.AreEqual(new(1, 0, 0, 1), pixels[row * 300 + 40], $"Row {row}");
        }

        void DrawInLayers(int count)
        {
            using var layer = _recorder.Layer(new LayerOptions { IsCutOnce = count > 0, IsSeamless = count == 0 });
            if (count > 0)
            {
                DrawInLayers(count - 1);
                return;
            }
            _recorder.FillRect(new(0, 0, 40.5, 150), Colors.Red);
            _recorder.FillRect(new(40.5, 0, 250, 150), Colors.Red);
        }
    }

    [TestMethod]
    public void LayerInASeamlessOne_HasNoSamples()
    {
        // Two shapes share an edge in the middle of a pixel. The inner layer is not seamless, so a quarter of what is below shines through, as with a GPU.
        // This is also so where the layer covers a whole cell, and what is in it could be drawn directly.
        using (_recorder.Layer(new LayerOptions { IsSeamless = true }))
        {
            using var layer = _recorder.Layer(new LayerOptions { IsCutOnce = true });
            _recorder.FillRect(new(0, 0, 40.5, 150), Colors.Red);
            _recorder.FillRect(new(40.5, 0, 250, 150), Colors.Red);
        }
        var pixels = RenderFloats(default);
        for (var row = 0; row < 150; row++)
        {
            Assert.AreEqual(new(0.75f, 0, 0, 0.75f), pixels[row * 300 + 40], $"Row {row}");
        }
    }

    [TestMethod]
    public void OnlySomeModes_RemoveOpaquePixels()
    {
        // The painter does not look at the alpha of a cell that stays opaque.
        RandomNumbers random = new(5);
        foreach (var mode in s_modes)
        {
            var removes = mode is BlendMode.Clear or BlendMode.Source or BlendMode.SourceIn or BlendMode.SourceOut or BlendMode.DestinationIn
                or BlendMode.DestinationOut or BlendMode.DestinationAtop or BlendMode.Xor;
            _recorder.Clear();
            _recorder.FillRect(s_view, Colors.Teal);
            for (var i = 0; i < 20; i++)
            {
                Mix(mode, RectF64.FromSize(random.Next(0, 200), random.Next(0, 100), 90.5, 90.5), Color.FromSrgb(200, 100, 50).WithAlpha(random.Next(0, 1)));
            }
            Assert.AreEqual(removes, RenderFloats(default).Any(static pixel => pixel.W < 1), $"{mode}");
        }
    }

    [TestMethod]
    public void NextFrames_AllocateNothing()
    {
        _renderer.MaxThreads = 1; // ThreadedDrawingTests has this test with more
        DrawRandomLayers(_recorder, new(5), 400);
        var picture = _recorder.Finish();
        var target = new WritableBitmap(s_size, Rgba, BitmapAlpha.Straight);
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
    }

    [TestMethod]
    [DataRow(1.0)]
    [DataRow(0.5)]
    public void PixelsThatALayerDoesNotTouch_KeepTheirBytes(double opacity)
    {
        // A mode that changes all pixels below it changes the ones of the picture, and not the ones of the target.
        var pixels = new byte[s_size.Width * s_size.Height * 4];
        new Random(1).NextBytes(pixels);
        for (var i = 3; i < pixels.Length; i += 8)
        {
            pixels[i] = 0;
        }
        var before = pixels.ToArray();
        _recorder.FillRect(new(40.5, 30, 90, 80), Colors.Orange);
        using (_recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn, Opacity = (float)opacity }))
        {
            _recorder.FillEllipse(new(50, 40, 120, 100), Colors.Black);
        }
        _renderer.Render(new BitmapSpan(pixels, s_size, s_size.Width * 4, Rgba, BitmapAlpha.Straight), _recorder, default);
        var changes = 0;
        for (var i = 0; i < pixels.Length; i++)
        {
            int x = i / 4 % s_size.Width, y = i / 4 / s_size.Width;
            if (x is < 50 or >= 90 || y is < 40 or >= 80)
            {
                Assert.AreEqual(before[i], pixels[i], $"Pixel {x}, {y}");
            }
            changes += before[i] != pixels[i] ? 1 : 0;
        }
        Assert.IsGreaterThan(2000, changes);
    }

    [TestMethod]
    public void Plus_IsLimitedAfterTheSum()
    {
        // The target has 8 bits. 1.5 becomes 1 before it is multiplied by a half.
        _recorder.FillRect(s_view, Color.FromLinear(0.75f, 0.25f, 0));
        Mix(BlendMode.Plus, new(10, 10, 20.5, 20), Color.FromLinear(0.75f, 0.25f, 0.5f));
        Mix(BlendMode.Multiply, s_view, Color.FromLinear(0.5f, 0.5f, 0.5f));
        var pixels = MemoryMarshal.Cast<byte, ColorRgba8>(Render(_renderer, default)).ToArray();
        Assert.AreEqual((ColorRgba8)Color.FromLinear(0.5f, 0.25f, 0.25f), pixels[15 * s_size.Width + 15]);
        Assert.AreEqual((ColorRgba8)Color.FromLinear(0.375f, 0.125f, 0), pixels[15 * s_size.Width + 30]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MoreThan64LayersInEachOther_AreNotDrawn(bool hasPictures)
    {
        // Each one adds a column. What is in the 65th is left out, and everything after it is there again. Pictures can only be 64 levels deep, so
        // each of them has two layers.
        const int count = 70;
        if (hasPictures)
        {
            var picture = Picture.Empty;
            for (var i = count - 2; i >= 0; i -= 2)
            {
                using (_recorder.Layer(new LayerOptions { BlendMode = BlendMode.Lighten }))
                {
                    AddColumn(i);
                    using var layer = _recorder.Layer(new LayerOptions { BlendMode = BlendMode.Lighten });
                    AddColumn(i + 1);
                    _recorder.Draw(picture);
                }
                picture = _recorder.Finish();
            }
            _recorder.Draw(picture);
        }
        else
        {
            AddLayer(0);
        }
        _recorder.FillRect(new(count * 2, 0, count * 2 + 2, 4), Colors.White);
        var pixels = RenderFloats(default);
        for (var i = 0; i <= count; i++)
        {
            Assert.AreEqual(i is < 64 or count ? Vector4.One : default, pixels[2 * i], $"Column {i}");
        }

        void AddLayer(int index)
        {
            using var layer = _recorder.Layer(new LayerOptions { BlendMode = BlendMode.Lighten });
            AddColumn(index);
            if (index < count - 1)
            {
                AddLayer(index + 1);
            }
        }

        void AddColumn(int index)
        {
            _recorder.FillRect(new(index * 2, 0, index * 2 + 2, 4), Colors.White);
            _recorder.FillRect(new(index * 2, 0, index * 2 + 2, 2), Colors.White); // With one shape, there would be no layer
        }
    }

    [TestMethod]
    public void SmallStack_LeavesOutWhatIsTooDeep()
    {
        // A stack without place ends the process, so the renderer asks before each level. After that, it can draw everything again.
        for (var i = 0; i < 60; i++)
        {
            var picture = _recorder.Finish();
            using var layer = _recorder.Layer(new LayerOptions { Opacity = 0.9f, IsSeamless = i % 2 == 0 });
            _recorder.FillRect(new(0, 0, 40, 40), Colors.Red);
            _recorder.FillEllipse(new(i, 0, 40 + i, 40), Colors.Blue);
            _recorder.Draw(picture);
        }
        var (expected, complete) = NewThread.Run(NewThread.LargeStack, () => (Render(new(), default), _result));
        Assert.AreEqual(default, complete);
        var (actual, result) = NewThread.RunWithLittleStack(() => (Pixels: Render(_renderer, default), Result: _result), static drawn => drawn.Pixels.AsSpan().ContainsAnyExcept((byte)0));
        CollectionAssert.AreNotEqual(expected, actual);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Nesting }, result);
        CollectionAssert.AreEqual(expected, NewThread.Run(NewThread.LargeStack, () => Render(_renderer, default)));
        Assert.AreEqual(default, _result);
    }

    [TestMethod]
    public void AnyNumbers_DoNotFail()
    {
        var random = new RandomNumbers(4);
        foreach (var format in (BitmapFormat[])[Rgba, BitmapFormat.RgbaF16Linear])
        {
            var target = new WritableBitmap(new(90, 70), format, BitmapAlpha.PremultipliedLinear);
            for (var i = 0; i < (Vector128.IsHardwareAccelerated ? 2000 : 500); i++)
            {
                _recorder.Clear();
                var matrix = random.NextInt(3) == 0 ? new Matrix3x2F64(Next(), Next(), Next(), Next(), Next(), Next()) : Matrix3x2F64.Identity;
                _recorder.FillRect(new(Next(), Next(), Next(), Next()), CreateColor());
                using (_recorder.Layer(CreateOptions()))
                {
                    _recorder.FillRect(new(Next(), Next(), Next(), Next()), CreateColor(), matrix);
                    using (_recorder.Layer(CreateOptions()))
                    {
                        _recorder.FillEllipse(new(Next(), Next(), Next(), Next()), CreateColor(), matrix);
                        _recorder.FillRect(new(10, 10, 60, 50), new LinearGradient(new(Next(), Next()), new(Next(), Next()), CreateColor(), CreateColor()));
                    }
                    _recorder.DrawBackdrop(new(new(Next(), Next(), Next(), Next()), random.Next(0, 9)), new Backdrop { ColorMatrix = CreateMatrix(), Blur = NextBlur() }, matrix);
                }
                _recorder.DrawShadow(new(new(Next(), Next(), Next(), Next()), Math.Abs(Next())), new Shadow { Color = CreateColor(), Offset = new(Next(), Next()), Blur = Next(), Spread = Next(), IsInner = i % 3 == 0 }, matrix);
                _recorder.DrawBackdrop(new RectF64(Next(), Next(), Next(), Next()), new Backdrop { ColorMatrix = CreateMatrix(), Blur = NextBlur() });
                _renderer.Render(target, _recorder, new RenderOptions
                {
                    Transform = i % 7 == 0 ? new(Next(), Next(), Next(), Next(), Next(), Next()) : Matrix3x2F64.Identity,
                    Background = i % 5 == 0 ? CreateColor() : null,
                    BlendSpace = (BlendSpace)(i % 2),
                });
            }
        }

        double Next() => random.NextInt(8) == 0 ? random.NextAny() : random.NextInt(3) == 0 ? random.NextFinite() : random.Next(-50, 150);

        float NextFloat() => random.NextInt(8) == 0 ? (float)random.NextAny() : (float)random.Next(-0.5, 1.5);

        Color CreateColor() => Color.FromLinear(NextFloat(), NextFloat(), NextFloat(), (float)random.Next(0, 1.2));

        ColorMatrix CreateMatrix() => new(CreateRow(), CreateRow(), CreateRow(), CreateRow(), CreateRow());

        Vector4 CreateRow() => new(NextFloat(), NextFloat(), NextFloat(), NextFloat());

        LayerOptions CreateOptions() => new()
        {
            BlendMode = (BlendMode)random.NextInt(s_modes.Length + 1),
            Opacity = NextFloat(),
            ColorMatrix = random.NextInt(3) == 0 ? CreateMatrix() : null,
            IsLuminanceMask = random.NextInt(3) == 0,
            TintColor = random.NextInt(3) == 0 ? CreateColor() : null,
            IsSeamless = random.NextInt(3) == 0,
            IsCutOnce = random.NextInt(3) == 0,
            Blur = NextBlur(),
        };

        double NextBlur() => random.NextInt(3) switch { 0 => random.NextAny(), 1 => random.Next(0, 30), _ => 0 };
    }

    private void Mix(BlendMode mode, RectF64 rect, Color color)
    {
        using var layer = _recorder.Layer(new LayerOptions { BlendMode = mode });
        _recorder.FillRect(rect, color);
    }

    private CellFrame Build(CellLimits limits) => Build(_recorder, Matrix3x2F64.Identity, limits, new(Point32.Zero, s_size));

    private static CellFrame Build(PictureRecorder recorder, in Matrix3x2F64 transform, CellLimits limits, Rect32 view)
    {
        var frame = new CellFrame(limits);
        frame.TryBuildCells(recorder.Content, transform, view, new(Point32.Zero, s_size), isEncoded: false, isClipped: true, ditheredBits: 8, default, isLimited: true);
        return frame;
    }

    /// <summary>Gets how many items a frame of 300 × 200 pixels must have a place for. With fewer, a single cell loses some.</summary>
    internal static int GetMostItemsOfACell(PictureRecorder recorder, in Matrix3x2F64 transform)
    {
        var (most, depth) = (0, 0);
        for (var y = 0; y < s_size.Height; y += 16)
        {
            for (var x = 0; x < s_size.Width; x += 16)
            {
                var frame = Build(recorder, transform, CellLimits.Default, Rect32.Intersect(new(x, y, x + 16, y + 16), new(Point32.Zero, s_size)));
                (most, depth) = (Math.Max(most, frame.Items.Count), Math.Max(depth, frame.LayerDepth));
            }
        }
        return most + depth; // Also for the starts of layers that turn out to be empty
    }

    private byte[] Render(BitmapRenderer renderer, RenderOptions options)
    {
        var pixels = new byte[s_size.Width * s_size.Height * 4];
        _result = renderer.Render(new BitmapSpan(pixels, s_size, s_size.Width * 4, Rgba, BitmapAlpha.Straight), _recorder, options);
        return pixels;
    }

    private Vector4[] RenderFloats(RenderOptions options)
    {
        var pixels = new Half[s_size.Width * s_size.Height * 4];
        _renderer.Render(new BitmapSpan(MemoryMarshal.AsBytes(pixels.AsSpan()), s_size, s_size.Width * 8, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear), _recorder, options);
        return [.. Enumerable.Range(0, pixels.Length / 4).Select(i => new Vector4((float)pixels[i * 4], (float)pixels[i * 4 + 1], (float)pixels[i * 4 + 2], (float)pixels[i * 4 + 3]))];
    }

    // Layers in each other with shapes, clips, pictures and backdrops. Many shapes are opaque, and many are as large as everything. Without a blur, the
    // pictures are the same ones as before there was one.
    internal static void DrawRandomLayers(PictureRecorder recorder, RandomNumbers random, int count, float opaque = 1, double maxBlur = 0, bool hasGraphs = true)
    {
        recorder.Clear();
        DrawMoreLayers(recorder, random, count, opaque, maxBlur, hasGraphs);
    }

    internal static void DrawMoreLayers(PictureRecorder recorder, RandomNumbers random, int count, float opaque = 1, double maxBlur = 0, bool hasGraphs = true)
    {
        var left = count;
        while (left > 0)
        {
            AddItems(recorder, 0);
        }

        void AddItems(PictureRecorder recorder, int depth)
        {
            for (var itemCount = 1 + random.NextInt(6); itemCount > 0 && left > 0; itemCount--)
            {
                left--;
                var center = new PointF64(random.Next(0, 300), random.Next(0, 200));
                var rect = random.NextInt(4) == 0 ? s_everything : RectF64.FromPoints(center, new(random.Next(-30, 330), random.Next(-30, 230)));
                var matrix = random.NextInt(3) == 0 ? Matrix3x2F64.CreateRotation(random.Next(0, 6), center) : Matrix3x2F64.Identity;
                var color = Color.FromLinear((float)random.Next(0.1, 1), (float)random.Next(0.1, 1), (float)random.Next(0.1, 1), random.NextInt(3) > 0 ? opaque : (float)random.Next(0.2, 1));
                switch (random.NextInt(13))
                {
                    case 0 when depth < 9:
                        using (random.NextInt(2) == 0 ? recorder.Clip(rect, matrix) : recorder.Clip(CreatePath(rect), matrix))
                        {
                            AddItems(recorder, depth + 1);
                        }
                        break;
                    case 1 when depth < 9:
                        var inner = new PictureRecorder();
                        AddItems(inner, depth + 1);
                        recorder.Draw(inner.Finish(), Matrix3x2F64.CreateTranslation(random.NextInt(40) - 20, 0));
                        break;
                    case 2 or 3 or 4 or 5 when depth < 9:
                        var options = new LayerOptions
                        {
                            BlendMode = random.NextInt(3) > 0 ? BlendMode.SourceOver : s_modes[random.NextInt(s_modes.Length)],
                            Opacity = random.NextInt(2) == 0 ? 1 : (float)random.Next(0.2, 1),
                            ColorMatrix = random.NextInt(6) == 0 ? ColorMatrix.CreateSaturation((float)random.Next(0, 2)) : null,
                            TintColor = random.NextInt(12) == 0 ? color : null,
                            IsSeamless = random.NextInt(4) == 0,
                            IsCutOnce = itemCount % 2 == 0, // Some layers change nothing, and stay
                            Blur = NextBlur(3),
                        };
                        if (hasGraphs && maxBlur > 0 && random.NextInt(4) == 0)
                        {
                            options = options with { Blur = 0, ColorMatrix = null, TintColor = null, Filter = RandomFilters.CreateAny(() => random.Next(0, 1), 4, maxBlur, 20, rect, new(1, 1)) };
                        }
                        if (hasGraphs && maxBlur > 0 && random.NextInt(4) == 0)
                        {
                            options = options with { BackdropFilter = RandomFilters.CreateAny(() => random.Next(0, 1), 3, maxBlur, 20, rect, new(1, 1)), BackdropArea = new(rect, 12) };
                        }
                        using (recorder.Layer(options))
                        {
                            AddItems(recorder, depth + 1);
                        }
                        break;
                    case 6 when random.NextInt(3) == 0:
                        recorder.DrawBackdrop(new(rect, 12), new Backdrop { ColorMatrix = ColorMatrix.CreateSaturation((float)random.Next(0, 2)), Blur = NextBlur(2) }, matrix);
                        break;
                    case 7:
                        recorder.FillEllipse(rect, color, matrix);
                        break;
                    case 8:
                        recorder.Fill(CreatePath(rect), color, matrix);
                        break;
                    case 9:
                        recorder.DrawShadow(new(rect, 20), new Shadow { Color = color, Blur = random.Next(1, 40), Spread = random.Next(-5, 5), IsInner = random.NextInt(3) == 0 }, matrix);
                        break;
                    case 10:
                        recorder.FillRect(rect, new LinearGradient(center, rect.BottomRight, color, Color.FromLinear(0.2f, 0.4f, 0.9f, color.A)), matrix);
                        break;
                    default:
                        recorder.FillRect(rect, color, matrix);
                        break;
                }
            }
        }

        double NextBlur(int oneOf) => maxBlur > 0 && random.NextInt(oneOf) == 0 ? random.Next(0.3, maxBlur) : 0;

        static GeometryPath CreatePath(RectF64 rect)
            => new PathBuilder().MoveTo(rect.TopLeft).QuadraticTo(rect.TopRight, rect.BottomRight).LineTo(rect.BottomLeft).LineTo(rect.TopRight).Build();
    }
}
