// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Draws that follow each other and go into the same target: from the first one to the one before the end.</summary>
internal readonly record struct DrawRange(int First, int End);

/// <summary>What is drawn into a target without a change.</summary>
internal struct LayerPass
{
    /// <summary>The page, or null for the target of the frame.</summary>
    public LayerPage? Page;

    /// <summary>The first of its ranges in <see cref="LayerPlan.GetRanges"/>.</summary>
    public int FirstRange;

    public int RangeCount;

    /// <summary>The first of its batches in <see cref="ImageBatches.Batches"/>.</summary>
    public int FirstBatch;

    public int BatchCount;

    /// <summary>The first of the pages that no later pass needs.</summary>
    public LayerPage? LastPages;
}

/// <summary>
/// Finds the passes of a frame: what is drawn into which texture, and when. It knows no object of the GPU.
/// </summary>
/// <remarks>
/// <para>
/// What goes into the target of the frame or into a layer is a segment, or several ones if something interrupts it. A segment needs that others
/// are finished: the layers that it shows, and the segment before it. The time of each one is counted back from the end of the frame, and is as
/// late as possible. All segments with the same time and the same page are one pass, however many layers there are.
/// </para>
/// <para>
/// A page is only for layers that are equally deep in each other. So no pass reads the page that it draws into. No place in it is used twice, and
/// the first pass clears it.
/// </para>
/// </remarks>
internal sealed class LayerPlan
{
    /// <summary>How deep layers can be in each other. What is deeper is not drawn.</summary>
    public const int MaxDepth = 64;

    // How many times the pixels of the target all layers of a frame can have. Copies of a picture could draw the same ones again and again.
    private const int MaxTargetsPerFrame = 64;

    // How often the content of a layer with joined edges is drawn. Its pixels count so many times.
    private const int DrawsWithSamples = LayerTargets.SamplesPerPixel / LayerTargets.SamplesPerDraw;

    // For each depth the pages of normal layers, and then the ones with samples.
    private readonly LevelPages[] _levels = new LevelPages[2 * (MaxDepth + 1)];
    private readonly List<LayerPage> _pages = [];
    private UnsafeList<Segment> _segments = new();
    private UnsafeList<Run> _runs = new();
    private UnsafeList<LayerPass> _passes = new();
    private UnsafeList<DrawRange> _ranges = new();

    // The segments that are open: the one of the frame, and one for each layer in the other.
    private UnsafeList<int> _open = new();

    // The segments that have ended, in this order. What a segment needs comes before it.
    private UnsafeList<int> _ended = new();

    // The segments from the first pass to the last one: a lower key comes first.
    private UnsafeList<(long Key, int Segment)> _order = new();
    private Size32 _pageSize;
    private Size32 _pageSizeWithSamples;
    private long _pixelsLeft;
    private int _pageCount;

    /// <summary>Gets or sets how many pages there can be for layers of a depth, before the layers around them are interrupted. Tests have less.</summary>
    public int MaxPagesPerLevel { get; set; } = 4;

    /// <summary>Gets or sets how large a layer with joined edges can be. The target with its samples needs 32 bytes for each pixel. Tests have less.</summary>
    public Size32 MaxSizeWithSamples { get; set; } = new(2048, 1024);

    /// <summary>Gets whether a layer was drawn.</summary>
    public bool HasLayers => _segments.Count > 1;

    /// <summary>Gets the passes after <see cref="Complete"/>, in their order. The last one has the target of the frame.</summary>
    public Span<LayerPass> Passes => _passes.AsSpan();

    /// <summary>Gets the draws of a pass, in their order.</summary>
    public ReadOnlySpan<DrawRange> GetRanges(in LayerPass pass) => _ranges.AsSpan().Slice(pass.FirstRange, pass.RangeCount);

    /// <summary>Starts a frame.</summary>
    /// <param name="target">The size of its target. No layer is larger.</param>
    public void Begin(Size32 target)
    {
        _segments.Clear();
        _runs.Clear();
        _passes.Clear();
        _ranges.Clear();
        _open.Clear();
        _ended.Clear();
        Array.Clear(_levels);
        for (; _pageCount > 0; _pageCount--)
        {
            _pages[_pageCount - 1].Target = null;
        }
        _pageSize = target;
        _pageSizeWithSamples = new(Math.Min(target.Width, MaxSizeWithSamples.Width), Math.Min(target.Height, MaxSizeWithSamples.Height));
        _pixelsLeft = (long)target.Width * target.Height * MaxTargetsPerFrame;
        Open(null, 0);
    }

    /// <summary>Starts a layer. What is drawn next goes into it.</summary>
    /// <param name="size">Its size.</param>
    /// <param name="draw">The number of draws until now.</param>
    /// <param name="hasSamples">Whether it has joined edges. Then it is at most as large as <see cref="MaxSizeWithSamples"/>.</param>
    /// <param name="page">Where it goes.</param>
    /// <param name="place">The upper left corner of its place there.</param>
    /// <returns>Whether there is a place for it. Otherwise it is not drawn.</returns>
    public bool TryBeginLayer(Size32 size, int draw, bool hasSamples, out LayerPage page, out Point32 place)
    {
        var (level, pixels) = (_open.Count, (long)size.Width * size.Height * (hasSamples ? DrawsWithSamples : 1));
        if (level > MaxDepth || pixels > _pixelsLeft)
        {
            (page, place) = (null!, default);
            return false;
        }
        _pixelsLeft -= pixels;

        ref var pages = ref _levels[2 * level + (hasSamples ? 1 : 0)];
        var maxSize = hasSamples ? _pageSizeWithSamples : _pageSize;
        if (!TryFindPlace(pages.Last, size, maxSize, out page, out place))
        {
            if (pages.Count == (hasSamples ? GetMaxPagesWithSamples() : MaxPagesPerLevel))
            {
                // All layers as deep as this one are finished. When the segments that show them are over, their textures are free for the next ones.
                Interrupt(level - 1, draw);
                Array.Clear(_levels, 2 * level, _levels.Length - 2 * level);
            }
            page = AddPage(pages.Last, hasSamples);
            pages = new() { Last = page, Count = pages.Count + 1 };
            page.TryAdd(size, maxSize, out place);
        }
        Open(page, draw);
        return true;
    }

    /// <summary>Ends the last layer that has begun. What is drawn next goes into what is around it.</summary>
    /// <remarks>Its page only has a texture if something was drawn into the layer itself. Otherwise it must not be shown.</remarks>
    /// <param name="draw">The number of draws until now.</param>
    public void EndLayer(int draw)
    {
        var segment = _open.RemoveLast();
        var reader = _open[_open.Count - 1];
        _segments[segment].Reader = reader;
        _ended.Add(segment);
        _runs.Add(new() { FirstDraw = draw, Segment = reader });
    }

    /// <summary>Finds the passes, when all layers have ended.</summary>
    /// <param name="drawCount">The number of draws in the frame.</param>
    public void Complete(int drawCount)
    {
        if (!HasLayers)
        {
            _passes.Add(new() { RangeCount = 1 });
            _ranges.Add(new(0, drawCount));
            return;
        }
        _ended.Add(_open.RemoveLast());
        for (var i = 0; i < _runs.Count; i++)
        {
            var range = GetRange(i, drawCount);
            _segments[_runs[i].Segment].HasDraws |= range.First < range.End;
        }
        SetTimes();
        AddPasses();
        AddRanges(drawCount);
    }

    // These pages are smaller, so there can be more of them for the same number of pixels.
    private int GetMaxPagesWithSamples()
        => MaxPagesPerLevel * ((_pageSize.Width - 1) / _pageSizeWithSamples.Width + 1) * ((_pageSize.Height - 1) / _pageSizeWithSamples.Height + 1);

    private static bool TryFindPlace(LayerPage? last, Size32 size, Size32 maxSize, out LayerPage page, out Point32 place)
    {
        for (var candidate = last; candidate is not null; candidate = candidate.Previous)
        {
            if (candidate.TryAdd(size, maxSize, out place))
            {
                page = candidate;
                return true;
            }
        }
        (page, place) = (null!, default);
        return false;
    }

    private LayerPage AddPage(LayerPage? previous, bool hasSamples)
    {
        if (_pageCount == _pages.Count)
        {
            _pages.Add(new() { Index = _pageCount });
        }
        var page = _pages[_pageCount++];
        page.Clear(previous, hasSamples);
        return page;
    }

    private void Open(LayerPage? page, int draw)
    {
        _open.Add(_segments.Count);
        AddSegment(page, draw);
    }

    private void AddSegment(LayerPage? page, int draw)
    {
        _runs.Add(new() { FirstDraw = draw, Segment = _segments.Count });
        _segments.Add(new() { Page = page, Reader = -1, Pass = -1 });
    }

    // Ends the segment of a level. What comes next in the same target goes into another one, and is drawn over it.
    private void Interrupt(int level, int draw)
    {
        ref var segment = ref _segments[_open[level]];
        segment.Reader = _segments.Count;
        segment.EndsPages = true;
        _ended.Add(_open[level]);
        _open[level] = _segments.Count;
        AddSegment(segment.Page, draw);
    }

    // Each segment has one that needs it, which ended later. Its time is at least one more.
    private void SetTimes()
    {
        var (max, min) = (0, 0);
        for (var i = _ended.Count - 1; i >= 0; i--)
        {
            ref var segment = ref _segments.UnsafeGetRefAt(_ended[i]);
            if (segment.EndsPages)
            {
                min = max + 1; // Before the first pages of the layers that come after it
            }
            segment.Time = segment.Reader < 0 ? 0 : Math.Max(_segments[segment.Reader].Time + 1, min);
            max = Math.Max(max, segment.Time);
        }
    }

    private void AddPasses()
    {
        _order.Clear();
        for (var i = 0; i < _segments.Count; i++)
        {
            // The last one goes into the target of the frame, also if it draws nothing.
            ref readonly var segment = ref _segments.UnsafeGetRefAt(i);
            if (segment.HasDraws || segment.Reader < 0)
            {
                _order.Add((((long)-segment.Time << 32) | (uint)(segment.Page?.Index + 1 ?? 0), i));
            }
        }
        _order.AsSpan().Sort(static (left, right) => left.Key.CompareTo(right.Key));

        var key = long.MinValue;
        foreach (var item in _order.AsSpan())
        {
            ref var segment = ref _segments.UnsafeGetRefAt(item.Segment);
            if (item.Key != key)
            {
                key = item.Key;
                _passes.Add(new() { Page = segment.Page });
            }
            segment.Pass = _passes.Count - 1;
        }
        foreach (var item in _order.AsSpan())
        {
            ref readonly var segment = ref _segments.UnsafeGetRefAt(item.Segment);
            if (segment.Page is { } page)
            {
                page.FirstPass = page.FirstPass < 0 ? segment.Pass : page.FirstPass;
                var reader = segment.Reader;
                while (_segments[reader].Pass < 0)
                {
                    reader = _segments[reader].Reader; // It continues the same page, but draws nothing
                }
                page.LastPass = Math.Max(page.LastPass, _segments[reader].Pass);
            }
        }
        for (var i = 0; i < _pageCount; i++)
        {
            if (_pages[i] is { LastPass: >= 0 } page)
            {
                ref var pass = ref _passes.UnsafeGetRefAt(page.LastPass);
                (page.NextLastPage, pass.LastPages) = (pass.LastPages, page);
            }
        }
    }

    // Each pass gets its draws, in their order.
    private void AddRanges(int drawCount)
    {
        var passes = _passes.AsSpan();
        foreach (ref readonly var run in _runs.AsSpan())
        {
            if (_segments[run.Segment].Pass is >= 0 and var pass)
            {
                passes[pass].RangeCount++;
            }
        }
        var count = 0;
        foreach (ref var pass in passes)
        {
            pass.FirstRange = count;
            count += pass.RangeCount;
            pass.RangeCount = 0;
        }
        _ranges.UnsafeSetCount(count);
        for (var i = 0; i < _runs.Count; i++)
        {
            var range = GetRange(i, drawCount);
            if (range.First == range.End)
            {
                continue;
            }
            ref var pass = ref passes[_segments[_runs[i].Segment].Pass];
            if (pass.RangeCount > 0 && _ranges[pass.FirstRange + pass.RangeCount - 1].End == range.First)
            {
                pass.RangeCount--; // The layer between them was not drawn
                range = range with { First = _ranges[pass.FirstRange + pass.RangeCount].First };
            }
            _ranges[pass.FirstRange + pass.RangeCount++] = range;
        }
    }

    private DrawRange GetRange(int run, int drawCount) => new(_runs[run].FirstDraw, run + 1 < _runs.Count ? _runs[run + 1].FirstDraw : drawCount);

    /// <summary>Draws from one on, until the next run begins.</summary>
    private struct Run
    {
        public int FirstDraw;
        public int Segment;
    }

    private struct Segment
    {
        /// <summary>Where it is drawn, or null for the target of the frame.</summary>
        public LayerPage? Page;

        /// <summary>The segment that needs it, or -1 for the last one of the frame.</summary>
        public int Reader;

        /// <summary>Whether the pages of the layers that ended before it can have the memory of the ones that come after it.</summary>
        public bool EndsPages;

        public bool HasDraws;

        /// <summary>How many times there are after it.</summary>
        public int Time;

        /// <summary>The index of its pass, or -1 for none.</summary>
        public int Pass;
    }

    private struct LevelPages
    {
        public LayerPage? Last;
        public int Count;
    }
}
