// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>The parts of a <see cref="Matrix3x2F64"/>: a scale, a skew, a rotation and a translation, to animate each one.</summary>
/// <remarks>
/// <para>
/// The parts happen in this order: the scale, the skew, the rotation around the origin, and the translation.
/// <see cref="Matrix3x2F64.TryDecompose"/> finds them, and <see cref="ToMatrix"/> puts them together again. Between two matrices, interpolate
/// their parts: a shape that turns then keeps its size, which <see cref="Matrix3x2F64.Lerp"/> does not do.
/// </para>
/// <para>
/// The default value is not <see cref="Identity"/>: its scale is 0. In memory, the numbers are in the order of the text: both factors of the
/// scale, the skew, the rotation, and both distances of the translation, without a gap.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// if (start.TryDecompose(out var from) &amp;&amp; end.TryDecompose(out var to))
/// {
///     to = to.NearestTo(from); // the short way around
///     Matrix3x2F64 between = MatrixPartsF64.Lerp(from, to, amount).ToMatrix();
/// }
/// </code>
/// </example>
[DebuggerDisplay("Scale = {Scale}, Skew = {Skew}, Rotation = {Rotation}, Translation = {Translation}")]
public readonly struct MatrixPartsF64 : IEquatable<MatrixPartsF64>, ISpanFormattable, ISpanParsable<MatrixPartsF64>
{
    // As the rows of the matrix.
    private readonly Vector128<double> _scale;
    private readonly Vector128<double> _skewAndRotation;
    private readonly Vector128<double> _translation;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private MatrixPartsF64(Vector128<double> scale, Vector128<double> skewAndRotation, Vector128<double> translation)
    {
        _scale = scale;
        _skewAndRotation = skewAndRotation;
        _translation = translation;
    }

    /// <summary>Creates the parts of a matrix without a skew.</summary>
    /// <param name="scale">The horizontal and the vertical factor. A negative one mirrors.</param>
    /// <param name="rotation">The angle in radians. A positive one turns to the right on a screen, where y grows to the bottom.</param>
    /// <param name="translation">Where the origin goes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public MatrixPartsF64(SizeF64 scale, double rotation, SizeF64 translation) : this(scale, 0, rotation, translation)
    {
    }

    /// <summary>Creates the parts of a matrix.</summary>
    /// <param name="scale">The horizontal and the vertical factor. A negative one mirrors.</param>
    /// <param name="skew">How far x moves for each unit of y, after the scale and before the rotation. See <see cref="Skew"/>.</param>
    /// <param name="rotation">The angle in radians. A positive one turns to the right on a screen, where y grows to the bottom.</param>
    /// <param name="translation">Where the origin goes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public MatrixPartsF64(SizeF64 scale, double skew, double rotation, SizeF64 translation)
    {
        _scale = scale.Vector;
        _skewAndRotation = Vector128.Create(skew, rotation);
        _translation = translation.Vector;
    }

    /// <summary>Gets the parts of the matrix that changes nothing.</summary>
    public static MatrixPartsF64 Identity
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(Vector128<double>.One, default, default);
    }

    /// <summary>Gets the horizontal and the vertical factor of the scale, which comes first. A negative one mirrors.</summary>
    public SizeF64 Scale
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(_scale);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        init => _scale = value.Vector;
    }

    /// <summary>
    /// Gets how far x moves for each unit of y, after the scale and before the rotation: the tangent of the angle by which vertical lines lean.
    /// </summary>
    /// <remarks>It is the skew of <c>Matrix3x2F64.CreateSkew(Math.Atan(Skew), 0)</c>.</remarks>
    public double Skew
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _skewAndRotation.ToScalar();
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        init => _skewAndRotation = _skewAndRotation.WithElement(0, value);
    }

    /// <summary>Gets the angle of the rotation around the origin, in radians. A positive one turns to the right on a screen, where y grows to the bottom.</summary>
    /// <remarks>It can be more than one turn. <see cref="Lerp"/> then does all of them.</remarks>
    public double Rotation
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _skewAndRotation.GetElement(1);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        init => _skewAndRotation = _skewAndRotation.WithElement(1, value);
    }

    /// <summary>Gets the translation, which comes last: where the origin goes.</summary>
    public SizeF64 Translation
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(_translation);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        init => _translation = value.Vector;
    }

    // The difference of an infinite number and itself is NaN.
    internal bool IsFinite
        => Vector128.EqualsAll((_scale - _scale) + (_skewAndRotation - _skewAndRotation) + (_translation - _translation), Vector128<double>.Zero);

    /// <summary>Interpolates between the parts of two matrices, each number in a straight line.</summary>
    /// <param name="from">The result for the amount 0.</param>
    /// <param name="to">The result for the amount 1.</param>
    /// <param name="amount">Where to look. Values outside of 0 to 1 continue the line.</param>
    /// <returns>The parts. If the numbers and their difference are finite, they are exact at both ends, and when both values are equal.</returns>
    /// <remarks>
    /// The rotation goes from one angle to the other one, also when this is the long way around or several turns. <see cref="NearestTo"/> gives
    /// the parts for the short way. The origin moves in a straight line, and the shape turns around it. To turn around another point, such as
    /// the middle of a shape, move this point to the origin before the matrix.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static MatrixPartsF64 Lerp(in MatrixPartsF64 from, in MatrixPartsF64 to, double amount)
        => new(
            VectorHelper.Lerp(from._scale, to._scale, amount),
            VectorHelper.Lerp(from._skewAndRotation, to._skewAndRotation, amount),
            VectorHelper.Lerp(from._translation, to._translation, amount));

    /// <summary>Gets other parts of the same matrix, from which the way to the parts of another matrix is short.</summary>
    /// <param name="other">The parts at the other end of the way.</param>
    /// <returns>
    /// The parts with a rotation that is at most half a turn away from the one of <paramref name="other"/>. If the scale mirrors both
    /// directions compared with the one of <paramref name="other"/>, it becomes half a turn. The matrix is the same, except for rounding errors.
    /// </returns>
    public MatrixPartsF64 NearestTo(in MatrixPartsF64 other)
    {
        var (scale, rotation) = (Scale, Rotation);

        // A scale of 0 has no direction, so it follows the other one.
        var horizontal = Sign(scale.Width) * Sign(other.Scale.Width);
        var vertical = Sign(scale.Height) * Sign(other.Scale.Height);
        if (horizontal <= 0 && vertical <= 0 && horizontal + vertical < 0)
        {
            scale = new(0 - scale.Width, 0 - scale.Height);
            rotation += Math.PI;
        }

        rotation += Math.Round((other.Rotation - rotation) / Math.Tau) * Math.Tau;
        return this with { Scale = scale, Rotation = rotation };

        static int Sign(double value) => value > 0 ? 1 : value < 0 ? -1 : 0;
    }

    /// <summary>Creates the matrix with these parts.</summary>
    /// <returns>The matrix. As for <see cref="Matrix3x2F64.CreateRotation(double)"/>, a rotation by quarters of a turn is exact.</returns>
    public Matrix3x2F64 ToMatrix()
    {
        var (sin, cos) = Matrix3x2F64.SinCos(Rotation);
        var (x, y) = Scale;
        var skew = Skew;
        return new(x * cos, x * sin, y * (skew * cos - sin), y * (skew * sin + cos), Translation.Width, Translation.Height);
    }

    /// <summary>Compares the numbers of these parts with those of others.</summary>
    /// <remarks>
    /// Different parts can make the same matrix, such as those with one more turn. As for every number in .NET, <c>NaN</c> equals <c>NaN</c>
    /// here, but not with the operator <c>==</c>.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(MatrixPartsF64 other)
        => VectorHelper.EqualsAllOrNaN(_scale, other._scale) && VectorHelper.EqualsAllOrNaN(_skewAndRotation, other._skewAndRotation) && VectorHelper.EqualsAllOrNaN(_translation, other._translation);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is MatrixPartsF64 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(Scale, Skew, Rotation, Translation);

    /// <summary>
    /// Returns the text of this value, such as <c>2, 2, 0, 1.5, 20, 10.5</c>. It is the same in every culture, and <see cref="Parse(string)"/> reads it.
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

    /// <summary>Reads a value from a text such as <c>2, 2, 0, 1.5, 20, 10.5</c>.</summary>
    /// <param name="s">Six numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static MatrixPartsF64 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a value from a text such as <c>2, 2, 0, 1.5, 20, 10.5</c>.</summary>
    /// <param name="s">Six numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static MatrixPartsF64 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(MatrixPartsF64), "scaleX, scaleY, skew, rotation, translationX, translationY");
        }
        return result;
    }

    /// <summary>Reads a value from a text such as <c>2, 2, 0, 1.5, 20, 10.5</c>.</summary>
    /// <param name="s">Six numbers in the invariant culture, with commas between them.</param>
    /// <param name="result">The value, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out MatrixPartsF64 result)
    {
        Span<double> values = stackalloc double[6];
        var success = ValueText.TryParse(s, values);
        result = success ? new(new(values[0], values[1]), values[2], values[3], new(values[4], values[5])) : default;
        return success;
    }

    static MatrixPartsF64 IParsable<MatrixPartsF64>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<MatrixPartsF64>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out MatrixPartsF64 result) => TryParse(s, out result);

    static MatrixPartsF64 ISpanParsable<MatrixPartsF64>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<MatrixPartsF64>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out MatrixPartsF64 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(MatrixPartsF64 value, string? format)
        => ValueText.Format([value.Scale.Width, value.Scale.Height, value.Skew, value.Rotation, value.Translation.Width, value.Translation.Height], format);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(MatrixPartsF64 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format)
        => ValueText.TryFormat([value.Scale.Width, value.Scale.Height, value.Skew, value.Rotation, value.Translation.Width, value.Translation.Height], destination, out charsWritten, format);

    /// <summary>Compares the numbers of two values. <c>NaN</c> is never equal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(in MatrixPartsF64 left, in MatrixPartsF64 right)
        => VectorHelper.IsAllTrue(Vector128.Equals(left._scale, right._scale) & Vector128.Equals(left._skewAndRotation, right._skewAndRotation) & Vector128.Equals(left._translation, right._translation));

    /// <summary>Compares the numbers of two values.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(in MatrixPartsF64 left, in MatrixPartsF64 right) => !(left == right);
}
