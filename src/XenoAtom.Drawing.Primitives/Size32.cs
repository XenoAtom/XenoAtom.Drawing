// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>A width and a height, and also the vector between two points. Each number is an <see cref="int"/>.</summary>
/// <remarks>It is a size in pixels. In memory, width comes first, then height, without a gap.</remarks>
[DebuggerDisplay("Width = {Width}, Height = {Height}")]
public readonly struct Size32 : IEquatable<Size32>, ISpanFormattable, ISpanParsable<Size32>
{
    // Two fields, computed one by one: see the study of the layouts in XenoAtom.Drawing.Benchmarks. They travel in one register.
    private readonly int _width;
    private readonly int _height;

    /// <summary>Creates a size.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Size32(int width, int height)
    {
        _width = width;
        _height = height;
    }

    /// <summary>Gets the size without width and height: 0, 0.</summary>
    public static Size32 Zero => default;

    /// <summary>Gets the width.</summary>
    public int Width => _width;

    /// <summary>Gets the height.</summary>
    public int Height => _height;

    /// <summary>Gets whether this size has no area: a side is zero or negative.</summary>
    /// <remarks>The way from one point to another can be empty here without being zero, such as a horizontal one. Compare it with <see cref="Zero"/>.</remarks>
    public bool IsEmpty
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => !(_width > 0 && _height > 0);
    }

    /// <summary>Gets both numbers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Deconstruct(out int width, out int height)
    {
        width = _width;
        height = _height;
    }

    /// <summary>Gets the smaller numbers of two values, each one for itself.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Size32 Min(Size32 left, Size32 right) => new(Math.Min(left._width, right._width), Math.Min(left._height, right._height));

    /// <summary>Gets the larger numbers of two values, each one for itself.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Size32 Max(Size32 left, Size32 right) => new(Math.Max(left._width, right._width), Math.Max(left._height, right._height));

    /// <summary>Compares this value with another one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Size32 other) => (_width == other._width) & (_height == other._height);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is Size32 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(_width, _height);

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
    public static Size32 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a value from a text such as <c>1, 2</c>.</summary>
    /// <param name="s">Two numbers in the invariant culture, with a comma between them.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static Size32 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(Size32), "width, height");
        }
        return result;
    }

    /// <summary>Reads a value from a text such as <c>1, 2</c>.</summary>
    /// <param name="s">Two numbers in the invariant culture, with a comma between them.</param>
    /// <param name="result">The value, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out Size32 result)
    {
        Span<int> values = stackalloc int[2];
        var success = ValueText.TryParse(s, values);
        result = success ? new(values[0], values[1]) : default;
        return success;
    }

    static Size32 IParsable<Size32>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<Size32>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Size32 result) => TryParse(s, out result);

    static Size32 ISpanParsable<Size32>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<Size32>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Size32 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(Size32 value, string? format) => ValueText.Format([value.Width, value.Height], format);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(Size32 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format) => ValueText.TryFormat([value.Width, value.Height], destination, out charsWritten, format);

    /// <summary>Compares two values.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(Size32 left, Size32 right) => left.Equals(right);

    /// <summary>Compares two values.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(Size32 left, Size32 right) => !(left == right);

    /// <summary>Adds two sizes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Size32 operator +(Size32 left, Size32 right) => new(left._width + right._width, left._height + right._height);

    /// <summary>Subtracts a size from another one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Size32 operator -(Size32 left, Size32 right) => new(left._width - right._width, left._height - right._height);

    /// <summary>Gets the opposite vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Size32 operator -(Size32 value) => new(-value._width, -value._height);

    /// <summary>Scales a size.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Size32 operator *(Size32 left, int right) => new(left._width * right, left._height * right);

    /// <summary>Gets the point that a vector reaches from the origin.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Point32(Size32 value) => new(value._width, value._height);

    /// <summary>Converts to <see cref="double"/>, without a loss.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator SizeF64(Size32 value) => new(value._width, value._height);

    /// <summary>Converts to <see cref="float"/>. Numbers above 16,777,216 can lose their last digits.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator SizeF32(Size32 value) => new(value._width, value._height);
}
