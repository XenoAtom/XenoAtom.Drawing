// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Tests.Rendering;

[TestClass]
public sealed class LightSurfacesTests
{
    private const int MaxPixels = 1 << 20;

    [TestMethod]
    public void FinishedPictures_DoNotKeepTheMemoryOfLargeOnes()
    {
        // A blur needs a large picture for a short time, and leaves a small one that stays until the frame ends.
        var surfaces = new LightSurfaces(MaxPixels);
        for (var frame = 0; frame < 3; frame++)
        {
            surfaces.Begin();
            var finished = new List<LightSurface>();
            for (var i = 0; i < 50; i++)
            {
                var large = surfaces.TryRent(new(0, 0, 500, 500))!;
                var small = surfaces.TryRent(new(0, 0, 80, 80))!;
                surfaces.Return(large);
                finished.Add(small);
            }
            finished.ForEach(surfaces.Return);
            Assert.IsLessThanOrEqualTo((500 * 500 + 50 * 80 * 80) * 9 / 8, surfaces.Capacity);
        }
    }

    [TestMethod]
    public void NextFrames_HaveTheSameSurfaces()
    {
        // The pictures of a frame have random sizes, and go back in a random order.
        var surfaces = new LightSurfaces(1 << 24);
        for (var frame = 0; frame < 20; frame++)
        {
            surfaces.Begin();
            var capacity = surfaces.Capacity;
            var numbers = new Random(5);
            var used = new List<LightSurface>();
            for (var i = 0; i < 100; i++)
            {
                used.Add(surfaces.TryRent(Rect32.FromSize(-5, 7, numbers.Next(1, 300), numbers.Next(1, 300)))!);
                if (numbers.Next(2) == 0)
                {
                    var index = numbers.Next(used.Count);
                    surfaces.Return(used[index]);
                    used.RemoveAt(index);
                }
            }
            used.ForEach(surfaces.Return);
            Assert.IsTrue(frame == 0 || surfaces.Capacity == capacity, $"Frame {frame}");
        }
    }

    [TestMethod]
    public void LargeFrameAfterSmallAreas_HasItsSurfacesAgain()
    {
        // The small areas also take surfaces of the large frame, and leave others.
        for (var seed = 0; seed < 100; seed++)
        {
            var surfaces = new LightSurfaces(1 << 24);
            for (var round = 0; round < 4; round++)
            {
                Assert.IsTrue(DrawFrame(surfaces, seed, 400, FrameExtent.Complete) || round == 0, $"Seed {seed}, large frame of round {round}");
                for (var frame = 0; frame < 70; frame++)
                {
                    Assert.IsTrue(DrawFrame(surfaces, seed + 1000, 200, FrameExtent.Small) || (round == 0 && frame == 0), $"Seed {seed}, frame {frame} of round {round}");
                }
            }
        }

        // Returns whether all surfaces were there.
        static bool DrawFrame(LightSurfaces surfaces, int seed, int maxLength, FrameExtent extent)
        {
            surfaces.Begin(extent);
            var capacity = surfaces.Capacity;
            var numbers = new Random(seed);
            var used = new List<LightSurface>();
            for (var i = 0; i < 20; i++)
            {
                used.Add(surfaces.TryRent(Rect32.FromSize(0, 0, numbers.Next(1, maxLength), numbers.Next(1, maxLength)))!);
                if (numbers.Next(2) == 0)
                {
                    var index = numbers.Next(used.Count);
                    surfaces.Return(used[index]);
                    used.RemoveAt(index);
                }
            }
            used.ForEach(surfaces.Return);
            return surfaces.Capacity == capacity;
        }
    }

    [TestMethod]
    public void WhatHasAPlace_DependsOnlyOnTheSameFrame()
    {
        var surfaces = new LightSurfaces(MaxPixels);
        for (var frame = 0; frame < 10; frame++)
        {
            // The frames before this one leave surfaces of other sizes.
            surfaces.Begin();
            surfaces.Return(surfaces.TryRent(new(0, 0, 100 * frame + 1, 500))!);
            var first = surfaces.TryRent(new(0, 0, 1024, 512));
            var second = surfaces.TryRent(new(0, 0, 1024, 500));
            Assert.IsNotNull(first);
            Assert.IsNotNull(second);
            Assert.IsNull(surfaces.TryRent(new(0, 0, 1024, 13)), "All of them together are too many");
            Assert.IsNotNull(surfaces.TryRent(new(0, 0, 1024, 12)));
            surfaces.Return(first);
            surfaces.Return(second);
            Assert.IsNull(surfaces.TryRent(new(0, 0, 1024, 513)), "One is too large");
            Assert.IsLessThanOrEqualTo(MaxPixels * 5L / 4, surfaces.Capacity);
        }
    }

    [TestMethod]
    public void SmallPictures_StayWithinTheLimit()
    {
        var surfaces = new LightSurfaces(MaxPixels);
        for (var frame = 0; frame < 3; frame++)
        {
            surfaces.Begin();
            var used = new List<LightSurface>();
            while (used.Count < 1000 && surfaces.TryRent(new(0, 0, 3, 2)) is { } surface)
            {
                used.Add(surface);
            }
            Assert.HasCount(256, used);
            Assert.IsLessThanOrEqualTo(MaxPixels * 5L / 4, surfaces.Capacity);
            used.ForEach(surfaces.Return);
        }
    }

    [TestMethod]
    public void UnusedSurfaces_Go()
    {
        var surfaces = new LightSurfaces(MaxPixels);
        surfaces.Begin();
        surfaces.Return(surfaces.TryRent(new(0, 0, 500, 500))!);
        for (var frame = 0; frame < 61; frame++)
        {
            Assert.IsGreaterThanOrEqualTo(500 * 500, surfaces.Capacity);
            surfaces.Begin();
            surfaces.Return(surfaces.TryRent(new(0, 0, 10, 10))!);
        }
        Assert.IsLessThan(10_000, surfaces.Capacity);
    }
}
