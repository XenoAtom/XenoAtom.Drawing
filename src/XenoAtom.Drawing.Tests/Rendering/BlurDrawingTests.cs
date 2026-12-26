using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Testing;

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
        // Every cell is drawn alone, with all that its blurs read. This takes too long without SIMD if they are large.
        LayerDrawingTests.DrawRandomLayers(_recorder, new(28), 300, maxBlur: Vector128.IsHardwareAccelerated ? 20 : 5);
        var options = new RenderOptions { Background = Colors.Teal.WithAlpha(0.3f) };
        var expected = Render(_renderer, options);
        var all = new Rect32(Point32.Zero, s_size);
        var frame = Build(all);
        Assert.IsGreaterThan(5, frame.Blurs.Count);
        Assert.IsGreaterThan(2, frame.Backdrops.Count);
        int[] sizes = limit switch
        {
            4 => [2000, 1000, 400],
            5 => [1 << 17, 3 << 15, 1 << 16],
            _ => GetSizes(),
        };
        foreach (var size in sizes)
        {
            CheckEqual(expected, Render(new BitmapRenderer(GetLimits(size) with { Divisions = int.MaxValue }), options), $"{GetLimits(size)}");
        }
        if (limit != 4)
        {
            // The limit is a real one: without parts, something is missing. The items of a row of cells are never left out.
            CollectionAssert.AreNotEqual(expected, Render(new BitmapRenderer(GetLimits(sizes[^1]) with { Divisions = 0 }), options));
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
            // The starts of layers that turn out to be empty count too.
            var size = limit switch
            {
                1 => frame.Items.Count + frame.LayerDepth,
                2 => Enumerable.Range(0, frame.Batch.Count).Sum(i => frame.Batch.GetResult(i).Edges.Length),
                _ => frame.RowItems.Count,
            };
            var need = GetNeedOfACell(size);
            Assert.IsLessThan(size - 1, need);
            return [size - 1, (size + need) / 2, need];
        }

        // The smallest limit with which each cell has all its pixels if it is drawn alone. Its blurred layers and its clips have tiles of their own, and one of
        // them can need more than the rest of the cell.
        int GetNeedOfACell(int size)
        {
            var need = 1;
            for (var y = 0; y < s_size.Height; y += 16)
            {
                for (var x = 0; x < s_size.Width; x += 16)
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
        {
            var actual = Render(new BitmapRenderer(GetLimits(size)), options with { Area = cell });
            for (var y = cell.Top; y < cell.Bottom; y++)
            {
                var row = new Range((y * s_size.Width + cell.Left) * 4, (y * s_size.Width + cell.Right) * 4);
                if (!expected.AsSpan(row).SequenceEqual(actual.AsSpan(row)))
                {
                    return false;
                }
            }
            return true;
        }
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
        var options = CellFrameOptions.Create(Matrix3x2F64.Identity, view, false, true, 8, default);
        options.MaxBlurredPixels = blurredPixels;
        var renderer = new CellRenderer(CellLimits.Default with { SurfacePixels = surfacePixels });
        var pixels = new byte[16 * 16 * 4];
        var target = new BitmapSpan(pixels, view.Size, 16 * 4, Rgba, BitmapAlpha.Straight);
        renderer.Draw(_recorder.Content, options, view, new(target, view, false, null));
        Assert.IsFalse(pixels.AsSpan().ContainsAnyExcept(byte.MaxValue));
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels }, renderer.Result);
    }

    [TestMethod]
    public void WithoutMemory_ABlurIsLeftOut()
    {
        // The rest is there, and so is the blur in the next frame of a renderer with enough memory.
        foreach (var isBackdrop in (bool[])[false, true])
        {
            _recorder.Clear();
            Draw(hasBlur: false, isBackdrop);
            var expected = Render(_renderer, default);
            _recorder.Clear();
            Draw(hasBlur: true, isBackdrop);
            CollectionAssert.AreNotEqual(expected, Render(_renderer, default));
            Assert.AreEqual(default, _result);
            CheckEqual(expected, Render(new BitmapRenderer(CellLimits.Default with { SurfacePixels = 200 }), default), $"Backdrop: {isBackdrop}");
            Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.LayerPixels }, _result);
        }

        void Draw(bool hasBlur, bool isBackdrop)
        {
            _recorder.FillRect(new(10, 10, 200, 150), Colors.White);
            _recorder.FillEllipse(new(30, 30, 90, 90), Colors.Red);
            if (hasBlur && isBackdrop)
            {
                _recorder.DrawBackdrop(new RectF64(60, 20, 120, 100), new Backdrop { Blur = 20 });
            }
            else if (hasBlur)
            {
                using var layer = _recorder.Layer(new LayerOptions { Blur = 30 });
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
        var expected = Render(new(), default);
        var actual = Array.Empty<byte>();
        var result = default(RenderResult);
        Exception? exception = null;
        var thread = new Thread(() =>
        {
            try
            {
                actual = Render(_renderer, default);
                result = _result;
            }
            catch (Exception e)
            {
                exception = e;
            }
        }, maxStackSize: 200 * 1024);
        thread.Start();
        thread.Join();
        Assert.IsNull(exception, $"{exception}");
        Assert.IsTrue(actual.AsSpan().ContainsAnyExcept((byte)0));
        CollectionAssert.AreNotEqual(expected, actual);
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Nesting }, result);
        CheckEqual(expected, Render(_renderer, default), "After it");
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

        // Each layer needs some of the stack, and the one of the thread of a test can end before the 64th, as on Windows without SIMD.
        var frame = new Task<Vector4[]>(() => RenderFloats(default));
        new Thread(() => frame.RunSynchronously(), maxStackSize: 16 << 20).Start();
        var pixels = frame.GetAwaiter().GetResult();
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
        _renderer.Render(new BitmapSpan(pixels, new(100, 80), 400, Rgba, BitmapAlpha.Straight), _recorder, default);
    }

    private CellFrame Build(Rect32 all)
    {
        var frame = new CellFrame(CellLimits.Default);
        frame.TryBuildCells(_recorder.Content, Matrix3x2F64.Identity, all, all, isEncoded: false, isClipped: true, ditheredBits: 8, default, isLimited: true);
        return frame;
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
        _result = renderer.Render(new BitmapSpan(pixels, size, size.Width * 4, Rgba, BitmapAlpha.Straight), _recorder, options);
        return pixels;
    }

    private Vector4[] RenderFloats(RenderOptions options)
    {
        var pixels = new Half[s_size.Width * s_size.Height * 4];
        _renderer.Render(new BitmapSpan(MemoryMarshal.AsBytes(pixels.AsSpan()), s_size, s_size.Width * 8, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear), _recorder, options);
        return [.. Enumerable.Range(0, pixels.Length / 4).Select(i => new Vector4((float)pixels[i * 4], (float)pixels[i * 4 + 1], (float)pixels[i * 4 + 2], (float)pixels[i * 4 + 3]))];
    }
}
