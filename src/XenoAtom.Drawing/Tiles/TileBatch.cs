// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using XenoAtom.Collections;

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
}

/// <summary>Makes the tiles of many shapes. If there is enough to do, the thread pool helps.</summary>
/// <remarks>
/// <para>
/// Use it again and again: <c>Add</c> all shapes, <see cref="Run"/>, read the results, and <see cref="Clear"/>. One thread at a time can do
/// that. It allocates nothing once its lists have their sizes, and the results do not depend on the threads.
/// </para>
/// <para>
/// The thread that calls <see cref="Run"/> works too, so a busy thread pool makes it slower, but does not stop it.
/// </para>
/// </remarks>
internal sealed class TileBatch
{
    // The unit of the costs is about 10 ns.
    private const int CostPerChunk = 1000;

    /// <summary>The work for which it is worth to wake up a thread: about 50 µs.</summary>
    public const int DefaultCostPerHelper = 5000;

    // More threads wait for the memory, and for each other.
    private const int MaxHelpers = 7;

    private readonly Worker[] _workers;
    private readonly int _maxEdgesPerTile;
    private readonly int _costPerHelper;
    private readonly bool _hasSharedGrid;
    private UnsafeList<Job> _jobs = new();
    private UnsafeList<Shape> _shapes = new();

    // The jobs come in chunks of about the same cost. Here is the first job of each.
    private UnsafeList<int> _chunks = new();
    private long _cost;
    private long _costOfChunk;
    private long _maxEdges;
    private long _edgeCount;
    private Rect32? _keptPixels;
    private Exception? _exception;

    // The chunks that nobody has taken yet. Below 0, there is nothing to do, and no other field is safe to read.
    private int _waitingChunks;
    private int _finishedChunks;

    /// <summary>Creates a batch.</summary>
    /// <param name="maxEdgesPerTile">A tile with more edges gets the coverage of its pixels in place of them.</param>
    public TileBatch(int maxEdgesPerTile = TileBuilder.MaxEdgesPerTile) : this(maxEdgesPerTile, Math.Min(Environment.ProcessorCount - 1, MaxHelpers), DefaultCostPerHelper)
    {
    }

    /// <summary>Creates a batch with a number of threads.</summary>
    /// <param name="maxEdgesPerTile">A tile with more edges gets the coverage of its pixels in place of them.</param>
    /// <param name="helperCount">How many threads can help the one that calls <see cref="Run"/>.</param>
    /// <param name="costPerHelper">How much work there must be for each of them.</param>
    /// <param name="hasSharedGrid">Whether the tiles of all shapes lie on one grid, as <see cref="PathTiler"/> says.</param>
    public TileBatch(int maxEdgesPerTile, int helperCount, int costPerHelper, bool hasSharedGrid = false)
    {
        _workers = new Worker[helperCount + 1];
        for (var i = 0; i < _workers.Length; i++)
        {
            _workers[i] = new(this, i, maxEdgesPerTile, hasSharedGrid);
        }
        (_maxEdgesPerTile, _costPerHelper, _hasSharedGrid) = (maxEdgesPerTile, costPerHelper, hasSharedGrid);
    }

    /// <summary>
    /// Creates another batch that does the same, but has no memory yet. The lists of this one cannot become smaller: a thread that is late can still
    /// have them.
    /// </summary>
    public TileBatch CreateAnother() => new(_maxEdgesPerTile, _workers.Length - 1, _costPerHelper, _hasSharedGrid);

    /// <summary>Gets the number of shapes.</summary>
    public int Count => _jobs.Count;

    /// <summary>Adds the inside of a path, or its stroke.</summary>
    /// <param name="path">The path.</param>
    /// <param name="fillRule">What is inside, if there is no stroke.</param>
    /// <param name="stroke">How to draw its outline, or null to fill it.</param>
    /// <param name="matrix">Moves the points of the path to pixels.</param>
    /// <param name="view">The pixels that somebody sees.</param>
    /// <returns>The index of its result.</returns>
    public int Add(GeometryPath path, FillRule fillRule, in Stroke? stroke, in Matrix3x2F64 matrix, Rect32 view)
        => Add(new() { Path = path, FillRule = fillRule, Stroke = stroke, Matrix = matrix, View = view }, path.Points.Length);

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
        return Add(new() { Shape = _shapes.Count - 1, Stroke = command.Stroke == 0 ? null : content.GetStroke(command.Stroke), Matrix = matrix, View = view }, 8);
    }

    /// <summary>Adds the outline of a glyph.</summary>
    /// <param name="source">What gives the outline.</param>
    /// <param name="glyph">The number of the glyph.</param>
    /// <param name="matrix">Moves the outline to pixels.</param>
    /// <param name="view">The pixels that get tiles.</param>
    /// <param name="isFitted">Whether <see cref="GlyphFit"/> changes the outline. The matrix has the size of the font, and turns nothing.</param>
    /// <returns>The index of its result.</returns>
    public int Add(GlyphSource source, uint glyph, in Matrix3x2F64 matrix, Rect32 view, bool isFitted = false)
        => Add(new() { Glyphs = source, Glyph = glyph, IsFitted = isFitted, Matrix = matrix, View = view }, 40);

    private int Add(in Job job, int pointCount)
    {
        if (_chunks.Count == 0 || _costOfChunk >= CostPerChunk)
        {
            _chunks.Add(_jobs.Count);
            _costOfChunk = 0;
        }

        // A stroke has two sides with curves of their own. Each border of a tile that an outline crosses gives another edge.
        var cost = 20 + (job.Stroke.HasValue ? 8L : 2) * pointCount + ((long)job.View.Width + job.View.Height) / 8;
        _cost += cost;
        _costOfChunk += cost;
        _jobs.Add(job);
        return _jobs.Count - 1;
    }

    /// <summary>Makes the tiles of all shapes, and returns when they are done.</summary>
    /// <param name="maxEdges">How many edges there can be. The shapes after them are left out.</param>
    /// <param name="keptPixels">
    /// If this is not null, only the tiles that touch these pixels are kept. If the pixels are some columns of several rows, tiles beside them can
    /// stay too, and their edges count. All of them are the same ones as without it, up to the last bit, because the lines are cut and rounded for
    /// the whole view. All shapes must have one grid.
    /// </param>
    public void Run(long maxEdges = long.MaxValue, Rect32? keptPixels = null)
    {
        if (_jobs.Count == 0)
        {
            return;
        }
        _maxEdges = maxEdges;
        _keptPixels = keptPixels;
        _edgeCount = 0;
        _finishedChunks = 0;

        // From here on, the fields and the lists belong to who takes a chunk, also to a thread that is late from the last time.
        Volatile.Write(ref _waitingChunks, _chunks.Count);
        var helperCount = (int)Math.Min(Math.Min(_cost / _costPerHelper, _chunks.Count - 1), _workers.Length - 1);
        for (var i = 1; i <= helperCount; i++)
        {
            _workers[i].Start();
        }
        _workers[0].Work();

        // The helpers finish their last chunks, which are short.
        var wait = new SpinWait();
        while (Volatile.Read(ref _finishedChunks) < _chunks.Count)
        {
            wait.SpinOnce(sleep1Threshold: -1);
        }
        try
        {
            if (_exception is { } exception)
            {
                ExceptionDispatchInfo.Throw(exception);
            }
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
            FirstEdge = job.FirstEdgeOfTiles,
            Origin = job.Origin,
        };
    }

    /// <summary>Forgets all shapes and their tiles.</summary>
    public void Clear()
    {
        foreach (var worker in _workers)
        {
            worker.Tiles.Clear();
        }
        _jobs.Clear();
        _shapes.Clear();
        _chunks.Clear();
        _cost = 0;
        _exception = null;
    }

    /// <summary>What to do, and where the result is.</summary>
    private struct Job
    {
        /// <summary>The path, or null for a glyph or a <see cref="TileBatch.Shape"/>.</summary>
        public GeometryPath? Path;

        /// <summary>What has the glyph, or null for a path or a shape.</summary>
        public GlyphSource? Glyphs;

        public uint Glyph;
        public bool IsFitted;
        public int Shape;
        public FillRule FillRule;
        public Stroke? Stroke;
        public Matrix3x2F64 Matrix;
        public Rect32 View;

        public int Worker;
        public int FirstTile;
        public int TileCount;
        public int FirstSpan;
        public int SpanCount;
        public int FirstEdge;
        public int EdgeCount;

        /// <summary>The number that the tiles have for the first edge. It is another one if edges before it were not kept.</summary>
        public int FirstEdgeOfTiles;

        public Point32 Origin;
        public bool IsLeftOut;
    }

    private struct Shape
    {
        public PictureCommandKind Kind;
        public (PointF64 From, PointF64 To) Line;
        public RoundedRectF64 Rect;
    }

    /// <summary>What a thread needs for itself.</summary>
    private sealed class Worker(TileBatch batch, int index, int maxEdgesPerTile, bool hasSharedGrid) : IThreadPoolWorkItem
    {
        private readonly PathTiler _tiler = new(maxEdgesPerTile, hasSharedGrid);
        private readonly PathBuilder _path = new();
        private readonly PathBuilder _fittedPath = new();
        private int _isStarted;

        public readonly TileList Tiles = new();

        /// <summary>Asks the thread pool to work, unless it is still going to do so from the last time.</summary>
        public void Start()
        {
            if (Interlocked.Exchange(ref _isStarted, 1) == 0)
            {
                ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false);
            }
        }

        void IThreadPoolWorkItem.Execute()
        {
            Work();
            Volatile.Write(ref _isStarted, 0);
        }

        /// <summary>Takes chunks until none is left.</summary>
        public void Work()
        {
            while (Interlocked.Decrement(ref batch._waitingChunks) is var waiting and >= 0)
            {
                try
                {
                    var chunk = batch._chunks.Count - 1 - waiting;
                    var end = waiting == 0 ? batch._jobs.Count : batch._chunks[chunk + 1];
                    foreach (ref var job in batch._jobs.AsSpan()[batch._chunks[chunk]..end])
                    {
                        Run(ref job);
                    }
                }
                catch (Exception exception)
                {
                    // The thread that waits throws it.
                    batch._exception = exception;
                }
                Interlocked.Increment(ref batch._finishedChunks);
            }
        }

        // A later chunk may have used the last edges first. Now only the calling thread works.
        public void ApplyLimit()
        {
            batch._edgeCount = 0;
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
                    batch._edgeCount += job.EdgeCount;
                }
            }
        }

        private void Run(ref Job job)
        {
            job.Worker = index;
            job.IsLeftOut = Volatile.Read(ref batch._edgeCount) >= batch._maxEdges;
            if (job.IsLeftOut)
            {
                return;
            }

            (job.FirstTile, job.FirstSpan, job.FirstEdge) = (Tiles.Tiles.Count, Tiles.Spans.Count, Tiles.Edges.Count);
            job.FirstEdgeOfTiles = job.FirstEdge;
            if (MakeTiles(job, out job.Origin))
            {
                if (batch._keptPixels is { } pixels)
                {
                    Keep(pixels, ref job);
                }
                (job.TileCount, job.SpanCount, job.EdgeCount) = (Tiles.Tiles.Count - job.FirstTile, Tiles.Spans.Count - job.FirstSpan, Tiles.Edges.Count - job.FirstEdge);
                Interlocked.Add(ref batch._edgeCount, job.EdgeCount);
            }
        }

        // Removes tiles of a shape that do not touch some pixels, from its start and from its end. All tiles are in the order of their rows, and so are
        // their edges, so the rest stays in one piece. If the pixels are some columns of several rows, it can have tiles beside them.
        private void Keep(Rect32 pixels, ref Job job)
        {
            const int shift = 4, last = TileBuilder.TileSize - 1;
            var origin = job.Origin;
            long left = ((long)pixels.Left - origin.X) >> shift, right = ((long)pixels.Right - origin.X + last) >> shift;
            long top = ((long)pixels.Top - origin.Y) >> shift, bottom = ((long)pixels.Bottom - origin.Y + last) >> shift;

            var tiles = Tiles.Tiles.AsSpan()[job.FirstTile..];
            int first = 0, end = tiles.Length;
            while (first < end && (tiles[first].Row < top || (tiles[first].Row == top && tiles[first].Column < left)))
            {
                first++;
            }
            while (end > first && (tiles[end - 1].Row >= bottom || (tiles[end - 1].Row == bottom - 1 && tiles[end - 1].Column >= right)))
            {
                end--;
            }
            var edgeCount = Tiles.Edges.Count;
            var firstEdge = first < tiles.Length ? tiles[first].FirstEdge : edgeCount;
            var endEdge = end < tiles.Length ? tiles[end].FirstEdge : edgeCount;
            tiles[first..end].CopyTo(tiles);
            Tiles.Tiles.UnsafeSetCount(job.FirstTile + end - first);
            Tiles.Edges.AsSpan()[firstEdge..endEdge].CopyTo(Tiles.Edges.AsSpan()[job.FirstEdge..]);
            Tiles.Edges.UnsafeSetCount(job.FirstEdge + endEdge - firstEdge);
            job.FirstEdgeOfTiles = firstEdge;

            var spans = Tiles.Spans.AsSpan()[job.FirstSpan..];
            (first, end) = (0, spans.Length);
            while (first < end && (spans[first].Row < top || (spans[first].Row == top && spans[first].Column + spans[first].Width <= left)))
            {
                first++;
            }
            while (end > first && (spans[end - 1].Row >= bottom || (spans[end - 1].Row == bottom - 1 && spans[end - 1].Column >= right)))
            {
                end--;
            }
            spans[first..end].CopyTo(spans);
            Tiles.Spans.UnsafeSetCount(job.FirstSpan + end - first);
        }

        private bool MakeTiles(in Job job, out Point32 origin)
        {
            if (job.Path is { } path)
            {
                return job.Stroke.HasValue
                    ? _tiler.TryAdd(path, job.Stroke.GetValueOrDefault(), job.Matrix, job.View, Tiles, out origin)
                    : _tiler.TryAdd(path, job.FillRule, job.Matrix, job.View, Tiles, out origin);
            }

            _path.Clear();
            if (job.Glyphs is { } glyphs)
            {
                if (!glyphs.TryGetOutline(job.Glyph, _path))
                {
                    origin = default;
                    return false;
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
                ? _tiler.TryAdd(_path, bounds, job.Stroke.GetValueOrDefault(), job.Matrix, job.View, Tiles, out origin)
                : _tiler.TryAdd(_path, bounds, isConvex: true, FillRule.NonZero, job.Matrix, job.View, Tiles, out origin);
        }
    }
}
