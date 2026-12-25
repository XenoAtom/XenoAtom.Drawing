using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>A judge that says yes to everything proves nothing.</summary>
[TestClass]
public sealed class CurveVerifierTests
{
    [TestMethod]
    public void Distance_OfKnownCurves()
    {
        // The middle of the curve is 1 above the line.
        var path = new PathBuilder().MoveTo(new(0, 0)).QuadraticTo(new(5, 2), new(10, 0)).Build();
        PointF64[] line = [new(0, 0), new(10, 0)];
        Assert.IsTrue(CurveVerifier.IsWithin(path, line, 1));
        Assert.IsFalse(CurveVerifier.IsWithin(path, line, 0.998));
        Assert.AreEqual(1, CurveVerifier.GetDistance(path, line), 0.02);

        // The same curve as a cubic one, with a point in the middle.
        path = new PathBuilder().MoveTo(new(0, 0)).CubicTo(new(10 / 3.0, 4 / 3.0), new(20 / 3.0, 4 / 3.0), new(10, 0)).Build();
        Assert.AreEqual(1, CurveVerifier.GetDistance(path, line), 0.02);
        var distance = 0.25 * Math.Cos(Math.Atan2(1, 5));
        Assert.AreEqual(distance, CurveVerifier.GetDistance(path, [new(0, 0), new(5, 1), new(10, 0)]), distance * 0.02);
    }

    [TestMethod]
    public void Distance_OfEmptyAndCoincidentLines()
    {
        PointF64[] line = [default, new(1, 0)];
        Assert.IsTrue(CurveVerifier.IsWithin(GeometryPath.Empty, [], 0.2));
        Assert.IsFalse(CurveVerifier.IsWithin(GeometryPath.Empty, line, 0.2));
        Assert.ThrowsExactly<ArgumentException>(() => CurveVerifier.GetDistance(GeometryPath.Empty, line));
        var path = new PathBuilder().MoveTo(default).LineTo(new(1, 0)).Build();
        Assert.AreEqual(0, CurveVerifier.GetDistance(path, line));

        // The curve changes speed but traces exactly the same line.
        path = new PathBuilder().MoveTo(default).QuadraticTo(default, new(1, 0)).Build();
        Assert.IsTrue(CurveVerifier.IsWithin(path, line, 0));
        Assert.AreEqual(0, CurveVerifier.GetDistance(path, line));
    }

    [TestMethod]
    public void Distance_StartsAtTheScaleOfTheDrawing()
    {
        var path = new PathBuilder().MoveTo(default).QuadraticTo(new(5e24, 2e24), new(1e25, 0)).Build();
        Assert.AreEqual(1e24, CurveVerifier.GetDistance(path, [default, new(1e25, 0)]), 2e22);
        path = new PathBuilder().MoveTo(default).LineTo(new(1e-100, 0)).Build();
        Assert.AreEqual(1e-100, CurveVerifier.GetDistance(path, [default, new(2e-100, 0)]), 2e-102);
    }

    [TestMethod]
    public void Distance_CannotLoseASmallSpike()
    {
        PointF64[] line = [default, new(1e-200, 0)];
        Assert.IsFalse(CurveVerifier.IsWithin(line, [default, new(5e-201, 1e-200), line[1]], 1e-201));
        Assert.IsFalse(CurveVerifier.IsWithin([default, new(1, 0)], [default, new(0.5, 1e-200), new(1, 0)], 0));
    }

    [TestMethod]
    public void Distance_CountsInBothDirections()
    {
        var path = new PathBuilder().MoveTo(new(0, 0)).QuadraticTo(new(5, 0), new(10, 0)).Build();
        Assert.IsTrue(CurveVerifier.IsWithin(path, [new(0, 0), new(4, 0), new(10, 0)], 1e-3));

        // A spike of the lines, the curve beyond the lines, and the lines beyond the curve.
        Assert.AreEqual(3, CurveVerifier.GetDistance(path, [new(0, 0), new(5, 0), new(5, 3), new(5, 0), new(10, 0)]), 0.05);
        Assert.AreEqual(2, CurveVerifier.GetDistance(path, [new(0, 0), new(8, 0)]), 0.05);
        Assert.AreEqual(2, CurveVerifier.GetDistance(path, [new(0, 0), new(12, 0)]), 0.05);
    }

    [TestMethod]
    public void Distance_CountsTheOrder()
    {
        // Every point is on the other line, but one of the walkers has to go back.
        var path = new PathBuilder().MoveTo(new(0, 0)).LineTo(new(10, 0)).Build();
        Assert.AreEqual(1, CurveVerifier.GetDistance(path, [new(0, 0), new(6, 0), new(4, 0), new(10, 0)]), 0.02);
        Assert.AreEqual(10, CurveVerifier.GetDistance(path, [new(10, 0), new(0, 0)]), 0.1);

        path = new PathBuilder().AddRect(new(0, 0, 10, 10)).Build();
        Assert.AreEqual(1, CurveVerifier.GetDistance(path, [new(0, 0), new(10, 0), new(10, 10), new(0, 10), new(0, 1)]), 0.02);
        Assert.IsTrue(CurveVerifier.GetDistance(path, [new(0, 0), new(0, 10), new(10, 10), new(10, 0), new(0, 0)]) > 7);
    }

    [TestMethod]
    public void Distance_AgreesWithTheOneOfManyPoints()
    {
        // For points, the distance is a simple table. It is never smaller, and larger by at most the way between two points.
        var random = new RandomNumbers(1);
        for (var round = 0; round < 200; round++)
        {
            PointF64[] first = GetPoints(2 + random.NextInt(4)), second = GetPoints(2 + random.NextInt(4));
            const int count = 60;
            PointF64[] firstPoints = Divide(first, count), secondPoints = Divide(second, count);
            var step = Math.Max(GetLongest(firstPoints), GetLongest(secondPoints));
            var table = new double[firstPoints.Length, secondPoints.Length];
            for (var i = 0; i < firstPoints.Length; i++)
            {
                for (var j = 0; j < secondPoints.Length; j++)
                {
                    var before = i == 0 && j == 0 ? 0 : Math.Min(i > 0 ? table[i - 1, j] : double.PositiveInfinity, Math.Min(j > 0 ? table[i, j - 1] : double.PositiveInfinity, i > 0 && j > 0 ? table[i - 1, j - 1] : double.PositiveInfinity));
                    table[i, j] = Math.Max(before, PointF64.Distance(firstPoints[i], secondPoints[j]));
                }
            }
            var expected = table[firstPoints.Length - 1, secondPoints.Length - 1];
            Assert.IsTrue(CurveVerifier.IsWithin(first, second, expected * (1 + 1e-9)), $"Round {round}: not within {expected}");
            Assert.IsFalse(CurveVerifier.IsWithin(first, second, expected - step), $"Round {round}: within {expected - step}");
        }

        PointF64[] GetPoints(int count) => [.. Enumerable.Range(0, count).Select(_ => new PointF64(random.Next(0, 10), random.Next(0, 10)))];

        static PointF64[] Divide(PointF64[] points, int count)
            => [points[0], .. Enumerable.Range(0, (points.Length - 1) * count).Select(i => PointF64.Lerp(points[i / count], points[i / count + 1], (i % count + 1) / (double)count))];

        static double GetLongest(PointF64[] points) => Enumerable.Range(1, points.Length - 1).Max(i => PointF64.Distance(points[i - 1], points[i]));
    }
}
