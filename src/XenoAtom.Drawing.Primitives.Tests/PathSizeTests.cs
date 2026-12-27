using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Primitives.Tests;

/// <summary>Tests how much there is of a path, and how much of it can be seen.</summary>
[TestClass]
public sealed class PathSizeTests
{
    [TestMethod]
    public void EachLineAndCurve_Counts()
    {
        Assert.AreEqual(new PathSize(3, 1, 12), new PathBuilder().MoveTo(new(0, 0)).LineTo(new(3, 0)).LineTo(new(3, 4)).Build().GetSize()); // With the line that closes it
        Assert.AreEqual(new PathSize(3, 1, 12), new PathBuilder().MoveTo(new(0, 0)).LineTo(new(3, 0)).LineTo(new(3, 4)).Close().Build().GetSize());
        Assert.AreEqual(new PathSize(8, 2, 60), new PathBuilder().AddRect(new(0, 0, 10, 5)).AddRect(new(20, 0, 30, 5)).Build().GetSize());
        Assert.AreEqual(new PathSize(2, 1, 40), new PathBuilder().MoveTo(new(0, 0)).CubicTo(new(0, 10), new(10, 10), new(10, 0)).Build().GetSize());
        Assert.AreEqual(double.PositiveInfinity, new PathBuilder().MoveTo(new(-1e300, 0)).LineTo(new(1e300, 0)).Build().GetSize().Length);
        var path = new PathBuilder().AddEllipse(new(0, 0, 10, 10)).Build();
        Assert.AreEqual(path.GetSize(), path.GetSize()); // Found, and then kept
    }

    [TestMethod]
    public void TheVisibleLength_IsTheOneOfManySmallParts()
    {
        var random = new Random(5);
        for (var run = 0; run < 300; run++)
        {
            var visible = new RectF64(random.Next(-20, 40), random.Next(-20, 40), random.Next(40, 90), random.Next(40, 90));
            var matrix = Matrix3x2F64.CreateRotation(run % 2 * random.NextDouble()) * Matrix3x2F64.CreateScale(0.5 + random.NextDouble() * 3) * Matrix3x2F64.CreateTranslation(random.Next(-30, 30), 0);
            var builder = new PathBuilder().MoveTo(Next());
            for (var i = random.Next(1, 6); i > 0; i--)
            {
                builder.LineTo(run % 3 == 0 ? new(Math.Round(Next().X), 20) : Next()); // Some are horizontal
            }
            var path = builder.Build();
            var actual = PathData.GetVisibleLength(path.Verbs, path.Points, matrix, visible);

            const int count = 4000;
            var (pixels, length, pieces, isInside) = (0.0, 0.0, 0, false);
            for (var i = 0; i < path.Points.Length; i++)
            {
                var (from, to) = (path.Points[i], path.Points[(i + 1) % path.Points.Length]);
                var (first, second) = (matrix.Transform(from), matrix.Transform(to));
                for (var j = 0; j < count; j++)
                {
                    var t = (j + 0.5) / count;
                    if (visible.Contains(new PointF64(first.X + (second.X - first.X) * t, first.Y + (second.Y - first.Y) * t)))
                    {
                        pixels += GetDistance(first, second) / count;
                        length += GetDistance(from, to) / count;
                        pieces += isInside ? 0 : 1;
                        isInside = true;
                    }
                    else
                    {
                        isInside = false;
                    }
                }
            }
            Assert.AreEqual(pixels, actual.Visible, 1, $"Run {run}");
            Assert.AreEqual(length, actual.Length, 1, $"Run {run}");
            Assert.IsInRange(pieces, pieces + 1, actual.Pieces, $"Run {run}"); // One can be shorter than a part
        }

        PointF64 Next() => new(random.NextDouble() * 120 - 30, random.NextDouble() * 120 - 30);
    }

    [TestMethod]
    public void ACurve_IsVisibleAsAWhole()
    {
        var path = new PathBuilder().MoveTo(new(0, 0)).QuadraticTo(new(50, 100), new(100, 0)).Build();
        var size = path.GetSize();
        var all = PathData.GetVisibleLength(path.Verbs, path.Points, Matrix3x2F64.CreateScale(2), new(-1000, -1000, 1000, 1000));
        Assert.AreEqual(2 * size.Length, all.Visible, 1e-9);
        Assert.AreEqual(size.Length, all.Length, 1e-9);
        Assert.AreEqual(1, all.Pieces);
        Assert.AreEqual((0.0, 0.0, 0), PathData.GetVisibleLength(path.Verbs, path.Points, Matrix3x2F64.CreateTranslation(0, 500), new(0, 0, 100, 100)));

        // Of a huge one, only as much as two times around what can be seen. The line that closes it is beside it.
        var part = PathData.GetVisibleLength(path.Verbs, path.Points, Matrix3x2F64.CreateScale(1000), new(0, 10, 20, 40));
        Assert.AreEqual(4 * 50, part.Visible, 1e-9);
        Assert.AreEqual(4 * 50 / 1000.0, part.Length, 1e-9);
        Assert.IsGreaterThanOrEqualTo(2, part.Pieces); // It comes in and goes out twice
    }

    [TestMethod]
    public void NumbersThatAreNotFinite_GiveNoException()
    {
        foreach (var number in (double[])[1e300, double.MaxValue, -1e200])
        {
            var path = new PathBuilder().MoveTo(new(number, -number)).LineTo(new(-number, 3)).CubicTo(new(1, number), new(number, 5), new(0, 0)).Build();
            Assert.IsTrue(path.GetSize().Length > 1e199);
            foreach (var matrix in (Matrix3x2F64[])[Matrix3x2F64.Identity, Matrix3x2F64.CreateScale(1e200), Matrix3x2F64.CreateScale(double.NaN), Matrix3x2F64.CreateScale(0)])
            {
                _ = PathData.GetVisibleLength(path.Verbs, path.Points, matrix, new(0, 0, 100, 100));
            }
        }
    }

    private static double GetDistance(PointF64 from, PointF64 to) => Math.Sqrt((to.X - from.X) * (to.X - from.X) + (to.Y - from.Y) * (to.Y - from.Y));
}
