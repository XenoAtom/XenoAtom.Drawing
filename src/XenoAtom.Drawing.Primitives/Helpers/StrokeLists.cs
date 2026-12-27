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

    /// <summary>
    /// The lists after a huge stroke. The next strokes take them again, but a garbage collection frees them: the thread may never make another
    /// stroke that looks at the time.
    /// </summary>
    [ThreadStatic]
    private static WeakReference<StrokeLists?>? t_hugeLists;

    /// <summary>How long lists with more points than <see cref="LargeCount"/> stay when no stroke needs them, in milliseconds.</summary>
    /// <remarks>Not a number of strokes: a frame can have one stroke with very many points, and thousands of small ones.</remarks>
    public const long MaxUnusedTime = 10_000;

    /// <summary>How many strokes in a row do not need the large lists until one of them looks at the time. It takes a tenth of a small stroke.</summary>
    public const int StrokesPerLook = 64;

    /// <summary>With room for more points in a list, which are 16 MB, the lists are huge.</summary>
    private const int HugeCount = 1 << 20;

    private const int LargeCount = 1 << 14;

    public Action? Check;
    private StrokeLists? _next;
    private int _largestCount;
    private int _unusedCount;

    /// <summary>The <see cref="Environment.TickCount64"/> of the first look at the time since a stroke needed the large lists.</summary>
    public long UnusedSince;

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

    /// <summary>The whole view for counting dashes when only some of the outlines are needed.</summary>
    public StrokeView DashView;

    /// <summary>What cuts the contours into dashes.</summary>
    public DashWalker Dashes;

    /// <summary>Whether a contour of the stroke is solid because it has too many dashes.</summary>
    public bool HasTooManyDashes;

    /// <summary>The last segment that the view hides, if it is a curve. What comes after it can need its end for a join.</summary>
    public StrokeCurve HiddenCurve;

    /// <summary>Gets lists. A sink can draw a stroke itself, so the thread does not have them any more until <see cref="Return"/>.</summary>
    public static StrokeLists Rent()
    {
        var lists = t_lists ?? TakeHugeLists() ?? new StrokeLists();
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
        Check = null;
        Clear();
        DashEnds.Clear();
        var capacity = Math.Max(Math.Max(Parts.Capacity, DashEnds.Capacity), Math.Max(Left.Capacity, Right.Capacity));
        var isUnused = _largestCount <= LargeCount && capacity > LargeCount;
        _largestCount = 0;
        _unusedCount = isUnused ? _unusedCount + 1 : 0;
        if (_unusedCount == 0 || _unusedCount % StrokesPerLook != 0 || !IsOld())
        {
            if (capacity > HugeCount)
            {
                KeepHugeLists();
                return;
            }

            // There can be others already, if the sink made a stroke too.
            _next = t_lists;
            t_lists = this;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void KeepHugeLists() => (t_hugeLists ??= new(null)).SetTarget(this);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static StrokeLists? TakeHugeLists()
    {
        if (t_hugeLists is null || !t_hugeLists.TryGetTarget(out var lists))
        {
            return null;
        }
        t_hugeLists.SetTarget(null); // A stroke of the sink needs others
        return lists;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool IsOld()
    {
        var now = Environment.TickCount64;
        if (_unusedCount == StrokesPerLook)
        {
            UnusedSince = now;
        }
        return now - UnusedSince > MaxUnusedTime;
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
