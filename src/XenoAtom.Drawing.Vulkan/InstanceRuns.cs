// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Instances that follow each other and have the same pipeline.</summary>
/// <param name="First">The first one.</param>
/// <param name="End">The one after the last.</param>
/// <param name="IsSeparate">Whether they need another shader than the others, which can have a faster one.</param>
internal readonly record struct InstanceRun(int First, int End, bool IsSeparate);

/// <summary>
/// Divides the shapes of a pass, so that a rare one, or one in a clip with a shape, does not make the shader of all others slower. The order of drawing
/// stays, so each run is a draw call.
/// It knows no object of the GPU.
/// </summary>
internal static class InstanceRuns
{
    /// <summary>
    /// Up to so many groups of rare shapes and of shapes in clips, each one has draw calls of its own: together, they take less than 0.05 ms. The same number
    /// of effects in a pass does.
    /// </summary>
    internal const int MaxSeparateGroups = 16;

    /// <summary>
    /// From so many pixels on, common shapes are worth two more changes of the pipeline. These take about 2 us of the processor and 0.4 us of the GPU, which
    /// is what the faster shader saves for so many pixels of an image.
    /// </summary>
    internal const int MinCommonPixels = 512 * 512;

    /// <summary>
    /// Gets how many pixels common shapes between two rare ones, or between two effects, need for a draw call of their own. With few groups any number is enough, so the shader of a
    /// shape does not depend on what else is in the area that a frame draws again.
    /// </summary>
    /// <param name="groupCount">How many groups of rare draws the frame has, the length of <see cref="FrameBuilder.RareDraws"/>, or how many effects a pass has.</param>
    public static long GetMinCommonPixels(int groupCount) => groupCount <= MaxSeparateGroups ? 1 : MinCommonPixels;

    /// <summary>Finds the runs of some instances.</summary>
    /// <param name="draws">The draws that need another shader, in their order: <see cref="FrameBuilder.RareDraws"/> or <see cref="FrameBuilder.ClipDraws"/>.</param>
    /// <param name="instances">The instances of a pass, in the order of their draws.</param>
    /// <param name="first">The first one to look at.</param>
    /// <param name="end">The one after the last.</param>
    /// <param name="minCommonPixels">Other shapes beside these that have fewer pixels go into the same run.</param>
    /// <param name="runs">Gets the runs, in the order of the instances. All of them together have each instance once.</param>
    public static void Find(ReadOnlySpan<DrawRange> draws, ReadOnlySpan<GpuInstance> instances, int first, int end, long minCommonPixels, ref UnsafeList<InstanceRun> runs)
    {
        runs.Clear();
        if (first >= end)
        {
            return;
        }
        var position = first;
        for (var i = FindRange(draws, instances[first].DrawIndex); i < draws.Length; i++)
        {
            var start = Math.Max(ImageBatches.Find(draws[i].First, instances), first);
            if (start >= end)
            {
                break;
            }
            var stop = Math.Min(ImageBatches.Find(draws[i].End, instances), end);
            if (start >= stop)
            {
                continue; // Nothing of them is visible, or it is in another list
            }
            if (HasFewPixels(instances[position..start], minCommonPixels))
            {
                start = position;
            }
            else
            {
                runs.Add(new(position, start, false));
            }
            if (runs.Count > 0 && runs[runs.Count - 1].IsSeparate)
            {
                runs[runs.Count - 1] = runs[runs.Count - 1] with { End = stop };
            }
            else
            {
                runs.Add(new(start, stop, true));
            }
            position = stop;
        }
        if (position == end)
        {
            return;
        }
        if (runs.Count > 0 && HasFewPixels(instances[position..end], minCommonPixels))
        {
            runs[runs.Count - 1] = runs[runs.Count - 1] with { End = end };
        }
        else
        {
            runs.Add(new(position, end, false));
        }
    }

    /// <summary>Finds the first range that ends after a draw.</summary>
    /// <param name="ranges">The ranges, in the order of their draws.</param>
    /// <param name="draw">The draw.</param>
    public static int FindRange(ReadOnlySpan<DrawRange> ranges, int draw)
    {
        var (first, end) = (0, ranges.Length);
        while (first < end)
        {
            var middle = (first + end) >>> 1;
            if (ranges[middle].End <= draw)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }
        return first;
    }

    /// <summary>Gets whether some instances together have fewer pixels than a limit.</summary>
    /// <param name="instances">The instances.</param>
    /// <param name="minPixels">The limit.</param>
    public static bool HasFewPixels(ReadOnlySpan<GpuInstance> instances, long minPixels)
    {
        var pixels = 0L;
        foreach (ref readonly var instance in instances)
        {
            var bounds = instance.Bounds;
            pixels += (long)bounds.Width * bounds.Height;
            if (pixels >= minPixels)
            {
                return false;
            }
        }
        return true;
    }
}
