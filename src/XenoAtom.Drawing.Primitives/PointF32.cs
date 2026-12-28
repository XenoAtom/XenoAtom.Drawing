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

/// <summary>A position in two dimensions. Each coordinate is a <see cref="float"/>.</summary>
/// <remarks>It is the point of the device: coordinates in pixels, after the matrix. In memory, x comes first, then y, without a gap.</remarks>
[DebuggerDisplay("X = {X}, Y = {Y}")]
public readonly struct PointF32 : IEquatable<PointF32>, ISpanFormattable, ISpanParsable<PointF32>
{
    // One Vector2: see the study of the layouts in XenoAtom.Drawing.Benchmarks. Two fields take twice
    // the time in arrays, and at each call on Linux the JIT would join them in memory.
    private readonly Vector2 _value;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private PointF32(Vector2 value) => _value = value;

    /// <summary>Creates a point.</summary>
    /// <param name="x">The horizontal coordinate. It grows to the right.</param>
    /// <param name="y">The vertical coordinate. It grows to the bottom.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PointF32(float x, float y)
    {
        _value = new Vector2(x, y);
    }

    /// <summary>Gets the origin: 0, 0.</summary>
    public static PointF32 Zero => default;

    /// <summary>Gets the horizontal coordinate.</summary>
    public float X
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _value.X;
    }

    /// <summary>Gets the vertical coordinate.</summary>
    public float Y
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _value.Y;
    }

    /// <summary>Gets whether both numbers are finite: neither infinite nor <c>NaN</c>.</summary>
    public bool IsFinite
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            // The difference of an infinite number and itself is NaN.
            var zero = _value - _value;
            return VectorHelper.IsLowerTrue(Vector128.Equals(zero.AsVector128Unsafe(), Vector128<float>.Zero));
        }
    }

    /// <summary>Gets both numbers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Deconstruct(out float x, out float y)
    {
        x = X;
        y = Y;
    }

    /// <summary>Interpolates between two values in a straight line.</summary>
    /// <param name="from">The result for the amount 0.</param>
    /// <param name="to">The result for the amount 1.</param>
    /// <param name="amount">Where to look. Values outside of 0 to 1 continue the line.</param>
    /// <returns>The value. If the numbers and their difference are finite, it is exact at both ends, and when both values are equal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PointF32 Lerp(PointF32 from, PointF32 to, float amount)
    {
        // Computed from the nearer end: one formula alone would miss the other end by a rounding error.
        var difference = to._value - from._value;
        return new(amount < 0.5f ? from._value + difference * amount : to._value + difference * (amount - 1));
    }

    /// <summary>Computes the distance between two points.</summary>
    /// <remarks><see cref="SizeF32.LengthSquared"/> of their difference is faster, and enough to compare distances.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Distance(PointF32 left, PointF32 right) => (left - right).Length;

    /// <summary>Gets the smaller coordinates of two values, each one for itself. <c>NaN</c> stays <c>NaN</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PointF32 Min(PointF32 left, PointF32 right) => new(VectorHelper.Min(left._value.AsVector128Unsafe(), right._value.AsVector128Unsafe()).AsVector2());

    /// <summary>Gets the larger coordinates of two values, each one for itself. <c>NaN</c> stays <c>NaN</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PointF32 Max(PointF32 left, PointF32 right) => new(VectorHelper.Max(left._value.AsVector128Unsafe(), right._value.AsVector128Unsafe()).AsVector2());

    /// <summary>Compares this value with another one.</summary>
    /// <remarks>As for every number in .NET, a coordinate of <c>NaN</c> equals another one here, but not with the operator <c>==</c>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(PointF32 other) => VectorHelper.EqualsLowerOrNaN(_value.AsVector128Unsafe(), other._value.AsVector128Unsafe());

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is PointF32 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(X, Y);

    /// <summary>
    /// Returns the text of this value, such as <c>1.5, 2</c>. It is the same in every culture, and <see cref="Parse(string)"/> reads it.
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

    /// <summary>Reads a value from a text such as <c>1.5, 2</c>.</summary>
    /// <param name="s">Two numbers in the invariant culture, with a comma between them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static PointF32 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a value from a text such as <c>1.5, 2</c>.</summary>
    /// <param name="s">Two numbers in the invariant culture, with a comma between them.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static PointF32 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(PointF32), "x, y");
        }
        return result;
    }

    /// <summary>Reads a value from a text such as <c>1.5, 2</c>.</summary>
    /// <param name="s">Two numbers in the invariant culture, with a comma between them.</param>
    /// <param name="result">The value, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out PointF32 result)
    {
        Span<float> values = stackalloc float[2];
        var success = ValueText.TryParse(s, values);
        result = success ? new(values[0], values[1]) : default;
        return success;
    }

    static PointF32 IParsable<PointF32>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<PointF32>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out PointF32 result) => TryParse(s, out result);

    static PointF32 ISpanParsable<PointF32>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<PointF32>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out PointF32 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(PointF32 value, string? format) => ValueText.Format([value.X, value.Y], format);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(PointF32 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format) => ValueText.TryFormat([value.X, value.Y], destination, out charsWritten, format);

    /// <summary>Compares two values. Coordinates of <c>NaN</c> are never equal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(PointF32 left, PointF32 right) => left._value == right._value;

    /// <summary>Compares two values.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(PointF32 left, PointF32 right) => !(left == right);

    /// <summary>Moves a point by a vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PointF32 operator +(PointF32 left, SizeF32 right) => new(left._value + (Vector2)right);

    /// <summary>Moves a point back by a vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PointF32 operator -(PointF32 left, SizeF32 right) => new(left._value - (Vector2)right);

    /// <summary>Gets the vector from the right point to the left one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF32 operator -(PointF32 left, PointF32 right) => (SizeF32)(left._value - right._value);

    /// <summary>Scales a point, seen from the origin.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PointF32 operator *(PointF32 left, float right) => new(left._value * right);

    /// <summary>Divides a point, seen from the origin.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PointF32 operator /(PointF32 left, float right) => new(left._value / right);

    /// <summary>Gets the vector from the origin to a point.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator SizeF32(PointF32 value) => (SizeF32)value._value;

    /// <summary>Converts to <see cref="double"/>, without a loss.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator PointF64(PointF32 value) => new(Vector128.WidenLower(value._value.AsVector128Unsafe()));

    /// <summary>
    /// Converts to <see cref="int"/>. The digits after the point are cut off, a number that is too large becomes the largest or the smallest
    /// one, and <c>NaN</c> becomes 0.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Point32(PointF32 value)
    {
        var integers = Vector128.ConvertToInt32(value._value.AsVector128Unsafe());
        return new(integers.ToScalar(), integers.GetElement(1));
    }

    /// <summary>Converts to a <see cref="Vector2"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Vector2(PointF32 value) => value._value;

    /// <summary>Converts from a <see cref="Vector2"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator PointF32(Vector2 value) => new(value);
}
