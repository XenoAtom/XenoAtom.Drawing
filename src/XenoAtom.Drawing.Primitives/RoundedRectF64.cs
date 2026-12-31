// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>A rectangle with corners that are quarters of an ellipse, as in CSS. Each corner has its own radius.</summary>
/// <remarks>
/// A value is always valid. A radius that is negative or <c>NaN</c> is 0, and one with a side of 0 is a sharp corner. When corners are too
/// large to fit beside each other, all radii shrink by the same factor until they do: the rule of CSS. So a huge radius gives the shape of a
/// pill. Radii above 10³⁰⁰ count as equal.
/// </remarks>
[DebuggerDisplay("{Rect}, TopLeft = {TopLeftRadius}, TopRight = {TopRightRadius}, BottomRight = {BottomRightRadius}, BottomLeft = {BottomLeftRadius}")]
public readonly struct RoundedRectF64 : IEquatable<RoundedRectF64>, ISpanFormattable, ISpanParsable<RoundedRectF64>
{
    private readonly RectF64 _rect;
    private readonly SizeF64 _topLeft;
    private readonly SizeF64 _topRight;
    private readonly SizeF64 _bottomRight;
    private readonly SizeF64 _bottomLeft;

    /// <summary>Creates a rounded rectangle with four equal corners, each a quarter of a circle.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <param name="radius">The radius of all corners. At most half of the shorter side is used.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RoundedRectF64(RectF64 rect, double radius)
        : this(rect, new SizeF64(radius, radius))
    {
    }

    /// <summary>Creates a rounded rectangle with four equal corners, each a quarter of an ellipse.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <param name="radius">The horizontal and the vertical radius of all corners.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RoundedRectF64(RectF64 rect, SizeF64 radius)
    {
        _rect = rect;
        if (rect.IsEmpty || radius.IsEmpty)
        {
            return;
        }

        var half = rect.Size * 0.5;
        _topLeft = _topRight = _bottomRight = _bottomLeft = Vector128.GreaterThanAny(radius.Vector, half.Vector) ? Fit(radius, half) : radius;
    }

    /// <summary>Creates a rounded rectangle with a circular corner of its own size at each corner, in the order of CSS.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <param name="topLeft">The radius at the top left.</param>
    /// <param name="topRight">The radius at the top right.</param>
    /// <param name="bottomRight">The radius at the bottom right.</param>
    /// <param name="bottomLeft">The radius at the bottom left.</param>
    public RoundedRectF64(RectF64 rect, double topLeft, double topRight, double bottomRight, double bottomLeft)
        : this(rect, new SizeF64(topLeft, topLeft), new SizeF64(topRight, topRight), new SizeF64(bottomRight, bottomRight), new SizeF64(bottomLeft, bottomLeft))
    {
    }

    /// <summary>Creates a rounded rectangle with an elliptic corner of its own size at each corner, in the order of CSS.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <param name="topLeft">The horizontal and the vertical radius at the top left.</param>
    /// <param name="topRight">The horizontal and the vertical radius at the top right.</param>
    /// <param name="bottomRight">The horizontal and the vertical radius at the bottom right.</param>
    /// <param name="bottomLeft">The horizontal and the vertical radius at the bottom left.</param>
    public RoundedRectF64(RectF64 rect, SizeF64 topLeft, SizeF64 topRight, SizeF64 bottomRight, SizeF64 bottomLeft)
    {
        _rect = rect;
        if (rect.IsEmpty)
        {
            return;
        }

        // A corner without a width or a height is sharp. A radius beyond this limit is as good as infinite, and the sum of two still finite.
        const double limit = 1e300;
        topLeft = SizeF64.Min(SharpIfEmpty(topLeft), new(limit, limit));
        topRight = SizeF64.Min(SharpIfEmpty(topRight), new(limit, limit));
        bottomRight = SizeF64.Min(SharpIfEmpty(bottomRight), new(limit, limit));
        bottomLeft = SizeF64.Min(SharpIfEmpty(bottomLeft), new(limit, limit));

        // The longer sum of two radii for the horizontal and for the vertical sides.
        var size = rect.Size.Vector;
        var topAndLeft = topLeft.Vector + VectorHelper.Combine(topRight.Vector, bottomLeft.Vector);
        var bottomAndRight = VectorHelper.Combine(bottomLeft.Vector, topRight.Vector) + bottomRight.Vector;
        var sums = VectorHelper.Max(topAndLeft, bottomAndRight);

        // Radii that fill a side can be larger than it by the rounding errors of an earlier scale. They stay as they are: a shape that is
        // created again from its own radii is the same.
        const double tolerance = 1 + 1.0 / (1L << 49);
        if (Vector128.GreaterThanAny(sums, size * tolerance))
        {
            var factors = size / sums;
            var factor = VectorHelper.Min(factors.ToScalar(), factors.GetElement(1));
            topLeft *= factor;
            topRight *= factor;
            bottomRight *= factor;
            bottomLeft *= factor;
        }

        _topLeft = SharpIfEmpty(topLeft);
        _topRight = SharpIfEmpty(topRight);
        _bottomRight = SharpIfEmpty(bottomRight);
        _bottomLeft = SharpIfEmpty(bottomLeft);
    }

    /// <summary>Gets the rectangle around the shape.</summary>
    public RectF64 Rect => _rect;

    /// <summary>Gets whether the rectangle and all corner radii are finite: neither infinite nor <c>NaN</c>.</summary>
    public bool IsFinite => _rect.IsFinite && _topLeft.IsFinite && _topRight.IsFinite && _bottomRight.IsFinite && _bottomLeft.IsFinite;

    /// <summary>Gets the horizontal and the vertical radius at the top left.</summary>
    public SizeF64 TopLeftRadius => _topLeft;

    /// <summary>Gets the horizontal and the vertical radius at the top right.</summary>
    public SizeF64 TopRightRadius => _topRight;

    /// <summary>Gets the horizontal and the vertical radius at the bottom right.</summary>
    public SizeF64 BottomRightRadius => _bottomRight;

    /// <summary>Gets the horizontal and the vertical radius at the bottom left.</summary>
    public SizeF64 BottomLeftRadius => _bottomLeft;

    /// <summary>Gets whether the shape contains no point.</summary>
    public bool IsEmpty => _rect.IsEmpty;

    /// <summary>Gets whether all corners are sharp: the shape is <see cref="Rect"/>.</summary>
    public bool IsRect
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            var zero = Vector128<double>.Zero;
            return VectorHelper.IsAllTrue(Vector128.Equals(_topLeft.Vector, zero) & Vector128.Equals(_topRight.Vector, zero) & Vector128.Equals(_bottomRight.Vector, zero) & Vector128.Equals(_bottomLeft.Vector, zero));
        }
    }

    /// <summary>Gets whether all corners are equal: <see cref="TopLeftRadius"/> says everything.</summary>
    public bool HasUniformRadius
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => VectorHelper.IsAllTrue(Vector128.Equals(_topLeft.Vector, _topRight.Vector) & Vector128.Equals(_topLeft.Vector, _bottomRight.Vector) & Vector128.Equals(_topLeft.Vector, _bottomLeft.Vector));
    }

    /// <summary>Finds out whether a point is in the shape.</summary>
    /// <remarks>On straight edges, it is as for <see cref="RectF64.Contains(PointF64)"/>. Points on a round corner are in the shape.</remarks>
    public bool Contains(PointF64 point)
    {
        if (!_rect.Contains(point))
        {
            return false;
        }

        // The distance from each edge. Boxes of corners do not overlap, so at most one of them decides.
        var leftTop = (point - _rect.TopLeft).Vector;
        var rightBottom = (_rect.BottomRight - point).Vector;
        return IsInCorner(_topLeft, leftTop) && IsInCorner(_topRight, VectorHelper.Combine(rightBottom, leftTop))
            && IsInCorner(_bottomRight, rightBottom) && IsInCorner(_bottomLeft, VectorHelper.Combine(leftTop, rightBottom));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static bool IsInCorner(SizeF64 radius, Vector128<double> distance)
            => Vector128.GreaterThanOrEqualAny(distance, radius.Vector) || new SizeF64(Vector128<double>.One - distance / radius.Vector).LengthSquared <= 1;
    }

    /// <summary>Moves all edges to the outside. The radii of round corners grow with them, sharp corners stay sharp.</summary>
    /// <param name="amount">The distance. A negative one makes the shape smaller, as <see cref="Deflate(double)"/> does.</param>
    public RoundedRectF64 Inflate(double amount) => Inflate(new InsetsF64(amount));

    /// <summary>Moves each edge to the outside by its own distance. The radii of round corners grow with them, sharp corners stay sharp.</summary>
    public RoundedRectF64 Inflate(InsetsF64 insets) => new(
        _rect.Inflate(insets),
        Grow(_topLeft, insets.TopLeftVector),
        Grow(_topRight, VectorHelper.Combine(insets.BottomRightVector, insets.TopLeftVector)),
        Grow(_bottomRight, insets.BottomRightVector),
        Grow(_bottomLeft, VectorHelper.Combine(insets.TopLeftVector, insets.BottomRightVector)));

    /// <summary>Moves all edges to the inside. The radii shrink with them, down to a sharp corner. The shape is empty when nothing is left of it.</summary>
    /// <param name="amount">The distance. A negative one makes the shape larger, as <see cref="Inflate(double)"/> does.</param>
    public RoundedRectF64 Deflate(double amount) => Inflate(-amount);

    /// <summary>
    /// Moves each edge to the inside by its own distance. The radii shrink with them, down to a sharp corner: the inner side of a border in
    /// CSS.
    /// </summary>
    public RoundedRectF64 Deflate(InsetsF64 insets) => Inflate(insets * -1);

    /// <summary>Moves the shape.</summary>
    public RoundedRectF64 Offset(SizeF64 offset) => new(_rect.Offset(offset), _topLeft, _topRight, _bottomRight, _bottomLeft);

    /// <summary>Interpolates between two shapes, each edge and each radius in a straight line.</summary>
    /// <param name="from">The result for the amount 0.</param>
    /// <param name="to">The result for the amount 1.</param>
    /// <param name="amount">Where to look. Values outside of 0 to 1 continue the line.</param>
    /// <returns>The shape. If the numbers and their difference are finite, it is exact at both ends, and when both shapes are equal.</returns>
    public static RoundedRectF64 Lerp(in RoundedRectF64 from, in RoundedRectF64 to, double amount) => new(
        RectF64.Lerp(from._rect, to._rect, amount),
        SizeF64.Lerp(from._topLeft, to._topLeft, amount),
        SizeF64.Lerp(from._topRight, to._topRight, amount),
        SizeF64.Lerp(from._bottomRight, to._bottomRight, amount),
        SizeF64.Lerp(from._bottomLeft, to._bottomLeft, amount));

    /// <summary>Compares this shape with another one.</summary>
    /// <remarks>As for every number in .NET, an edge of <c>NaN</c> equals another one here, but not with the operator <c>==</c>.</remarks>
    public bool Equals(RoundedRectF64 other)
        => _rect.Equals(other._rect) && _topLeft.Equals(other._topLeft) && _topRight.Equals(other._topRight) && _bottomRight.Equals(other._bottomRight) && _bottomLeft.Equals(other._bottomLeft);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is RoundedRectF64 other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(_rect, _topLeft, _topRight, _bottomRight, _bottomLeft);

    /// <summary>
    /// Returns the text of this value, such as <c>0, 0, 40, 20, 5, 5, 5, 5, 0, 0, 0, 0</c>. It is the same in every culture, and <see cref="Parse(string)"/> reads it.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override string ToString() => ToString(this, null);

    /// <summary>Returns the text of this value, with a format for its numbers.</summary>
    /// <param name="format">A format for <see cref="double"/>, such as <c>F2</c>.</param>
    /// <param name="formatProvider">Ignored: the text is the same in every culture.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string ToString(string? format, IFormatProvider? formatProvider) => ToString(this, format);

    /// <summary>Writes the text of this value into a span.</summary>
    /// <param name="destination">Where to write the text.</param>
    /// <param name="charsWritten">The number of characters written.</param>
    /// <param name="format">A format for <see cref="double"/>, such as <c>F2</c>.</param>
    /// <param name="provider">Ignored: the text is the same in every culture.</param>
    /// <returns><c>false</c> if the span is too short.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
        => TryFormat(this, destination, out charsWritten, format);

    /// <summary>Reads a value from a text such as <c>0, 0, 40, 20, 5, 5, 5, 5, 0, 0, 0, 0</c>.</summary>
    /// <param name="s">Twelve numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static RoundedRectF64 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a value from a text such as <c>0, 0, 40, 20, 5, 5, 5, 5, 0, 0, 0, 0</c>.</summary>
    /// <param name="s">Twelve numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static RoundedRectF64 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(RoundedRectF64), "left, top, right, bottom, topLeft width, topLeft height, topRight width, topRight height, bottomRight width, bottomRight height, bottomLeft width, bottomLeft height");
        }
        return result;
    }

    /// <summary>Reads a value from a text such as <c>0, 0, 40, 20, 5, 5, 5, 5, 0, 0, 0, 0</c>.</summary>
    /// <param name="s">Twelve numbers in the invariant culture, with commas between them.</param>
    /// <param name="result">The value, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out RoundedRectF64 result)
    {
        Span<double> values = stackalloc double[12];
        var success = ValueText.TryParse(s, values);
        result = success ? new(new RectF64(values[0], values[1], values[2], values[3]), new SizeF64(values[4], values[5]), new SizeF64(values[6], values[7]), new SizeF64(values[8], values[9]), new SizeF64(values[10], values[11])) : default;
        return success;
    }

    static RoundedRectF64 IParsable<RoundedRectF64>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<RoundedRectF64>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out RoundedRectF64 result) => TryParse(s, out result);

    static RoundedRectF64 ISpanParsable<RoundedRectF64>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<RoundedRectF64>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out RoundedRectF64 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(RoundedRectF64 value, string? format) => ValueText.Format([value.Rect.Left, value.Rect.Top, value.Rect.Right, value.Rect.Bottom, value.TopLeftRadius.Width, value.TopLeftRadius.Height, value.TopRightRadius.Width, value.TopRightRadius.Height, value.BottomRightRadius.Width, value.BottomRightRadius.Height, value.BottomLeftRadius.Width, value.BottomLeftRadius.Height], format);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(RoundedRectF64 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format) => ValueText.TryFormat([value.Rect.Left, value.Rect.Top, value.Rect.Right, value.Rect.Bottom, value.TopLeftRadius.Width, value.TopLeftRadius.Height, value.TopRightRadius.Width, value.TopRightRadius.Height, value.BottomRightRadius.Width, value.BottomRightRadius.Height, value.BottomLeftRadius.Width, value.BottomLeftRadius.Height], destination, out charsWritten, format);

    // Both radii of a corner are 0, or none is.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static SizeF64 Grow(SizeF64 radius, Vector128<double> amount) => new(Vector128.AndNot(radius.Vector + amount, Vector128.Equals(radius.Vector, Vector128<double>.Zero)));

    // A corner with only one of the two radii is sharp, and all sharp corners are equal.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static SizeF64 SharpIfEmpty(SizeF64 radius)
    {
        var isPositive = Vector128.GreaterThan(radius.Vector, Vector128<double>.Zero);
        return new(radius.Vector & isPositive & VectorHelper.Swap(isPositive));
    }

    // Makes a radius smaller until it fits into half of a rectangle. As a call, it would keep the vectors of a loop on the stack, although it is rare.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static SizeF64 Fit(SizeF64 radius, SizeF64 half)
    {
        // The ratio needs no division by a tiny radius and no multiplication of an infinite one.
        var ratio = GetRatio(radius);
        return SharpIfEmpty(SizeF64.Min(half, new(half.Height / ratio, half.Width * ratio)));
    }

    // The height of a radius for a width of 1, also for radii that are infinite.
    private static double GetRatio(SizeF64 radius)
    {
        if (double.IsInfinity(radius.Width))
        {
            return double.IsInfinity(radius.Height) ? 1 : 0;
        }
        return radius.Height / radius.Width;
    }

    /// <summary>Compares two shapes. Edges of <c>NaN</c> are never equal.</summary>
    public static bool operator ==(in RoundedRectF64 left, in RoundedRectF64 right)
        => left._rect == right._rect && left._topLeft == right._topLeft && left._topRight == right._topRight && left._bottomRight == right._bottomRight && left._bottomLeft == right._bottomLeft;

    /// <summary>Compares two shapes.</summary>
    public static bool operator !=(in RoundedRectF64 left, in RoundedRectF64 right) => !(left == right);

    /// <summary>Gets a rectangle with sharp corners.</summary>
    public static implicit operator RoundedRectF64(RectF64 rect) => new(rect, 0.0);
}
