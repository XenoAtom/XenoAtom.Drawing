using System.Runtime.InteropServices;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>
/// Methods for many points against the ones for a single point. The CI runs these tests with vectors of all sizes and without any.
/// </summary>
[TestClass]
public sealed class PointKernelTests
{
    // Every loop meets each number of points that it leaves to the next one.
    private const int MaxCount = 40;

    private static readonly PointF64 s_untouched = new(123, 456);

    private static IEnumerable<Matrix3x2F64> Matrices(RandomNumbers random)
    {
        yield return Matrix3x2F64.Identity;
        yield return Matrix3x2F64.CreateTranslation(random.NextFinite(), random.NextFinite());
        yield return Matrix3x2F64.CreateScale(random.NextFinite(), random.NextFinite());
        yield return new(random.NextFinite(), 0, 0, random.NextFinite(), random.NextFinite(), random.NextFinite());
        yield return Matrix3x2F64.CreateRotation(Math.PI / 2, new(random.NextFinite(), random.NextFinite()));
        yield return new(random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite());
        yield return new(1, 0, random.NextFinite(), 1, 0, 0);
        yield return new(1, random.NextFinite(), 0, 1, 0, 0);
        yield return default;
        yield return new(double.NaN, 0, 0, 1, 0, double.PositiveInfinity);
    }

    [TestMethod]
    public void Transform_GivesWhatASinglePointGives()
    {
        var random = new RandomNumbers(1);
        for (var count = 0; count <= MaxCount; count++)
        {
            foreach (var matrix in Matrices(random))
            {
                var points = new PointF64[count];
                for (var i = 0; i < count; i++)
                {
                    points[i] = new(random.NextFinite(), random.NextFinite());
                }

                // The space after the result stays as it is.
                var result = new PointF64[count + 3];
                var result32 = new PointF32[count + 3];
                Array.Fill(result, s_untouched);
                Array.Fill(result32, (PointF32)s_untouched);
                matrix.Transform(points, result);
                matrix.Transform(points, result32);
                for (var i = 0; i < result.Length; i++)
                {
                    var expected = i < count ? matrix.Transform(points[i]) : s_untouched;
                    Assert.AreEqual(expected, result[i], $"{i} of {count}, {matrix}");
                    Assert.AreEqual((PointF32)expected, result32[i], $"{i} of {count}, {matrix}");
                }

                matrix.Transform(points, points);
                CollectionAssert.AreEqual(result[..count], points);
            }
        }
    }

    [TestMethod]
    public void Transform_OfSpecialPoints()
    {
        // For a general matrix, the special numbers give the same as for a single point.
        var random = new RandomNumbers(2);
        for (var round = 0; round < 2000; round++)
        {
            var matrix = new Matrix3x2F64(random.NextAny(), 0.5, random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
            var points = new PointF64[random.NextInt(12)];
            for (var i = 0; i < points.Length; i++)
            {
                points[i] = new(random.NextAny(), random.NextAny());
            }
            var result = new PointF64[points.Length];
            var result32 = new PointF32[points.Length];
            matrix.Transform(points, result);
            matrix.Transform(points, result32);
            for (var i = 0; i < points.Length; i++)
            {
                Assert.AreEqual(matrix.Transform(points[i]), result[i], $"{points[i]} by {matrix}");
                Assert.AreEqual((PointF32)matrix.Transform(points[i]), result32[i], $"{points[i]} by {matrix}");
            }
        }

        // One that only scales and moves keeps the other coordinate of an infinite one, wherever the point is.
        var scale = new Matrix3x2F64(2, 0, 0, 3, 4, 5);
        var special = Enumerable.Repeat(new PointF64(double.PositiveInfinity, 1), 7).ToArray();
        scale.Transform(special, special);
        CollectionAssert.AreEqual(Enumerable.Repeat(new PointF64(double.PositiveInfinity, 8), 7).ToArray(), special);
    }

    [TestMethod]
    public void Transform_RefusesWrongSpans()
    {
        var points = new PointF64[10];
        var matrix = Matrix3x2F64.CreateScale(2);
        Assert.AreEqual("result", Assert.ThrowsExactly<ArgumentException>(() => matrix.Transform(points, new PointF64[9])).ParamName);
        Assert.AreEqual("result", Assert.ThrowsExactly<ArgumentException>(() => matrix.Transform(points, new PointF32[9])).ParamName);
        Assert.AreEqual("result", Assert.ThrowsExactly<ArgumentException>(() => matrix.Transform(points.AsSpan(0, 5), points.AsSpan(1))).ParamName);
        Assert.ThrowsExactly<ArgumentException>(() => matrix.Transform(points.AsSpan(1, 5), points));

        // The first results would be written over points that are not read yet.
        Assert.AreEqual("result", Assert.ThrowsExactly<ArgumentException>(() => matrix.Transform(points.AsSpan(0, 6), MemoryMarshal.Cast<PointF64, PointF32>(points.AsSpan(4)))).ParamName);
        matrix.Transform(points.AsSpan(0, 6), MemoryMarshal.Cast<PointF64, PointF32>(points.AsSpan(6)));

        // Side by side is no overlap, and neither is nothing.
        matrix.Transform(points.AsSpan(0, 5), points.AsSpan(5));
        matrix.Transform(points.AsSpan(3, 0), points.AsSpan(1));
        matrix.Transform([], Span<PointF64>.Empty);
        matrix.Transform([], Span<PointF32>.Empty);
    }

    [TestMethod]
    public void CountOnSide_FindsTheFirstPointOnTheOtherSide()
    {
        var random = new RandomNumbers(4);
        double[] heights = [0, 1, -0.0, double.Epsilon, double.PositiveInfinity, double.NaN];
        for (var count = 0; count <= MaxCount; count++)
        {
            for (var first = 0; first <= count; first++)
            {
                foreach (var y in heights)
                {
                    foreach (var isAbove in new[] { true, false })
                    {
                        // The other points are on any side. The numbers for x would give another place.
                        var points = new PointF64[count];
                        for (var i = 0; i < count; i++)
                        {
                            points[i] = new(random.NextAny(), i < first ? GetHeight(y, isAbove) : i == first ? GetHeight(y, !isAbove) : random.NextAny());
                        }
                        var expected = Array.FindIndex(points, p => p.Y <= y != isAbove);
                        Assert.AreEqual(expected < 0 ? count : expected, PointKernels.CountOnSide(points, y, isAbove), $"{first} of {count}, {y}, {isAbove}");
                    }
                }
            }
        }

        static double GetHeight(double y, bool isAbove) => isAbove ? y : double.BitIncrement(y);
    }

    [TestMethod]
    public void VerbHelper_CountsLines()
    {
        for (var count = 1; count <= 100; count++)
        {
            foreach (var next in new PathVerb?[] { null, PathVerb.Close, PathVerb.Move, PathVerb.Cubic })
            {
                PathVerb[] verbs = [PathVerb.Move, .. Enumerable.Repeat(PathVerb.Line, count), .. next is { } verb ? [verb, PathVerb.Line] : Array.Empty<PathVerb>()];
                for (var start = 1; start <= count; start++)
                {
                    Assert.AreEqual(count + 1 - start, VerbHelper.CountLines(verbs, start));
                    Assert.AreEqual(count + 1 - start >= 8, VerbHelper.HasManyLines(verbs, start));
                }
                Assert.IsFalse(VerbHelper.HasManyLines(verbs, 0));
                Assert.IsFalse(VerbHelper.HasManyLines(verbs, verbs.Length));
            }
        }
    }

    [TestMethod]
    public void Bounds_AreTheSmallestAndLargestCoordinates()
    {
        var random = new RandomNumbers(3);
        Assert.AreEqual(RectF64.Empty, RectF64.FromPoints([]));
        for (var round = 0; round < 200; round++)
        {
            for (var count = 1; count <= MaxCount; count++)
            {
                var points = new PointF64[count];
                for (var i = 0; i < count; i++)
                {
                    points[i] = new(random.NextFinite(), random.NextFinite());
                }

                // Infinite numbers are ordinary ones here. One that is NaN counts at every place, for its own direction.
                if (round % 4 == 1)
                {
                    points[random.NextInt(count)] = new(double.NegativeInfinity, double.PositiveInfinity);
                }
                else if (round % 4 == 2)
                {
                    var i = random.NextInt(count);
                    points[i] = random.NextInt(2) == 0 ? new(double.NaN, points[i].Y) : new(points[i].X, double.NaN);
                }

                var expected = new RectF64(points.Aggregate(PointF64.Min), points.Aggregate(PointF64.Max));
                Assert.AreEqual(expected, RectF64.FromPoints(points), string.Join(" ; ", points));
            }
        }
    }

    [TestMethod]
    public void ManyPoints_AllocateNothing()
    {
        var points = new PointF64[100];
        var result = new PointF64[100];
        var result32 = new PointF32[100];
        var matrix = Matrix3x2F64.CreateRotation(1);
        var before = 0L;
        for (var i = 0; i < 2; i++)
        {
            before = GC.GetAllocatedBytesForCurrentThread();
            matrix.Transform(points, result);
            matrix.Transform(points, result32);
            _ = RectF64.FromPoints(points);
        }
        Assert.AreEqual(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
