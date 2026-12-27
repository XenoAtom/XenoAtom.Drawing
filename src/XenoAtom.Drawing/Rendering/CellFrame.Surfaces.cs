// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>Memory that a part of a frame can have too little of.</summary>
[Flags]
internal enum CellMemory
{
    None = 0,

    /// <summary>The surfaces for the pictures of blurs, graphs, planes and backdrops.</summary>
    Surfaces = 1,

    /// <summary>The places for items, and for their paints and glyphs.</summary>
    Items = 2,
}

// What a smaller part of a frame needs. Each division of a frame walks over all of its commands again, and draws its pictures again. So it has to help.
internal sealed partial class CellFrame
{
    // The parts of the frame for which a walk counts surfaces. It does not enter layers with steps and planes.
    private UnsafeList<SurfaceNeed> _needs = new();
    private bool _isCounting;

    // What is left out if it has no place, because a smaller part would need as much.
    private CellMemory _canLack;

    /// <summary>Gets what there was too little of, in what was built and drawn until now.</summary>
    public CellMemory Missing => (LacksMemory ? CellMemory.Surfaces : CellMemory.None) | (HasTooManyItems ? CellMemory.Items : CellMemory.None);

    private bool HasTooManyItems => Items.Count >= _maxItems || LacksPaintsOrGlyphs;

    private bool LacksPaintsOrGlyphs
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _paints.IsFull || !_paints.HasPlaceForParts || Glyphs.IsFull;
    }

    // Whether the rows of cells have too many items together. Fewer rows have fewer, so nobody asks if it helps to divide them. Only what backdrops read can stay the
    // same, and a frame has no surfaces for so many of them.
    private bool HasTooManyRowItems => Items.Count >= _sureItems && CountRowItems() >= _maxRowItems;

    // Counts the items that are new since the last time.
    private int CountRowItems()
    {
        foreach (ref readonly var item in Items.AsSpan()[_countedItems..])
        {
            _rowItemCount += CountRows(item.Pixels);
        }
        _countedItems = Items.Count;
        return _rowItemCount;
    }

    // Whether there is a place for one more item and its rows, and for how many more there surely is one.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool HasPlaceForItem()
    {
        var places = _maxRowItems - CountRowItems();
        if (Items.Count >= _maxItems || places <= 0)
        {
            return false;
        }
        _sureItems = Math.Min(_maxItems, Items.Count + Math.Max(1, places / Math.Max(1, _rows.Count)));
        return true;
    }

    // Whether a smaller part of the frame is drawn, and not this one.
    private bool MustBeDivided => !_isLimited && ((Missing & ~_canLack) != CellMemory.None || HasTooManyRowItems);

    private bool CanLackSurfaces => _isLimited || (_canLack & CellMemory.Surfaces) != CellMemory.None;

    /// <summary>Finds out if it helps to divide a view that has too little memory. What was built is gone then.</summary>
    /// <param name="content">What was built.</param>
    /// <param name="missing">What there is too little of. It helps if there is more of one of these.</param>
    /// <param name="view">The view.</param>
    /// <param name="halves">Its halves, which are replaced by the others if these do not help.</param>
    /// <param name="others">Its halves in the other direction, or the same ones.</param>
    /// <returns>Whether the halves have enough, or need clearly less than the view.</returns>
    public bool HelpsToDivide(in PictureContent content, CellMemory missing, Rect32 view, ref (Rect32 First, Rect32 Second) halves, (Rect32 First, Rect32 Second) others)
    {
        if ((missing & CellMemory.Items) != CellMemory.None && !HasSameItemsInEachCell(view))
        {
            return true;
        }
        if ((missing & CellMemory.Surfaces) == CellMemory.None || !TryCountSurfaces(content, [view, halves.First, halves.Second, others.First, others.Second]))
        {
            return false;
        }
        if (NeedsLess(_needs[0], _needs[1], _needs[2]))
        {
            return true;
        }
        halves = others;
        return NeedsLess(_needs[0], _needs[3], _needs[4]);

        // The count can be too small. If it says that the view has a place too, it does not know what was missing.
        static bool NeedsLess(in SurfaceNeed all, in SurfaceNeed one, in SurfaceNeed other)
            => (all.Missing > 0 && one.Missing <= 0 && other.Missing <= 0) || 4 * (one.Pixels + other.Pixels) < 7 * all.Pixels;
    }

    // Whether nearly all items that had a place lie over the whole view, so that a single cell would have too many too. Nothing is known about glyphs, because one
    // item can have all of them. If there is no place for a paint, only the items with one count.
    private bool HasSameItemsInEachCell(Rect32 view)
    {
        if (Glyphs.IsFull)
        {
            return false;
        }
        var (count, otherCount, hasPaints) = (0, 0, _paints.IsFull || !_paints.HasPlaceForParts);
        foreach (ref readonly var item in Items.AsSpan())
        {
            // A layer has none in a cell without its content
            if ((item.Kind is not (CellItemKind.LayerStart or CellItemKind.LayerEnd) || item.BlendMode.ReachesOut()) && (item.Paint != 0 || !hasPaints))
            {
                var pixels = item.Pixels;
                var isInEachCell = pixels.Left < view.Left + TileSize && pixels.Top < view.Top + TileSize && pixels.Right > view.Right - TileSize && pixels.Bottom > view.Bottom - TileSize;
                count++;
                otherCount += isInEachCell ? 0 : 1;
            }
        }
        return otherCount * 64L < count;
    }

    // Whether the pictures in a view have a place, as far as this is known before they are drawn.
    private bool HasPlaceForPictures(in PictureContent content, Rect32 view) => !TryCountSurfaces(content, [view]) || _needs[0].Missing <= 0;

    // Counts the surfaces for some views, of which the first one has all others. Returns false if there are too many backdrops.
    private bool TryCountSurfaces(in PictureContent content, ReadOnlySpan<Rect32> views)
    {
        _needs.Clear();
        foreach (var view in views)
        {
            _needs.Add(new() { View = view });
        }
        (_isCounting, _backdropWalk) = (true, BackdropWalk.Find);
        Count(content);
        var (isKnown, isLarger) = (_backdropWalk != BackdropWalk.None, false);
        _backdropWalk = BackdropWalk.None;
        foreach (ref var need in _needs.AsSpan())
        {
            var view = need.View;
            need.OfBackdrops = FindNeededPixels(content, ref need.View, isKept: false);
            isLarger |= view != need.View;
        }
        if (isLarger)
        {
            Count(content); // The backdrops also read planes and layers beside the view
        }
        foreach (ref var need in _needs.AsSpan())
        {
            need.Missing = Math.Max(need.Missing, need.Kept + need.OfBackdrops.Missing);
            need.Pixels += need.OfBackdrops.Changed;
        }
        _isCounting = false;
        return isKnown;

        void Count(in PictureContent content)
        {
            // What this frame has drawn goes back first. Then the surfaces that are in use belong to the frames around it.
            Reset();
            foreach (ref var need in _needs.AsSpan())
            {
                (need.Pixels, need.Kept, need.Missing) = (0, _shared.Surfaces.UsedPixels, long.MinValue);
            }
            AddAll(content, _needs[0].View, isLeftOut: true);
        }
    }

    // Counts the page of a plane with its levels for some pixels of the target.
    private void CountPage(in PlanePagePlan plan, in PlaneHomography homography, Rect32 pixels)
    {
        Cancellation?.Check();
        foreach (ref var need in _needs.AsSpan())
        {
            var seen = Rect32.Intersect(pixels, need.View);
            if (!seen.IsEmpty)
            {
                var region = PlaneMath.GetPageRegion(plan, homography, seen);
                var (drawn, count) = (LightSurfaces.GetCount(region), GetCount(region));
                for (var level = 1; level <= plan.MaxLevel; level++)
                {
                    var next = LightSurfaces.GetCount(GetLevel(region, level));
                    (drawn, count) = (drawn + next, count + next);
                }
                need.Add(drawn, count, count, _shared.Surfaces.MaxUsedPixels);
            }
        }
    }

    // Counts the pictures of a layer with steps. The pixels are the ones of the finished layer, and the area has all pixels in the clip around it.
    private void CountSteps(in PictureContent content, in CellLayer layer, in Matrix3x2F64 matrix, Rect32 pixels, Rect32 area)
    {
        Cancellation?.Check();
        var back = new Size32(-_options.Way.Width, -_options.Way.Height);
        foreach (ref var need in _needs.AsSpan())
        {
            var visible = Rect32.Intersect(pixels, need.View);
            if (!visible.IsEmpty && TryFindSteps(content, layer, matrix, visible.Offset(back), Rect32.Intersect(area, need.View).Offset(back), out var first, out _))
            {
                var (most, last) = CountPictures(layer.Steps.HasGraph, first.Pixels);
                need.Add(Math.Max(LightSurfaces.GetCount(first.Pixels), last), most, last, _shared.Surfaces.MaxUsedPixels); // Some graphs read nothing of the content
            }
        }
    }

    // Counts the pictures of the steps in _steps or in _plan like LightSurfaces: the most that are in use together, at least, and the last one.
    private (long Most, long Last) CountPictures(bool hasGraph, Rect32 source)
    {
        if (hasGraph)
        {
            return (CountPasses(source), LightSurfaces.GetCount(_plan!.LastStep.Pixels));
        }
        var most = GetCount(source);
        var last = most;
        for (var i = _steps.Count - 2; i >= 0; i--)
        {
            ref readonly var step = ref _steps.UnsafeGetRefAt(i);
            if (step.Kind != FilterStepKind.Copy)
            {
                var next = LightSurfaces.GetCount(step.Pixels);
                (most, last) = (Math.Max(most, last + GetCount(step.Pixels)), next);
            }
        }
        return (most, last);
    }

    // The most that the passes in _plan have in use together. CellShared.TryDraw takes and returns the same ones. What is in the pictures of a graph does not count.
    private long CountPasses(Rect32 source)
    {
        var passes = _plan!.Passes;
        var used = source.IsEmpty ? 0 : GetCount(source);
        for (var i = 1; i < passes.Length; i++)
        {
            used += passes[i].Step.Kind == FilterStepKind.Picture ? GetCountOf(passes, i) : 0;
        }
        var most = used;
        for (var i = 1; i < passes.Length; i++)
        {
            ref readonly var pass = ref passes[i];
            if (pass.Step.Kind != FilterStepKind.Picture && !pass.Step.Pixels.IsEmpty)
            {
                used += GetCount(pass.Step.Pixels);
                most = Math.Max(most, used);
                used -= GetCountOfDone(passes, pass.First.Pass, i, source) + (pass.Second.Pass == pass.First.Pass ? 0 : GetCountOfDone(passes, pass.Second.Pass, i, source));
            }
        }
        return most;
    }

    private long GetCountOf(ReadOnlySpan<FilterPass> passes, int pass) => passes[pass].Step.Pixels.IsEmpty ? 0 : GetCount(passes[pass].Step.Pixels);

    // What goes back after a pass has read a picture for the last time.
    private long GetCountOfDone(ReadOnlySpan<FilterPass> passes, int read, int reader, Rect32 source)
        => read < 0 || passes[read].LastReader != reader || (read == 0 && source.IsEmpty) ? 0 : GetCountOf(passes, read);

    // For how many pixels a surface counts. One that is too large never has a place.
    private long GetCount(Rect32 pixels) => (long)pixels.Width * pixels.Height > _shared.Surfaces.MaxPixelsOfOne ? 1L << 40 : LightSurfaces.GetCount(pixels);

    /// <summary>What a view needs of the surfaces.</summary>
    private struct SurfaceNeed
    {
        /// <summary>The view, and what its backdrops read.</summary>
        public Rect32 View;

        /// <summary>How many pixels its pictures have, also the ones that are too large, and how many the backdrops change.</summary>
        public long Pixels;

        /// <summary>The ones that stay in use until the view is drawn.</summary>
        public long Kept;

        /// <summary>How many more are in use together than there can be. All pictures have a place if this is 0 or less.</summary>
        public long Missing;

        /// <summary>What <see cref="FindNeededPixels"/> says about its backdrops.</summary>
        public (long Changed, long Missing) OfBackdrops;

        /// <summary>Adds a picture: its pixels, the most that is in use while it is drawn, and what stays.</summary>
        public void Add(long pixels, long most, long last, long maxUsedPixels)
        {
            Missing = Math.Max(Missing, Kept + most - maxUsedPixels);
            Kept += last;
            Pixels += pixels;
        }
    }
}
