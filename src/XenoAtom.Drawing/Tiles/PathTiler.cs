// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Makes the tiles of paths and strokes. One thread at a time can use it.</summary>
/// <remarks>
/// The tiles only depend on the shape and on where it is within a pixel: moved by whole pixels, the same shape gives the same tiles with
/// another origin, as long as the view does not cut it. This is not so if all shapes have one grid, but the lines of a curve are the same.
/// </remarks>
/// <param name="maxEdgesPerTile">A tile with more edges gets the coverage of its pixels in place of them.</param>
/// <param name="hasSharedGrid">
/// Whether the tiles of all shapes lie on one grid, which begins at the pixel (0, 0): each origin is a multiple of the size of a tile. Otherwise
/// the first tile begins where the shape begins.
/// </param>
internal sealed class PathTiler(int maxEdgesPerTile = TileBuilder.MaxEdgesPerTile, bool hasSharedGrid = false)
{
    public FrameCancellation? Cancellation
    {
        get => _builder.Cancellation;
        set => _builder.Cancellation = value;
    }

    private readonly TileBuilder _builder = new(maxEdgesPerTile);
    private SharpTileBuilder? _sharpBuilder;
    private PathBuilder? _pathOfPen;

    // Which bits of the first pixel the origin keeps.
    private readonly int _originMask = hasSharedGrid ? -TileBuilder.TileSize : -1;

    /// <summary>Gets whether a contour of the last stroke is solid because it has too many dashes.</summary>
    public bool HasTooManyDashes { get; private set; }

    /// <inheritdoc cref="TileBuilder.TakeListSize" />
    public long TakeListSize() => _builder.TakeListSize() + (_sharpBuilder?.TakeListSize() ?? 0);

    /// <summary>Makes the tiles of the inside of a path.</summary>
    /// <param name="path">The path.</param>
    /// <param name="fillRule">What is inside.</param>
    /// <param name="matrix">Moves the points of the path to pixels.</param>
    /// <param name="view">The pixels that somebody sees. There are no tiles that are completely outside.</param>
    /// <param name="result">What gets the tiles, after the ones that it already has.</param>
    /// <param name="origin">The pixel in the upper left corner of the first column and row of tiles.</param>
    /// <returns><c>false</c> if the path has more lines, or the view more pixels, than a <see cref="TileBuilder"/> takes.</returns>
    public bool TryAdd(GeometryPath path, FillRule fillRule, in Matrix3x2F64 matrix, Rect32 view, TileList result, out Point32 origin)
    {
        var bounds = matrix.TransformBounds(path.Bounds);
        if (!TryBegin(bounds, view, out origin, out var toUnits, out var unitView, out var isTooLarge))
        {
            return !isTooLarge;
        }
        var sink = new Sink(_builder);
        PathFlattener.Flatten(path.Verbs, path.Points, matrix * toUnits, Tolerance, unitView, ref sink, Cancellation?.CheckPath);
        return _builder.End(fillRule, IsConvex(path, bounds), result);
    }

    /// <summary>Makes the tiles of the inside of a path that is not an object.</summary>
    /// <param name="verbs">Its verbs.</param>
    /// <param name="points">The points of all verbs.</param>
    /// <param name="bounds">A rectangle around it.</param>
    /// <param name="isConvex">Whether it is known to be one contour without a dent.</param>
    /// <param name="fillRule">What is inside.</param>
    /// <param name="matrix">Moves the points of the path to pixels.</param>
    /// <param name="view">The pixels that somebody sees.</param>
    /// <param name="result">What gets the tiles.</param>
    /// <param name="origin">The pixel in the upper left corner of the first column and row of tiles.</param>
    /// <returns><c>false</c> if the path has more lines, or the view more pixels, than a <see cref="TileBuilder"/> takes.</returns>
    public bool TryAdd(
        ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, RectF64 bounds, bool isConvex, FillRule fillRule, in Matrix3x2F64 matrix, Rect32 view, TileList result, out Point32 origin)
    {
        if (!TryBegin(matrix.TransformBounds(bounds), view, out origin, out var toUnits, out var unitView, out var isTooLarge))
        {
            return !isTooLarge;
        }
        var sink = new Sink(_builder);
        PathFlattener.Flatten(verbs, points, matrix * toUnits, Tolerance, unitView, ref sink, Cancellation?.CheckPath);
        return _builder.End(fillRule, isConvex, result);
    }

    /// <summary>Makes the tiles of the inside of one of several paths, whose tiles have the same origin.</summary>
    /// <param name="path">The path.</param>
    /// <param name="fillRule">What is inside.</param>
    /// <param name="matrix">Moves the points of the path to pixels.</param>
    /// <param name="bounds">A rectangle around this part, in pixels.</param>
    /// <param name="view">The visible pixels of all parts together.</param>
    /// <param name="isSharp">Whether the edges are sharp.</param>
    /// <param name="result">What gets the tiles.</param>
    /// <param name="origin">The pixel in the upper left corner of the first column and row of tiles.</param>
    /// <returns><c>false</c> if the path has more lines, or the view more pixels, than a <see cref="TileBuilder"/> takes.</returns>
    public bool TryAddPart(in PicturePath path, FillRule fillRule, in Matrix3x2F64 matrix, RectF64 bounds, Rect32 view, bool isSharp, TileList result, out Point32 origin)
    {
        const int size = TileBuilder.TileSize;
        // Joined clips always use the grid of the target. Which edges share a tile decides whether it keeps samples.
        origin = new(view.Left & -size, view.Top & -size);
        var pixels = Rect32.Intersect(bounds.RoundOut(), view);
        if (pixels.IsEmpty)
        {
            return true;
        }

        // Scan only the cells of this part, but start on a tile of the common grid.
        if ((long)pixels.Right - origin.X > size * TileBuilder.MaxColumns || (long)pixels.Bottom - origin.Y > size * TileBuilder.MaxColumns)
        {
            return false;
        }
        var (x, y) = ((pixels.Left - origin.X) / size, (pixels.Top - origin.Y) / size);
        var part = new Rect32(origin.X + x * size, origin.Y + y * size, pixels.Right, pixels.Bottom);
        var (firstTile, firstSpan) = (result.Tiles.Count, result.Spans.Count);
        if (isSharp)
        {
            if (!TryAddSharp(path.Verbs, path.Points, fillRule, null, matrix, part, result, out _))
            {
                return false;
            }
        }
        else
        {
            if (!TryBegin(RectF64.Union(bounds, part), part, out _, out var toUnits, out var unitView, out var isTooLarge))
            {
                return !isTooLarge;
            }
            var sink = new Sink(_builder);
            PathFlattener.Flatten(path.Verbs, path.Points, matrix * toUnits, Tolerance, unitView, ref sink, Cancellation?.CheckPath);
            if (!_builder.End(fillRule, path.Object is { } single && IsConvex(single, bounds), result))
            {
                return false;
            }
        }
        foreach (ref var tile in result.Tiles.AsSpan()[firstTile..])
        {
            tile = new(tile.Column + x, tile.Row + y, tile.Winding, tile.Flags, tile.FirstEdge, tile.EdgeCount, tile.Box);
        }
        foreach (ref var span in result.Spans.AsSpan()[firstSpan..])
        {
            span = new(span.Column + x, span.Row + y, span.Width);
        }
        return true;
    }

    /// <summary>Makes the tiles of the outline of a glyph, which is still in its builder, and of which nobody knows the bounds.</summary>
    /// <param name="outline">The outline, which is filled with the rule <see cref="FillRule.NonZero"/>.</param>
    /// <param name="matrix">Moves its points to pixels. The size of the font is 1 before it.</param>
    /// <param name="view">The pixels that get tiles, as far as the limit of a <see cref="TileBuilder"/> goes.</param>
    /// <param name="result">What gets the tiles.</param>
    /// <param name="origin">The upper left corner of the view.</param>
    /// <returns><c>false</c> if the outline has more lines, or the view more pixels, than a <see cref="TileBuilder"/> takes.</returns>
    public bool TryAddGlyph(PathBuilder outline, in Matrix3x2F64 matrix, Rect32 view, TileList result, out Point32 origin)
    {
        if (!TryBegin(view, view, out origin, out var toUnits, out var unitView, out var isTooLarge, isOutsidePossible: true))
        {
            return !isTooLarge;
        }
        var sink = new Sink(_builder);
        PathFlattener.Flatten(outline.Verbs, outline.Points, matrix * toUnits, GetGlyphTolerance(matrix) * TileBuilder.UnitsPerPixel, unitView, ref sink, Cancellation?.CheckPath);
        return _builder.End(FillRule.NonZero, isConvex: false, result);
    }

    /// <summary>Gets how far the lines of a glyph can be from its curves, in pixels.</summary>
    /// <param name="matrix">Moves the points of its outline to pixels. The size of the font is 1 before it.</param>
    /// <returns>
    /// A twentieth of a pixel up to a size of 64 pixels, because the curves of small letters are what a reader sees. From there it grows with
    /// the size, to the tolerance of paths at 128 pixels. It never jumps, so nobody sees a step in a text that grows.
    /// </returns>
    public static double GetGlyphTolerance(in Matrix3x2F64 matrix)
    {
        const double fineTolerance = 0.05, maxFineSize = 64;
        var size = Math.Sqrt(Math.Max(matrix.M11 * matrix.M11 + matrix.M12 * matrix.M12, matrix.M21 * matrix.M21 + matrix.M22 * matrix.M22));
        return size > maxFineSize ? Math.Min(fineTolerance / maxFineSize * size, PathFlattener.DefaultTolerance) : fineTolerance;
    }

    /// <summary>Makes the tiles of a stroke.</summary>
    /// <param name="path">The path.</param>
    /// <param name="stroke">How to draw its outline.</param>
    /// <param name="matrix">Moves the points of the path to pixels.</param>
    /// <param name="view">The pixels that somebody sees. There are no tiles that are completely outside.</param>
    /// <param name="result">What gets the tiles, after the ones that it already has.</param>
    /// <param name="origin">The pixel in the upper left corner of the first column and row of tiles.</param>
    /// <returns><c>false</c> if the outline has more lines, or the view more pixels, than a <see cref="TileBuilder"/> takes.</returns>
    public bool TryAdd(GeometryPath path, in Stroke stroke, in Matrix3x2F64 matrix, Rect32 view, TileList result, out Point32 origin)
        => TryAdd(path.Verbs, path.Points, path.Bounds, stroke, matrix, view, result, out origin);

    /// <summary>Makes the tiles of the stroke of a path that is not an object.</summary>
    /// <param name="verbs">Its verbs.</param>
    /// <param name="points">The points of all verbs.</param>
    /// <param name="bounds">A rectangle around the path, without the stroke.</param>
    /// <param name="stroke">How to draw its outline.</param>
    /// <param name="matrix">Moves the points of the path to pixels.</param>
    /// <param name="view">The pixels that somebody sees.</param>
    /// <param name="result">What gets the tiles.</param>
    /// <param name="origin">The pixel in the upper left corner of the first column and row of tiles.</param>
    /// <param name="dashView">The clip on the whole target if the dash limit can be reached. Otherwise empty.</param>
    /// <returns><c>false</c> if the outline has more lines, or the view more pixels, than a <see cref="TileBuilder"/> takes.</returns>
    public bool TryAdd(
        ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, RectF64 bounds, in Stroke stroke, in Matrix3x2F64 matrix, Rect32 view, TileList result, out Point32 origin,
        Rect32 dashView = default)
    {
        HasTooManyDashes = false;
        var strokeBounds = GetStrokeBounds(bounds, stroke, matrix);
        if (!TryBegin(strokeBounds, view, out origin, out var toUnits, out var unitView, out var isTooLarge))
        {
            return !isTooLarge;
        }
        // A redraw moves the grid. Subtracting its origin can round a line onto the edge of the view.
        // Measure from the same corner of the stroke each time. Move only the outline to the grid.
        RectF64 whole = default;
        SizeF64 offset = default;
        if (stroke.DashArray is not null)
        {
            const double scale = TileBuilder.UnitsPerPixel;
            var corner = dashView.TopLeft;
            if (dashView.IsEmpty)
            {
                var box = strokeBounds.RoundOut();
                corner = new(Math.Max(0, box.Left) & _originMask, Math.Max(0, box.Top) & _originMask);
            }
            if (corner != origin)
            {
                offset = new(((double)corner.X - origin.X) * scale, ((double)corner.Y - origin.Y) * scale);
                toUnits = new(scale, 0, 0, scale, -scale * corner.X, -scale * corner.Y);
                unitView = unitView.Offset(-offset);
            }
            if (!dashView.IsEmpty)
            {
                whole = new(0, 0, ((double)dashView.Right - dashView.Left) * scale, ((double)dashView.Bottom - dashView.Top) * scale);
                unitView = RectF64.Intersect(unitView, whole);
            }
        }
        var sink = new Sink(_builder);
        HasTooManyDashes = !PathStroker.Stroke(verbs, points, stroke, matrix * toUnits, Tolerance, unitView, ref sink, whole, offset, Cancellation?.CheckPath);
        return _builder.End(FillRule.NonZero, isConvex: false, result);
    }

    /// <summary>Makes the tiles of a path or its stroke with sharp edges, which have the coverage 0 or 1.</summary>
    /// <param name="verbs">The verbs of the path.</param>
    /// <param name="points">The points of all verbs.</param>
    /// <param name="fillRule">What is inside, if there is no stroke.</param>
    /// <param name="stroke">How to draw its outline, or null to fill it.</param>
    /// <param name="matrix">Moves the points of the path to pixels. These are the ones of the target, or common edges do not fit exactly.</param>
    /// <param name="view">The pixels that get tiles. For a stroke, they end where <see cref="SharpEdges.GetPixels"/> says.</param>
    /// <param name="result">What gets the tiles.</param>
    /// <param name="origin">The pixel in the upper left corner of the first column and row of tiles.</param>
    /// <param name="dashView">The visible part of a dashed stroke on the whole target.</param>
    /// <returns><c>false</c> if the lines cross more rows, or the view has more pixels, than a <see cref="SharpTileBuilder"/> takes.</returns>
    public bool TryAddSharp(
        ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<PointF64> points, FillRule fillRule, in Stroke? stroke, Matrix3x2F64 matrix, Rect32 view, TileList result, out Point32 origin,
        Rect32 dashView = default)
    {
        HasTooManyDashes = false;
        origin = default;
        if (view.IsEmpty)
        {
            return true;
        }
        origin = new(view.Left & _originMask, view.Top & _originMask);
        if (!TryGetGrid(view, origin, out var columns, out var rows))
        {
            return false;
        }
        var sink = _sharpBuilder ??= new();
        if (!stroke.HasValue)
        {
            var grid = Rect32.FromSize(origin.X, origin.Y, columns * TileBuilder.TileSize, rows * TileBuilder.TileSize);
            sink.Begin(origin, columns, grid);
            PathFlattener.Flatten(verbs, points, matrix, SharpEdges.Tolerance, grid, ref sink, Cancellation?.CheckPath);
            return sink.End(fillRule, result, Cancellation);
        }
        sink.Begin(origin, columns, view);

        var pen = SharpEdges.WidenPen(stroke.GetValueOrDefault(), ref matrix, out var toPen);
        if (!toPen.IsIdentity)
        {
            var path = (_pathOfPen ??= new()).Clear().AddPath(verbs, points, toPen);
            verbs = path.Verbs;
            points = path.Points;
        }
        HasTooManyDashes = !PathStroker.Stroke(verbs, points, pen, matrix, SharpEdges.Tolerance, view, ref sink, dashView, check: Cancellation?.CheckPath);
        return sink.End(FillRule.NonZero, result, Cancellation);
    }

    private const double Tolerance = PathFlattener.DefaultToleranceValue * TileBuilder.UnitsPerPixel;

    // GeometryPath.IsConvex ignores what is smaller than 1e-12 of the path. Up to this many pixels, this is far less than a unit. In a larger path, it could be a
    // contour that overlaps itself in the view.
    private static bool IsConvex(GeometryPath path, RectF64 pixels) => Math.Max(pixels.Width, pixels.Height) <= 1 << 24 && path.IsConvex;

    private static readonly RectF64 s_everything = new(double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity);

    /// <summary>Gets a rectangle around the pixels of a stroke.</summary>
    /// <param name="bounds">A rectangle around its path.</param>
    /// <param name="stroke">The stroke.</param>
    /// <param name="matrix">Moves the points of the path to pixels.</param>
    /// <returns>The rectangle, which can be a little too large, because the outline has a tolerance.</returns>
    public static RectF64 GetStrokeBounds(RectF64 bounds, in Stroke stroke, in Matrix3x2F64 matrix)
        => matrix.TransformBounds(bounds.Inflate(stroke.GetReach(hasCorners: true))).Inflate(2 * PathFlattener.DefaultTolerance);

    private bool TryBegin(RectF64 bounds, Rect32 view, out Point32 origin, out Matrix3x2F64 toUnits, out RectF64 unitView, out bool isTooLarge, bool isOutsidePossible = false)
    {
        (origin, toUnits, unitView, isTooLarge) = (default, default, default, false);
        if (!bounds.IsFinite)
        {
            return false;
        }

        var pixels = Rect32.Intersect(bounds.RoundOut(), view);
        if (pixels.IsEmpty)
        {
            return false;
        }

        const int size = TileBuilder.TileSize;
        var first = new Point32(pixels.Left & _originMask, pixels.Top & _originMask);
        if (!TryGetGrid(pixels, first, out var columns, out var rows))
        {
            isTooLarge = true;
            return false;
        }

        origin = first;
        var grid = new RectF64(origin.X, origin.Y, origin.X + (double)columns * size, origin.Y + (double)rows * size);
        var isClipped = isOutsidePossible || !(bounds.Left >= grid.Left && bounds.Top >= grid.Top && bounds.Right <= grid.Right && bounds.Bottom <= grid.Bottom);
        const double scale = TileBuilder.UnitsPerPixel;
        toUnits = new(scale, 0, 0, scale, -scale * origin.X, -scale * origin.Y);

        // A place up to half a unit before the first tile is in it once it is rounded, so what is there must not count as outside.
        unitView = isClipped ? new(-1, -1, columns * size * scale, rows * size * scale) : s_everything;
        _builder.Begin(columns, rows, isClipped);
        return true;
    }

    // How many tiles there are from an origin to the end of some pixels. Returns false if these are too many.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryGetGrid(Rect32 pixels, Point32 origin, out int columns, out int rows)
    {
        const int size = TileBuilder.TileSize;
        // The distances are positive and can be as large as uint.MaxValue.
        columns = (int)((ulong)((long)pixels.Right - origin.X + size - 1) / size);
        rows = (int)((ulong)((long)pixels.Bottom - origin.Y + size - 1) / size);
        return columns <= TileBuilder.MaxColumns && rows <= TileBuilder.MaxColumns && (long)(columns + 2) * (rows + 1) <= TileBuilder.MaxCells;
    }

    private readonly struct Sink(TileBuilder builder) : ILineSink
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void BeginContour(PointF64 start) => builder.BeginContour(start);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void AddLines(scoped ReadOnlySpan<PointF64> points) => builder.AddLines(points);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void EndContour(bool isClosed) => builder.EndContour();
    }
}
