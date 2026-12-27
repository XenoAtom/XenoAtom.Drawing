// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Tests which pixels stand for the ones beside an area.</summary>
[TestClass]
public sealed class FilterTilesTests
{
    private static readonly ImageTile[] s_tiles = [ImageTile.Clamp, ImageTile.Repeat, ImageTile.Mirror];

    [TestMethod]
    public void EachPixel_HasOneInTheArea()
    {
        // The area has the pixels 3, 4 and 5. These are the ones from -4 on.
        Check(ImageTile.Clamp, "3 3 3 3 3 3 3 3 4 5 5 5 5 5 5 5 5");
        Check(ImageTile.Repeat, "5 3 4 5 3 4 5 3 4 5 3 4 5 3 4 5 3");
        Check(ImageTile.Mirror, "3 3 4 5 5 4 3 3 4 5 5 4 3 3 4 5 5");

        // The reference that the pictures are compared with says the same.
        foreach (var tile in s_tiles)
        {
            for (var size = 1; size < 6; size++)
            {
                for (var pixel = -40; pixel < 40; pixel++)
                {
                    Assert.IsTrue(BlurReference.TryGetPlace(pixel, -7, size - 7, tile, out var expected));
                    Assert.AreEqual(expected, FilterTiles.GetPixel(pixel, -7, size - 7, tile), $"{tile}, {size} pixels, pixel {pixel}");
                }
            }
        }

        static void Check(ImageTile tile, string expected)
        {
            const int first = -4;
            var count = expected.Split(' ').Length;
            Assert.AreEqual(expected, string.Join(' ', Enumerable.Range(first, count).Select(pixel => FilterTiles.GetPixel(pixel, 3, 6, tile))), $"{tile}");
        }
    }

    [TestMethod]
    public void Pixels_AreARectangleAroundTheOnesThatAreRead()
    {
        foreach (var tile in s_tiles)
        {
            for (var size = 1; size < 6; size++)
            {
                for (var first = -20; first < 20; first++)
                {
                    for (var end = first + 1; end < 22; end++)
                    {
                        var read = Enumerable.Range(first, end - first).Select(pixel => FilterTiles.GetPixel(pixel, 0, size, tile)).ToArray();
                        var pixels = FilterTiles.GetPixels(first, end, 0, size, tile);
                        Assert.AreEqual((read.Min(), read.Max() + 1), pixels, $"{tile}, {size} pixels, from {first} to {end}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void ACopyOfTheArea_HasPixelsBesideEachOther()
    {
        foreach (var tile in (ImageTile[])[ImageTile.Repeat, ImageTile.Mirror])
        {
            for (var size = 1; size < 6; size++)
            {
                for (var pixel = -20; pixel < 20; pixel++)
                {
                    var end = (int)FilterTiles.GetEndOfCopy(pixel, 3, 3 + size);
                    Assert.IsInRange(pixel + 1, pixel + size, end);
                    var (first, last) = (FilterTiles.GetPixel(pixel, 3, 3 + size, tile), FilterTiles.GetPixel(end - 1, 3, 3 + size, tile));
                    Assert.AreEqual(end - 1 - pixel, Math.Abs(last - first), $"{tile}, {size} pixels, from {pixel} to {end}");
                    Assert.AreEqual(end + size, (int)FilterTiles.GetEndOfCopy(end, 3, 3 + size));
                }
            }
        }
        Assert.AreEqual((1L << 29) + 5, FilterTiles.GetEndOfCopy(7, 5, (1 << 29) + 5));
    }

    [TestMethod]
    public void ANearArea_GivesTheSame()
    {
        var random = new RandomNumbers(1);
        foreach (var tile in s_tiles)
        {
            for (var i = 0; i < 20_000; i++)
            {
                // Some areas end far away from the pixels, as the ones of a page that is much larger than its window.
                var (left, right) = (random.NextInt(3) == 0 ? -(1 << 29) : -random.NextInt(20), random.NextInt(3) == 0 ? 1 << 29 : 1 + random.NextInt(20));
                var first = random.NextInt(60) - 30;
                var pixels = new Rect32(first, 0, first + 1 + random.NextInt(30), 1);
                var area = new Rect32(left, -5, right, 5);
                var near = FilterTiles.GetNearArea(pixels, area, tile);
                Assert.IsTrue(area.Contains(near), $"{near} in {area}");
                for (var x = pixels.Left; x < pixels.Right; x++)
                {
                    Assert.AreEqual(FilterTiles.GetPixel(x, area.Left, area.Right, tile), FilterTiles.GetPixel(x, near.Left, near.Right, tile), $"{tile}, pixel {x} of {pixels} in {area}, and in {near}");
                }

                // A side that is far away from all pixels comes near them. A float has the center of each pixel in it, and the shader adds some of these numbers.
                if (tile != ImageTile.Repeat || (pixels.Left >= left && pixels.Right <= right))
                {
                    Assert.IsTrue(near.Left > -200 && near.Right < 200, $"{tile}: {near} for {pixels} in {area}");
                }
            }
        }
    }

    [TestMethod]
    public void HugeNumbers_StayInTheArea()
    {
        var random = new RandomNumbers(2);
        foreach (var tile in s_tiles)
        {
            for (var i = 0; i < 5000; i++)
            {
                var first = random.NextInt(1 << 30) - (1 << 29);
                var end = first + 1 + random.NextInt((1 << 29) - Math.Max(first, 0));
                var pixel = random.NextInt(int.MaxValue) - (1 << 30);
                Assert.IsInRange(first, end - 1, FilterTiles.GetPixel(pixel, first, end, tile));
            }
        }
    }
}
