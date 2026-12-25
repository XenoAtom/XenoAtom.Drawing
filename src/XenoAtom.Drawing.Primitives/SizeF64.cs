// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>A width and a height, and also the vector between two points. Each number is a <see cref="double"/>.</summary>
/// <remarks>As a vector, it can point to the left or to the top: its numbers are then negative. In memory, width comes first, then height, without a gap.</remarks>
[DebuggerDisplay("Width = {Width}, Height = {Height}")]
public readonly struct SizeF64 : IEquatable<SizeF64>, ISpanFormattable, ISpanParsable<SizeF64>
{
    // Two fields, computed one by one: see the study of the layouts in XenoAtom.Drawing.Benchmarks. A vector is only faster in arrays, and it goes
    // through memory at each call on x64.
    private readonly double _width;
    private readonly double _height;

    /// <summary>Creates a size.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SizeF64(double width, double height)
    {
        _width = width;
        _height = height;
    }

    /// <summary>Gets the size without width and height: 0, 0.</summary>
    public static SizeF64 Zero => default;

    /// <summary>Gets the width.</summary>
    public double Width => _width;

    /// <summary>Gets the height.</summary>
    public double Height => _height;

    /// <summary>Gets whether this size has no area: a side is zero, negative or <c>NaN</c>.</summary>
    /// <remarks>The way from one point to another can be empty here without being zero, such as a horizontal one. Compare it with <see cref="Zero"/>.</remarks>
    public bool IsEmpty
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => !(_width > 0 && _height > 0);
    }

    /// <summary>Gets whether both numbers are finite: neither infinite nor <c>NaN</c>.</summary>
    public bool IsFinite
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => double.IsFinite(_width) && double.IsFinite(_height);
    }

    /// <summary>Gets the length of the vector.</summary>
    /// <remarks>It is infinite if a number is larger than about 10¹⁵⁴, because its square is.</remarks>
    public double Length
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Math.Sqrt(LengthSquared);
    }

    /// <summary>Gets the square of the length of the vector. It is faster than the length, and enough to compare two of them.</summary>
    public double LengthSquared
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _width * _width + _height * _height;
    }

    /// <summary>Gets both numbers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Deconstruct(out double width, out double height)
    {
        width = _width;
        height = _height;
    }

    /// <summary>Interpolates between two values in a straight line.</summary>
    /// <param name="from">The result for the amount 0.</param>
    /// <param name="to">The result for the amount 1.</param>
    /// <param name="amount">Where to look. Values outside of 0 to 1 continue the line.</param>
    /// <returns>The value. If the numbers and their difference are finite, it is exact at both ends, and when both values are equal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 Lerp(SizeF64 from, SizeF64 to, double amount)
    {
        // Computed from the nearer end: one formula alone would miss the other end by a rounding error.
        var width = to._width - from._width;
        var height = to._height - from._height;
        if (amount < 0.5)
        {
            return new(from._width + width * amount, from._height + height * amount);
        }
        amount -= 1;
        return new(to._width + width * amount, to._height + height * amount);
    }

    /// <summary>Computes the dot product of two vectors. It is zero when they are perpendicular.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Dot(SizeF64 left, SizeF64 right) => left._width * right._width + left._height * right._height;

    /// <summary>
    /// Computes the cross product of two vectors. It is zero when they are parallel, and positive when the second one is reached from the
    /// first one by a turn to the right on a screen, where <see cref="Height"/> grows to the bottom.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Cross(SizeF64 left, SizeF64 right) => left._width * right._height - left._height * right._width;

    /// <summary>Gets the smaller numbers of two values, each one for itself. <c>NaN</c> stays <c>NaN</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 Min(SizeF64 left, SizeF64 right) => new(Math.Min(left._width, right._width), Math.Min(left._height, right._height));

    /// <summary>Gets the larger numbers of two values, each one for itself. <c>NaN</c> stays <c>NaN</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 Max(SizeF64 left, SizeF64 right) => new(Math.Max(left._width, right._width), Math.Max(left._height, right._height));

    /// <summary>Compares this value with another one.</summary>
    /// <remarks>As for every number in .NET, a coordinate of <c>NaN</c> equals another one here, but not with the operator <c>==</c>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(SizeF64 other) => _width.Equals(other._width) && _height.Equals(other._height);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is SizeF64 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(_width, _height);

    /// <summary>
    /// Returns the text of this value, such as <c>1.5, 2</c>. It is the same in every culture, and <see cref="Parse(string)"/> reads it.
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

    /// <summary>Reads a value from a text such as <c>1.5, 2</c>.</summary>
    /// <param name="s">Two numbers in the invariant culture, with a comma between them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static SizeF64 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a value from a text such as <c>1.5, 2</c>.</summary>
    /// <param name="s">Two numbers in the invariant culture, with a comma between them.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static SizeF64 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(SizeF64), "width, height");
        }
        return result;
    }

    /// <summary>Reads a value from a text such as <c>1.5, 2</c>.</summary>
    /// <param name="s">Two numbers in the invariant culture, with a comma between them.</param>
    /// <param name="result">The value, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out SizeF64 result)
    {
        Span<double> values = stackalloc double[2];
        var success = ValueText.TryParse(s, values);
        result = success ? new(values[0], values[1]) : default;
        return success;
    }

    static SizeF64 IParsable<SizeF64>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<SizeF64>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out SizeF64 result) => TryParse(s, out result);

    static SizeF64 ISpanParsable<SizeF64>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<SizeF64>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out SizeF64 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(SizeF64 value, string? format) => ValueText.Format([value.Width, value.Height], format);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(SizeF64 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format) => ValueText.TryFormat([value.Width, value.Height], destination, out charsWritten, format);

    /// <summary>Compares two values. Coordinates of <c>NaN</c> are never equal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(SizeF64 left, SizeF64 right) => left._width == right._width && left._height == right._height;

    /// <summary>Compares two values.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(SizeF64 left, SizeF64 right) => !(left == right);

    /// <summary>Adds two sizes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 operator +(SizeF64 left, SizeF64 right) => new(left._width + right._width, left._height + right._height);

    /// <summary>Subtracts a size from another one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 operator -(SizeF64 left, SizeF64 right) => new(left._width - right._width, left._height - right._height);

    /// <summary>Gets the opposite vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 operator -(SizeF64 value) => new(-value._width, -value._height);

    /// <summary>Scales a size.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 operator *(SizeF64 left, double right) => new(left._width * right, left._height * right);

    /// <summary>Divides a size.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 operator /(SizeF64 left, double right) => new(left._width / right, left._height / right);

    /// <summary>Gets the point that a vector reaches from the origin.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator PointF64(SizeF64 value) => new(value._width, value._height);

    /// <summary>Converts to <see cref="float"/>. Each number becomes the nearest one, and an infinite one if it is too large.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator SizeF32(SizeF64 value) => new((float)value._width, (float)value._height);

    /// <summary>
    /// Converts to <see cref="int"/>. The digits after the point are cut off, a number that is too large becomes the largest or the smallest
    /// one, and <c>NaN</c> becomes 0.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Size32(SizeF64 value) => new((int)value._width, (int)value._height);
}
