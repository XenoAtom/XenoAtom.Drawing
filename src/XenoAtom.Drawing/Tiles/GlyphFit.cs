// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>
/// Moves the heights of small letters to whole pixels, so that the edges at the top of an x or an H are sharp. Only heights change, so the
/// letters keep their widths and distances. The default value changes nothing.
/// </summary>
/// <remarks>
/// <para>
/// The baseline is on a whole pixel already. Three heights are moved: the baseline with the round letters that go a little below it, and in the
/// same way the height of x and the one of H. What is between two of them is stretched, and what is above the last one is moved with it.
/// </para>
/// <para>
/// Fonts for other scripts have an x too, and most of their glyphs have other heights. So a glyph only changes if one of its contours reaches from
/// the baseline or below up to the x or above, and has exactly one of these heights at one of its ends. A height only counts if the glyph has a
/// top or a level line there.
/// </para>
/// <para>
/// Variable fonts build letters of pieces that overlap, such as an I of a stem and two bars, where no piece reaches from one end to the other. So
/// a contour that ends inside a bar reaches as far as this bar, if a letter then goes from the baseline to one of the two heights. Contours that
/// are only near each other, as in Chinese characters, do not count.
/// </para>
/// </remarks>
internal readonly struct GlyphFit
{
    /// <summary>The size of a font in pixels up to which nothing changes. Nobody reads such a text, but its weight matters when a page is small.</summary>
    public const double MinSize = 4;

    /// <summary>The size of a font in pixels from which on nothing changes.</summary>
    public const double MaxSize = 20;

    // Between these sizes, the heights are on whole pixels. Beyond them, the change gets smaller, or a text that grows would jump.
    private const double MinFullSize = 8;
    private const double MaxFullSize = 14;

    // As parts of the size: how far round letters go beyond the flat ones, and how much two flat ones differ.
    private const double Overshoot = 0.022;
    private const double Tolerance = 0.004;

    private readonly double _x;
    private readonly double _cap;
    private readonly double _fittedX;
    private readonly double _fittedCap;

    // How much of the overshoot is left.
    private readonly double _roundness;

    /// <summary>Creates what fits the glyphs of a font.</summary>
    /// <param name="source">What gives the glyphs.</param>
    /// <param name="size">The size of the font in pixels.</param>
    public GlyphFit(GlyphSource source, double size) : this(source.XHeightEm, source.CapHeightEm, size)
    {
    }

    /// <summary>Creates what fits the glyphs of a font with these heights.</summary>
    /// <param name="xHeight">The height of an x, as a part of the size, or 0 if the font does not say it.</param>
    /// <param name="capHeight">The height of an H, or 0.</param>
    /// <param name="size">The size of the font in pixels.</param>
    public GlyphFit(double xHeight, double capHeight, double size)
    {
        if (!(size > MinSize && size < MaxSize && xHeight is > 4 * Overshoot and < 2))
        {
            return;
        }
        var strength = Math.Min(Math.Min((size - MinSize) / (MinFullSize - MinSize), (MaxSize - size) / (MaxSize - MaxFullSize)), 1);
        _roundness = 1 - strength;

        // A larger x is easier to read, so it is rounded up more often.
        var pixels = Math.Max(Math.Floor(xHeight * size + 0.6), 1);
        _x = xHeight;
        _fittedX = xHeight + (pixels / size - xHeight) * strength;
        if (capHeight > xHeight + 2 * Overshoot && capHeight < 2)
        {
            _cap = capHeight;
            _fittedCap = capHeight + (Math.Max(Math.Round(capHeight * size), pixels) / size - capHeight) * strength;
        }
    }

    /// <summary>Gets whether no glyph changes.</summary>
    public bool IsNone => _x == 0;

    /// <summary>Gets the bounds of a glyph after <see cref="TryFit"/>. They may be larger than needed.</summary>
    /// <param name="bounds">The bounds before.</param>
    public RectF64 GetBounds(RectF64 bounds)
    {
        if (IsNone || bounds.IsEmpty)
        {
            return bounds;
        }

        // The highest point stays the highest one, and only the outline says which heights the glyph has.
        var top = -bounds.Top;
        return new(bounds.Left, -Math.Max(top, Math.Max(Move(top, _x, _fittedX, _roundness), Move(top, _cap, _fittedCap, _roundness))), bounds.Right, bounds.Bottom);

        static double Move(double top, double from, double to, double roundness)
        {
            // Without this, a rounding error would add a row of pixels to most letters.
            const double margin = 1e-9;
            return top < from - Tolerance ? top : to - margin + Math.Clamp(top - from, 0, Overshoot) * roundness + Math.Max(top - from - Overshoot, 0);
        }
    }

    /// <summary>Fits a glyph.</summary>
    /// <param name="outline">Its outline, in the space of the glyph.</param>
    /// <param name="result">Gets the new outline, as lines.</param>
    /// <returns><c>false</c> if the glyph stays as it is. Then, the result is empty.</returns>
    public bool TryFit(PathBuilder outline, PathBuilder result)
    {
        // Much less than a pixel
        const double tolerance = 0.002;
        result.Clear();
        if (IsNone)
        {
            return false;
        }
        var finder = new HeightFinder(_x, _cap);
        PathFlattener.Flatten(outline, Matrix3x2F64.Identity, tolerance, ref finder);
        if (!finder.IsLetter || !(finder.HasX || finder.HasCap))
        {
            return false;
        }

        var sink = new FittingSink(result, Overshoot * _roundness);
        sink.AddHeight(0, 0, isBelow: true);
        if (finder.HasX)
        {
            sink.AddHeight(_x, _fittedX);
        }
        if (finder.HasCap)
        {
            sink.AddHeight(_cap, _fittedCap);
        }
        PathFlattener.Flatten(outline, Matrix3x2F64.Identity, tolerance, ref sink);
        return true;
    }

    /// <summary>Finds which heights a glyph has.</summary>
    private struct HeightFinder(double x, double cap) : ILineSink
    {
        // Letters have few pieces. In a glyph with more of them, none are joined, or their order would matter.
        private const int MaxPieces = 8;

        // How much of its rectangle a bar fills at least. An ellipse fills 0.785 of it, and a long level bar nearly all, also with round corners or a
        // slant. A stem with a slant fills less, so it is no bar.
        private const double BarFill = 0.85;

        private PointF64 _start;
        private PointF64 _last;
        private double _left;
        private double _right;
        private double _bottom;
        private double _top;
        private double _bottomLeft;
        private double _bottomRight;
        private double _topLeft;
        private double _topRight;
        private double _area;
        private bool _hasDirection;
        private bool _fallsFirst;
        private bool _isRising;
        private bool _hasLetterContour;
        private Pieces _pieces;
        private int _pieceCount;

        public bool HasX;
        public bool HasCap;

        /// <summary>Gets whether a contour, with the bars at its ends, reaches from the baseline up to the x. This is known after the last contour.</summary>
        public readonly bool IsLetter
        {
            get
            {
                if (_hasLetterContour || _pieceCount > MaxPieces)
                {
                    return _hasLetterContour;
                }
                ReadOnlySpan<Piece> pieces = _pieces[.._pieceCount];
                foreach (ref readonly var piece in pieces)
                {
                    var (bottom, top) = (piece.Bottom, piece.Top);
                    foreach (ref readonly var bar in pieces)
                    {
                        if (bar.IsBar && bar.Contains(piece.BottomX, piece.Bottom))
                        {
                            bottom = Math.Min(bottom, bar.Bottom);
                        }
                        if (bar.IsBar && bar.Contains(piece.TopX, piece.Top))
                        {
                            top = Math.Max(top, bar.Top);
                        }
                    }

                    // Strokes of Chinese characters end in bars too, but few of them have these heights at both ends.
                    if (bottom <= Tolerance && bottom >= -Overshoot - Tolerance && (IsAt(top, x) || IsAt(top, cap)))
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        public void BeginContour(PointF64 start)
        {
            _start = _last = start;
            _left = _right = _bottomLeft = _bottomRight = _topLeft = _topRight = start.X;
            _area = 0;
            _bottom = _top = -start.Y;
            (_hasDirection, _fallsFirst, _isRising) = (false, false, false);
        }

        public void AddLines(scoped ReadOnlySpan<PointF64> points)
        {
            foreach (var point in points)
            {
                Add(point);
            }
        }

        public void EndContour(bool isClosed)
        {
            Add(_start);
            if (!_hasDirection)
            {
                return;
            }

            // The start can be a top too, also when the first lines are level.
            if (_isRising && _fallsFirst)
            {
                AddTop(-_start.Y);
            }
            _hasLetterContour |= IsLetterFrom(_bottom, _top);
            if (_hasLetterContour)
            {
                return;
            }
            if (_pieceCount < MaxPieces)
            {
                var area = Math.Abs(_area);
                var isBar = area > 0 && area >= BarFill * (_right - _left) * (_top - _bottom);
                _pieces[_pieceCount] = new(_left, _bottom, _right, _top, (_bottomLeft + _bottomRight) / 2, (_topLeft + _topRight) / 2, isBar);
            }
            _pieceCount++;
        }

        private readonly bool IsLetterFrom(double bottom, double top)
            => bottom <= Tolerance && top >= x - Tolerance && (bottom >= -Overshoot - Tolerance || IsAt(top, x) || IsAt(top, cap));

        private void Add(PointF64 point)
        {
            double height = -point.Y, change = height + _last.Y, width = Math.Abs(point.X - _last.X);
            if ((change < 0 && _isRising) || (width > 0.05 && Math.Abs(change) < width * 0.1))
            {
                AddTop(-_last.Y);
            }
            if (!_hasDirection && change != 0)
            {
                (_hasDirection, _fallsFirst) = (true, change < 0);
            }
            _isRising = change > 0 || (change == 0 && _isRising);
            _left = Math.Min(_left, point.X);
            _right = Math.Max(_right, point.X);
            if (height <= _bottom)
            {
                (_bottomLeft, _bottomRight) = height < _bottom ? (point.X, point.X) : (Math.Min(_bottomLeft, point.X), Math.Max(_bottomRight, point.X));
                _bottom = height;
            }
            if (height >= _top)
            {
                (_topLeft, _topRight) = height > _top ? (point.X, point.X) : (Math.Min(_topLeft, point.X), Math.Max(_topRight, point.X));
                _top = height;
            }
            _area += (point.X - _last.X) * (height - _last.Y) / 2;
            _last = point;
        }

        private void AddTop(double height)
        {
            HasX |= IsAt(height, x);
            HasCap |= IsAt(height, cap);
        }

        private static bool IsAt(double height, double expected) => expected > 0 && height >= expected - Tolerance && height <= expected + Overshoot + Tolerance;

        /// <summary>The rectangle of a contour, with the middle of its lower and its upper end. Its heights go up.</summary>
        private readonly record struct Piece(double Left, double Bottom, double Right, double Top, double BottomX, double TopX, bool IsBar)
        {
            public bool Contains(double x, double height) => x >= Left && x <= Right && height >= Bottom && height <= Top;
        }

        [InlineArray(MaxPieces)]
        private struct Pieces
        {
            private Piece _first;
        }
    }

    /// <summary>Moves the heights of lines.</summary>
    private ref struct FittingSink(PathBuilder result, double overshoot) : ILineSink
    {
        private Heights _from;
        private Heights _to;
        private int _count;

        /// <summary>Adds a height with its place. They come from the lowest to the highest one.</summary>
        public void AddHeight(double from, double to, bool isBelow = false)
        {
            // Round letters go beyond it. With the full strength, they end at the same place.
            (_from[_count], _to[_count]) = isBelow ? (from - Overshoot, to - overshoot) : (from, to);
            (_from[_count + 1], _to[_count + 1]) = isBelow ? (from, to) : (from + Overshoot, to + overshoot);
            _count += 2;
        }

        public readonly void BeginContour(PointF64 start) => ((ILineSink)result).BeginContour(Move(start));

        public readonly void AddLines(scoped ReadOnlySpan<PointF64> points)
        {
            foreach (var point in points)
            {
                result.LineTo(Move(point));
            }
        }

        public readonly void EndContour(bool isClosed) => result.Close();

        private readonly PointF64 Move(PointF64 point)
        {
            var height = -point.Y;
            if (height <= _from[0])
            {
                return new(point.X, -(height + _to[0] - _from[0]));
            }
            for (var i = 1; i < _count; i++)
            {
                if (height <= _from[i])
                {
                    return new(point.X, -(_to[i - 1] + (height - _from[i - 1]) * (_to[i] - _to[i - 1]) / (_from[i] - _from[i - 1])));
                }
            }
            return new(point.X, -(height + _to[_count - 1] - _from[_count - 1]));
        }
    }

    [InlineArray(6)]
    private struct Heights
    {
        private double _first;
    }
}
