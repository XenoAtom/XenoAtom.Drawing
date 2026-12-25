// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>A position in two dimensions. Each coordinate is an <see cref="int"/>.</summary>
/// <remarks>It is the position of a pixel. In memory, x comes first, then y, without a gap.</remarks>
[DebuggerDisplay("X = {X}, Y = {Y}")]
public readonly struct Point32 : IEquatable<Point32>, ISpanFormattable, ISpanParsable<Point32>
{
    // Two fields, computed one by one: see the study of the layouts in XenoAtom.Drawing.Benchmarks. They travel in one register.
    private readonly int _x;
    private readonly int _y;

    /// <summary>Creates a point.</summary>
    /// <param name="x">The horizontal coordinate. It grows to the right.</param>
    /// <param name="y">The vertical coordinate. It grows to the bottom.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Point32(int x, int y)
    {
        _x = x;
        _y = y;
    }

    /// <summary>Gets the origin: 0, 0.</summary>
    public static Point32 Zero => default;

    /// <summary>Gets the horizontal coordinate.</summary>
    public int X => _x;

    /// <summary>Gets the vertical coordinate.</summary>
    public int Y => _y;

    /// <summary>Gets both numbers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Deconstruct(out int x, out int y)
    {
        x = _x;
        y = _y;
    }

    /// <summary>Gets the smaller coordinates of two values, each one for itself.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Point32 Min(Point32 left, Point32 right) => new(Math.Min(left._x, right._x), Math.Min(left._y, right._y));

    /// <summary>Gets the larger coordinates of two values, each one for itself.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Point32 Max(Point32 left, Point32 right) => new(Math.Max(left._x, right._x), Math.Max(left._y, right._y));

    /// <summary>Compares this value with another one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Point32 other) => (_x == other._x) & (_y == other._y);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is Point32 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(_x, _y);

    /// <summary>
    /// Returns the text of this value, such as <c>1, 2</c>. It is the same in every culture, and <see cref="Parse(string)"/> reads it.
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

    /// <summary>Reads a value from a text such as <c>1, 2</c>.</summary>
    /// <param name="s">Two numbers in the invariant culture, with a comma between them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static Point32 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a value from a text such as <c>1, 2</c>.</summary>
    /// <param name="s">Two numbers in the invariant culture, with a comma between them.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static Point32 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(Point32), "x, y");
        }
        return result;
    }

    /// <summary>Reads a value from a text such as <c>1, 2</c>.</summary>
    /// <param name="s">Two numbers in the invariant culture, with a comma between them.</param>
    /// <param name="result">The value, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out Point32 result)
    {
        Span<int> values = stackalloc int[2];
        var success = ValueText.TryParse(s, values);
        result = success ? new(values[0], values[1]) : default;
        return success;
    }

    static Point32 IParsable<Point32>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<Point32>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Point32 result) => TryParse(s, out result);

    static Point32 ISpanParsable<Point32>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<Point32>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Point32 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(Point32 value, string? format) => ValueText.Format([value.X, value.Y], format);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(Point32 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format) => ValueText.TryFormat([value.X, value.Y], destination, out charsWritten, format);

    /// <summary>Compares two values.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(Point32 left, Point32 right) => left.Equals(right);

    /// <summary>Compares two values.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(Point32 left, Point32 right) => !(left == right);

    /// <summary>Moves a point by a vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Point32 operator +(Point32 left, Size32 right) => new(left._x + right.Width, left._y + right.Height);

    /// <summary>Moves a point back by a vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Point32 operator -(Point32 left, Size32 right) => new(left._x - right.Width, left._y - right.Height);

    /// <summary>Gets the vector from the right point to the left one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Size32 operator -(Point32 left, Point32 right) => new(left._x - right._x, left._y - right._y);

    /// <summary>Scales a point, seen from the origin.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Point32 operator *(Point32 left, int right) => new(left._x * right, left._y * right);

    /// <summary>Gets the vector from the origin to a point.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Size32(Point32 value) => new(value._x, value._y);

    /// <summary>Converts to <see cref="double"/>, without a loss.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator PointF64(Point32 value) => new(value._x, value._y);

    /// <summary>Converts to <see cref="float"/>. Numbers above 16,777,216 can lose their last digits.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator PointF32(Point32 value) => new(value._x, value._y);
}
