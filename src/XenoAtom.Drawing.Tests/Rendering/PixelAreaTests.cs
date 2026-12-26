namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Tests the few rectangles of <see cref="PixelArea"/>.</summary>
[TestClass]
public sealed class PixelAreaTests
{
    private const int Size = 48;

    [TestMethod]
    public void TheDefault_IsEverything()
    {
        var area = default(PixelArea);
        Assert.IsTrue(area.IsEverything);
        Assert.IsFalse(area.IsEmpty);
        Assert.AreEqual(1, area.Count);
        Assert.AreEqual(new Rect32(0, 0, int.MaxValue, int.MaxValue), area[0]);
        Assert.IsTrue(area.Union(new Rect32(1, 2, 3, 4)).IsEverything);
        Assert.IsTrue(area.Union(PixelArea.Empty).IsEverything);
        Assert.IsTrue(PixelArea.Empty.Union(area).IsEverything);
        Assert.IsTrue(new PixelArea(area[0]).IsEverything);
        Assert.IsTrue(new PixelArea(new Rect32(int.MinValue, int.MinValue, int.MaxValue, int.MaxValue)).IsEverything);

        var target = new Rect32(0, 0, 640, 480);
        var inTarget = area.Intersect(target);
        Assert.IsFalse(inTarget.IsEverything);
        Assert.AreEqual(1, inTarget.Count);
        Assert.AreEqual(target, inTarget[0]);
        Assert.AreEqual("Everything", area.ToString());
    }

    [TestMethod]
    public void EqualAreas_HaveTheSameRectangles()
    {
        // Both rectangles are far from each other, so they stay two.
        Rect32 first = new(0, 0, 10, 10), second = new(1000, 1000, 1010, 1010);
        var area = PixelArea.Empty.Union(first).Union(second);
        PixelArea[] areas = [PixelArea.Everything, PixelArea.Empty, first, second, area, PixelArea.Empty.Union(second).Union(first)];
        for (var i = 0; i < areas.Length; i++)
        {
            for (var j = 0; j < areas.Length; j++)
            {
                Assert.AreEqual(i == j, areas[i] == areas[j], $"{areas[i]} and {areas[j]}");
                Assert.AreEqual(i != j, areas[i] != areas[j], $"{areas[i]} and {areas[j]}");
            }
        }
        Assert.AreEqual(default(PixelArea), new PixelArea(new Rect32(0, 0, int.MaxValue, int.MaxValue)));

        // How an area was made does not count.
        foreach (var other in (PixelArea[])[area.Union(PixelArea.Empty), area.Intersect(new(0, 0, 5000, 5000)), new PixelArea(first).Union(new PixelArea(second))])
        {
            Assert.AreEqual(area, other);
            Assert.AreEqual(area.GetHashCode(), other.GetHashCode());
        }
        Assert.AreEqual(new PixelArea(first), area.Intersect(first));
        Assert.AreEqual(new PixelArea(first).GetHashCode(), area.Intersect(first).GetHashCode());
    }

    [TestMethod]
    public void AnEmptyArea_HasNoRectangle()
    {
        foreach (var area in (PixelArea[])[PixelArea.Empty, new(Rect32.Empty), new Rect32(5, 5, 5, 9), new Rect32(9, 9, 5, 5), new Rect32(-9, 0, 0, 9), PixelArea.Empty.Union(PixelArea.Empty),
                     default(PixelArea).Intersect(Rect32.Empty), new PixelArea(new Rect32(0, 0, 5, 5)).Intersect(new(5, 0, 9, 9))])
        {
            Assert.IsTrue(area.IsEmpty);
            Assert.IsFalse(area.IsEverything);
            Assert.AreEqual(0, area.Count);
            Assert.Throws<ArgumentOutOfRangeException>(() => area[0]);
            Assert.AreEqual("Empty", area.ToString());
        }
    }

    [TestMethod]
    public void RectanglesFarFromEachOther_StayApart()
    {
        Rect32 caret = new(10, 10, 12, 30), clock = new(3000, 1900, 3080, 1920);
        var area = new PixelArea(caret).Union(clock);
        Assert.AreEqual(2, area.Count);
        Assert.AreEqual(caret, area[0]);
        Assert.AreEqual(clock, area[1]);
        Assert.AreEqual(FormattableString.Invariant($"{caret}, {clock}"), area.ToString());
        Assert.Throws<ArgumentOutOfRangeException>(() => area[2]);
        Assert.Throws<ArgumentOutOfRangeException>(() => area[-1]);

        // Near each other, they are one.
        area = new PixelArea(caret).Union(new Rect32(40, 10, 60, 30));
        Assert.AreEqual(1, area.Count);
        Assert.AreEqual(new Rect32(10, 10, 60, 30), area[0]);
    }

    [TestMethod]
    public void ARectangleThatGetsLarger_TakesTheOnesThatItTouches()
    {
        // The second and the third one are far from the first one. The last one joins the first with the second, and the result overlaps the third.
        var area = new PixelArea(new Rect32(0, 0, 100, 2000)).Union(new Rect32(1000, 0, 1100, 100)).Union(new Rect32(500, 1000, 600, 1100));
        Assert.AreEqual(3, area.Count);
        area = area.Union(new Rect32(50, 50, 1050, 60));
        Assert.AreEqual(1, area.Count);
        Assert.AreEqual(new Rect32(0, 0, 1100, 2000), area[0]);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(100)]
    [DataRow(10_000_000)]
    public void RandomAreas_HaveAllPixels_AndNoneTwice(int scale)
    {
        // Each pixel of the map stands for scale x scale pixels, which all are in or out together.
        var random = new Random(scale);
        var counts = new int[PixelArea.MaxCount + 1];
        for (var i = 0; i < 2000; i++)
        {
            var map = new bool[Size, Size];
            var area = PixelArea.Empty;
            var parts = random.Next(1, 14);
            for (var j = 0; j < parts; j++)
            {
                if (random.Next(5) == 0)
                {
                    var (first, second) = (Next(), Next());
                    Mark(map, first);
                    Mark(map, second);
                    area = area.Union(new PixelArea(Scale(first)).Union(Scale(second)));
                }
                else
                {
                    var rect = Next();
                    Mark(map, rect);
                    area = area.Union(Scale(rect));
                }
                Check(area, map);
            }
            counts[area.Count]++;

            // A part of it has exactly the pixels of this part.
            var view = Next();
            var part = area.Intersect(Scale(view));
            for (var y = 0; y < Size; y++)
            {
                for (var x = 0; x < Size; x++)
                {
                    Assert.AreEqual(Contains(area, x, y) && view.Contains(new Point32(x, y)), Contains(part, x, y));
                }
            }
        }
        Assert.IsTrue(scale == 1 || counts[1..].All(count => count > 0), string.Join(", ", counts));

        Rect32 Next()
        {
            // Many small ones, so that they do not all become one
            var limit = random.Next(4) == 0 ? 30 : 5;
            var (x, y) = (random.Next(-3, Size), random.Next(-3, Size));
            return new(x, y, Math.Min(Size, x + random.Next(limit)), Math.Min(Size, y + random.Next(limit)));
        }

        Rect32 Scale(Rect32 rect) => new(rect.Left * scale, rect.Top * scale, rect.Right * scale, rect.Bottom * scale);

        static void Mark(bool[,] map, Rect32 rect)
        {
            for (var y = Math.Max(rect.Top, 0); y < rect.Bottom; y++)
            {
                for (var x = Math.Max(rect.Left, 0); x < rect.Right; x++)
                {
                    map[x, y] = true;
                }
            }
        }

        bool Contains(PixelArea area, int x, int y) => CountOf(area, x, y) > 0;

        int CountOf(PixelArea area, int x, int y)
        {
            var count = 0;
            for (var i = 0; i < area.Count; i++)
            {
                count += area[i].Contains(new Point32(x * scale, y * scale)) ? 1 : 0;
            }
            return count;
        }

        void Check(PixelArea area, bool[,] map)
        {
            Assert.IsLessThanOrEqualTo(PixelArea.MaxCount, area.Count);
            for (var i = 0; i < area.Count; i++)
            {
                Assert.IsFalse(area[i].IsEmpty);
                for (var j = 0; j < i; j++)
                {
                    Assert.IsFalse(area[i].IntersectsWith(area[j]), $"{area}");
                }
            }
            for (var y = 0; y < Size; y++)
            {
                for (var x = 0; x < Size; x++)
                {
                    Assert.IsTrue(!map[x, y] || Contains(area, x, y), $"{x}, {y} is not in {area}");
                }
            }
        }
    }
}
