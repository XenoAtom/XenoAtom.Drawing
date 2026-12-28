// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Drawing.Testing;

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
            Assert.IsLessThanOrEqualTo((long)MaxPixels, surfaces.Capacity);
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
            Assert.IsLessThanOrEqualTo((long)MaxPixels, surfaces.Capacity);
            used.ForEach(surfaces.Return);
        }
    }

    [TestMethod]
    public void SpareMemory_GoesAfter600FramesBelowOneQuarter()
    {
        var surfaces = new LightSurfaces(MaxPixels);
        surfaces.Begin();
        surfaces.Return(surfaces.TryRent(new(0, 0, 500, 500))!);
        var capacity = surfaces.Capacity;
        // Drawing only the caret, or scrolling part of the window, leaves the complete frame ready.
        for (var frame = 0; frame <= ListUse.FrameCount; frame++)
        {
            surfaces.Begin(frame == 0 ? FrameExtent.Large : FrameExtent.Small);
            surfaces.Return(surfaces.TryRent(new(0, 0, 10, 10))!);
        }
        Assert.AreEqual(capacity, surfaces.Capacity);
        for (var frame = 0; frame < ListUse.FrameCount; frame++)
        {
            surfaces.Begin();
            Assert.AreEqual(capacity, surfaces.Capacity);
            surfaces.Return(surfaces.TryRent(new(0, 0, 100, 100))!);
            surfaces.EndFrame();
        }
        Assert.IsInRange(10_000L, capacity / 4 - 1, surfaces.Capacity);
        Assert.AreEqual(0, AllocatedBytes.Count(Draw, Draw));

        void Draw()
        {
            surfaces.Begin();
            surfaces.Return(surfaces.TryRent(new(0, 0, 100, 100))!);
            surfaces.EndFrame();
        }
    }

    [TestMethod]
    public void UnusedMemory_GoesAfter120FramesEvenAfterSmallerPictures()
    {
        var surfaces = new LightSurfaces(MaxPixels);
        surfaces.Begin();
        Assert.IsNotNull(surfaces.TryRent(new(0, 0, 500, 500)));
        surfaces.EndFrame();
        for (var i = 0; i < ListUse.FrameCount - 60; i++)
        {
            surfaces.Begin();
            Assert.IsNotNull(surfaces.TryRent(new(0, 0, 100, 100)));
            surfaces.EndFrame();
        }
        for (var i = 0; i < 120; i++)
        {
            surfaces.Begin();
            surfaces.EndFrame(interrupted: true);
            Assert.IsGreaterThan(0L, surfaces.Capacity);
            surfaces.Begin();
            surfaces.EndFrame();
        }
        Assert.AreEqual(0L, surfaces.Capacity);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ShrinkingWhileDrawingSmallAreas_KeepsTheLastLargePicture(bool complete)
    {
        var surfaces = new LightSurfaces(MaxPixels);
        // The large redraw replaces this one. An earlier complete frame would still be protected.
        Draw(FrameExtent.Large, 500);
        Draw(complete ? FrameExtent.Complete : FrameExtent.Large, 150);
        for (var i = 0; i < ListUse.FrameCount; i++)
        {
            Draw(FrameExtent.Small, 10);
        }
        Assert.IsInRange(150 * 150L, 500 * 500L / 4, surfaces.Capacity);

        void Draw(FrameExtent kind, int side)
        {
            surfaces.Begin(kind);
            surfaces.Return(surfaces.TryRent(new(0, 0, side, side))!);
            surfaces.EndFrame();
        }
    }

    [TestMethod]
    public void ScatteredSpace_FitsAnotherSizeWithoutGrowing()
    {
        const int unit = 4096;
        var surfaces = new LightSurfaces(8 * unit);
        var small = new Rect32(0, 0, 64, 64);
        var pictures = new LightSurface[8];
        Assert.AreEqual(0, AllocatedBytes.Count(Fill, Reuse));

        void Fill()
        {
            surfaces.Begin();
            for (var i = 0; i < pictures.Length; i++)
            {
                pictures[i] = surfaces.TryRent(small)!;
                pictures[i].GetRow(63).Fill(new Vector4(i));
            }
        }

        void Reuse()
        {
            for (var i = 0; i < pictures.Length; i += 2)
            {
                surfaces.Return(pictures[i]);
            }
            var large = surfaces.TryRent(new(0, 0, 256, 64))!;
            large.GetRow(63).Clear();
            for (var i = 1; i < pictures.Length; i += 2)
            {
                if (pictures[i].GetRow(63).ContainsAnyExcept(new Vector4(i)))
                {
                    Assert.Fail($"Overwrote picture {i}");
                }
            }
            surfaces.EndFrame();
        }
    }

    [TestMethod]
    public void ReplacingSmallInputs_DoesNotMoveTheLargePicturesEachTime()
    {
        // The large pictures leave room for one output. Each step replaces its input with a picture one pixel wider.
        const int steps = 32, unit = 4096;
        var surfaces = new LightSurfaces((steps + 2 * 128 + 2) * unit);
        surfaces.Begin();
        var inputs = new LightSurface[steps];
        for (var i = 0; i < steps; i++)
        {
            inputs[i] = surfaces.TryRent(new(0, 0, 64, 64))!;
        }
        var first = surfaces.TryRent(new(0, 0, 1024, 512))!;
        var second = surfaces.TryRent(new(0, 0, 1024, 512))!;
        var moves = 0;
        foreach (var input in inputs)
        {
            var before = (first.Start, second.Start);
            Assert.IsNotNull(surfaces.TryRent(new(0, 0, 65, 64)));
            surfaces.Return(input);
            if (before != (first.Start, second.Start))
            {
                moves++;
            }
        }
        Assert.IsLessThanOrEqualTo(1, moves);
        surfaces.EndFrame();
    }

    [TestMethod]
    public void WideRows_KeepTheirPixelsAsOtherSurfacesComeAndGo()
    {
        var surfaces = new LightSurfaces(MaxPixels);
        surfaces.Begin();
        var first = surfaces.TryRent(new(0, 0, 512, 512))!;
        var wide = surfaces.TryRent(Rect32.FromSize(-12, -1, 150_001, 2))!;
        wide.GetRow(-1).Fill(Vector4.One);
        wide.GetRow(0).Fill(Vector4.UnitX);
        surfaces.Return(first);
        var other = surfaces.TryRent(new(0, 0, 1024, 512))!;
        for (var y = 0; y < 512; y++)
        {
            other.GetRow(y).Clear();
        }
        Assert.AreEqual(150_001, wide.GetRow(-1).Length);
        Assert.IsFalse(wide.GetRow(-1).ContainsAnyExcept(Vector4.One));
        Assert.IsFalse(wide.GetRow(0).ContainsAnyExcept(Vector4.UnitX));
        surfaces.EndFrame();
        Assert.AreEqual(0L, surfaces.UsedPixels);
    }

    [TestMethod]
    public void RandomRentals_RespectPixelLimitsAndPreserveLiveRows()
    {
        const int limit = 1 << 17;
        var surfaces = new LightSurfaces(limit);
        var random = new Random(217);
        var live = new List<(LightSurface Surface, Rect32 Pixels, Vector4 Color)>();
        for (var frame = 0; frame < 30; frame++)
        {
            surfaces.Begin();
            live.Clear();
            long used = 0, rented = 0;
            for (var i = 0; i < 80; i++)
            {
                if (live.Count > 0 && random.Next(3) == 0)
                {
                    var index = random.Next(live.Count);
                    var item = live[index];
                    Check(item);
                    surfaces.Return(item.Surface);
                    live.RemoveAt(index);
                    used -= Charge(item.Pixels);
                }
                else
                {
                    var area = Rect32.FromSize(-7, 11, random.Next(1, 380), random.Next(1, 235));
                    var budget = random.Next(4) == 0 ? limit / 2 : limit;
                    surfaces.MaxUsedPixels = budget;
                    var surface = surfaces.TryRent(area);
                    var count = Charge(area);
                    Assert.AreEqual(area.Width * area.Height <= limit / 2 && used + count <= budget, surface is not null);
                    if (surface is not null)
                    {
                        used += count;
                        rented += count;
                        var color = new Vector4(i, frame, 1, 0);
                        live.Add((surface, area, color));
                        for (var y = area.Top; y < area.Bottom; y++)
                        {
                            surface.GetRow(y).Fill(color with { W = y });
                        }
                    }
                }
                Assert.AreEqual(used, surfaces.UsedPixels);
                Assert.AreEqual(rented, surfaces.RentedPixels);
                Assert.IsLessThanOrEqualTo((long)limit, surfaces.Capacity);
            }
            live.ForEach(Check);
            surfaces.EndFrame(); // Also return what an interrupted frame left behind.
            Assert.AreEqual(0L, surfaces.UsedPixels);
        }

        static int Charge(Rect32 area) => Math.Max(4096, area.Width * area.Height);

        static void Check((LightSurface Surface, Rect32 Pixels, Vector4 Color) item)
        {
            Assert.AreEqual(item.Pixels, item.Surface.Pixels);
            for (var y = item.Pixels.Top; y < item.Pixels.Bottom; y++)
            {
                var row = item.Surface.GetRow(y);
                Assert.AreEqual(item.Pixels.Width, row.Length);
                Assert.IsFalse(row.ContainsAnyExcept(item.Color with { W = y }));
            }
        }
    }
}
