using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests how the shapes of a pass are divided into rare and common ones, against a slow way that looks at one instance at a time.</summary>
[TestClass]
[TestCategory("Part2")]
public sealed class InstanceRunsTests
{
    [TestMethod]
    [DataRow(1L)]
    [DataRow(100L)]
    [DataRow(2000L)]
    [DataRow(long.MaxValue)]
    public void Runs_AreTheOnesOfTheSlowWay(long minCommonPixels)
    {
        var random = new Random(1);
        var runs = new UnsafeList<InstanceRun>();
        for (var i = 0; i < 2000; i++)
        {
            // Some draws have no instance, and some have several. The instances to look at begin and end anywhere, also inside of a draw.
            var isRare = new bool[random.Next(1, 40)];
            var instances = new List<GpuInstance>();
            for (var draw = 0; draw < isRare.Length; draw++)
            {
                isRare[draw] = random.Next(3) == 0;
                for (var count = random.Next(4); count > 0; count--)
                {
                    instances.Add(GpuInstance.CreateSolid(random.Next(100), random.Next(100), random.Next(1, 40), random.Next(1, 40), draw));
                }
            }
            var first = random.Next(instances.Count + 1);
            var end = random.Next(3) == 0 ? instances.Count : random.Next(first, instances.Count + 1);

            InstanceRuns.Find(GetRanges(isRare), instances.ToArray(), first, end, minCommonPixels, ref runs);

            CollectionAssert.AreEqual(FindSlowly(isRare, instances, first, end, minCommonPixels), runs.AsSpan().ToArray(), $"Picture {i}");
        }
    }

    [TestMethod]
    public void OnlyManyGroups_NeedMorePixels()
    {
        Assert.AreEqual(1, InstanceRuns.GetMinCommonPixels(1));
        Assert.AreEqual(1, InstanceRuns.GetMinCommonPixels(InstanceRuns.MaxSeparateGroups));
        Assert.AreEqual(512 * 512, InstanceRuns.GetMinCommonPixels(InstanceRuns.MaxSeparateGroups + 1));
    }

    [TestMethod]
    public void RangeAfterADraw_IsTheFirstThatEndsAfterIt()
    {
        DrawRange[] ranges = [new(2, 4), new(7, 8), new(9, 20)];
        int[] expected = [0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2];
        for (var draw = 0; draw < expected.Length; draw++)
        {
            Assert.AreEqual(expected[draw], InstanceRuns.FindRange(ranges, draw), $"Draw {draw}");
        }
        Assert.AreEqual(2, InstanceRuns.FindRange(ranges, 19));
        Assert.AreEqual(3, InstanceRuns.FindRange(ranges, 20));
        Assert.AreEqual(0, InstanceRuns.FindRange([], 5));
    }

    [TestMethod]
    [DataRow(false, 1)]
    [DataRow(true, 1)]
    [DataRow(false, 100 * 100)]
    [DataRow(true, 100 * 100)]
    [DataRow(true, int.MaxValue)]
    public void InstancesOfAFrame_AreInTheOrderOfTheRuns(bool isAgain, int minClipPixels)
    {
        // The runs are found with a binary search. Tiles that are not ready come later, and in a clip with tiles the parts of a shape take turns.
        var (view, changes) = (new Rect32(0, 0, 256, 192), 0);
        for (var seed = 0; seed < 60; seed++)
        {
            var builder = new FrameBuilder(new(new()));
            var recorder = new PictureRecorder();
            new RandomScene(seed, new(view.Width, view.Height), 30, RandomSceneParts.All & ~RandomSceneParts.AnyImages).Record(recorder);
            for (var i = isAgain ? 0 : 1; i < 2; i++)
            {
                builder.Build(recorder.Content, Matrix3x2F64.Identity, view, hasDepth: true);
                builder.Layers.Complete(builder.Draws.Count);
            }
            var (before, solids) = (builder.Instances.AsSpan().ToArray(), builder.Solids.AsSpan().ToArray());

            builder.CompleteDraws(minClipPixels, int.MaxValue);

            Assert.IsNotEmpty(before);
            changes += before.AsSpan().SequenceEqual(builder.Instances.AsSpan()) ? 0 : 1;
            CollectionAssert.AreEquivalent(before, builder.Instances.AsSpan().ToArray());
            CollectionAssert.AreEquivalent(solids, builder.Solids.AsSpan().ToArray());
            foreach (var range in (DrawRange[])[.. builder.RareDraws, .. builder.ClipDraws])
            {
                foreach (var instances in new[] { builder.Instances.AsSpan().ToArray(), builder.Solids.AsSpan().ToArray() })
                {
                    foreach (var draw in (int[])[range.First, range.End])
                    {
                        var first = Array.FindIndex(instances, instance => instance.DrawIndex >= draw);
                        Assert.IsFalse(first >= 0 && instances[first..].Any(instance => instance.DrawIndex < draw), $"Scene {seed}, draw {draw}");
                    }
                }
            }
        }
        if (minClipPixels == int.MaxValue)
        {
            Assert.AreEqual(0, changes);
        }
        else
        {
            Assert.IsGreaterThan(10, changes);
        }
    }

    [TestMethod]
    public void DrawsInClips_AreFoundWithoutALookAtAll()
    {
        // A frame that also has a rare paint looks at each draw. Without one, it only knows what the clips have said.
        var found = 0;
        for (var seed = 0; seed < 100; seed++)
        {
            var recorder = new PictureRecorder();
            new RandomScene(seed, new(256, 192), 30, RandomSceneParts.Clips | RandomSceneParts.Text | RandomSceneParts.LongPaths).Record(recorder);
            var ranges = GetRareDraws(recorder, out var count);
            found += ranges.Length;

            recorder.FillRect(new(0, 0, 256, 192), Colors.Teal);
            recorder.FillRect(new(0, 0, 256, 192), new LinearGradient(new(0, 0), new(5, 5), Colors.Red, Colors.Blue) { Spread = GradientSpread.Repeat });
            CollectionAssert.AreEqual((DrawRange[])[.. ranges, new(count + 1, count + 2)], GetRareDraws(recorder, out _), $"Scene {seed}");
        }
        Assert.IsGreaterThan(100, found);

        static DrawRange[] GetRareDraws(PictureRecorder recorder, out int count)
        {
            var builder = new FrameBuilder(new(new()));
            builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, 256, 192), hasDepth: false);
            builder.Layers.Complete(builder.Draws.Count);
            builder.CompleteDraws(long.MaxValue);
            count = builder.Draws.Count;
            return builder.RareDraws.ToArray();
        }
    }

    [TestMethod]
    public void DrawsInClipsWithAShape_AreFound()
    {
        var (view, found, many) = (new Rect32(0, 0, 256, 192), 0, 0);
        for (var seed = 0; seed < 100; seed++)
        {
            var recorder = new PictureRecorder();
            new RandomScene(seed, new(view.Width, view.Height), 40, RandomSceneParts.Clips | RandomSceneParts.Text | RandomSceneParts.Gradients).Record(recorder);
            var builder = new FrameBuilder(new(new()));
            builder.Build(recorder.Content, Matrix3x2F64.Identity, view, hasDepth: seed % 2 == 0);
            builder.Layers.Complete(builder.Draws.Count);
            builder.CompleteDraws(1, int.MaxValue);
            Assert.IsFalse(builder.HasCommonClips);
            var (rareDraws, clipDraws) = (builder.RareDraws.ToArray(), builder.ClipDraws.ToArray());
            for (var i = 0; i < builder.Draws.Count; i++)
            {
                if (!Contains(rareDraws, i))
                {
                    var hasShape = builder.Clips[(int)builder.Draws[i].Clip].Shape != GpuShape.None;
                    Assert.AreEqual(hasShape, Contains(clipDraws, i), $"Scene {seed}, draw {i}");
                    found += hasShape ? 1 : 0;
                }
            }

            // If there are more groups than the limit, the rare ones are still separate.
            var groups = rareDraws.Length + clipDraws.Length;
            builder.CompleteDraws(1, groups);
            Assert.HasCount(clipDraws.Length, builder.ClipDraws.ToArray());
            builder.CompleteDraws(1, groups - 1);
            Assert.AreEqual(clipDraws.Length > 0, builder.HasCommonClips);
            Assert.IsTrue(builder.ClipDraws.IsEmpty);
            CollectionAssert.AreEqual(rareDraws, builder.RareDraws.ToArray());
            many += builder.HasCommonClips ? 1 : 0;
        }
        Assert.IsGreaterThan(100, found);
        Assert.IsGreaterThan(20, many);

        static bool Contains(DrawRange[] ranges, int draw) => ranges.Any(range => draw >= range.First && draw < range.End);
    }

    [TestMethod]
    public void InsideOfALargeClip_IsCommon()
    {
        // The clip cuts some parts of the shape. The others only are worth a draw call of their own if it is large.
        var recorder = new PictureRecorder();
        using (recorder.Clip(new PathBuilder().MoveTo(new(100, 0)).LineTo(new(200, 200)).LineTo(new(0, 180)).Close().Build()))
        {
            recorder.FillRect(new(0, 0, 200, 200), Colors.Teal);
        }
        foreach (var (minClipPixels, end) in new[] { (200 * 200, 1), (200 * 200 + 1, 2) })
        {
            var builder = new FrameBuilder(new(new()));
            builder.Build(recorder.Content, Matrix3x2F64.Identity, new(0, 0, 256, 256), hasDepth: false);
            builder.Layers.Complete(builder.Draws.Count);
            builder.CompleteDraws(minClipPixels);
            CollectionAssert.AreEqual(new DrawRange[] { new(0, end) }, builder.RareDraws.ToArray());
            Assert.Contains(static instance => instance.DrawIndex == 0, builder.Instances.AsSpan().ToArray());
            Assert.Contains(static instance => instance.DrawIndex == 1, builder.Instances.AsSpan().ToArray());
        }
    }

    private static DrawRange[] GetRanges(bool[] isRare)
    {
        var ranges = new List<DrawRange>();
        for (var draw = 0; draw < isRare.Length; draw++)
        {
            if (isRare[draw] && draw > 0 && isRare[draw - 1])
            {
                ranges[^1] = ranges[^1] with { End = draw + 1 };
            }
            else if (isRare[draw])
            {
                ranges.Add(new(draw, draw + 1));
            }
        }
        return [.. ranges];
    }

    // Each stretch of common instances with too few pixels becomes rare, if there is a rare one beside it.
    private static InstanceRun[] FindSlowly(bool[] isRare, List<GpuInstance> instances, int first, int end, long minCommonPixels)
    {
        var kinds = instances.Select(instance => isRare[instance.DrawIndex]).ToArray();
        var result = kinds.ToArray();
        for (var i = first; i < end; i++)
        {
            var (start, stop, pixels) = (i, i, 0L);
            for (; start > first && !kinds[start - 1]; start--)
            {
            }
            for (; stop < end && !kinds[stop]; stop++)
            {
            }
            for (var j = start; j < stop; j++)
            {
                pixels += (long)instances[j].Bounds.Width * instances[j].Bounds.Height;
            }
            result[i] = kinds[i] || ((start > first || stop < end) && pixels < minCommonPixels);
        }
        var runs = new List<InstanceRun>();
        for (var i = first; i < end; i++)
        {
            if (i > first && result[i] == result[i - 1])
            {
                runs[^1] = runs[^1] with { End = i + 1 };
            }
            else
            {
                runs.Add(new(i, i + 1, result[i]));
            }
        }
        return [.. runs];
    }
}
