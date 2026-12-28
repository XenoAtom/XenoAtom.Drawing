// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>A width and a height, and also the vector between two points. Each number is a <see cref="double"/>.</summary>
/// <remarks>
/// <para>As a vector, it can point to the left or to the top: its numbers are then negative. In memory, width comes first, then height, without a gap.</para>
/// <para>
/// Give a native function a pointer to it, or both numbers, but not the size by value: .NET passes it in one vector register, and a struct of
/// two <c>double</c> in C is not there. In a struct, it starts at a multiple of 16 bytes, so there can be a gap before it.
/// </para>
/// </remarks>
[DebuggerDisplay("Width = {Width}, Height = {Height}")]
public readonly struct SizeF64 : IEquatable<SizeF64>, ISpanFormattable, ISpanParsable<SizeF64>
{
    // One vector: see the study of the layouts in XenoAtom.Drawing.Benchmarks.
    internal readonly Vector128<double> Vector;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal SizeF64(Vector128<double> vector) => Vector = vector;

    /// <summary>Creates a size.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SizeF64(double width, double height)
    {
        Vector = Vector128.Create(width, height);
    }

    /// <summary>Gets the size without width and height: 0, 0.</summary>
    public static SizeF64 Zero => default;

    /// <summary>Gets the width.</summary>
    public double Width => Vector.ToScalar();

    /// <summary>Gets the height.</summary>
    public double Height => Vector.GetElement(1);

    /// <summary>Gets whether this size has no area: a side is zero, negative or <c>NaN</c>.</summary>
    /// <remarks>The way from one point to another can be empty here without being zero, such as a horizontal one. Compare it with <see cref="Zero"/>.</remarks>
    public bool IsEmpty
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => !Vector128.GreaterThanAll(Vector, Vector128<double>.Zero);
    }

    /// <summary>Gets whether both numbers are finite: neither infinite nor <c>NaN</c>.</summary>
    public bool IsFinite
    {
        // The difference of an infinite number and itself is NaN.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Vector128.EqualsAll(Vector - Vector, Vector128<double>.Zero);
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
        get => Dot(this, this);
    }

    /// <summary>Gets both numbers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Deconstruct(out double width, out double height)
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
    public static SizeF64 Lerp(SizeF64 from, SizeF64 to, double amount) => new(VectorHelper.Lerp(from.Vector, to.Vector, amount));

    /// <summary>Computes the dot product of two vectors. It is zero when they are perpendicular.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Dot(SizeF64 left, SizeF64 right)
    {
        // On a processor without vectors, Vector128.Sum starts with 0, and a result of -0 would lose its sign.
        var products = left.Vector * right.Vector;
        return Vector128.IsHardwareAccelerated ? Vector128.Sum(products) : products.ToScalar() + products.GetElement(1);
    }

    /// <summary>
    /// Computes the cross product of two vectors. It is zero when they are parallel, and positive when the second one is reached from the
    /// first one by a turn to the right on a screen, where <see cref="Height"/> grows to the bottom.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Cross(SizeF64 left, SizeF64 right)
    {
        var products = left.Vector * VectorHelper.Swap(right.Vector);
        return products.ToScalar() - products.GetElement(1);
    }

    /// <summary>Gets the smaller numbers of two values, each one for itself. <c>NaN</c> stays <c>NaN</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 Min(SizeF64 left, SizeF64 right) => new(VectorHelper.Min(left.Vector, right.Vector));

    /// <summary>Gets the larger numbers of two values, each one for itself. <c>NaN</c> stays <c>NaN</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 Max(SizeF64 left, SizeF64 right) => new(VectorHelper.Max(left.Vector, right.Vector));

    /// <summary>Compares this value with another one.</summary>
    /// <remarks>As for every number in .NET, a coordinate of <c>NaN</c> equals another one here, but not with the operator <c>==</c>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(SizeF64 other) => VectorHelper.EqualsAllOrNaN(Vector, other.Vector);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is SizeF64 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(Width, Height);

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
    public static bool operator ==(SizeF64 left, SizeF64 right) => Vector128.EqualsAll(left.Vector, right.Vector);

    /// <summary>Compares two values.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(SizeF64 left, SizeF64 right) => !(left == right);

    /// <summary>Adds two sizes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 operator +(SizeF64 left, SizeF64 right) => new(left.Vector + right.Vector);

    /// <summary>Subtracts a size from another one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 operator -(SizeF64 left, SizeF64 right) => new(left.Vector - right.Vector);

    /// <summary>Gets the opposite vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 operator -(SizeF64 value) => new(-value.Vector);

    /// <summary>Scales a size.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 operator *(SizeF64 left, double right) => new(left.Vector * right);

    /// <summary>Divides a size.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 operator /(SizeF64 left, double right) => new(left.Vector / Vector128.Create(right));

    /// <summary>Gets the point that a vector reaches from the origin.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator PointF64(SizeF64 value) => new(value.Vector);

    /// <summary>Converts to <see cref="float"/>. Each number becomes the nearest one, and an infinite one if it is too large.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator SizeF32(SizeF64 value) => (SizeF32)VectorHelper.NarrowLower(value.Vector).AsVector2();

    /// <summary>
    /// Converts to <see cref="int"/>. The digits after the point are cut off, a number that is too large becomes the largest or the smallest
    /// one, and <c>NaN</c> becomes 0.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Size32(SizeF64 value)
    {
        var integers = VectorHelper.ToInt32(value.Vector);
        return new(integers.ToScalar(), integers.GetElement(1));
    }
}
