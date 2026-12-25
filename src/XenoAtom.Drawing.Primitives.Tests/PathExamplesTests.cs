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
    }

    private struct LineCounter : ILineSink
    {
        public int Count;

        public void BeginContour(PointF64 start) { }
        public void AddLines(scoped ReadOnlySpan<PointF64> points) => Count += points.Length;
        public void EndContour(bool isClosed) => Count += isClosed ? 1 : 0;
    }
}
