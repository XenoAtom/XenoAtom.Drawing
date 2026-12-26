using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Turned and slanted shapes: where they are cut must not depend on what is around them.</summary>
[TestClass]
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
        for (var i = 0; i < 700; i++)
        {
            var (kindOfShape, isPicture, slant) = (i % 7, i % 4 == 3, i % 3);
            var options = (i % 8) switch
            {
                0 or 4 => default,
                1 or 5 => new LayerOptions { Opacity = 0.75f },
                6 => new LayerOptions { Filter = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.5)) { Input = new ColorMatrixFilter(ColorMatrix.CreateSaturation(0.5)) { Space = BlendSpace.EncodedSrgb } } },
                _ => new LayerOptions { BlendMode = BlendMode.Multiply },
            };
            var matrix = slant switch { 0 => Matrix3x2F64.Identity, 1 => new(1, 0, Math.Tan(random.Next(0, 1.1)), 1, 0, 0), _ => new(1, 0, random.Next(5, 35), 1, 0, 0) }
                * Matrix3x2F64.CreateRotation(random.Next(0, Math.Tau)) * Matrix3x2F64.CreateTranslation(random.Next(48, 49), random.Next(40, 41));
            var own = random.NextInt(3) switch { 0 => new(1, 0, random.Next(0, 3), 1, 0, 0), 1 => new(1, 0, random.Next(4, 24), 1, 0, 0), _ => Matrix3x2F64.Identity };
            var rect = new RectF64(random.Next(-13, -8), random.Next(-9, -4), random.Next(0, 8), random.Next(0, 6));
            var left = own.Transform(new PointF64(rect.Left + rect.Width * random.Next(0, 0.9), rect.Top)).X;
            var clip = new RectF64(left, rect.Top + rect.Height * random.Next(0, 0.9), left + 90, 20);
            var blur = random.Next(0.05, 2);
            var hasClip = random.NextInt(4) != 0;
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
                    AddShape(inner);
                    recorder.Draw(inner.Finish(), matrix);
                    if (isWider)
                    {
                        recorder.FillRect(new(1, 1, 3, 3), Colors.Blue);
                    }
                    return;
                }
                using var layer = recorder.Layer(options, matrix);
                AddShape(recorder);
                recorder.FillRect(RectF64.FromSize(rect.Left, rect.Top, 0.01, 0.01), Colors.Lime);
                if (isWider)
                {
                    recorder.FillRect(new(-60, -30, 60, -25), Colors.Blue);
                }
            }

            void AddShape(PictureRecorder recorder)
            {
                using var scope = hasClip ? recorder.Clip(clip) : default;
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

    private static PixelArea GetChanges(PictureRecorder before, PictureRecorder after)
    {
        var history = new RedrawHistory();
        history.Update(before, default);
        history.GetArea(new(Width, Height), 0);
        history.EndFrame();
        history.Update(after, default);
        return history.GetArea(new(Width, Height), 1);
    }
}
