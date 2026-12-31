using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>What a page records between two frames, and what it expects to find on its canvas afterwards.</summary>
[TestClass]
[TestCategory("Part1")]
public sealed class CanvasRenderingTests
{
    private static readonly Rect32 s_all = new(0, 0, 100, 50);
    private static readonly ColorRgba8 s_green = new(0, 255, 0);
    private static readonly ColorRgba8 s_red = new(255, 0, 0);
    private static readonly ColorRgba8 s_blue = new(0, 0, 255);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AChart_ReplacesOneColumnAtATime(bool gpu)
    {
        // A new sample replaces an old one after the first ten. The chart keeps its grid across all frames.
        int[] heights = [16, 23, 18, 30, 35, 18, 32, 24, 21, 33, 5, 37, 15, 8, 24, 3];
        var recorder = new PictureRecorder();
        for (var y = 0; y < s_all.Height; y += 10)
        {
            recorder.FillRect(new(0, y, 100, y + 1), Colors.Blue);
        }
        var grid = recorder.Finish();
        var frames = new Picture[heights.Length];
        for (var i = 0; i < frames.Length; i++)
        {
            var left = i % 10 * 10;
            using (recorder.Clip(new RectF64(left, 0, left + 10, 50)))
            {
                recorder.ClearRect(s_all);
                recorder.Draw(grid);
                recorder.FillRect(new(left + 1, 50 - heights[i], left + 9, 50), Colors.Lime);
            }
            frames[i] = recorder.Finish();
        }

        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var chart = Create(renderer);
        Assert.AreEqual(default(RenderResult), chart.Render(grid));
        for (var i = 0; i < frames.Length; i++)
        {
            Assert.AreEqual(default(RenderResult), chart.Render(frames[i]));
            Check(chart, (x, y) =>
            {
                var sample = x / 10;
                if (sample + 10 <= i) sample += 10;
                if (sample <= i && x % 10 is >= 1 and <= 8 && y >= 50 - heights[sample]) return s_green;
                return y % 10 == 0 ? s_blue : default;
            });
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AGame_ReplaysTheMovesOfASpriteOverTheSameBackground(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var sprite = Create(renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 6, 6), Colors.Red);
        recorder.ClearRect(new(2, 2, 4, 4));
        Assert.AreEqual(default(RenderResult), sprite.Render(recorder.Finish()));
        using var image = sprite.Snapshot();

        // No frame draws this part of the background again, so it is lost if a frame does not go on with the pixels of the last one.
        var house = new RectF64(20, 30, 30, 40);
        recorder.FillRect(house, Colors.Lime);
        var background = recorder.Finish();

        // The game keeps the first sprite, even after its source canvas has been used for the next one.
        recorder.FillRect(s_all, Colors.Lime);
        Assert.AreEqual(default(RenderResult), sprite.Render(recorder.Finish()));
        (int X, int Y)[] moves = [(-3, 5), (0, 5), (4, 7), (15, 4), (32, -1), (64, 18), (88, 42), (96, 46), (100, 44)];
        var frames = new Picture[moves.Length];
        for (var i = 0; i < frames.Length; i++)
        {
            var (x, y) = moves[i];
            if (i > 0)
            {
                var (oldX, oldY) = moves[i - 1];
                recorder.ClearRect(RectF64.FromSize(oldX, oldY, 6, 6));
            }
            recorder.DrawImage(image, RectF64.FromSize(x, y, 100, 50), new ImageOptions { Filter = ImageFilter.Nearest });
            using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOver }))
            {
                recorder.FillRect(s_all, Colors.Blue);
            }
            frames[i] = recorder.Finish();
        }

        for (var round = 0; round < 2; round++)
        {
            using var board = Create(renderer);
            Assert.AreEqual(default(RenderResult), board.Render(background));
            for (var i = 0; i < frames.Length; i++)
            {
                Assert.AreEqual(default(RenderResult), board.Render(frames[i]));
                Check(board, (x, y) =>
                {
                    var dx = x - moves[i].X;
                    var dy = y - moves[i].Y;
                    if (dx is < 0 or >= 6 || dy is < 0 or >= 6) return house.Contains(new PointF64(x, y)) ? s_green : s_blue;
                    return dx is 2 or 3 && dy is 2 or 3 ? s_blue : s_red;
                });
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABrushAndAnEraser_CanUndoAndReplayTheLastStroke(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var paper = Create(renderer);
        var recorder = new PictureRecorder();
        recorder.StrokeLine(new(5, 20), new(95, 20), new Stroke(8), Colors.Blue);
        var horizontal = recorder.Finish();
        recorder.StrokeLine(new(80, 5), new(80, 45), new Stroke(6), Colors.Lime);
        var vertical = recorder.Finish();
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationOut }))
        {
            recorder.StrokeLine(new(40, 10), new(40, 30), new Stroke(12), Colors.Black);
        }
        var eraser = recorder.Finish();
        Assert.AreEqual(default(RenderResult), paper.Render(horizontal));
        Assert.AreEqual(default(RenderResult), paper.Render(vertical));
        using var before = paper.Snapshot();
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Source }))
        {
            recorder.DrawImage(before, s_all);
        }
        var undo = recorder.Finish();
        foreach (var stroke in new[] { eraser, undo, eraser })
        {
            Assert.AreEqual(default(RenderResult), paper.Render(stroke));
            Check(paper, (x, y) =>
            {
                if (x is >= 77 and < 83 && y is >= 5 and < 45) return s_green;
                if (stroke == eraser && x is >= 34 and < 46) return default;
                return x is >= 5 and < 95 && y is >= 16 and < 24 ? s_blue : default;
            });
        }
    }

    // The following cases use the operations of web-platform-tests, html/canvas/tools/yaml.
    // They need no conversion between the two blend spaces. Check the whole canvas after each recording.

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DrawingTheCanvasIntoItself_CopiesBeforeItWrites(bool gpu)
    {
        // drawing-images-to-the-canvas.yaml, 2d.drawImage.self.1 and .2
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var canvas = Create(renderer);
        var recorder = new PictureRecorder();
        foreach (var down in new[] { false, true })
        {
            recorder.FillRect(s_all, Colors.Lime);
            recorder.FillRect(down ? new RectF64(0, 0, 100, 1) : new RectF64(50, 0, 100, 50), Colors.Red);
            Assert.AreEqual(default(RenderResult), canvas.Render(recorder.Finish()));
            using var source = canvas.Snapshot();
            recorder.DrawImage(source, down ? new RectF64(0, 1, 100, 51) : new RectF64(50, 0, 150, 50));
            Assert.AreEqual(default(RenderResult), canvas.Render(recorder.Finish()));
            Check(canvas, (_, y) => down && y < 2 ? s_red : s_green);
            if (down)
            {
                recorder.FillRect(new(0, 0, 100, 2), Colors.Lime);
                Assert.AreEqual(default(RenderResult), canvas.Render(recorder.Finish()));
                Check(canvas, (_, _) => s_green);
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFillOutsideTheCanvas_StillHasATransparentSource(bool gpu)
    {
        // compositing.yaml, 2d.composite.uncovered.fill
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var canvas = Create(renderer);
        var recorder = new PictureRecorder();
        foreach (var mode in new[] { BlendMode.SourceIn, BlendMode.DestinationIn, BlendMode.SourceOut, BlendMode.DestinationAtop, BlendMode.Source })
        {
            foreach (var width in new[] { 100, 60 }) // Beside a clip, the old pixels stay
            {
                recorder.ClearRect(s_all);
                recorder.FillRect(s_all, Colors.Lime.WithAlpha(0.5));
                Assert.AreEqual(default(RenderResult), canvas.Render(recorder.Finish()));
                Check(canvas, (_, _) => new(0, 255, 0, 128), tolerance: 1); // Half of a color is between two steps of 8 bits
                var old = Read(canvas);
                using (recorder.Clip(new RectF64(0, 0, width, 50)))
                using (recorder.Layer(new LayerOptions { BlendMode = mode }))
                {
                    recorder.FillRect(new(0, 50, 100, 100), Colors.Blue.WithAlpha(0.75), Matrix3x2F64.CreateTranslation(0, 25));
                }
                Assert.AreEqual(default(RenderResult), canvas.Render(recorder.Finish()));
                Check(canvas, (x, y) => x < width ? default : old[y * s_all.Width + x]);
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Erasing_UsesTheTransformAndTheClipOfTheCall(bool gpu)
    {
        // drawing-rectangles-to-the-canvas.yaml, 2d.clearRect.clip and 2d.clearRect.transform.partial
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var canvas = Create(renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_all, Colors.Lime);
        Assert.AreEqual(default(RenderResult), canvas.Render(recorder.Finish()));
        using (recorder.Clip(new RectF64(0, 0, 16, 16)))
        {
            recorder.ClearRect(s_all);
        }
        Assert.AreEqual(default(RenderResult), canvas.Render(recorder.Finish()));
        Check(canvas, (x, y) => x < 16 && y < 16 ? default : s_green);
        var move = Matrix3x2F64.CreateTranslation(50, 0);
        recorder.FillRect(new(-50, 0, 50, 50), Colors.Red, move);
        recorder.ClearRect(new(-50, 0, 0, 50), move);
        Assert.AreEqual(default(RenderResult), canvas.Render(recorder.Finish()));
        Check(canvas, (x, _) => x < 50 ? default : s_red);
        recorder.ClearRect(new(50, 0, 100, 50));
        Assert.AreEqual(default(RenderResult), canvas.Render(recorder.Finish()));
        Check(canvas, (_, _) => default);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ReadingADrawnColor_GivesRedGreenBlueAndAlphaInOrder(bool gpu)
    {
        // pixel-manipulation.yaml, 2d.imageData.get.order.rgb and .alpha
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        using var canvas = Create(renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_all, Color.FromSrgb(68, 136, 204));
        Assert.AreEqual(default(RenderResult), canvas.Render(recorder.Finish()));
        Check(canvas, (_, _) => new(68, 136, 204));
        recorder.ClearRect(s_all);
        recorder.FillRect(s_all, Colors.Black.WithAlpha(0.5));
        Assert.AreEqual(default(RenderResult), canvas.Render(recorder.Finish()));
        Check(canvas, (_, _) => new(0, 0, 0, 128), tolerance: 1);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnHtmlCanvas_MixesTheNumbersOfSrgb(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var options = new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb };
        using var canvas = Create(renderer, options);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_all, Colors.Black);
        recorder.FillRect(s_all, Colors.White.WithAlpha(0.5));
        Assert.AreEqual(default(RenderResult), canvas.Render(recorder.Finish()));
        foreach (var color in Read(canvas))
        {
            // Half of white is exactly between two bytes on the GPU.
            Assert.IsInRange(gpu ? 127 : 128, 128, (int)color.R);
            Assert.AreEqual(new ColorRgba8(color.R, color.R, color.R), color);
        }

        // compositing.yaml, 2d.composite.globalAlpha.fill and .canvas
        using var source = Create(renderer, options);
        recorder.FillRect(s_all, Colors.Red);
        Assert.AreEqual(default(RenderResult), source.Render(recorder.Finish()));
        foreach (var image in new[] { false, true })
        {
            recorder.FillRect(s_all, Colors.Lime);
            Assert.AreEqual(default(RenderResult), canvas.Render(recorder.Finish()));
            if (image)
            {
                recorder.DrawImage(source.View, s_all, new ImageOptions { Opacity = 0.01 });
            }
            else
            {
                recorder.FillRect(s_all, Colors.Red.WithAlpha(0.01));
            }
            Assert.AreEqual(default(RenderResult), canvas.Render(recorder.Finish()));
            Check(canvas, (_, _) => new(2, 253, 0), tolerance: 1);
        }
    }

    private static DrawingSurface Create(VulkanRenderer? renderer, SurfaceOptions options = default)
        => renderer is null ? new BitmapRenderer().CreateSurface(s_all.Size, options) : renderer.CreateSurface(s_all.Size, options);

    private static ColorRgba8[] Read(DrawingSurface canvas)
    {
        using var read = canvas.BeginRead(s_all, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var pixels = new ColorRgba8[s_all.Width * s_all.Height];
        read.CopyTo(MemoryMarshal.AsBytes(pixels.AsSpan()));
        return pixels;
    }

    private static void Check(DrawingSurface canvas, Func<int, int, ColorRgba8> expected, int tolerance = 0)
    {
        var pixels = Read(canvas);
        for (var i = 0; i < pixels.Length; i++)
        {
            var (x, y) = (i % s_all.Width, i / s_all.Width);
            var color = expected(x, y);
            var actual = pixels[i];
            if (Math.Abs(color.R - actual.R) > tolerance || Math.Abs(color.G - actual.G) > tolerance || Math.Abs(color.B - actual.B) > tolerance
                || Math.Abs(color.A - actual.A) > tolerance)
            {
                Assert.Fail($"At ({x}, {y}) expected {color} and got {actual}.");
            }
        }
    }
}
