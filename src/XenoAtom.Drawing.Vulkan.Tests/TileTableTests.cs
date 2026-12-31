using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests the table of <see cref="TileCache"/>, also with keys whose hash codes are the same, and what makes these codes. No GPU is needed.</summary>
[TestClass]
[TestCategory("Part1")]
public sealed class TileTableTests
{
    [TestMethod]
    [DataRow(1UL)]
    [DataRow(3UL)]
    [DataRow(ulong.MaxValue)]
    public void KeysWithTheSameHashCode_HaveTheirOwnPlaces(ulong hashCount)
    {
        // The first row has one hash code for all keys, the second three that follow each other, and the last one a hash code for each key. All of them are
        // at the end of the numbers, so the next place after the last one is 0.
        var random = new RandomNumbers(1);
        var (table, other) = (new TileTable<Key>(), new TileTable<Key>());
        var expected = new Dictionary<int, int>();
        for (var round = 0; round < 20; round++)
        {
            for (var i = 0; i < 200; i++)
            {
                var number = (int)random.Next(0, 150);
                ref var index = ref table.GetIndex(new(number, hashCount), out var exists);
                Assert.AreEqual(expected.TryGetValue(number, out var expectedIndex), exists);
                if (exists)
                {
                    Assert.AreEqual(expectedIndex, index);
                }

                // Also a place that is not new gets another index, when a shape needs more of its tiles.
                if (!exists || i % 5 == 0)
                {
                    index = expected[number] = round * 200 + i;
                }
            }

            // Some of the tiles go, also from the middle of keys with the same hash code, and the others get new places.
            var count = 0;
            var newIndices = new int[(round + 1) * 200];
            Array.Fill(newIndices, -1);
            foreach (var (number, index) in expected.ToArray())
            {
                if (random.Next(0, 3) < 1)
                {
                    expected.Remove(number);
                }
                else
                {
                    newIndices[index] = expected[number] = count++;
                }
            }
            table.CopyTo(newIndices, ref other);
            table.Clear();
            (table, other) = (other, table);
            if (round % 4 == 3)
            {
                table.TrimExcess();
            }
        }

        table.Clear();
        table.GetIndex(new(1, hashCount), out var isLeft);
        Assert.IsFalse(isLeft);
    }

    [TestMethod]
    public void KeysInTheSameOrder_NeedNoHashCode()
    {
        var table = new TileTable<Key>();
        int[] order = [.. Enumerable.Range(0, 100), 50, .. Enumerable.Range(100, 100)];
        for (var frame = 0; frame < 4; frame++)
        {
            Key.HashCodeCount = 0;
            for (var i = 0; i < order.Length; i++)
            {
                ref var index = ref table.GetIndex(new(order[i], ulong.MaxValue), out var exists);
                Assert.AreEqual(frame > 0 || i == 100, exists);
                Assert.IsTrue(!exists || index == order[i]);
                index = order[i];
            }

            // The key that is there twice has two others after it, so it is wrong about the next one each time.
            Assert.AreEqual(frame == 0 ? order.Length : 2, Key.HashCodeCount);
        }
    }

    [TestMethod]
    public void KeysThatAreMadeToCollide_HaveTheirOwnHashCodes()
    {
        // A product of 64 bits keeps a change of the highest bits where it is. So in a chain of products, a change of the next part can take it back, whatever
        // the chain starts with: of these keys, 256 have the same hash code there each time.
        var random = new Random(1);
        for (var round = 0; round < 10; round++)
        {
            var hash = new TileHash(random);
            var (codes, shortCodes) = (new HashSet<ulong>(), new HashSet<int>());
            for (var i = 0; i < 1 << 16; i++)
            {
                ulong first = (ulong)(i & 0xFF), second = (ulong)(i >> 8);
                var code = TileHash.Finish(hash.Get(1, 0x3FF0_0000_0000_0000 ^ (first << 56)) + hash.Get(2, second << 56 | second << 24));
                codes.Add(code);
                shortCodes.Add(code.GetHashCode()); // What a dictionary takes
            }
            Assert.IsGreaterThan((1 << 16) - 20, codes.Count);
            Assert.IsGreaterThan((1 << 16) - 20, shortCodes.Count);
        }
    }

    [TestMethod]
    [DataRow("Table")]
    [DataRow("Rectangles")]
    [DataRow("Circles")]
    [DataRow("Radii")]
    [DataRow("Strokes")]
    [DataRow("Paths")]
    [DataRow("Glyphs")]
    public void UsualKeys_ShareFewPlaces(string kind)
    {
        // Most numbers of a drawing are whole or half ones. As double, their low bits are 0, and so are the low bits of what they add to a hash code.
        const int count = 4000;
        var keys = CreateKeys(kind, count);
        var random = new Random(1);
        for (var round = 0; round < 20; round++)
        {
            var hash = new TileHash(random);
            var codes = keys.Select(key => key(hash)).ToArray();
            Assert.HasCount(count, codes.Distinct().ToArray());

            // UnsafeDictionary takes the remainder by a prime number, and other tables take the lowest bits.
            CheckPlaces(codes.Select(code => (uint)code.GetHashCode() % 4049), 4049);
            CheckPlaces(codes.Select(code => (uint)code.GetHashCode() & 4095), 4096);
        }

        void CheckPlaces(IEnumerable<uint> places, int placeCount)
        {
            // With random places, each key shares its place with about one other one.
            var groups = places.GroupBy(place => place).Select(group => group.Count()).ToArray();
            var pairs = groups.Sum(size => size * (size - 1L) / 2);
            Assert.IsLessThan(1.5 * count * (count - 1L) / 2 / placeCount, pairs);
            Assert.IsLessThan(16, groups.Max());
        }
    }

    private static List<Func<TileHash, ulong>> CreateKeys(string kind, int count)
    {
        var random = new RandomNumbers(1);
        double[] sizes = [10, 20.5, 32, 64, 100], radii = [2, 4, 6.5, 8];
        var keys = new List<Func<TileHash, ulong>>();
        if (kind is "Paths" or "Glyphs")
        {
            // Two objects can have the same hash code, and then so have their keys.
            var paths = Enumerable.Range(0, 200).Select(_ => new object()).DistinctBy(RuntimeHelpers.GetHashCode).Take(100).ToArray();
            for (var i = 0; i < count; i++)
            {
                // Each path or glyph at some sizes and places within a pixel, as when a drawing is zoomed
                var matrix = Matrix3x2F64.CreateScale(1 + i / 400 * 0.5) * Matrix3x2F64.CreateTranslation(i / 100 % 4 * 0.25, 0);
                var placement = new TilePlacement(new RectF64(0, 0, 10, 10), null, matrix, new(0, 0, 100, 100));
                if (kind == "Paths")
                {
                    var key = new TileCache.PathKey(paths[i % 100], FillRule.NonZero, null, placement);
                    keys.Add(hash => key.GetHash(hash));
                }
                else
                {
                    var key = new TileCache.GlyphKey((ulong)(i / 400) + 1, (uint)(i % 100) + 30, placement.Fraction);
                    keys.Add(hash => key.GetHash(hash));
                }
            }
            return keys;
        }

        var recorder = new PictureRecorder();
        var known = new HashSet<(RectF64, double)>();
        while (known.Count < count)
        {
            var i = known.Count;
            var place = new PointF64(random.NextInt(4000) * 0.5, random.NextInt(3000) * 0.5);
            double width = sizes[random.NextInt(5)], height = sizes[random.NextInt(5)], radius = radii[random.NextInt(4)];
            var rect = kind switch
            {
                "Table" => RectF64.FromSize(i % 50 * 60, i / 50 * 20, 59, 19),
                "Circles" => RectF64.FromSize(place.X, place.Y, width, width),
                "Radii" or "Strokes" => new RectF64(10, 10, 5000, 5000),
                _ => RectF64.FromSize(place.X, place.Y, width, height),
            };
            radius = kind is "Radii" or "Strokes" ? 1 + i * 0.5 : kind == "Rectangles" ? radius : 0;
            if (!known.Add((rect, radius)))
            {
                continue;
            }
            switch (kind)
            {
                case "Table":
                    recorder.FillRect(rect, Colors.Red);
                    break;
                case "Circles":
                    recorder.FillEllipse(rect, Colors.Red);
                    break;
                case "Strokes":
                    recorder.StrokeRect(rect, new Stroke(radius), Colors.Red);
                    break;
                default:
                    recorder.FillRoundedRect(new(rect, radius), Colors.Red);
                    break;
            }
        }
        var content = recorder.Content;
        foreach (ref readonly var command in content.Commands)
        {
            Stroke? stroke = command.Stroke == 0 ? null : content.GetStroke(command.Stroke);
            var placement = new TilePlacement(content.GetRect(command.Shape), stroke, Matrix3x2F64.Identity, new(0, 0, 10000, 10000));
            var key = new TileCache.ShapeKey(content, command, new(null, FillRule.NonZero, stroke, placement));
            keys.Add(hash => key.GetHash(hash));
        }
        return keys;
    }

    [TestMethod]
    public void EachPart_ChangesTheHashCode()
    {
        var hash = new TileHash(new Random(1));
        var codes = new HashSet<ulong>();
        for (var place = 0; place < TileHash.MaxParts; place++)
        {
            // The same part in another place is another key, and so is one with a change of a single bit.
            for (var bit = 0; bit < 64; bit++)
            {
                codes.Add(hash.Get(place, 1UL << bit) - hash.Get(place, 0UL));
            }
            Assert.AreEqual(hash.Get(place, 0.0), hash.Get(place, -0.0));
            Assert.AreNotEqual(hash.Get(place, 1.0), hash.Get(place, -1.0));
        }
        Assert.HasCount(TileHash.MaxParts * 64, codes);
        Assert.AreNotEqual(new TileHash().Get(0, 1UL), new TileHash().Get(0, 1UL)); // Another table has other random numbers
    }

    private readonly struct Key(int number, ulong hashCount) : ITileKey<Key>
    {
        [ThreadStatic]
        public static int HashCodeCount;

        private readonly int _number = number;

        public ulong GetHash(in TileHash hash)
        {
            HashCodeCount++;
            return ulong.MaxValue - (ulong)_number % hashCount;
        }

        public bool HasSameTiles(in Key other) => _number == other._number;
    }
}
