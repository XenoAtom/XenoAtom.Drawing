// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>A transform of the plane: it can move, scale, rotate and skew. Each number is a <see cref="double"/>.</summary>
/// <remarks>
/// <para>
/// A point is a row, as in <see cref="Matrix3x2"/>: <c>x' = x × M11 + y × M21 + M31</c> and
/// <c>y' = x × M12 + y × M22 + M32</c>. So <c>first * second</c> does the first transform, then the second one.
/// </para>
/// <para>
/// The default value is not <see cref="Identity"/>: all its numbers are 0, and it moves every point to the origin. In memory, the numbers
/// are in the order M11, M12, M21, M22, M31, M32, without a gap.
/// </para>
/// </remarks>
[DebuggerDisplay("[{M11}, {M12}] [{M21}, {M22}] [{M31}, {M32}]")]
public readonly struct Matrix3x2F64 : IEquatable<Matrix3x2F64>, ISpanFormattable, ISpanParsable<Matrix3x2F64>
{
    // Of the difference of two rounded products, relative to their sum. When nothing but this is left, a determinant is as good as 0.
    private const double RoundingError = 1.0 / (1L << 51);

    // One vector for each row: see the study of the layouts in XenoAtom.Drawing.Benchmarks.
    private readonly Vector128<double> _row0;
    private readonly Vector128<double> _row1;
    private readonly Vector128<double> _row2;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Matrix3x2F64(Vector128<double> row0, Vector128<double> row1, Vector128<double> row2)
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
    public Matrix3x2F64(double m11, double m12, double m21, double m22, double m31, double m32)
    {
        _row0 = Vector128.Create(m11, m12);
        _row1 = Vector128.Create(m21, m22);
        _row2 = Vector128.Create(m31, m32);
    }

    /// <summary>Gets the matrix that changes nothing.</summary>
    public static Matrix3x2F64 Identity
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(Vector128.Create(1.0, 0.0), Vector128.Create(0.0, 1.0), default);
    }

    /// <summary>Gets what x adds to x: the horizontal scale.</summary>
    public double M11
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row0.ToScalar();
    }

    /// <summary>Gets what x adds to y.</summary>
    public double M12
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row0.GetElement(1);
    }

    /// <summary>Gets what y adds to x.</summary>
    public double M21
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row1.ToScalar();
    }

    /// <summary>Gets what y adds to y: the vertical scale.</summary>
    public double M22
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row1.GetElement(1);
    }

    /// <summary>Gets the horizontal translation.</summary>
    public double M31
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row2.ToScalar();
    }

    /// <summary>Gets the vertical translation.</summary>
    public double M32
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row2.GetElement(1);
    }

    /// <summary>Gets the translation: where the origin goes.</summary>
    public SizeF64 Translation
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(_row2);
    }

    /// <summary>Gets whether this matrix changes nothing.</summary>
    public bool IsIdentity
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => VectorHelper.IsAllTrue(Vector128.Equals(_row0, Vector128.Create(1.0, 0.0)) & Vector128.Equals(_row1, Vector128.Create(0.0, 1.0)) & Vector128.Equals(_row2, Vector128<double>.Zero));
    }

    /// <summary>Gets whether this matrix only moves, or does nothing.</summary>
    public bool IsTranslation
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => VectorHelper.IsAllTrue(Vector128.Equals(_row0, Vector128.Create(1.0, 0.0)) & Vector128.Equals(_row1, Vector128.Create(0.0, 1.0)));
    }

    /// <summary>Gets whether this matrix only scales and moves. A negative scale is a mirror.</summary>
    public bool IsScaleTranslation
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => M12 == 0 && M21 == 0;
    }

    /// <summary>
    /// Gets whether horizontal and vertical lines stay horizontal or vertical: the matrix scales, moves, mirrors, and rotates by quarters
    /// of a turn. A rectangle then stays one.
    /// </summary>
    public bool IsAxisAligned
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => IsScaleTranslation || (M11 == 0 && M22 == 0);
    }

    /// <summary>Gets whether all numbers are finite: neither infinite nor <c>NaN</c>.</summary>
    public bool IsFinite
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            // The difference of an infinite number and itself is NaN.
            var zero = (_row0 - _row0) + (_row1 - _row1) + (_row2 - _row2);
            return Vector128.EqualsAll(zero, Vector128<double>.Zero);
        }
    }

    /// <summary>Gets the factor by which areas grow. It is negative if the matrix mirrors, and 0 if it makes a line or a point of the plane.</summary>
    public double Determinant
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => SizeF64.Cross(new(_row0), new(_row1));
    }

    /// <summary>Creates a matrix that moves.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Matrix3x2F64 CreateTranslation(SizeF64 offset) => new(Vector128.Create(1.0, 0.0), Vector128.Create(0.0, 1.0), offset.Vector);

    /// <summary>Creates a matrix that moves.</summary>
    /// <param name="x">The distance to the right.</param>
    /// <param name="y">The distance to the bottom.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Matrix3x2F64 CreateTranslation(double x, double y) => new(Vector128.Create(1.0, 0.0), Vector128.Create(0.0, 1.0), Vector128.Create(x, y));

    /// <summary>Creates a matrix that scales, seen from the origin.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Matrix3x2F64 CreateScale(double scale) => CreateScale(scale, scale);

    /// <summary>Creates a matrix that scales, seen from the origin.</summary>
    /// <param name="x">The horizontal factor. A negative one mirrors left and right.</param>
    /// <param name="y">The vertical factor. A negative one mirrors top and bottom.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Matrix3x2F64 CreateScale(double x, double y) => new(x, 0, 0, y, 0, 0);

    /// <summary>Creates a matrix that scales, seen from a point that stays where it is.</summary>
    /// <param name="x">The horizontal factor. A negative one mirrors left and right.</param>
    /// <param name="y">The vertical factor. A negative one mirrors top and bottom.</param>
    /// <param name="center">The point that stays where it is.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Matrix3x2F64 CreateScale(double x, double y, PointF64 center) => new(x, 0, 0, y, center.X - center.X * x, center.Y - center.Y * y);

    /// <summary>Creates a matrix that moves and scales one rectangle onto another one, such as an image into a box.</summary>
    /// <param name="source">The rectangle before.</param>
    /// <param name="destination">The rectangle after. With other proportions than <paramref name="source"/>, both directions have another scale.</param>
    /// <returns>The matrix. If the source has no width or no height, or if a width or a height is infinite, what it transforms is not drawn.</returns>
    public static Matrix3x2F64 CreateFromRects(RectF64 source, RectF64 destination)
    {
        var (x, y) = (destination.Width / source.Width, destination.Height / source.Height);
        return new(x, 0, 0, y, destination.Left - source.Left * x, destination.Top - source.Top * y);
    }

    /// <summary>Creates a matrix that rotates around the origin.</summary>
    /// <param name="radians">The angle. A positive one turns to the right on a screen, where y grows to the bottom.</param>
    /// <returns>The matrix. For quarters of a turn, such as <c>Math.PI / 2</c>, its numbers are exactly 0, 1 and -1.</returns>
    public static Matrix3x2F64 CreateRotation(double radians)
    {
        var (sin, cos) = SinCos(radians);
        return new(cos, sin, 0 - sin, cos, 0, 0);
    }

    /// <summary>Creates a matrix that rotates around a point.</summary>
    /// <param name="radians">The angle. A positive one turns to the right on a screen, where y grows to the bottom.</param>
    /// <param name="center">The point that stays where it is.</param>
    /// <returns>The matrix. For quarters of a turn, such as <c>Math.PI / 2</c>, the scale and the skew are exactly 0, 1 and -1.</returns>
    public static Matrix3x2F64 CreateRotation(double radians, PointF64 center)
    {
        var (sin, cos) = SinCos(radians);
        return new(cos, sin, 0 - sin, cos, center.X - center.X * cos + center.Y * sin, center.Y - center.X * sin - center.Y * cos);
    }

    /// <summary>Creates a matrix that skews, seen from the origin.</summary>
    /// <param name="radiansX">The angle by which vertical lines lean, as x changes with y.</param>
    /// <param name="radiansY">The angle by which horizontal lines lean, as y changes with x.</param>
    public static Matrix3x2F64 CreateSkew(double radiansX, double radiansY) => new(1, Math.Tan(radiansY), Math.Tan(radiansX), 1, 0, 0);

    /// <summary>Interpolates between the numbers of two matrices.</summary>
    /// <param name="from">The result for the amount 0.</param>
    /// <param name="to">The result for the amount 1.</param>
    /// <param name="amount">Where to look. Values outside of 0 to 1 continue the line.</param>
    /// <returns>The matrix. If the numbers and their difference are finite, it is exact at both ends, and when both matrices are equal.</returns>
    /// <remarks>
    /// Every point moves in a straight line. That is right for translations and scales. A rotation shrinks on its way: interpolate the
    /// <see cref="MatrixPartsF64"/> of both matrices instead.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Matrix3x2F64 Lerp(in Matrix3x2F64 from, in Matrix3x2F64 to, double amount)
        => new(VectorHelper.Lerp(from._row0, to._row0, amount), VectorHelper.Lerp(from._row1, to._row1, amount), VectorHelper.Lerp(from._row2, to._row2, amount));

    /// <summary>Transforms a point.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PointF64 Transform(PointF64 point)
    {
        var result = VectorHelper.MultiplyRow(point.Vector, _row0, _row1) + _row2;
        return new(result);
    }

    /// <summary>Transforms a vector. The translation does not change it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SizeF64 Transform(SizeF64 vector)
    {
        var result = VectorHelper.MultiplyRow(vector.Vector, _row0, _row1);
        return new(result);
    }

    /// <summary>Transforms many points.</summary>
    /// <param name="points">The points.</param>
    /// <param name="result">
    /// Where to write the transformed points, at least as many as <paramref name="points"/>. It can be the same span, but must not overlap
    /// with it in another way.
    /// </param>
    /// <remarks>
    /// Finite points give exactly what <see cref="Transform(PointF64)"/> gives for each one. A coordinate that is infinite can make the other
    /// one <c>NaN</c>, except if this matrix only scales and moves. The sign of a zero can differ if this matrix moves by -0.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="result"/> is too short, or overlaps with <paramref name="points"/> but does not start with it.</exception>
    public void Transform(ReadOnlySpan<PointF64> points, Span<PointF64> result)
    {
        SpanHelper.CheckSameOrOther(points, result);
        PointKernels.Transform(this, points, result);
    }

    /// <summary>Transforms many points and converts them to <see cref="float"/>, as a renderer needs them.</summary>
    /// <param name="points">The points.</param>
    /// <param name="result">Where to write the transformed points, at least as many as <paramref name="points"/>. It must not overlap with them.</param>
    /// <remarks>
    /// Everything is computed with <see cref="double"/> and rounded once at the end. Finite points give exactly what
    /// <see cref="Transform(PointF64)"/> and a conversion give for each one.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="result"/> is too short, or overlaps with <paramref name="points"/>.</exception>
    public void Transform(ReadOnlySpan<PointF64> points, Span<PointF32> result)
    {
        SpanHelper.CheckResult(points, result);
        PointKernels.Transform(this, points, result);
    }

    /// <summary>Gets the smallest rectangle around the four transformed corners of a rectangle.</summary>
    /// <param name="rect">
    /// The rectangle. It can be without a width or a height, as the bounds of a line. If one of them is negative or <c>NaN</c>, the
    /// result is <see cref="RectF64.Empty"/>.
    /// </param>
    /// <returns>
    /// The rectangle, which contains the corners exactly as <see cref="Transform(PointF64)"/> gives them. If <see cref="IsAxisAligned"/>
    /// is true, it is the transformed rectangle itself. The edges can be infinite. Those that cannot be computed, because a
    /// number of this matrix is <c>NaN</c>, are infinite too.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF64 TransformBounds(RectF64 rect)
    {
        // Each edge adds the smaller or the larger part that x and y give. Adding rounds in order, so no corner can be outside.
        var left = VectorHelper.MultiplyByFirst(_row0, rect.TopLeftVector);
        var right = VectorHelper.MultiplyByFirst(_row0, rect.BottomRightVector);
        var top = VectorHelper.MultiplyBySecond(_row1, rect.TopLeftVector);
        var bottom = VectorHelper.MultiplyBySecond(_row1, rect.BottomRightVector);
        var sum = left + right + top + bottom + _row2;
        var isOrdinary = Vector128.Equals(sum - sum, Vector128<double>.Zero) & Vector128.LessThanOrEqual(rect.TopLeftVector, rect.BottomRightVector);
        if (!VectorHelper.IsAllTrue(isOrdinary))
        {
            return TransformSpecialBounds(this, rect);
        }

        return RectF64.FromEdges(
            Vector128.MinNative(left, right) + Vector128.MinNative(top, bottom) + _row2,
            Vector128.MaxNative(left, right) + Vector128.MaxNative(top, bottom) + _row2);
    }

    /// <summary>Computes the matrix that takes this transform back.</summary>
    /// <param name="result">The inverse matrix, or the default value if there is none.</param>
    /// <returns>
    /// <c>false</c> if the matrix makes a line or a point of the plane, or comes so close to it that rounding errors would decide the
    /// result, or if a number of the matrix or of its inverse is not finite. A tiny scale has an inverse, as long as <see cref="double"/> can hold it.
    /// </returns>
    public bool TryInvert(out Matrix3x2F64 result)
    {
        double m11 = M11, m12 = M12, m21 = M21, m22 = M22;
        Matrix3x2F64 inverse;
        if (m12 == 0 && m21 == 0)
        {
            // The reciprocal of an infinite scale is finite, but it does not take anything back.
            if (double.IsInfinity(m11) || double.IsInfinity(m22))
            {
                result = default;
                return false;
            }

            // A division by zero gives an infinite number, which is refused below.
            inverse = new(1 / m11, 0, 0, 1 / m22, 0 - M31 / m11, 0 - M32 / m22);
        }
        else
        {
            // The largest number becomes 1. Without this, the products of tiny numbers would become 0, and those of huge ones infinite.
            var size = double.MaxNative(double.MaxNative(Math.Abs(m11), Math.Abs(m12)), double.MaxNative(Math.Abs(m21), Math.Abs(m22)));
            var (row0, row1) = (_row0 / size, _row1 / size);
            (m11, m12, m21, m22) = (row0.ToScalar(), row0.GetElement(1), row1.ToScalar(), row1.GetElement(1));

            var product1 = m11 * m22;
            var product2 = m12 * m21;
            var determinant = product1 - product2;
            if (!(Math.Abs(determinant) > (Math.Abs(product1) + Math.Abs(product2)) * RoundingError))
            {
                result = default;
                return false;
            }

            // The factor is the largest number of the inverse, so it is only infinite if the inverse is.
            var factor = 1 / determinant / size;
            m11 *= factor;
            m12 *= factor;
            m21 *= factor;
            m22 *= factor;
            inverse = new(m22, -m12, -m21, m11, M32 * m21 - M31 * m22, M31 * m12 - M32 * m11);
        }

        var isFinite = inverse.IsFinite;
        result = isFinite ? inverse : default;
        return isFinite;
    }

    /// <summary>Finds the scale, the skew, the rotation and the translation of this matrix, to animate each one.</summary>
    /// <param name="result">The parts, or the default value if there are none.</param>
    /// <returns>
    /// <c>false</c> if the matrix makes a line of the plane although no direction has the scale 0, or comes so close to it that rounding errors
    /// would decide the result, or if a number of the matrix or of its parts is not finite.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <see cref="MatrixPartsF64.ToMatrix"/> gives this matrix again, except for rounding errors. The rotation is between minus half a turn and
    /// half a turn. A matrix that only scales and moves by finite numbers gives exactly them, except that two negative factors are half a turn.
    /// </para>
    /// <para>
    /// If the matrix mirrors, one factor of the scale is negative: the one that leaves the smaller rotation. A direction with the scale 0 is
    /// lost, so the other one gives the rotation. If both are 0, the rotation is 0.
    /// </para>
    /// </remarks>
    public bool TryDecompose(out MatrixPartsF64 result)
    {
        double m11 = M11, m12 = M12, m21 = M21, m22 = M22;
        var (scaleX, scaleY, skew) = (double.Hypot(m11, m12), double.Hypot(m21, m22), 0.0);

        // The rotated horizontal axis. Without a horizontal scale, it is the vertical axis turned back by a quarter.
        var (x, y) = scaleX != 0 ? (m11, m12) : scaleY != 0 ? (m22, 0 - m21) : (1, 0);
        var canMirror = true;
        if (scaleX != 0 && scaleY != 0)
        {
            // Both axes with the length 1, and the sine and the cosine of the angle between them.
            var (x0, y0, x1, y1) = (m11 / scaleX, m12 / scaleX, m21 / scaleY, m22 / scaleY);
            var product1 = x0 * y1;
            var product2 = y0 * x1;
            var sine = product1 - product2;
            if (!(Math.Abs(sine) > (Math.Abs(product1) + Math.Abs(product2)) * RoundingError))
            {
                result = default;
                return false;
            }

            scaleY *= sine;
            skew = (x0 * x1 + y0 * y1) / sine;
            canMirror = sine < 0;
        }

        // Of two mirrored axes, or with an axis that is lost, either sign of the scale is right. This one leaves the smaller rotation.
        if (canMirror && x < 0)
        {
            (scaleX, scaleY, x, y) = (0 - scaleX, 0 - scaleY, 0 - x, 0 - y);
        }

        // Adding 0 takes the sign of a zero away, with which the angle would be minus half a turn.
        var parts = new MatrixPartsF64(new(scaleX, scaleY), skew + 0.0, Math.Atan2(y + 0.0, x), Translation);
        var isFinite = parts.IsFinite;
        result = isFinite ? parts : default;
        return isFinite;
    }

    /// <summary>Compares the numbers of this matrix with those of another one.</summary>
    /// <remarks>As for every number in .NET, <c>NaN</c> equals <c>NaN</c> here, but not with the operator <c>==</c>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Matrix3x2F64 other)
        => VectorHelper.EqualsAllOrNaN(_row0, other._row0) && VectorHelper.EqualsAllOrNaN(_row1, other._row1) && VectorHelper.EqualsAllOrNaN(_row2, other._row2);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is Matrix3x2F64 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(M11, M12, M21, M22, M31, M32);

    /// <summary>
    /// Returns the text of this value, such as <c>1, 0, 0, 1, 20, 10.5</c>. It is the same in every culture, and <see cref="Parse(string)"/> reads it.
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

    /// <summary>Reads a value from a text such as <c>1, 0, 0, 1, 20, 10.5</c>.</summary>
    /// <param name="s">Six numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static Matrix3x2F64 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a value from a text such as <c>1, 0, 0, 1, 20, 10.5</c>.</summary>
    /// <param name="s">Six numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static Matrix3x2F64 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(Matrix3x2F64), "m11, m12, m21, m22, m31, m32");
        }
        return result;
    }

    /// <summary>Reads a value from a text such as <c>1, 0, 0, 1, 20, 10.5</c>.</summary>
    /// <param name="s">Six numbers in the invariant culture, with commas between them.</param>
    /// <param name="result">The value, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out Matrix3x2F64 result)
    {
        Span<double> values = stackalloc double[6];
        var success = ValueText.TryParse(s, values);
        result = success ? new(values[0], values[1], values[2], values[3], values[4], values[5]) : default;
        return success;
    }

    static Matrix3x2F64 IParsable<Matrix3x2F64>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<Matrix3x2F64>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Matrix3x2F64 result) => TryParse(s, out result);

    static Matrix3x2F64 ISpanParsable<Matrix3x2F64>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<Matrix3x2F64>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Matrix3x2F64 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(Matrix3x2F64 value, string? format) => ValueText.Format([value.M11, value.M12, value.M21, value.M22, value.M31, value.M32], format);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(Matrix3x2F64 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format) => ValueText.TryFormat([value.M11, value.M12, value.M21, value.M22, value.M31, value.M32], destination, out charsWritten, format);

    // Rotations by quarters are common, and only an exact 0 keeps rectangles sharp. Math.PI is not exact, so its multiples miss them.
    internal static (double Sin, double Cos) SinCos(double radians)
    {
        const double quarter = Math.PI / 2;
        var quarters = Math.Round(radians / quarter);
        if (Math.Abs(quarters) <= 1 << 20 && Math.Abs(radians - quarters * quarter) <= 1e-15 * Math.Max(1, Math.Abs(radians)))
        {
            return ((int)quarters & 3) switch
            {
                0 => (0, 1),
                1 => (1, 0),
                2 => (0, -1),
                _ => (-1, 0),
            };
        }
        return Math.SinCos(radians);
    }

    // Everything that is not the bounds of finite numbers. Here, 0 times an infinite edge is 0: a direction that does not count.
    private static RectF64 TransformSpecialBounds(Matrix3x2F64 matrix, RectF64 rect)
    {
        if (!(rect.Left <= rect.Right && rect.Top <= rect.Bottom))
        {
            return RectF64.Empty;
        }

        var (left, right) = Range(matrix.M11, matrix.M21, matrix.M31);
        var (top, bottom) = Range(matrix.M12, matrix.M22, matrix.M32);
        return new(left, top, right, bottom);

        (double Min, double Max) Range(double x, double y, double translation)
        {
            double left = Multiply(x, rect.Left), right = Multiply(x, rect.Right), top = Multiply(y, rect.Top), bottom = Multiply(y, rect.Bottom);
            var min = Math.Min(left, right) + Math.Min(top, bottom) + translation;
            var max = Math.Max(left, right) + Math.Max(top, bottom) + translation;
            return (double.IsNaN(min) ? double.NegativeInfinity : min, double.IsNaN(max) ? double.PositiveInfinity : max);
        }

        static double Multiply(double factor, double edge) => factor == 0 ? 0 : factor * edge;
    }

    internal Vector128<double> Row0 => _row0;

    internal Vector128<double> Row1 => _row1;

    internal Vector128<double> Row2 => _row2;

    /// <summary>Compares the numbers of two matrices. <c>NaN</c> is never equal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(in Matrix3x2F64 left, in Matrix3x2F64 right)
        => VectorHelper.IsAllTrue(Vector128.Equals(left._row0, right._row0) & Vector128.Equals(left._row1, right._row1) & Vector128.Equals(left._row2, right._row2));

    /// <summary>Compares the numbers of two matrices.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(in Matrix3x2F64 left, in Matrix3x2F64 right) => !(left == right);

    /// <summary>Combines two transforms.</summary>
    /// <param name="left">The transform that is done first.</param>
    /// <param name="right">The transform that is done second.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Matrix3x2F64 operator *(in Matrix3x2F64 left, in Matrix3x2F64 right)
    {
        if (Sse2.IsSupported)
        {
            // The first two rows are the ones that all rows of a next product wait for.
            return new(
                VectorHelper.MultiplyRow(left._row0, right._row0, right._row1),
                VectorHelper.MultiplyRow(left._row1, right._row0, right._row1),
                VectorHelper.MultiplyRow(left._row2, right._row0, right._row1) + right._row2);
        }

        // From the last row to the first one. In the other order, the JIT for ARM64 moves a row of the result through memory.
        var row2 = VectorHelper.MultiplyRow(left._row2, right._row0, right._row1) + right._row2;
        var row1 = VectorHelper.MultiplyRow(left._row1, right._row0, right._row1);
        return new(VectorHelper.MultiplyRow(left._row0, right._row0, right._row1), row1, row2);
    }

    /// <summary>Converts to <see cref="float"/>. Each number becomes the nearest one, and an infinite one if it is too large.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Matrix3x2F32(in Matrix3x2F64 value) => Matrix3x2F32.FromRows(ToSingle(value._row0), ToSingle(value._row1), ToSingle(value._row2));

    /// <summary>Converts to a <see cref="Matrix3x2"/>. Each number becomes the nearest <see cref="float"/>, and an infinite one if it is too large.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Matrix3x2(in Matrix3x2F64 value) => Matrix3x2.Create(ToSingle(value._row0), ToSingle(value._row1), ToSingle(value._row2));

    /// <summary>Converts from a <see cref="Matrix3x2"/>, without a loss.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Matrix3x2F64(in Matrix3x2 value) => FromRows(value.X, value.Y, value.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Matrix3x2F64 FromRows(Vector2 row0, Vector2 row1, Vector2 row2)
        => new(Vector128.WidenLower(row0.AsVector128Unsafe()), Vector128.WidenLower(row1.AsVector128Unsafe()), Vector128.WidenLower(row2.AsVector128Unsafe()));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector2 ToSingle(Vector128<double> row) => VectorHelper.NarrowLower(row).AsVector2();
}
