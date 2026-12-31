using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

[TestClass]
[TestCategory("Part6")]
public sealed class GlyphShelvesTests
{
    [TestMethod]
    public void Places_AreInTheAtlasAndDoNotOverlap()
    {
        var random = new RandomNumbers(1);
        for (var i = 0; i < 20; i++)
        {
            var maxHeight = 16 << random.NextInt(6);
            var isTaken = new bool[maxHeight * GlyphShelves.Width];
            var shelves = new GlyphShelves();
            var maxSize = random.NextInt(100) + 1;
            var takenArea = 0;
            while (true)
            {
                int width = random.NextInt(maxSize) + 1, height = Math.Min(random.NextInt(maxSize) + 1, GlyphShelves.MaxHeight);
                if (!shelves.TryAdd(width, height, maxHeight, out var x, out var bottom))
                {
                    break;
                }
                takenArea += GlyphShelves.GetArea(width, height);
                Assert.IsInRange(height, shelves.Height, bottom);
                for (var y = maxHeight - bottom; y < maxHeight - bottom + height; y++)
                {
                    var row = isTaken.AsSpan(y * GlyphShelves.Width + x, width);
                    Assert.IsFalse(row.Contains(true));
                    row.Fill(true);
                }
            }
            Assert.IsInRange(0, maxHeight, shelves.Height);

            // What is neither free nor taken is at the ends of the rows.
            var lostArea = shelves.Height * GlyphShelves.Width - takenArea - shelves.FreeArea;
            Assert.IsInRange(0, shelves.Height * maxSize, lostArea);
        }
    }
}
