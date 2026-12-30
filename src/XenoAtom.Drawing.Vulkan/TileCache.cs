// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Tiles that can be drawn in more than one frame.</summary>
internal struct CachedTiles
{
    /// <summary>
    /// The first instance: first the rectangles that are completely inside, then the tiles. Their places start at <see cref="Origin"/>,
    /// their edges at <see cref="FirstEdge"/>, and their draw is 0.
    /// </summary>
    public int FirstInstance;

    public int SolidCount;
    public int TileCount;

    /// <summary>The place of the edges in the buffer on the GPU.</summary>
    public int FirstEdge;

    /// <summary>How many edges there are, with the grid of a clip after them.</summary>
    public int EdgeCount;

    /// <summary>The upper left corner of the first tile, in the space of <see cref="TilePlacement.Matrix"/>.</summary>
    public Point32 Origin;

    /// <summary>The pixels for which there are tiles, in the same space.</summary>
    public Rect32 Region;

    /// <summary>When a frame drew them.</summary>
    public FrameUse LastUse;

    /// <summary>The index in the batch that makes them, or -1 if they are ready. Until then, only the region is known.</summary>
    public int Job;

    /// <summary>Whether they have the rule <see cref="FillRule.EvenOdd"/>.</summary>
    public bool IsEvenOdd;

    /// <summary>Whether more than one frame drew them.</summary>
    public bool IsReused;

    /// <summary>Whether there are none, because the shape has more lines than a <see cref="TileBuilder"/> takes.</summary>
    public bool HasTooManyLines;

    /// <summary>Whether a stroke is solid in some places, because it has too many dashes there.</summary>
    public bool HasTooManyDashes;

    /// <summary>How many tiles have a slot of the atlas, or -1 if nobody has looked yet which ones are worth it.</summary>
    public int AtlasCount;

    /// <summary>Whether the tiles follow a second time, with their slots.</summary>
    public bool IsInAtlas;

    /// <summary>The last frame that wanted the slots.</summary>
    public uint LastAtlasFrame;

    /// <summary>Whether they are for a clip, and have a grid.</summary>
    public bool IsClip;

    /// <summary>Whether only this exact view can use the tiles, because of the dash limit.</summary>
    public bool IsViewOnly;

    /// <summary>Whether no other frame can find these tiles. Then they need no second place for the atlas.</summary>
    public bool IsTemporary;

    /// <summary>The size of the grid in tiles, from <see cref="Origin"/> on. Outside, there is nothing.</summary>
    public Size32 GridSize;

    /// <summary>The first cell of the grid for the processor.</summary>
    public int FirstCell;

    /// <summary>Gets the place of the grid in the buffer on the GPU.</summary>
    public readonly int Grid => FirstEdge + EdgeCount - GridSize.Width * GridSize.Height - 1;
}

/// <summary>A part of the edges that moves to another buffer.</summary>
internal readonly record struct EdgeCopy(int From, int To, int Count);

/// <summary>Where a shape is.</summary>
/// <remarks>
/// The tiles only depend on where a shape is within a pixel. So they are made near the origin, and <see cref="X"/> and <see cref="Y"/> say
/// by how many pixels they move from there. In a layer, a shape exactly between two fractions of a pixel can differ by one step of coverage
/// on a partial redraw.
/// </remarks>
internal readonly struct TilePlacement
{
    // A larger shape, or one that is farther away, is made in its place, and not kept.
    private const double MaxSize = 1 << 24;
    private const double MaxDistance = 1 << 29;

    // Tiles have half a step of it as their unit. What is nearer is the same place, up to rounding errors.
    private const double FractionsPerPixel = 4096;

    // Rounding can move a line just far enough to change the dash count of the whole contour.
    // Only strokes that need the exact translation have to pass the cache by.
    private static bool NeedsExactMove(in Stroke stroke, RectF64 bounds, double length, in Matrix3x2F64 transform)
    {
        double x = transform.M31 * FractionsPerPixel, y = transform.M32 * FractionsPerPixel;
        if (x == Math.Round(x) && y == Math.Round(y))
        {
            return false;
        }
        // A shape and its path must round the move alike. Allow for the points of the largest simple shape
        // in PathBuilder, a rounded rectangle with a line and two cubics at each corner.
        const int shapePoints = 1 + 4 * (1 + 2 * 3);
        return DashWalker.MayReachLimit(stroke, Math.Max(length, PathData.GetMaxContourLength(bounds, shapePoints)), transform);
    }

    /// <summary>From the space of the shape to the one of the tiles.</summary>
    public readonly Matrix3x2F64 Matrix;

    /// <summary>All pixels of the shape, in the space of the tiles.</summary>
    public readonly Rect32 Bounds;

    /// <summary>The ones that somebody can see.</summary>
    public readonly Rect32 Visible;

    public readonly int X;
    public readonly int Y;

    /// <summary>The place within a pixel: x, and y in the upper 16 bits.</summary>
    public readonly uint Fraction;

    /// <summary>Whether a shape with the same matrix and the same fraction has the same tiles.</summary>
    public readonly bool CanBeKept;

    /// <summary>Finds the place of a shape. If somebody can see it, <see cref="Visible"/> is not empty.</summary>
    /// <param name="bounds">A rectangle around the shape.</param>
    /// <param name="stroke">Its stroke, or null to fill it.</param>
    /// <param name="transform">Moves it to pixels.</param>
    /// <param name="view">The pixels that can be seen.</param>
    /// <param name="pathLength">The bound of the length for a path, or zero for a simple shape.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TilePlacement(RectF64 bounds, in Stroke? stroke, in Matrix3x2F64 transform, Rect32 view, double pathLength = 0)
        : this(stroke is null ? GetLocalBounds(bounds, transform) : GetLocalBounds(bounds, stroke.GetValueOrDefault(), transform), transform, view,
            stroke is { Dashes.IsEmpty: false } && NeedsExactMove(stroke.GetValueOrDefault(), bounds, pathLength, transform))
    {
    }

    /// <summary>Finds the place of a shape. If somebody can see it, <see cref="Visible"/> is not empty.</summary>
    /// <param name="local">What <c>GetLocalBounds</c> gives for the shape.</param>
    /// <param name="transform">Moves it to pixels.</param>
    /// <param name="view">The pixels that can be seen.</param>
    /// <param name="needsExactMove">Whether rounding to the nearest fraction could change the dashes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TilePlacement(RectF64 local, in Matrix3x2F64 transform, Rect32 view, bool needsExactMove = false)
    {
        double x = transform.M31, y = transform.M32;
        if (!local.IsFinite || !double.IsFinite(x) || !double.IsFinite(y))
        {
            this = default;
            return;
        }

        double left = Math.Floor(local.Left), top = Math.Floor(local.Top);
        x = Math.Round(x * FractionsPerPixel) / FractionsPerPixel;
        y = Math.Round(y * FractionsPerPixel) / FractionsPerPixel;
        double wholeX = Math.Floor(x), wholeY = Math.Floor(y);
        double placeX = wholeX + left, placeY = wholeY + top;
        CanBeKept = !needsExactMove && local.Width <= MaxSize && local.Height <= MaxSize && Math.Abs(placeX) <= MaxDistance && Math.Abs(placeY) <= MaxDistance;
        if (!CanBeKept)
        {
            (X, Y, Fraction) = (0, 0, 0);
            Matrix = transform;
            Bounds = local.Offset(new(transform.M31, transform.M32)).RoundOut();
            Visible = Rect32.Intersect(Bounds, view);
            return;
        }

        x -= wholeX;
        y -= wholeY;
        (X, Y) = ((int)placeX, (int)placeY);
        Fraction = (uint)(x * FractionsPerPixel) | ((uint)(y * FractionsPerPixel) << 16);
        Matrix = new(transform.M11, transform.M12, transform.M21, transform.M22, x - left, y - top);
        Bounds = local.Offset(new(x - left, y - top)).RoundOut();
        Visible = Rect32.Intersect(Bounds, view.Offset(new(-X, -Y)));
    }

    /// <summary>Places a sharp shape or a joined clip on the grid of the target, before moving its tiles to a page.</summary>
    /// <param name="pixels">The bounds of the shape in the target.</param>
    /// <param name="transform">Moves it to pixels of the target.</param>
    /// <param name="view">The pixels that can be seen in the target.</param>
    /// <param name="way">From the target to the page.</param>
    public TilePlacement(Rect32 pixels, in Matrix3x2F64 transform, Rect32 view, Size32 way)
    {
        (X, Y) = (way.Width, way.Height);
        (Matrix, Bounds, Visible) = (transform, pixels, Rect32.Intersect(pixels, view));
    }

    /// <summary>Gets a rectangle around a shape in pixels, before it is moved by the last row of the matrix.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF64 GetLocalBounds(RectF64 bounds, in Matrix3x2F64 transform) => WithoutMove(transform).TransformBounds(bounds);

    /// <summary>Gets the same for the stroke of a shape.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF64 GetLocalBounds(RectF64 bounds, in Stroke stroke, in Matrix3x2F64 transform)
        => PathTiler.GetStrokeBounds(bounds, stroke, WithoutMove(transform));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Matrix3x2F64 WithoutMove(in Matrix3x2F64 transform) => new(transform.M11, transform.M12, transform.M21, transform.M22, 0, 0);

    /// <summary>The pixels for which it is worth to make tiles.</summary>
    /// <param name="isKept">Whether another frame can find the tiles.</param>
    public Rect32 GetRegion(bool isKept)
    {
        const int smallSize = 256, largeSize = 1 << 15, maxSize = 1 << 24;
        long width = (long)Bounds.Right - Bounds.Left, height = (long)Bounds.Bottom - Bounds.Top;
        if (width > maxSize || height > maxSize)
        {
            return Visible;
        }
        if (width <= smallSize && height <= smallSize)
        {
            return Bounds;
        }
        if (width * height <= 2 * ((long)Visible.Width * Visible.Height) && width <= largeSize && height <= largeSize)
        {
            return Bounds;
        }

        // With a margin, so that a small move finds its tiles. The tiles begin where those of the whole shape do: edges are cut and rounded there, so with
        // other tiles, single pixels would differ by one step, depending on what was visible first.
        var (marginX, marginY) = isKept ? (Visible.Width / 4, Visible.Height / 4) : (0, 0);
        int left = Bounds.Left + ((Visible.Left - marginX - Bounds.Left) & -TileBuilder.TileSize), top = Bounds.Top + ((Visible.Top - marginY - Bounds.Top) & -TileBuilder.TileSize);
        return Rect32.Intersect(Bounds, new(left, top, Visible.Right + marginX, Visible.Bottom + marginY));
    }
}

/// <summary>
/// Makes the tiles of paths, and keeps them for the next frames: the instances here, and the edges in a buffer on the GPU. It decides what is
/// where in this buffer, but it knows no object of the GPU.
/// </summary>
/// <remarks>
/// <para>
/// A place in the buffer is written once. New edges come after all others, and once the buffer is full, the ones that are still of use move
/// to another buffer. So it does not matter when the GPU draws a frame, and whether it does.
/// </para>
/// <para>
/// The coverage of tiles that come back is kept too, in the slots of an atlas, if it takes the GPU long to compute it from the edges. Small
/// glyphs are always there. When all slots are used, the atlas starts again with none.
/// </para>
/// <para>
/// In a frame, first call <c>GetTiles</c> for all shapes, then <see cref="MakeTiles"/>, which makes all new ones at once.
/// </para>
/// </remarks>
/// <param name="batch">What makes the tiles.</param>
internal sealed partial class TileCache(TileBatch batch)
{
    // Tiles that no frame has drawn for so long are old. With 60 frames in a second, these are 2 seconds.
    private const int MaxAge = 120;

    // To fill an atlas again costs time, so it does not happen in each frame, unless there is little to fill in.
    private const int MinFramesOfAtlas = 60;

    private const int PixelsPerSlot = TileBuilder.TileSize * TileBuilder.TileSize;

    private TileBatch _batch = batch;
    private TileTable<PathKey> _paths = new();
    private TileTable<PathKey> _otherPaths = new();
    private TileTable<ShapeKey> _shapes = new();
    private TileTable<ShapeKey> _otherShapes = new();
    private UnsafeList<CachedTiles> _entries = new();
    private UnsafeList<int> _newIndices = new();
    private UnsafeList<GpuInstance> _instances = new();
    private UnsafeList<TileEdge> _newEdges = new();
    private UnsafeList<EdgeCopy> _copies = new();
    private UnsafeList<GpuAtlasTile> _newAtlasTiles = new();
    private ListUse _listUse;
    private bool _hasUnusedLists;
    private int _lastNewEdges;
    private FrameClock _clock;
    private FrameExtent _lastExtent;

    // The entries from here on have no tiles yet.
    private int _firstWaiting;
    private bool _wasAtlasFull;
    private int _atlasDemand;
    private int _atlasInUse;
    private int _framesOfAtlas;

    /// <inheritdoc cref="TileBatch.Picture"/>
    public int Picture
    {
        get => _batch.Picture;
        set
        {
            if (value != _batch.Picture && HasWaitingImages)
            {
                Generation++; // A run that is kept asks for its images again, so that they also belong to this picture
            }
            _batch.Picture = value;
        }
    }

    /// <summary>Gets how many edges the buffer on the GPU has.</summary>
    public int EdgeCount { get; private set; }

    /// <summary>Gets the edges that are still missing there. They come after the others.</summary>
    public ReadOnlySpan<TileEdge> NewEdges => _newEdges.AsSpan();

    /// <summary>Gets the number of paths and strokes that have tiles.</summary>
    public int Count => _entries.Count;

    /// <summary>Gets how many paths and strokes got new tiles since the cache was created.</summary>
    public long MadeCount { get; private set; }

    /// <summary>Gets how often tiles were found again since then.</summary>
    public long FoundCount { get; private set; }

    /// <summary>Gets how many tiles, clips and images of glyphs were thrown out since then.</summary>
    public long RemovedCount { get; private set; }

    /// <summary>Gets the bytes reserved for tiles, instances and clip grids on the CPU.</summary>
    internal long TileBytes => (long)_entries.Capacity * Unsafe.SizeOf<CachedTiles>() + (long)_instances.Capacity * Unsafe.SizeOf<GpuInstance>() + _cells.Capacity;

    /// <summary>Gets the bytes reserved for the places of small glyphs in the atlas.</summary>
    internal long GlyphBytes => (long)_images.Capacity * Unsafe.SizeOf<GlyphImage>();

    /// <summary>Gets tiles by the index that <c>GetTiles</c> returned.</summary>
    public ref CachedTiles this[int index] => ref _entries.UnsafeGetRefAt(index);

    /// <summary>Gets the rectangles that are completely inside of a shape.</summary>
    public ReadOnlySpan<GpuInstance> GetSolids(in CachedTiles tiles) => _instances.AsSpan().Slice(tiles.FirstInstance, tiles.SolidCount);

    /// <summary>Gets the tiles of a shape.</summary>
    /// <param name="tiles">The tiles, which are ready.</param>
    /// <param name="canUseAtlas">Whether some of them can be tiles with a slot of the atlas. A clip cannot cut the pixels of these.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<GpuInstance> GetInstances(ref CachedTiles tiles, bool canUseAtlas)
    {
        var first = tiles.FirstInstance + tiles.SolidCount;
        var isInAtlas = canUseAtlas && tiles.IsReused && TryAddToAtlas(ref tiles);
        return _instances.AsSpan().Slice(isInAtlas ? first + tiles.TileCount : first, tiles.TileCount);
    }

    /// <summary>Gets the number of slots of the atlas.</summary>
    public int AtlasCapacity { get; private set; }

    /// <summary>Gets the number of slots that have a tile.</summary>
    public int AtlasCount { get; private set; }

    /// <summary>Gets how many slots are taken: by tiles, and by the images of glyphs.</summary>
    public int AtlasTaken => AtlasCount + SlotsOfImages - _shelves.FreeArea / PixelsPerSlot;

    /// <summary>Gets whether there were not enough slots for a shape since the last reset.</summary>
    public bool IsAtlasFull { get; private set; }

    /// <summary>
    /// Gets how many slots the last frame would have used, if all of them had been there. As long as <see cref="IsAtlasCounted"/> is false,
    /// some images of glyphs are missing.
    /// </summary>
    public int AtlasDemand { get; private set; }

    /// <summary>Gets how many slots the last frame used, with the same exception.</summary>
    public int AtlasInUse { get; private set; }

    /// <summary>Gets whether the atlas was full during the whole last frame. Only then, each glyph is counted.</summary>
    public bool IsAtlasCounted { get; private set; }

    /// <summary>Gets whether the current frame has begun with an atlas in which all slots were free.</summary>
    public bool IsAtlasNew => _framesOfAtlas == 0;

    /// <summary>Gets whether the atlas is so old that it can start again, although much of it is still of use.</summary>
    public bool CanAtlasStartAgain => _framesOfAtlas >= MinFramesOfAtlas;

    /// <summary>Gets the tiles that the GPU must still write into their slots, with the places of their edges.</summary>
    public ReadOnlySpan<GpuAtlasTile> NewAtlasTiles => _newAtlasTiles.AsSpan();

    /// <summary>Starts again with an atlas in which all slots are free.</summary>
    /// <param name="capacity">The number of its slots.</param>
    public void ResetAtlas(int capacity)
    {
        AtlasCapacity = capacity;
        AtlasCount = 0;
        _framesOfAtlas = 0;
        IsAtlasFull = false;
        _newAtlasTiles.Clear();
        ClearImages();
        foreach (ref var entry in _entries.AsSpan())
        {
            (entry.IsInAtlas, entry.LastAtlasFrame) = (false, 0);
        }
        (_atlasDemand, _atlasInUse) = (0, 0);
    }

    /// <summary>
    /// Gets whether the atlas should start again before the shapes of a frame that has just begun: there were too few slots and a larger one is possible,
    /// or many of them belong to tiles that nobody draws any more. After a frame that only drew an area, nobody knows how many slots the others need.
    /// </summary>
    /// <param name="minCapacity">The number of slots that an atlas has at least.</param>
    /// <param name="capacity">The number of slots for <see cref="ResetAtlas"/>.</param>
    public bool NeedsNewAtlas(int minCapacity, out int capacity)
    {
        capacity = AtlasCapacity;
        if (!IsAtlasCounted)
        {
            return false;
        }
        // A canvas alone has no window to keep slots for. Once the atlas is old enough, it can start again and shrink.
        var extent = CanAtlasStartAgain && !_clock.HasPreviousLargeFrame ? FrameExtent.Complete : _lastExtent;
        var wasComplete = extent == FrameExtent.Complete;
        capacity = (int)Math.Clamp(BitOperations.RoundUpToPowerOf2((uint)AtlasDemand) * 2L, wasComplete ? minCapacity : AtlasCapacity, AtlasStore.MaxCapacity);
        return capacity > AtlasCapacity || (CanAtlasStartAgain ? IsAtlasOld(extent == FrameExtent.Small ? 1 : 0.25) : wasComplete && IsAtlasOld(0.75));
    }

    /// <summary>Says that the new tiles are in the atlas.</summary>
    public void OnAtlasWritten() => _newAtlasTiles.Clear();

    /// <summary>Says that a frame begins.</summary>
    /// <param name="extent">How much of its target it draws.</param>
    /// <returns>Whether so much is old that <see cref="Compact"/> is worth it.</returns>
    public bool BeginFrame(FrameExtent extent = FrameExtent.Complete)
    {
        _lastExtent = _clock.Extent;
        _clock.Begin(extent);
        _framesOfAtlas = _clock.Frame == 1 ? 0 : _framesOfAtlas + 1; // The first frame has a new atlas too
        LacksSubpixels = false;
        Paintings.BeginFrame();

        // Each height that glyphs have needs a row that is not full.
        AtlasDemand = _atlasDemand + (int)((_imageDemand + _shelves.FreeArea) / PixelsPerSlot);
        AtlasInUse = _atlasInUse + (int)(_imagesInUse / PixelsPerSlot);
        (_atlasDemand, _atlasInUse, _imageDemand, _imagesInUse) = (0, 0, 0, 0);
        IsAtlasFull |= AtlasCapacity == 0 || _strikes.Count > MaxStrikes;
        (IsAtlasCounted, _wasAtlasFull) = (_wasAtlasFull && IsAtlasFull, IsAtlasFull);
        // Tiles collect until the cache is compacted, so even at a steady scale the lists vary more than those of a frame.
        _hasUnusedLists = _listUse.EndFrame(
            (long)Unsafe.SizeOf<CachedTiles>() * _entries.Count + (long)Unsafe.SizeOf<GpuInstance>() * _instances.Count + _cells.Count + (long)Unsafe.SizeOf<TileEdge>() * _lastNewEdges
            + _batch.TakeListSize(), _lastExtent, maxTimesTooLarge: 8);
        if (_clock.Frame % MaxAge != 0 || _hasUnusedLists)
        {
            return _hasUnusedLists;
        }

        var oldCount = 0;
        foreach (ref readonly var entry in _entries.AsSpan())
        {
            oldCount += IsKept(entry, MaxAge) ? 0 : 1;
        }
        return oldCount * 2 > _entries.Count;
    }

    /// <summary>Says that the new edges are on the GPU too, after the others.</summary>
    public void OnUploaded()
    {
        EdgeCount += _newEdges.Count;
        _lastNewEdges = _newEdges.Count;
        _newEdges.Clear();
        _newCells = 0;
    }

    /// <summary>Forgets everything.</summary>
    public void Clear()
    {
        RemovedCount += _entries.Count;
        _batch.Clear();
        _newEdges.Clear();
        _paths.Clear();
        _shapes.Clear();
        _glyphs.Clear();
        _tileStrikes.Clear();
        _entries.Clear();
        _instances.Clear();
        _cells.Clear();
        _newCells = 0;
        _newAtlasTiles.Clear();
        _firstWaiting = 0;
        ClearImages();
        EdgeCount = 0;
        AtlasCount = 0;
        IsAtlasFull = false;
    }

    /// <summary>
    /// Forgets the tiles that will hardly be drawn again, between two frames: the old ones, and the ones that a single frame has drawn, but not
    /// the last one. What <see cref="FrameClock"/> keeps stays.
    /// </summary>
    /// <param name="maxEdges">If more edges stay, only the tiles of the last frame are kept, and what <see cref="FrameClock"/> keeps.</param>
    /// <returns>The edges that must move to another buffer. <see cref="EdgeCount"/> counts the ones that are there afterwards.</returns>
    public ReadOnlySpan<EdgeCopy> Compact(int maxEdges)
    {
        var maxAge = MaxAge;
        var keptEdges = 0L;
        foreach (ref readonly var entry in _entries.AsSpan())
        {
            keptEdges += IsKept(entry, maxAge) ? entry.EdgeCount : 0;
        }
        if (keptEdges > maxEdges)
        {
            maxAge = 0;
        }

        _copies.Clear();
        _newIndices.Clear();
        int count = 0, instanceCount = 0, edgeCount = 0, cellCount = 0;
        var entries = _entries.AsSpan();
        var instances = _instances.AsSpan();
        var cells = _cells.AsSpan();
        foreach (ref readonly var old in entries)
        {
            if (!IsKept(old, maxAge))
            {
                _newIndices.Add(-1);
                continue;
            }

            _newIndices.Add(count);
            var entry = old;
            var ownInstances = instances.Slice(entry.FirstInstance, entry.SolidCount + 2 * entry.TileCount);
            ownInstances.CopyTo(instances[instanceCount..]);
            entry.FirstInstance = instanceCount;
            instanceCount += ownInstances.Length;
            var ownCells = GetCells(entry);
            ownCells.CopyTo(cells[cellCount..]);
            entry.FirstCell = cellCount;
            cellCount += ownCells.Length;
            if (_copies.Count > 0 && _copies[_copies.Count - 1] is var last && last.From + last.Count == entry.FirstEdge)
            {
                _copies[_copies.Count - 1] = last with { Count = last.Count + entry.EdgeCount };
            }
            else if (entry.EdgeCount > 0)
            {
                _copies.Add(new(entry.FirstEdge, edgeCount, entry.EdgeCount));
            }
            entry.FirstEdge = edgeCount;
            edgeCount += entry.EdgeCount;
            entries[count++] = entry;
        }
        RemovedCount += _entries.Count - count;
        _entries.UnsafeSetCount(count);
        _firstWaiting = count;
        _instances.UnsafeSetCount(instanceCount);
        _cells.UnsafeSetCount(cellCount);
        EdgeCount = edgeCount;
        KeepIndices(ref _paths, ref _otherPaths);
        KeepIndices(ref _shapes, ref _otherShapes);
        KeepIndices(ref _glyphs, ref _otherGlyphs);
        KeepTileStrikes(maxAge);
        if (_hasUnusedLists)
        {
            ShrinkLists();
        }
        return _copies.AsSpan();
    }

    // The tiles that are left are those of the last frames.
    private void ShrinkLists()
    {
        _hasUnusedLists = false;
        _batch = _batch.CreateAnother();
        ListUse.Shrink(ref _entries);
        ListUse.Shrink(ref _instances);
        ListUse.Shrink(ref _cells);
        ListUse.Shrink(ref _copies);
        _paths.TrimExcess();
        _shapes.TrimExcess();
        _glyphs.TrimExcess();
        _tileStrikes.TrimExcess();
        (_otherPaths, _otherShapes, _otherGlyphs, _otherTileStrikes) = (new(), new(), new(), new());
        (_newIndices, _newEdges, _newAtlasTiles) = (new(), new(), new());
    }

    // Between two frames. What a single frame has drawn, but not the last one, will hardly come back.
    private bool IsKept(in CachedTiles entry, int maxAge) => !entry.IsTemporary && IsKept(entry.LastUse, entry.IsReused, maxAge);

    private bool IsKept(FrameUse lastUse, bool isReused, int maxAge) => _clock.Frame - 1 - lastUse.Frame <= (isReused ? (uint)maxAge : 0) || _clock.IsKept(lastUse);

    /// <summary>Gets the tiles of a path.</summary>
    /// <param name="path">The path.</param>
    /// <param name="fillRule">What is inside, if there is no stroke.</param>
    /// <param name="stroke">How to draw its outline, or null to fill it.</param>
    /// <param name="placement">Where it is.</param>
    /// <returns>The index of the tiles, until <see cref="Compact"/> or <see cref="Clear"/>.</returns>
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetTiles(GeometryPath path, FillRule fillRule, in Stroke? stroke, in TilePlacement placement)
    {
        var index = Find(ref _paths, new(path, stroke.HasValue ? FillRule.NonZero : fillRule, stroke, placement), placement, out var isNew);
        if (isNew)
        {
            ref var tiles = ref this[index];
            tiles.Job = _batch.Add(path, fillRule, stroke, placement.Matrix, tiles.Region);
            SetDashView(ref tiles, stroke, placement.Visible);
            tiles.IsEvenOdd = !stroke.HasValue && fillRule == FillRule.EvenOdd;
        }
        return index;
    }

    /// <summary>Gets the tiles of a path that a recorder has copied. No other frame finds them.</summary>
    /// <param name="path">The path.</param>
    /// <param name="fillRule">What is inside, if there is no stroke.</param>
    /// <param name="stroke">How to draw its outline, or null to fill it.</param>
    /// <param name="placement">Where it is.</param>
    /// <returns>The index of the tiles, until <see cref="Compact"/> or <see cref="Clear"/>.</returns>
    public int GetTilesOfCopy(in PicturePath path, FillRule fillRule, in Stroke? stroke, in TilePlacement placement)
    {
        var index = AddEntry(placement.GetRegion(isKept: false), isTemporary: true);
        ref var tiles = ref this[index];
        tiles.Job = _batch.Add(path, fillRule, stroke, placement.Matrix, tiles.Region);
        SetDashView(ref tiles, stroke, placement.Visible);
        tiles.IsEvenOdd = !stroke.HasValue && fillRule == FillRule.EvenOdd;
        return index;
    }

    /// <summary>Gets the tiles of a shape with sharp edges. No other frame finds them.</summary>
    /// <param name="content">The picture.</param>
    /// <param name="command">The command that draws the shape, or that would fill a clip.</param>
    /// <param name="placement">Where it is.</param>
    /// <param name="isClip">Whether it is a clip.</param>
    /// <returns>The index of the tiles, until <see cref="Compact"/> or <see cref="Clear"/>.</returns>
    public int GetSharpTiles(in PictureContent content, in PictureCommand command, in TilePlacement placement, bool isClip)
    {
        var index = AddEntry(placement.GetRegion(isKept: false), isTemporary: true);
        ref var tiles = ref this[index];
        tiles.Job = _batch.AddSharp(content, command, placement.Matrix, tiles.Region, placement.Visible);
        tiles.IsClip = isClip;
        return index;
    }

    /// <summary>Gets the tiles of a shape that is not a path.</summary>
    /// <param name="content">The picture.</param>
    /// <param name="command">The command that draws it.</param>
    /// <param name="stroke">Its stroke, or null to fill it.</param>
    /// <param name="placement">Where it is.</param>
    /// <returns>The index of the tiles, until <see cref="Compact"/> or <see cref="Clear"/>.</returns>
    [SkipLocalsInit]
    public int GetTiles(in PictureContent content, in PictureCommand command, in Stroke? stroke, in TilePlacement placement)
    {
        var index = Find(ref _shapes, new(content, command, new(null, FillRule.NonZero, stroke, placement)), placement, out var isNew);
        if (isNew)
        {
            ref var tiles = ref this[index];
            tiles.Job = _batch.Add(content, command, placement.Matrix, tiles.Region);
            SetDashView(ref tiles, stroke, placement.Visible);
        }
        return index;
    }

    private void SetDashView(ref CachedTiles tiles, in Stroke? stroke, Rect32 visible)
    {
        if (stroke is { Dashes.IsEmpty: false } && _batch.TrySetDashView(tiles.Job, visible))
        {
            // Each return to the view costs a pattern. Even a smaller view can need more of them.
            tiles.Region = visible;
            tiles.IsViewOnly = true;
        }
    }

    /// <summary>Makes all tiles that are not ready.</summary>
    /// <param name="maxNewEdges">The most edges that <see cref="NewEdges"/> can have. The shapes after them have no tiles in this frame.</param>
    /// <returns>
    /// The limits because of which some have no tiles or no pixels. The ones of an entry with <see cref="CachedTiles.HasTooManyLines"/> are not in it.
    /// </returns>
    public RenderLimitKinds MakeTiles(int maxNewEdges)
    {
        _batch.Run(maxNewEdges, _newEdges.Count);
        var hasAll = true;
        foreach (ref var tiles in _entries.AsSpan()[_firstWaiting..])
        {
            var result = _batch.GetResult(tiles.Job);
            hasAll &= TryComplete(ref tiles, result, (int)PictureReserve.GetMaxOf(maxNewEdges, result.Picture));
        }
        _firstWaiting = _entries.Count;
        var limits = CompleteImages(maxNewEdges) | (hasAll ? RenderLimitKinds.None : RenderLimitKinds.Shapes);
        _batch.Clear();
        return limits;
    }

    /// <summary>Says that the current <see cref="Picture"/> needs tiles that are not ready, also if another one has added them.</summary>
    /// <param name="index">Their index. The caller has seen that they are not ready, so nobody else pays for the question.</param>
    public void ShareTiles(int index) => _batch.Share(this[index].Job);

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int Find<TKey>(scoped ref TileTable<TKey> table, scoped in TKey key, scoped in TilePlacement placement, out bool isNew) where TKey : struct, ITileKey<TKey>
    {
        if (placement.CanBeKept)
        {
            ref var index = ref table.GetIndex(key, out var exists);
            if (exists)
            {
                ref var tiles = ref this[index];
                // A move can bring too many dashes into view, or hide enough of them to draw the pattern again.
                if (tiles.IsViewOnly ? tiles.Region == placement.Visible : tiles.Region.Contains(placement.Visible))
                {
                    if (tiles.LastUse.Frame != _clock.Frame)
                    {
                        tiles.IsReused = true;
                        tiles.LastUse = _clock.Use(tiles.LastUse);
                    }
                    FoundCount++;
                    isNew = false;
                    return index;
                }
            }
            index = _entries.Count;
        }

        isNew = true;
        return AddEntry(placement.GetRegion(isKept: true), isTemporary: !placement.CanBeKept);
    }

    private int AddEntry(Rect32 region, bool isTemporary)
    {
        MadeCount++;
        var last = _entries.Count;
        _entries.UnsafeSetCount(last + 1);
        ref var entry = ref _entries.UnsafeGetRefAt(last); // Written in its place, because a copy of so many small parts waits for all of them
        entry = default;
        entry.Region = region;
        entry.IsTemporary = isTemporary;
        entry.LastUse = _clock.Use(default);
        entry.AtlasCount = -1;
        return last;
    }

    // Turns the tiles that were just made into instances. Returns whether there is a place for them.
    private bool TryComplete(ref CachedTiles tiles, in TileBatchResult result, int maxNewEdges)
    {
        const int size = TileBuilder.TileSize;
        tiles.Job = -1;
        tiles.FirstInstance = _instances.Count;
        tiles.FirstEdge = EdgeCount + _newEdges.Count;
        if (result.IsLeftOut || result.Edges.Length + (tiles.IsClip ? MeasureGrid(ref tiles, result) : 0) > maxNewEdges - _newEdges.Count)
        {
            // The next frame does not find it, and tries again.
            (tiles.Region, tiles.GridSize) = (default, default);
            return false;
        }

        (tiles.HasTooManyLines, tiles.HasTooManyDashes) = (result.HasTooManyLines, result.HasTooManyDashes);
        tiles.Origin = result.Origin;
        tiles.SolidCount = result.Spans.Length;
        tiles.TileCount = result.Tiles.Length;
        tiles.EdgeCount = result.Edges.Length;
        var count = _newEdges.Count;
        _newEdges.UnsafeSetCount(count + result.Edges.Length);
        result.Edges.CopyTo(_newEdges.AsSpan()[count..]);

        // Only a tile that comes back can have a slot in the atlas.
        _instances.UnsafeSetCount(tiles.FirstInstance + tiles.SolidCount + (tiles.IsTemporary ? 1 : 2) * tiles.TileCount);
        var instances = _instances.AsSpan()[tiles.FirstInstance..];
        for (var i = 0; i < result.Spans.Length; i++)
        {
            ref readonly var span = ref result.Spans[i];
            instances[i] = GpuInstance.CreateSolid(span.Column * size, span.Row * size, span.Width * size, size, 0);
        }
        instances = instances.Slice(tiles.SolidCount, tiles.TileCount);
        var fillRule = tiles.IsEvenOdd ? FillRule.EvenOdd : FillRule.NonZero;
        for (var i = 0; i < instances.Length; i++)
        {
            instances[i] = GpuInstance.CreateTile(result.Tiles[i], fillRule, -result.FirstEdge, 0);
        }
        if (tiles.IsClip)
        {
            AddGrid(ref tiles);
        }
        return true;
    }

    // Gives slots to the tiles that are worth it, if there are enough.
    private bool TryAddToAtlas(ref CachedTiles tiles)
    {
        var source = _instances.AsSpan().Slice(tiles.FirstInstance + tiles.SolidCount, 2 * tiles.TileCount);
        var withSlots = source[tiles.TileCount..];
        source = source[..tiles.TileCount];
        if (tiles.AtlasCount < 0)
        {
            tiles.AtlasCount = 0;
            foreach (ref readonly var tile in source)
            {
                tiles.AtlasCount += tile.IsWorthAtlas ? 1 : 0;
            }
        }

        if (tiles.LastAtlasFrame != _clock.Frame)
        {
            tiles.LastAtlasFrame = _clock.Frame;
            _atlasDemand += tiles.AtlasCount;
            _atlasInUse += tiles.IsInAtlas ? tiles.AtlasCount : 0;
        }
        if (tiles.IsInAtlas)
        {
            return true;
        }
        if (tiles.AtlasCount > AtlasCapacity - AtlasCount - SlotsOfImages)
        {
            IsAtlasFull = true;
            return false;
        }
        if (tiles.AtlasCount == 0)
        {
            return false;
        }

        for (var i = 0; i < source.Length; i++)
        {
            ref readonly var tile = ref source[i];
            if (tile.IsWorthAtlas)
            {
                _newAtlasTiles.Add(new(tile, tiles.FirstEdge, AtlasStore.GetPlace(AtlasCount)));
                withSlots[i] = tile.WithSlot(AtlasCount++);
            }
            else
            {
                withSlots[i] = tile;
            }
        }
        tiles.IsInAtlas = true;
        return true;
    }

    private void KeepIndices<TKey>(ref TileTable<TKey> table, ref TileTable<TKey> other) where TKey : struct, ITileKey<TKey>
    {
        table.CopyTo(_newIndices.AsSpan(), ref other);
        table.Clear();
        (table, other) = (other, table);
    }

    /// <summary>What makes the tiles of a path.</summary>
    internal readonly struct PathKey : ITileKey<PathKey>
    {
        private readonly object? _path;
        private readonly double _m11;
        private readonly double _m12;
        private readonly double _m21;
        private readonly double _m22;
        private readonly uint _fraction;
        private readonly int _kind; // The rule, and 2 for a clip
        private readonly Stroke? _stroke;

        public PathKey(object? path, FillRule fillRule, in Stroke? stroke, in TilePlacement placement, bool isClip = false)
        {
            _path = path;
            _m11 = placement.Matrix.M11;
            _m12 = placement.Matrix.M12;
            _m21 = placement.Matrix.M21;
            _m22 = placement.Matrix.M22;
            _fraction = placement.Fraction;
            _kind = (int)fillRule + (isClip ? 2 : 0);
            _stroke = stroke;
        }

        public bool HasSameTiles(in PathKey other)
            => ReferenceEquals(_path, other._path) && _m11 == other._m11 && _m12 == other._m12 && _m21 == other._m21 && _m22 == other._m22
               && _fraction == other._fraction && _kind == other._kind
               && _stroke.HasValue == other._stroke.HasValue && (!_stroke.HasValue || _stroke.GetValueOrDefault().Equals(other._stroke.GetValueOrDefault()));

        public ulong GetHash(in TileHash hash) => TileHash.Finish(GetSum(hash));

        // The first 8 parts of a hash code.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ulong GetSum(in TileHash hash)
        {
            // The fraction has 28 bits.
            var sum = hash.Get(0, (uint)RuntimeHelpers.GetHashCode(_path) | ((ulong)(_fraction | ((uint)_kind << 28)) << 32))
                + hash.Get(1, _m11) + hash.Get(2, _m12) + hash.Get(3, _m21) + hash.Get(4, _m22);
            if (_stroke.HasValue)
            {
                ref readonly var stroke = ref Nullable.GetValueRefOrDefaultRef(in _stroke);
                var isSolid = stroke.Dashes.IsEmpty && stroke.DashOffset == 0;
                sum += hash.Get(5, stroke.Width) + hash.Get(6, stroke.MiterLimit) + hash.Get(7, isSolid ? (uint)stroke.Join | ((uint)stroke.Cap << 8) : (uint)stroke.GetHashCode());
            }
            return sum;
        }
    }

    /// <summary>What makes the tiles of a shape that is not a path.</summary>
    internal readonly struct ShapeKey : ITileKey<ShapeKey>
    {
        private readonly PictureCommandKind _kind;
        private readonly Numbers _numbers;
        private readonly PathKey _key;

        public ShapeKey(in PictureContent content, in PictureCommand command, in PathKey key)
        {
            _kind = command.Kind;
            var count = command.Kind switch
            {
                PictureCommandKind.RoundedRect => 12,
                PictureCommandKind.UniformRoundedRect => 6,
                _ => 4,
            };
            content.Numbers.Slice(command.Shape, count).CopyTo(_numbers);
            _key = key;
        }

        public bool HasSameTiles(in ShapeKey other)
            => _kind == other._kind && _key.HasSameTiles(other._key) && ((ReadOnlySpan<double>)_numbers).SequenceEqual(other._numbers);

        public ulong GetHash(in TileHash hash)
        {
            var sum = _key.GetSum(hash);
            for (var i = 0; i < 12; i++) // Also the radii, or all rectangles in one place would have the same hash code
            {
                sum += hash.Get(8 + i, _numbers[i]);
            }
            return TileHash.Finish(sum + (uint)_kind);
        }
    }

    [InlineArray(12)]
    private struct Numbers
    {
        private double _first;
    }
}
