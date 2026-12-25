// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Helpers;

/// <summary>The points of an outline while it is made. Each thread keeps its lists for the next stroke.</summary>
/// <remarks>Arrays of the shared pool are free of allocations too, but a small stroke is a quarter faster with lists that are already there.</remarks>
internal sealed class StrokeLists
{
    [ThreadStatic]
    private static StrokeLists? t_lists;

    // Lists with more points than this are given up when many strokes in a row did not need them.
    private const int LargeCount = 1 << 14;
    private const int MaxUnusedCount = 1000;

    private StrokeLists? _next;
    private int _largestCount;
    private int _unusedCount;

    public UnsafeList<PointF64> Left = new(256);
    public UnsafeList<PointF64> Right = new(256);

    /// <summary>The ends of the ribs in a bend that is tighter than the stroke.</summary>
    public UnsafeList<PointF64> Bend = new(64);

    /// <summary>The parts of the outline that are ready, if a view hides what is between them.</summary>
    public UnsafeList<PointF64> Parts = new();

    /// <summary>Where each of <see cref="Parts"/> ends.</summary>
    public UnsafeList<int> PartEnds = new();

    /// <summary>Where each dash and each gap of a pattern ends.</summary>
    public UnsafeList<double> DashEnds = new();

    /// <summary>What somebody sees of the stroke. This one and the next are here because a stroke of one line would be slower with them on the stack.</summary>
    public StrokeView View;

    /// <summary>What cuts the contours into dashes.</summary>
    public DashWalker Dashes;

    /// <summary>Gets lists. A sink can draw a stroke itself, so the thread does not have them any more until <see cref="Return"/>.</summary>
    public static StrokeLists Rent()
    {
        var lists = t_lists ?? new StrokeLists();
        t_lists = lists._next;
        lists._next = null;
        return lists;
    }

    /// <summary>Starts another contour.</summary>
    public void Clear()
    {
        _largestCount = Math.Max(_largestCount, Math.Max(Math.Max(Parts.Count, DashEnds.Count), Math.Max(Left.Count, Right.Count)));
        Left.Clear();
        Right.Clear();
        Parts.Clear();
        PartEnds.Clear();
    }

    /// <summary>Gives the lists back to the thread.</summary>
    public void Return()
    {
        Clear();
        DashEnds.Clear();
        var isUnused = _largestCount <= LargeCount && Math.Max(Math.Max(Parts.Capacity, DashEnds.Capacity), Math.Max(Left.Capacity, Right.Capacity)) > LargeCount;
        _largestCount = 0;
        _unusedCount = isUnused ? _unusedCount + 1 : 0;
        if (_unusedCount < MaxUnusedCount)
        {
            // There can be others already, if the sink made a stroke too.
            _next = t_lists;
            t_lists = this;
        }
    }
}

internal static class PointListExtensions
{
    extension(ref UnsafeList<PointF64> list)
    {
        /// <summary>Adds some points of the list again.</summary>
        public void Repeat(int start, int count)
        {
            // The new place first, because it can move the list.
            var result = list.AddBatch(count);
            list.AsSpan().Slice(start, count).CopyTo(result);
        }

        public void AddRange(ReadOnlySpan<PointF64> points) => points.CopyTo(list.AddBatch(points.Length));

        /// <summary>Adds the points of another list, the last one first.</summary>
        public void AddReversed(ReadOnlySpan<PointF64> points)
        {
            var result = list.AddBatch(points.Length);
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = points[points.Length - 1 - i];
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private Span<PointF64> AddBatch(int count) => MemoryMarshal.CreateSpan(ref list.UnsafeGetBatch(count, 0), count);
    }
}
