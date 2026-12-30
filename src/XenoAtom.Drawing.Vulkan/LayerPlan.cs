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

    /// <summary>Whether it has shapes of seamless layers: a pixel looks at all of them at once.</summary>
    public bool IsSeamless;

    /// <summary>Whether this seamless pass draws cut plane pieces with <c>Plane.glsl</c> and exact canonical edges.</summary>
    public bool IsPlaneSeamless;

    /// <summary>If it is seamless, the place of its first batch in <see cref="FrameBuilder.CellsOfBatches"/>.</summary>
    public int FirstCells;

    /// <summary>The first of its ranges in <see cref="LayerPlan.GetRanges"/>.</summary>
    public int FirstRange;

    public int RangeCount;

    /// <summary>The first of its batches in <see cref="ImageBatches.Batches"/>.</summary>
    public int FirstBatch;

    public int BatchCount;

    /// <summary>The first of its uses in <see cref="LayerPlan.GetUses"/>.</summary>
    public int FirstUse;

    public int UseCount;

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
/// A blend mode whose shader reads what is below it ends the segment, because a copy is only made between two passes. In a seamless layer, each
/// mode does so and has a segment of its own that is not seamless: it mixes the colors of whole pixels. If a layer has several of these segments in a row,
/// each draw goes into the first one that is not before anything it touches. So things beside each other share their passes.
/// </para>
/// <para>
/// A backdrop ends it too. The first step of its filter is a layer that reads the page of the segment that has ended, so this one must be finished
/// before it.
/// </para>
/// <para>
/// The layer around another one shows it once, with one draw. A result is a layer that several draws can read, in any layer that ends later. It is
/// finished before the first pass that reads it, and its page stays until the last one.
/// </para>
/// <para>
/// No pass reads the page that it draws into. Layers only share one if they are equally deep in each other, and then nothing in them reads another one.
/// Results have pages of their own, for each number of a result. The number is higher than the ones of all results that it reads. What begins in
/// a result can be read by it too, so it never has the number of a result around it. Equal graphs have equal numbers, wherever they are.
/// </para>
/// <para>
/// No place in a page is used twice. The first pass clears it, and the later ones keep what is there.
/// </para>
/// </remarks>
internal sealed partial class LayerPlan
{
    /// <summary>How deep layers can be in each other. What is deeper is not drawn.</summary>
    public const int MaxDepth = 64;

    // How many times the pixels of the target all layers of a frame can have. Copies of a picture could draw the same ones again and again.
    private const int MaxTargetsPerFrame = 64;

    // What a page takes of them at least. A pass needs its time also without pixels, and a small target would have room for hundreds of thousands.
    private const long MinPixelsOfPage = 1 << 16;

    // For each depth the pages of normal layers (with and without depth), seamless layers, and seamless plane components.
    private const int PageKindCount = 4;
    private readonly LevelPages[] _levels = new LevelPages[PageKindCount * (MaxDepth + 1)];

    // The same for each number of a result.
    private UnsafeList<LevelPages> _results = new();
    private readonly List<LayerPage> _pages = [];
    private UnsafeList<Segment> _segments = new();
    private UnsafeList<Run> _runs = new();
    private UnsafeList<LayerPass> _passes = new();
    private UnsafeList<DrawRange> _ranges = new();

    // The segments that are open: the one of the frame, and one for each layer in the other.
    private UnsafeList<int> _open = new();

    // What the segments read besides the layers that they show once, and the draw that does it. The ones of a segment are linked, and the last one was added
    // first.
    private UnsafeList<(int Source, int Draw, int Next)> _reads = new();

    // With ChecksSources, each result with one of its sources: the first segment of the result, and what stands for the source.
    private UnsafeList<(int Result, int Source)> _sources = new();

    // The segments that have ended, in this order. What a segment needs comes before it.
    private UnsafeList<int> _ended = new();

    // The segments from the first pass to the last one: a lower key comes first.
    private UnsafeList<(long Key, int Segment)> _order = new();
    private Size32 _pageSize;
    private long _pixelsLeft;
    private long _startPixels;
    private int _pageCount;
    private int _interruptsLeft;
    private int _firstPassOfFrame;

    // How many segments follow each other, because each one needs the one before it: the most of all chains until now, the most that have ended, and
    // the ones before the last time when pages were ended, which come before all later ones.
    private int _longestChain;
    private int _endedChain;
    private int _chainOfEndedPages;

    // What is mixed with another mode, in the order of the draws, and then in the order of the passes.
    private UnsafeList<BlendUse> _uses = new();
    private int _groupCount;
    private UnsafeList<BlendUse> _usesOfPasses = new();

    // How many segments have ended because something reads them.
    private int _interruptCount;

    /// <summary>
    /// Gets or sets whether <see cref="Read"/> finds each caller that did not name a source, and not only one whose result has the same page by chance. The
    /// tests set it for all their frames.
    /// </summary>
    public static bool ChecksSources { get; set; }

    /// <summary>
    /// Gets or sets how many pages of a depth to search for a place. When all are full, a normal layer is interrupted to reuse
    /// their textures. A seamless one keeps them until it ends, still within the pixel budget of the frame.
    /// </summary>
    public int MaxPagesPerLevel { get; set; } = 4;

    /// <summary>Gets or sets how many extra passes in a row the modes and backdrops of one frame can need.</summary>
    /// <remarks>The passes can share a texture, but too many in a command buffer can still lose the device.</remarks>
    public int MaxInterrupts { get; set; } = 4096;

    /// <summary>Gets or sets whether the frame starts with the pixels of the target instead of a clear.</summary>
    public bool ContinuesTarget { get; set; }

    /// <summary>Gets or sets how the colors in the layers that begin next are mixed. Layers that do it in different ways share no page.</summary>
    public ColorMixing Mixing { get; set; }

    /// <summary>Gets the page of the target of the frame, for a backdrop that reads it. It is not in <see cref="LayerPass.Page"/>.</summary>
    public LayerPage FramePage { get; } = new() { Index = -1 };

    /// <summary>Gets the size of the target of the frame.</summary>
    public Size32 TargetSize => _pageSize;

    /// <summary>Gets whether there is more than one segment: a layer, or a blend mode that ended the first one.</summary>
    public bool HasLayers => _segments.Count > 1;

    /// <summary>Gets whether a layer is seamless.</summary>
    public bool HasSeamlessLayers { get; private set; }

    /// <summary>Gets the limits because of which it left out a layer, or what is mixed with another mode.</summary>
    public RenderLimitKinds OmittedBy { get; private set; }

    /// <summary>Gets how many layers are around what is drawn next.</summary>
    public int Level => _open.Count - 1;

    /// <summary>Gets the passes after <see cref="Complete"/>, in their order. The last one has the target of the frame.</summary>
    public Span<LayerPass> Passes => _passes.AsSpan();

    /// <summary>Gets how many passes follow each other after <see cref="Complete"/>, because each one needs the one before it.</summary>
    public int LongestRow { get; private set; }

    /// <summary>Gets whether a pass starts its target, without earlier pixels to copy.</summary>
    /// <param name="pass">The index of the pass.</param>
    public bool IsFirst(int pass) => _passes[pass].Page is { } page ? page.FirstPass == pass : pass == _firstPassOfFrame && !ContinuesTarget;

    /// <summary>Gets the draws of a pass, in their order.</summary>
    public ReadOnlySpan<DrawRange> GetRanges(in LayerPass pass) => _ranges.AsSpan().Slice(pass.FirstRange, pass.RangeCount);

    /// <summary>Gets what a pass mixes with another mode, in the order of the draws.</summary>
    public Span<BlendUse> GetUses(in LayerPass pass) => _usesOfPasses.AsSpan().Slice(pass.FirstUse, pass.UseCount);

    /// <summary>Starts a frame.</summary>
    /// <param name="target">The size of its target. Only what a blur needs from beside it can be larger.</param>
    public void Begin(Size32 target)
    {
        _segments.Clear();
        _runs.Clear();
        _passes.Clear();
        _ranges.Clear();
        _open.Clear();
        _reads.Clear();
        _sources.Clear();
        _ended.Clear();
        _uses.Clear();
        (_groupCount, _interruptCount) = (0, 0);
        _usesOfPasses.Clear();
        (_interruptsLeft, _longestChain, _endedChain, _chainOfEndedPages) = (MaxInterrupts, 0, 0, 0);
        Array.Clear(_levels);
        _results.Clear();
        for (; _pageCount > 0; _pageCount--)
        {
            _pages[_pageCount - 1].Target = null;
        }
        _pageSize = target;
        // The steps of a blur are as large as its reach, however small the target is
        _pixelsLeft = _startPixels = GetMaxPixels(target);
        (HasSeamlessLayers, OmittedBy) = (false, RenderLimitKinds.None);
        Open(null, 0, isSeamless: false, isPlaneSeamless: false);
    }

    /// <summary>Gets the shared layer and plane pixel budget for a target.</summary>
    public static long GetMaxPixels(Size32 target) => Math.Max((long)target.Width * target.Height * MaxTargetsPerFrame, CellFrameOptions.MinBlurredPixels);

    /// <summary>Gets how many layer pixels remain in this frame's budget.</summary>
    public long PixelsLeft => _pixelsLeft;

    /// <summary>Gets how many layer pixels this frame consumed from its starting budget.</summary>
    public long PixelsUsed => Math.Max(0, _startPixels - _pixelsLeft);

    /// <summary>Caps the remaining layer pixel budget to at most <paramref name="maxPixels"/>.</summary>
    public void SetMaxPixels(long maxPixels) => _pixelsLeft = _startPixels = Math.Min(_pixelsLeft, Math.Max(0, maxPixels));

    /// <summary>Leaves a part of the budget for what comes after a picture with a limit: see <see cref="PictureReserve"/>.</summary>
    /// <returns>What <see cref="EndPicture"/> needs.</returns>
    public (long Pixels, int Interrupts) BeginPicture() => (PictureReserve.Take(ref _pixelsLeft), PictureReserve.Take(ref _interruptsLeft));

    /// <summary>Gives that part to what comes now.</summary>
    /// <param name="reserve">What <see cref="BeginPicture"/> returned.</param>
    public void EndPicture((long Pixels, int Interrupts) reserve) => (_pixelsLeft, _interruptsLeft) = (Math.Max(_pixelsLeft, 0) + reserve.Pixels, _interruptsLeft + reserve.Interrupts);

    /// <summary>Starts a layer. What is drawn next goes into it.</summary>
    /// <param name="size">Its size.</param>
    /// <param name="draw">The number of draws until now.</param>
    /// <param name="isSeamless">Whether it is seamless.</param>
    /// <param name="page">Where it goes.</param>
    /// <param name="place">The upper left corner of its place there.</param>
    /// <param name="hasDepth">Whether the layer needs a depth target for opaque shapes.</param>
    /// <returns>Whether there is a place for it. Otherwise it is not drawn.</returns>
    public bool TryBeginLayer(Size32 size, int draw, bool isSeamless, out LayerPage page, out Point32 place, bool hasDepth = true)
        => TryBegin(size, reads: 0, draw, isSeamless, isPlaneSeamless: false, isPrepaid: false, hasDepth: !isSeamless && hasDepth, number: 0, out page, out place);

    /// <summary>Starts a seamless plane component layer whose full-target pixel budget was already charged during plane preparation.</summary>
    public bool TryBeginPlaneSeamlessLayer(Size32 size, int draw, out LayerPage page, out Point32 place)
        => TryBegin(size, reads: 0, draw, isSeamless: true, isPlaneSeamless: true, isPrepaid: true, hasDepth: false, number: 0, out page, out place);

    /// <summary>Starts a layer that several draws can read. What is drawn next goes into it, until <see cref="EndResult"/>.</summary>
    /// <param name="size">Its size.</param>
    /// <param name="draw">The number of draws until now.</param>
    /// <param name="isSeamless">Whether it is seamless.</param>
    /// <param name="sources">
    /// What <see cref="EndResult"/> gave for the results that it will <see cref="Read"/>. The ones that only begin later, in it, are not known yet and need not
    /// be here. What the layers in it read does not count.
    /// </param>
    /// <param name="page">Where it goes.</param>
    /// <param name="place">The upper left corner of its place there.</param>
    /// <param name="reads">The <see cref="FilterPass.Reads"/> of a pass, so that slow pixels count more.</param>
    /// <param name="hasDepth">Whether the result needs a depth target for opaque shapes.</param>
    /// <returns>Whether there is a place for it. Otherwise it is not drawn.</returns>
    public bool TryBeginResult(Size32 size, int draw, bool isSeamless, ReadOnlySpan<int> sources, out LayerPage page, out Point32 place, int reads = 0, bool hasDepth = true)
    {
        var number = 1;
        foreach (var source in sources)
        {
            number = Math.Max(number, _segments[source].Page!.Number + 1);
        }
        while (IsOpen(number))
        {
            number++;
        }
        if (!TryBegin(size, reads, draw, isSeamless, isPlaneSeamless: false, isPrepaid: false, hasDepth: !isSeamless && hasDepth, number, out page, out place))
        {
            return false;
        }
        if (ChecksSources)
        {
            foreach (var source in sources)
            {
                _sources.Add((_open[Level], source));
            }
        }
        return true;
    }

    /// <summary>Gets whether what is drawn at a level is seamless.</summary>
    /// <param name="level">How many layers are around it: at most <see cref="Level"/>.</param>
    public bool IsSeamless(int level) => GetSegment(level).IsSeamless;

    /// <summary>Ends the segment of a level, so that the next one can read what is there. This one is not seamless.</summary>
    /// <param name="level">How many layers are around it: at most <see cref="Level"/>.</param>
    /// <param name="draw">The number of draws until now.</param>
    /// <returns>Whether the frame could do so once more.</returns>
    public bool TryInterrupt(int level, int draw)
    {
        // The next segment comes after this one, and before one of each layer around it.
        if (GetSegment(level).Chain + 1 + level > _longestChain)
        {
            if (_interruptsLeft == 0)
            {
                OmittedBy |= RenderLimitKinds.Blending;
                return false;
            }
            _interruptsLeft--;
        }
        Interrupt(level, draw, isSeamless: false, endsPages: false);
        return true;
    }

    /// <summary>Gets where the pixels of a level are.</summary>
    /// <param name="level">How many layers are around it: at most <see cref="Level"/>.</param>
    public LayerPage GetPage(int level) => GetSegment(level).Page ?? FramePage;

    /// <summary>Gets whether something was drawn at a level before its segment began.</summary>
    /// <param name="level">How many layers are around it: at most <see cref="Level"/>.</param>
    public bool HasDrawsBefore(int level) => GetSegment(level).HasDrawsBefore || (level == 0 && ContinuesTarget);

    /// <summary>
    /// Says that the last layer that has begun reads what was drawn at a level before its segment began. <see cref="HasDrawsBefore"/> is true for it.
    /// </summary>
    /// <param name="level">How many layers are around it: less than <see cref="Level"/>.</param>
    /// <param name="draw">The number of draws until now.</param>
    public void ReadBelow(int level, int draw)
    {
        // The old target is already there before any segment.
        GetSegment(Level).ReadsBelow = true;
        if (GetSegment(level).Previous is >= 0 and var previous)
        {
            _segments[previous].IsRead = true;
            AddRead(previous, draw);
        }
    }

    /// <summary>Says that the next draw of the last layer that has begun, or of the frame, reads a result.</summary>
    /// <remarks>
    /// A result can only read what it named as a source, or what began in it. The exception is for a mistake in the code that calls this: no content of a
    /// frame, such as a file, may lead to it.
    /// </remarks>
    /// <param name="result">What <see cref="EndResult"/> gave for it. <see cref="HasDraws"/> was true before it ended.</param>
    /// <param name="draw">The number of draws until now.</param>
    /// <exception cref="InvalidOperationException">It has no draws, or its reader did not name it. The latter is always found if both have the same page.</exception>
    public void Read(int result, int draw)
    {
        ref readonly var source = ref _segments[result];
        if (source.End != SegmentEnd.Result || !(source.HasDraws || source.HasDrawsBefore))
        {
            throw new InvalidOperationException("What is read is no result with draws.");
        }
        if (source.Page == GetSegment(Level).Page || (ChecksSources && !IsKnown(result)))
        {
            throw new InvalidOperationException("A result reads another one that is no source of it.");
        }
        AddRead(result, draw);
    }

    /// <summary>Goes on with a seamless layer, after a segment that is not seamless.</summary>
    /// <param name="draw">The number of draws until now.</param>
    public void ContinueSeamless(int draw) => Interrupt(Level, draw, isSeamless: true, endsPages: false);

    /// <summary>Gets what the segment of a level has drawn.</summary>
    /// <param name="level">How many layers are around it: at most <see cref="Level"/>.</param>
    /// <param name="cells">What has the cells of this segment, or of another one that is over.</param>
    /// <param name="drawCount">The number of draws until now.</param>
    /// <param name="ranges">The draws without cells are added here. They count as drawn from now on.</param>
    public void GetNewDraws(int level, DrawnCells cells, int drawCount, ref UnsafeList<DrawRange> ranges)
    {
        var segment = _open[level];
        if (cells.Segment != segment)
        {
            cells.Clear(_segments[segment].Page?.Size ?? _pageSize); // The page of a blur can be larger than the target
            (cells.Segment, cells.Run, cells.Draw) = (segment, _segments[segment].FirstRun, 0);
        }
        for (var i = cells.Run; i < _runs.Count; i++)
        {
            var range = GetRange(i, drawCount);
            range = range with { First = Math.Max(range.First, cells.Draw) };
            if (_runs[i].Segment == segment && range.First < range.End)
            {
                ranges.Add(range);
            }
        }
        (cells.Run, cells.Draw) = (_runs.Count - 1, drawCount);
    }

    /// <summary>
    /// Gets whether something was drawn into the last layer that has begun, and not only into a layer in it that is not shown. Without it, its page
    /// can have no texture, so it must not be shown.
    /// </summary>
    /// <param name="draw">The number of draws until now.</param>
    public bool HasDraws(int draw)
    {
        ref readonly var segment = ref GetSegment(Level);
        return segment.HasDraws || segment.HasDrawsBefore || _runs[_runs.Count - 1].FirstDraw < draw;
    }

    /// <summary>Gets a number for the uses of a layer or of a shape: one that no other has, also if it is in this layer.</summary>
    public int AddGroup() => _groupCount++;

    /// <summary>Adds the last draws, which are mixed with another mode. They are in the last segment.</summary>
    public void AddUse(BlendUse use)
    {
        use.Segment = _open[Level];
        _uses.Add(use);
    }

    /// <summary>Leaves out the layers that have some draws and are mixed with another mode, after <see cref="Complete"/>.</summary>
    /// <param name="draws">The draws, in their order.</param>
    public void LeaveOut(List<int> draws)
    {
        var groups = new HashSet<int>();
        foreach (ref readonly var use in _usesOfPasses.AsSpan())
        {
            var index = draws.BinarySearch(use.FirstDraw);
            index = index < 0 ? ~index : index;
            if (index < draws.Count && draws[index] < use.EndDraw)
            {
                groups.Add(use.Group);
            }
        }
        LeaveOut(groups);
    }

    /// <summary>Leaves out all layers and shapes that need a copy of what is below them, after <see cref="Complete"/>. There is no memory for it.</summary>
    public void LeaveOutCopies()
    {
        OmittedBy |= RenderLimitKinds.Memory;
        var groups = new HashSet<int>();
        for (var i = 0; i < _passes.Count; i++)
        {
            foreach (ref readonly var use in GetUses(_passes[i]))
            {
                if (use.Way == BlendWay.Copy && !IsFirst(i))
                {
                    groups.Add(use.Group);
                }
            }
        }
        LeaveOut(groups);
    }

    /// <summary>Ends the last layer that has begun. What is drawn next goes into what is around it.</summary>
    /// <param name="draw">The number of draws until now.</param>
    public void EndLayer(int draw)
    {
        var segment = _open.RemoveLast();
        var reader = _open[_open.Count - 1];
        _segments[segment].Reader = reader;
        End(segment);
        _segments[reader].Chain = Math.Max(_segments[reader].Chain, _segments[segment].Chain + 1);
        AddRun(draw, reader, segment);
    }

    /// <summary>
    /// Ends the last layer that has begun with <see cref="TryBeginResult"/>. All that ends later can <see cref="Read"/> it. What is around it shows it only
    /// if it does so too.
    /// </summary>
    /// <param name="draw">The number of draws until now.</param>
    /// <returns>What stands for it until the end of the frame.</returns>
    public int EndResult(int draw)
    {
        var segment = _open[Level];
        EndLayer(draw);
        _segments[segment].End = SegmentEnd.Result;
        return segment;
    }

    /// <summary>Finds the passes, when all layers have ended.</summary>
    /// <param name="drawCount">The number of draws in the frame.</param>
    /// <param name="drawn">What knows the pixels of the draws. With null, each one stays in its segment, and there can be more passes.</param>
    public void Complete(int drawCount, IDrawnPixels? drawn = null)
    {
        if (!HasLayers)
        {
            LongestRow = 1;
            _passes.Add(new() { RangeCount = 1 });
            _ranges.Add(new(0, drawCount));
            _segments[0].Pass = 0;
            _firstPassOfFrame = 0;
            AddUses();
            return;
        }
        End(_open.RemoveLast());
        EndRun(drawCount);
        if (drawn is not null && _interruptCount > 1)
        {
            MoveDraws(drawCount, drawn);
        }
        SetTimes();
        AddPasses();
        AddRanges(drawCount);
        AddUses();
    }

    private bool TryBegin(Size32 size, int reads, int draw, bool isSeamless, bool isPlaneSeamless, bool isPrepaid, bool hasDepth, int number, out LayerPage page, out Point32 place)
    {
        var (level, pixels) = (_open.Count, FilterPlan.CountPixels((long)size.Width * size.Height, reads));
        if (level > MaxDepth || (!isPrepaid && pixels > _pixelsLeft))
        {
            OmittedBy |= level > MaxDepth ? RenderLimitKinds.Nesting : RenderLimitKinds.LayerPixels;
            (page, place) = (null!, default);
            return false;
        }
        if (!isPrepaid)
        {
            _pixelsLeft -= pixels;
        }

        var pageKind = isPlaneSeamless ? 3 : isSeamless ? 2 : hasDepth ? 0 : 1;
        ref var pages = ref GetPages(level, pageKind, number);
        if (!TryFindPlace(pages.Last, size, _pageSize, out page, out place))
        {
            if (pages.Count == MaxPagesPerLevel)
            {
                if (GetSegment(level - 1).IsSeamless)
                {
                    // A break here would lose samples, and a part of the frame can fill its pages at another draw. Keep the textures until the
                    // seamless layer ends, but stop searching the old pages for a place.
                    pages = default;
                }
                else
                {
                    // All layers as deep as this one are finished. When the segments that show them are over, their textures are free for the next ones. A
                    // result that is read later keeps its own.
                    Interrupt(level - 1, draw, isSeamless: false, endsPages: true);
                    Array.Clear(_levels, PageKindCount * level, _levels.Length - PageKindCount * level);
                    _results.Clear();
                    pages = ref GetPages(level, pageKind, number);
                }
            }
            if (!isPrepaid)
            {
                _pixelsLeft -= Math.Max(MinPixelsOfPage - pixels, 0);
            }
            page = AddPage(pages.Last, number, hasDepth);
            pages = new() { Last = page, Count = pages.Count + 1 };
            page.TryAdd(size, _pageSize, out place);
        }
        HasSeamlessLayers |= isSeamless;
        Open(page, draw, isSeamless, isPlaneSeamless);
        return true;
    }

    private void LeaveOut(HashSet<int> groups)
    {
        foreach (ref var use in _usesOfPasses.AsSpan())
        {
            use.IsLeftOut |= groups.Contains(use.Group);
        }
    }

    private bool TryFindPlace(LayerPage? last, Size32 size, Size32 maxSize, out LayerPage page, out Point32 place)
    {
        for (var candidate = last; candidate is not null; candidate = candidate.Previous)
        {
            if (candidate.Mixing == Mixing && candidate.TryAdd(size, maxSize, out place))
            {
                page = candidate;
                return true;
            }
        }
        (page, place) = (null!, default);
        return false;
    }

    private LayerPage AddPage(LayerPage? previous, int number, bool hasDepth)
    {
        if (_pageCount == _pages.Count)
        {
            _pages.Add(new() { Index = _pageCount });
        }
        var page = _pages[_pageCount++];
        page.Clear(previous, number, Mixing, hasDepth);
        return page;
    }

    private ref Segment GetSegment(int level) => ref _segments[_open[level]];

    private ref LevelPages GetPages(int level, int pageKind, int number)
    {
        if (number == 0)
        {
            return ref _levels[PageKindCount * level + pageKind];
        }
        var index = PageKindCount * number + pageKind;
        while (_results.Count <= index)
        {
            _results.Add(default);
        }
        return ref _results[index];
    }

    // Whether the last layer that has begun is in a result with this number.
    private bool IsOpen(int number)
    {
        foreach (var segment in _open.AsSpan())
        {
            if (_segments[segment].Page?.Number == number)
            {
                return true;
            }
        }
        return false;
    }

    // Whether the last layer that has begun can read a result. All that began in it has a higher number than its first segment.
    private bool IsKnown(int result)
    {
        var first = _open[Level];
        while (_segments[first].Previous >= 0)
        {
            first = _segments[first].Previous;
        }
        return _segments[first].Page is not { Number: > 0 } || result > first || _sources.AsSpan().Contains((first, result));
    }

    private void AddRead(int source, int draw)
    {
        ref var segment = ref GetSegment(Level);
        _reads.Add((source, draw, segment.FirstRead));
        segment.FirstRead = _reads.Count - 1;
        segment.Chain = Math.Max(segment.Chain, _segments[source].Chain + 1);
        _longestChain = Math.Max(_longestChain, segment.Chain + Level);
    }

    private void Open(LayerPage? page, int draw, bool isSeamless, bool isPlaneSeamless)
    {
        _open.Add(_segments.Count);
        AddSegment(page, draw, isSeamless, isPlaneSeamless, _chainOfEndedPages + 1, Level);
    }

    private void AddSegment(LayerPage? page, int draw, bool isSeamless, bool isPlaneSeamless, int chain, int level)
    {
        _longestChain = Math.Max(_longestChain, chain + level);
        _segments.Add(new()
        {
            Page = page, IsSeamless = isSeamless, IsPlaneSeamless = isPlaneSeamless, Chain = chain, FirstChain = chain, FirstRun = _runs.Count,
            Reader = -1, Previous = -1, FirstRead = -1, Pass = -1,
        });
        AddRun(draw, _segments.Count - 1);
    }

    // The inner layer is one that has just ended. The first draw can show it.
    private void AddRun(int draw, int segment, int inner = -1)
    {
        EndRun(draw);
        _runs.Add(new() { FirstDraw = draw, Segment = segment, Inner = inner });
    }

    // Only the last run can still get draws.
    private void EndRun(int draw)
    {
        if (_runs.Count > 0 && _runs[_runs.Count - 1] is var run && run.FirstDraw < draw)
        {
            _segments[run.Segment].HasDraws = true;
        }
    }

    private void End(int segment)
    {
        _segments[segment].EndRun = _runs.Count;
        _ended.Add(segment);
        _endedChain = Math.Max(_endedChain, _segments[segment].Chain);
    }

    // Ends the segment of a level. What comes next in the same target goes into another one, and is drawn over it.
    private void Interrupt(int level, int draw, bool isSeamless, bool endsPages)
    {
        ref var segment = ref GetSegment(level);
        segment.Reader = _segments.Count;
        segment.End = endsPages ? SegmentEnd.Pages : SegmentEnd.Segment;
        End(_open[level]);
        if (endsPages)
        {
            _chainOfEndedPages = _endedChain;
        }
        else
        {
            _interruptCount++;
        }
        var last = _open[level];
        _open[level] = _segments.Count;
        AddSegment(segment.Page, draw, isSeamless, isPlaneSeamless: false, (endsPages ? _endedChain : segment.Chain) + 1, level);
        GetSegment(level).Previous = last;
        GetSegment(level).HasDrawsBefore = _segments[last].HasDraws || _segments[last].HasDrawsBefore;
        GetSegment(level).ReadsBelow = _segments[last].ReadsBelow; // A move can put an earlier read into the last segment of the layer
        if (level < Level)
        {
            AddRun(draw, _open[Level]); // The layers in it go on
        }
    }

    // Each segment has one that needs it, which ended later. Its time is at least one more. What else reads it has ended later too, so when the loop comes
    // to a segment, its time is the one of the longest way to the end.
    private void SetTimes()
    {
        var (max, min) = (0, 0);
        for (var i = _ended.Count - 1; i >= 0; i--)
        {
            ref var segment = ref _segments.UnsafeGetRefAt(_ended[i]);
            if (segment.End == SegmentEnd.Pages)
            {
                min = max + 1; // Before the first pages of the layers that come after it
            }
            segment.Time = segment.Reader < 0 ? 0 : Math.Max(_segments[segment.Reader].Time + 1, Math.Max(segment.Time, min));
            max = Math.Max(max, segment.Time);
            for (var read = segment.FirstRead; read >= 0; read = _reads[read].Next)
            {
                ref var source = ref _segments.UnsafeGetRefAt(_reads[read].Source);
                source.Time = Math.Max(source.Time, segment.Time + 1);
            }
        }
        LongestRow = max + 1;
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
                _order.Add((((long)-segment.Time << 32) | ((uint)(segment.Page?.Index + 1 ?? 0) << 2) | (segment.IsPlaneSeamless ? 2u : segment.IsSeamless ? 1u : 0u), i));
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
                _passes.Add(new() { Page = segment.Page, IsSeamless = segment.IsSeamless, IsPlaneSeamless = segment.IsPlaneSeamless });
            }
            segment.Pass = _passes.Count - 1;
        }
        _firstPassOfFrame = 0;
        while (_passes[_firstPassOfFrame].Page is not null)
        {
            _firstPassOfFrame++;
        }
        foreach (var item in _order.AsSpan())
        {
            ref readonly var segment = ref _segments.UnsafeGetRefAt(item.Segment);
            if (segment.Page is { } page)
            {
                page.FirstPass = page.FirstPass < 0 ? segment.Pass : page.FirstPass;
                page.LastPass = Math.Max(page.LastPass, GetPassOfReader(segment));
            }
            for (var read = segment.FirstRead; read >= 0; read = _reads[read].Next)
            {
                if (_segments[_reads[read].Source].Page is { } source)
                {
                    source.LastPass = Math.Max(source.LastPass, segment.Pass);
                }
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

    // The pass that shows what a segment has drawn, or goes on with it. Only the reads of a result say who needs it, so without them, it is its own.
    private int GetPassOfReader(in Segment segment)
    {
        ref readonly var last = ref segment;
        do
        {
            if (last.End == SegmentEnd.Result)
            {
                return segment.Pass;
            }
            last = ref _segments.UnsafeGetRefAt(last.Reader);
        }
        while (last.Pass < 0); // It continues the same page, but draws nothing
        return last.Pass;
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

    // Each pass gets its uses, in their order.
    private void AddUses()
    {
        var passes = _passes.AsSpan();
        foreach (ref readonly var use in _uses.AsSpan())
        {
            passes[_segments[use.Segment].Pass].UseCount++;
        }
        var count = 0;
        foreach (ref var pass in passes)
        {
            (pass.FirstUse, count, pass.UseCount) = (count, count + pass.UseCount, 0);
        }
        _usesOfPasses.UnsafeSetCount(count);
        foreach (ref readonly var use in _uses.AsSpan())
        {
            ref var pass = ref passes[_segments[use.Segment].Pass];
            _usesOfPasses[pass.FirstUse + pass.UseCount++] = use;
        }
    }

    // A pass can contain independent layers on one page. A batch that starts with the first draw
    // of a segment loses no samples, even if the layer began with a child in another pass.
    public bool SplitsLayer(int draw)
    {
        var (first, end) = (0, _runs.Count);
        while (first + 1 < end)
        {
            var middle = (first + end) / 2;
            if (_runs[middle].FirstDraw <= draw)
            {
                first = middle;
            }
            else
            {
                end = middle;
            }
        }
        if (_runs[first].FirstDraw < draw)
        {
            return true;
        }
        var segment = _runs[first].Segment;
        for (var i = _segments[segment].FirstRun; i < first; i++)
        {
            if (_runs[i].Segment == segment && _runs[i].FirstDraw < _runs[i + 1].FirstDraw)
            {
                return true;
            }
        }
        return false;
    }

    private DrawRange GetRange(int run, int drawCount) => new(_runs[run].FirstDraw, run + 1 < _runs.Count ? _runs[run + 1].FirstDraw : drawCount);

    /// <summary>Draws from one on, until the next run begins.</summary>
    private struct Run
    {
        public int FirstDraw;
        public int Segment;

        /// <summary>The segment of a layer that ended when it began, or -1 for none.</summary>
        public int Inner;
    }

    /// <summary>What has ended a segment.</summary>
    private enum SegmentEnd : byte
    {
        /// <summary>The end of its layer, or something that reads what it has drawn.</summary>
        Segment,

        /// <summary>The same, and the pages of the layers that ended before it can have the memory of the ones that come after it.</summary>
        Pages,

        /// <summary>The end of its layer, which is a result.</summary>
        Result,
    }

    private struct Segment
    {
        /// <summary>Where it is drawn, or null for the target of the frame.</summary>
        public LayerPage? Page;

        public bool IsSeamless;

        public bool IsPlaneSeamless;

        /// <summary>How many segments follow each other until this one, with it. It grows with each layer that is shown.</summary>
        public int Chain;

        /// <summary>The chain when it began, without the layers that it shows.</summary>
        public int FirstChain;

        /// <summary>The index of its first run, and the one after its last run.</summary>
        public int FirstRun;
        public int EndRun;

        /// <summary>
        /// The segment that needs it: the one that shows it or goes on with it, or the one around a result. It is -1 for the last one of the frame.
        /// </summary>
        public int Reader;

        /// <summary>The segment of the same layer that ended when it began, or -1 for none.</summary>
        public int Previous;

        /// <summary>The last one of its reads: a result, or what is below a backdrop. It is -1 for none.</summary>
        public int FirstRead;

        public SegmentEnd End;

        /// <summary>Whether something reads its page when it has ended, such as a backdrop.</summary>
        public bool IsRead;

        /// <summary>Whether it, or an earlier segment of the same layer, reads what was below a backdrop.</summary>
        public bool ReadsBelow;

        /// <summary>The number of its group in <see cref="MoveDraws"/>, or 0 for none.</summary>
        public int Group;

        public bool HasDraws;

        /// <summary>Whether an earlier segment of the same layer has draws.</summary>
        public bool HasDrawsBefore;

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
