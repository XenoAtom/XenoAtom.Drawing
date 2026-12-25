// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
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
    // Fields, not vectors: a vector would make the size a multiple of 16 bytes.
    private readonly float _m11;
    private readonly float _m12;
    private readonly float _m21;
    private readonly float _m22;
    private readonly float _m31;
    private readonly float _m32;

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
        _m11 = m11;
        _m12 = m12;
        _m21 = m21;
        _m22 = m22;
        _m31 = m31;
        _m32 = m32;
    }

    /// <summary>Gets the matrix that changes nothing.</summary>
    public static Matrix3x2F32 Identity => new(1, 0, 0, 1, 0, 0);

    /// <summary>Gets what x adds to x: the horizontal scale.</summary>
    public float M11 => _m11;

    /// <summary>Gets what x adds to y.</summary>
    public float M12 => _m12;

    /// <summary>Gets what y adds to x.</summary>
    public float M21 => _m21;

    /// <summary>Gets what y adds to y: the vertical scale.</summary>
    public float M22 => _m22;

    /// <summary>Gets the horizontal translation.</summary>
    public float M31 => _m31;

    /// <summary>Gets the vertical translation.</summary>
    public float M32 => _m32;

    /// <summary>Transforms a point.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PointF32 Transform(PointF32 point) => new(point.X * _m11 + point.Y * _m21 + _m31, point.X * _m12 + point.Y * _m22 + _m32);

    /// <summary>Compares the numbers of this matrix with those of another one.</summary>
    /// <remarks>As for every number in .NET, a number that is not one equals another one here, but not with the operator <c>==</c>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Matrix3x2F32 other)
        => _m11.Equals(other._m11) && _m12.Equals(other._m12) && _m21.Equals(other._m21) && _m22.Equals(other._m22) && _m31.Equals(other._m31) && _m32.Equals(other._m32);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is Matrix3x2F32 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(_m11, _m12, _m21, _m22, _m31, _m32);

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

    /// <summary>Compares the numbers of two matrices. Numbers that are not one are never equal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(in Matrix3x2F32 left, in Matrix3x2F32 right)
        => left._m11 == right._m11 && left._m12 == right._m12 && left._m21 == right._m21 && left._m22 == right._m22 && left._m31 == right._m31 && left._m32 == right._m32;

    /// <summary>Compares the numbers of two matrices.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(in Matrix3x2F32 left, in Matrix3x2F32 right) => !(left == right);

    /// <summary>Converts to <see cref="double"/>, without a loss.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator Matrix3x2F64(in Matrix3x2F32 value) => new(value._m11, value._m12, value._m21, value._m22, value._m31, value._m32);

    /// <summary>Converts to a <see cref="Matrix3x2"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Matrix3x2(in Matrix3x2F32 value) => new(value._m11, value._m12, value._m21, value._m22, value._m31, value._m32);

    /// <summary>Converts from a <see cref="Matrix3x2"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Matrix3x2F32(in Matrix3x2 value) => new(value.M11, value.M12, value.M21, value.M22, value.M31, value.M32);
}
