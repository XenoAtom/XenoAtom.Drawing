namespace XenoAtom.Drawing.Tests;

/// <summary>The examples of <c>doc/paths.md</c>. Change both together.</summary>
[TestClass]
public sealed class PathExamplesTests
{
    [TestMethod]
    public void Examples_DoWhatTheySay()
    {
        GeometryPath leaf = new PathBuilder()
            .MoveTo(new(0, 50))
            .QuadraticTo(new(50, 0), new(100, 50))
            .QuadraticTo(new(50, 100), new(0, 50))
            .Close()
            .Build();

        var dashed = new Stroke(4) { Cap = LineCap.Round, Join = LineJoin.Round, Dashes = [12, 8] };
        GeometryPath outline = PathStroker.Stroke(leaf, dashed, Matrix3x2F64.CreateScale(2), tolerance: 0.2);
        Assert.AreEqual(new RectF64(0, 25, 100, 75), leaf.Bounds);
        Assert.IsTrue(outline.Verbs.Count(PathVerb.Move) > 5);

        var counter = new LineCounter();
        PathFlattener.Flatten(leaf, Matrix3x2F64.CreateScale(2), PathFlattener.DefaultTolerance, ref counter);
        Assert.IsTrue(counter.Count is > 8 and < 40, $"{counter.Count}");

        bool isInside = leaf.Contains(new(50, 50), FillRule.NonZero);
        bool isOnLine = leaf.StrokeContains(new(0, 50), dashed);
        Assert.IsTrue(isInside && isOnLine);

        var measure = new PathMeasure(leaf);
        measure.TryGetPoint(measure.Length / 4, out PointF64 point, out SizeF64 direction);
        GeometryPath firstHalf = measure.GetPart(0, measure.Length / 2);
        Assert.AreEqual(0, PointF64.Distance(new(50, 25), point), 1e-9);
        Assert.AreEqual(0, (new SizeF64(1, 0) - direction).Length, 1e-9);
        Assert.AreEqual(0, PointF64.Distance(new(100, 50), firstHalf.Points[^1]), 1e-9);

        GeometryPath star = GeometryPath.Parse("M50 5 79 95 2 39H98L21 95Z");
        string text = star.ToSvgString();
        Assert.AreEqual("M50 5L79 95L2 39L98 39L21 95Z", text);
        Assert.IsFalse(GeometryPath.TryParse("M0 0H20V20 oops", out GeometryPath corner, out int errorPosition));
        Assert.AreEqual(11, errorPosition);
        Assert.AreEqual("M0 0L20 0L20 20", corner.ToSvgString());
    }

    private struct LineCounter : ILineSink
    {
        public int Count;

        public void BeginContour(PointF64 start) { }
        public void AddLines(scoped ReadOnlySpan<PointF64> points) => Count += points.Length;
        public void EndContour(bool isClosed) => Count += isClosed ? 1 : 0;
    }
}
