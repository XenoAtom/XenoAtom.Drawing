using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors;

/// <summary>Tests that the pixels of a <see cref="BitmapRenderer"/> do not depend on its threads.</summary>
[TestClass]
public sealed class ThreadedDrawingTests
{
    private static readonly Size32 s_size = new(300, 200);

    private readonly PictureRecorder _recorder = new();
    private readonly InventedFont _font = new InventedFont(Colors.Red) { Heights = (540, 710) }
        .Add(1, new PathBuilder().AddEllipse(new(50, 0, 450, 540)).Build())
        .Add(2, new PathBuilder().AddPolygon(new(20, 0), new(480, 0), new(250, 710)).Build());

    [TestMethod]
    [DataRow(2, SubpixelOrder.None)]
    [DataRow(5, SubpixelOrder.Rgb)]
    [DataRow(16, SubpixelOrder.None)]
    public void AnyNumberOfThreads_GivesTheSamePixels(int maxThreads, SubpixelOrder order)
    {
        // Threads also help with pictures that are too small for them, and with the parts of a frame that needs too much memory.
        var limits = CellLimits.Default with { Edges = 300, Divisions = int.MaxValue };
        BitmapRenderer one = new() { MaxThreads = 1 }, many = new(CellLimits.Default, costPerHelper: 1) { MaxThreads = maxThreads }, parts = new(limits, costPerHelper: 1) { MaxThreads = maxThreads };
        var image = new WritableBitmap(new(40, 30), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        for (var i = 0; i < 25; i++)
        {
            LayerDrawingTests.DrawRandomLayers(_recorder, new(1000 + i), 30, maxBlur: i % 5 == 0 ? 0 : 12);
            _recorder.DrawImage(image, new RectF64(20.5, 100, 180, 190));
            for (var j = 0; j < 12; j++)
            {
                _recorder.DrawGlyphs(new(_font, 9 + j, [1, 2, 1, 1, 2], [.. Enumerable.Range(0, 5).Select(k => new PointF64(10 + 3.3 * j + 20 * k, 16.5 * j + 12))]), Colors.Black);
            }
            LayerDrawingTests.DrawMoreLayers(_recorder, new(2000 + i), 10, maxBlur: 5);
            var picture = _recorder.Finish();
            var options = new RenderOptions { SubpixelOrder = order, BlendSpace = i % 2 == 0 ? BlendSpace.Linear : BlendSpace.EncodedSrgb };
            var expected = Render(one, picture, options);
            CollectionAssert.AreEqual(expected, Render(many, picture, options), $"Picture {i}");
            CollectionAssert.AreEqual(expected, Render(parts, picture, options), $"Picture {i} in parts");

            // The next picture shows this one.
            one.Render(image, picture, new() { Transform = Matrix3x2F64.CreateScale(0.15) });
        }
    }

    [TestMethod]
    public void TwoRenderersAtTheSameTime_DrawTheSamePixels()
    {
        LayerDrawingTests.DrawRandomLayers(_recorder, new(5), 60, maxBlur: 10);
        var picture = _recorder.Finish();
        var expected = Render(new() { MaxThreads = 1 }, picture, default);
        Parallel.For(0, 8, _ =>
        {
            var renderer = new BitmapRenderer(CellLimits.Default, costPerHelper: 1);
            for (var i = 0; i < 10; i++)
            {
                CollectionAssert.AreEqual(expected, Render(renderer, picture, default));
            }
        });
    }

    [TestMethod]
    [DataRow(1)] // This thread draws all rows and blurs, so its count is exact
    [DataRow(4)]
    public void NextFrames_AllocateNothing(int maxThreads)
    {
        // Which thread draws a row is another one in each frame, so the lists of each thread get their sizes in the first frames, and not all in the first one.
        LayerDrawingTests.DrawRandomLayers(_recorder, new(6), 60, maxBlur: 10);
        var picture = _recorder.Finish();
        var renderer = new BitmapRenderer(CellLimits.Default, costPerHelper: 1) { MaxThreads = maxThreads };
        var target = new WritableBitmap(s_size, BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedLinear);
        var allocated = long.MaxValue;
        for (var i = 0; i < 50 && allocated > 0; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var j = 0; j < 10; j++)
            {
                renderer.Render(target, picture);
            }
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Assert.AreEqual(0, allocated);
    }

    [TestMethod]
    public void MaxThreads_IsAtLeastOne()
    {
        var renderer = new BitmapRenderer();
        Assert.AreEqual(Environment.ProcessorCount, renderer.MaxThreads);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => renderer.MaxThreads = 0);
        renderer.MaxThreads = 1;
        Assert.AreEqual(1, renderer.MaxThreads);
    }

    private static byte[] Render(BitmapRenderer renderer, Picture picture, RenderOptions options)
    {
        var pixels = new byte[s_size.Width * s_size.Height * 4];
        renderer.Render(new BitmapSpan(pixels, s_size, s_size.Width * 4, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), picture, options);
        return pixels;
    }
}
