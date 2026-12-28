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

/// <summary>A width and a height, and also the vector between two points. Each number is a <see cref="float"/>.</summary>
/// <remarks>It is the size of the device: numbers in pixels, after the matrix. In memory, width comes first, then height, without a gap.</remarks>
[DebuggerDisplay("Width = {Width}, Height = {Height}")]
public readonly struct SizeF32 : IEquatable<SizeF32>, ISpanFormattable, ISpanParsable<SizeF32>
{
    // One Vector2: see the study of the layouts in XenoAtom.Drawing.Benchmarks. Two fields take twice
    // the time in arrays, and at each call on Linux the JIT would join them in memory.
    private readonly Vector2 _value;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private SizeF32(Vector2 value) => _value = value;

    /// <summary>Creates a size.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SizeF32(float width, float height)
    {
        _value = new Vector2(width, height);
    }

    /// <summary>Gets the size without width and height: 0, 0.</summary>
    public static SizeF32 Zero => default;

    /// <summary>Gets the width.</summary>
    public float Width
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _value.X;
    }

    /// <summary>Gets the height.</summary>
    public float Height
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _value.Y;
    }

    /// <summary>Gets whether this size has no area: a side is zero, negative or <c>NaN</c>.</summary>
    /// <remarks>The way from one point to another can be empty here without being zero, such as a horizontal one. Compare it with <see cref="Zero"/>.</remarks>
    public bool IsEmpty
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => !VectorHelper.IsLowerTrue(Vector128.GreaterThan(_value.AsVector128Unsafe(), Vector128<float>.Zero));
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

    /// <summary>Gets the length of the vector.</summary>
    /// <remarks>It is infinite if a number is larger than about 10¹⁹, because its square is.</remarks>
    public float Length
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => MathF.Sqrt(LengthSquared);
    }

    /// <summary>Gets the square of the length of the vector. It is faster than the length, and enough to compare two of them.</summary>
    public float LengthSquared
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Dot(this, this);
    }

    /// <summary>Gets both numbers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Deconstruct(out float width, out float height)
    {
        width = Width;
        height = Height;
    }

    /// <summary>Interpolates between two values in a straight line.</summary>
    /// <param name="from">The result for the amount 0.</param>
    /// <param name="to">The result for the amount 1.</param>
    /// <param name="amount">Where to look. Values outside of 0 to 1 continue the line.</param>
    /// <returns>The value. If the numbers and their difference are finite, it is exact at both ends, and when both values are equal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF32 Lerp(SizeF32 from, SizeF32 to, float amount)
    {
        // Computed from the nearer end: one formula alone would miss the other end by a rounding error.
        var difference = to._value - from._value;
        return new(amount < 0.5f ? from._value + difference * amount : to._value + difference * (amount - 1));
    }

    /// <summary>Computes the dot product of two vectors. It is zero when they are perpendicular.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Dot(SizeF32 left, SizeF32 right)
    {
        var products = left._value * right._value;
        return products.X + products.Y;
    }

    /// <summary>
    /// Computes the cross product of two vectors. It is zero when they are parallel, and positive when the second one is reached from the
    /// first one by a turn to the right on a screen, where <see cref="Height"/> grows to the bottom.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Cross(SizeF32 left, SizeF32 right) => left.Width * right.Height - left.Height * right.Width;

    /// <summary>Gets the smaller numbers of two values, each one for itself. <c>NaN</c> stays <c>NaN</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF32 Min(SizeF32 left, SizeF32 right) => new(VectorHelper.Min(left._value.AsVector128Unsafe(), right._value.AsVector128Unsafe()).AsVector2());

    /// <summary>Gets the larger numbers of two values, each one for itself. <c>NaN</c> stays <c>NaN</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF32 Max(SizeF32 left, SizeF32 right) => new(VectorHelper.Max(left._value.AsVector128Unsafe(), right._value.AsVector128Unsafe()).AsVector2());

    /// <summary>Compares this value with another one.</summary>
    /// <remarks>As for every number in .NET, a coordinate of <c>NaN</c> equals another one here, but not with the operator <c>==</c>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(SizeF32 other) => VectorHelper.EqualsLowerOrNaN(_value.AsVector128Unsafe(), other._value.AsVector128Unsafe());

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is SizeF32 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(Width, Height);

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
    public static SizeF32 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a value from a text such as <c>1.5, 2</c>.</summary>
    /// <param name="s">Two numbers in the invariant culture, with a comma between them.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static SizeF32 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(SizeF32), "width, height");
        }
        return result;
    }

    /// <summary>Reads a value from a text such as <c>1.5, 2</c>.</summary>
    /// <param name="s">Two numbers in the invariant culture, with a comma between them.</param>
    /// <param name="result">The value, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out SizeF32 result)
    {
        Span<float> values = stackalloc float[2];
        var success = ValueText.TryParse(s, values);
        result = success ? new(values[0], values[1]) : default;
        return success;
    }

    static SizeF32 IParsable<SizeF32>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<SizeF32>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out SizeF32 result) => TryParse(s, out result);

    static SizeF32 ISpanParsable<SizeF32>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<SizeF32>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out SizeF32 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(SizeF32 value, string? format) => ValueText.Format([value.Width, value.Height], format);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(SizeF32 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format) => ValueText.TryFormat([value.Width, value.Height], destination, out charsWritten, format);

    /// <summary>Compares two values. Coordinates of <c>NaN</c> are never equal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(SizeF32 left, SizeF32 right) => left._value == right._value;

    /// <summary>Compares two values.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(SizeF32 left, SizeF32 right) => !(left == right);

    /// <summary>Adds two sizes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF32 operator +(SizeF32 left, SizeF32 right) => new(left._value + right._value);

    /// <summary>Subtracts a size from another one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF32 operator -(SizeF32 left, SizeF32 right) => new(left._value - right._value);

    /// <summary>Gets the opposite vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF32 operator -(SizeF32 value) => new(-value._value);

    /// <summary>Scales a size.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF32 operator *(SizeF32 left, float right) => new(left._value * right);

    /// <summary>Divides a size.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF32 operator /(SizeF32 left, float right) => new(left._value / right);

    /// <summary>Gets the point that a vector reaches from the origin.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator PointF32(SizeF32 value) => (PointF32)value._value;

    /// <summary>Converts to <see cref="double"/>, without a loss.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator SizeF64(SizeF32 value) => new(Vector128.WidenLower(value._value.AsVector128Unsafe()));

    /// <summary>
    /// Converts to <see cref="int"/>. The digits after the point are cut off, a number that is too large becomes the largest or the smallest
    /// one, and <c>NaN</c> becomes 0.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Size32(SizeF32 value)
    {
        var integers = Vector128.ConvertToInt32(value._value.AsVector128Unsafe());
        return new(integers.ToScalar(), integers.GetElement(1));
    }

    /// <summary>Converts to a <see cref="Vector2"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Vector2(SizeF32 value) => value._value;

    /// <summary>Converts from a <see cref="Vector2"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator SizeF32(Vector2 value) => new(value);
}
