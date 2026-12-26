using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Compares the shapes that the shader computes from a few numbers with their exact coverage.</summary>
[TestClass]
public sealed class ShapeRenderingTests
{
    private const int Width = 160;
    private const int Height = 120;

    private static readonly Rect32 s_view = new(0, 0, Width, Height);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Rects_AreExact(bool hasDepth)
    {
        foreach (var color in new[] { Color.FromLinear(1, 1, 1), Color.FromLinear(1, 1, 1, 0.5f) })
        {
            Check(0.0005, color, hasDepth, random => (CreateRect(random, 0.1, 30), null, Matrix3x2F64.Identity));
            Check(0.0005, color, hasDepth, random => (CreateRect(random, 2, 30), new Stroke(random.Next(0.2, 8)), Matrix3x2F64.Identity));
            Check(0.0005, color, hasDepth, random => (CreateRect(random, 2, 30), null, Matrix3x2F64.CreateRotation(Math.PI / 2, new(80, 60))));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TurnedRectsAndLines(bool hasDepth)
    {
        // Straight sides are exact, and corners are close.
        var white = Color.FromLinear(1, 1, 1);
        Check(0.04, white, hasDepth, random => (CreateRect(random, 0.1, 30), null, CreateTurn(random)));
        Check(0.04, white, hasDepth, random => (CreateRect(random, 2, 30), new Stroke(random.Next(0.2, 8)), CreateTurn(random)));
        Check(0.06, white, hasDepth, random => (CreateRect(random, 2, 30), null, new Matrix3x2F64(1, 0.4, -0.7, 1.2, 40, -40)));
        foreach (var width in new[] { 0.25, 1, 5 })
        {
            Check(0.04, white, hasDepth, random => (CreateLine(random), new Stroke(width), Matrix3x2F64.Identity));
            Check(0.04, white, hasDepth, random => (CreateLine(random), new Stroke(width) { Cap = LineCap.Square }, Matrix3x2F64.Identity));
        }
    }

    [TestMethod]
    [DataRow(0.25, 0.16)]
    [DataRow(0.5, 0.13)]
    [DataRow(1, 0.1)]
    [DataRow(1.5, 0.06)]
    [DataRow(3, 0.03)]
    [DataRow(10, 0.012)]
    [DataRow(40, 0.005)]
    public void RoundShapes_AreClose(double radius, double error)
    {
        var white = Color.FromLinear(1, 1, 1);
        Check(error, white, true, random => (CreateEllipse(random, radius, radius), null, Matrix3x2F64.Identity));
        Check(error, white, true, random => (CreateEllipse(random, radius, radius * 1.4), null, Matrix3x2F64.Identity));
        Check(error, white, true, random => (CreateEllipse(random, radius, radius * 1.4), null, CreateTurn(random)));
        Check(error, white, true, random => (CreateEllipse(random, radius, radius), new Stroke(Math.Min(radius, 3)), Matrix3x2F64.Identity));
        Check(error, white, true, random => (new PathBuilder().AddRoundedRect(new(CreateBox(random, 42, 41), radius)).Build(), null, Matrix3x2F64.Identity));
        Check(error, white, true, random => (new PathBuilder().AddRoundedRect(new(CreateBox(random, 42, 41), 0, radius, radius * 0.99, 40)).Build(), null, Matrix3x2F64.Identity));
        Check(error, white, true, random => (CreateLine(random), new Stroke(radius * 2) { Cap = LineCap.Round }, Matrix3x2F64.Identity));
    }

    [TestMethod]
    public void OneCorner_CanReachBeyondTheMiddle()
    {
        var rect = new RoundedRectF64(new(10, 10, 110, 110), 90, 0, 0, 0);
        var path = new PathBuilder().AddRoundedRect(rect).Build();
        Check(0.01, Color.FromLinear(1, 1, 1), true, _ => (path, null, Matrix3x2F64.Identity));
    }

    [TestMethod]
    [DataRow(1e-50)]
    [DataRow(1e50)]
    public void Radius_IsScaledBeforeItBecomesAFloat(double scale)
    {
        using var target = new GpuTarget(Width, Height);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var recorder = new PictureRecorder();
        recorder.FillEllipse(new(0, 0, 80 / scale, 80 / scale), Colors.White, Matrix3x2F64.CreateScale(scale));
        var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        Assert.AreEqual(0, pixels[2 * Width + 2].X);
        Assert.AreEqual(1, pixels[40 * Width + 40].X);
    }

    [TestMethod]
    public void MiterWithoutAValue_GivesTheSameCornersAsTheStroker()
    {
        var path = new PathBuilder().AddRect(new(10, 10, 110, 110)).Build();
        var stroke = new Stroke(8) { MiterLimit = double.NaN };
        Check(0.002, Color.FromLinear(1, 1, 1), false, _ => (path, stroke, Matrix3x2F64.Identity));
    }

    [TestMethod]
    public void ShapesWithoutAFormula_AreDrawnAsPaths()
    {
        // The lines of a curve can be this far away from it.
        const double error = PathFlattener.DefaultTolerance;
        var white = Color.FromLinear(1, 1, 1);
        Check(error, white, true, random => (CreateEllipse(random, 40, 20), new Stroke(4), Matrix3x2F64.Identity));
        Check(0.02, white, true, random => (CreateRect(random, 10, 30), new Stroke(6) { Join = LineJoin.Bevel }, Matrix3x2F64.Identity));
        Check(0.02, white, true, random => (CreateRect(random, 10, 30), new Stroke(6) { Join = LineJoin.Miter, MiterLimit = 1 }, Matrix3x2F64.Identity));
        Check(0.02, white, true, random => (CreateLine(random), new Stroke(3) { Dashes = [7, 5] }, Matrix3x2F64.Identity));

        // Too large for the numbers of the shader.
        Check(error, white, true, _ => (new PathBuilder().AddEllipse(new(-1e6, 40, 1e6, 2e6)).Build(), null, Matrix3x2F64.Identity));
        Check(0.02, white, true, _ => (new PathBuilder().MoveTo(new(-1e7, -1e7)).LineTo(new(1e7, 1.0001e7)).Build(), new Stroke(3), Matrix3x2F64.Identity));
        Check(0.0005, white, true, _ => (new PathBuilder().AddRect(new(-1e9, 40.25, 100.5, 1e9)).Build(), null, Matrix3x2F64.Identity));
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

    private static void Check(double error, Color color, bool hasDepth, Func<RandomNumbers, (GeometryPath Path, Stroke? Stroke, Matrix3x2F64 Matrix)> create)
    {
        using var target = new GpuTarget(Width, Height, hasDepth);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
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
            var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            var expected = lines.ToRasterizer().Rasterize(s_view, FillRule.NonZero);
            for (var pixel = 0; pixel < pixels.Length; pixel++)
            {
                var coverage = (float)expected[pixel % Width, pixel / Width];
                Assert.IsLessThanOrEqualTo(error, Vector4.Abs(pixels[pixel] - color.ToPremultiplied() * coverage).X, $"Shape {i}, pixel {pixel % Width}, {pixel / Width}: {pixels[pixel]} with a coverage of {coverage}");
            }
        }
    }
}
