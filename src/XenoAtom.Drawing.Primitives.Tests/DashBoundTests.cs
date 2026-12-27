using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Tests;

/// <summary>Checks the bounds used before tile jobs decide whether a stroke can reach the dash limit.</summary>
[TestClass]
public sealed class DashBoundTests
{
    [TestMethod]
    public void ARedraw_OnlyMakesOutlinesNearItsTiles()
    {
        var builder = new PathBuilder();
        for (var i = 0; i < 8; i++)
        {
            builder.MoveTo(new(0, 8 + 32 * i)).LineTo(new(2048, 8 + 32 * i));
        }
        var path = builder.Build();
        var stroke = new Stroke(2) { Join = LineJoin.Bevel, Dashes = [1.0 / 64, 1.0 / 64] };
        var counter = new Counter();
        var view = new RectF64(0, 0, 16, 16);
        Assert.IsTrue(PathStroker.Stroke(path.Verbs, path.Points, stroke, Matrix3x2F64.Identity, 0.1, view, ref counter, new(0, 0, 2048, 256)));
        // The small view needs 512 dashes and those that reach it. The whole one would have 524288.
        Assert.IsTrue(counter.Count is >= 512 and < 550, $"Outlines {counter.Count}");
    }

    private struct Counter : ILineSink
    {
        public int Count;
        public void BeginContour(PointF64 start) => Count++;
        public void AddLines(scoped ReadOnlySpan<PointF64> points) { }
        public void EndContour(bool isClosed) { }
    }

    [TestMethod]
    public void TheBound_IncludesTheClosingEdge()
    {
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
        var length = StrokeRuler.LengthOf(path.Points[^1] - path.Points[0]);
        for (var i = 1; i < path.Points.Length; i++)
        {
            length += StrokeRuler.LengthOf(path.Points[i] - path.Points[i - 1]);
        }
        var cycles = Math.Ceiling(length / (pattern[0] + pattern[1]));
        Assert.IsGreaterThan(262144.0, cycles * pattern.Length);
        Assert.IsTrue(DashWalker.MayReachLimit(stroke, path.MaxContourLength, Matrix3x2F64.Identity),
            $"Length {length:R}, bound {path.MaxContourLength:R}, cycles {cycles}");
    }

    [TestMethod]
    public void TheBound_CoversRoundingInThePerimeter()
    {
        var bounds = new RectF64(0, 0, 25.6, 128);
        var perimeter = 2 * (bounds.Width + bounds.Height);
        var length = bounds.Height + bounds.Width + bounds.Height + bounds.Width;
        Assert.IsGreaterThan(perimeter, length);

        // A difference of one bit gives a seventeenth pattern and takes the contour over the limit.
        var pattern = new double[16000];
        pattern[0] = perimeter / 16;
        var stroke = new Stroke(2) { Dashes = pattern };
        Assert.IsTrue(DashWalker.MayReachLimit(stroke, perimeter, Matrix3x2F64.Identity));
    }

    [TestMethod]
    public void TheBound_CoversTheLinesOfRoundCaps()
    {
        const double units = 2048;
        const double tolerance = PathFlattener.DefaultTolerance;
        foreach (var target in new[] { 32.0, 64.0, 128.0, 1024.0, 16384.0, 64000.0 })
        foreach (var x in new[] { 1.0, 0.25, 1.0000000000000002, Math.PI, 1e-100, 1e100 })
        foreach (var y in new[] { 1.0, 1e-8, 1e-15, 1e-16, 1e-17, 1e-30 })
        foreach (var shear in new[] { 0.0, 1e-16, 1e-12, 0.1 })
        {
            var matrix = new Matrix3x2F64(x, x * shear, 0, x * y, 0, 0);
            var r = tolerance * (31.0 / 32) / (1 - Math.Cos(Math.PI / target));
            var width = 2 * r / x;
            foreach (var value in new[] { Math.BitDecrement(width), width, Math.BitIncrement(width) })
            {
                var stroke = new Stroke(value) { Cap = LineCap.Round, Dashes = [1, 1] };
                var radius = DashWalker.MaxRadius(value, matrix);
                var estimate = StrokeOutline.GetCapLineCount(1 - StrokeOutline.GetArcStep(radius, tolerance));
                Assert.IsTrue(StrokeSpace.TryCreate([new(0, 0), new(1 / x, 0)], stroke, matrix * Matrix3x2F64.CreateScale(units), tolerance * units, out var space, out _));
                var actual = StrokeOutline.GetCapLineCount(1 - StrokeOutline.GetArcStep(space.Radius, space.Tolerance));
                Assert.IsGreaterThanOrEqualTo(actual, estimate, $"x {x}, y {y}, shear {shear}, estimate {estimate}, cost {actual}");
            }
        }
    }
}
