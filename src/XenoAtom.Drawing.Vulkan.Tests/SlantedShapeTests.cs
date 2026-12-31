using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Turned and slanted shapes: where they are cut must not depend on what is around them.</summary>
[TestClass]
[TestCategory("Part3")]
public sealed class SlantedShapeTests
{
    private const int Width = 96;
    private const int Height = 80;

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AShape_IsTheSameInAWiderLayerAndInAnArea(PainterKind kind)
    {
        // The page of a layer, the redrawn area and the clips end at bounds. In a slanted space, a pixel that touches both a shape and its clip can be outside of
        // what the two have in common, and the formula of a sharp corner gives something beside it. If a page then ends somewhere else, the pixel changes.
        using var painter = new TestPainter(kind, Width, Height);
        var error = kind == PainterKind.Cpu ? 0 : 0.004f; // A page moves the shapes, which rounds the numbers of the shader in another way
        var random = new RandomNumbers(9);
        PictureRecorder before = new(), after = new();
        for (var i = 0; i < 900; i++)
        {
            var (kindOfShape, isPicture, slant) = (i % 7, i % 4 == 3, i % 3);
            var options = (i % 8) switch
            {
                0 or 4 => default,
                1 or 5 => new LayerOptions { Opacity = 0.75f },
                2 => new LayerOptions { Filter = new MergeFilter(LayerFilter.Source, new OffsetFilter(new(2.5, 1)) { Region = new(-9, -6, 12, 5) }) },
                6 => new LayerOptions { Filter = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.5)) { Input = new ColorMatrixFilter(ColorMatrix.CreateSaturation(0.5)) { BlendSpace = BlendSpace.EncodedSrgb } } },
                _ => new LayerOptions { BlendMode = BlendMode.Multiply },
            };
            var matrix = slant switch { 0 => Matrix3x2F64.Identity, 1 => new(1, 0, Math.Tan(random.Next(0, 1.1)), 1, 0, 0), _ => new(1, 0, random.Next(5, 35), 1, 0, 0) };
            var outer = Matrix3x2F64.CreateRotation(random.Next(0, Math.Tau)) * Matrix3x2F64.CreateTranslation(random.Next(48, 49), random.Next(40, 41));
            var own = random.NextInt(3) switch { 0 => new(1, 0, random.Next(0, 3), 1, 0, 0), 1 => new(1, 0, random.Next(4, 24), 1, 0, 0), _ => Matrix3x2F64.Identity };
            var rect = new RectF64(random.Next(-13, -8), random.Next(-9, -4), random.Next(0, 8), random.Next(0, 6));
            var left = own.Transform(new PointF64(rect.Left + rect.Width * random.Next(0, 0.9), rect.Top)).X;
            var clip = new RectF64(left, rect.Top + rect.Height * random.Next(0, 0.9), left + 90, 20);
            var blur = random.Next(0.05, 2);
            var hasClip = random.NextInt(4) != 0;
            var hasClipAroundGroup = hasClip && random.NextInt(3) == 0;
            if (random.NextInt(2) == 0)
            {
                // The recorder of the inner space knows nothing of the outer one, such as the size of its pixels.
                outer = Matrix3x2F64.CreateScale(random.Next(0.4, 2)) * outer;
            }
            else
            {
                (matrix, outer) = (matrix * outer, Matrix3x2F64.Identity);
            }
            Record(before, isWider: false);
            Record(after, isWider: true);
            var area = GetChanges(before, after);
            var part = Rect32.FromSize(random.NextInt(Width - 40), random.NextInt(Height - 20), 1 + random.NextInt(40), 1 + random.NextInt(20));

            var background = new RenderOptions { Background = Colors.White };
            Vector4[] narrow = painter.Draw(before, background), wide = painter.Draw(after, background), inArea = painter.Draw(after, background with { Area = part });
            for (var j = 0; j < wide.Length; j++)
            {
                var (x, y) = (j % Width, j / Width);
                var message = $"Picture {i}, pixel {x}, {y}";
                if (!RedrawRenderingTests.Contains(area, x, y))
                {
                    Assert.IsLessThanOrEqualTo(error, Vector4.Distance(narrow[j], wide[j]), $"{message}, in a wider layer");
                }
                if (part.Contains(new Point32(x, y)))
                {
                    Assert.IsLessThanOrEqualTo(error, Vector4.Distance(wide[j], inArea[j]), $"{message}, in an area");
                }
            }

            void Record(PictureRecorder recorder, bool isWider)
            {
                recorder.Clear();
                if (isPicture)
                {
                    var inner = new PictureRecorder();
                    AddShape(inner, hasClip && !hasClipAroundGroup);
                    if (hasClipAroundGroup)
                    {
                        AddOther(inner, isWider);
                        var group = inner.Finish();
                        using var scope = inner.Clip(clip);
                        inner.Draw(group);
                    }
                    inner.Draw(inner.Finish(), matrix);
                    recorder.Draw(inner.Finish(), outer);
                    if (isWider)
                    {
                        recorder.FillRect(new(1, 1, 3, 3), Colors.Blue);
                    }
                    return;
                }
                using var space = recorder.Layer(default, outer);
                using var layer = recorder.Layer(options, matrix);
                using var clipOfGroup = hasClipAroundGroup ? recorder.Clip(clip) : default;
                using var groupInClip = hasClipAroundGroup ? recorder.Layer(0.8) : default;
                AddShape(recorder, hasClip && !hasClipAroundGroup);
                AddOther(recorder, isWider);
            }

            // One keeps the layer from giving its opacity to the shape, and one makes it larger.
            void AddOther(PictureRecorder recorder, bool isWider)
            {
                recorder.FillRect(RectF64.FromSize(rect.Left, rect.Top, 0.01, 0.01), Colors.Lime);
                if (isWider)
                {
                    recorder.FillRect(new(-60, -30, 60, -25), Colors.Blue);
                }
            }

            void AddShape(PictureRecorder recorder, bool isClipped)
            {
                using var scope = isClipped ? recorder.Clip(clip) : default;
                switch (kindOfShape)
                {
                    case 0:
                        recorder.FillRect(rect, Colors.Red, own);
                        break;
                    case 1:
                        recorder.FillEllipse(rect, Colors.Red, own);
                        break;
                    case 2:
                        recorder.FillRoundedRect(new(rect, 2), Colors.Red, own);
                        break;
                    case 3:
                        recorder.Fill(new PathBuilder().AddPolygon(rect.TopLeft, new(rect.Right, rect.Top), rect.BottomRight, new(rect.Left, rect.Bottom)).Build(), Colors.Red, own);
                        break;
                    case 4:
                        recorder.StrokeRect(rect, new Stroke(0.6), Colors.Red, own);
                        break;
                    default:
                        recorder.DrawShadow(rect, new Shadow { Color = Colors.Red, Blur = blur, IsInner = kindOfShape == 6 }, own);
                        break;
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AWiderLayer_DoesNotChangeItsSlantedShadow(PainterKind kind)
    {
        // A pixel beside what the shadow and its clip have in common shows a part of both. It is also in the content of a filter.
        using var painter = new TestPainter(kind, Width, Height);
        LayerOptions[] layers =
        [
            new() { Opacity = 0.75 },
            new() { BlendMode = BlendMode.DestinationOut },
            new() { ColorMatrix = ColorMatrix.CreateBrightness(0.7) },
            new() { Blur = 0.25 },
            new() { Filter = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.7)) },
            new() { Filter = new DropShadowFilter(new(2, 0), 0.25, Colors.Blue) },
        ];
        for (var i = 0; i < layers.Length; i++)
        {
            Vector4[] narrow = painter.Draw(Record(layers[i], isWider: false)), wide = painter.Draw(Record(layers[i], isWider: true));
            const int pixel = 30 * Width + 42;
            Assert.AreNotEqual(layers[i].BlendMode == BlendMode.DestinationOut ? 1 : 0, wide[pixel].W, 0.02f, $"Layer {i}");
            for (var j = 0; j < wide.Length; j++)
            {
                Assert.IsLessThanOrEqualTo(0.004f, Vector4.Distance(narrow[j], wide[j]), $"Layer {i}, pixel {j % Width}, {j / Width}: {narrow[j]} and {wide[j]}");
            }
        }

        static PictureRecorder Record(in LayerOptions options, bool isWider)
        {
            var recorder = new PictureRecorder();
            if (options.BlendMode == BlendMode.DestinationOut)
            {
                recorder.FillRect(new(0, 0, Width, Height), Colors.White);
            }
            using var layer = recorder.Layer(options, new Matrix3x2F64(1, 0, 50, 1, 50, 30.4));
            using (recorder.Clip(new RectF64(-100, 0, 100, 10)))
            {
                recorder.DrawShadow(new RectF64(0, -1, 20, 2), new Shadow { Color = Colors.White, Blur = 0.02 });
            }
            recorder.FillRect(new(1, 3, 4, 4), Colors.Teal);
            if (isWider)
            {
                recorder.FillRect(new(-30, 3, -29, 4), Colors.Red); // The matrix moves it to the right of the target
            }
            return recorder;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AShadowThatEndsWithAPixel_DoesNotDependOnThePage(PainterKind kind)
    {
        // The left side of its bounds is 40 in the target. On a page that starts at 39, the rounding makes it a little less than 1.
        using var painter = new TestPainter(kind, Width, Height);
        PictureRecorder before = Record(isWider: false), after = Record(isWider: true);
        const int pixel = 30 * Width + 39;
        Assert.AreEqual(0, painter.Draw(before)[pixel].W);
        Assert.AreEqual(0, painter.Draw(after)[pixel].W);
        Assert.AreEqual(0, painter.Draw(after, new() { Background = default(Color), Area = new Rect32(39, 30, 45, 31) })[pixel].W);

        static PictureRecorder Record(bool isWider)
        {
            var recorder = new PictureRecorder();
            using var layer = recorder.Layer(0.75f);
            recorder.DrawShadow(new RectF64(0, 0, 20, 2), new Shadow { Color = Colors.White, Blur = 0.02 }, new Matrix3x2F64(1, 0, 40, 1, 41.23, 30.4));
            recorder.FillRect(new(39, 50, 42, 55), Colors.Teal);
            if (isWider)
            {
                recorder.FillRect(new(0, 50, 5, 55), Colors.Red);
            }
            return recorder;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AShape_HasNearlyItsExactArea(PainterKind kind)
    {
        // The formula of a shape is not exact next to a corner, and less so the sharper it is. A path has no such error, but it loses a little of a curve.
        const int size = 64, steps = 48;
        using var painter = new TestPainter(kind, size, size);
        var random = new RandomNumbers(3);
        for (var i = 0; i < 400; i++)
        {
            var (kindOfShape, isSharp) = (i % 4, i % 4 == 0);
            var angle = double.DegreesToRadians(random.Next(isSharp ? 3 : 10, 90));
            var matrix = new Matrix3x2F64(1, 0, Math.Cos(angle), Math.Sin(angle), 0, 0) * Matrix3x2F64.CreateRotation(random.Next(0, Math.Tau))
                * Matrix3x2F64.CreateTranslation(random.Next(32, 33), random.Next(32, 33));
            var least = isSharp ? 1 : 5;
            double width = random.Next(least, 11), height = random.Next(least, 11), radius = random.Next(0, 4), stroke = random.Next(0.5, 2 * radius + 1);
            var rect = new RectF64(-width, -height, width, height);
            var rasterizer = new ReferenceRasterizer();
            var recorder = new PictureRecorder();
            switch (kindOfShape)
            {
                case 0:
                    recorder.FillRect(rect, Colors.White, matrix);
                    AddContour(rect, 0, 0, isReversed: false);
                    break;
                case 1:
                    recorder.FillRoundedRect(new(rect, radius), Colors.White, matrix);
                    AddContour(rect, radius, radius, isReversed: false);
                    break;
                case 2:
                    recorder.FillEllipse(rect, Colors.White, matrix);
                    AddContour(rect, width, height, isReversed: false);
                    break;
                default:
                    radius += 0.01; // A corner without a radius stays sharp
                    recorder.StrokeRoundedRect(new(rect, radius), new Stroke(stroke), Colors.White, matrix);
                    AddContour(rect.Inflate(stroke / 2), radius + stroke / 2, radius + stroke / 2, isReversed: false);
                    AddContour(rect.Inflate(-stroke / 2), Math.Max(radius - stroke / 2, 0), Math.Max(radius - stroke / 2, 0), isReversed: true);
                    break;
            }
            var expected = rasterizer.Rasterize(new(0, 0, size, size), FillRule.NonZero);
            var actual = painter.Draw(recorder, new() { Background = default(Color) });
            for (var j = 0; j < actual.Length; j++)
            {
                Assert.AreEqual(expected[j % size, j / size], actual[j].W, isSharp ? 0.11 : 0.15,
                    $"Shape {i} of kind {kindOfShape} with {double.RadiansToDegrees(angle)} degrees, radius {radius}, stroke {stroke}, pixel {j % size}, {j / size}");
            }

            void AddContour(RectF64 rect, double radiusX, double radiusY, bool isReversed)
            {
                var points = new PointF64[4 * (steps + 1)];
                for (var j = 0; j < points.Length; j++)
                {
                    var (corner, step) = (j / (steps + 1), j % (steps + 1));
                    var (y, x) = Math.SinCos((corner + step / (double)steps) * Math.PI / 2);
                    points[j] = matrix.Transform(new PointF64(
                        corner is 0 or 3 ? rect.Right + radiusX * (x - 1) : rect.Left + radiusX * (x + 1),
                        corner < 2 ? rect.Bottom + radiusY * (y - 1) : rect.Top + radiusY * (y + 1)));
                }
                if (isReversed)
                {
                    points.AsSpan().Reverse();
                }
                rasterizer.AddContour(points);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AShapeBesideTheBoundsOfItsPicture_IsDrawn(PainterKind kind)
    {
        // The clip and the shadow have little in common, and a pixel that touches both is far to the left of it. Neither the end of the target nor the bounds of
        // a picture may leave it out.
        const int x = 42, y = 30;
        foreach (var width in (ReadOnlySpan<int>)[49, 48, 46])
        {
            using var painter = new TestPainter(kind, width, 64);
            var alpha = painter.Draw(Record(isWider: true, isNested: false))[y * width + x].W;
            Assert.IsGreaterThan(0.05f, alpha);
            Assert.AreEqual(alpha, painter.Draw(Record(isWider: false, isNested: false))[y * width + x].W, $"{width} pixels wide");
            Assert.AreEqual(alpha, painter.Draw(Record(isWider: false, isNested: true))[y * width + x].W, $"{width} pixels wide, in another picture");
            Assert.AreEqual(alpha, painter.Draw(Record(isWider: false, isNested: true), new() { Background = default(Color), Area = new Rect32(40, 30, 44, 31) })[y * width + x].W,
                $"{width} pixels wide, in another picture and in an area");
        }
        Assert.IsTrue(RedrawRenderingTests.Contains(GetChanges(new(), Record(isWider: false, isNested: true)), x, y));

        static PictureRecorder Record(bool isWider, bool isNested)
        {
            var recorder = new PictureRecorder();
            using (recorder.Clip(new RectF64(-100, 0, 100, 10)))
            {
                recorder.DrawShadow(new RectF64(0, -1, 20, 2), new Shadow { Color = Colors.White, Blur = 0.02 });
            }
            if (isWider)
            {
                recorder.FillRect(new(-30, 3, -29, 4), Colors.Red);
            }
            recorder.Draw(recorder.Finish(), new(1, 0, 50, 1, 50, 30.4));
            if (isNested)
            {
                recorder.Draw(recorder.Finish());
            }
            return recorder;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ARoundingError_DoesNotDecideHowAShapeIsDrawn(PainterKind kind)
    {
        // A layer with one shape gives it its matrix, and one with two does not. So the numbers of the same shape differ in their last bits, and with a usual angle
        // or radius, these must not make a path of it.
        const int size = 64;
        var turn = Matrix3x2F64.CreateRotation(Math.PI / 4);
        using var painter = new TestPainter(kind, size, size);
        Check("30 degrees", 3, new(1, 0, Math.Sqrt(3), 1, 0, 0), turn);
        Check("60 degrees", 0, new(1, 0, 0.5, Math.Sqrt(0.75), 0, 0), Matrix3x2F64.CreateScale(1.4));
        Check("A radius of 1.5 pixels", 1, new(1.5, 0, 1.5, 1.5, 0, 0), Matrix3x2F64.CreateScale(1.4));

        void Check(string name, double radius, Matrix3x2F64 own, Matrix3x2F64 layer)
        {
            Assert.IsTrue(layer.TryInvert(out var inverse));
            var options = new RenderOptions { Background = default(Color), Transform = inverse * Matrix3x2F64.CreateTranslation(32.3, 32.5) };
            Vector4[] alone = painter.Draw(Record(isAlone: true), options), beside = painter.Draw(Record(isAlone: false), options);
            for (var i = 0; i < alone.Length; i++)
            {
                Assert.AreEqual(alone[i].W, beside[i].W, 0.004f, $"{name}, pixel {i % size}, {i / size}");
            }

            PictureRecorder Record(bool isAlone)
            {
                var recorder = new PictureRecorder();
                using var scope = recorder.Layer(default, layer);
                recorder.FillRoundedRect(new(new(-9, -7, 9, 7), radius), Colors.White, own);
                if (!isAlone)
                {
                    recorder.FillRect(new(100, 100, 101, 101), Colors.Red);
                }
                return recorder;
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AStrokeWithoutAHole_IsAFilledShape(PainterKind kind)
    {
        const int size = 48;
        using var painter = new TestPainter(kind, size, size);
        var matrix = new Matrix3x2F64(1, 0, 0.6, 0.8, 24.3, 24.5);
        var stroke = painter.Draw(r => r.StrokeEllipse(new(-4, -4, 4, 4), new Stroke(8), Colors.White, matrix));
        var fill = painter.Draw(r => r.FillEllipse(new(-8, -8, 8, 8), Colors.White, matrix));
        for (var i = 0; i < fill.Length; i++)
        {
            Assert.AreEqual(fill[i].W, stroke[i].W, 0.004f, $"Pixel {i % size}, {i / size}");
        }
    }

    [TestMethod]
    public void AngleAndCorners_DecideInBothRenderersWhetherAShapeIsAPath()
    {
        var view = new Rect32(0, 0, 96, 96);
        var options = CellFrameOptions.Create(Matrix3x2F64.Identity, view, BlendSpace.Linear, false, 0, default);
        var (cpu, gpu, recorder) = (new CellFrame(CellLimits.Default), new FrameBuilder(new TileCache(new())), new PictureRecorder());
        var rect = new RectF64(-10, -8, 10, 8);
        foreach (var sign in (ReadOnlySpan<int>)[-1, 1])
        {
            foreach (var degrees in (ReadOnlySpan<int>)[29, 31, 45, 59, 61, 90])
            {
                var (y, x) = Math.SinCos(double.DegreesToRadians(degrees));
                var matrix = new Matrix3x2F64(sign, 0, x, y, 48, 48);
                bool sharp = degrees > 60, round = degrees > 30;
                Check("a rectangle", r => r.FillRect(rect, Colors.White, matrix), sharp);
                Check("one sharp corner", r => r.FillRoundedRect(new(rect, 5, 5, 0, 5), Colors.White, matrix), sharp);
                Check("a small corner at the bottom", r => r.FillRoundedRect(new(rect, 5, 5, 5, 1.4), Colors.White, matrix), sharp);
                Check("a small corner at the top", r => r.FillRoundedRect(new(rect, 5, 1, 5, 5), Colors.White, matrix), sharp);
                Check("one small radius", r => r.FillRoundedRect(new(rect, new SizeF64(2, 1)), Colors.White, matrix), sharp);
                Check("round corners", r => r.FillRoundedRect(new(rect, 1.6), Colors.White, matrix), round);
                Check("an outline that is sharp inside", r => r.StrokeRoundedRect(new(rect, 2.4), new Stroke(2), Colors.White, matrix), sharp);
                Check("an outline that is round inside", r => r.StrokeRoundedRect(new(rect, 2.6), new Stroke(2), Colors.White, matrix), round);
                Check("an outline without a hole", r => r.StrokeRoundedRect(new(rect, 2.4), new Stroke(16), Colors.White, matrix), round);
                Check("an ellipse", r => r.FillEllipse(rect, Colors.White, matrix), round);
                Check("a line", r => r.StrokeLine(new(-10, 0), new(10, 0), new Stroke(4), Colors.White, matrix), sharp);
                Check("a line with round ends", r => r.StrokeLine(new(-10, 0), new(10, 0), new Stroke(4) { Cap = LineCap.Round }, Colors.White, matrix), round);

                void Check(string name, Action<PictureRecorder> draw, bool isFormula)
                {
                    recorder.Clear();
                    draw(recorder);
                    cpu.Clear();
                    Assert.IsTrue(cpu.TryBuild(recorder.Content, options, view, false));
                    gpu.Build(recorder.Content, Matrix3x2F64.Identity, view, hasDepth: true);
                    Assert.AreEqual(isFormula ? 1 : 0, cpu.Shapes.Count, $"{name}, {degrees} degrees, without a GPU");
                    Assert.AreEqual(isFormula ? 1 : 0, gpu.Shapes.Count, $"{name}, {degrees} degrees, with a GPU");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AShapeWithAFarMiddle_IsTheSameInAnArea(PainterKind kind)
    {
        // The page of an area starts somewhere else, so the middle of the shape is nearer in it.
        const int width = 1536, height = 48;
        using var painter = new TestPainter(kind, width, height);
        var recorder = new PictureRecorder();
        var (y, x) = Math.SinCos(16 * Math.PI / 180);
        using (recorder.Layer(0.75f))
        {
            recorder.FillRoundedRect(new(new(-16380, -16380, 16380, 16380), 3), Colors.White, new Matrix3x2F64(x, -y, x, y, 32769, 24.25));
            recorder.FillRect(new(0, 0, 2, 2), Colors.Red);
        }
        var area = new Rect32(1250, 0, 1400, height);
        Vector4[] whole = painter.Draw(recorder), part = painter.Draw(recorder, new() { Background = default(Color), Area = area });
        var count = 0;
        for (var i = 0; i < whole.Length; i++)
        {
            if (area.Contains(new Point32(i % width, i / width)))
            {
                Assert.AreEqual(whole[i].W, part[i].W, 0.004f, $"Pixel {i % width}, {i / width}");
                count += whole[i].W > 0 ? 1 : 0;
            }
        }
        Assert.IsGreaterThan(3000, count);
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AShapeBesideTheBoundsOfItsPicture_IsDrawnAtEachScale(PainterKind kind)
    {
        // The picture is finished before anybody knows how large it is drawn. The left side of the shadow goes through the upper half of the pixel, and the clip
        // begins in its lower half. What they have in common begins 57 pixels to the right.
        const int width = 192, x = 59, y = 30, pixel = y * width + x;
        using var painter = new TestPainter(kind, width, 64);
        foreach (var scale in (ReadOnlySpan<double>)[0.1, 0.5, 0.6, 1, 3])
        {
            var recorder = new PictureRecorder();
            using (recorder.Clip(new RectF64(-1000, 0, 1000, 10)))
            {
                recorder.DrawShadow(new RectF64(0, -40, 300, 4), new Shadow { Color = Colors.White, Blur = 0.02 });
            }
            recorder.Draw(recorder.Finish(), new(1, 0, 100, 1, 0, 0));
            var picture = recorder.Finish();
            var matrix = new Matrix3x2F64(scale, 0, 0, scale, 116.5, 30.87);
            Assert.AreEqual(picture.Bounds, picture.OuterBounds);
            Assert.AreEqual(116.5, matrix.TransformBounds(picture.Bounds).Left, 0.5);
            recorder.Draw(picture, matrix);

            var alpha = painter.Draw(recorder)[pixel].W;
            Assert.IsGreaterThan(0.01f, alpha, $"Scale {scale}");
            Assert.AreEqual(alpha, painter.Draw(recorder, new() { Background = default(Color), Area = new Rect32(x, y, x + 1, y + 1) })[pixel].W, 1e-6f, $"Scale {scale}, in an area");
            Assert.AreEqual(Draw(isWider: true), Draw(isWider: false), 1e-6f, $"Scale {scale}, in a layer");
            Assert.IsTrue(RedrawRenderingTests.Contains(GetChanges(new(), recorder), x, y), $"Scale {scale}, in the changes");

            float Draw(bool isWider) => painter.Draw(r =>
            {
                using var layer = r.Layer(0.75);
                r.Draw(picture, matrix);
                r.FillRect(new(150, 45, 151, 46), Colors.Teal);
                if (isWider)
                {
                    r.FillRect(new(1, 45, 2, 46), Colors.Red);
                }
            })[pixel].W;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AShapeInTwoClipsOfASlantedLayer_IsInTheChanges(PainterKind kind)
    {
        // The recorder removes a layer with one shape, but what its clips have in common was cut in the space of the layer. It begins eight pixels to the right.
        const int x = 42, y = 30;
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        using (recorder.Layer(default, new Matrix3x2F64(1, 0, 50, 1, 50, 30.17)))
        using (recorder.Clip(new RectF64(-100, 0, 100, 10)))
        using (recorder.Clip(new RectF64(0, -1, 20, 2)))
        {
            recorder.FillRect(new(-100, -1, 100, 10), Colors.White);
        }
        Assert.AreEqual(PictureCommandKind.Rect, recorder.Content.Commands[0].Kind);

        var alpha = painter.Draw(recorder)[y * Width + x].W;
        Assert.IsGreaterThan(0.01f, alpha);
        Assert.AreEqual(alpha, painter.Draw(recorder, new() { Background = default(Color), Area = new Rect32(x, y, x + 1, y + 1) })[y * Width + x].W, 1e-6f);
        Assert.IsTrue(RedrawRenderingTests.Contains(GetChanges(new(), recorder), x, y));
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void UnitsOfAnySize_GiveTheSamePicture(PainterKind kind)
    {
        // A picture in small units, drawn large again. Its bounds must not have the room of a pixel in these units, or each of its layers would be as large as the target.
        const int size = 1024;
        using var painter = new TestPainter(kind, size, 32);
        foreach (var unit in (ReadOnlySpan<double>)[1, 1d / 2048, 3.5e-309])
        {
            var recorder = new PictureRecorder();
            using (recorder.Clip(new RectF64(8, 8, 24, 20)))
            {
                recorder.FillEllipse(new(8, 8, 24, 24), Colors.White);
            }
            recorder.Draw(recorder.Finish(), new(unit, unit, -unit, unit, 0, 0));
            var (picture, back) = (recorder.Finish(), new Matrix3x2F64(0.5 / unit, -0.5 / unit, 0.5 / unit, 0.5 / unit, 0, 0));
            var bounds = picture.GetBoundsInPixels(back);
            Assert.IsTrue(new RectF64(-16, -16, 48, 48).Contains(bounds) && bounds.Contains(new RectF64(8, 8, 24, 20)), $"Unit {unit}: {bounds}");
            for (var i = 0; i < 70; i++)
            {
                using var layer = recorder.Layer(0.75);
                recorder.Draw(picture, back);
                recorder.FillRect(new(12 + i, 28, 13 + i, 29), Colors.Teal);
            }
            var pixels = painter.Draw(recorder);
            Assert.AreEqual(RenderLimitKinds.None, painter.Result.OmittedBy, $"Unit {unit}");
            Assert.AreEqual(1, pixels[12 * size + 16].W, 0.001f, $"Unit {unit}");
            Assert.AreEqual(0, pixels[21 * size + 16].W, 0.001f, $"Unit {unit}, below the clip");
        }
    }

    private static PixelArea GetChanges(PictureRecorder before, PictureRecorder after)
    {
        var history = new RedrawHistory();
        history.Update(before, default);
        history.GetArea(new(Width, Height), 0);
        history.EndFrame(default);
        history.Update(after, default);
        return history.GetArea(new(Width, Height), 1);
    }
}
