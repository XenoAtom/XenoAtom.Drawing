// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>The tiles of a shape of a <see cref="TileBatch"/>.</summary>
internal readonly ref struct TileBatchResult
{
    public ReadOnlySpan<PathTile> Tiles { get; init; }

    public ReadOnlySpan<TileSpan> Spans { get; init; }

    public ReadOnlySpan<TileEdge> Edges { get; init; }

    /// <summary>The number that <see cref="PathTile.FirstEdge"/> has for the first one of <see cref="Edges"/>.</summary>
    public int FirstEdge { get; init; }

    /// <summary>The pixel in the upper left corner of the first column and row of tiles.</summary>
    public Point32 Origin { get; init; }

    /// <summary>The <see cref="TileBatch.Picture"/> of the shape.</summary>
    public int Picture { get; init; }

    /// <summary>Whether the shape was left out, because the batch has too many edges.</summary>
    public bool IsLeftOut { get; init; }

    /// <summary>Whether the shape has no tiles, because it alone has more lines than a <see cref="TileBuilder"/> takes.</summary>
    public bool HasTooManyLines { get; init; }

    /// <summary>Whether a stroke is solid in some places, because it has too many dashes there.</summary>
    public bool HasTooManyDashes { get; init; }
}

/// <summary>Makes the tiles of many shapes. If there is enough to do, the thread pool helps.</summary>
/// <remarks>
/// Use it again and again: <c>Add</c> all shapes, <see cref="Run"/>, read the results, and <see cref="Clear"/>. One thread at a time can do
/// that. It allocates nothing once its lists have their sizes, and the results do not depend on the threads.
/// </remarks>
internal sealed class TileBatch : SharedWork
{
    // The unit is the one of SharedWork.
    private const int CostPerChunk = 1000;

    /// <summary>More threads than these wait for the memory, and for each other.</summary>
    public const int MostHelpers = 7;

    private readonly int _maxEdgesPerTile;
    private readonly bool _hasSharedGrid;
    private Worker[] _workers = [];
    private UnsafeList<Job> _jobs = new();
    private UnsafeList<Shape> _shapes = new();
    private UnsafeList<Part> _parts = new();

    // The jobs come in chunks of about the same cost. Here is the first job of each.
    private UnsafeList<int> _chunks = new();
    private long _cost;
    private long _costOfChunk;
    private long _maxEdges;
    private long _firstEdge;
    private long _edgeCount;
    private bool _hasPictures;
    private long _listSize;

    /// <summary>Creates a batch.</summary>
    /// <param name="maxEdgesPerTile">A tile with more edges gets the coverage of its pixels in place of them.</param>
    public TileBatch(int maxEdgesPerTile = TileBuilder.MaxEdgesPerTile) : this(maxEdgesPerTile, Math.Min(Environment.ProcessorCount - 1, MostHelpers), DefaultCostPerHelper)
    {
    }

    /// <summary>Creates a batch with a number of threads.</summary>
    /// <param name="maxEdgesPerTile">A tile with more edges gets the coverage of its pixels in place of them.</param>
    /// <param name="helperCount">How many threads can help the one that calls <see cref="Run"/>.</param>
    /// <param name="costPerHelper">How much work there must be for each of them.</param>
    /// <param name="hasSharedGrid">Whether the tiles of all shapes lie on one grid, as <see cref="PathTiler"/> says.</param>
    public TileBatch(int maxEdgesPerTile, int helperCount, int costPerHelper, bool hasSharedGrid = false) : base(helperCount, costPerHelper)
    {
        _maxEdgesPerTile = maxEdgesPerTile;
        _hasSharedGrid = hasSharedGrid;
        AddWorkers(1);
    }

    /// <summary>
    /// Creates another batch that does the same, but has no memory yet. The lists of this one cannot become smaller: a thread that is late can still
    /// have them.
    /// </summary>
    public TileBatch CreateAnother() => new(_maxEdgesPerTile, MaxHelpers, CostPerHelper, _hasSharedGrid);

    /// <summary>Gets the number of shapes.</summary>
    public int Count => _jobs.Count;

    internal int WorkerCount => _workers.Length;

    /// <summary>Gets whether one of the shapes has <see cref="TileBatchResult.HasTooManyLines"/>, after <see cref="Run"/>.</summary>
    public bool HasTooManyLines { get; private set; }

    /// <summary>Gets whether one of the shapes has <see cref="TileBatchResult.HasTooManyDashes"/>, after <see cref="Run"/>.</summary>
    public bool HasTooManyDashes { get; private set; }

    /// <summary>Adds the inside of a path, or its stroke.</summary>
    /// <param name="path">The path. If it is one of a recorder, this must not change before the end of <see cref="Run"/>.</param>
    /// <param name="fillRule">What is inside, if there is no stroke.</param>
    /// <param name="stroke">How to draw its outline, or null to fill it.</param>
    /// <param name="matrix">Moves the points of the path to pixels.</param>
    /// <param name="view">The pixels that somebody sees.</param>
    /// <returns>The index of its result.</returns>
    public int Add(in PicturePath path, FillRule fillRule, in Stroke? stroke, in Matrix3x2F64 matrix, Rect32 view)
    {
        ref var job = ref AddJob(matrix, view, path.Points.Length, stroke.HasValue);
        job.Path = path;
        job.FillRule = fillRule;
        job.Stroke = stroke;
        return _jobs.Count - 1;
    }

    /// <summary>Adds a shape of a picture that is not a path.</summary>
    /// <param name="content">The picture. Nobody reads it any more after this call.</param>
    /// <param name="command">The command that draws the shape.</param>
    /// <param name="matrix">Moves the shape to pixels.</param>
    /// <param name="view">The pixels that somebody sees.</param>
    /// <returns>The index of its result.</returns>
    public int Add(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, Rect32 view)
    {
        var isLine = command.Kind == PictureCommandKind.Line;
        _shapes.Add(new()
        {
            Kind = command.Kind,
            Line = isLine ? content.GetLine(command.Shape) : default,
            Rect = isLine ? default : content.GetRoundedRect(command.Kind, command.Shape),
        });
        ref var job = ref AddJob(matrix, view, 8, command.Stroke != 0);
        job.Shape = _shapes.Count - 1;
        if (command.Stroke != 0)
        {
            job.Stroke = content.GetStroke(command.Stroke);
        }
        return _jobs.Count - 1;
    }

    /// <summary>Adds what the paths of a clip cover together.</summary>
    /// <param name="content">The picture. If the paths are those of a recorder, this must not change before the end of <see cref="Run"/>.</param>
    /// <param name="clip">The clip, whose shape is <see cref="PictureCommandKind.Paths"/>. All tiles that have edges have its rule.</param>
    /// <param name="matrix">Moves the picture to pixels.</param>
    /// <param name="view">The pixels that somebody sees.</param>
    /// <returns>The index of its result.</returns>
    public int Add(in PictureContent content, in PictureClip clip, in Matrix3x2F64 matrix, Rect32 view)
    {
        var (first, count, pointCount, bounds) = (_parts.Count, content.GetPathCount(clip), 0, default(RectF64));
        for (var i = 0; i < count; i++)
        {
            if ((i & (FrameCancellation.Interval - 1)) == 0)
            {
                Cancellation?.Check();
            }
            var (path, fillRule, transform) = content.GetPath(clip.Shape, i);
            var toPixels = transform * matrix;
            var pathBounds = toPixels.TransformBounds(path.Bounds);
            if (pathBounds.IsFinite)
            {
                _parts.Add(new() { Path = path, FillRule = fillRule, Matrix = toPixels, Bounds = pathBounds });
                bounds = RectF64.Union(bounds, pathBounds);
                pointCount += path.Points.Length;
            }
        }
        ref var job = ref AddJob(matrix, Rect32.Intersect(view, bounds.RoundOut()), pointCount, hasStroke: false);
        (job.HasParts, job.FirstPart, job.PartCount, job.FillRule) = (true, first, _parts.Count - first, clip.FillRule);
        return _jobs.Count - 1;
    }

    /// <summary>Adds the outline of a glyph.</summary>
    /// <param name="source">What gives the outline.</param>
    /// <param name="glyph">The number of the glyph.</param>
    /// <param name="matrix">Moves the outline to pixels.</param>
    /// <param name="view">The pixels that get tiles.</param>
    /// <param name="isFitted">Whether <see cref="GlyphFit"/> changes the outline. The matrix has the size of the font, and turns nothing.</param>
    /// <returns>The index of its result.</returns>
    public int Add(GlyphSource source, uint glyph, in Matrix3x2F64 matrix, Rect32 view, bool isFitted = false)
    {
        ref var job = ref AddJob(matrix, view, 40, hasStroke: false);
        (job.Glyphs, job.Glyph, job.IsFitted) = (source, glyph, isFitted);
        return _jobs.Count - 1;
    }

    /// <summary>Adds a shape of a picture whose edges are sharp.</summary>
    /// <param name="content">The picture. Its copied paths must stay until <see cref="Clear"/>.</param>
    /// <param name="command">The command that draws the shape. It can also be a path or an image.</param>
    /// <param name="matrix">Moves the shape to pixels of the target.</param>
    /// <param name="view">The pixels that get tiles, without the ones outside of <see cref="SharpEdges.GetPixels"/>.</param>
    /// <param name="dashView">The visible part of a dashed stroke on the whole target.</param>
    /// <returns>The index of its result.</returns>
    public int AddSharp(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, Rect32 view, Rect32 dashView)
    {
        Stroke? stroke = command.Stroke == 0 ? null : content.GetStroke(command.Stroke);
        var index = command.Kind.IsPath()
            ? Add(content.GetPath(command.Kind, command.Shape), command.FillRule, stroke, matrix, view)
            : Add(content, command, matrix, view);
        MakeSharp(index);
        // Widening a pen can change dash lengths. The bound for a smooth stroke does not apply.
        if (stroke is { Dashes.IsEmpty: false })
        {
            _jobs.UnsafeGetRefAt(index).DashView = dashView;
        }
        return index;
    }

    /// <summary>Gives sharp edges to a shape, or to several of them that are a clip.</summary>
    /// <param name="index">What <c>Add</c> returned.</param>
    public void MakeSharp(int index) => _jobs.UnsafeGetRefAt(index).IsSharp = true;

    /// <summary>Sets the view for counting dashes if a contour can reach the limit. The grid of tiles stays in place.</summary>
    public bool TrySetDashView(int index, Rect32 visible)
    {
        ref var job = ref _jobs.UnsafeGetRefAt(index);
        double length;
        if (job.Path.IsNone)
        {
            ref readonly var shape = ref _shapes.UnsafeGetRefAt(job.Shape);
            var bounds = shape.Kind == PictureCommandKind.Line ? RectF64.FromPoints(shape.Line.From, shape.Line.To) : shape.Rect.Rect;
            length = 2 * (bounds.Width + bounds.Height);
        }
        else
        {
            length = job.Path.MaxContourLength;
        }
        if (!DashWalker.MayReachLimit(job.Stroke.GetValueOrDefault(), length, job.Matrix, Cancellation?.CheckPath))
        {
            return false;
        }
        SetDashView(ref job, visible);
        return true;
    }

    // Intersect with the bounds that the recorder gave the stroke. When a layer grows, the extra
    // room that the tiler gives a miter or a curve must not change the count.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void SetDashView(ref Job job, Rect32 visible)
    {
        var stroke = job.Stroke.GetValueOrDefault();
        RectF64 bounds;
        if (job.Path.IsNone)
        {
            ref readonly var shape = ref _shapes.UnsafeGetRefAt(job.Shape);
            bounds = shape.Kind == PictureCommandKind.Line
                ? RectF64.FromPoints(shape.Line.From, shape.Line.To).Inflate(stroke.GetReach(hasCorners: false))
                : shape.Rect.Rect.Inflate(stroke.GetShapeReach());
        }
        else
        {
            bounds = job.Path.Bounds.Inflate(stroke.GetReach(hasCorners: true));
        }
        job.DashView = Rect32.Intersect(visible, job.Matrix.TransformBounds(bounds).RoundOut());
        if (job.DashView.IsEmpty)
        {
            job.View = default;
        }
    }

    /// <summary>
    /// Gets or sets the number of the picture with a limit that has the next shapes, or 0 if they are in none. All shapes of these pictures leave a part of the edges
    /// for the others: see <see cref="PictureReserve.GetMaxOf"/>.
    /// </summary>
    public int Picture { get; set; }

    /// <summary>Says that the current <see cref="Picture"/> needs a shape too that another one has added. Then it belongs to the one that can have more edges.</summary>
    /// <param name="index">What <c>Add</c> returned.</param>
    public void Share(int index)
    {
        ref var job = ref _jobs.UnsafeGetRefAt(index);
        job.Picture = job.Picture == 0 || Picture == 0 ? (byte)0 : (byte)Math.Max(job.Picture, Math.Min(Picture, byte.MaxValue));
    }

    // The caller writes the rest into the job in its place. A copy of so many small parts waits for all of them.
    private ref Job AddJob(in Matrix3x2F64 matrix, Rect32 view, int pointCount, bool hasStroke)
    {
        if (_chunks.Count == 0 || _costOfChunk >= CostPerChunk)
        {
            _chunks.Add(_jobs.Count);
            _costOfChunk = 0;
        }

        // A stroke has two sides with curves of their own. Each border of a tile that an outline crosses gives another edge.
        var cost = 20 + (hasStroke ? 8L : 2) * pointCount + ((long)view.Width + view.Height) / 8;
        _cost += cost;
        _costOfChunk += cost;
        var index = _jobs.Count;
        _jobs.UnsafeSetCount(index + 1);
        ref var job = ref _jobs.UnsafeGetRefAt(index);
        job = default;
        job.Matrix = matrix;
        job.View = view;
        if (Picture != 0)
        {
            (job.Picture, _hasPictures) = ((byte)Math.Min(Picture, byte.MaxValue), true);
        }
        return ref job;
    }

    /// <summary>Makes the tiles of all shapes, and returns when they are done.</summary>
    /// <param name="maxEdges">How many edges there can be, and with a shared grid how many edges and spans together. The shapes after them are left out.</param>
    /// <param name="edgeCount">How many of them there already are.</param>
    public void Run(long maxEdges = long.MaxValue, long edgeCount = 0)
    {
        if (_jobs.Count == 0)
        {
            return;
        }
        (_maxEdges, _firstEdge, _edgeCount) = (maxEdges, edgeCount, edgeCount);
        (HasTooManyLines, HasTooManyDashes) = (false, false);
        var helperCount = GetHelperCount(_chunks.Count, _cost);
        AddWorkers(helperCount + 1);
        try
        {
            DoAll(_chunks.Count, helperCount);
            if (_edgeCount >= (_hasPictures ? PictureReserve.GetMaxOf(maxEdges, 1) : maxEdges))
            {
                _workers[0].ApplyLimit();
            }
        }
        catch
        {
            Clear();
            // A path may have stopped with occupied tiles. A late helper still needs its worker number.
            for (var i = 0; i < _workers.Length; i++)
            {
                _workers[i] = new(this, i, _maxEdgesPerTile, _hasSharedGrid);
            }
            throw;
        }
    }

    private void AddWorkers(int count)
    {
        while (_workers.Length < count)
        {
            ObjectArray.Add(ref _workers, new(this, _workers.Length, _maxEdgesPerTile, _hasSharedGrid));
        }
    }

    protected override void Work(int chunk, int worker)
    {
        _workers[worker].SetCancellation(Cancellation);
        var jobs = _jobs.AsSpan();
        foreach (ref var job in jobs[_chunks[chunk]..(chunk + 1 < _chunks.Count ? _chunks[chunk + 1] : jobs.Length)])
        {
            _workers[worker].Run(ref job);
        }
    }

    /// <summary>Gets the tiles of a shape after <see cref="Run"/>.</summary>
    /// <param name="index">What <c>Add</c> returned.</param>
    /// <returns>The tiles, until the next call of <see cref="Clear"/>.</returns>
    public TileBatchResult GetResult(int index)
    {
        ref readonly var job = ref _jobs.UnsafeGetRefAt(index);
        if (job.IsLeftOut)
        {
            return new() { IsLeftOut = true, Picture = job.Picture };
        }
        var tiles = _workers[job.Worker].Tiles;
        return new()
        {
            Tiles = tiles.Tiles.AsSpan().Slice(job.FirstTile, job.TileCount),
            Spans = tiles.Spans.AsSpan().Slice(job.FirstSpan, job.SpanCount),
            Edges = tiles.Edges.AsSpan().Slice(job.FirstEdge, job.EdgeCount),
            FirstEdge = job.FirstEdge,
            Origin = job.Origin,
            HasTooManyLines = job.HasTooManyLines,
            HasTooManyDashes = job.HasTooManyDashes,
            Picture = job.Picture,
        };
    }

    /// <summary>Gets how much of some pixels a shape covers, before <see cref="Run"/>. Its tiles are made for this alone.</summary>
    /// <param name="index">What <c>Add</c> returned.</param>
    /// <param name="pixels">The pixels, in place of the view of the shape.</param>
    /// <returns>Whether the shape covers all cells of these pixels, or none. It is null for a part of them, and if there are too many tiles or edges.</returns>
    public bool? GetCover(int index, Rect32 pixels)
    {
        var job = _jobs[index];
        job.View = pixels;
        _workers[0].SetCancellation(Cancellation);
        try
        {
            return _workers[0].GetCover(job);
        }
        catch
        {
            _workers[0] = new(this, 0, _maxEdgesPerTile, _hasSharedGrid);
            throw;
        }
    }

    /// <summary>Forgets all shapes and their tiles.</summary>
    public void Clear()
    {
        var size = (long)Unsafe.SizeOf<Job>() * _jobs.Count + (long)Unsafe.SizeOf<Shape>() * _shapes.Count + (long)Unsafe.SizeOf<Part>() * _parts.Count;
        foreach (var worker in _workers)
        {
            size += worker.Tiles.ListSize + worker.TakeListSize();
            worker.Tiles.Clear();
        }
        _listSize = Math.Max(_listSize, size);
        _jobs.Clear();
        _shapes.Clear();
        _parts.Clear();
        _chunks.Clear();
        (_cost, _hasPictures) = (0, false);
        (HasTooManyLines, HasTooManyDashes) = (false, false);
    }

    /// <summary>Gets about how many bytes the lists have needed since the last call, up to the last <see cref="Clear"/>.</summary>
    public long TakeListSize()
    {
        var size = _listSize;
        _listSize = 0;
        return size;
    }

    /// <summary>What to do, and where the result is.</summary>
    private struct Job
    {
        /// <summary>The path, or none for a glyph, a <see cref="TileBatch.Shape"/>, or several paths.</summary>
        public PicturePath Path;

        /// <summary>What has the glyph, or null for a path or a shape.</summary>
        public GlyphSource? Glyphs;

        public uint Glyph;
        public bool IsFitted;
        public bool IsSharp;
        public bool HasParts;
        public byte Picture;
        public int Shape;

        /// <summary>The first path and the number that can be seen. Even a clip with no visible path has <see cref="HasParts"/>.</summary>
        public int FirstPart;
        public int PartCount;

        public FillRule FillRule;
        public Stroke? Stroke;
        public Matrix3x2F64 Matrix;
        public Rect32 View;
        public Rect32 DashView;

        public int Worker;
        public int FirstTile;
        public int TileCount;
        public int FirstSpan;
        public int SpanCount;
        public int FirstEdge;
        public int EdgeCount;

        public Point32 Origin;
        public bool IsLeftOut;
        public bool HasTooManyLines;
        public bool HasTooManyDashes;
    }

    private struct Shape
    {
        public PictureCommandKind Kind;
        public (PointF64 From, PointF64 To) Line;
        public RoundedRectF64 Rect;
    }

    /// <summary>One of several paths that are one shape.</summary>
    private struct Part
    {
        public PicturePath Path;
        public FillRule FillRule;
        public Matrix3x2F64 Matrix;
        public RectF64 Bounds;
    }

    /// <summary>What a thread needs for itself.</summary>
    private sealed class Worker(TileBatch batch, int index, int maxEdgesPerTile, bool hasSharedGrid)
    {
        private readonly PathTiler _tiler = new(maxEdgesPerTile, hasSharedGrid);
        private readonly PathBuilder _path = new();
        private readonly PathBuilder _fittedPath = new();
        private readonly TileJoiner _joiner = new();

        public readonly TileList Tiles = new();

        public void SetCancellation(FrameCancellation? cancellation) => _tiler.Cancellation = cancellation;

        /// <inheritdoc cref="TileBuilder.TakeListSize" />
        public long TakeListSize() => _tiler.TakeListSize() + _joiner.TakeListSize();

        // A later chunk may have used the last edges first. Now only the calling thread works.
        public void ApplyLimit()
        {
            SetCancellation(batch.Cancellation);
            batch._edgeCount = batch._firstEdge;
            (batch.HasTooManyLines, batch.HasTooManyDashes) = (false, false);
            foreach (ref var job in batch._jobs.AsSpan())
            {
                var maxEdges = PictureReserve.GetMaxOf(batch._maxEdges, job.Picture);
                if (batch._edgeCount >= maxEdges)
                {
                    job.IsLeftOut = true;
                    continue;
                }
                if (job.IsLeftOut)
                {
                    Run(ref job);
                }
                else
                {
                    batch._edgeCount += GetCost(job);
                    batch.HasTooManyLines |= job.HasTooManyLines;
                    batch.HasTooManyDashes |= job.HasTooManyDashes;
                }
                batch._edgeCount = job.Picture == 0 ? batch._edgeCount : Math.Min(batch._edgeCount, maxEdges); // A long path can have more than there was
            }
        }

        /// <summary>Makes the tiles of a shape, if there may be more edges.</summary>
        public void Run(ref Job job)
        {
            job.Worker = index;
            job.IsLeftOut = Volatile.Read(ref batch._edgeCount) >= batch._maxEdges;
            if (job.IsLeftOut)
            {
                return;
            }

            (job.FirstTile, job.FirstSpan, job.FirstEdge) = (Tiles.Tiles.Count, Tiles.Spans.Count, Tiles.Edges.Count);
            if (!MakeTiles(job, out job.Origin))
            {
                (job.HasTooManyLines, batch.HasTooManyLines) = (true, true); // All threads only set it
                return;
            }
            (job.TileCount, job.SpanCount, job.EdgeCount) = (Tiles.Tiles.Count - job.FirstTile, Tiles.Spans.Count - job.FirstSpan, Tiles.Edges.Count - job.FirstEdge);
            Interlocked.Add(ref batch._edgeCount, GetCost(job));
            if (job.Stroke.HasValue && _tiler.HasTooManyDashes)
            {
                (job.HasTooManyDashes, batch.HasTooManyDashes) = (true, true);
            }
        }

        // A path far around the view has no edge in it, but a span in each row, and a span has as many bytes as an edge. Without a shared grid, the
        // limit is the size of the buffer that the GPU reads the edges from.
        private int GetCost(in Job job) => hasSharedGrid ? job.EdgeCount + job.SpanCount : job.EdgeCount;

        public bool? GetCover(in Job job)
        {
            var (tileCount, spanCount, edgeCount) = (Tiles.Tiles.Count, Tiles.Spans.Count, Tiles.Edges.Count);
            bool? isCovered = null;
            if (MakeTiles(job, out _) && Tiles.Tiles.Count == tileCount)
            {
                var covered = 0L;
                foreach (var span in Tiles.Spans.AsSpan()[spanCount..])
                {
                    covered += span.Width;
                }
                var cells = CellFrame.GetCellIndices(job.View);
                isCovered = covered == 0 ? false : covered == (long)cells.Width * cells.Height ? true : null;
            }
            Tiles.Tiles.UnsafeSetCount(tileCount);
            Tiles.Spans.UnsafeSetCount(spanCount);
            Tiles.Edges.UnsafeSetCount(edgeCount);
            return isCovered;
        }

        // Returns false if the shape has more lines than a TileBuilder takes.
        private bool MakeTiles(in Job job, out Point32 origin)
        {
            if (job.HasParts)
            {
                return MakeTilesOfParts(job, out origin);
            }
            if (job.IsSharp)
            {
                if (!job.Path.IsNone)
                {
                    return _tiler.TryAddSharp(job.Path.Verbs, job.Path.Points, job.FillRule, job.Stroke, job.Matrix, job.View, Tiles, out origin, job.DashView);
                }
                MakePath(job);
                return _tiler.TryAddSharp(_path.Verbs, _path.Points, FillRule.NonZero, job.Stroke, job.Matrix, job.View, Tiles, out origin, job.DashView);
            }
            if (!job.Path.IsNone)
            {
                ref readonly var path = ref job.Path;
                if (job.Stroke.HasValue)
                {
                    return _tiler.TryAdd(path.Verbs, path.Points, path.Bounds, job.Stroke.GetValueOrDefault(), job.Matrix, job.View, Tiles, out origin, job.DashView);
                }
                return path.Object is { } single
                    ? _tiler.TryAdd(single, job.FillRule, job.Matrix, job.View, Tiles, out origin)
                    : _tiler.TryAdd(path.Verbs, path.Points, path.Bounds, isConvex: false, job.FillRule, job.Matrix, job.View, Tiles, out origin);
            }

            if (job.Glyphs is { } glyphs)
            {
                _path.Clear();
                if (!glyphs.TryGetOutline(job.Glyph, _path))
                {
                    origin = default;
                    return true;
                }
                var isFitted = job.IsFitted && new GlyphFit(glyphs, job.Matrix.M22).TryFit(_path, _fittedPath);
                return _tiler.TryAddGlyph(isFitted ? _fittedPath : _path, job.Matrix, job.View, Tiles, out origin);
            }

            var bounds = MakePath(job);
            return job.Stroke.HasValue
                ? _tiler.TryAdd(_path.Verbs, _path.Points, bounds, job.Stroke.GetValueOrDefault(), job.Matrix, job.View, Tiles, out origin, job.DashView)
                : _tiler.TryAdd(_path.Verbs, _path.Points, bounds, isConvex: true, FillRule.NonZero, job.Matrix, job.View, Tiles, out origin);
        }

        // Makes the path of a shape that is none, and returns a rectangle around it.
        private RectF64 MakePath(in Job job)
        {
            _path.Clear();
            ref readonly var shape = ref batch._shapes.UnsafeGetRefAt(job.Shape);
            var bounds = shape.Rect.Rect;
            switch (shape.Kind)
            {
                case PictureCommandKind.Line:
                    _path.MoveTo(shape.Line.From).LineTo(shape.Line.To);
                    bounds = RectF64.FromPoints(shape.Line.From, shape.Line.To);
                    break;
                case PictureCommandKind.Rect:
                    _path.AddRect(bounds);
                    break;
                case PictureCommandKind.Ellipse:
                    _path.AddEllipse(bounds);
                    break;
                default:
                    _path.AddRoundedRect(shape.Rect);
                    break;
            }
            return bounds;
        }

        private bool MakeTilesOfParts(in Job job, out Point32 origin)
        {
            origin = default;
            _joiner.Begin();
            var parts = batch._parts.AsSpan().Slice(job.FirstPart, job.PartCount);
            for (var i = 0; i < parts.Length; i++)
            {
                if ((i & 255) == 0)
                {
                    batch.Cancellation?.Check();
                }
                ref readonly var part = ref parts[i];
                var isAdded = _tiler.TryAddPart(part.Path, part.FillRule, part.Matrix, part.Bounds, job.View, job.IsSharp, _joiner.Parts, out origin);
                if (!isAdded || !_joiner.TryEndShape(part.FillRule))
                {
                    return false;
                }
            }
            _joiner.Join(job.FillRule, Tiles, batch.Cancellation);
            return true;
        }
    }
}
