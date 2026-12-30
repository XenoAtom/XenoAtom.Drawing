using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Testing.Filters;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors;

/// <summary>
/// Tests what only the renderer without a GPU does with blurs. <c>LayerFilterRenderingTests</c> and <c>BackdropRenderingTests</c> compare the pixels of
/// both renderers with exact ones.
/// </summary>
[TestClass]
public sealed class BlurDrawingTests
{
    private const BitmapFormat Rgba = BitmapFormat.Rgba8Srgb;

    private static readonly Size32 s_size = new(300, 200);

    private readonly BitmapRenderer _renderer = new();
    private RenderResult _result; // Of the last frame
    private readonly PictureRecorder _recorder = new();

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    public void LittleMemory_GivesTheSamePixels(int limit)
    {
        // As in LayerDrawingTests: each limit divides the area into more and more parts, and also the ones of the layers in it. The smallest limit is what one
        // cell needs, because a cell is not divided: it would leave out the rest.
        // Every cell is drawn alone, with all that its blurs read, which takes long without SIMD. So all is drawn with half of its size: this is a quarter of the
        // cells, with the same layers and backdrops in each other. In most random pictures, one cell needs nearly as much as all of them. In this one, it does not.
        LayerDrawingTests.DrawRandomLayers(_recorder, new(169), 300, maxBlur: 20, hasGraphs: false);
        var targetSize = new Size32(s_size.Width / 2, s_size.Height / 2);
        var options = new RenderOptions { Background = Colors.Teal.WithAlpha(0.3f), Transform = Matrix3x2F64.CreateScale(0.5) };
        var expected = Render(_renderer, options, targetSize);
        var all = new Rect32(Point32.Zero, targetSize);
        var frame = Build(all, options.Transform);
        Assert.IsGreaterThan(5, frame.Blurs.Count);
        Assert.IsGreaterThan(2, frame.Backdrops.Count);
        int[] sizes = limit switch
        {
            4 => [100, 50, 1], // The last one divides each row into its cells
            5 => [60 << 10, 40 << 10, 24 << 10], // With less, the pictures of one cell have no room
            _ => GetSizes(),
        };
        foreach (var size in sizes)
        {
            var limits = GetLimits(size);
            Assert.IsTrue(limits.AreReached(_recorder.Content, options.Transform, targetSize), $"{limits}");
            CheckEqual(expected, Render(new BitmapRenderer(limits with { Divisions = int.MaxValue }), options, targetSize), $"{limits}", targetSize.Width);
        }

        CellLimits GetLimits(int size) => limit switch
        {
            1 => CellLimits.Default with { Items = size },
            2 => CellLimits.Default with { Edges = size },
            3 => CellLimits.Default with { RowItems = size },
            4 => CellLimits.Default with { Entries = size },
            _ => CellLimits.Default with { SurfacePixels = size },
        };

        int[] GetSizes()
        {
            var count = limit switch
            {
                1 => frame.Items.Count,
                2 => Enumerable.Range(0, frame.Batch.Count).Sum(i => frame.Batch.GetResult(i).Edges.Length),
                _ => frame.RowItems.Count,
            };

            // The last shape can have more edges than there is room for, and the end of a layer more items of rows. So a limit just below the count can be enough.
            var size = count;
            do
            {
                size = size * 9 / 10;
            } while (size > 0 && !GetLimits(size).AreReached(_recorder.Content, options.Transform, targetSize));
            var need = GetNeedOfACell(count + frame.LayerDepth); // The starts of layers that turn out to be empty count too
            Assert.IsLessThan(size, need);
            return [size, (size + need) / 2, need];
        }

        // The smallest limit with which each cell has all its pixels if it is drawn alone. Its blurred layers and its clips have tiles of their own, and one of
        // them can need more than the rest of the cell.
        int GetNeedOfACell(int size)
        {
            var need = 1;
            for (var y = 0; y < targetSize.Height; y += 16)
            {
                for (var x = 0; x < targetSize.Width; x += 16)
                {
                    var cell = Rect32.Intersect(all, Rect32.FromSize(x, y, 16, 16));
                    if (IsEnough(cell, need))
                    {
                        continue;
                    }
                    var (tooSmall, enough) = (need, size);
                    Assert.IsTrue(IsEnough(cell, enough), $"The cell at {x}, {y} is wrong if it is drawn alone");
                    while (enough - tooSmall > 1)
                    {
                        var middle = (tooSmall + enough) / 2;
                        (tooSmall, enough) = IsEnough(cell, middle) ? (tooSmall, middle) : (middle, enough);
                    }
                    need = enough;
                }
            }
            return need;
        }

        bool IsEnough(Rect32 cell, int size)
            => HaveSamePixels(expected, Render(new BitmapRenderer(GetLimits(size)), options with { Area = cell }, targetSize), cell, targetSize.Width);
    }

    [TestMethod]
    [DataRow("LayerWithoutItems")]
    [DataRow("RowsBelowBackdrops")]
    [DataRow("PicturesOfBackdrops")]
    [DataRow("EmptyPartsOfLayers")]
    public void LimitsOfRarePictures_GiveTheSamePixels(string kind)
    {
        // Random pictures reach other limits first.
        CellLimits limits;
        switch (kind)
        {
            case "LayerWithoutItems":
                // The layer at the end gets the last place, and there is none for its content. So it is not an empty one.
                limits = CellLimits.Default with { Items = 6 };
                for (var i = 0; i < 5; i++)
                {
                    _recorder.FillRect(new(10, 10 + i * 30, 100, 30 + i * 30), Colors.Teal);
                }
                using (_recorder.Layer(0.5f))
                {
                    _recorder.FillRect(new(160, 20, 240, 120), Colors.Red);
                    _recorder.FillRect(new(200, 60, 280, 180), Colors.Gold);
                }
                break;
            case "RowsBelowBackdrops":
                // Small backdrops with a large blur: there are more rows below them than items in all rows.
                limits = CellLimits.Default with { RowItems = 40 };
                AddBackdrops(15, 16, 8);
                break;
            case "PicturesOfBackdrops":
                // Each picture has room, but not all of them together.
                limits = CellLimits.Default with { SurfacePixels = 40_000 };
                AddBackdrops(10, 50, 6);
                break;
            default:
                // Most parts of the picture have nothing of these layers, although they are between the two corners. They must give their pictures back.
                limits = CellLimits.Default with { SurfacePixels = 40_000 };
                for (var i = 0; i < 3; i++)
                {
                    using var layer = _recorder.Layer(new LayerOptions { Blur = 4 });
                    _recorder.FillRect(RectF64.FromSize(10 + i * 10, 10, 20, 20), Colors.Red);
                    _recorder.FillRect(RectF64.FromSize(270 - i * 10, 170, 20, 20), Colors.Blue);
                }
                break;
        }
        Assert.IsTrue(limits.AreReached(_recorder.Content, Matrix3x2F64.Identity, s_size));
        CheckEqual(Render(_renderer, default), Render(new BitmapRenderer(limits with { Divisions = int.MaxValue }), default), $"{limits}");

        void AddBackdrops(int count, double size, double blur)
        {
            _recorder.FillRect(new(0, 0, 300, 200), new LinearGradient(default, new(300, 200), Colors.Red, Colors.Blue));
            for (var i = 0; i < count; i++)
            {
                _recorder.DrawBackdrop(RectF64.FromSize(4 + i % 5 * 60, 16 + i / 5 * 64, size, size), new Backdrop { Blur = blur });
            }
        }
    }

    [TestMethod]
    public void LayersInABlurredLayer_GiveTheirPicturesBack()
    {
        // The last blur needs two large pictures at once. When it begins, nobody needs the small ones of the layers inside any more.
        Assert.AreEqual(GetNeededPixels(innerBlur: 0), GetNeededPixels(innerBlur: 2));

        int GetNeededPixels(double innerBlur)
        {
            _recorder.Clear();
            using (_recorder.Layer(new LayerOptions { Blur = 2 }))
            {
                _recorder.FillRect(new(0, 0, 300, 200), Colors.Teal);
                for (var i = 0; i < 3; i++)
                {
                    using var layer = _recorder.Layer(new LayerOptions { Blur = innerBlur, Opacity = 0.5 });
                    _recorder.FillRect(RectF64.FromSize(40 + i * 80, 80, 20, 20), Colors.Red);
                }
            }
            var (tooFew, enough) = (0, CellLimits.Default.SurfacePixels);
            while (enough - tooFew > 1)
            {
                var pixels = tooFew + (enough - tooFew) / 2;
                var limits = CellLimits.Default with { SurfacePixels = pixels };
                (tooFew, enough) = limits.AreReached(_recorder.Content, Matrix3x2F64.Identity, s_size) ? (pixels, enough) : (tooFew, pixels);
            }
            return enough;
        }
    }

    [TestMethod]
    public void BackdropsThatReadEachOther_AreTheSameInAnArea()
    {
        for (var i = 0; i < 8; i += 2)
        {
            _recorder.FillRect(new(i * 40, 0, i * 40 + 40, 200), Colors.Teal);
        }

        // Each one reads the pixels of the one before it, which are not in the area.
        for (var i = 0; i < 8; i++)
        {
            _recorder.DrawBackdrop(RectF64.FromSize(20 + i * 20, 50, 20, 100), new Backdrop { Blur = 8 });
        }
        var options = new RenderOptions { Background = Colors.White };
        var expected = Render(_renderer, options);
        for (var i = 0; i < 8; i++)
        {
            var area = Rect32.FromSize(25 + i * 20, 90, 10, 10);
            Assert.IsTrue(HaveSamePixels(expected, Render(_renderer, options with { Area = area }), area, s_size.Width), $"Backdrop {i}");
        }
    }

    /// <summary>There is a limit for how much backdrops over each other read. The ones below an opaque rectangle count for an area as they do for a frame.</summary>
    [TestMethod]
    public void BackdropsBelowACover_CountInAnAreaToo()
    {
        var (size, area) = (new Size32(512, 512), new Rect32(0, 0, 16, 16));
        AddBackdrops(28);
        _recorder.FillRect(new(0, 0, 512, 512), Colors.White);
        _recorder.FillRect(new(4, 4, 9, 9), Colors.Red);
        AddBackdrops(29);
        var options = new RenderOptions { Background = Colors.White };
        var expected = Render(_renderer, options, size);
        var result = _result;
        Assert.IsTrue(HaveSamePixels(expected, Render(_renderer, options with { Area = area }, size), area, size.Width));
        Assert.AreEqual((RenderLimitKinds.LayerPixels, result), (result.OmittedBy, _result));

        void AddBackdrops(int count)
        {
            for (var i = 0; i < count; i++)
            {
                using var layer = _recorder.Layer(new LayerOptions { BackdropFilter = new BlurFilter(2), BackdropArea = new RectF64(0, 0, 512, 512) });
            }
        }
    }

    [TestMethod]
    public void AnAreaOfAFrame_KeepsNoPicture()
    {
        var picture = DrawArea(_renderer);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(picture.TryGetTarget(out _));
        GC.KeepAlive(_renderer);

        // Code that the JIT has not optimized can keep the objects of its variables until it returns.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference<Picture> DrawArea(BitmapRenderer renderer)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(new(10, 10, 60, 60), Colors.Red);
            using (recorder.Layer(new LayerOptions { BackdropFilter = new BlurFilter(8), BackdropArea = new RectF64(0, 0, 100, 100) }))
            {
            }
            var picture = recorder.Finish();
            var pixels = new byte[s_size.Width * s_size.Height * 4];
            renderer.Render(new BitmapSpan(s_size, Rgba, BitmapAlpha.Straight, pixels, s_size.Width * 4), picture, new RenderOptions { Area = new Rect32(20, 20, 30, 30), Background = Colors.White });
            return new(picture);
        }
    }

    /// <summary>A <see cref="float"/> has no exact number for the last pixels of such a bitmap.</summary>
    [TestMethod]
    [DataRow(ImageTile.Clamp)]
    [DataRow(ImageTile.Repeat)]
    [DataRow(ImageTile.Mirror)]
    public void TheLastPixelsOfAWideBitmap_HaveTheirOwnEdges(ImageTile edges)
    {
        const int left = 1 << 24;
        var size = new Size32(left + 4, 1);
        _recorder.FillRect(new(left, 0, left + 4, 1), Colors.Red);
        using (_recorder.Layer(new LayerOptions { BackdropFilter = new BlurFilter(2) { Edges = edges }, BackdropArea = new RectF64(left, 0, left + 1, 1) }))
        {
        }
        var pixels = Render(_renderer, new RenderOptions { Area = new Rect32(left, 0, left + 4, 1), Background = Colors.White }, size);
        Assert.IsTrue(pixels[^16..^12] is [>= 254, 0, 0, 255], $"{string.Join(' ', pixels[^16..^12])}"); // The pattern of 8 bits can take one step
        Assert.AreEqual(default, _result);
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void WhatIsHidden_IsNotMissing(BlendSpace blendSpace)
    {
        // As in LayerDrawingTests. A blurred backdrop hides what is below it, but it is not opaque.
        var options = new RenderOptions { BlendSpace = blendSpace };
        for (var i = 0; i < (Vector128.IsHardwareAccelerated ? 40 : 10); i++)
        {
            LayerDrawingTests.DrawRandomLayers(_recorder, new(500 + i), 40, opaque: 1, maxBlur: 20);
            var actual = RenderFloats(options);
            LayerDrawingTests.DrawRandomLayers(_recorder, new(500 + i), 40, opaque: 0.9999f, maxBlur: 20);
            var expected = RenderFloats(options);
            for (var pixel = 0; pixel < expected.Length; pixel++)
            {
                var error = Vector4D.GetError(expected[pixel], actual[pixel]);
                Assert.IsLessThan(0.02, error, $"Picture {i}, pixel {pixel % s_size.Width}, {pixel / s_size.Width}: {actual[pixel]} instead of {expected[pixel]}");
            }
        }
    }

    [TestMethod]
    public void NextFrames_AllocateNothing()
    {
        _renderer.MaxThreads = 1; // ThreadedDrawingTests has this test with more
        LayerDrawingTests.DrawRandomLayers(_recorder, new(5), 300, maxBlur: 20);
        var picture = _recorder.Finish();
        var target = new WritableBitmap(s_size, Rgba, BitmapAlpha.Straight);
        var options = new RenderOptions { Background = Colors.Teal.WithAlpha(0.5f) };
        var area = options with { Area = new Rect32(40, 30, 90, 70) };
        for (var i = 0; i < 2; i++)
        {
            RenderAll();
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < (Vector128.IsHardwareAccelerated ? 5 : 2); i++)
        {
            RenderAll();
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void RenderAll()
        {
            _renderer.Render(target, picture);
            _renderer.Render(target, picture, options);
            _renderer.Render(target, picture, area);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABlurOfALargeTarget_IsDrawnInParts(bool isBackdrop)
    {
        // The pictures of one blur would need twice the memory that all have. The size of a target must not use up the divisions for what is in it.
        var size = new Size32(5000, 150);
        for (var i = 0; i < 60; i++)
        {
            _recorder.FillRect(new(i * 90, 20, i * 90 + 40, 130), i % 2 == 0 ? Colors.Teal : Colors.Gold);
        }
        if (isBackdrop)
        {
            _recorder.DrawBackdrop(new RectF64(100, 30, 4900, 120), new Backdrop { Blur = 24 });
        }
        else
        {
            using var layer = _recorder.Layer(new LayerOptions { Blur = 24 });
            _recorder.StrokeLine(new(100, 30), new(4900, 120), new Stroke(9), Colors.Red);
            _recorder.StrokeLine(new(100, 120), new(4900, 30), new Stroke(9), Colors.Blue);
        }
        var expected = Render(_renderer, default, size);
        var actual = Render(new BitmapRenderer(CellLimits.Default with { SurfacePixels = 1 << 20, Divisions = 0 }), default, size);
        CheckEqual(expected, actual, "In parts", size.Width);
        Assert.IsGreaterThan(100, expected.Chunk(4).Skip(size.Width * 75).Take(size.Width).Select(static pixel => BitConverter.ToUInt32(pixel)).Distinct().Count());
    }

    [TestMethod]
    public void ABackdropFarOutsideOfTheTarget_ChangesNothing()
    {
        // The picture that is blurred only has the pixels that can be seen, but its first cell begins before them. A backdrop can be in this cell alone, and
        // then there is nothing that it could read.
        _recorder.Clear();
        Draw(null);
        var expected = Render(_renderer, default);
        Assert.IsTrue(expected.AsSpan().ContainsAnyExcept((byte)0));
        for (var left = -40; left < 0; left++)
        {
            _recorder.Clear();
            Draw(new(left, 40, left + 3, 80));
            CheckEqual(expected, Render(_renderer, default), $"Left {left}");
            _recorder.Clear();
            Draw(new(40, left, 80, left + 3));
            CheckEqual(expected, Render(_renderer, default), $"Top {left}");
        }

        void Draw(RectF64? backdrop)
        {
            using var layer = _recorder.Layer(new LayerOptions { Blur = 4 });
            _recorder.FillRect(new(-100, -100, 200, 90), Colors.Teal);
            if (backdrop is { } area)
            {
                _recorder.DrawBackdrop(area, new Backdrop { Blur = 6 }); // One color stays the same
            }
        }
    }

    [TestMethod]
    [DataRow(0, 1 << 16)]
    [DataRow(1 << 16, 200)]
    public void ABlurWithoutRoom_DoesNotApplyItsMask(int blurredPixels, int surfacePixels)
    {
        var view = new Rect32(0, 0, 16, 16);
        _recorder.FillRect(view, Colors.White);
        using (_recorder.Layer(new LayerOptions { Blur = 4, BlendMode = BlendMode.DestinationIn }))
        {
            _recorder.FillRect(new(4, 4, 12, 12), Colors.Black);
        }

        // The mode would remove everything below a transparent layer. One that is left out changes nothing.
        var options = CellFrameOptions.Create(Matrix3x2F64.Identity, view, BlendSpace.Linear, true, 8, default);
        options.MaxBlurredPixels = blurredPixels;
        var renderer = new CellRenderer(CellLimits.Default with { SurfacePixels = surfacePixels });
        var pixels = new byte[16 * 16 * 4];
        var target = new BitmapSpan(view.Size, Rgba, BitmapAlpha.Straight, pixels, 16 * 4);
        renderer.Draw(_recorder.Content, options, view, new(target, view, BlendSpace.Linear, null));
        Assert.IsFalse(pixels.AsSpan().ContainsAnyExcept(byte.MaxValue));
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels }, renderer.Result);
    }

    /// <summary>Each half of a pile of backdrops needs nearly all of it, so it is not divided. What is beside it still has room.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APileOfBackdrops_IsNotDividedForNothing(bool isInLayers)
    {
        var size = new Size32(512, 128);
        for (var i = 0; i < 200; i++)
        {
            _recorder.FillRect(new(0, 0, 160, 80), Color.FromSrgb((byte)i, 120, 200, 60));
            using var layer = isInLayers ? _recorder.Layer(new LayerOptions()) : default;
            if (isInLayers)
            {
                _recorder.FillRect(new(0, 0, 160, 80), Color.FromSrgb(200, (byte)i, 90, 60));
            }
            _recorder.DrawBackdrop(new RectF64(20, 20, 140, 60), new Backdrop { Blur = 3 });
        }
        _recorder.FillRect(new(400, 30, 450, 90), Colors.Gold);
        _recorder.DrawBackdrop(new RectF64(380, 20, 480, 100), new Backdrop { Blur = 3 });
        var expected = Render(_renderer, default, size);
        Assert.IsTrue(_result.IsComplete);

        // There is room for about 50 of them
        var renderer = new BitmapRenderer(CellLimits.Default with { SurfacePixels = 1 << 18 });
        var actual = Render(renderer, default, size);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels }, _result);
        Assert.IsLessThanOrEqualTo(4, CellLimits.Default.Divisions - renderer.DivisionsLeft);
        for (var y = 0; y < size.Height; y++)
        {
            var (start, count) = ((y * size.Width + 256) * 4, (size.Width - 256) * 4);
            CheckEqual(expected.AsSpan(start, count).ToArray(), actual.AsSpan(start, count).ToArray(), $"Row {y}", size.Width - 256);
        }
    }

    /// <summary>The pictures of some blurs are small, but making one takes much more.</summary>
    [TestMethod]
    public void APileOfLargeBlurs_IsNotDividedForNothing()
    {
        var size = new Size32(512, 512);
        for (var i = 0; i < 50; i++)
        {
            _recorder.FillRect(new(0, 0, 256, 256), Color.FromSrgb((byte)(i * 4), 120, 200, 60));
            _recorder.DrawBackdrop(new RectF64(0, 0, 256, 256), new Backdrop { Blur = 20 });
        }
        var renderer = new BitmapRenderer(CellLimits.Default with { SurfacePixels = 1 << 18 });
        Render(renderer, default, size);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels }, _result);
        Assert.IsLessThanOrEqualTo(4, CellLimits.Default.Divisions - renderer.DivisionsLeft);
    }

    /// <summary>The upper half of a row of piles needs as much as all of it, and so does the lower one. The left half needs less.</summary>
    [TestMethod]
    public void ARowOfPiles_IsDividedWhereItHelps()
    {
        var size = new Size32(512, 512);
        for (var i = 0; i < 80; i++)
        {
            var place = RectF64.FromSize(16 + i / 10 * 64, 224, 32, 64);
            _recorder.FillRect(place.Inflate(-4), Color.FromSrgb((byte)(i * 3), 120, 200, 100));
            _recorder.DrawBackdrop(place, new Backdrop { Blur = 3 });
        }
        var expected = Render(_renderer, default, size);
        var actual = Render(new BitmapRenderer(CellLimits.Default with { SurfacePixels = 1 << 18 }), default, size);
        Assert.IsTrue(_result.IsComplete, $"{_result}");
        CheckEqual(expected, actual, "In parts", size.Width);
    }

    /// <summary>A frame that is not divided because of its backdrops can still have too many shapes, and these have a place in smaller parts.</summary>
    [TestMethod]
    public void ShapesBesideAPileOfBackdrops_AreComplete()
    {
        var size = new Size32(512, 128);
        for (var i = 0; i < 200; i++)
        {
            _recorder.FillRect(new(230, 20, 290, 80), Color.FromSrgb((byte)i, 120, 200, 60));
            _recorder.DrawBackdrop(new RectF64(236, 26, 284, 74), new Backdrop { Blur = 3 });
        }
        for (var i = 0; i < 1000; i++)
        {
            _recorder.FillRect(RectF64.FromSize(320 + i % 40 * 4.5, 4 + i / 40 * 4.5, 3, 3), Color.FromSrgb((byte)i, 20, 90));
        }
        var expected = Render(_renderer, default, size);
        var actual = Render(new BitmapRenderer(CellLimits.Default with { SurfacePixels = 1 << 18, Items = 1100 }), default, size);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels }, _result);
        for (var y = 0; y < size.Height; y++)
        {
            var (start, count) = ((y * size.Width + 304) * 4, (size.Width - 304) * 4);
            CheckEqual(expected.AsSpan(start, count).ToArray(), actual.AsSpan(start, count).ToArray(), $"Row {y}", size.Width - 304);
        }
    }

    [TestMethod]
    public void LittleMemory_GivesTheSamePixelsOfGraphs()
    {
        // The pictures of one cell have room in some of the scenes, and then the frame in parts has all pixels of the whole one.
        var targetSize = new Size32(s_size.Width / 2, s_size.Height / 2);
        var options = new RenderOptions { Background = Colors.Teal.WithAlpha(0.3f), Transform = Matrix3x2F64.CreateScale(0.5) };

        // A layer in a layer is divided again for each part of the outer one, so without a limit one scene can take a minute. The ones that need more parts than
        // this leave something out also without a limit, and do not count.
        var limits = CellLimits.Default with { SurfacePixels = 24 << 10, Divisions = 1000 };
        var (renderer, count) = (new BitmapRenderer(limits), 0);
        for (var seed = 0; seed < 60; seed++)
        {
            LayerDrawingTests.DrawRandomLayers(_recorder, new(seed), 30, maxBlur: 20);
            var actual = Render(renderer, options, targetSize);
            if (_result == default && limits.AreReached(_recorder.Content, options.Transform, targetSize))
            {
                CheckEqual(Render(_renderer, options, targetSize), actual, $"Scene {seed}", targetSize.Width);
                count++;
            }
        }
        Assert.IsGreaterThan(10, count);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public void ScrollingAndScalingBlurs_AllocateNothingInTheNextCycle(int threads)
    {
        var renderer = new BitmapRenderer(CellLimits.Default with { SurfacePixels = 1 << 16 }, costPerHelper: 1) { MaxThreads = threads };
        var target = new WritableBitmap(new(144, 96), Rgba, BitmapAlpha.Straight);
        using (_recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            _recorder.FillRect(new(4, 4, 132, 88), Colors.Red);
        }
        using (_recorder.Layer(new LayerOptions { BackdropFilter = new BlurFilter(2), BackdropArea = new RectF64(20, 8, 112, 80) }))
        {
            _recorder.FillEllipse(new(24, 8, 92, 48), Colors.Teal);
        }
        var picture = _recorder.Finish();
        Assert.AreEqual(0, AllocatedBytes.Count(DrawCycle, DrawCycle));

        void DrawCycle()
        {
            for (var i = 0; i < 96; i++)
            {
                var offset = Math.Abs(i - 48);
                var transform = Matrix3x2F64.CreateScale(1 - offset / 256.0) * Matrix3x2F64.CreateTranslation(0, -offset);
                if (renderer.Render(target, picture, new RenderOptions { Transform = transform }) != default)
                {
                    Assert.Fail($"Frame {i} did not fit");
                }
            }
        }
    }

    [TestMethod]
    public void TwoSmallPictures_FitTheirExactBudgetFromTheFirstFrame()
    {
        const long budget = 2L * 4096 * LightSurface.BytesPerPixel;
        var renderer = new BitmapRenderer(new CacheBudgets { Layers = budget });
        var target = new WritableBitmap(new(32, 32), Rgba, BitmapAlpha.Straight);
        using (_recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            _recorder.FillRect(new(8, 8, 24, 24), Colors.Red);
        }
        for (var i = 0; i < 2; i++)
        {
            Assert.AreEqual(default, renderer.Render(target, _recorder));
            Assert.AreEqual(budget, renderer.CachedLayerBytes);
            renderer.Trim();
        }
    }

    [TestMethod]
    public void ManySmallBlurredLayers_MatchSingleThread_AndAllocateNothingInSteadyState()
    {
        for (var i = 0; i < 24; i++)
        {
            var x = 16 + (i % 6) * 40;
            var y = 16 + (i / 6) * 40;
            using (_recorder.Layer(new LayerOptions { Blur = 6 }))
            {
                _recorder.FillRoundedRect(new(new(x, y, x + 20, y + 20), 4), i % 2 == 0 ? Colors.Red : Colors.Blue);
            }
        }
        var single = new BitmapRenderer { MaxThreads = 1 };
        var multi = new BitmapRenderer { MaxThreads = 4 };
        var size = new Size32(280, 200);
        var singlePixels = new byte[size.Width * size.Height * 4];
        var multiPixels = new byte[size.Width * size.Height * 4];
        var options = new RenderOptions { BlendSpace = BlendSpace.EncodedSrgb, Background = Colors.White };

        Assert.AreEqual(default, single.Render(new BitmapSpan(size, Rgba, BitmapAlpha.PremultipliedEncoded, singlePixels, size.Width * 4), _recorder, options));
        Assert.AreEqual(default, DrawMulti());
        CollectionAssert.AreEqual(singlePixels, multiPixels);

        // Steady-state render allocates nothing on the calling thread.
        var bytes = AllocatedBytes.Count(() => DrawMulti(), () => DrawMulti());
        Assert.AreEqual(0L, bytes);

        RenderResult DrawMulti() => multi.Render(new BitmapSpan(size, Rgba, BitmapAlpha.PremultipliedEncoded, multiPixels, size.Width * 4), _recorder, options);
    }

    [TestMethod]
    public void SmallBlurs_CountTheLargestPairOfPasses()
    {
        using (_recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            _recorder.FillRect(new(8, 8, 24, 24), Colors.Red);
        }
        using (_recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            _recorder.FillRect(new(40, 40, 104, 104), Colors.Blue);
        }
        // The source and result fit together, but the wider horizontal pass and the result do not.
        var limits = CellLimits.Default with { Divisions = 0, SurfacePixels = 2 * 4096 + 72 * 72 };
        var expected = Render(new BitmapRenderer(limits) { MaxThreads = 1 }, default);
        Assert.AreEqual(RenderLimitKinds.LayerPixels, _result.OmittedBy);
        var actual = Render(new BitmapRenderer(limits) { MaxThreads = 4 }, default);
        Assert.AreEqual(RenderLimitKinds.LayerPixels, _result.OmittedBy);
        CheckEqual(expected, actual, "Intermediate surface");
    }

    [TestMethod]
    [DataRow(16)]
    [DataRow(32)]
    public void SmallBlurs_GiveBackThePictureOfAnEmptyPart(int side)
    {
        using (_recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            _recorder.FillRect(new(98, 98, 104, 104), Colors.Red);
        }
        using (_recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            _recorder.FillRect(new(8, 8, 24, 24), Colors.Blue);
            _recorder.FillRect(new(160, 160, 180, 180), Colors.Blue);
        }
        using (_recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            _recorder.FillRect(new(104, 104, 110, 110), Colors.Teal);
        }
        // The area is inside the middle layer's bounds, but neither shape reaches it.
        var options = new RenderOptions { Area = Rect32.FromSize(96, 96, side, side), Background = Colors.White };
        var limits = CellLimits.Default with { SurfacePixels = 3 * 4096 };
        var expected = Render(new BitmapRenderer(limits) { MaxThreads = 1 }, options);
        Assert.AreEqual(default, _result);
        var renderer = new BitmapRenderer(limits) { MaxThreads = 4 };
        var actual = Render(renderer, options);
        Assert.AreEqual(default, _result);
        Assert.AreEqual(limits.Divisions, renderer.DivisionsLeft);
        CheckEqual(expected, actual, "Empty part");
    }

    [TestMethod]
    public void SmallBlurs_ChargeClipsEvenWhenNoCommandUsesThem()
    {
        var view = new Rect32(0, 0, 64, 64);
        using (_recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            _recorder.FillRect(new(4, 4, 12, 12), Colors.Red);
        }
        using (_recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            _recorder.Clip(new RectF64(0, 0, 10, 10)).Dispose();
            _recorder.FillRect(new(20, 20, 28, 28), Colors.Blue);
        }
        using (_recorder.Layer(new LayerOptions { Blur = 2 }))
        using (_recorder.Clip(new RectF64(32, 32, 48, 48)))
        {
            _recorder.FillRect(view, Colors.Teal);
        }
        var options = CellFrameOptions.Create(Matrix3x2F64.Identity, view, BlendSpace.Linear, true, 8, default);
        options.MaxClips = 1;
        var shared = new CellShared(CellLimits.Default) { MaxHelpers = 3 };
        var frame = new CellFrame(CellLimits.Default, shared);
        Assert.IsTrue(frame.TryBuild(_recorder.Content, options, view, isLimited: true));
        Assert.AreEqual(RenderLimitKinds.Shapes, frame.Result.OmittedBy);
        Assert.AreEqual(2, frame.Blurs.Count);
    }

    [TestMethod]
    [DataRow(4, 1024, RenderLimitKinds.Shapes)]
    [DataRow(6, 512, RenderLimitKinds.LayerPixels)]
    [DataRow(6, 768, RenderLimitKinds.None)]
    public void SmallBlurs_SpendTheRemainingFrameBudget(int commands, int pixels, RenderLimitKinds omitted)
    {
        var view = new Rect32(0, 0, 96, 64);
        for (var i = 0; i < 3; i++)
        {
            using var layer = _recorder.Layer(new LayerOptions { Blur = 2 });
            var area = RectF64.FromSize(8 + 24 * i, 8, 16, 16);
            if (i == 2)
            {
                _recorder.FillRect(area, new LinearGradient(default, new(96, 64), Colors.Red, Colors.Blue));
            }
            else
            {
                _recorder.FillRect(area, Colors.Teal);
            }
        }
        var options = CellFrameOptions.Create(Matrix3x2F64.Identity, view, BlendSpace.Linear, true, 8, default);
        (options.MaxCommands, options.MaxBlurredPixels) = (commands, pixels);
        var shared = new CellShared(CellLimits.Default) { MaxHelpers = 3 };
        var frame = new CellFrame(CellLimits.Default, shared);
        Assert.IsTrue(frame.TryBuild(_recorder.Content, options, view, isLimited: true));
        Assert.AreEqual(omitted, frame.Result.OmittedBy);
        Assert.AreEqual(omitted == RenderLimitKinds.None ? 3 : 2, frame.Blurs.Count);
        Assert.AreEqual(1, frame.PendingBlurs.Length); // The gradient has slow changes and is drawn immediately.
    }

    [TestMethod]
    public void SmallBlurs_CountWorkerDrawsAndPixels()
    {
        for (var i = 0; i < 8; i++)
        {
            using var layer = _recorder.Layer(new LayerOptions { Blur = 2 });
            _recorder.Fill(new PathBuilder().AddPolygon(new(4, 4), new(24, 4), new(24, 24)), Colors.Red, Matrix3x2F64.CreateTranslation(30 * i, 0));
        }
        var single = new BitmapRenderer { MaxThreads = 1, CollectsStatistics = true };
        var multi = new BitmapRenderer(CellLimits.Default, costPerHelper: 1) { MaxThreads = 4, CollectsStatistics = true };
        var expected = Render(single, default);
        CheckEqual(expected, Render(multi, default), "Statistics");
        Assert.AreEqual(single.LastStatistics!.Value.DrawCalls, multi.LastStatistics!.Value.DrawCalls);
        Assert.AreEqual(single.LastStatistics.Value.NewShapes, multi.LastStatistics.Value.NewShapes);
        Assert.AreEqual(single.PixelsOfPictures, multi.PixelsOfPictures);
    }

    [TestMethod]
    public void SmallBlurs_UseEachLayersOwnPictureAndTransform()
    {
        var child = new PictureRecorder();
        using (child.Layer(new LayerOptions { Blur = 5, ColorMatrix = ColorMatrix.CreateSaturation(0.5f), BlendSpace = BlendSpace.EncodedSrgb }))
        {
            child.FillEllipse(new(3, 5, 28, 27), Colors.Teal);
            child.FillRect(new(11, 12, 35, 29), Colors.Red.WithAlpha(0.5f));
        }
        var picture = child.Finish();
        for (var i = 0; i < 10; i++)
        {
            using (_recorder.Layer(new LayerOptions { Blur = 8, TintColor = Colors.Blue }))
            {
                _recorder.FillRect(RectF64.FromSize(8 + 22 * i, 20, 14, 14), Colors.Red);
            }
            _recorder.Draw(picture, Matrix3x2F64.CreateTranslation(22 * i, 40));
        }
        var options = new RenderOptions
        {
            Area = new Rect32(28, 13, 230, 120), Background = Colors.White,
            Transform = Matrix3x2F64.CreateScale(1.1, 0.9) * Matrix3x2F64.CreateRotation(0.2),
        };
        var expected = Render(new BitmapRenderer { MaxThreads = 1 }, options);
        var renderer = new BitmapRenderer(CellLimits.Default, costPerHelper: 1) { MaxThreads = 4 };
        CheckEqual(expected, Render(renderer, options), "Recorder");
        Assert.AreEqual(default, _result);
        renderer.Trim();
        Assert.AreEqual(4, renderer.MaxThreads);
        Assert.AreEqual(0L, renderer.CachedLayerBytes);
        CheckEqual(expected, Render(renderer, options), "After trim");
        var parent = _recorder.Finish();
        foreach (var threads in new[] { 2, 1, 4 })
        {
            renderer.MaxThreads = threads;
            var actual = new byte[expected.Length];
            Assert.AreEqual(default, renderer.Render(new BitmapSpan(s_size, Rgba, BitmapAlpha.Straight, actual), parent, options));
            CheckEqual(expected, actual, $"Picture, {threads} threads");
        }
    }

    [TestMethod]
    public void FastBlur_MatchesSingleAndMultiThread_ZeroSteadyAllocations_AndOverrides()
    {
        for (var i = 0; i < 6; i++)
        {
            using (_recorder.Layer(new LayerOptions { Blur = 12 }))
            {
                _recorder.FillRoundedRect(new(RectF64.FromSize(12 + i * 38, 18, 28, 36), 6), i % 2 == 0 ? Colors.Coral : Colors.Teal);
            }
        }
        _recorder.DrawBackdrop(new RectF64(20, 70, 220, 140), new Backdrop { Blur = 24 });
        using (_recorder.Layer(new LayerOptions { Filter = new DropShadowFilter(new SizeF64(4, 6), 16, Colors.Black.WithAlpha(0.5)) }))
        {
            _recorder.FillEllipse(new(100, 78, 170, 132), Colors.Gold);
        }

        var picture = _recorder.Finish();
        var fast = new RenderOptions { Background = Colors.White, BlurQuality = BlurQuality.Fast };
        var exact = new RenderOptions { Background = Colors.White, BlurQuality = BlurQuality.Exact };

        var single = new BitmapRenderer { MaxThreads = 1 };
        var multi = new BitmapRenderer(CellLimits.Default, costPerHelper: 1) { MaxThreads = 4 };
        var expectedExact = new byte[s_size.Width * s_size.Height * 4];
        var fastSingle = new byte[expectedExact.Length];
        var fastMulti = new byte[expectedExact.Length];

        Assert.AreEqual(default, single.Render(new BitmapSpan(s_size, Rgba, BitmapAlpha.PremultipliedEncoded, expectedExact), picture, exact));
        Assert.AreEqual(default, single.Render(new BitmapSpan(s_size, Rgba, BitmapAlpha.PremultipliedEncoded, fastSingle), picture, fast));
        Assert.AreEqual(default, multi.Render(new BitmapSpan(s_size, Rgba, BitmapAlpha.PremultipliedEncoded, fastMulti), picture, fast));
        CheckEqual(fastSingle, fastMulti, "Fast blur 1T vs 4T");

        // Fast blur stays close to exact blur visually (within a few 8-bit steps).
        var maxDiff = 0;
        for (var i = 0; i < expectedExact.Length; i++)
        {
            maxDiff = Math.Max(maxDiff, Math.Abs(expectedExact[i] - fastSingle[i]));
        }
        Assert.IsLessThanOrEqualTo(10, maxDiff, $"Fast blur diverged from exact by {maxDiff}/255");

        // Steady state allocates zero bytes.
        var bytes = AllocatedBytes.Count(
            () => single.Render(new BitmapSpan(s_size, Rgba, BitmapAlpha.PremultipliedEncoded, fastSingle), picture, fast),
            () => single.Render(new BitmapSpan(s_size, Rgba, BitmapAlpha.PremultipliedEncoded, fastSingle), picture, fast));
        Assert.AreEqual(0L, bytes);

        // Per-layer / per-backdrop / per-filter quality overrides RenderOptions.BlurQuality.
        var overrideRecorder = new PictureRecorder();
        using (overrideRecorder.Layer(new LayerOptions { Blur = 16, BlurQuality = BlurQuality.Exact }))
        {
            overrideRecorder.FillRect(new(30, 30, 90, 90), Colors.Navy);
        }
        var forcedExactOnFast = new byte[expectedExact.Length];
        var forcedExactOnExact = new byte[expectedExact.Length];
        var overridePicture = overrideRecorder.Finish();
        single.Render(new BitmapSpan(s_size, Rgba, BitmapAlpha.PremultipliedEncoded, forcedExactOnFast), overridePicture, fast);
        single.Render(new BitmapSpan(s_size, Rgba, BitmapAlpha.PremultipliedEncoded, forcedExactOnExact), overridePicture, exact);
        CheckEqual(forcedExactOnExact, forcedExactOnFast, "Per-layer Exact overrides RenderOptions.Fast");
    }

    [TestMethod]
    public void OneRowShortOfTheBudget_AllocatesOnlyOnePixelArrayPerFrame()
    {
        const int pixels = 2 * 4096;
        const int row = 32;
        var renderer = new BitmapRenderer(new CacheBudgets { Layers = (pixels - row) * LightSurface.BytesPerPixel }) { MaxThreads = 1 };
        var target = new WritableBitmap(new(row, row), Rgba, BitmapAlpha.Straight);
        using (_recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            _recorder.FillRect(new(8, 8, 24, 24), Colors.Red);
        }
        var bytes = AllocatedBytes.Count(Draw, Draw);
        const int data = pixels * LightSurface.BytesPerPixel;
        Assert.IsInRange((long)data, data + 32L, bytes); // One array and its header.
        Assert.AreEqual(0L, renderer.CachedLayerBytes);

        void Draw() => renderer.Render(target, _recorder);
    }

    [TestMethod]
    public void InterruptedRedraw_KeepsTheLastCompleteFramesBlur()
    {
        var target = new WritableBitmap(s_size, Rgba, BitmapAlpha.Straight);
        using (_recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            _recorder.FillRect(new(8, 8, 240, 160), Colors.Red);
        }
        var picture = _recorder.Finish();
        Assert.AreEqual(default, _renderer.Render(target, picture));
        var kept = _renderer.CachedLayerBytes;
        Assert.IsGreaterThan(0L, kept);
        using var source = new CancellationTokenSource();
        _renderer.MaxThreads = 1;
        _renderer.OnCancellationCheck = () =>
        {
            // Begin has reset the counter. This redraw has not yet got to its blur.
            if (_renderer.PixelsOfPictures == 0)
            {
                source.Cancel();
            }
        };
        Assert.ThrowsExactly<OperationCanceledException>(() => _renderer.Render(target, picture, default, source.Token));
        _renderer.OnCancellationCheck = null;
        _recorder.FillRect(new(0, 0, 4, 4), Colors.Teal);
        for (var i = 0; i < 120; i++)
        {
            _renderer.Render(target, _recorder, new RenderOptions { Area = new Rect32(0, 0, 4, 4), Background = Colors.White });
        }
        Assert.AreEqual(kept, _renderer.CachedLayerBytes);
    }

    [TestMethod]
    public void TrimAndZeroLayerBudget_ReleaseBlurPixels()
    {
        using (_recorder.Layer(new LayerOptions { Blur = 4 }))
        {
            _recorder.FillRect(new(15, 20, 200, 150), Colors.Red);
        }
        var target = new WritableBitmap(s_size, Rgba, BitmapAlpha.Straight);
        var options = new RenderOptions { Background = Colors.White };
        Assert.AreEqual(default, _renderer.Render(target, _recorder, options));
        var expected = target.ToBitmap();
        Assert.IsGreaterThan(0L, _renderer.CachedLayerBytes);
        _renderer.Trim();
        Assert.AreEqual(0L, _renderer.CachedLayerBytes);
        var uncached = new BitmapRenderer(new CacheBudgets { Layers = 0 });
        foreach (var renderer in new[] { _renderer, uncached })
        {
            Assert.AreEqual(default, renderer.Render(target, _recorder, options));
            Assert.IsTrue(expected.Pixels.SequenceEqual(target.ToBitmap().Pixels));
            Assert.AreEqual(renderer == _renderer, renderer.CachedLayerBytes > 0);
        }
    }

    /// <summary>The same graph in each frame: over content that changes, and with other numbers.</summary>
    [TestMethod]
    public void GraphsThatMove_AllocateNothing()
    {
        _renderer.MaxThreads = 1;
        var inversion = new ColorMatrixFilter(ColorMatrix.CreateInversion(1)) { BlendSpace = BlendSpace.EncodedSrgb };
        var blur = new BlurFilter(5) { Input = inversion };
        var shadow = new DropShadowFilter(new(1, 2), 3, Colors.Black) { Input = blur };
        var all = RandomFilters.CreateAllSteps(out var offset, out var flood, out var mix);
        var target = new WritableBitmap(s_size, Rgba, BitmapAlpha.Straight);
        Assert.AreEqual(0, AllocatedBytes.Count(() => Draw(20), () => Draw(20)));

        void Draw(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                _recorder.Clear();
                using (_recorder.Layer(new LayerOptions { Filter = shadow }))
                {
                    _recorder.FillEllipse(new(20 + frame, 20, 120 + frame, 90), Colors.Red);
                    using (_recorder.Layer(new LayerOptions { Filter = shadow, Opacity = 0.7 }))
                    {
                        _recorder.FillRect(new(40, 40 + frame, 90, 100), Colors.Gold);
                    }
                }
                using (_recorder.Layer(new LayerOptions { BackdropFilter = blur, BackdropArea = new RectF64(30, 30, 200, 120), Opacity = 0.9, Blur = frame % 2 * 3 }, [new(blur, 5 + frame * 0.1)]))
                {
                    _recorder.FillRect(new(50, 50 + frame, 80, 80), Colors.Teal);
                }
                using (_recorder.Layer(new LayerOptions { Filter = shadow }, [new(inversion, ColorMatrix.CreateInversion(frame * 0.05)), new(shadow, new(frame, 3), frame * 0.5, Colors.Teal)]))
                {
                    _recorder.FillRect(new(150, 40, 250, 100), Colors.Gold);
                }
                var turn = frame % 2 == 0 ? Matrix3x2F64.Identity : Matrix3x2F64.CreateRotation(0.1 + frame * 0.01);
                using (_recorder.Layer(new LayerOptions { Filter = all }, [new(offset, new(frame, 2.5)), new(flood, new RectF64(10, frame, 90, 80)), new(mix, 0.1, 0.5, frame * 0.02, 0)], turn))
                {
                    _recorder.FillEllipse(new(20 + frame, 20, 120 + frame, 90), Colors.Red);
                }
                _renderer.Render(target, _recorder);
            }
        }
    }

    /// <summary>
    /// The filters of a picture have a limit of 256 times the pixels of the target. A table of 8 x 8 counts like any other filter, and one of 32 x 32 reads 16 times as
    /// much, and counts so. Each layer also has the pixels beside the target that its table reads, so a few less than 256 or 16 fit. A small part of the frame leaves
    /// out the same ones as all of it.
    /// </summary>
    [TestMethod]
    [DataRow(8, false, 240, 256)]
    [DataRow(32, false, 15, 16)]
    [DataRow(32, true, 15, 16)]
    public void LargeTables_TakeMoreOfTheLimit(int length, bool isBackdrop, int count, int tooMany)
    {
        var target = new WritableBitmap(new(1024, 1024), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var area = new RectF64(0, 0, 1024, 1024);
        var filter = new ConvolutionFilter(length, length, [.. Enumerable.Repeat(1.0, length * length)]);
        Assert.AreEqual(default, Render(count));
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels }, Render(tooMany));

        RenderResult Render(int count)
        {
            _recorder.Clear();
            for (var i = 0; i < count; i++)
            {
                using var layer = _recorder.Layer(isBackdrop ? new LayerOptions { BackdropFilter = filter, BackdropArea = area } : new LayerOptions { Filter = filter });
                _recorder.FillRect(area, Colors.White.WithAlpha(0.5f));
            }
            return _renderer.Render(target, _recorder, new RenderOptions { Area = new Rect32(500, 500, 504, 504), Background = Colors.Transparent });
        }
    }

    [TestMethod]
    public void WithoutMemory_ABlurIsLeftOut()
    {
        // The rest is there, and so is the blur in the next frame of a renderer with enough memory.
        foreach (var (isBackdrop, filter) in ((bool, LayerFilter?)[])[(false, null), (true, null), (false, new DropShadowFilter(new(9, 9), 30, Colors.Black)), (true, new BlurFilter(20))])
        {
            _recorder.Clear();
            Draw(hasBlur: false, isBackdrop, filter);
            var expected = Render(_renderer, default);
            _recorder.Clear();
            Draw(hasBlur: true, isBackdrop, filter);
            CollectionAssert.AreNotEqual(expected, Render(_renderer, default));
            Assert.AreEqual(default, _result);
            CheckEqual(expected, Render(new BitmapRenderer(CellLimits.Default with { SurfacePixels = 200 }), default), $"Backdrop: {isBackdrop}, graph: {filter is not null}");
            Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels }, _result);
        }

        void Draw(bool hasBlur, bool isBackdrop, LayerFilter? filter)
        {
            _recorder.FillRect(new(10, 10, 200, 150), Colors.White);
            _recorder.FillEllipse(new(30, 30, 90, 90), Colors.Red);
            if (hasBlur && isBackdrop && filter is not null)
            {
                using var layer = _recorder.Layer(new LayerOptions { BackdropFilter = filter, BackdropArea = new RectF64(60, 20, 120, 100) });
            }
            else if (hasBlur && isBackdrop)
            {
                _recorder.DrawBackdrop(new RectF64(60, 20, 120, 100), new Backdrop { Blur = 20 });
            }
            else if (hasBlur)
            {
                using var layer = _recorder.Layer(filter is null ? new() { Blur = 30 } : new() { Filter = filter });
                _recorder.FillRect(new(30, 30, 90, 90), Colors.Red);
                _recorder.FillEllipse(new(50, 30, 120, 90), Colors.Blue);
            }
            _recorder.FillRect(new(100, 10, 150, 50), Colors.Teal.WithAlpha(0.5f));
        }
    }

    [TestMethod]
    public void SmallStack_LeavesOutWhatIsTooDeep()
    {
        for (var i = 0; i < 60; i++)
        {
            var picture = _recorder.Finish();
            using var layer = _recorder.Layer(new LayerOptions { Blur = 0.5, IsSeamless = i % 3 == 0 });
            _recorder.FillRect(new(0, 0, 40, 40), Colors.Red);
            _recorder.FillEllipse(new(i, 0, 40 + i, 40), Colors.Blue);
            _recorder.Draw(picture);
            _recorder.DrawBackdrop(new RectF64(10, 0, 20, 90), new Backdrop { Blur = 3 });
        }
        var (expected, complete) = NewThread.Run(NewThread.LargeStack, () => (Render(new(), default), _result));
        Assert.AreEqual(default, complete);
        var (actual, result) = NewThread.RunWithLittleStack(() => (Pixels: Render(_renderer, default), Result: _result), static drawn => drawn.Pixels.AsSpan().ContainsAnyExcept((byte)0));
        CollectionAssert.AreNotEqual(expected, actual);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Nesting }, result);
        CheckEqual(expected, NewThread.Run(NewThread.LargeStack, () => Render(_renderer, default)), "After it");
        Assert.AreEqual(default, _result);
    }

    [TestMethod]
    public void InfiniteSums_StayWhereTheyAre()
    {
        // Two of the largest numbers together are infinite, and an opaque shape over them leaves NaN in cells that it does not cover completely. Without the
        // limit of a surface, this would be all that the blur can reach.
        using (_recorder.Layer(new LayerOptions { Blur = 8 }))
        {
            _recorder.FillRect(new(20, 20, 280, 180), Colors.White);
            for (var i = 0; i < 2; i++)
            {
                using var layer = _recorder.Layer(new LayerOptions { BlendMode = BlendMode.Plus });
                _recorder.FillRect(new(100, 60, 160, 120), Color.FromLinear(float.MaxValue, 0, 0));
            }
            _recorder.FillEllipse(new(90, 50, 170, 130), Colors.Black);
        }
        var pixels = RenderFloats(default);
        foreach (var pixel in pixels)
        {
            Assert.IsTrue(float.IsFinite(pixel.X + pixel.Y + pixel.Z + pixel.W), $"{pixel}");
        }
        Assert.AreEqual(new Vector4(0, 0, 0, 1), pixels[90 * s_size.Width + 130]);
        Assert.AreEqual(Vector4.One, pixels[90 * s_size.Width + 220]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MoreThan64LayersInEachOther_AreNotDrawn(bool isSeamless)
    {
        // So small a blur changes nothing, but each one is a frame of its own.
        const int count = 70;
        AddLayer(0);
        _recorder.FillRect(new(count * 2, 0, count * 2 + 2, 4), Colors.White);

        // Each layer needs some of the stack
        var pixels = NewThread.Run(NewThread.LargeStack, () => RenderFloats(default));
        for (var i = 0; i <= count; i++)
        {
            Assert.AreEqual(i is < 64 or count ? Vector4.One : default, pixels[2 * i], $"Column {i}");
        }

        void AddLayer(int index)
        {
            using var layer = _recorder.Layer(new LayerOptions { Blur = 1e-6, IsSeamless = isSeamless });
            _recorder.FillRect(new(index * 2, 0, index * 2 + 2, 4), Colors.White);
            if (index < count - 1)
            {
                AddLayer(index + 1);
            }
        }
    }

    [TestMethod]
    public void BlursInEachOther_EndInTime()
    {
        // Each picture draws the one before it four times, each time in a blur and below a backdrop. The commands of all of them count together, so the frame
        // ends, and most of them are left out.
        _recorder.FillRect(new(10, 10, 60, 50), Colors.Red);
        var picture = _recorder.Finish();
        for (var i = 0; i < 20; i++)
        {
            for (var j = 0; j < 4; j++)
            {
                using var layer = _recorder.Layer(new LayerOptions { Blur = 1 });
                _recorder.Draw(picture, Matrix3x2F64.CreateTranslation(j, 0));
                _recorder.DrawBackdrop(new RectF64(0, 0, 40, 40), new Backdrop { Blur = 2 });
            }
            picture = _recorder.Finish();
        }
        _recorder.Draw(picture);
        var pixels = new byte[100 * 80 * 4];
        _renderer.Render(new BitmapSpan(new(100, 80), Rgba, BitmapAlpha.Straight, pixels, 400), _recorder, default);
    }

    private CellFrame Build(Rect32 all, in Matrix3x2F64 transform)
    {
        var frame = new CellFrame(CellLimits.Default);
        frame.TryBuildCells(_recorder.Content, transform, all, all, isEncoded: false, isClipped: true, ditheredBits: 8, default, isLimited: true);
        return frame;
    }

    private static bool HaveSamePixels(byte[] expected, byte[] actual, Rect32 area, int width)
    {
        for (var y = area.Top; y < area.Bottom; y++)
        {
            var row = new Range((y * width + area.Left) * 4, (y * width + area.Right) * 4);
            if (!expected.AsSpan(row).SequenceEqual(actual.AsSpan(row)))
            {
                return false;
            }
        }
        return true;
    }

    private static void CheckEqual(byte[] expected, byte[] actual, string message, int width = 0)
    {
        width = width == 0 ? s_size.Width : width;
        var first = expected.AsSpan().CommonPrefixLength(actual) / 4;
        Assert.AreEqual(expected.Length / 4, first, $"{message}, pixel {first % width}, {first / width} is wrong");
    }

    private byte[] Render(BitmapRenderer renderer, RenderOptions options) => Render(renderer, options, s_size);

    private byte[] Render(BitmapRenderer renderer, RenderOptions options, Size32 size)
    {
        var pixels = new byte[size.Width * size.Height * 4];
        _result = renderer.Render(new BitmapSpan(size, Rgba, BitmapAlpha.Straight, pixels, size.Width * 4), _recorder, options);
        return pixels;
    }

    private Vector4[] RenderFloats(RenderOptions options)
    {
        var pixels = new Half[s_size.Width * s_size.Height * 4];
        _renderer.Render(new BitmapSpan(s_size, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, MemoryMarshal.AsBytes(pixels.AsSpan()), s_size.Width * 8), _recorder, options);
        return [.. Enumerable.Range(0, pixels.Length / 4).Select(i => new Vector4((float)pixels[i * 4], (float)pixels[i * 4 + 1], (float)pixels[i * 4 + 2], (float)pixels[i * 4 + 3]))];
    }
}
