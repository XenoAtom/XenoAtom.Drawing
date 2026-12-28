// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>A rectangle with horizontal and vertical edges. Each edge is a <see cref="double"/>.</summary>
/// <remarks>
/// <para>
/// The left and the top edge belong to the rectangle, the right and the bottom edge do not. So two rectangles side by side share no point,
/// and a rectangle without a width or a height contains none: it is empty.
/// </para>
/// <para>
/// It stores its edges, not its size: rectangles that share an edge share the exact number. In memory, they are in the order left, top,
/// right, bottom, without a gap.
/// </para>
/// </remarks>
[DebuggerDisplay("Left = {Left}, Top = {Top}, Right = {Right}, Bottom = {Bottom}")]
public readonly struct RectF64 : IEquatable<RectF64>, ISpanFormattable, ISpanParsable<RectF64>
{
    // Two vectors: see the study of the layouts in XenoAtom.Drawing.Benchmarks. With four fields, the JIT keeps rectangles in memory
    // around calls, and an intersection takes twice the instructions.
    private readonly Vector128<double> _topLeft;
    private readonly Vector128<double> _bottomRight;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private RectF64(Vector128<double> topLeft, Vector128<double> bottomRight)
    {
        _topLeft = topLeft;
        _bottomRight = bottomRight;
    }

    /// <summary>Creates a rectangle from its edges.</summary>
    /// <param name="left">The horizontal coordinate of the left edge.</param>
    /// <param name="top">The vertical coordinate of the top edge.</param>
    /// <param name="right">The horizontal coordinate of the right edge, not the width.</param>
    /// <param name="bottom">The vertical coordinate of the bottom edge, not the height.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF64(double left, double top, double right, double bottom)
    {
        _topLeft = Vector128.Create(left, top);
        _bottomRight = Vector128.Create(right, bottom);
    }

    /// <summary>Creates a rectangle from two corners.</summary>
    /// <param name="topLeft">The corner at the left and the top.</param>
    /// <param name="bottomRight">The corner at the right and the bottom. <see cref="FromPoints(PointF64, PointF64)"/> takes corners in any order.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF64(PointF64 topLeft, PointF64 bottomRight)
    {
        _topLeft = topLeft.Vector;
        _bottomRight = bottomRight.Vector;
    }

    /// <summary>Creates a rectangle from a corner and a size.</summary>
    /// <param name="topLeft">The corner at the left and the top.</param>
    /// <param name="size">The width and the height.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF64(PointF64 topLeft, SizeF64 size)
        : this(topLeft, topLeft + size)
    {
    }

    /// <summary>Gets a rectangle that contains nothing: all its edges are 0.</summary>
    public static RectF64 Empty => default;

    /// <summary>Gets the horizontal coordinate of the left edge.</summary>
    public double Left
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _topLeft.ToScalar();
    }

    /// <summary>Gets the vertical coordinate of the top edge.</summary>
    public double Top
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _topLeft.GetElement(1);
    }

    /// <summary>Gets the horizontal coordinate of the right edge.</summary>
    public double Right
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _bottomRight.ToScalar();
    }

    /// <summary>Gets the vertical coordinate of the bottom edge.</summary>
    public double Bottom
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _bottomRight.GetElement(1);
    }

    /// <summary>Gets the width. It is negative when the right edge is at the left of the left one.</summary>
    public double Width
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Right - Left;
    }

    /// <summary>Gets the height. It is negative when the bottom edge is above the top one.</summary>
    public double Height
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Bottom - Top;
    }

    /// <summary>Gets the width and the height.</summary>
    public SizeF64 Size
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(_bottomRight - _topLeft);
    }

    /// <summary>Gets the corner at the left and the top.</summary>
    public PointF64 TopLeft
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(_topLeft);
    }

    /// <summary>Gets the corner at the right and the top.</summary>
    public PointF64 TopRight
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(Right, Top);
    }

    /// <summary>Gets the corner at the right and the bottom.</summary>
    public PointF64 BottomRight
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(_bottomRight);
    }

    /// <summary>Gets the corner at the left and the bottom.</summary>
    public PointF64 BottomLeft
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(Left, Bottom);
    }

    /// <summary>Gets the point in the middle.</summary>
    public PointF64 Center
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(_topLeft * 0.5 + _bottomRight * 0.5);
    }

    /// <summary>Gets whether all edges are finite: neither infinite nor <c>NaN</c>.</summary>
    public bool IsFinite
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            // The difference of an infinite number and itself is NaN.
            var zero = (_topLeft - _topLeft) + (_bottomRight - _bottomRight);
            return Vector128.EqualsAll(zero, Vector128<double>.Zero);
        }
    }

    /// <summary>
    /// Gets whether the rectangle contains no point: its right edge is not at the right of its left one, its bottom edge is not below its
    /// top one, or an edge is <c>NaN</c>.
    /// </summary>
    public bool IsEmpty
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => !Vector128.LessThanAll(_topLeft, _bottomRight);
    }

    /// <summary>Creates a rectangle from its position and its size.</summary>
    /// <param name="left">The horizontal coordinate of the left edge.</param>
    /// <param name="top">The vertical coordinate of the top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF64 FromSize(double left, double top, double width, double height) => new(left, top, left + width, top + height);

    /// <summary>Creates the smallest rectangle with two points as corners, which can be given in any order.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF64 FromPoints(PointF64 first, PointF64 second) => new(PointF64.Min(first, second), PointF64.Max(first, second));

    /// <summary>Gets the smallest rectangle around many points.</summary>
    /// <param name="points">The points.</param>
    /// <returns>
    /// The rectangle, or <see cref="Empty"/> if there are no points. Its right and its bottom edge go through the last points, so it is
    /// without a width or a height if all points are on a vertical or a horizontal line. If a coordinate is <c>NaN</c>, both edges in its
    /// direction are <c>NaN</c>.
    /// </returns>
    public static RectF64 FromPoints(ReadOnlySpan<PointF64> points) => points.IsEmpty ? default : PointKernels.GetBounds(points);

    /// <summary>Finds out whether a point is in the rectangle. Points on the left and the top edge are, on the right and the bottom edge not.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(PointF64 point)
    {
        var value = point.Vector;
        return VectorHelper.IsAllTrue(Vector128.LessThanOrEqual(_topLeft, value) & Vector128.LessThan(value, _bottomRight));
    }

    /// <summary>Finds out whether another rectangle is completely in this one. An empty one never is.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(RectF64 other) => VectorHelper.IsAllTrue(
        Vector128.LessThanOrEqual(_topLeft, other._topLeft)
        & Vector128.GreaterThanOrEqual(_bottomRight, other._bottomRight)
        & Vector128.LessThan(other._topLeft, other._bottomRight));

    /// <summary>Finds out whether two rectangles share a point. An empty one shares none, and neither do two that only touch.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IntersectsWith(RectF64 other) => VectorHelper.IsAllTrue(Overlap(this, other, out _, out _));

    /// <summary>Gets the part that two rectangles share.</summary>
    /// <returns>The shared rectangle, or <see cref="Empty"/> if they share no point.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF64 Intersect(RectF64 left, RectF64 right)
    {
        var isNotEmpty = Overlap(left, right, out var topLeft, out var bottomRight);
        isNotEmpty &= Vector128.Shuffle(isNotEmpty, Vector128.Create(1L, 0L));
        return new(topLeft & isNotEmpty, bottomRight & isNotEmpty);
    }

    /// <summary>Gets the smallest rectangle that contains two others. An empty one contains no point, so it adds nothing.</summary>
    /// <returns>The rectangle around both, or <see cref="Empty"/> if both are empty.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF64 Union(RectF64 left, RectF64 right)
    {
        if (right.IsEmpty)
        {
            return left.IsEmpty ? default : left;
        }

        // No edge is NaN here, so the fast minimum and maximum are exact.
        return left.IsEmpty ? right : new(Vector128.MinNative(left._topLeft, right._topLeft), Vector128.MaxNative(left._bottomRight, right._bottomRight));
    }

    /// <summary>Moves all edges to the outside.</summary>
    /// <param name="amount">The distance. A negative one makes the rectangle smaller, and empty when nothing is left of it.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF64 Inflate(double amount) => new(_topLeft - Vector128.Create(amount), _bottomRight + Vector128.Create(amount));

    /// <summary>Moves each edge to the outside by its own distance.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF64 Inflate(InsetsF64 insets) => new(_topLeft - insets.TopLeftVector, _bottomRight + insets.BottomRightVector);

    /// <summary>Moves all edges to the inside. The rectangle is empty when nothing is left of it.</summary>
    /// <param name="amount">The distance. A negative one makes the rectangle larger.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF64 Deflate(double amount) => new(_topLeft + Vector128.Create(amount), _bottomRight - Vector128.Create(amount));

    /// <summary>Moves each edge to the inside by its own distance. The rectangle is empty when nothing is left of it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF64 Deflate(InsetsF64 insets) => new(_topLeft + insets.TopLeftVector, _bottomRight - insets.BottomRightVector);

    /// <summary>Moves the rectangle.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF64 Offset(SizeF64 offset)
    {
        var vector = offset.Vector;
        return new(_topLeft + vector, _bottomRight + vector);
    }

    /// <summary>Gets the smallest rectangle of whole pixels that contains this one.</summary>
    /// <returns>
    /// The pixels that this rectangle touches, or <see cref="Rect32.Empty"/> if it is empty. Edges beyond ±2³⁰, about a billion pixels,
    /// are moved there, so that the width and the height always fit into an <see cref="int"/>.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Rect32 RoundOut()
    {
        if (IsEmpty)
        {
            return default;
        }

        var lower = Vector128.Create(-(double)(1 << 30));
        var upper = Vector128.Create((double)((1 << 30) - 1));
        var topLeft = Vector128.MinNative(Vector128.MaxNative(Vector128.Floor(_topLeft), lower), upper);
        var bottomRight = Vector128.MinNative(Vector128.MaxNative(Vector128.Ceiling(_bottomRight), lower), upper);

        // Added to this number, a whole number ends up in the lowest bits, as an integer.
        var toInteger = Vector128.Create((double)(3L << 51));
        return Rect32.FromEdges(Vector128.Narrow((topLeft + toInteger).AsInt64(), (bottomRight + toInteger).AsInt64()));
    }

    /// <summary>Moves each edge to the nearest border between two pixels. One in the middle of a pixel moves to the right or down.</summary>
    /// <remarks>
    /// Rectangles side by side stay side by side. So this puts the boxes of a user interface on whole pixels at any scale, and their edges stay sharp.
    /// </remarks>
    /// <returns>
    /// The pixels, or <see cref="Rect32.Empty"/> if this rectangle is empty or so narrow that both edges move to the same place. Edges beyond ±2³⁰ are moved
    /// there, as by <see cref="RoundOut"/>.
    /// </returns>
    /// <example>
    /// A box at a scale such as 1.25:
    /// <code>
    /// RectF64 pixels = (box * scaleOfTheScreen).Round();
    /// recorder.FillRect(pixels / scaleOfTheScreen, Colors.Teal);
    /// </code>
    /// </example>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Rect32 Round()
    {
        Vector128<double> topLeft = RoundHalvesUp(_topLeft), bottomRight = RoundHalvesUp(_bottomRight);
        return Vector128.LessThanAll(topLeft, bottomRight) ? new RectF64(topLeft, bottomRight).RoundOut() : default;

        // Not the floor of the number and 0.5: the largest number below 0.5 would become 1.
        static Vector128<double> RoundHalvesUp(Vector128<double> value)
        {
            var floor = Vector128.Floor(value);
            return floor + (Vector128.GreaterThanOrEqual(value - floor, Vector128.Create(0.5)) & Vector128.Create(1.0));
        }
    }

    /// <summary>Interpolates between two rectangles, each edge in a straight line.</summary>
    /// <param name="from">The result for the amount 0.</param>
    /// <param name="to">The result for the amount 1.</param>
    /// <param name="amount">Where to look. Values outside of 0 to 1 continue the line.</param>
    /// <returns>The rectangle. If the numbers and their difference are finite, it is exact at both ends, and when both rectangles are equal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF64 Lerp(RectF64 from, RectF64 to, double amount) => new(VectorHelper.Lerp(from._topLeft, to._topLeft, amount), VectorHelper.Lerp(from._bottomRight, to._bottomRight, amount));

    /// <summary>Compares the edges of this rectangle with those of another one.</summary>
    /// <remarks>As for every number in .NET, an edge of <c>NaN</c> equals another one here, but not with the operator <c>==</c>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(RectF64 other) => VectorHelper.EqualsAllOrNaN(_topLeft, other._topLeft) && VectorHelper.EqualsAllOrNaN(_bottomRight, other._bottomRight);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is RectF64 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(Left, Top, Right, Bottom);

    /// <summary>
    /// Returns the text of this value, such as <c>1.5, 2, 30, 40</c>. It is the same in every culture, and <see cref="Parse(string)"/> reads it.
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

    /// <summary>Reads a value from a text such as <c>1.5, 2, 30, 40</c>.</summary>
    /// <param name="s">Four numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static RectF64 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a value from a text such as <c>1.5, 2, 30, 40</c>.</summary>
    /// <param name="s">Four numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static RectF64 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(RectF64), "left, top, right, bottom");
        }
        return result;
    }

    /// <summary>Reads a value from a text such as <c>1.5, 2, 30, 40</c>.</summary>
    /// <param name="s">Four numbers in the invariant culture, with commas between them.</param>
    /// <param name="result">The value, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out RectF64 result)
    {
        Span<double> values = stackalloc double[4];
        var success = ValueText.TryParse(s, values);
        result = success ? new(values[0], values[1], values[2], values[3]) : default;
        return success;
    }

    static RectF64 IParsable<RectF64>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<RectF64>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out RectF64 result) => TryParse(s, out result);

    static RectF64 ISpanParsable<RectF64>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<RectF64>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out RectF64 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(RectF64 value, string? format) => ValueText.Format([value.Left, value.Top, value.Right, value.Bottom], format);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(RectF64 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format) => ValueText.TryFormat([value.Left, value.Top, value.Right, value.Bottom], destination, out charsWritten, format);

    // The edges of the part that both share, and where they are in order. The second and the third comparison are only there for NaN: the
    // fast minimum and maximum can lose it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<double> Overlap(RectF64 left, RectF64 right, out Vector128<double> topLeft, out Vector128<double> bottomRight)
    {
        topLeft = Vector128.MaxNative(left._topLeft, right._topLeft);
        bottomRight = Vector128.MinNative(left._bottomRight, right._bottomRight);
        return Vector128.LessThan(topLeft, bottomRight) & Vector128.LessThan(left._topLeft, left._bottomRight) & Vector128.LessThan(right._topLeft, right._bottomRight);
    }

    /// <summary>Compares the edges of two rectangles. Edges of <c>NaN</c> are never equal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(RectF64 left, RectF64 right) => VectorHelper.IsAllTrue(Vector128.Equals(left._topLeft, right._topLeft) & Vector128.Equals(left._bottomRight, right._bottomRight));

    /// <summary>Compares the edges of two rectangles.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(RectF64 left, RectF64 right) => !(left == right);

    /// <summary>Scales a rectangle, seen from the origin: its position changes too.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF64 operator *(RectF64 left, double right) => new(left._topLeft * right, left._bottomRight * right);

    /// <summary>Divides a rectangle, seen from the origin: its position changes too.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF64 operator /(RectF64 left, double right) => new(left._topLeft / right, left._bottomRight / right);

    /// <summary>Converts to <see cref="float"/>. Each edge becomes the nearest one, and an infinite one if it is too large.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator RectF32(RectF64 value) => RectF32.FromEdges(Vector128.Narrow(value._topLeft, value._bottomRight));

    /// <summary>
    /// Converts to <see cref="int"/>. The digits after the point are cut off, a number that is too large becomes the largest or the smallest
    /// one, and <c>NaN</c> becomes 0. <see cref="RoundOut"/> gives all pixels that the rectangle touches.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Rect32(RectF64 value) => Rect32.FromEdges(VectorHelper.JoinLower(VectorHelper.ToInt32(value._topLeft), VectorHelper.ToInt32(value._bottomRight)));

    internal Vector128<double> TopLeftVector => _topLeft;

    internal Vector128<double> BottomRightVector => _bottomRight;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static RectF64 FromEdges(Vector128<double> topLeft, Vector128<double> bottomRight) => new(topLeft, bottomRight);
}
