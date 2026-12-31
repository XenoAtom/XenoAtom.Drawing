using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>The lists of the seamless layers, without a GPU.</summary>
[TestClass]
[TestCategory("Part5")]
public sealed class CellListsTests
{
    private const uint LargeBuffer = 1u << 30;

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(40, 30)]
    [DataRow(256, 256)]
    [DataRow(700, 300)]
    [DataRow(257, 513)]
    public void EachPixel_FindsAllInstances(int width, int height)
    {
        // Each one that covers a pixel is in a list of the pixel, from the front to the back, unless something opaque hides it.
        var random = new RandomNumbers(width);
        var lists = new CellLists(LargeBuffer);
        for (var i = 0; i < 40; i++)
        {
            var instances = CreateInstances(random, width, height, random.NextInt(60), i % 2 == 0);
            lists.Shrink(random.NextInt(lists.Cells.Count + 1), 0);
            var firstCell = lists.Cells.Count;
            Add(lists, new(width, height), instances);
            Assert.IsTrue(lists.TryEnd(out var cells));
            Assert.AreEqual((firstCell, lists.Cells.Count), (cells.First, cells.End));

            var cellOfPixels = new int[width * height];
            foreach (var index in Enumerable.Range(cells.First, cells.End - cells.First))
            {
                var place = lists.Cells[index].Place;
                foreach (var (x, y) in GetPixels(Rect32.Intersect(Rect32.FromSize((int)(place & 0xFFFF) * 16, (int)(place >> 16) * 16, 16, 16), new(0, 0, width, height))))
                {
                    Assert.AreEqual(0, cellOfPixels[y * width + x], "Two cells have a pixel");
                    cellOfPixels[y * width + x] = index + 1;
                }
            }
            for (var j = 0; j < 400; j++)
            {
                var (x, y) = (random.NextInt(width), random.NextInt(height));
                var expected = new List<int>();
                for (var k = instances.Count - 1; k >= 0; k--)
                {
                    if (instances[k].Covers(x, y))
                    {
                        expected.Add(k);
                        if (instances[k].IsOpaque)
                        {
                            break;
                        }
                    }
                }
                var actual = cellOfPixels[y * width + x] is > 0 and var cell ? Find(lists, lists.Cells[cell - 1], x, y) : [];

                // Others can be in the lists too: those that only come near the pixel, and those that something opaque hides.
                CollectionAssert.AreEqual(actual.OrderDescending().ToArray(), actual, $"Pixel {x}, {y}");
                CollectionAssert.AreEqual(expected, actual.Where(expected.Contains).ToArray(), $"Pixel {x}, {y}");
                foreach (var index in actual.Except(expected))
                {
                    Assert.IsTrue(instances[index].Pixels.Contains(new Point32(x, y)), $"Pixel {x}, {y}");
                }
            }
        }
    }

    [TestMethod]
    public void WhatIsHidden_NeedsNoEntries()
    {
        var lists = new CellLists(LargeBuffer);
        var view = new Rect32(0, 0, 640, 400);
        lists.Begin(new(640, 400));
        lists.Add(1000, view, isOpaque: true);
        for (var i = 999; i >= 0; i--)
        {
            lists.Add(i, i % 2 == 0 ? view : Rect32.FromSize(i / 2, i / 3, 20, 30), isOpaque: false);
        }
        Assert.IsTrue(lists.TryEnd(out _));
        Assert.AreEqual(3 * 2, lists.Entries.Count); // One for each block

        // Rows of cells that several of them hide together.
        lists.Shrink(0, 0);
        lists.Begin(new(32, 32));
        lists.Add(3, new(0, 0, 32, 10), isOpaque: true);
        lists.Add(2, new(0, 10, 32, 32), isOpaque: true);
        lists.Add(1, new(3, 3, 30, 30), isOpaque: false);
        Assert.IsTrue(lists.TryEnd(out var cells));
        Assert.AreEqual((4, 2 + 4), (cells.End - cells.First, lists.Entries.Count)); // The last one is hidden in all cells
    }

    [TestMethod]
    public void TheLimits_HoldAndLeaveNothing()
    {
        var random = new RandomNumbers(4);
        var lists = new CellLists(LargeBuffer);
        var instances = CreateInstances(random, 500, 300, 200, hasOpaque: false);
        Add(lists, new(500, 300), instances);
        Assert.IsTrue(lists.TryEnd(out _));
        var (cells, entries) = (lists.Cells.Count, lists.Entries.Count);
        lists.MaxEntries = entries;
        lists.Shrink(0, 0);
        Add(lists, new(500, 300), instances);
        Assert.IsTrue(lists.TryEnd(out _));

        // One more page, or one entry less.
        Add(lists, new(20, 20), [new Instance { Pixels = new(0, 0, 5, 5) }]);
        Assert.IsTrue(lists.IsFull);
        Assert.IsFalse(lists.TryEnd(out var range));
        Assert.AreEqual((cells, entries, 0), (lists.Cells.Count, lists.Entries.Count, range.End - range.First));
        lists.Shrink(0, 0);
        lists.MaxEntries = entries - 1;
        Add(lists, new(500, 300), instances);
        Assert.IsFalse(lists.TryEnd(out _));
        Assert.AreEqual((0, 0), (lists.Cells.Count, lists.Entries.Count));

        // A page without instances needs no place.
        lists.Begin(new(500, 300));
        lists.MaxEntries = 0;
        Assert.IsTrue(lists.TryEnd(out range));
        Assert.AreEqual(range.First, range.End);

        // A buffer for few cells.
        var few = new CellLists(100 * 20);
        Add(few, new(500, 300), instances);
        Assert.IsFalse(few.TryEnd(out _));
        Add(few, new(100, 100), [new Instance { Pixels = new(0, 0, 100, 100) }]);
        Assert.IsTrue(few.TryEnd(out _));
    }

    private static List<int> Find(CellLists lists, GpuCell cell, int x, int y)
    {
        var result = new List<int>();
        Add(cell.First, cell.Count, x & 15, y & 15);
        Add(cell.FirstOfBlock, cell.CountOfBlock, x & 255, y & 255);
        result.Sort(static (left, right) => right.CompareTo(left));
        Assert.HasCount(result.Count, result.Distinct());
        return result;

        void Add(uint first, uint count, int x, int y)
        {
            var last = int.MaxValue;
            for (var i = first; i < first + count; i++)
            {
                var entry = lists.Entries[(int)i];
                Assert.IsLessThan(last, (int)entry.Instance, "The order of a list");
                last = (int)entry.Instance;
                if (x >= (entry.Box & 255) && y >= ((entry.Box >> 8) & 255) && x <= ((entry.Box >> 16) & 255) && y <= entry.Box >> 24)
                {
                    result.Add((int)entry.Instance - 1);
                }
            }
        }
    }

    private static void Add(CellLists lists, Size32 size, List<Instance> instances)
    {
        lists.Begin(size);
        for (var i = instances.Count - 1; i >= 0; i--)
        {
            var instance = instances[i];
            if (instance.Shape is { } shape)
            {
                lists.AddTurned(i, instance.Pixels, shape);
            }
            else
            {
                lists.Add(i, instance.Pixels, instance.IsOpaque);
            }
        }
    }

    private static List<Instance> CreateInstances(RandomNumbers random, int width, int height, int count, bool hasOpaque)
    {
        var result = new List<Instance>();
        while (result.Count < count)
        {
            var isSmall = random.NextInt(2) == 0;
            var from = new Point32(random.NextInt(width), random.NextInt(height));
            var size = isSmall ? new Size32(1 + random.NextInt(40), 1 + random.NextInt(40)) : new(1 + random.NextInt(width), 1 + random.NextInt(height));
            if (random.NextInt(3) > 0)
            {
                result.Add(new() { Pixels = Rect32.Intersect(Rect32.FromSize(from.X, from.Y, size.Width, size.Height), new(0, 0, width, height)), IsOpaque = hasOpaque && random.NextInt(3) == 0 });
                continue;
            }

            // A thin or a thick rectangle that is turned around a point of the page. The matrix goes from pixels to its middle.
            var (sine, cosine) = MathF.SinCos((float)random.Next(0, 6.28));
            var scale = (float)Math.Exp(random.Next(-1, 1));
            var half = new Vector2((float)random.Next(1, width), (float)random.Next(0.1, random.NextInt(2) == 0 ? 3 : height));
            var shape = new GpuShape { X = from.X, Y = from.Y, Matrix = new Vector4(cosine, -sine, sine, cosine) * scale, HalfSize = half * scale, Offset = new((float)random.Next(-3, 3), (float)random.Next(-3, 3)) };
            var corners = new[] { new Vector2(-1, -1), new(1, -1), new(1, 1), new(-1, 1) }.Select(corner =>
            {
                var place = (corner * shape.HalfSize - shape.Offset) / scale;
                return new Vector2(cosine * place.X - sine * place.Y, sine * place.X + cosine * place.Y) + new Vector2(from.X, from.Y);
            }).ToArray();
            var bounds = new RectF64(corners.Min(static corner => corner.X), corners.Min(static corner => corner.Y), corners.Max(static corner => corner.X), corners.Max(static corner => corner.Y));
            var pixels = Rect32.Intersect(bounds.RoundOut(), new(0, 0, width, height));
            if (!pixels.IsEmpty)
            {
                result.Add(new() { Pixels = pixels, Shape = shape });
            }
        }
        return result;
    }

    private static IEnumerable<(int X, int Y)> GetPixels(Rect32 rect) => Enumerable.Range(rect.Top, rect.Height).SelectMany(y => Enumerable.Range(rect.Left, rect.Width).Select(x => (x, y)));

    private readonly struct Instance
    {
        public Rect32 Pixels { get; init; }

        public bool IsOpaque { get; init; }

        public GpuShape? Shape { get; init; }

        // Whether a sample of the pixel can be in it.
        public bool Covers(int x, int y)
        {
            if (!Pixels.Contains(new Point32(x, y)) || Shape is not { } shape)
            {
                return Pixels.Contains(new Point32(x, y));
            }
            for (var i = 0; i < 9; i++)
            {
                var place = new Vector2(x + i % 3 * 0.5f - shape.X, y + i / 3 * 0.5f - shape.Y);
                var inShape = new Vector2(shape.Matrix.X * place.X + shape.Matrix.Z * place.Y, shape.Matrix.Y * place.X + shape.Matrix.W * place.Y) + shape.Offset;
                if (Math.Abs(inShape.X) <= shape.HalfSize.X && Math.Abs(inShape.Y) <= shape.HalfSize.Y)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
