using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors;

/// <summary>Tests that a <see cref="BitmapRenderer"/> gives memory back, by itself and with <see cref="BitmapRenderer.Trim"/>, and that this changes no pixel.</summary>
[TestClass]
public sealed class BitmapRendererMemoryTests
{
    /// <summary>What a frame has very many of. Each one is in a list of another object.</summary>
    public enum HugeFrame
    {
        Shapes,
        LinesOfAPath,
        EdgesOfPaths,
        EdgesOfClips,
        EdgesInBlurredLayer,
        ItemsInCells,
    }

    private static readonly Size32 s_size = new(300, 200);

    private readonly InventedFont _font = new InventedFont(Colors.Red) { Heights = (540, 710) }
        .Add(1, new PathBuilder().AddEllipse(new(50, 0, 450, 540)).Build())
        .Add(2, new PathBuilder().AddPolygon(new(20, 0), new(480, 0), new(250, 710)).Build());

    [TestMethod]
    public void RepeatedZoom_KeepsTheBlurArray()
    {
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var target = new WritableBitmap(new(256, 160), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { Blur = 6 }))
        {
            recorder.FillRect(new(0, 0, 256, 160), Colors.Teal);
        }
        var picture = recorder.Finish();
        Cycle();
        Assert.AreEqual(0L, AllocatedBytes.Count(Cycle, Cycle));

        void Cycle()
        {
            for (var i = 0; i < 360; i++)
            {
                var scale = 0.1 + Math.Min(i, 360 - i) * 0.005;
                var result = renderer.Render(target, picture, new RenderOptions { Transform = Matrix3x2F64.CreateScale(scale) });
                Assert.IsTrue(result.IsComplete);
            }
        }
    }

    [TestMethod]
    [DataRow(HugeFrame.Shapes, 1)]
    [DataRow(HugeFrame.LinesOfAPath, 1)]
    [DataRow(HugeFrame.EdgesOfPaths, 1)]
    [DataRow(HugeFrame.EdgesOfClips, 1)]
    [DataRow(HugeFrame.EdgesInBlurredLayer, 1)]
    [DataRow(HugeFrame.ItemsInCells, 1)]
    [DataRow(HugeFrame.LinesOfAPath, 4)]
    [DataRow(HugeFrame.EdgesOfPaths, 4)]
    [DataRow(HugeFrame.ItemsInCells, 4)]
    public void MemoryOfAHugeFrame_IsGivenBack(HugeFrame kind, int maxThreads)
    {
        var renderer = new BitmapRenderer(CellLimits.Default, costPerHelper: 1) { MaxThreads = maxThreads };
        var pictures = Enumerable.Range(0, 4).Select(i => CreatePicture(i, 3)).ToArray();
        var expected = pictures.Select(picture => Render(new(), picture)).ToArray();
        var recorder = new PictureRecorder();
        recorder.FillRect(new(10, 10, 20, 20), Colors.Teal);
        var nearlyNothing = recorder.Finish();
        DrawPictures();
        var heap = GC.GetTotalMemory(forceFullCollection: true);

        RenderHuge(renderer, kind);
        Assert.IsGreaterThan(heap + 4 * ListUse.LargeSize, GC.GetTotalMemory(forceFullCollection: true));

        // Between checks of the pixels, the frames only have to be many.
        DrawPictures();
        for (var i = 0; i < 2; i++)
        {
            for (var frame = 0; frame < ListUse.FrameCount; frame++)
            {
                Render(renderer, nearlyNothing);
            }
            DrawPictures();
        }
        Assert.IsLessThan(heap + ListUse.LargeSize, GC.GetTotalMemory(forceFullCollection: true));
        Assert.AreEqual(maxThreads, renderer.MaxThreads);

        void DrawPictures()
        {
            for (var i = 0; i < pictures.Length; i++)
            {
                Assert.IsTrue(expected[i].AsSpan().SequenceEqual(Render(renderer, pictures[i])), $"Picture {i}");
            }
        }
    }

    [TestMethod]
    [DataRow(HugeFrame.Shapes)]
    [DataRow(HugeFrame.EdgesOfPaths)]
    [DataRow(HugeFrame.ItemsInCells)]
    public void HugeFramesInEachSecond_AllocateNothing(HugeFrame kind)
    {
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var small = CreatePicture(0, 3);
        var (huge, hugeSize) = CreateHugePicture(kind);
        WritableBitmap target = new(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), hugeTarget = new(hugeSize, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        DrawFrames(60);
        var before = GC.GetAllocatedBytesForCurrentThread();
        DrawFrames(2 * ListUse.FrameCount);
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void DrawFrames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                if (frame % 60 == 0)
                {
                    renderer.Render(hugeTarget, huge);
                }
                else
                {
                    renderer.Render(target, small);
                }
            }
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LargeFrameAfterManySmallAreas_AllocatesNothing(bool isComplete)
    {
        // A window shows a spinner for some seconds, and then it scrolls: all of it, or what is below a toolbar. The first frame has nothing yet.
        var size = new Size32(640, 400);
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var target = new WritableBitmap(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var image = new WritableBitmap(new(300, 200), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var layers = new PictureRecorder();
        LayerDrawingTests.DrawRandomLayers(layers, new(3), 20, maxBlur: 10);
        var picture = layers.Finish();
        var recorder = new PictureRecorder();
        for (var i = 0; i < 10_000; i++)
        {
            recorder.FillEllipse(RectF64.FromSize(i % 630, 110 + i / 630 * 10, 5, 5), i % 2 == 0 ? Colors.Teal : Colors.Red);
        }
        var ellipses = recorder.Finish();
        var complete = new RenderOptions { Background = Colors.White };
        PixelArea small = new Rect32(16, 16, 48, 40), large = isComplete ? PixelArea.Everything : new Rect32(0, 100, size.Width, size.Height);
        renderer.Render(target, recorder, complete);
        DrawFrames(3, large);
        for (var round = 0; round < 2; round++)
        {
            var allocated = DrawFrames(2 * ListUse.FrameCount, small);
            Assert.IsTrue(round == 0 || allocated == 0, $"{allocated} bytes for small areas, round {round}"); // The first small area is something new
            Assert.AreEqual(0, DrawFrames(1, large), $"Round {round}");
        }

        long DrawFrames(int count, PixelArea area)
        {
            var allocated = 0L;
            for (var frame = 0; frame < count; frame++)
            {
                recorder.Clear();
                recorder.FillRect(new(16, 16, 48, 40), Colors.Teal);
                recorder.Draw(picture, Matrix3x2F64.CreateTranslation(200, 150));
                recorder.DrawImage(image, new RectF64(20, 200, 180, 300));
                recorder.Draw(ellipses);
                for (var i = 0; i < 50; i++)
                {
                    // An animation creates its gradients again in each frame.
                    recorder.FillRect(RectF64.FromSize(i * 12, 380, 10, 10), new LinearGradient(new(0, 0), new(0, 400), Colors.Red.WithAlpha(i / 50f), Colors.Blue));
                }
                var before = GC.GetAllocatedBytesForCurrentThread();
                renderer.Render(target, recorder, complete with { Area = area });
                allocated += GC.GetAllocatedBytesForCurrentThread() - before;
            }
            return allocated;
        }
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void AThousandCanvasRecordings_KeepTheImagesAndBlursOfTheWindow(bool useSpan, bool hasWindow)
    {
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var window = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var page = new PictureRecorder();
        page.DrawImage(new WritableBitmap(new(64, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), new(4, 4, 68, 68));
        page.DrawBackdrop(new RectF64(0, 0, 150, 100), new Backdrop { Blur = 8 });
        var canvas = new WritableBitmap(new(16, 16), window.Format, window.Alpha);
        var pixels = new BitmapSpan(canvas.Size, canvas.Format, canvas.Alpha, new byte[16 * 16 * 4], 16 * 4);
        var part = new PictureRecorder();
        part.ClearRect(new(0, 0, 16, 16));
        var options = new RenderOptions { ContinuesTarget = true };
        if (hasWindow)
        {
            Assert.AreEqual(default(RenderResult), renderer.Render(window, page));
        }
        else
        {
            part.Draw(page.Finish(), Matrix3x2F64.CreateScale(0.1));
        }
        for (var i = 0; i < 1000; i++)
        {
            var result = useSpan ? renderer.Render(pixels, part, options) : renderer.Render(canvas, part, options);
            Assert.AreEqual(default(RenderResult), result);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        var next = hasWindow ? renderer.Render(window, page) : renderer.Render(canvas, part, options);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(default(RenderResult), next);
        Assert.AreEqual(0L, allocated);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public void TheFrameAfterTrim_HasTheSamePixels(int maxThreads)
    {
        var renderer = new BitmapRenderer(CellLimits.Default, costPerHelper: 1) { MaxThreads = maxThreads };
        renderer.Trim(); // It has nothing yet
        for (var i = 0; i < 20; i++)
        {
            var picture = CreatePicture(i, 20);
            var expected = Render(new() { MaxThreads = 1 }, picture);
            CollectionAssert.AreEqual(expected, Render(renderer, picture), $"Picture {i}");
            renderer.Trim();
            Assert.AreEqual(maxThreads, renderer.MaxThreads);
            CollectionAssert.AreEqual(expected, Render(renderer, picture), $"Picture {i} after Trim");
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public void Trim_LeavesNothingOfTheFrames(int maxThreads)
    {
        // Other threads of the test host allocate and free memory too. So what a renderer has is what the heap loses when nobody has the renderer any more, and
        // the middle one of some rounds counts.
        var rounds = Enumerable.Range(0, 5).Select(_ => MeasureTrim(maxThreads)).ToArray();
        Assert.IsGreaterThan(8 * ListUse.LargeSize, GetMedian(rounds.Select(round => round.Freed))); // The copy of the image alone has a half of it
        Assert.IsLessThan(1 << 16, GetMedian(rounds.Select(round => round.Left)));

        static long GetMedian(IEnumerable<long> values) => values.Order().ElementAt(2);
    }

    /// <summary>Gets how much memory <see cref="BitmapRenderer.Trim"/> frees after a huge frame, and how much more the renderer then has than a new one.</summary>
    private static (long Freed, long Left) MeasureTrim(int maxThreads)
    {
        // Code that the JIT has not optimized can keep the objects of its variables until it returns. So here, only the box has the renderer.
        var renderer = new StrongBox<BitmapRenderer?>();
        Create(renderer, maxThreads);
        var sizeOfNew = Drop(renderer);

        Create(renderer, maxThreads);
        DrawImageAndHugeFrame(renderer);
        var used = GC.GetTotalMemory(forceFullCollection: true);
        Trim(renderer);
        var freed = used - GC.GetTotalMemory(forceFullCollection: true);
        return (freed, Drop(renderer) - sizeOfNew);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Create(StrongBox<BitmapRenderer?> box, int maxThreads) => box.Value = new(CellLimits.Default, costPerHelper: 1) { MaxThreads = maxThreads };

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void DrawImageAndHugeFrame(StrongBox<BitmapRenderer?> box)
        {
            var recorder = new PictureRecorder();
            recorder.DrawImage(new WritableBitmap(new(1000, 1000), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), new RectF64(0, 0, 300, 200));
            // The large image also leaves a copy, two smaller levels and the workers that made them.
            recorder.DrawImage(new WritableBitmap(new(49153, 21), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), new RectF64(0, 0, 12288, 5));
            Render(box.Value!, recorder.Finish());
            RenderHuge(box.Value!, HugeFrame.EdgesInBlurredLayer);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Trim(StrongBox<BitmapRenderer?> box) => box.Value!.Trim();

        static long Drop(StrongBox<BitmapRenderer?> box)
        {
            var before = GC.GetTotalMemory(forceFullCollection: true);
            box.Value = null;
            return before - GC.GetTotalMemory(forceFullCollection: true);
        }
    }

    // Shapes, clips, layers, blurs, glyphs and an image that can change.
    private Picture CreatePicture(int seed, int count)
    {
        var recorder = new PictureRecorder();
        LayerDrawingTests.DrawRandomLayers(recorder, new(100 + seed), count, maxBlur: 8);
        recorder.DrawImage(new WritableBitmap(new(40, 30), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), new RectF64(20.5, 100, 180, 190));
        recorder.DrawGlyphs(new(_font, 9 + seed, [1, 2, 1], [new(10, 20), new(30, 20.5), new(50, 40)]), Colors.Black);
        return recorder.Finish();
    }

    // The picture must be gone when this returns, so that only the memory of the renderer is left.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RenderHuge(BitmapRenderer renderer, HugeFrame kind)
    {
        var (picture, size) = CreateHugePicture(kind);
        Render(renderer, picture, size);
    }

    private static (Picture Picture, Size32 Size) CreateHugePicture(HugeFrame kind)
    {
        var recorder = new PictureRecorder();
        var area = new RectF64(0, 0, s_size.Width, s_size.Height);
        switch (kind)
        {
            case HugeFrame.Shapes:
                for (var i = 0; i < 40_000; i++)
                {
                    recorder.FillEllipse(RectF64.FromSize(i % 290, i / 290 % 190, 3, 3), i % 2 == 0 ? Colors.Teal : Colors.Red);
                }
                break;
            case HugeFrame.LinesOfAPath:
                recorder.Fill(CreatePath(100_000, 1), FillRule.EvenOdd, Colors.Teal); // Its tiles have the coverage of their pixels, not so many edges
                break;
            case HugeFrame.EdgesOfPaths:
                FillPaths();
                break;
            case HugeFrame.EdgesOfClips:
                for (var i = 0; i < 500; i++)
                {
                    using var clip = recorder.Clip(CreatePath(60, i), FillRule.EvenOdd);
                    recorder.FillRect(area, Colors.Teal);
                }
                break;
            case HugeFrame.EdgesInBlurredLayer:
                using (recorder.Layer(new LayerOptions { Blur = 3 }))
                {
                    FillPaths();
                }
                break;
            default:
                // One row of 500 cells, and each has all of them.
                var wide = new Size32(8000, 16);
                for (var i = 0; i < 1000; i++)
                {
                    recorder.FillRect(new RectF64(0, 0, wide.Width, wide.Height), Colors.Teal.WithAlpha(0.01f));
                }
                return (recorder.Finish(), wide);
        }
        return (recorder.Finish(), s_size);

        void FillPaths()
        {
            for (var i = 0; i < 500; i++)
            {
                recorder.Fill(CreatePath(60, i), FillRule.EvenOdd, Colors.Teal.WithAlpha(0.1f));
            }
        }
    }

    private static GeometryPath CreatePath(int lineCount, int seed)
    {
        var random = new RandomNumbers(seed);
        var path = new PathBuilder().MoveTo(new(150, 100));
        for (var i = 0; i < lineCount; i++)
        {
            path.LineTo(new(random.Next(0, s_size.Width), random.Next(0, s_size.Height)));
        }
        return path.Build();
    }

    private static byte[] Render(BitmapRenderer renderer, Picture picture) => Render(renderer, picture, s_size);

    private static byte[] Render(BitmapRenderer renderer, Picture picture, Size32 size)
    {
        var pixels = new byte[size.Width * size.Height * 4];
        renderer.Render(new BitmapSpan(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, pixels, size.Width * 4), picture);
        return pixels;
    }
}
