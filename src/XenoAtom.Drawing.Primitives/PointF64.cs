// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>A position in two dimensions. Each coordinate is a <see cref="double"/>.</summary>
/// <remarks>
/// <para>It is the point of everything a caller sees: layout, paths, matrices. In memory, x comes first, then y, without a gap.</para>
/// <para>
/// Give a native function a pointer to it, or both numbers, but not the point by value: .NET passes it in one vector register, and a struct of
/// two <c>double</c> in C is not there. In a struct, it starts at a multiple of 16 bytes, so there can be a gap before it.
/// </para>
/// </remarks>
[DebuggerDisplay("X = {X}, Y = {Y}")]
public readonly struct PointF64 : IEquatable<PointF64>, ISpanFormattable, ISpanParsable<PointF64>
{
    // One vector: see the study of the layouts in XenoAtom.Drawing.Benchmarks.
    internal readonly Vector128<double> Vector;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal PointF64(Vector128<double> vector) => Vector = vector;

    /// <summary>Creates a point.</summary>
    /// <param name="x">The horizontal coordinate. It grows to the right.</param>
    /// <param name="y">The vertical coordinate. It grows to the bottom.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PointF64(double x, double y)
    {
        Vector = Vector128.Create(x, y);
    }

    /// <summary>Gets the origin: 0, 0.</summary>
    public static PointF64 Zero => default;

    /// <summary>Gets the horizontal coordinate.</summary>
    public double X => Vector.ToScalar();

    /// <summary>Gets the vertical coordinate.</summary>
    public double Y => Vector.GetElement(1);

    /// <summary>Gets whether both numbers are finite: neither infinite nor <c>NaN</c>.</summary>
    public bool IsFinite
    {
        // The difference of an infinite number and itself is NaN.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Vector128.EqualsAll(Vector - Vector, Vector128<double>.Zero);
    }

    /// <summary>Gets both numbers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Deconstruct(out double x, out double y)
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
    public static PointF64 Lerp(PointF64 from, PointF64 to, double amount) => new(VectorHelper.Lerp(from.Vector, to.Vector, amount));

    /// <summary>Computes the distance between two points.</summary>
    /// <remarks><see cref="SizeF64.LengthSquared"/> of their difference is faster, and enough to compare distances.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Distance(PointF64 left, PointF64 right) => (left - right).Length;

    /// <summary>Gets the smaller coordinates of two values, each one for itself. <c>NaN</c> stays <c>NaN</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PointF64 Min(PointF64 left, PointF64 right) => new(VectorHelper.Min(left.Vector, right.Vector));

    /// <summary>Gets the larger coordinates of two values, each one for itself. <c>NaN</c> stays <c>NaN</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PointF64 Max(PointF64 left, PointF64 right) => new(VectorHelper.Max(left.Vector, right.Vector));

    /// <summary>Compares this value with another one.</summary>
    /// <remarks>As for every number in .NET, a coordinate of <c>NaN</c> equals another one here, but not with the operator <c>==</c>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(PointF64 other) => VectorHelper.EqualsAllOrNaN(Vector, other.Vector);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is PointF64 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(X, Y);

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
    public static PointF64 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a value from a text such as <c>1.5, 2</c>.</summary>
    /// <param name="s">Two numbers in the invariant culture, with a comma between them.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static PointF64 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(PointF64), "x, y");
        }
        return result;
    }

    /// <summary>Reads a value from a text such as <c>1.5, 2</c>.</summary>
    /// <param name="s">Two numbers in the invariant culture, with a comma between them.</param>
    /// <param name="result">The value, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out PointF64 result)
    {
        Span<double> values = stackalloc double[2];
        var success = ValueText.TryParse(s, values);
        result = success ? new(values[0], values[1]) : default;
        return success;
    }

    static PointF64 IParsable<PointF64>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<PointF64>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out PointF64 result) => TryParse(s, out result);

    static PointF64 ISpanParsable<PointF64>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<PointF64>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out PointF64 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(PointF64 value, string? format) => ValueText.Format([value.X, value.Y], format);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(PointF64 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format) => ValueText.TryFormat([value.X, value.Y], destination, out charsWritten, format);

    /// <summary>Compares two values. Coordinates of <c>NaN</c> are never equal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(PointF64 left, PointF64 right) => Vector128.EqualsAll(left.Vector, right.Vector);

    /// <summary>Compares two values.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(PointF64 left, PointF64 right) => !(left == right);

    /// <summary>Moves a point by a vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PointF64 operator +(PointF64 left, SizeF64 right) => new(left.Vector + right.Vector);

    /// <summary>Moves a point back by a vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PointF64 operator -(PointF64 left, SizeF64 right) => new(left.Vector - right.Vector);

    /// <summary>Gets the vector from the right point to the left one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SizeF64 operator -(PointF64 left, PointF64 right) => new(left.Vector - right.Vector);

    /// <summary>Scales a point, seen from the origin.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PointF64 operator *(PointF64 left, double right) => new(left.Vector * right);

    /// <summary>Divides a point, seen from the origin.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PointF64 operator /(PointF64 left, double right) => new(left.Vector / Vector128.Create(right));

    /// <summary>Gets the vector from the origin to a point.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator SizeF64(PointF64 value) => new(value.Vector);

    /// <summary>Converts to <see cref="float"/>. Each number becomes the nearest one, and an infinite one if it is too large.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator PointF32(PointF64 value) => (PointF32)VectorHelper.NarrowLower(value.Vector).AsVector2();

    /// <summary>
    /// Converts to <see cref="int"/>. The digits after the point are cut off, a number that is too large becomes the largest or the smallest
    /// one, and <c>NaN</c> becomes 0.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Point32(PointF64 value)
    {
        var integers = VectorHelper.ToInt32(value.Vector);
        return new(integers.ToScalar(), integers.GetElement(1));
    }
}
