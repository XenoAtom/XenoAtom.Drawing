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

    // The jobs come in chunks of about the same cost. Here is the first job of each.
    private UnsafeList<int> _chunks = new();
    private long _cost;
    private long _costOfChunk;
    private long _maxEdges;
    private long _edgeCount;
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
        if (!DashWalker.MayReachLimit(job.Stroke.GetValueOrDefault(), length, job.Matrix))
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
        return ref job;
    }

    /// <summary>Makes the tiles of all shapes, and returns when they are done.</summary>
    /// <param name="maxEdges">How many edges there can be, and with a shared grid how many edges and spans together. The shapes after them are left out.</param>
    public void Run(long maxEdges = long.MaxValue)
    {
        if (_jobs.Count == 0)
        {
            return;
        }
        _maxEdges = maxEdges;
        _edgeCount = 0;
        (HasTooManyLines, HasTooManyDashes) = (false, false);
        var helperCount = GetHelperCount(_chunks.Count, _cost);
        AddWorkers(helperCount + 1);
        try
        {
            DoAll(_chunks.Count, helperCount);
            if (_edgeCount >= maxEdges)
            {
                _workers[0].ApplyLimit();
            }
        }
        catch
        {
            Clear();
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
            return new() { IsLeftOut = true };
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
        return _workers[0].GetCover(job); // The one of the calling thread
    }

    /// <summary>Forgets all shapes and their tiles.</summary>
    public void Clear()
    {
        var size = (long)Unsafe.SizeOf<Job>() * _jobs.Count + (long)Unsafe.SizeOf<Shape>() * _shapes.Count;
        foreach (var worker in _workers)
        {
            size += worker.Tiles.ListSize + worker.TakeListSize();
            worker.Tiles.Clear();
        }
        _listSize = Math.Max(_listSize, size);
        _jobs.Clear();
        _shapes.Clear();
        _chunks.Clear();
        _cost = 0;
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
        /// <summary>The path, or none for a glyph or a <see cref="TileBatch.Shape"/>.</summary>
        public PicturePath Path;

        /// <summary>What has the glyph, or null for a path or a shape.</summary>
        public GlyphSource? Glyphs;

        public uint Glyph;
        public bool IsFitted;
        public int Shape;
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

    /// <summary>What a thread needs for itself.</summary>
    private sealed class Worker(TileBatch batch, int index, int maxEdgesPerTile, bool hasSharedGrid)
    {
        private readonly PathTiler _tiler = new(maxEdgesPerTile, hasSharedGrid);
        private readonly PathBuilder _path = new();
        private readonly PathBuilder _fittedPath = new();

        public readonly TileList Tiles = new();

        /// <inheritdoc cref="TileBuilder.TakeListSize" />
        public long TakeListSize() => _tiler.TakeListSize();

        // A later chunk may have used the last edges first. Now only the calling thread works.
        public void ApplyLimit()
        {
            batch._edgeCount = 0;
            (batch.HasTooManyLines, batch.HasTooManyDashes) = (false, false);
            foreach (ref var job in batch._jobs.AsSpan())
            {
                if (batch._edgeCount >= batch._maxEdges)
                {
                    job.IsLeftOut = true;
                }
                else if (job.IsLeftOut)
                {
                    Run(ref job);
                }
                else
                {
                    batch._edgeCount += GetCost(job);
                    batch.HasTooManyLines |= job.HasTooManyLines;
                    batch.HasTooManyDashes |= job.HasTooManyDashes;
                }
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

            _path.Clear();
            if (job.Glyphs is { } glyphs)
            {
                if (!glyphs.TryGetOutline(job.Glyph, _path))
                {
                    origin = default;
                    return true;
                }
                var isFitted = job.IsFitted && new GlyphFit(glyphs, job.Matrix.M22).TryFit(_path, _fittedPath);
                return _tiler.TryAddGlyph(isFitted ? _fittedPath : _path, job.Matrix, job.View, Tiles, out origin);
            }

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
            return job.Stroke.HasValue
                ? _tiler.TryAdd(_path.Verbs, _path.Points, bounds, job.Stroke.GetValueOrDefault(), job.Matrix, job.View, Tiles, out origin, job.DashView)
                : _tiler.TryAdd(_path.Verbs, _path.Points, bounds, isConvex: true, FillRule.NonZero, job.Matrix, job.View, Tiles, out origin);
        }
    }
}
