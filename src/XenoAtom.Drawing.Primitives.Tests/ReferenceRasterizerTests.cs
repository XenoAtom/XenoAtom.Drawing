using System.Buffers.Binary;
using System.IO.Compression;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>The judge has to be right: its pictures against areas that are known in another way.</summary>
[TestClass]
public sealed class ReferenceRasterizerTests
{
    private static readonly Rect32 s_pixels = new(0, 0, 20, 20);

    [TestMethod]
    public void Rectangle_CoversPartsOfPixels()
    {
        var map = Rasterize([new(1.25, 2.5), new(4.5, 2.5), new(4.5, 4), new(1.25, 4)]);
        Assert.AreEqual(3.25 * 1.5, map.Area);
        Assert.AreEqual(0.75 * 0.5, map[1, 2]);
        Assert.AreEqual(0.5, map[2, 2]);
        Assert.AreEqual(0.5 * 0.5, map[4, 2]);
        Assert.AreEqual(0.75, map[1, 3]);
        Assert.AreEqual(1, map[3, 3]);
        Assert.AreEqual(0, map[3, 4]);
        Assert.AreEqual(0, map[0, 3]);
        Assert.AreEqual(0, map[5, 3]);
    }

    [TestMethod]
    public void ANotANumberDifference_CannotBeHiddenByTheNextPixel()
    {
        var map = new CoverageMap(s_pixels);
        map.GetRow(3)[2] = double.NaN;
        var (difference, pixel) = map.FindLargestDifference(new CoverageMap(s_pixels));
        Assert.IsTrue(double.IsNaN(difference));
        Assert.AreEqual(new Point32(2, 3), pixel);
    }

    [TestMethod]
    public void Map_RejectsSizesAndRowsThatWrapAround()
    {
        Assert.ThrowsExactly<OverflowException>(() => new CoverageMap(new(0, 0, 65536, 65536)));
        var map = new CoverageMap(new(0, 0, 65536, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => map.GetRow(65536));
    }

    [TestMethod]
    public void AVeryTallNarrowRectangle_HasAFiniteArea()
    {
        var rasterizer = new ReferenceRasterizer();
        rasterizer.AddContour(new(0, -1e308), new(1e-308, -1e308), new(1e-308, 1e308), new(0, 1e308));
        Assert.AreEqual(2, rasterizer.GetArea(FillRule.NonZero), 1e-12);
    }

    [TestMethod]
    public void ALineAcrossHugeHeights_CrossesTheMiddle()
    {
        var rasterizer = new ReferenceRasterizer();
        rasterizer.AddContour(new(0, -1e308), new(2, 1e308), new(4, 1e308), new(4, -1e308));
        Assert.AreEqual(0, rasterizer.GetWinding(new(0.5, 0.5)));
        Assert.AreEqual(3, rasterizer.Rasterize(new(0, 0, 4, 1), FillRule.NonZero).Area);
    }

    [TestMethod]
    public void Triangle_CoversPartsOfPixels()
    {
        // The long side goes through the corners of pixels, then through their middle.
        var map = Rasterize([new(0, 0), new(4, 4), new(0, 4)]);
        Assert.AreEqual(8, map.Area);
        Assert.AreEqual(0.5, map[2, 2]);
        Assert.AreEqual(1, map[1, 2]);
        Assert.AreEqual(0, map[3, 2]);

        map = Rasterize([new(0, 0), new(4, 2), new(0, 2)]);
        Assert.AreEqual(0.75, map[0, 0]);
        Assert.AreEqual(0.25, map[1, 0]);
        Assert.AreEqual(0.75, map[2, 1]);
    }

    [TestMethod]
    public void Star_HasAHoleOnlyWithTheEvenOddRule()
    {
        // The corners of a pentagram, and the area of the pentagon in its middle.
        var points = Enumerable.Range(0, 5).Select(i => new PointF64(10 + 9 * Math.Sin(i * 0.8 * Math.PI), 10 - 9 * Math.Cos(i * 0.8 * Math.PI))).ToArray();
        var inner = 9 * Math.Cos(Math.PI * 0.4) / Math.Cos(Math.PI * 0.2);
        var pentagon = 2.5 * inner * inner * Math.Sin(Math.PI * 0.4);
        var star = 5 * 9 * inner * Math.Sin(Math.PI * 0.2);
        Assert.AreEqual(star, Rasterize(points).Area, 1e-12);
        Assert.AreEqual(star - pentagon, Rasterize(points, FillRule.EvenOdd).Area, 1e-12);
        Assert.AreEqual(1, Rasterize(points)[10, 10], 1e-12);
        Assert.AreEqual(0, Rasterize(points, FillRule.EvenOdd)[10, 10]);

        var rasterizer = new ReferenceRasterizer();
        rasterizer.AddContour(points);
        Assert.AreEqual(2, rasterizer.GetWinding(new(10, 10)));
        Assert.AreEqual(1, rasterizer.GetWinding(new(10, 2)));
        Assert.AreEqual(0, rasterizer.GetWinding(new(1, 2)));
    }

    [TestMethod]
    public void Contours_ThatRepeat_FollowTheRule()
    {
        // Half a pixel, covered again and again, stays half a pixel.
        PointF64[] square = [new(1, 1), new(1.5, 1), new(1.5, 2), new(1, 2)];
        PointF64[] reversed = [.. square.Reverse()];
        AssertCoverage(0.5, 0.5, square);
        AssertCoverage(0.5, 0, square, square);
        AssertCoverage(0.5, 0.5, square, square, square);
        AssertCoverage(0, 0, square, reversed);
        AssertCoverage(0.5, 0.5, square, reversed, reversed);

        static void AssertCoverage(double nonZero, double evenOdd, params PointF64[][] contours)
        {
            var rasterizer = new ReferenceRasterizer();
            foreach (var contour in contours)
            {
                rasterizer.AddContour(contour);
            }
            Assert.AreEqual(nonZero, rasterizer.Rasterize(s_pixels, FillRule.NonZero)[1, 1]);
            Assert.AreEqual(evenOdd, rasterizer.Rasterize(s_pixels, FillRule.EvenOdd)[1, 1]);
            Assert.AreEqual(nonZero, rasterizer.GetArea(FillRule.NonZero));
            Assert.AreEqual(evenOdd, rasterizer.GetArea(FillRule.EvenOdd));
        }
    }

    [TestMethod]
    public void TwoTriangles_HaveTheAreaOfTheirUnion()
    {
        var random = new RandomNumbers(1);
        for (var round = 0; round < 500; round++)
        {
            var first = RandomTriangle(random);
            var second = RandomTriangle(random);
            var common = GetArea(Clip(first, second));
            var sum = GetArea(first) + GetArea(second);

            var rasterizer = new ReferenceRasterizer();
            rasterizer.AddContour(first);
            rasterizer.AddContour(second);
            var pixels = new Rect32(-10, -10, 40, 40);
            Assert.AreEqual(sum - common, rasterizer.Rasterize(pixels, FillRule.NonZero).Area, 1e-9, $"Round {round}");
            Assert.AreEqual(sum - 2 * common, rasterizer.Rasterize(pixels, FillRule.EvenOdd).Area, 1e-9, $"Round {round}");
            Assert.AreEqual(sum - common, rasterizer.GetArea(FillRule.NonZero), 1e-9, $"Round {round}");
            Assert.AreEqual(sum - 2 * common, rasterizer.GetArea(FillRule.EvenOdd), 1e-9, $"Round {round}");
        }
    }

    [TestMethod]
    public void AWildContour_AgreesWithTheWindingOfPoints()
    {
        // Points of a fine grid, which know nothing of areas.
        var random = new RandomNumbers(2);
        for (var round = 0; round < 30; round++)
        {
            var points = Enumerable.Range(0, 3 + random.NextInt(9)).Select(_ => new PointF64(random.Next(-4, 12), random.Next(-4, 12))).ToArray();
            var rasterizer = new ReferenceRasterizer();
            rasterizer.AddContour(points);
            var pixels = new Rect32(0, 0, 8, 8);
            foreach (var fillRule in Enum.GetValues<FillRule>())
            {
                var map = rasterizer.Rasterize(pixels, fillRule);
                for (var y = 0; y < 8; y++)
                {
                    for (var x = 0; x < 8; x++)
                    {
                        const int samples = 24;
                        var count = 0;
                        for (var i = 0; i < samples * samples; i++)
                        {
                            var winding = rasterizer.GetWinding(new(x + (i % samples + 0.5) / samples, y + (i / samples + 0.5) / samples));
                            count += fillRule == FillRule.NonZero ? Math.Min(1, Math.Abs(winding)) : winding & 1;
                        }
                        Assert.AreEqual(count / (double)(samples * samples), map[x, y], 0.06, $"Round {round}, {fillRule}, pixel {x}, {y}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void AView_IsAPartOfThePicture()
    {
        // Lines that begin far outside of the view still count.
        PointF64[] points = [new(-1e6, 7.3), new(13.4, -2e5), new(1e6, 9.1), new(3.2, 3e5), new(2.1, 5)];
        var rasterizer = new ReferenceRasterizer();
        rasterizer.AddContour(points);
        var all = rasterizer.Rasterize(new(-20, -20, 40, 40), FillRule.NonZero);
        var part = rasterizer.Rasterize(new(-3, 2, 11, 13), FillRule.NonZero);
        for (var y = 2; y < 13; y++)
        {
            for (var x = -3; x < 11; x++)
            {
                Assert.AreEqual(all[x, y], part[x, y], 1e-12);
            }
        }
    }

    [TestMethod]
    public void Png_RejectsMissingPixelsAndSizesThatWrapAround()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.png");
        try
        {
            Assert.ThrowsExactly<ArgumentException>(() => PngFile.Write(path, 1, 1, []));
            Assert.ThrowsExactly<ArgumentException>(() => PngFile.Write(path, 1, 1, [(0, 0, 0), (0, 0, 0)]));
            Assert.ThrowsExactly<OverflowException>(() => PngFile.Write(path, 65536, 65536, []));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void Png_ContainsThePicture()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.png");
        try
        {
            Rasterize([new(1, 1), new(1.5, 1), new(1.5, 2), new(1, 2)]).SavePng(path);
            var file = File.ReadAllBytes(path);
            CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, file[..8]);

            // The checksum of the empty chunk at the end is the same in every file.
            CollectionAssert.AreEqual(new byte[] { 0xAE, 0x42, 0x60, 0x82 }, file[^4..]);

            // The data follows the header, which always has 13 bytes.
            var length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(33));
            using var zlib = new ZLibStream(new MemoryStream(file, 41, length), CompressionMode.Decompress);
            var rows = new byte[20 * 61 + 1];
            Assert.AreEqual(rows.Length - 1, zlib.ReadAtLeast(rows, rows.Length, throwOnEndOfStream: false));
            Assert.AreEqual(0, rows[61]);
            Assert.AreEqual(255, rows[61 + 1]);
            Assert.AreEqual(128, rows[61 + 1 + 3]);
            Assert.AreEqual(255, rows[61 + 1 + 6]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static CoverageMap Rasterize(PointF64[] contour, FillRule fillRule = FillRule.NonZero)
    {
        var rasterizer = new ReferenceRasterizer();
        rasterizer.AddContour(contour);
        return rasterizer.Rasterize(s_pixels, fillRule);
    }

    private static PointF64[] RandomTriangle(RandomNumbers random)
    {
        var points = Enumerable.Range(0, 3).Select(_ => random.NextInt(4) == 0 ? new PointF64(random.NextSmall(), random.NextSmall()) : new(random.Next(-9, 30), random.Next(-9, 30))).ToArray();
        return GetSignedArea(points) < 0 ? [.. points.Reverse()] : points;
    }

    private static double GetArea(PointF64[] points) => Math.Abs(GetSignedArea(points));

    private static double GetSignedArea(PointF64[] points)
    {
        var sum = 0.0;
        for (var i = 0; i < points.Length; i++)
        {
            sum += SizeF64.Cross(points[i] - points[0], points[(i + 1) % points.Length] - points[0]);
        }
        return sum / 2;
    }

    // Cuts a convex polygon at each side of another one.
    private static PointF64[] Clip(PointF64[] polygon, PointF64[] clip)
    {
        for (var side = 0; side < clip.Length; side++)
        {
            var (start, direction) = (clip[side], clip[(side + 1) % clip.Length] - clip[side]);
            var result = new List<PointF64>();
            for (var i = 0; i < polygon.Length; i++)
            {
                var (from, to) = (polygon[i], polygon[(i + 1) % polygon.Length]);
                double distance0 = SizeF64.Cross(direction, from - start), distance1 = SizeF64.Cross(direction, to - start);
                if (distance0 >= 0)
                {
                    result.Add(from);
                }
                if (distance0 >= 0 != distance1 >= 0)
                {
                    result.Add(PointF64.Lerp(from, to, distance0 / (distance0 - distance1)));
                }
            }
            polygon = [.. result];
        }
        return polygon;
    }
}
