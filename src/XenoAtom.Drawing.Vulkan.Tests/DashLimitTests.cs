using System.Numerics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>The clip and the target decide which dashes count, even when only some tiles are made.</summary>
[TestClass]
[TestCategory("Part3")]
public sealed class DashLimitTests
{
    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void APartialRedraw_KeepsTheDashesOfTheWholeFrame(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 256, 256);
        var (path, stroke) = CreateDensePath();
        var options = new RenderOptions { Background = Colors.Transparent };
        var recorder = new PictureRecorder();
        recorder.Stroke(path, stroke, Colors.White);
        var history = new RedrawHistory();
        var size = new Size32(256, 256);
        history.Update(recorder, options);
        var full = painter.Draw(recorder, options with { Area = history.GetArea(size, 1) });
        var before = painter.Result;
        history.EndFrame(before);
        history.Update(recorder, options);
        history.Add(new Rect32(0, 0, 16, 16));
        var area = history.GetArea(size, 1);
        Assert.IsFalse(area.IsEverything);
        var part = painter.Draw(recorder, options with { Area = area });
        Assert.AreEqual(full[8 * 256 + 7].W, part[8 * 256 + 7].W, $"Full {before}, partial {painter.Result}");
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void SharpDashes_KeepTheLimitOnAPartialRedraw(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 256, 256);
        var (path, stroke) = CreateDensePath();
        var recorder = new PictureRecorder();
        using (recorder.SharpEdges())
        {
            recorder.Stroke(path, stroke, Colors.White);
        }
        // Only the far edge of the path has enough dashes to turn the whole contour solid.
        var options = new RenderOptions { Background = Colors.Transparent };
        var full = painter.Draw(recorder, options);
        var result = painter.Result;
        Assert.AreEqual(RenderLimitKinds.Paths, result.ReducedBy);
        var part = painter.Draw(recorder, options with { Area = new Rect32(0, 0, 16, 16) });
        const int probe = 8 * 256 + 7;
        Assert.AreEqual((result, full[probe]), (painter.Result, part[probe]));
    }

    [TestMethod]
    public void AChangeOfClip_CountsEveryReturnToTheView()
    {
        using var painter = new TestPainter(PainterKind.Gpu, 256, 64);
        var (path, stroke) = CreateReturningPath();
        (float Alpha, RenderResult Result) Draw(int width)
        {
            var pixels = painter.Draw(recorder =>
            {
                using var clip = recorder.Clip(new RectF64(0, 0, width, 64));
                recorder.Stroke(path, stroke, Colors.White);
            });
            return (pixels[8 * 256 + 7].W, painter.Result);
        }
        var cold = Draw(128);
        var large = Draw(192);
        var warm = Draw(128);
        Assert.AreNotEqual(cold, large);
        Assert.AreEqual(cold, warm, $"After {large}");
    }

    [TestMethod]
    public void AClosedPath_AndItsCopyHaveTheSameLimit()
    {
        using var painter = new TestPainter(PainterKind.Gpu, 48, 16);
        var builder = new PathBuilder().MoveTo(new(0, 8));
        for (var i = 1; i < 16; i++)
        {
            builder.LineTo(new((i & 1) * 102.4, 8));
        }
        var path = builder.Close().Build();
        var pattern = new double[16000];
        pattern[0] = 25.6;
        pattern[1] = 76.8;
        var stroke = new Stroke(2) { Join = LineJoin.Bevel, Dashes = pattern };
        var copy = painter.Draw(recorder => recorder.Stroke(builder, stroke, Colors.White));
        var before = painter.Result;
        var kept = painter.Draw(recorder => recorder.Stroke(path, stroke, Colors.White));
        Assert.AreEqual(before, painter.Result);
        Assert.IsTrue(copy.AsSpan().SequenceEqual(kept));
    }

    [TestMethod]
    public void ARectangle_AndItsPathHaveTheSameLimit()
    {
        using var painter = new TestPainter(PainterKind.Gpu, 32, 32);
        var rect = new RectF64(0, 8, 25.6, 136);
        var path = new PathBuilder().AddRect(rect).Build();
        var pattern = new double[16000];
        pattern[0] = 4;
        pattern[1] = 15.2;
        var stroke = new Stroke(2) { Join = LineJoin.Bevel, Dashes = pattern };
        var kept = painter.Draw(recorder => recorder.Stroke(path, stroke, Colors.White));
        var before = painter.Result;
        var simple = painter.Draw(recorder => recorder.StrokeRect(rect, stroke, Colors.White));
        Assert.AreEqual(before, painter.Result);
        Assert.IsTrue(kept.AsSpan().SequenceEqual(simple));
    }

    [TestMethod]
    public void TheDashLimit_DoesNotMoveTheGrid()
    {
        using var painter = new TestPainter(PainterKind.Gpu, 256, 256);
        var builder = new PathBuilder().MoveTo(new(0, 8.3)).LineTo(new(264, 80.7));
        for (var i = 0; i < 1200; i++)
        {
            builder.LineTo(new(264, i % 2 == 0 ? 248 : 8));
        }
        var path = builder.LineTo(new(1024, 8)).Build();
        var stroke = new Stroke(2) { Join = LineJoin.Bevel, Dashes = [1, 1] };
        Vector4[] Draw(int width)
        {
            var pixels = painter.Draw(recorder =>
            {
                using var clip = recorder.Clip(new RectF64(0, 0, width, 256));
                recorder.Stroke(path, stroke, Colors.White);
            });
            Assert.AreEqual(default, painter.Result);
            return pixels;
        }
        var cold = Draw(224);
        Draw(180);
        var warm = Draw(224);
        Assert.IsTrue(cold.AsSpan().SequenceEqual(warm));
    }

    [TestMethod]
    public void TwoClipsInOneFrame_KeepTheirOwnDashCounts()
    {
        using var painter = new TestPainter(PainterKind.Gpu, 256, 64);
        var (path, stroke) = CreateReturningPath();
        var options = new RenderOptions { Background = Colors.Transparent };
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RectF64(0, 0, 128, 16)))
        {
            recorder.Stroke(path, stroke, Colors.White);
        }
        using (recorder.Clip(new RectF64(0, 32, 192, 48)))
        {
            recorder.Stroke(path, stroke, Colors.White, Matrix3x2F64.CreateTranslation(0, 32));
        }
        var full = painter.Draw(recorder, options);
        var before = painter.Result;
        var partial = painter.Draw(recorder, options with { Area = new Rect32(0, 0, 16, 16) });
        Assert.AreEqual(full[8 * 256 + 7].W, partial[8 * 256 + 7].W, $"Full {before}, partial {painter.Result}");
        partial = painter.Draw(recorder, options with { Area = new Rect32(0, 32, 16, 48) });
        Assert.AreEqual(full[40 * 256 + 7].W, partial[40 * 256 + 7].W);
        Assert.AreNotEqual(full[8 * 256 + 7].W, full[40 * 256 + 7].W);
    }

    [TestMethod]
    public void APartialRedraw_CountsBothPartsOfThePath()
    {
        using var painter = new TestPainter(PainterKind.Cpu, 256, 256);
        var builder = new PathBuilder().MoveTo(new(0, 8)).LineTo(new(250, 8));
        for (var i = 0; i < 2400; i++)
        {
            builder.LineTo(new(250, i % 2 == 0 ? 120 : 8));
        }
        builder.LineTo(new(100, 144));
        for (var i = 0; i < 2600; i++)
        {
            builder.LineTo(new(100, i % 2 == 0 ? 248 : 144));
        }
        var path = builder.Build();
        var stroke = new Stroke(2) { Join = LineJoin.Bevel, Dashes = [1, 1] };
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RectF64(0, 0, 248, 256)))
        {
            recorder.Stroke(path, stroke, Colors.White);
        }
        var options = new RenderOptions { Background = Colors.Transparent };
        var full = painter.Draw(recorder, options);
        var before = painter.Result;
        var part = painter.Draw(recorder, options with { Area = new Rect32(0, 0, 248, 128) });
        Assert.AreEqual(full[8 * 256 + 7].W, part[8 * 256 + 7].W, $"Full {before}, partial {painter.Result}");
    }

    [TestMethod]
    public void AShortPattern_HasTheSameLimitOnARectangleAndItsPath()
    {
        using var painter = new TestPainter(PainterKind.Gpu, 32, 32);
        var rect = new RectF64(0, 8, 25.6, 136);
        var path = new PathBuilder().AddRect(rect).Build();
        var d = 307.2 / 43690 / 16;
        var stroke = new Stroke(2) { Join = LineJoin.Bevel, Dashes = [d, d, d, d, 4 * d, 8 * d] };
        var kept = painter.Draw(recorder => recorder.Stroke(path, stroke, Colors.White));
        var before = painter.Result;
        var simple = painter.Draw(recorder => recorder.StrokeRect(rect, stroke, Colors.White));
        Assert.AreEqual(before, painter.Result);
        Assert.IsTrue(kept.AsSpan().SequenceEqual(simple));
    }

    [TestMethod]
    public void AClosedCurve_AndItsCopyHaveTheSameLimit()
    {
        using var painter = new TestPainter(PainterKind.Gpu, 48, 16);
        var builder = new PathBuilder().MoveTo(new(0, 8));
        for (var i = 0; i < 5; i++)
        {
            double from = (i & 1) * 102.4, to = ((i + 1) & 1) * 102.4;
            builder.CubicTo(new(to, Math.BitIncrement(8.0)), new(from, 8), new(to, 8));
        }
        var path = builder.Close().Build();
        var pattern = new double[16000];
        pattern[0] = 25.6;
        pattern[1] = 76.8;
        var stroke = new Stroke(2) { Join = LineJoin.Bevel, Dashes = pattern };
        var copy = painter.Draw(recorder => recorder.Stroke(builder, stroke, Colors.White));
        var before = painter.Result;
        var kept = painter.Draw(recorder => recorder.Stroke(path, stroke, Colors.White));
        Assert.AreEqual(before, painter.Result);
        Assert.IsTrue(copy.AsSpan().SequenceEqual(kept));
    }

    [TestMethod]
    public void MovingOnePixelAndBack_RestoresTheDashes()
    {
        using var painter = new TestPainter(PainterKind.Gpu, 139, 16);
        var (path, stroke) = CreateReturningPath();
        (float Alpha, RenderResult Result) Draw(int offset)
        {
            var pixels = painter.Draw(recorder => recorder.Stroke(path, stroke, Colors.White, Matrix3x2F64.CreateTranslation(offset, 0)));
            return (pixels[8 * 139 + 7].W, painter.Result);
        }
        var first = Draw(-1);
        var next = Draw(-2);
        var again = Draw(-1);
        using var cold = new TestPainter(PainterKind.Gpu, 139, 16);
        var moved = cold.Draw(recorder => recorder.Stroke(path, stroke, Colors.White, Matrix3x2F64.CreateTranslation(-2, 0)));
        Assert.AreEqual((moved[8 * 139 + 7].W, cold.Result), next);
        Assert.AreEqual(first, again, $"Second {next}");
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void AChangeOfClip_RedrawsTheOtherEndOfTheStroke(PainterKind kind)
    {
        var (path, stroke) = CreateDensePath();
        var options = new RenderOptions { Background = Colors.Transparent };
        var history = new RedrawHistory();
        var size = new Size32(512, 512);
        using var painter = new TestPainter(kind, size.Width, size.Height);
        foreach (var width in new[] { 240, 256, 240 })
        {
            var recorder = new PictureRecorder();
            using (recorder.Clip(new RectF64(0, 0, width, 256)))
            {
                recorder.Stroke(path, stroke, Colors.White);
            }
            history.Update(recorder, options);
            var area = history.GetArea(size, 1);
            Assert.IsTrue(area.IsEverything || Enumerable.Range(0, area.Count).Any(i => area[i].Contains(new Rect32(7, 8, 8, 9))));
            var pixels = painter.Draw(recorder, options with { Area = area });
            Assert.AreEqual(width == 256 ? 1f : 0f, pixels[8 * size.Width + 7].W);
            history.EndFrame(painter.Result);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void NearTheLimit_TheSameRectangleHasTheSamePixels(PainterKind kind)
    {
        const int width = 128, height = 64;
        using var painter = new TestPainter(kind, width, height);
        var random = new Random(734);
        var options = new RenderOptions { Background = Colors.Transparent };
        var area = new Rect32(32, 0, 80, 32);
        for (var i = 0; i < 12; i++)
        {
            var rect = new RectF64(1.25, 8.25, 90 + random.NextDouble() * 60, 40 + random.NextDouble() * 60);
            var builder = new PathBuilder().AddRect(rect);
            var path = builder.Build();
            // The pattern has many zero lengths. Only its first dash draws anything.
            var pattern = new double[1 << 14];
            var period = (rect.Width + rect.Height) / 8;
            pattern[0] = period * 0.3;
            pattern[1] = (i % 3 == 0 ? Math.BitDecrement(period) : i % 3 == 1 ? period : Math.BitIncrement(period)) - pattern[0];
            var stroke = new Stroke(2) { Dashes = pattern, DashOffset = random.NextDouble() * period };
            var order = random.Next(3);
            var first = Draw(order, 0, options);
            var result = painter.Result;
            foreach (var move in new[] { 0, -1, 0 })
            {
                var full = Draw((order + 1) % 3, move, options);
                var fullResult = painter.Result;
                if (move == 0)
                {
                    Assert.AreEqual(result, fullResult, $"Rectangle {i}");
                    Assert.IsTrue(first.AsSpan().SequenceEqual(full));
                }
                for (var j = 0; j < 3; j++)
                {
                    var shape = (order + j) % 3;
                    var other = Draw(shape, move, options);
                    Assert.AreEqual(fullResult, painter.Result);
                    Assert.IsTrue(full.AsSpan().SequenceEqual(other));
                    var part = Draw(shape, move, options with { Area = area });
                    Assert.AreEqual(fullResult, painter.Result);
                    for (var y = area.Top; y < area.Bottom; y++)
                    {
                        var start = y * width + area.Left;
                        Assert.IsTrue(full.AsSpan(start, area.Width).SequenceEqual(part.AsSpan(start, area.Width)), $"Rectangle {i}, row {y}, shape {shape}, move {move}");
                    }
                }
            }

            Vector4[] Draw(int shape, int move, RenderOptions drawOptions) => painter.Draw(recorder =>
            {
                var matrix = Matrix3x2F64.CreateTranslation(move, 0);
                if (shape == 0)
                {
                    recorder.StrokeRect(rect, stroke, Colors.White, matrix);
                }
                else if (shape == 1)
                {
                    recorder.Stroke(path, stroke, Colors.White, matrix);
                }
                else
                {
                    recorder.Stroke(builder, stroke, Colors.White, matrix);
                }
            }, drawOptions);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void MovingTheGrid_DoesNotBringALineIntoReach(PainterKind kind)
    {
        // A little beyond the reach of the pen and the tolerance. Subtracting 128 rounds it onto the edge.
        const double x = -1.100000000000001;
        using var painter = new TestPainter(kind, 256, 256);
        var (builder, stroke) = CreateRuns(x);
        var path = builder.Build();
        var recorder = new PictureRecorder();
        recorder.Stroke(path, stroke, Colors.White);
        var options = new RenderOptions { Background = Colors.Transparent };
        var full = painter.Draw(recorder, options);
        var result = painter.Result;
        var part = painter.Draw(recorder, options with { Area = new Rect32(128, 0, 144, 16) });
        const int probe = 8 * 256 + 134;
        Assert.AreEqual((result, full[probe]), (painter.Result, part[probe]));
        var copy = painter.Draw(r => r.Stroke(builder, stroke, Colors.White), options);
        Assert.AreEqual((result, full[probe]), (painter.Result, copy[probe]));
        Assert.AreEqual((default(RenderResult), 0f), (result, full[probe].W));
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void APartOfASubpixel_CanBringALineIntoReach(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 256, 256);
        var (builder, stroke) = CreateRuns(-1.10005);
        var path = builder.Build();
        foreach (var move in new[] { 0.0, 0.0001, 0.0 })
        {
            var matrix = Matrix3x2F64.CreateTranslation(move, 0);
            var pixels = painter.Draw(r => r.Stroke(path, stroke, Colors.White, matrix));
            Assert.AreEqual(move == 0 ? RenderLimitKinds.None : RenderLimitKinds.Paths, painter.Result.ReducedBy);
            Assert.AreEqual(move == 0 ? 0f : 1f, pixels[8 * 256 + 134].W);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void GrowingALayer_DoesNotChangeTheDashesInside(PainterKind kind)
    {
        // A little over 16 patterns. The last pattern counts as a whole one when the contour is in view.
        var pattern = new double[16000];
        pattern[0] = 4;
        pattern[1] = 15.75;
        var stroke = new Stroke(2) { Dashes = pattern };
        var rect = new RectF64(20.5, 20.5, 90.5, 110.5);
        var path = new PathBuilder().AddRect(rect).Build();
        using var painter = new TestPainter(kind, 256, 256);
        var options = new RenderOptions { Background = Colors.Transparent };
        var history = new RedrawHistory();
        var first = Record(false, false);
        history.Update(first, options);
        var full = painter.Draw(first, options with { Area = history.GetArea(new(256, 256), 1) });
        var result = painter.Result;
        history.EndFrame(result);

        var next = Record(true, false);
        history.Update(next, options);
        var area = history.GetArea(new(256, 256), 1);
        Assert.IsFalse(area.IsEverything || Enumerable.Range(0, area.Count).Any(i => area[i].Contains(new Rect32(28, 20, 29, 21))));
        const int probe = 20 * 256 + 28;
        Assert.AreEqual((RenderLimitKinds.Paths, 0.5f), (result.ReducedBy, full[probe].W));
        var larger = painter.Draw(next, options);
        Assert.AreEqual((result, full[probe]), (painter.Result, larger[probe]));
        var asPath = painter.Draw(Record(false, true), options);
        Assert.AreEqual((result, full[probe]), (painter.Result, asPath[probe]));

        PictureRecorder Record(bool grow, bool usePath)
        {
            var recorder = new PictureRecorder();
            using (recorder.Layer(0.5))
            {
                if (usePath)
                {
                    recorder.Stroke(path, stroke, Colors.White);
                }
                else
                {
                    recorder.StrokeRect(rect, stroke, Colors.White);
                }
                recorder.FillRect(new(200, 200, 201, 201), Colors.Red);
                if (grow)
                {
                    recorder.FillRect(new(1, 1, 2, 2), Colors.Red);
                }
            }
            return recorder;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void TheLastVisiblePattern_CanHaveAllItsDashes(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 256, 16);
        // All the dashes of a 200 pixel pattern are in its first 49 pixels. Two groups fit in the view.
        var pattern = new double[200000];
        Array.Fill(pattern, 1.0 / 4096);
        pattern[^1] = 200 - (pattern.Length - 1) / 4096.0;
        var stroke = new Stroke(2) { Join = LineJoin.Bevel, Dashes = pattern };
        var pixels = painter.Draw(r => r.StrokeLine(new(2, 8), new(40000, 8), stroke, Colors.White));
        Assert.AreEqual(RenderLimitKinds.Paths, painter.Result.ReducedBy);
        Assert.AreEqual(1f, pixels[8 * 256 + 134].W);
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void ThePaddingOfABlur_DoesNotCount(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 256, 256);
        // The blur needs part of the cell that starts at 48. It cannot reach the vertical lines at 52.
        var (builder, stroke) = CreateRuns(52);
        var path = builder.Build();
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RectF64(64, 0, 256, 256)))
        using (recorder.Layer(new LayerOptions { Blur = 2 }))
        {
            recorder.Stroke(path, stroke, Colors.White);
        }
        var options = new RenderOptions { Background = Colors.Transparent };
        var full = painter.Draw(recorder, options);
        Assert.AreEqual(default, painter.Result);
        var part = painter.Draw(recorder, options with { Area = new Rect32(128, 0, 144, 16) });
        Assert.AreEqual(default, painter.Result);
        const int probe = 8 * 256 + 133;
        Assert.IsLessThan(0.1f, full[probe].W);
        Assert.AreEqual(full[probe], part[probe]);
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void APointEllipse_HasTheLimitOfItsPath(PainterKind kind)
    {
        // Half of the left and right sides rounds to zero. The center can then be outside the rectangle.
        var rect = new RectF64(double.Epsilon, 8, double.Epsilon, 8);
        var path = new PathBuilder().AddEllipse(rect).Build();
        var pattern = new double[131072];
        pattern[0] = double.Epsilon;
        var stroke = new Stroke(2) { Join = LineJoin.Bevel, Cap = LineCap.Round, Dashes = pattern };
        var matrix = Matrix3x2F64.CreateTranslation(8, 0);
        using var painter = new TestPainter(kind, 16, 16);
        var ellipse = painter.Draw(r =>
        {
            using var clip = r.Clip(new RectF64(0, 0, 8, 16));
            r.StrokeEllipse(rect, stroke, Colors.White, matrix);
        });
        var result = painter.Result;
        var copy = painter.Draw(r =>
        {
            using var clip = r.Clip(new RectF64(0, 0, 8, 16));
            r.Stroke(path, stroke, Colors.White, matrix);
        });
        Assert.AreEqual(result, painter.Result);
        Assert.IsTrue(ellipse.AsSpan().SequenceEqual(copy));
    }

    // The first contour moves the origin of the cached tiles. The four vertical runs can take the second one over the limit.
    private static (PathBuilder Builder, Stroke Stroke) CreateRuns(double x)
    {
        var builder = new PathBuilder().MoveTo(new(-1008, 8)).LineTo(new(-1007, 8)).MoveTo(new(240, 8)).LineTo(new(x, 8));
        for (var i = 0; i < 4; i++)
        {
            builder.LineTo(new(x, i % 2 == 0 ? 248 : 8));
        }
        builder.LineTo(new(40000, 8));
        var pattern = new double[4096];
        pattern[0] = 4;
        pattern[1] = 12;
        return (builder, new Stroke(2) { Join = LineJoin.Bevel, Dashes = pattern });
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.Cpu, true)]
    [DataRow(PainterKind.Gpu, true)]
    public void AShear_MovesTheClippedStrokeWithItsLayer(PainterKind kind, bool copy)
    {
        // Eight patterns fit. Shearing the clip and the stroke separately can leave ten in their intersection.
        var pattern = new double[32768];
        pattern[0] = 4;
        pattern[1] = 12;
        var stroke = new Stroke(2) { Join = LineJoin.Bevel, Dashes = pattern };
        var path = new PathBuilder().MoveTo(new(0, 32)).LineTo(new(80, 32)).CubicTo(new(105, 33), new(125, 32), new(160, 32));
        using var painter = new TestPainter(kind, 256, 128);
        var options = new RenderOptions { Background = Colors.Transparent };
        var history = new RedrawHistory();
        var first = Record(false);
        history.Update(first, options);
        var before = painter.Draw(first, options with { Area = history.GetArea(new(256, 128), 1) });
        var result = painter.Result;
        history.EndFrame(result);

        var next = Record(true);
        history.Update(next, options);
        var area = history.GetArea(new(256, 128), 1);
        Assert.IsFalse(area.IsEverything || Enumerable.Range(0, area.Count).Any(i => area[i].Contains(new Rect32(136, 32, 137, 33))));
        const int probe = 32 * 256 + 136;
        var after = painter.Draw(next, options);
        Assert.AreEqual((result, before[probe]), (painter.Result, after[probe]));
        Assert.AreEqual((default(RenderResult), 0f), (result, before[probe].W));

        PictureRecorder Record(bool grow)
        {
            var recorder = new PictureRecorder();
            using (recorder.Layer(new LayerOptions { Opacity = 0.5 }, new Matrix3x2F64(1, 0, 1, 1, 0, 0)))
            {
                using (recorder.Clip(new RectF64(80, -128, 220, 128)))
                {
                    if (copy)
                    {
                        recorder.Stroke(path, stroke, Colors.White);
                    }
                    else
                    {
                        recorder.StrokeLine(new(0, 32), new(160, 32), stroke, Colors.White);
                    }
                }
                recorder.FillRect(new(150, 80, 151, 81), Colors.Red);
                if (grow)
                {
                    recorder.FillRect(new(1, 1, 2, 2), Colors.Red);
                }
            }
            return recorder;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void FinishingAPicture_KeepsTheFractionOfAPixel(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 64, 32);
        var path = new PathBuilder().MoveTo(new(2, 8.49971)).LineTo(new(48, 8.49971)).LineTo(new(48, 24));
        var stroke = new Stroke(2) { Dashes = [10, 5] };
        var recorder = new PictureRecorder();
        recorder.Stroke(path, stroke, Colors.White, Matrix3x2F64.CreateTranslation(0, 0.0001));
        var options = new RenderOptions { Background = Colors.Transparent };
        var history = new RedrawHistory();
        history.Update(recorder, options);
        var copy = painter.Draw(recorder, options with { Area = history.GetArea(new(64, 32), 1) });
        var result = painter.Result;
        history.EndFrame(result);
        var picture = recorder.Finish();
        history.Update(picture, options);
        var area = history.GetArea(new(64, 32), 1);
        Assert.IsFalse(area.IsEverything || area.Count != 0);
        var finished = painter.Draw(r => r.Draw(picture), options);
        Assert.AreEqual(result, painter.Result);
        Assert.IsTrue(copy.AsSpan().SequenceEqual(finished));
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void AnEllipseAndItsCubics_CountTheSamePatterns(PainterKind kind)
    {
        // The ellipse has 16 patterns and its control polygon 17.
        using var painter = new TestPainter(kind, 160, 160);
        var rect = new RectF64(20.5, 20.5, 120.5, 120.5);
        var builder = new PathBuilder().AddEllipse(rect);
        var path = builder.Build();
        var pattern = new double[16000];
        pattern[0] = 4;
        pattern[1] = 15.75;
        var stroke = new Stroke(2) { Dashes = pattern };
        var ellipse = painter.Draw(r => r.StrokeEllipse(rect, stroke, Colors.White));
        var result = painter.Result;
        var built = painter.Draw(r => r.Stroke(path, stroke, Colors.White));
        Assert.AreEqual(result, painter.Result);
        Assert.IsTrue(ellipse.AsSpan().SequenceEqual(built));
        var copy = painter.Draw(r => r.Stroke(builder, stroke, Colors.White));
        Assert.AreEqual(result, painter.Result);
        Assert.IsTrue(ellipse.AsSpan().SequenceEqual(copy));
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void AStretch_KeepsTheRoundingOnARedraw(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 256, 256);
        var y = Math.BitDecrement(8.5 - 1.0 / 4096);
        var path = new PathBuilder().MoveTo(new(1, -128)).LineTo(new(4, -128)).MoveTo(new(1, y)).LineTo(new(100, y));
        var recorder = new PictureRecorder();
        recorder.Stroke(path, new Stroke(2) { Dashes = [10, 5] }, Colors.White, new Matrix3x2F64(2, 0, 0, 1, 0, 128));
        var options = new RenderOptions { Background = Colors.Transparent };
        var full = painter.Draw(recorder, options);
        var result = painter.Result;
        var part = painter.Draw(recorder, options with { Area = new Rect32(0, 128, 16, 144) });
        const int probe = 137 * 256 + 5;
        Assert.AreEqual((result, full[probe]), (painter.Result, part[probe]));
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu, 200)]
    [DataRow(PainterKind.Gpu, 200)]
    [DataRow(PainterKind.Cpu, 40000)]
    [DataRow(PainterKind.Gpu, 40000)]
    public void TheFirstDash_CanAlsoBeTheLast(PainterKind kind, int end)
    {
        // Less than one period, but both ends are in the first dash. It costs two pieces.
        using var painter = new TestPainter(kind, 200, 16);
        var pattern = new double[262144];
        Array.Fill(pattern, 1.0 / 4096);
        pattern[0] = 16;
        pattern[^1] = 201 - 16 - (pattern.Length - 2) / 4096.0;
        var stroke = new Stroke(2) { Dashes = pattern, DashOffset = 8, Join = LineJoin.Bevel };
        var path = new PathBuilder().MoveTo(new(2, 8)).LineTo(new(end, 8)).Build();
        var pixels = painter.Draw(r => r.Stroke(path, stroke, Colors.White));
        Assert.AreEqual(RenderLimitKinds.Paths, painter.Result.ReducedBy);
        Assert.AreEqual(1f, pixels[8 * 200 + 120].W);
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void TheBound_DoesNotChangeThePlaceOfARectangle(PainterKind kind)
    {
        // Nine patterns around the rectangle. The bound from its four points leaves room for seventeen.
        var rect = new RectF64(2, 8.49971, 48, 24.49971);
        var builder = new PathBuilder().AddRect(rect);
        var path = builder.Build();
        var pattern = new double[16384];
        pattern[0] = 10;
        pattern[1] = 5;
        var stroke = new Stroke(2) { Dashes = pattern };
        using var painter = new TestPainter(kind, 64, 32);
        foreach (var y in new[] { 0.0001, 0.0, 0.0001 })
        {
            var matrix = Matrix3x2F64.CreateTranslation(0, y);
            var simple = painter.Draw(r => r.StrokeRect(rect, stroke, Colors.White, matrix));
            Assert.AreEqual(default, painter.Result);
            var kept = painter.Draw(r => r.Stroke(path, stroke, Colors.White, matrix));
            Assert.AreEqual(default, painter.Result);
            var copy = painter.Draw(r => r.Stroke(builder, stroke, Colors.White, matrix));
            Assert.AreEqual(default, painter.Result);
            const int probe = 9 * 64 + 5;
            Assert.AreEqual(simple[probe], kept[probe], $"Move {y}");
            Assert.IsTrue(simple.AsSpan().SequenceEqual(kept));
            Assert.IsTrue(simple.AsSpan().SequenceEqual(copy));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void SquareCap_ReachesTheFirstColumnOfTheTarget(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 64, 128);
        var rect = new RectF64(54, 54, 74, 74);
        var move = Matrix3x2F64.CreateTranslation(-84, 0);
        // The extra entries require a view for the dash count. Only the first dash reaches the ellipse.
        var pattern = new double[131072];
        pattern[0] = 2;
        pattern[1] = 64;
        pattern[^1] = 6;
        var stroke = new Stroke(20) { Join = LineJoin.Bevel, Cap = LineCap.Square, Dashes = pattern, DashOffset = -4.64 };
        var path = new PathBuilder().AddEllipse(rect).Build();
        var expected = painter.Draw(r => r.Stroke(path, stroke, Colors.White, move));
        var actual = painter.Draw(r => r.StrokeEllipse(rect, stroke, Colors.White, move));
        Assert.AreEqual(1f, expected[64 * 64].W);
        Assert.AreEqual(expected[64 * 64], actual[64 * 64]);
        Assert.AreEqual(default, painter.Result);
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void SquareCapsOfDashes_CanReachPastTheSideOfAnEllipse(PainterKind kind)
    {
        var stroke = new Stroke(20) { Join = LineJoin.Bevel, Cap = LineCap.Square, Dashes = [2, 100], DashOffset = -4.64 };
        var rect = new RectF64(54, 54, 74, 74);
        using var painter = new TestPainter(kind, 256, 256);
        var options = new RenderOptions { Background = Colors.Transparent };
        var before = painter.Draw(Record(false, false), options);
        var after = painter.Draw(Record(true, false), options);
        var path = painter.Draw(Record(false, true), options);
        const int probe = 64 * 256 + 84;
        Assert.AreEqual(0.5f, path[probe].W);
        Assert.AreEqual(path[probe], before[probe]);
        Assert.AreEqual(before[probe], after[probe]);

        PictureRecorder Record(bool grow, bool asPath)
        {
            var recorder = new PictureRecorder();
            using (recorder.Layer(0.5))
            {
                if (asPath)
                {
                    recorder.Stroke(new PathBuilder().AddEllipse(rect).Build(), stroke, Colors.White);
                }
                else
                {
                    recorder.StrokeEllipse(rect, stroke, Colors.White);
                }
                recorder.FillRect(new(1, 1, 2, 2), Colors.Red);
                if (grow)
                {
                    recorder.FillRect(new(150, 150, 151, 151), Colors.Red);
                }
            }
            return recorder;
        }
    }

    // The turns at the right decide whether a gap at the left is drawn.
    private static (GeometryPath Path, Stroke Stroke) CreateDensePath()
    {
        var builder = new PathBuilder().MoveTo(new(0, 8)).LineTo(new(250, 8));
        for (var i = 0; i < 1200; i++)
        {
            builder.LineTo(new(250, i % 2 == 0 ? 248 : 8));
        }
        var path = builder.LineTo(new(1024, 8)).Build();
        var stroke = new Stroke(2) { Join = LineJoin.Bevel, Dashes = [1, 1] };
        return (path, stroke);
    }

    // With a wide clip these lines stay inside. With a narrower one each return costs another pattern.
    private static (GeometryPath Path, Stroke Stroke) CreateReturningPath()
    {
        var builder = new PathBuilder().MoveTo(new(0, 8));
        for (var i = 0; i < 70; i++)
        {
            builder.LineTo(new(128, 8)).LineTo(new(176, 8));
        }
        var path = builder.LineTo(new(40000, 8)).Build();
        var dashes = new double[4096];
        dashes[0] = 4;
        dashes[1] = 508;
        var stroke = new Stroke(2) { Join = LineJoin.Bevel, Dashes = dashes };
        return (path, stroke);
    }
}
