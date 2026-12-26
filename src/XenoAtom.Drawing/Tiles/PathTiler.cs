// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Makes the tiles of paths and strokes. One thread at a time can use it.</summary>
/// <remarks>
/// The tiles only depend on the shape and on where it is within a pixel: moved by whole pixels, the same shape gives the same tiles with
/// another origin, as long as the view does not cut it. This is not so if all shapes have one grid. But a curve gets the same lines then.
/// </remarks>
/// <param name="maxEdgesPerTile">A tile with more edges gets the coverage of its pixels in place of them.</param>
/// <param name="hasSharedGrid">
/// Whether the tiles of all shapes lie on one grid, which begins at the pixel (0, 0): each origin is a multiple of the size of a tile. Otherwise
/// the first tile begins where the shape begins.
/// </param>
internal sealed class PathTiler(int maxEdgesPerTile = TileBuilder.MaxEdgesPerTile, bool hasSharedGrid = false)
{
    private readonly TileBuilder _builder = new(maxEdgesPerTile);

    // Which bits of the first pixel the origin keeps.
    private readonly int _originMask = hasSharedGrid ? -TileBuilder.TileSize : -1;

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
        if (!TryBegin(matrix.TransformBounds(path.Bounds), view, out origin, out var toUnits, out var unitView, out var isTooLarge))
        {
            return !isTooLarge;
        }
        var sink = new Sink(_builder);
        PathFlattener.Flatten(path, matrix * toUnits, Tolerance, unitView, ref sink);
        return _builder.End(fillRule, path.IsConvex, result);
    }

    /// <summary>Makes the tiles of the inside of a path that is still in its builder.</summary>
    /// <param name="path">The path.</param>
    /// <param name="bounds">A rectangle around it.</param>
    /// <param name="isConvex">Whether it is known to be one contour without a dent.</param>
    /// <param name="fillRule">What is inside.</param>
    /// <param name="matrix">Moves the points of the path to pixels.</param>
    /// <param name="view">The pixels that somebody sees.</param>
    /// <param name="result">What gets the tiles.</param>
    /// <param name="origin">The pixel in the upper left corner of the first column and row of tiles.</param>
    /// <returns><c>false</c> if the path has more lines, or the view more pixels, than a <see cref="TileBuilder"/> takes.</returns>
    public bool TryAdd(PathBuilder path, RectF64 bounds, bool isConvex, FillRule fillRule, in Matrix3x2F64 matrix, Rect32 view, TileList result, out Point32 origin)
    {
        if (!TryBegin(matrix.TransformBounds(bounds), view, out origin, out var toUnits, out var unitView, out var isTooLarge))
        {
            return !isTooLarge;
        }
        var sink = new Sink(_builder);
        PathFlattener.Flatten(path, matrix * toUnits, Tolerance, unitView, ref sink);
        return _builder.End(fillRule, isConvex, result);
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
        PathFlattener.Flatten(outline, matrix * toUnits, GetGlyphTolerance(matrix) * TileBuilder.UnitsPerPixel, unitView, ref sink);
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
    {
        if (!TryBegin(GetStrokeBounds(path.Bounds, stroke, matrix), view, out origin, out var toUnits, out var unitView, out var isTooLarge))
        {
            return !isTooLarge;
        }
        var sink = new Sink(_builder);
        PathStroker.Stroke(path, stroke, matrix * toUnits, Tolerance, unitView, ref sink);
        return _builder.End(FillRule.NonZero, isConvex: false, result);
    }

    /// <summary>Makes the tiles of the stroke of a path that is still in its builder.</summary>
    /// <param name="path">The path.</param>
    /// <param name="bounds">A rectangle around the path, without the stroke.</param>
    /// <param name="stroke">How to draw its outline.</param>
    /// <param name="matrix">Moves the points of the path to pixels.</param>
    /// <param name="view">The pixels that somebody sees.</param>
    /// <param name="result">What gets the tiles.</param>
    /// <param name="origin">The pixel in the upper left corner of the first column and row of tiles.</param>
    /// <returns><c>false</c> if the outline has more lines, or the view more pixels, than a <see cref="TileBuilder"/> takes.</returns>
    public bool TryAdd(PathBuilder path, RectF64 bounds, in Stroke stroke, in Matrix3x2F64 matrix, Rect32 view, TileList result, out Point32 origin)
    {
        if (!TryBegin(GetStrokeBounds(bounds, stroke, matrix), view, out origin, out var toUnits, out var unitView, out var isTooLarge))
        {
            return !isTooLarge;
        }
        var sink = new Sink(_builder);
        PathStroker.Stroke(path, stroke, matrix * toUnits, Tolerance, unitView, ref sink);
        return _builder.End(FillRule.NonZero, isConvex: false, result);
    }

    private const double Tolerance = PathFlattener.DefaultTolerance * TileBuilder.UnitsPerPixel;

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
        long columns = ((long)pixels.Right - first.X + size - 1) / size, rows = ((long)pixels.Bottom - first.Y + size - 1) / size;
        if (columns > TileBuilder.MaxColumns || rows > TileBuilder.MaxColumns || (columns + 2) * (rows + 1) > TileBuilder.MaxCells)
        {
            isTooLarge = true;
            return false;
        }

        origin = first;
        var grid = new RectF64(origin.X, origin.Y, origin.X + (double)(columns * size), origin.Y + (double)(rows * size));
        var isClipped = isOutsidePossible || !(bounds.Left >= grid.Left && bounds.Top >= grid.Top && bounds.Right <= grid.Right && bounds.Bottom <= grid.Bottom);
        const double scale = TileBuilder.UnitsPerPixel;
        toUnits = new(scale, 0, 0, scale, -scale * origin.X, -scale * origin.Y);
        unitView = _originMask != -1 ? GetUnitView(bounds, view, origin, isOutsidePossible) : isClipped ? new(0, 0, columns * size * scale, rows * size * scale) : s_everything;
        _builder.Begin((int)columns, (int)rows, isClipped);
        return true;
    }

    // What the flattener sees with a shared grid: the tiles that a grid of its own would have, for all pixels for which it is worth to make tiles.
    // The lines of a curve depend on this, so they are the same with both grids.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static RectF64 GetUnitView(RectF64 bounds, Rect32 view, Point32 origin, bool isOutsidePossible)
    {
        const double size = TileBuilder.TileSize, scale = TileBuilder.UnitsPerPixel;
        var pixels = bounds.RoundOut();
        var region = GetRegion(pixels, Rect32.Intersect(pixels, view));
        double left = region.Left, top = region.Top;
        var grid = new RectF64(left, top, left + Math.Ceiling((region.Right - left) / size) * size, top + Math.Ceiling((region.Bottom - top) / size) * size);
        return !isOutsidePossible && bounds.Left >= grid.Left && bounds.Top >= grid.Top && bounds.Right <= grid.Right && bounds.Bottom <= grid.Bottom
            ? s_everything
            : new((grid.Left - origin.X) * scale, (grid.Top - origin.Y) * scale, (grid.Right - origin.X) * scale, (grid.Bottom - origin.Y) * scale);
    }

    /// <summary>Gets the pixels of a shape for which it is worth to make tiles, if they can be drawn again at another place.</summary>
    /// <remarks>The lines of a curve depend on it, so all renderers take this one.</remarks>
    /// <param name="bounds">All pixels of the shape.</param>
    /// <param name="visible">The ones that somebody can see.</param>
    public static Rect32 GetRegion(Rect32 bounds, Rect32 visible)
    {
        const int smallSize = 256, largeSize = 1 << 15, maxSize = 1 << 24;
        long width = (long)bounds.Right - bounds.Left, height = (long)bounds.Bottom - bounds.Top;
        if (width > maxSize || height > maxSize)
        {
            return visible;
        }
        if (width <= smallSize && height <= smallSize)
        {
            return bounds;
        }
        if (width * height <= 2 * ((long)visible.Width * visible.Height) && width <= largeSize && height <= largeSize)
        {
            return bounds;
        }

        // With a margin, so that a small move finds its tiles.
        int marginX = visible.Width / 4, marginY = visible.Height / 4;
        return Rect32.Intersect(bounds, new(visible.Left - marginX, visible.Top - marginY, visible.Right + marginX, visible.Bottom + marginY));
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
