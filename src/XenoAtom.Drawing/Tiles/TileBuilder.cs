// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>Sorts the lines of an outline into tiles of 16 × 16 pixels.</summary>
/// <remarks>
/// <para>
/// An outline is a walk from tile to tile, and all follows from its moves. A move over the border between two rows changes the winding number
/// of all tiles at its right in the lower row. A move over the border between two columns changes it from this height on, only in the right
/// tile: it leaves a vertical edge there, along the left side, that ends at the lower corner. So it does not matter to which tile a point on
/// a border belongs, or how a crossing is rounded, as long as each move is counted once.
/// </para>
/// <para>
/// The coverage of a tile also depends on how the outline goes through it (<see cref="TileFlags.MayOverlap"/>). So a line takes the same way
/// through the tiles in every view, and it does not matter where a contour begins.
/// </para>
/// <para>
/// The outline is given in units of 1/2048 of a pixel, from the upper left corner of the first tile. From then on, everything is computed with
/// integers, or with <see cref="double"/> where two lines cross, so the result is the same on every machine.
/// </para>
/// <para>
/// The grid of tiles has a border: a column at the left for everything beyond the view, whose moves between rows still count, and a column at
/// the right and a row at the bottom whose content nobody needs. One thread at a time can use a builder.
/// </para>
/// </remarks>
/// <param name="maxEdgesPerTile">A tile with more edges gets its coverage here, at most <see cref="MaxEdgesPerTile"/>.</param>
internal sealed class TileBuilder(int maxEdgesPerTile = TileBuilder.MaxEdgesPerTile)
{
    /// <summary>The width and the height of a tile in pixels.</summary>
    public const int TileSize = 16;

    /// <summary>The number of units in a pixel.</summary>
    public const int UnitsPerPixel = 1 << UnitShift;

    /// <summary>The largest number of edges that a shader has to read for a pixel.</summary>
    public const int MaxEdgesPerTile = 255;

    /// <summary>The largest number of edges of a shape in the view, also counted once for each tile that they cross. One with more is not drawn.</summary>
    public const int MaxEdges = 1 << 22;

    /// <summary>The largest width and height of a view in tiles: a coordinate has 32 bits, and the place of a tile 16.</summary>
    public const int MaxColumns = (1 << 16) - 2;

    /// <summary>The largest number of tiles in a view, with its border.</summary>
    public const int MaxCells = 1 << 23;

    /// <summary>The number of units along a side of a tile.</summary>
    public const int TileUnits = 1 << TileShift;

    private const int UnitShift = 11;
    private const int TileShift = UnitShift + 4;

    // Added to a double, it leaves the nearest integer in the lowest bits, on every machine and also for two numbers at once.
    private const double Rounder = 6755399441055744.0;

    // Up to here, a double knows a place to 1/256 of a unit.
    private const double MaxExactPlace = 1L << 44;

    // The parts of the outline that are in one tile without leaving it.
    private UnsafeList<TileRun> _runs = new(64);
    private UnsafeList<ulong> _edges = new(256);
    private long _listSize;

    // Where the outline crosses the left side of a tile. It goes out of the tile at the negative ones.
    private UnsafeList<int> _heights = new();

    // The last run of each cell, with 1 for the first one of all, and 0 for none. The bits tell which cells have one. Both are 0 between two shapes.
    private int[] _lastRuns = [];
    private ulong[] _occupied = [];
    private int _columns;
    private int _rows;
    private int _stride;
    private int _words;

    // The run that is open: where it is, its last point from the corner of its tile, and what TileRun has.
    private int _column;
    private int _row;
    private uint _last;
    private TileRun _run;
    private bool _isRunOpen;

    // The contour. Its first run gets this number, or it is 0 if the contour begins outside of the view.
    private int _firstRun;
    private PointF64 _start;
    private PointF64 _lastPoint;
    private bool _isLastPointInView;
    private bool _isClipped;
    private bool _isTooLarge;

    // Where the view ends, in units: a point before it is still in the view once it is rounded.
    private double _right;
    private double _bottom;
    private int _firstSpan;

    public FrameCancellation? Cancellation { get; set; }

    /// <summary>Starts a shape.</summary>
    /// <param name="columns">The width of the view in tiles.</param>
    /// <param name="rows">The height of the view in tiles.</param>
    /// <param name="isClipped">Whether the outline can leave the view.</param>
    public void Begin(int columns, int rows, bool isClipped)
    {
        Debug.Assert(columns is > 0 and <= MaxColumns && rows is > 0 and <= MaxColumns && (long)(columns + 2) * (rows + 1) <= MaxCells);
        Debug.Assert(_runs.Count == 0 && _edges.Count == 0);
        _columns = columns;
        _rows = rows;
        _stride = columns + 2;
        _words = (_stride + 63) >> 6;
        _isClipped = isClipped;
        _isTooLarge = false;
        _right = (double)columns * TileUnits - 0.5;
        _bottom = (double)rows * TileUnits - 0.5;
        if (_lastRuns.Length < _stride * (rows + 1))
        {
            _lastRuns = new int[BitOperations.RoundUpToPowerOf2((uint)(_stride * (rows + 1)))];
        }
        if (_occupied.Length < _words * (rows + 1))
        {
            _occupied = new ulong[BitOperations.RoundUpToPowerOf2((uint)(_words * (rows + 1)))];
        }
    }

    /// <summary>Starts a contour.</summary>
    public void BeginContour(PointF64 start)
    {
        _start = start;
        _lastPoint = start;
        _isLastPointInView = !_isClipped || IsInView(start);
        _firstRun = 0;
        if (_isLastPointInView)
        {
            _firstRun = _runs.Count + 1;
            OpenRun(start);
        }
    }

    /// <summary>Continues the contour with lines through these points, at least one.</summary>
    public void AddLines(ReadOnlySpan<PointF64> points)
    {
        while (_isClipped && !points.IsEmpty)
        {
            var count = 0;
            while (_isLastPointInView && count < points.Length && IsInView(points[count]))
            {
                count++;
            }
            if (count > 0)
            {
                AddLinesInView(points[..count]);
                _lastPoint = points[count - 1];
            }
            else
            {
                AddClippedLine(_lastPoint, points[0]);
                _lastPoint = points[0];
                _isLastPointInView = IsInView(_lastPoint);
                count = 1;
            }
            points = points[count..];
        }

        if (!points.IsEmpty)
        {
            AddLinesInView(points);
            _lastPoint = points[^1];
        }
    }

    /// <summary>Ends a contour, with a line back to its start.</summary>
    public void EndContour()
    {
        if (_lastPoint != _start)
        {
            AddLines([_start]);
        }
        if (_isRunOpen)
        {
            if (_firstRun != 0)
            {
                ContinueWithFirstRun();
            }
            CloseRun();
        }
    }

    // A contour that begins in the middle of a tile also ends there. So its last run and its first one are one curve, and together they can be
    // nothing, such as at a point that only touches the tile.
    private void ContinueWithFirstRun()
    {
        var cell = _column + 1;
        ref var lastRun = ref _lastRuns[_row * _stride + cell];
        ref var number = ref lastRun;
        while (number > _firstRun)
        {
            number = ref _runs.UnsafeGetRefAt(number - 1).Previous;
        }
        if (number != _firstRun)
        {
            return; // The contour has not left the tile
        }

        var first = _runs[_firstRun - 1];
        number = first.Previous;
        if (lastRun == 0)
        {
            _occupied[_row * _words + (cell >> 6)] &= ~(1UL << (cell & 63)); // Until the run is closed
        }

        var end = first.FirstEdge + first.EdgeCount - (first.HasOpenEnd ? 1 : 0);
        for (var i = first.FirstEdge; i < end; i++)
        {
            _edges.Add(_edges[i]);
        }
        _run.Delta += first.Delta;
        _run.Closed += first.Closed;
        if (first.HasOpenEnd)
        {
            LeaveToLeft((uint)(_edges[end] >> 16) & 0xFFFF);
        }
        else if (first.LeavesAtCorner)
        {
            _run.Closed--; // Again, because the curve can also have come from the left
            LeaveToLeft(0);
        }
        _run.Directions |= first.Directions;
        _run.CrossesRightSide |= first.CrossesRightSide;
    }

    [SkipLocalsInit]
    private void AddLinesInView(ReadOnlySpan<PointF64> points)
    {
        if (points.Length > MaxEdges)
        {
            _isTooLarge = true;
            return;
        }

        ref var point = ref MemoryMarshal.GetReference(points);
        ref var end = ref Unsafe.Add(ref point, points.Length);
        while (Unsafe.IsAddressLessThan(ref point, ref end))
        {
            if (IsOverLimit)
            {
                _isTooLarge = true;
                return;
            }

            var count = _edges.Count;
            _edges.UnsafeSetCount(count + (int)(Unsafe.ByteOffset(ref point, ref end) / Unsafe.SizeOf<PointF64>()));
            point = ref TileKernels.AddLinesInTile(ref point, ref end, _column << TileShift, _row << TileShift, ref _edges.UnsafeGetRefAt(count), ref _last, ref _run.Directions, out var added);
            _edges.UnsafeSetCount(count + added);
            if (!Unsafe.IsAddressLessThan(ref point, ref end))
            {
                return;
            }

            var (x, y) = Round(in point);
            Walk(x, y);
            point = ref Unsafe.Add(ref point, 1);
        }
    }

    // Goes to a point in another tile, on a line that begins at the last point. Nearly all lines do.
    private void Walk(int endX, int endY)
    {
        (endX, endY) = ClampToGrid(endX, endY);
        var (x, y) = LastPoint;
        double deltaX = (double)endX - x, deltaY = (double)endY - y;
        var direction = GetDirection(endX < x ? -1 : 0, endY < y ? -1 : 0);
        Walk(endX, endY, endX >> TileShift, endY >> TileShift, x, y, deltaX / deltaY, deltaY / deltaX, direction);
    }

    // Goes to a point on a line, which can have begun before the last point. The start of the line and its slopes alone decide where it crosses a border,
    // so a part of it has the same edges as all of it. A slope is only used if the line crosses such a border. The point can also be at the right or
    // the lower side of its tile. It is inlined, because the numbers of a line that begins at the last point need no way through a call then.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Walk(int endX, int endY, int lastColumn, int lastRow, double startX, double startY, double slopeX, double slopeY, uint direction)
    {
        int column = _column, row = _row;
        var (x, y) = LastPoint;
        int stepX = lastColumn < column ? -1 : 1, stepY = lastRow < row ? -1 : 1;

        // Only the bits that an integer has: the start can be far away, but what is added to it leads back to the tiles.
        int firstX = RoundToInt(startX), firstY = RoundToInt(startY);

        while (true)
        {
            _run.Directions |= direction;
            var isInLastRow = row == lastRow;
            if (column == lastColumn && isInLastRow)
            {
                AddEdge((uint)(endX - (column << TileShift)) | ((uint)(endY - (row << TileShift)) << 16));
                return;
            }

            var borderX = (column + (stepX > 0 ? 1 : 0)) << TileShift;
            var borderY = (row + (stepY > 0 ? 1 : 0)) << TileShift;
            var moveY = 0.0;
            var isMoveX = column != lastColumn;
            if (isMoveX)
            {
                // From the start of the line, because this has the same bits wherever the grid begins.
                moveY = (borderX - startX) * slopeY;

                // Through a corner, it goes along the lower row, where the edge at the left side has no height.
                isMoveX = isInLastRow || (stepY > 0 ? moveY <= borderY - startY : moveY > borderY - startY);
            }

            if (isMoveX)
            {
                // Rounded, but not back, and not out of the tile.
                y = ClampBetween(firstY + RoundToInt(moveY), y, isInLastRow ? endY : borderY);
                x = borderX;
                var localY = (uint)(y - (row << TileShift));
                if (stepX > 0)
                {
                    AddEdge(TileUnits | (localY << 16));
                    _run.CrossesRightSide = true;
                    CloseRun();
                    OpenRun(++column, row, localY << 16);
                    EnterFromLeft(localY);
                }
                else
                {
                    AddEdge(localY << 16);
                    LeaveToLeft(localY);
                    CloseRun();
                    OpenRun(--column, row, TileUnits | (localY << 16));
                    _run.CrossesRightSide = true;
                }
            }
            else
            {
                x = ClampBetween(firstX + RoundToInt((borderY - startY) * slopeX), x, column == lastColumn ? endX : borderX);
                y = borderY;
                var localX = (uint)(x - (column << TileShift));
                if (stepY > 0)
                {
                    AddEdge(localX | ((uint)TileUnits << 16));
                    CloseRun();
                    OpenRun(column, ++row, localX);
                    _run.Delta = 1;
                }
                else
                {
                    AddEdge(localX);
                    _run.Delta--;
                    CloseRun();
                    OpenRun(column, --row, localX | ((uint)TileUnits << 16));
                }
            }
        }
    }

    // The part of a line that somebody sees. What is at the left of the view is moved into the column before it, because its moves between two
    // rows count for the whole row. What is above, below or at the right does not matter.
    private void AddClippedLine(PointF64 from, PointF64 to)
    {
        (from, to) = (new(Math.Round(from.X), Math.Round(from.Y)), new(Math.Round(to.X), Math.Round(to.Y)));
        double right = (double)_columns * TileUnits, bottom = (double)_rows * TileUnits;
        if (Math.Max(from.Y, to.Y) < 0 || Math.Min(from.Y, to.Y) >= bottom || Math.Min(from.X, to.X) >= right)
        {
            return;
        }
        if (IsOverLimit)
        {
            _isTooLarge = true;
            return;
        }

        // Halves, because the distance between two finite numbers can be infinite.
        double halfX = to.X * 0.5 - from.X * 0.5, halfY = to.Y * 0.5 - from.Y * 0.5;
        double slopeX = halfX / halfY, slopeY = halfY / halfX;

        // The start of a line and its slopes decide where it crosses the borders of the tiles, so the view changes nothing in them. But a place that is
        // too far has no fractions of a unit. Then the other end decides, or a point beside the view, if both are too far.
        var origin = !IsFar(from) ? from
            : !IsFar(to) ? to
            : Math.Abs(halfY) <= Math.Abs(halfX) ? new(0, Math.Round(from.Y - from.X * slopeY))
            : new(Math.Round(from.X - from.Y * slopeX), 0);

        bool isFromAbove = from.Y < 0, isToAbove = to.Y < 0;
        var start = isFromAbove ? AtTopOf(0) : from.Y > bottom ? AtTopOf(_rows) : AtEnd(from);
        var end = isToAbove ? AtTopOf(0) : to.Y > bottom ? AtTopOf(_rows) : AtEnd(to);
        if (start.Column >= _columns)
        {
            if (end.Column >= _columns)
            {
                return;
            }
            (start, isFromAbove) = (AtRightSide(), false);
        }
        else if (end.Column >= _columns)
        {
            (end, isToAbove) = (AtRightSide(), false);
        }

        // It continues what is open, if that ended at the same place.
        if (!_isRunOpen || isFromAbove || _column != start.Column || _row != start.Row || _last != start.Local)
        {
            if (_isRunOpen)
            {
                CloseRun();
            }
            OpenRun(start.Column, start.Row, start.Local);
            _run.Delta = isFromAbove ? 1 : 0;
        }
        int endX = (end.Column << TileShift) + (int)(end.Local & 0xFFFF), endY = (end.Row << TileShift) + (int)(end.Local >> 16);
        Walk(endX, endY, end.Column, end.Row, origin.X, origin.Y, slopeX, slopeY, GetDirection(halfX < 0 ? -1 : 0, halfY < 0 ? -1 : 0));
        if (isToAbove)
        {
            _run.Delta--;
            CloseRun();
        }

        static bool IsFar(PointF64 point) => Math.Max(Math.Abs(point.X), Math.Abs(point.Y)) > MaxExactPlace;

        Place AtEnd(PointF64 point) => GetPlace(Math.Floor(point.X / TileUnits), Math.Floor(point.Y / TileUnits), point);

        // Where it crosses the upper side of a row. Rounded, this can be in the next column. So the nearest border between two columns decides,
        // as in a walk.
        Place AtTopOf(int row)
        {
            var y = (double)row * TileUnits;
            var x = ClampBetween(origin.X + Math.Round((y - origin.Y) * slopeX), from.X, to.X);
            var column = Math.Round(x / TileUnits);
            var moveY = (column * TileUnits - origin.X) * slopeY;
            var isBorderFirst = to.Y > from.Y ? moveY <= y - origin.Y : moveY > y - origin.Y;
            if (isBorderFirst != to.X > from.X)
            {
                column--;
            }
            return GetPlace(ClampBetween(column, Math.Floor(from.X / TileUnits), Math.Floor(to.X / TileUnits)), row, new(x, y));
        }

        // Where it goes over the right side of the last column.
        Place AtRightSide()
        {
            var moveY = (right - origin.X) * slopeY;
            var y = ClampBetween(origin.Y + Math.Round(moveY), from.Y, to.Y);
            var row = Math.Round(y / TileUnits);
            if (moveY <= row * TileUnits - origin.Y)
            {
                row--;
            }
            return GetPlace(_columns, ClampBetween(row, Math.Floor(from.Y / TileUnits), Math.Floor(to.Y / TileUnits)), new(right, y));
        }

        // The column before the view has no places from the left to the right.
        Place GetPlace(double column, double row, PointF64 point)
        {
            int nearColumn = (int)Math.Clamp(column, -1, _columns), nearRow = (int)Math.Clamp(row, 0, _rows);
            var localX = nearColumn < 0 ? TileUnits / 2 : Math.Clamp(point.X - (double)nearColumn * TileUnits, 0, TileUnits);
            var localY = Math.Clamp(point.Y - (double)nearRow * TileUnits, 0, TileUnits);
            return new(nearColumn, nearRow, (uint)localX | ((uint)localY << 16));
        }
    }

    /// <summary>Ends the shape and gives its tiles.</summary>
    /// <param name="fillRule">What is inside.</param>
    /// <param name="isConvex">Whether the outline is known to be convex, so that nothing overlaps.</param>
    /// <param name="result">What gets the tiles, after the ones that it already has.</param>
    /// <returns><c>false</c> if the outline was too large. There are no tiles then.</returns>
    public bool End(FillRule fillRule, bool isConvex, TileList result)
    {
        _isTooLarge |= IsOverLimit; // The last lines are not followed by a check
        var mask = fillRule == FillRule.EvenOdd ? 1 : -1;
        _firstSpan = result.Spans.Count;
        for (var row = 0; row <= _rows; row++)
        {
            if ((row & 15) == 15)
            {
                Cancellation?.Check();
            }
            var (winding, column) = (0, 0);
            for (var word = 0; word < _words; word++)
            {
                ref var occupied = ref _occupied[row * _words + word];
                var bits = occupied;
                occupied = 0;
                for (; bits != 0; bits &= bits - 1)
                {
                    var cell = word * 64 + BitOperations.TrailingZeroCount(bits);
                    ref var lastRun = ref _lastRuns[row * _stride + cell];
                    var run = lastRun;
                    lastRun = 0;
                    if (_isTooLarge || row == _rows || cell > _columns)
                    {
                        continue; // Nobody sees it
                    }

                    var next = cell - 1;
                    if (next > column && (winding & mask) != 0)
                    {
                        AddSpan(result, column, row, next - column);
                    }
                    if (next >= 0)
                    {
                        winding = AddTile(result, next, row, run, winding, fillRule, isConvex);
                        column = next + 1;
                    }
                    else
                    {
                        // Only the margin to the left has no tile to compute the winding at its right edge.
                        for (; run != 0; run = _runs[run - 1].Previous)
                        {
                            winding += _runs[run - 1].Delta;
                        }
                    }
                }
            }

            if (column < _columns && (winding & mask) != 0)
            {
                AddSpan(result, column, row, _columns - column);
            }
        }
        _listSize = Math.Max(_listSize, (long)Unsafe.SizeOf<TileRun>() * _runs.Count + (long)sizeof(ulong) * _edges.Count);
        _runs.Clear();
        _edges.Clear();
        return !_isTooLarge;
    }

    /// <summary>Gets about how many bytes the lists have needed for the largest shape since the last call.</summary>
    public long TakeListSize()
    {
        var size = _listSize;
        _listSize = 0;
        return size;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] // Large, but with one caller, a loop over the tiles
    private int AddTile(TileList result, int column, int row, int lastRun, int winding, FillRule fillRule, bool isConvex)
    {
        ref var single = ref _runs.UnsafeGetRefAt(lastRun - 1);
        var (count, rightWinding, isRightCrossed) = (0, winding, false);
        for (var i = lastRun; i != 0; i = _runs[i - 1].Previous)
        {
            ref var run = ref _runs.UnsafeGetRefAt(i - 1);
            winding += run.Closed;
            rightWinding += run.Delta;
            isRightCrossed |= run.CrossesRightSide;
            count += run.EdgeCount;
        }

        // Each edge changes the winding number by one at most.
        var mask = fillRule == FillRule.EvenOdd ? 1 : -1;
        winding &= mask;
        if (count == 0 || (fillRule == FillRule.NonZero && Math.Abs((long)winding) > count))
        {
            if (winding != 0)
            {
                AddSpan(result, column, row, 1);
            }
            return rightWinding;
        }

        var first = result.Edges.Count;
        result.Edges.UnsafeSetCount(first + count);
        ref var firstEdge = ref Unsafe.As<TileEdge, ulong>(ref result.Edges.UnsafeGetRefAt(first));
        ref var edge = ref firstEdge;
        _heights.Clear();
        for (var i = lastRun; i != 0; i = _runs[i - 1].Previous)
        {
            ref var run = ref _runs.UnsafeGetRefAt(i - 1);
            ref var source = ref _edges.UnsafeGetRefAt(run.FirstEdge);
            var length = run.EdgeCount;
            if (run.HasOpenStart)
            {
                _heights.Add((int)(source >> 48));
                source = ref Unsafe.Add(ref source, 1);
                length--;
            }
            if (run.HasOpenEnd)
            {
                length--;
                _heights.Add(-(int)((Unsafe.Add(ref source, length) >> 16) & 0xFFFF));
            }
            if (length <= 4)
            {
                // Most runs are that short, and a call takes longer than the copy.
                for (var j = 0; j < length; j++)
                {
                    Unsafe.Add(ref edge, j) = Unsafe.Add(ref source, j);
                }
            }
            else
            {
                MemoryMarshal.CreateReadOnlySpan(ref source, length).CopyTo(MemoryMarshal.CreateSpan(ref edge, length));
            }
            edge = ref Unsafe.Add(ref edge, length);
        }
        edge = ref AddClosingEdges(ref edge);
        count = (int)(Unsafe.ByteOffset(ref firstEdge, ref edge) / sizeof(ulong));

        // Closing edges can cancel each other. Then this can be true only now, and the winding number may not fit into its 16 bits.
        if (count == 0 || Math.Abs((long)winding) > count)
        {
            result.Edges.UnsafeSetCount(first);
            if (winding != 0)
            {
                AddSpan(result, column, row, 1);
            }
            return rightWinding;
        }
        result.Edges.UnsafeSetCount(first + count);

        // One curve through the tile that never turns back has two sides, and nothing overlaps.
        var flags = isConvex || (single.Previous == 0 && single.IsSimple) ? TileFlags.None : TileFlags.MayOverlap;
        var box = winding == 0 ? GetBox(MemoryMarshal.CreateReadOnlySpan(ref firstEdge, count), isRightEmpty: !isRightCrossed && (rightWinding & mask) == 0) : TileBox.All;
        if (count > maxEdgesPerTile)
        {
            Cancellation?.Check();
            TileCoverage.Replace(result, first, winding, fillRule, flags, Cancellation);
            (count, flags, winding, box) = (0, TileFlags.HasCoverage, 0, TileBox.All);
        }
        result.Tiles.Add(new(column, row, winding, flags, first, count, box));
        return rightWinding;
    }

    // An outline that comes from the left has an edge at the left side from the bottom to where it comes in, and one that goes there an edge from
    // where it leaves to the bottom. Two of them make a single edge, which leaves out the rows below both.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref ulong AddClosingEdges(ref ulong edge)
    {
        var heights = _heights.AsSpan();
        int starts = 0, ends = 0;
        while (true)
        {
            while (starts < heights.Length && heights[starts] < 0)
            {
                starts++;
            }
            while (ends < heights.Length && heights[ends] > 0)
            {
                ends++;
            }

            // The outline ends at the left at one height, and starts there at the other one.
            var start = starts < heights.Length ? heights[starts++] : TileUnits;
            var end = ends < heights.Length ? -heights[ends++] : TileUnits;
            if (start == TileUnits && end == TileUnits)
            {
                return ref edge;
            }
            if (start != end)
            {
                edge = ((ulong)end << 16) | ((ulong)start << 48);
                edge = ref Unsafe.Add(ref edge, 1);
            }
        }
    }

    // The pixels of a tile with something inside, if its upper left corner is outside. Nothing changes along its right side if no outline crosses it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TileBox GetBox(ReadOnlySpan<ulong> edges, bool isRightEmpty)
    {
        // Both ends of two edges at once.
        var low = Vector128<ushort>.AllBitsSet;
        var high = Vector128<ushort>.Zero;
        for (; edges.Length >= 2; edges = edges[2..])
        {
            var pair = Vector128.Create(edges).AsUInt16();
            low = Vector128.Min(low, pair);
            high = Vector128.Max(high, pair);
        }
        if (edges.Length > 0)
        {
            var single = Vector128.Create(edges[0]).AsUInt16();
            low = Vector128.Min(low, single);
            high = Vector128.Max(high, single);
        }
        low = Vector128.Min(low, Vector128.Shuffle(low.AsUInt64(), Vector128.Create(1UL, 0)).AsUInt16());
        high = Vector128.Max(high, Vector128.Shuffle(high.AsUInt64(), Vector128.Create(1UL, 0)).AsUInt16());
        int left = Math.Min(low[0], low[2]), top = Math.Min(low[1], low[3]), right = Math.Max(high[0], high[2]), bottom = Math.Max(high[1], high[3]);

        left = Math.Min(left >> UnitShift, TileSize - 1);
        top = Math.Min(top >> UnitShift, TileSize - 1);
        var lastColumn = isRightEmpty ? Math.Max((right - 1) >> UnitShift, left) : TileSize - 1;
        return new(left, top, lastColumn, Math.Max((bottom - 1) >> UnitShift, top));
    }

    private void AddSpan(TileList result, int column, int row, int width)
    {
        // A tile without edges, such as below a horizontal line along its border, continues the one before.
        var count = result.Spans.Count;
        if (count > _firstSpan)
        {
            ref var last = ref result.Spans.UnsafeGetRefAt(count - 1);
            if (last.Row == row && last.Column + last.Width == column)
            {
                last = new(last.Column, row, last.Width + width);
                return;
            }
        }
        result.Spans.Add(new(column, row, width));
    }

    private (int X, int Y) LastPoint
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ((_column << TileShift) + (int)(_last & 0xFFFF), (_row << TileShift) + (int)(_last >> 16));
    }

    private bool IsOverLimit
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _edges.Count > MaxEdges || _runs.Count > MaxEdges;
    }

    // Whether the rounded point is in the view, because only that one counts for its tile.
    [MethodImpl(MethodImplOptions.AggressiveInlining)] // NativeAOT has no profile that tells it
    private bool IsInView(PointF64 point) => point.X >= -0.5 && point.Y >= -0.5 && point.X < _right && point.Y < _bottom;

    // A matrix whose numbers almost cancel each other can move a point far out of the bounds that it gives.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private (int X, int Y) ClampToGrid(int x, int y) => (Math.Clamp(x, -TileUnits, ((_columns + 1) << TileShift) - 1), Math.Clamp(y, 0, ((_rows + 1) << TileShift) - 1));

    private void OpenRun(PointF64 point)
    {
        var (x, y) = Round(in point);
        (x, y) = ClampToGrid(x, y);
        int column = x >> TileShift, row = y >> TileShift;
        OpenRun(column, row, (uint)(x - (column << TileShift)) | ((uint)(y - (row << TileShift)) << 16));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void OpenRun(int column, int row, uint point)
    {
        _column = column;
        _row = row;
        _last = point;
        _run = new() { FirstEdge = _edges.Count };
        _isRunOpen = true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void CloseRun()
    {
        _isRunOpen = false;
        _run.EdgeCount = _edges.Count - _run.FirstEdge;

        // A horizontal line has no edge, but the box of the tile must reach to the right side if it leaves there.
        if (_run.EdgeCount == 0 && _run.Delta == 0 && _run.Closed == 0 && !_run.CrossesRightSide)
        {
            return;
        }

        var cell = _column + 1;
        ref var last = ref _lastRuns[_row * _stride + cell];
        _run.Previous = last;
        _runs.AddByRef(_run);
        last = _runs.Count;
        _occupied[_row * _words + (cell >> 6)] |= 1UL << (cell & 63);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddEdge(uint next)
    {
        if ((next ^ _last) == (uint)TileUnits << 16 && (next & 0xFFFF) == 0)
        {
            // Along the whole left side: the tile has it in its winding number.
            _run.Closed += next == 0 ? -1 : 1;
        }
        else if (IsEdge(_last, next))
        {
            _edges.Add(_last | ((ulong)next << 32));
        }
        _last = next;
    }

    // Below this height, the outline is no longer at the left of the tile.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EnterFromLeft(uint y)
    {
        if (y == 0)
        {
            _run.Closed--;
        }
        else if (y < TileUnits)
        {
            _edges.Add(((ulong)TileUnits << 16) | ((ulong)y << 48));
            _run.HasOpenStart = true;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void LeaveToLeft(uint y)
    {
        if (_run.HasOpenStart)
        {
            // Both ends of the outline are at the left side: the edge goes from one to the other.
            _run.HasOpenStart = false;
            ref var edge = ref _edges.UnsafeGetRefAt(_run.FirstEdge);
            edge = (edge & 0xFFFF_0000_0000_0000) | (y << 16);
            if (edge >> 48 == y)
            {
                edge = _edges[_edges.Count - 1];
                _edges.UnsafeSetCount(_edges.Count - 1);
            }
        }
        else if (y == 0)
        {
            _run.Closed++;
            _run.LeavesAtCorner = true;
        }
        else if (y < TileUnits)
        {
            _edges.Add((y << 16) | ((ulong)TileUnits << 48));
            _run.HasOpenEnd = true;
        }
    }

    /// <summary>Gets whether a line changes the coverage. A horizontal one covers nothing, but it can divide a pixel, except along its border.</summary>
    /// <remarks>It has no branches, because nobody can guess them.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsEdge(uint from, uint to) => ((to ^ from) > 0xFFFF) | ((to != from) & ((to & ((UnitsPerPixel - 1) << 16)) != 0));

    /// <summary>Gets the bit of a quarter of the circle.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint GetDirection(int deltaX, int deltaY) => 1u << (((deltaX >> 31) & 1) | ((deltaY >> 31) & 2));

    /// <summary>Gets the nearest units.</summary>
    /// <param name="point">The point, by reference: a copy would go over the stack.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (int X, int Y) Round(ref readonly PointF64 point)
    {
        var bits = (Vector128.LoadUnsafe(in Unsafe.As<PointF64, double>(ref Unsafe.AsRef(in point))) + Vector128.Create(Rounder)).AsInt32();
        return (bits[0], bits[2]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int RoundToInt(double value) => (int)BitConverter.DoubleToInt64Bits(value + Rounder);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ClampBetween(int value, int first, int second) => first < second ? Math.Clamp(value, first, second) : Math.Clamp(value, second, first);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double ClampBetween(double value, double first, double second) => first < second ? Math.Clamp(value, first, second) : Math.Clamp(value, second, first);

    /// <summary>A place in a tile. A point on a border has one in each of the tiles beside it.</summary>
    /// <param name="Column">The column of the tile, or -1 for the one before the view.</param>
    /// <param name="Row">The row of the tile.</param>
    /// <param name="Local">The point from the corner of the tile: X in the lower 16 bits, and Y in the upper ones.</param>
    private readonly record struct Place(int Column, int Row, uint Local);

    private struct TileRun
    {
        public int FirstEdge;
        public int EdgeCount;

        /// <summary>The run before this one in the same tile, starting with 1, or 0 for none.</summary>
        public int Previous;

        /// <summary>The change of the winding number for all tiles at the right.</summary>
        public int Delta;

        /// <summary>The change of the winding number along the whole left side of this tile.</summary>
        public int Closed;

        /// <summary>A bit for each quarter of the circle that contains the direction of a line.</summary>
        public uint Directions;

        /// <summary>Whether the first edge goes along the left side from the bottom to where the outline comes in.</summary>
        public bool HasOpenStart;

        /// <summary>Whether the last edge goes along the left side from where the outline leaves to the bottom.</summary>
        public bool HasOpenEnd;

        /// <summary>Whether the outline leaves to the left at the upper corner, so that <see cref="Closed"/> has its edge.</summary>
        public bool LeavesAtCorner;

        /// <summary>Whether the outline comes from the right or goes there. Its edge there can be missing, if it has no height.</summary>
        public bool CrossesRightSide;

        /// <summary>Gets whether the curve only goes up or only down, or only left or only right, so that it cannot cross itself.</summary>
        public readonly bool IsSimple
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => (Directions & 0b0011) == 0 || (Directions & 0b1100) == 0 || (Directions & 0b0101) == 0 || (Directions & 0b1010) == 0;
        }
    }
}
