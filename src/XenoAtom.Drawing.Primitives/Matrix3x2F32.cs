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

/// <summary>A transform of the plane, as the device gets it. Each number is a <see cref="float"/>.</summary>
/// <remarks>
/// Compute with <see cref="Matrix3x2F64"/>, which has all operations, and convert the result once. In memory, the numbers are in the order
/// M11, M12, M21, M22, M31, M32, without a gap, 24 bytes in total. The default value is not <see cref="Identity"/>: all its numbers are 0.
/// </remarks>
[DebuggerDisplay("[{M11}, {M12}] [{M21}, {M22}] [{M31}, {M32}]")]
public readonly struct Matrix3x2F32 : IEquatable<Matrix3x2F32>, ISpanFormattable, ISpanParsable<Matrix3x2F32>
{
    // One Vector2 for each row: a Vector128 would make the size a multiple of 16 bytes, and the JIT keeps a struct with six fields in memory.
    private readonly Vector2 _row0;
    private readonly Vector2 _row1;
    private readonly Vector2 _row2;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Matrix3x2F32(Vector2 row0, Vector2 row1, Vector2 row2)
    {
        _row0 = row0;
        _row1 = row1;
        _row2 = row2;
    }

    /// <summary>Creates a matrix from its six numbers.</summary>
    /// <param name="m11">What x adds to x: the horizontal scale.</param>
    /// <param name="m12">What x adds to y.</param>
    /// <param name="m21">What y adds to x.</param>
    /// <param name="m22">What y adds to y: the vertical scale.</param>
    /// <param name="m31">The horizontal translation.</param>
    /// <param name="m32">The vertical translation.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Matrix3x2F32(float m11, float m12, float m21, float m22, float m31, float m32)
    {
        _row0 = new Vector2(m11, m12);
        _row1 = new Vector2(m21, m22);
        _row2 = new Vector2(m31, m32);
    }

    /// <summary>Gets the matrix that changes nothing.</summary>
    public static Matrix3x2F32 Identity => new(1, 0, 0, 1, 0, 0);

    /// <summary>Gets what x adds to x: the horizontal scale.</summary>
    public float M11 => _row0.X;

    /// <summary>Gets what x adds to y.</summary>
    public float M12 => _row0.Y;

    /// <summary>Gets what y adds to x.</summary>
    public float M21 => _row1.X;

    /// <summary>Gets what y adds to y: the vertical scale.</summary>
    public float M22 => _row1.Y;

    /// <summary>Gets the horizontal translation.</summary>
    public float M31 => _row2.X;

    /// <summary>Gets the vertical translation.</summary>
    public float M32 => _row2.Y;

    /// <summary>Transforms a point.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PointF32 Transform(PointF32 point) => (PointF32)(_row0 * point.X + _row1 * point.Y + _row2);

    /// <summary>Compares the numbers of this matrix with those of another one.</summary>
    /// <remarks>As for every number in .NET, <c>NaN</c> equals <c>NaN</c> here, but not with the operator <c>==</c>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Matrix3x2F32 other)
        => VectorHelper.EqualsLowerOrNaN(_row0.AsVector128Unsafe(), other._row0.AsVector128Unsafe())
           && VectorHelper.EqualsLowerOrNaN(_row1.AsVector128Unsafe(), other._row1.AsVector128Unsafe())
           && VectorHelper.EqualsLowerOrNaN(_row2.AsVector128Unsafe(), other._row2.AsVector128Unsafe());

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is Matrix3x2F32 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(M11, M12, M21, M22, M31, M32);

    /// <summary>
    /// Returns the text of this value, such as <c>1, 0, 0, 1, 20, 10.5</c>. It is the same in every culture, and <see cref="Parse(string)"/> reads it.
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

    /// <summary>Reads a value from a text such as <c>1, 0, 0, 1, 20, 10.5</c>.</summary>
    /// <param name="s">Six numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static Matrix3x2F32 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a value from a text such as <c>1, 0, 0, 1, 20, 10.5</c>.</summary>
    /// <param name="s">Six numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static Matrix3x2F32 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(Matrix3x2F32), "m11, m12, m21, m22, m31, m32");
        }
        return result;
    }

    /// <summary>Reads a value from a text such as <c>1, 0, 0, 1, 20, 10.5</c>.</summary>
    /// <param name="s">Six numbers in the invariant culture, with commas between them.</param>
    /// <param name="result">The value, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out Matrix3x2F32 result)
    {
        Span<float> values = stackalloc float[6];
        var success = ValueText.TryParse(s, values);
        result = success ? new(values[0], values[1], values[2], values[3], values[4], values[5]) : default;
        return success;
    }

    static Matrix3x2F32 IParsable<Matrix3x2F32>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<Matrix3x2F32>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Matrix3x2F32 result) => TryParse(s, out result);

    static Matrix3x2F32 ISpanParsable<Matrix3x2F32>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<Matrix3x2F32>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Matrix3x2F32 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(Matrix3x2F32 value, string? format) => ValueText.Format([value.M11, value.M12, value.M21, value.M22, value.M31, value.M32], format);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(Matrix3x2F32 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format) => ValueText.TryFormat([value.M11, value.M12, value.M21, value.M22, value.M31, value.M32], destination, out charsWritten, format);

    /// <summary>Compares the numbers of two matrices. <c>NaN</c> is never equal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(in Matrix3x2F32 left, in Matrix3x2F32 right)
        => left._row0 == right._row0 && left._row1 == right._row1 && left._row2 == right._row2;

    /// <summary>Compares the numbers of two matrices.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(in Matrix3x2F32 left, in Matrix3x2F32 right) => !(left == right);

    /// <summary>Converts to <see cref="double"/>, without a loss.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator Matrix3x2F64(in Matrix3x2F32 value) => Matrix3x2F64.FromRows(value._row0, value._row1, value._row2);

    /// <summary>Converts to a <see cref="Matrix3x2"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Matrix3x2(in Matrix3x2F32 value) => Matrix3x2.Create(value._row0, value._row1, value._row2);

    /// <summary>Converts from a <see cref="Matrix3x2"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Matrix3x2F32(in Matrix3x2 value) => new(value.X, value.Y, value.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Matrix3x2F32 FromRows(Vector2 row0, Vector2 row1, Vector2 row2) => new(row0, row1, row2);
}
