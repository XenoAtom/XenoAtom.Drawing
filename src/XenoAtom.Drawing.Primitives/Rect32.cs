// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>A rectangle with horizontal and vertical edges. Each edge is an <see cref="int"/>.</summary>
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
public readonly struct Rect32 : IEquatable<Rect32>, ISpanFormattable, ISpanParsable<Rect32>
{
    // One vector: left, top, right, bottom. See the study of the layouts in XenoAtom.Drawing.Benchmarks.
    private readonly Vector128<int> _edges;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Rect32(Vector128<int> edges) => _edges = edges;

    /// <summary>Creates a rectangle from its edges.</summary>
    /// <param name="left">The horizontal coordinate of the left edge.</param>
    /// <param name="top">The vertical coordinate of the top edge.</param>
    /// <param name="right">The horizontal coordinate of the right edge, not the width.</param>
    /// <param name="bottom">The vertical coordinate of the bottom edge, not the height.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Rect32(int left, int top, int right, int bottom)
    {
        _edges = Vector128.Create(left, top, right, bottom);
    }

    /// <summary>Creates a rectangle from two corners.</summary>
    /// <param name="topLeft">The corner at the left and the top.</param>
    /// <param name="bottomRight">The corner at the right and the bottom. <see cref="FromPoints"/> takes corners in any order.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Rect32(Point32 topLeft, Point32 bottomRight)
    {
        _edges = Vector128.Create(topLeft.X, topLeft.Y, bottomRight.X, bottomRight.Y);
    }

    /// <summary>Creates a rectangle from a corner and a size.</summary>
    /// <param name="topLeft">The corner at the left and the top.</param>
    /// <param name="size">The width and the height.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Rect32(Point32 topLeft, Size32 size)
        : this(topLeft, topLeft + size)
    {
    }

    /// <summary>Gets a rectangle that contains nothing: all its edges are 0.</summary>
    public static Rect32 Empty => default;

    /// <summary>Gets the horizontal coordinate of the left edge.</summary>
    public int Left
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _edges.ToScalar();
    }

    /// <summary>Gets the vertical coordinate of the top edge.</summary>
    public int Top
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _edges.GetElement(1);
    }

    /// <summary>Gets the horizontal coordinate of the right edge.</summary>
    public int Right
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _edges.GetElement(2);
    }

    /// <summary>Gets the vertical coordinate of the bottom edge.</summary>
    public int Bottom
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _edges.GetElement(3);
    }

    /// <summary>Gets the width. It is negative when the right edge is at the left of the left one.</summary>
    /// <remarks>It wraps around when it is larger than an <see cref="int"/>, as the subtraction of two numbers does.</remarks>
    public int Width
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Right - Left;
    }

    /// <summary>Gets the height. It is negative when the bottom edge is above the top one.</summary>
    /// <remarks>It wraps around when it is larger than an <see cref="int"/>, as the subtraction of two numbers does.</remarks>
    public int Height
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Bottom - Top;
    }

    /// <summary>Gets the width and the height.</summary>
    public Size32 Size
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            var size = VectorHelper.RepeatUpper(_edges) - _edges;
            return new(size.ToScalar(), size.GetElement(1));
        }
    }

    /// <summary>Gets the corner at the left and the top.</summary>
    public Point32 TopLeft
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(Left, Top);
    }

    /// <summary>Gets the corner at the right and the top.</summary>
    public Point32 TopRight
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(Right, Top);
    }

    /// <summary>Gets the corner at the right and the bottom.</summary>
    public Point32 BottomRight
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(Right, Bottom);
    }

    /// <summary>Gets the corner at the left and the bottom.</summary>
    public Point32 BottomLeft
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(Left, Bottom);
    }

    /// <summary>
    /// Gets whether the rectangle contains no point: its right edge is not at the right of its left one, its bottom edge is not below its
    /// top one.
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
    public static Rect32 FromSize(int left, int top, int width, int height) => new(left, top, left + width, top + height);

    /// <summary>Creates the smallest rectangle with two points as corners, which can be given in any order.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Rect32 FromPoints(Point32 first, Point32 second) => new(Point32.Min(first, second), Point32.Max(first, second));

    /// <summary>Finds out whether a point is in the rectangle. Points on the left and the top edge are, on the right and the bottom edge not.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(Point32 point)
    {
        // Left and top in the lower half, right and bottom in the upper one: a point is at the right side of all four edges.
        var value = Vector128.Create(point.X, point.Y, point.X, point.Y);
        var isInside = VectorHelper.Combine(Vector128.GreaterThanOrEqual(value, _edges), Vector128.LessThan(value, _edges));
        return VectorHelper.IsAllTrue(isInside);
    }

    /// <summary>Finds out whether another rectangle is completely in this one. An empty one never is.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(Rect32 other)
        => !other.IsEmpty && VectorHelper.IsAllTrue(VectorHelper.Combine(Vector128.LessThanOrEqual(_edges, other._edges), Vector128.GreaterThanOrEqual(_edges, other._edges)));

    /// <summary>Finds out whether two rectangles share a point. An empty one shares none, and neither do two that only touch.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IntersectsWith(Rect32 other) => VectorHelper.IsAllTrue(Overlap(this, other, out _));

    /// <summary>Gets the part that two rectangles share.</summary>
    /// <returns>The shared rectangle, or <see cref="Empty"/> if they share no point.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Rect32 Intersect(Rect32 left, Rect32 right)
    {
        var isNotEmpty = Overlap(left, right, out var edges);
        return VectorHelper.IsAllTrue(isNotEmpty) ? new(edges) : default;
    }

    /// <summary>Gets the smallest rectangle that contains two others. An empty one contains no point, so it adds nothing.</summary>
    /// <returns>The rectangle around both, or <see cref="Empty"/> if both are empty.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Rect32 Union(Rect32 left, Rect32 right)
    {
        if (right.IsEmpty)
        {
            return left.IsEmpty ? default : left;
        }

        return left.IsEmpty ? right : new(VectorHelper.Combine(Vector128.MinNative(left._edges, right._edges), Vector128.MaxNative(left._edges, right._edges)));
    }

    /// <summary>Moves all edges to the outside.</summary>
    /// <param name="amount">The distance. A negative one makes the rectangle smaller, and empty when nothing is left of it.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Rect32 Inflate(int amount) => new(_edges + Vector128.Create(-amount, -amount, amount, amount));

    /// <summary>Moves all edges to the inside.</summary>
    /// <param name="amount">The distance. A negative one makes the rectangle larger.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Rect32 Deflate(int amount) => Inflate(-amount);

    /// <summary>Moves the rectangle.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Rect32 Offset(Size32 offset)
    {
        return new(_edges + Vector128.Create(offset.Width, offset.Height, offset.Width, offset.Height));
    }

    /// <summary>Compares the edges of this rectangle with those of another one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Rect32 other) => Vector128.EqualsAll(_edges, other._edges);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is Rect32 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(Left, Top, Right, Bottom);

    /// <summary>
    /// Returns the text of this value, such as <c>1, 2, 30, 40</c>. It is the same in every culture, and <see cref="Parse(string)"/> reads it.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override string ToString() => ToString(this, null);

    /// <summary>Returns the text of this value, with a format for its numbers.</summary>
    /// <param name="format">A format for <see cref="int"/>, such as <c>D3</c>.</param>
    /// <param name="formatProvider">Ignored: the text is the same in every culture.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string ToString(string? format, IFormatProvider? formatProvider) => ToString(this, format);

    /// <summary>Writes the text of this value into a span.</summary>
    /// <param name="destination">Where to write the text.</param>
    /// <param name="charsWritten">The number of characters written.</param>
    /// <param name="format">A format for <see cref="int"/>, such as <c>D3</c>.</param>
    /// <param name="provider">Ignored: the text is the same in every culture.</param>
    /// <returns><c>false</c> if the span is too short.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
        => TryFormat(this, destination, out charsWritten, format);

    /// <summary>Reads a value from a text such as <c>1, 2, 30, 40</c>.</summary>
    /// <param name="s">Four numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static Rect32 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a value from a text such as <c>1, 2, 30, 40</c>.</summary>
    /// <param name="s">Four numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static Rect32 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(Rect32), "left, top, right, bottom");
        }
        return result;
    }

    /// <summary>Reads a value from a text such as <c>1, 2, 30, 40</c>.</summary>
    /// <param name="s">Four numbers in the invariant culture, with commas between them.</param>
    /// <param name="result">The value, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out Rect32 result)
    {
        Span<int> values = stackalloc int[4];
        var success = ValueText.TryParse(s, values);
        result = success ? new(values[0], values[1], values[2], values[3]) : default;
        return success;
    }

    static Rect32 IParsable<Rect32>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<Rect32>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Rect32 result) => TryParse(s, out result);

    static Rect32 ISpanParsable<Rect32>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<Rect32>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Rect32 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(Rect32 value, string? format) => ValueText.Format([value.Left, value.Top, value.Right, value.Bottom], format);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(Rect32 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format) => ValueText.TryFormat([value.Left, value.Top, value.Right, value.Bottom], destination, out charsWritten, format);

    // Whether left < right and top < bottom, in both halves.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> IsInOrder(Vector128<int> edges)
        => Vector128.LessThan(Vector128.Shuffle(edges, Vector128.Create(0, 1, 0, 1)), Vector128.Shuffle(edges, Vector128.Create(2, 3, 2, 3)));

    // The edges of the part that both share, and where they are in order.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Overlap(Rect32 left, Rect32 right, out Vector128<int> edges)
    {
        edges = VectorHelper.Combine(Vector128.Max(left._edges, right._edges), Vector128.Min(left._edges, right._edges));
        return IsInOrder(edges);
    }

    /// <summary>Compares the edges of two rectangles.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(Rect32 left, Rect32 right) => left.Equals(right);

    /// <summary>Compares the edges of two rectangles.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(Rect32 left, Rect32 right) => !(left == right);

    /// <summary>Converts to <see cref="double"/>, without a loss.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator RectF64(Rect32 value) => RectF64.FromEdges(VectorHelper.ToDouble(value._edges), VectorHelper.ToDouble(VectorHelper.RepeatUpper(value._edges)));

    /// <summary>Converts to <see cref="float"/>. Numbers above 16,777,216 can lose their last digits.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator RectF32(Rect32 value) => RectF32.FromEdges(Vector128.ConvertToSingle(value._edges));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Rect32 FromEdges(Vector128<int> edges) => new(edges);
}
