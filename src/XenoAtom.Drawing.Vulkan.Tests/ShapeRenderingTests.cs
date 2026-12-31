using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Compares the shapes that both renderers compute from a few numbers with their exact coverage.</summary>
[TestClass]
[TestCategory("Part6")]
public sealed class ShapeRenderingTests
{
    private const int Width = 160;
    private const int Height = 120;

    private static readonly Rect32 s_view = new(0, 0, Width, Height);

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void Rects_AreExact(PainterKind kind)
    {
        foreach (var color in new[] { Color.FromLinear(1, 1, 1), Color.FromLinear(1, 1, 1, 0.5f) })
        {
            Check(0.0005, color, kind, random => (CreateRect(random, 0.1, 30), null, Matrix3x2F64.Identity));
            Check(0.0005, color, kind, random => (CreateRect(random, 2, 30), new Stroke(random.Next(0.2, 8)), Matrix3x2F64.Identity));
            Check(0.0005, color, kind, random => (CreateRect(random, 2, 30), null, Matrix3x2F64.CreateRotation(Math.PI / 2, new(80, 60))));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void TurnedRectsAndLines(PainterKind kind)
    {
        // Straight sides are exact, and corners are close.
        var white = Color.FromLinear(1, 1, 1);
        Check(0.04, white, kind, random => (CreateRect(random, 0.1, 30), null, CreateTurn(random)));
        Check(0.04, white, kind, random => (CreateRect(random, 2, 30), new Stroke(random.Next(0.2, 8)), CreateTurn(random)));
        Check(0.06, white, kind, random => (CreateRect(random, 2, 30), null, new Matrix3x2F64(1, 0.4, -0.7, 1.2, 40, -40)));
        foreach (var width in new[] { 0.25, 1, 5 })
        {
            Check(0.04, white, kind, random => (CreateLine(random), new Stroke(width), Matrix3x2F64.Identity));
            Check(0.04, white, kind, random => (CreateLine(random), new Stroke(width) { Cap = LineCap.Square }, Matrix3x2F64.Identity));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth, 0.25, 0.16)]
    [DataRow(PainterKind.GpuWithDepth, 0.5, 0.13)]
    [DataRow(PainterKind.GpuWithDepth, 1, 0.1)]
    [DataRow(PainterKind.GpuWithDepth, 1.5, 0.06)]
    [DataRow(PainterKind.GpuWithDepth, 3, 0.03)]
    [DataRow(PainterKind.GpuWithDepth, 10, 0.012)]
    [DataRow(PainterKind.GpuWithDepth, 40, 0.005)]
    [DataRow(PainterKind.Cpu, 0.25, 0.16)]
    [DataRow(PainterKind.Cpu, 0.5, 0.13)]
    [DataRow(PainterKind.Cpu, 1, 0.1)]
    [DataRow(PainterKind.Cpu, 1.5, 0.06)]
    [DataRow(PainterKind.Cpu, 3, 0.03)]
    [DataRow(PainterKind.Cpu, 10, 0.012)]
    [DataRow(PainterKind.Cpu, 40, 0.005)]
    public void RoundShapes_AreClose(PainterKind kind, double radius, double error)
    {
        var white = Color.FromLinear(1, 1, 1);
        Check(error, white, kind, random => (CreateEllipse(random, radius, radius), null, Matrix3x2F64.Identity));
        Check(error, white, kind, random => (CreateEllipse(random, radius, radius * 1.4), null, Matrix3x2F64.Identity));
        Check(error, white, kind, random => (CreateEllipse(random, radius, radius * 1.4), null, CreateTurn(random)));
        Check(error, white, kind, random => (CreateEllipse(random, radius, radius), new Stroke(Math.Min(radius, 3)), Matrix3x2F64.Identity));
        Check(error, white, kind, random => (new PathBuilder().AddRoundedRect(new(CreateBox(random, 42, 41), radius)).Build(), null, Matrix3x2F64.Identity));
        Check(error, white, kind, random => (new PathBuilder().AddRoundedRect(new(CreateBox(random, 42, 41), 0, radius, radius * 0.99, 40)).Build(), null, Matrix3x2F64.Identity));
        Check(error, white, kind, random => (CreateLine(random), new Stroke(radius * 2) { Cap = LineCap.Round }, Matrix3x2F64.Identity));
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void RoundedRects_MatchAfterATinyTurn(PainterKind kind)
    {
        // A tiny turn makes the shader use the general formula without moving a side by a whole step of a float.
        using var painter = new TestPainter(kind, Width, Height);
        // At (20, 14) the clip leaves 3/4 of the width and 3/8 of the height. Both sides of a thin shape can cut this one pixel.
        var box = new RectF64(20.25, 14.625, 72.875, 55.5);
        var clip = new RoundedRectF64(box, 0);
        Check(new(new(20.375, 14.75, 20.875, 50), 0.125), Matrix3x2F64.Identity, null, clip);
        Check(new(new(20.5, 14.25, 68, 14.875), 0.125), Matrix3x2F64.Identity, null, clip);
        var card = new RoundedRectF64(new(20.5, 14.75, 72.5, 55.25), 3);
        Check(card, Matrix3x2F64.Identity, null, new RoundedRectF64(box, 6));
        Check(card, Matrix3x2F64.Identity, null, new RoundedRectF64(new(20.25, 25.125, 20.875, 25.5), 0));

        var random = new RandomNumbers(3);
        for (var i = 0; i < 40; i++)
        {
            var rect = new RoundedRectF64(CreateBox(random, random.Next(0.1, 50), random.Next(0.1, 40)), random.Next(0, 20), random.Next(0, 3), 0, random.Next(0, 60));
            var scaleX = random.Next(0.3, 1.4) * ((i & 2) == 0 ? 1 : -1);
            var scaleY = random.Next(0.3, 1.4) * ((i & 4) == 0 ? 1 : -1);
            var stroke = new Stroke(random.Next(0.2, 6)) { Join = LineJoin.Round };
            var matrix = new Matrix3x2F64(scaleX, 0, 0, scaleY, scaleX < 0 ? Width - 3.3 : 3.3, scaleY < 0 ? Height - 5.8 : 5.8);
            Check(rect, matrix, i % 2 == 0 ? null : stroke, null);
        }

        void Check(RoundedRectF64 rect, Matrix3x2F64 matrix, Stroke? stroke, RoundedRectF64? cut)
        {
            var expected = Draw(1e-30);
            var pixels = Draw(0);
            if (cut.HasValue)
            {
                Assert.IsTrue(pixels.Any(static color => color.W is > 0 and < 1));
            }
            for (var pixel = 0; pixel < pixels.Length; pixel++)
            {
                // The compiler of a driver can round the last bits of the two formulas in different ways.
                var difference = Vector4.Abs(pixels[pixel] - expected[pixel]);
                Assert.IsTrue(Vector4.LessThanOrEqualAll(difference, new(1e-5f)), $"{rect.Rect}, pixel {pixel % Width}, {pixel / Width}: {pixels[pixel]} and not {expected[pixel]}");
            }

            Vector4[] Draw(double turn)
            {
                var recorder = new PictureRecorder();
                var transform = new Matrix3x2F64(matrix.M11, matrix.M11 * turn, -matrix.M22 * turn, matrix.M22, matrix.M31, matrix.M32);
                using (cut is { } bounds ? recorder.Clip(bounds) : default)
                {
                    if (stroke is { } outline)
                    {
                        recorder.StrokeRoundedRect(rect, outline, Colors.White, transform);
                    }
                    else
                    {
                        recorder.FillRoundedRect(rect, Colors.White, transform);
                    }
                }
                return painter.Draw(recorder);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void OneCorner_CanReachBeyondTheMiddle(PainterKind kind)
    {
        var rect = new RoundedRectF64(new(10, 10, 110, 110), 90, 0, 0, 0);
        var path = new PathBuilder().AddRoundedRect(rect).Build();
        Check(0.01, Color.FromLinear(1, 1, 1), kind, _ => (path, null, Matrix3x2F64.Identity));
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, 1e-50)]
    [DataRow(PainterKind.Gpu, 1e50)]
    [DataRow(PainterKind.Cpu, 1e-50)]
    [DataRow(PainterKind.Cpu, 1e50)]
    public void Radius_IsScaledBeforeItBecomesAFloat(PainterKind kind, double scale)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        recorder.FillEllipse(new(0, 0, 80 / scale, 80 / scale), Colors.White, Matrix3x2F64.CreateScale(scale));
        var pixels = painter.Draw(recorder);
        Assert.AreEqual(0, pixels[2 * Width + 2].X);
        Assert.AreEqual(1, pixels[40 * Width + 40].X);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void MiterWithoutAValue_GivesTheSameCornersAsTheStroker(PainterKind kind)
    {
        var path = new PathBuilder().AddRect(new(10, 10, 110, 110)).Build();
        var stroke = new Stroke(8) { MiterLimit = double.NaN };
        Check(0.002, Color.FromLinear(1, 1, 1), kind, _ => (path, stroke, Matrix3x2F64.Identity));
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ShapesWithoutAFormula_AreDrawnAsPaths(PainterKind kind)
    {
        // The lines of a curve can be this far away from it.
        var error = PathFlattener.DefaultTolerance;
        var white = Color.FromLinear(1, 1, 1);
        Check(error, white, kind, random => (CreateEllipse(random, 40, 20), new Stroke(4), Matrix3x2F64.Identity));
        Check(0.02, white, kind, random => (CreateRect(random, 10, 30), new Stroke(6) { Join = LineJoin.Bevel }, Matrix3x2F64.Identity));
        Check(0.02, white, kind, random => (CreateRect(random, 10, 30), new Stroke(6) { Join = LineJoin.Miter, MiterLimit = 1 }, Matrix3x2F64.Identity));
        Check(0.02, white, kind, random => (CreateLine(random), new Stroke(3) { Dashes = [7, 5] }, Matrix3x2F64.Identity));

        // Too large for the numbers of the shader.
        Check(error, white, kind, _ => (new PathBuilder().AddEllipse(new(-1e6, 40, 1e6, 2e6)).Build(), null, Matrix3x2F64.Identity));
        Check(0.02, white, kind, _ => (new PathBuilder().MoveTo(new(-1e7, -1e7)).LineTo(new(1e7, 1.0001e7)).Build(), new Stroke(3), Matrix3x2F64.Identity));
        Check(0.0005, white, kind, _ => (new PathBuilder().AddRect(new(-1e9, 40.25, 100.5, 1e9)).Build(), null, Matrix3x2F64.Identity));
    }

    private static GeometryPath CreateRect(RandomNumbers random, double min, double max) => new PathBuilder().AddRect(CreateBox(random, random.Next(min, max), random.Next(min, max))).Build();

    private static GeometryPath CreateEllipse(RandomNumbers random, double radiusX, double radiusY) => new PathBuilder().AddEllipse(CreateBox(random, radiusX, radiusY)).Build();

    private static GeometryPath CreateLine(RandomNumbers random)
        => new PathBuilder().MoveTo(new(random.Next(20, 140), random.Next(20, 100))).LineTo(new(random.Next(20, 140), random.Next(20, 100))).Build();

    private static Matrix3x2F64 CreateTurn(RandomNumbers random) => Matrix3x2F64.CreateRotation(random.Next(0, 6), new(80, 60));

    private static RectF64 CreateBox(RandomNumbers random, double radiusX, double radiusY)
    {
        var center = new PointF64(random.Next(60, 100), random.Next(50, 70));
        return new(center.X - radiusX, center.Y - radiusY, center.X + radiusX, center.Y + radiusY);
    }

    private static void Check(double error, Color color, PainterKind kind, Func<RandomNumbers, (GeometryPath Path, Stroke? Stroke, Matrix3x2F64 Matrix)> create)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(1);
        for (var i = 0; i < 6; i++)
        {
            var (path, stroke, matrix) = create(random);
            var recorder = new PictureRecorder();
            var lines = new LineRecorder();
            if (stroke is { } outline)
            {
                recorder.Stroke(path, outline, color, matrix);
                PathStroker.Stroke(path, outline, matrix, 0.001, ref lines);
            }
            else
            {
                recorder.Fill(path, color, matrix);
                PathFlattener.Flatten(path, matrix, 0.001, ref lines);
            }
            var pixels = painter.Draw(recorder);
            var expected = lines.ToRasterizer().Rasterize(s_view, FillRule.NonZero);
            for (var pixel = 0; pixel < pixels.Length; pixel++)
            {
                var coverage = (float)expected[pixel % Width, pixel / Width];
                Assert.IsLessThanOrEqualTo(error, Vector4.Abs(pixels[pixel] - color.ToPremultiplied() * coverage).X, $"Shape {i}, pixel {pixel % Width}, {pixel / Width}: {pixels[pixel]} with a coverage of {coverage}");
            }
        }
    }
}
