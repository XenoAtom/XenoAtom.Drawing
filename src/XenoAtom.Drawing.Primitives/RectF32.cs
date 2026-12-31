// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>A rectangle with horizontal and vertical edges. Each edge is a <see cref="float"/>.</summary>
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
public readonly struct RectF32 : IEquatable<RectF32>, ISpanFormattable, ISpanParsable<RectF32>
{
    // One vector: left, top, right, bottom. See the study of the layouts in XenoAtom.Drawing.Benchmarks.
    private readonly Vector128<float> _edges;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private RectF32(Vector128<float> edges) => _edges = edges;

    /// <summary>Creates a rectangle from its edges.</summary>
    /// <param name="left">The horizontal coordinate of the left edge.</param>
    /// <param name="top">The vertical coordinate of the top edge.</param>
    /// <param name="right">The horizontal coordinate of the right edge, not the width.</param>
    /// <param name="bottom">The vertical coordinate of the bottom edge, not the height.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF32(float left, float top, float right, float bottom)
    {
        _edges = Vector128.Create(left, top, right, bottom);
    }

    /// <summary>Creates a rectangle from two corners.</summary>
    /// <param name="topLeft">The corner at the left and the top.</param>
    /// <param name="bottomRight">The corner at the right and the bottom. <see cref="FromPoints"/> takes corners in any order.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF32(PointF32 topLeft, PointF32 bottomRight)
    {
        _edges = VectorHelper.JoinLower(((Vector2)topLeft).AsVector128Unsafe(), ((Vector2)bottomRight).AsVector128Unsafe());
    }

    /// <summary>Creates a rectangle from a corner and a size.</summary>
    /// <param name="topLeft">The corner at the left and the top.</param>
    /// <param name="size">The width and the height.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF32(PointF32 topLeft, SizeF32 size)
        : this(topLeft, topLeft + size)
    {
    }

    /// <summary>Gets a rectangle that contains nothing: all its edges are 0.</summary>
    public static RectF32 Empty => default;

    /// <summary>Gets the horizontal coordinate of the left edge.</summary>
    public float Left
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _edges.ToScalar();
    }

    /// <summary>Gets the vertical coordinate of the top edge.</summary>
    public float Top
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _edges.GetElement(1);
    }

    /// <summary>Gets the horizontal coordinate of the right edge.</summary>
    public float Right
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _edges.GetElement(2);
    }

    /// <summary>Gets the vertical coordinate of the bottom edge.</summary>
    public float Bottom
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _edges.GetElement(3);
    }

    /// <summary>Gets the width. It is negative when the right edge is at the left of the left one.</summary>
    public float Width
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Right - Left;
    }

    /// <summary>Gets the height. It is negative when the bottom edge is above the top one.</summary>
    public float Height
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Bottom - Top;
    }

    /// <summary>Gets the width and the height.</summary>
    public SizeF32 Size
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (SizeF32)(VectorHelper.RepeatUpper(_edges) - _edges).AsVector2();
    }

    /// <summary>Gets the corner at the left and the top.</summary>
    public PointF32 TopLeft
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (PointF32)_edges.AsVector2();
    }

    /// <summary>Gets the corner at the right and the top.</summary>
    public PointF32 TopRight
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(Right, Top);
    }

    /// <summary>Gets the corner at the right and the bottom.</summary>
    public PointF32 BottomRight
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (PointF32)VectorHelper.RepeatUpper(_edges).AsVector2();
    }

    /// <summary>Gets the corner at the left and the bottom.</summary>
    public PointF32 BottomLeft
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(Left, Bottom);
    }

    /// <summary>Gets the point in the middle.</summary>
    public PointF32 Center
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            var half = _edges * 0.5f;
            return (PointF32)(half + VectorHelper.RepeatUpper(half)).AsVector2();
        }
    }

    /// <summary>Gets whether all edges are finite: neither infinite nor <c>NaN</c>.</summary>
    public bool IsFinite
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            // The difference of an infinite number and itself is NaN.
            return Vector128.EqualsAll(_edges - _edges, Vector128<float>.Zero);
        }
    }

    /// <summary>
    /// Gets whether the rectangle contains no point: its right edge is not at the right of its left one, its bottom edge is not below its
    /// top one, or an edge is <c>NaN</c>.
    /// </summary>
    public bool IsEmpty
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => !VectorHelper.IsLowerTrue(Vector128.LessThan(_edges, VectorHelper.RepeatUpper(_edges)));
    }

    /// <summary>Creates a rectangle from its position and its size.</summary>
    /// <param name="left">The horizontal coordinate of the left edge.</param>
    /// <param name="top">The vertical coordinate of the top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF32 FromSize(float left, float top, float width, float height) => new(left, top, left + width, top + height);

    /// <summary>Creates the smallest rectangle with two points as corners, which can be given in any order.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF32 FromPoints(PointF32 first, PointF32 second) => new(PointF32.Min(first, second), PointF32.Max(first, second));

    /// <summary>Finds out whether a point is in the rectangle. Points on the left and the top edge are, on the right and the bottom edge not.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(PointF32 point)
    {
        // Left and top in the lower half, right and bottom in the upper one: a point is at the right side of all four edges.
        var value = VectorHelper.JoinLower(((Vector2)point).AsVector128Unsafe(), ((Vector2)point).AsVector128Unsafe());
        var isInside = VectorHelper.Combine(Vector128.GreaterThanOrEqual(value, _edges), Vector128.LessThan(value, _edges));
        return VectorHelper.IsAllTrue(isInside);
    }

    /// <summary>Finds out whether another rectangle is completely in this one. An empty one never is.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(RectF32 other)
        => !other.IsEmpty && VectorHelper.IsAllTrue(VectorHelper.Combine(Vector128.LessThanOrEqual(_edges, other._edges), Vector128.GreaterThanOrEqual(_edges, other._edges)));

    /// <summary>Finds out whether two rectangles share a point. An empty one shares none, and neither do two that only touch.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IntersectsWith(RectF32 other) => VectorHelper.IsAllTrue(Overlap(this, other, out _));

    /// <summary>Gets the part that two rectangles share.</summary>
    /// <returns>The shared rectangle, or <see cref="Empty"/> if they share no point.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF32 Intersect(RectF32 left, RectF32 right)
    {
        var isNotEmpty = Overlap(left, right, out var edges);
        return VectorHelper.IsAllTrue(isNotEmpty) ? new(edges) : default;
    }

    /// <summary>Gets the smallest rectangle that contains two others. An empty one contains no point, so it adds nothing.</summary>
    /// <returns>The rectangle around both, or <see cref="Empty"/> if both are empty.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF32 Union(RectF32 left, RectF32 right)
    {
        if (right.IsEmpty)
        {
            return left.IsEmpty ? default : left;
        }

        // No edge is NaN here, so the fast minimum and maximum are exact.
        return left.IsEmpty ? right : new(VectorHelper.Combine(Vector128.MinNative(left._edges, right._edges), Vector128.MaxNative(left._edges, right._edges)));
    }

    /// <summary>Moves all edges to the outside.</summary>
    /// <param name="amount">The distance. A negative one makes the rectangle smaller, and empty when nothing is left of it.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF32 Inflate(float amount) => new(_edges + Vector128.Create(-amount, -amount, amount, amount));

    /// <summary>Moves all edges to the inside.</summary>
    /// <param name="amount">The distance. A negative one makes the rectangle larger.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF32 Deflate(float amount) => Inflate(-amount);

    /// <summary>Moves the rectangle.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF32 Offset(SizeF32 offset)
    {
        return new(_edges + VectorHelper.JoinLower(((Vector2)offset).AsVector128Unsafe(), ((Vector2)offset).AsVector128Unsafe()));
    }

    /// <summary>Gets the smallest rectangle of whole pixels that contains this one.</summary>
    /// <returns>
    /// The pixels that this rectangle touches, or <see cref="Rect32.Empty"/> if it is empty. Edges beyond ±2³⁰, about a billion pixels,
    /// are moved there, so that the width and the height always fit into an <see cref="int"/>.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Rect32 RoundOut()
    {
        return ((RectF64)this).RoundOut();
    }

    /// <summary>Interpolates between two rectangles, each edge in a straight line.</summary>
    /// <param name="from">The result for the amount 0.</param>
    /// <param name="to">The result for the amount 1.</param>
    /// <param name="amount">Where to look. Values outside of 0 to 1 continue the line.</param>
    /// <returns>The rectangle. If the numbers and their difference are finite, it is exact at both ends, and when both rectangles are equal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF32 Lerp(RectF32 from, RectF32 to, float amount) => new(VectorHelper.Lerp(from._edges, to._edges, amount));

    /// <summary>Compares the edges of this rectangle with those of another one.</summary>
    /// <remarks>As for every number in .NET, an edge of <c>NaN</c> equals another one here, but not with the operator <c>==</c>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(RectF32 other) => VectorHelper.EqualsAllOrNaN(_edges, other._edges);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is RectF32 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(Left, Top, Right, Bottom);

    /// <summary>
    /// Returns the text of this value, such as <c>1.5, 2, 30, 40</c>. It is the same in every culture, and <see cref="Parse(string)"/> reads it.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override string ToString() => ToString(this, null);

    /// <summary>Returns the text of this value, with a format for its numbers.</summary>
    /// <param name="format">A format for <see cref="float"/>, such as <c>F2</c>.</param>
    /// <param name="formatProvider">Ignored: the text is the same in every culture.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string ToString(string? format, IFormatProvider? formatProvider) => ToString(this, format);

    /// <summary>Writes the text of this value into a span.</summary>
    /// <param name="destination">Where to write the text.</param>
    /// <param name="charsWritten">The number of characters written.</param>
    /// <param name="format">A format for <see cref="float"/>, such as <c>F2</c>.</param>
    /// <param name="provider">Ignored: the text is the same in every culture.</param>
    /// <returns><c>false</c> if the span is too short.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
        => TryFormat(this, destination, out charsWritten, format);

    /// <summary>Reads a value from a text such as <c>1.5, 2, 30, 40</c>.</summary>
    /// <param name="s">Four numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static RectF32 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a value from a text such as <c>1.5, 2, 30, 40</c>.</summary>
    /// <param name="s">Four numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static RectF32 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(RectF32), "left, top, right, bottom");
        }
        return result;
    }

    /// <summary>Reads a value from a text such as <c>1.5, 2, 30, 40</c>.</summary>
    /// <param name="s">Four numbers in the invariant culture, with commas between them.</param>
    /// <param name="result">The value, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out RectF32 result)
    {
        Span<float> values = stackalloc float[4];
        var success = ValueText.TryParse(s, values);
        result = success ? new(values[0], values[1], values[2], values[3]) : default;
        return success;
    }

    static RectF32 IParsable<RectF32>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<RectF32>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out RectF32 result) => TryParse(s, out result);

    static RectF32 ISpanParsable<RectF32>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<RectF32>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out RectF32 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(RectF32 value, string? format) => ValueText.Format([value.Left, value.Top, value.Right, value.Bottom], format);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(RectF32 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format) => ValueText.TryFormat([value.Left, value.Top, value.Right, value.Bottom], destination, out charsWritten, format);

    // Whether left < right and top < bottom, in both halves.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> IsInOrder(Vector128<float> edges)
        => Vector128.LessThan(Vector128.Shuffle(edges, Vector128.Create(0, 1, 0, 1)), Vector128.Shuffle(edges, Vector128.Create(2, 3, 2, 3)));

    // The edges of the part that both share, and where they are in order.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Overlap(RectF32 left, RectF32 right, out Vector128<float> edges)
    {
        // The second and the third comparison are only there for NaN: the fast minimum and maximum can lose it.
        edges = VectorHelper.Combine(Vector128.MaxNative(left._edges, right._edges), Vector128.MinNative(left._edges, right._edges));
        return IsInOrder(edges) & IsInOrder(left._edges) & IsInOrder(right._edges);
    }

    /// <summary>Compares the edges of two rectangles. Edges of <c>NaN</c> are never equal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(RectF32 left, RectF32 right) => Vector128.EqualsAll(left._edges, right._edges);

    /// <summary>Compares the edges of two rectangles.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(RectF32 left, RectF32 right) => !(left == right);

    /// <summary>Scales a rectangle, seen from the origin: its position changes too.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF32 operator *(RectF32 left, float right) => new(left._edges * right);

    /// <summary>Divides a rectangle, seen from the origin: its position changes too.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RectF32 operator /(RectF32 left, float right) => new(left._edges / right);

    /// <summary>Converts to <see cref="double"/>, without a loss.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator RectF64(RectF32 value)
    {
        var (topLeft, bottomRight) = Vector128.Widen(value._edges);
        return RectF64.FromEdges(topLeft, bottomRight);
    }

    /// <summary>
    /// Converts to <see cref="int"/>. The digits after the point are cut off, a number that is too large becomes the largest or the smallest
    /// one, and <c>NaN</c> becomes 0. <see cref="RoundOut"/> gives all pixels that the rectangle touches.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Rect32(RectF32 value) => Rect32.FromEdges(Vector128.ConvertToInt32(value._edges));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static RectF32 FromEdges(Vector128<float> edges) => new(edges);
}
