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

/// <summary>A 4×4 transform in space, for flat pictures with perspective. Each number is a <see cref="double"/>.</summary>
/// <remarks>
/// <para>
/// A point is a row, as in <see cref="Matrix3x2F64"/> and <see cref="Matrix4x4"/>: <c>[x, y, z, 1] * M</c>. So <c>first * second</c> does
/// the first transform, then the second one.
/// </para>
/// <para>
/// The default value is not <see cref="Identity"/>: all its numbers are 0. In memory, the numbers are in the order
/// M11, M12, M13, M14, M21, M22, M23, M24, M31, M32, M33, M34, M41, M42, M43, M44, without a gap.
/// </para>
/// </remarks>
[DebuggerDisplay("[{M11}, {M12}, {M13}, {M14}] [{M21}, {M22}, {M23}, {M24}] [{M31}, {M32}, {M33}, {M34}] [{M41}, {M42}, {M43}, {M44}]")]
public readonly struct Matrix4x4F64 : IEquatable<Matrix4x4F64>, ISpanFormattable, ISpanParsable<Matrix4x4F64>
{
    private readonly Vector128<double> _row0Low;
    private readonly Vector128<double> _row0High;
    private readonly Vector128<double> _row1Low;
    private readonly Vector128<double> _row1High;
    private readonly Vector128<double> _row2Low;
    private readonly Vector128<double> _row2High;
    private readonly Vector128<double> _row3Low;
    private readonly Vector128<double> _row3High;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Matrix4x4F64(
        Vector128<double> row0Low, Vector128<double> row0High,
        Vector128<double> row1Low, Vector128<double> row1High,
        Vector128<double> row2Low, Vector128<double> row2High,
        Vector128<double> row3Low, Vector128<double> row3High)
    {
        _row0Low = row0Low;
        _row0High = row0High;
        _row1Low = row1Low;
        _row1High = row1High;
        _row2Low = row2Low;
        _row2High = row2High;
        _row3Low = row3Low;
        _row3High = row3High;
    }

    /// <summary>Creates a matrix from its sixteen numbers, in row-major order.</summary>
    /// <param name="m11">Row 1, column 1.</param>
    /// <param name="m12">Row 1, column 2.</param>
    /// <param name="m13">Row 1, column 3.</param>
    /// <param name="m14">Row 1, column 4.</param>
    /// <param name="m21">Row 2, column 1.</param>
    /// <param name="m22">Row 2, column 2.</param>
    /// <param name="m23">Row 2, column 3.</param>
    /// <param name="m24">Row 2, column 4.</param>
    /// <param name="m31">Row 3, column 1.</param>
    /// <param name="m32">Row 3, column 2.</param>
    /// <param name="m33">Row 3, column 3.</param>
    /// <param name="m34">Row 3, column 4.</param>
    /// <param name="m41">Row 4, column 1: horizontal translation.</param>
    /// <param name="m42">Row 4, column 2: vertical translation.</param>
    /// <param name="m43">Row 4, column 3: depth translation.</param>
    /// <param name="m44">Row 4, column 4.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Matrix4x4F64(
        double m11, double m12, double m13, double m14,
        double m21, double m22, double m23, double m24,
        double m31, double m32, double m33, double m34,
        double m41, double m42, double m43, double m44)
    {
        _row0Low = Vector128.Create(m11, m12);
        _row0High = Vector128.Create(m13, m14);
        _row1Low = Vector128.Create(m21, m22);
        _row1High = Vector128.Create(m23, m24);
        _row2Low = Vector128.Create(m31, m32);
        _row2High = Vector128.Create(m33, m34);
        _row3Low = Vector128.Create(m41, m42);
        _row3High = Vector128.Create(m43, m44);
    }

    /// <summary>Gets the matrix that changes nothing.</summary>
    public static Matrix4x4F64 Identity
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(
            Vector128.Create(1.0, 0.0), default,
            Vector128.Create(0.0, 1.0), default,
            default, Vector128.Create(1.0, 0.0),
            default, Vector128.Create(0.0, 1.0));
    }

    /// <summary>Gets row 1, column 1.</summary>
    public double M11
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row0Low.ToScalar();
    }

    /// <summary>Gets row 1, column 2.</summary>
    public double M12
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row0Low.GetElement(1);
    }

    /// <summary>Gets row 1, column 3.</summary>
    public double M13
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row0High.ToScalar();
    }

    /// <summary>Gets row 1, column 4.</summary>
    public double M14
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row0High.GetElement(1);
    }

    /// <summary>Gets row 2, column 1.</summary>
    public double M21
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row1Low.ToScalar();
    }

    /// <summary>Gets row 2, column 2.</summary>
    public double M22
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row1Low.GetElement(1);
    }

    /// <summary>Gets row 2, column 3.</summary>
    public double M23
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row1High.ToScalar();
    }

    /// <summary>Gets row 2, column 4.</summary>
    public double M24
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row1High.GetElement(1);
    }

    /// <summary>Gets row 3, column 1.</summary>
    public double M31
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row2Low.ToScalar();
    }

    /// <summary>Gets row 3, column 2.</summary>
    public double M32
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row2Low.GetElement(1);
    }

    /// <summary>Gets row 3, column 3.</summary>
    public double M33
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row2High.ToScalar();
    }

    /// <summary>Gets row 3, column 4.</summary>
    public double M34
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row2High.GetElement(1);
    }

    /// <summary>Gets row 4, column 1: the horizontal translation.</summary>
    public double M41
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row3Low.ToScalar();
    }

    /// <summary>Gets row 4, column 2: the vertical translation.</summary>
    public double M42
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row3Low.GetElement(1);
    }

    /// <summary>Gets row 4, column 3: the depth translation.</summary>
    public double M43
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row3High.ToScalar();
    }

    /// <summary>Gets row 4, column 4.</summary>
    public double M44
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _row3High.GetElement(1);
    }

    /// <summary>Gets whether this matrix changes nothing.</summary>
    public bool IsIdentity
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            var equal = Vector128.Equals(_row0Low, Vector128.Create(1.0, 0.0))
                & Vector128.Equals(_row0High, Vector128<double>.Zero)
                & Vector128.Equals(_row1Low, Vector128.Create(0.0, 1.0))
                & Vector128.Equals(_row1High, Vector128<double>.Zero)
                & Vector128.Equals(_row2Low, Vector128<double>.Zero)
                & Vector128.Equals(_row2High, Vector128.Create(1.0, 0.0))
                & Vector128.Equals(_row3Low, Vector128<double>.Zero)
                & Vector128.Equals(_row3High, Vector128.Create(0.0, 1.0));
            return VectorHelper.IsAllTrue(equal);
        }
    }

    /// <summary>Gets whether all sixteen numbers are finite: neither infinite nor <c>NaN</c>.</summary>
    public bool IsFinite
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            // The difference of an infinite number and itself is NaN.
            var zero = (_row0Low - _row0Low) + (_row0High - _row0High)
                + (_row1Low - _row1Low) + (_row1High - _row1High)
                + (_row2Low - _row2Low) + (_row2High - _row2High)
                + (_row3Low - _row3Low) + (_row3High - _row3High);
            return Vector128.EqualsAll(zero, Vector128<double>.Zero);
        }
    }

    /// <summary>Creates a matrix that moves in space.</summary>
    /// <param name="x">The distance to the right.</param>
    /// <param name="y">The distance to the bottom.</param>
    /// <param name="z">The distance toward the viewer.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Matrix4x4F64 CreateTranslation(double x, double y, double z) => new(
        Vector128.Create(1.0, 0.0), default,
        Vector128.Create(0.0, 1.0), default,
        default, Vector128.Create(1.0, 0.0),
        Vector128.Create(x, y), Vector128.Create(z, 1.0));

    /// <summary>Creates a matrix that scales, seen from the origin.</summary>
    /// <param name="x">The horizontal factor. A negative one mirrors left and right.</param>
    /// <param name="y">The vertical factor. A negative one mirrors top and bottom.</param>
    /// <param name="z">The depth factor.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Matrix4x4F64 CreateScale(double x, double y, double z) => new(
        Vector128.Create(x, 0.0), default,
        Vector128.Create(0.0, y), default,
        default, Vector128.Create(z, 0.0),
        default, Vector128.Create(0.0, 1.0));

    /// <summary>Creates a matrix that rotates around the x axis.</summary>
    /// <param name="radians">The angle. A positive one tilts the bottom edge toward the viewer, as CSS <c>rotateX</c> does.</param>
    /// <returns>The matrix. For quarters of a turn, such as <c>Math.PI / 2</c>, its numbers are exactly 0, 1 and -1.</returns>
    public static Matrix4x4F64 CreateRotationX(double radians)
    {
        var (sin, cos) = Matrix3x2F64.SinCos(radians);
        return new(
            1, 0, 0, 0,
            0, cos, sin, 0,
            0, 0 - sin, cos, 0,
            0, 0, 0, 1);
    }

    /// <summary>Creates a matrix that rotates around the y axis.</summary>
    /// <param name="radians">The angle. A positive one tilts the left edge toward the viewer, as CSS <c>rotateY</c> does.</param>
    /// <returns>The matrix. For quarters of a turn, such as <c>Math.PI / 2</c>, its numbers are exactly 0, 1 and -1.</returns>
    public static Matrix4x4F64 CreateRotationY(double radians)
    {
        var (sin, cos) = Matrix3x2F64.SinCos(radians);
        return new(
            cos, 0, 0 - sin, 0,
            0, 1, 0, 0,
            sin, 0, cos, 0,
            0, 0, 0, 1);
    }

    /// <summary>Creates a matrix that rotates around the z axis.</summary>
    /// <param name="radians">The angle. A positive one turns to the right on a screen, as <see cref="Matrix3x2F64.CreateRotation(double)"/> and CSS <c>rotateZ</c> do.</param>
    /// <returns>The matrix. For quarters of a turn, such as <c>Math.PI / 2</c>, its numbers are exactly 0, 1 and -1.</returns>
    public static Matrix4x4F64 CreateRotationZ(double radians)
    {
        var (sin, cos) = Matrix3x2F64.SinCos(radians);
        return new(
            cos, sin, 0, 0,
            0 - sin, cos, 0, 0,
            0, 0, 1, 0,
            0, 0, 0, 1);
    }

    /// <summary>Creates a matrix that rotates around an arbitrary axis through the origin, as CSS <c>rotate3d</c> does.</summary>
    /// <param name="axisX">The x component of the axis. The vector does not need to have length 1.</param>
    /// <param name="axisY">The y component of the axis.</param>
    /// <param name="axisZ">The z component of the axis.</param>
    /// <param name="radians">The angle.</param>
    /// <returns>
    /// The matrix. If the axis is zero and <paramref name="radians"/> is finite, the result is <see cref="Identity"/>, as in CSS.
    /// If any input is infinite or <c>NaN</c>, the matrix is not finite.
    /// </returns>
    public static Matrix4x4F64 CreateRotation(double axisX, double axisY, double axisZ, double radians)
    {
        var (sin, cos) = Matrix3x2F64.SinCos(radians);
        var max = Math.Max(Math.Abs(axisX), Math.Max(Math.Abs(axisY), Math.Abs(axisZ)));
        if (max == 0)
        {
            return double.IsFinite(sin) ? Identity : new(sin, sin, sin, sin, sin, sin, sin, sin, sin, sin, sin, sin, sin, sin, sin, sin);
        }

        // Scaling by the largest component prevents overflow for huge axes and underflow for tiny ones.
        var x = axisX / max;
        var y = axisY / max;
        var z = axisZ / max;
        var invLength = 1 / Math.Sqrt(x * x + y * y + z * z);
        x *= invLength;
        y *= invLength;
        z *= invLength;

        var t = 1 - cos;
        var tx = t * x;
        var ty = t * y;
        var tz = t * z;
        return new(
            0 + (tx * x + cos), 0 + (tx * y + z * sin), 0 + (tx * z - y * sin), 0,
            0 + (ty * x - z * sin), 0 + (ty * y + cos), 0 + (ty * z + x * sin), 0,
            0 + (tz * x + y * sin), 0 + (tz * y - x * sin), 0 + (tz * z + cos), 0,
            0, 0, 0, 1);
    }

    /// <summary>Creates a perspective matrix with the viewer at <c>(0, 0, distance)</c>, as CSS <c>perspective(d)</c> does.</summary>
    /// <param name="distance">
    /// The distance from the plane <c>z = 0</c> to the viewer. Points at <c>z = 0</c> keep their coordinates; points with larger <c>z</c>
    /// grow until <c>z = distance</c>, where <c>w = 0</c>. <see cref="double.PositiveInfinity"/> gives <see cref="Identity"/>; <c>0</c>
    /// or <c>NaN</c> gives a matrix that is not finite. This uses the raw formula <c>M34 = -1 / distance</c>; CSS callers validate and clamp
    /// distances below 1 px themselves.
    /// </param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Matrix4x4F64 CreatePerspective(double distance) => new(
        Vector128.Create(1.0, 0.0), default,
        Vector128.Create(0.0, 1.0), default,
        default, Vector128.Create(1.0, 0 - 1 / distance),
        default, Vector128.Create(0.0, 1.0));

    /// <summary>Creates a perspective matrix with a vanishing point, as CSS <c>perspective</c> and <c>perspective-origin</c> do.</summary>
    /// <param name="distance">
    /// The distance from the plane <c>z = 0</c> to the viewer. <see cref="double.PositiveInfinity"/> gives <see cref="Identity"/> if
    /// <paramref name="origin"/> is finite; <c>0</c> or <c>NaN</c> gives a matrix that is not finite. This uses the raw formula without CSS
    /// distance clamping.
    /// </param>
    /// <param name="origin">The point on the plane <c>z = 0</c> toward which lines parallel to the z axis converge.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Matrix4x4F64 CreatePerspective(double distance, PointF64 origin)
    {
        var inv = 0 - 1 / distance;
        return new(
            Vector128.Create(1.0, 0.0), default,
            Vector128.Create(0.0, 1.0), default,
            Vector128.Create(0 + origin.X * inv, 0 + origin.Y * inv), Vector128.Create(1.0, inv),
            default, Vector128.Create(0.0, 1.0));
    }

    /// <summary>Transforms a point on the plane (<c>z = 0, w = 1</c>) to homogeneous coordinates, before the division by <c>w</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (double X, double Y, double Z, double W) Transform(PointF64 point)
    {
        var low = VectorHelper.MultiplyRow(point.Vector, _row0Low, _row1Low) + _row3Low;
        var high = VectorHelper.MultiplyRow(point.Vector, _row0High, _row1High) + _row3High;
        return (low.ToScalar(), low.GetElement(1), high.ToScalar(), high.GetElement(1));
    }

    /// <summary>Transforms a point in space (<c>w = 1</c>) to homogeneous coordinates, before the division by <c>w</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (double X, double Y, double Z, double W) Transform(double x, double y, double z)
    {
        var low = _row0Low * x + _row1Low * y + _row2Low * z + _row3Low;
        var high = _row0High * x + _row1High * y + _row2High * z + _row3High;
        return (low.ToScalar(), low.GetElement(1), high.ToScalar(), high.GetElement(1));
    }

    /// <summary>Computes the matrix that takes this transform back.</summary>
    /// <param name="result">The inverse matrix, or the default value if there is none.</param>
    /// <returns>
    /// <c>false</c> if the matrix is singular, or comes so close to it that rounding errors would decide the result, or if a number of the
    /// matrix or of its inverse is not finite. Tiny and huge scales have an inverse, as long as <see cref="double"/> can hold it.
    /// </returns>
    public bool TryInvert(out Matrix4x4F64 result)
    {
        // Fast path: every non-zero element lies in [2^-120, 2^120], so after power-of-two row equilibration every entry is in [2^-240, 2),
        // every 4-fold product is >= 2^-960, and magnitude * 2^-48 >= 2^-1008 (normal, never underflows or overflows).
        var minSafe = Vector128.Create(Math.ScaleB(1.0, -120));
        var maxSafe = Vector128.Create(Math.ScaleB(1.0, 120));
        var safe = IsSafeRange(_row0Low, minSafe, maxSafe)
            & IsSafeRange(_row0High, minSafe, maxSafe)
            & IsSafeRange(_row1Low, minSafe, maxSafe)
            & IsSafeRange(_row1High, minSafe, maxSafe)
            & IsSafeRange(_row2Low, minSafe, maxSafe)
            & IsSafeRange(_row2High, minSafe, maxSafe)
            & IsSafeRange(_row3Low, minSafe, maxSafe)
            & IsSafeRange(_row3High, minSafe, maxSafe);
        if (!VectorHelper.IsAllTrue(safe))
        {
            return TryInvertExtreme(out result);
        }

        // Power-of-two row equilibration: exact (zero mantissa rounding) and prevents 2x2 or 4x4 overflow/underflow.
        var r0 = RowMaxAbs(_row0Low, _row0High);
        var r1 = RowMaxAbs(_row1Low, _row1High);
        var r2 = RowMaxAbs(_row2Low, _row2High);
        var r3 = RowMaxAbs(_row3Low, _row3High);
        if (r0 == 0 || r1 == 0 || r2 == 0 || r3 == 0)
        {
            result = default;
            return false;
        }

        double s0Row = InvPowerOfTwo(r0), s1Row = InvPowerOfTwo(r1), s2Row = InvPowerOfTwo(r2), s3Row = InvPowerOfTwo(r3);
        var row0Low = _row0Low * s0Row;
        var row0High = _row0High * s0Row;
        var row1Low = _row1Low * s1Row;
        var row1High = _row1High * s1Row;
        var row2Low = _row2Low * s2Row;
        var row2High = _row2High * s2Row;
        var row3Low = _row3Low * s3Row;
        var row3High = _row3High * s3Row;

        double a00 = row0Low.ToScalar(), a01 = row0Low.GetElement(1), a02 = row0High.ToScalar(), a03 = row0High.GetElement(1);
        double a10 = row1Low.ToScalar(), a11 = row1Low.GetElement(1), a12 = row1High.ToScalar(), a13 = row1High.GetElement(1);
        double a20 = row2Low.ToScalar(), a21 = row2Low.GetElement(1), a22 = row2High.ToScalar(), a23 = row2High.GetElement(1);
        double a30 = row3Low.ToScalar(), a31 = row3Low.GetElement(1), a32 = row3High.ToScalar(), a33 = row3High.GetElement(1);

        // Twelve 2x2 minors and their magnitude bounds, whose 6-term combination equals perm(|A|).
        double p0 = a00 * a11, q0 = a01 * a10, s0 = p0 - q0, ms0 = Math.Abs(p0) + Math.Abs(q0);
        double p1 = a00 * a12, q1 = a02 * a10, s1 = p1 - q1, ms1 = Math.Abs(p1) + Math.Abs(q1);
        double p2 = a00 * a13, q2 = a03 * a10, s2 = p2 - q2, ms2 = Math.Abs(p2) + Math.Abs(q2);
        double p3 = a01 * a12, q3 = a02 * a11, s3 = p3 - q3, ms3 = Math.Abs(p3) + Math.Abs(q3);
        double p4 = a01 * a13, q4 = a03 * a11, s4 = p4 - q4, ms4 = Math.Abs(p4) + Math.Abs(q4);
        double p5 = a02 * a13, q5 = a03 * a12, s5 = p5 - q5, ms5 = Math.Abs(p5) + Math.Abs(q5);

        double u0 = a20 * a31, v0 = a21 * a30, c0 = u0 - v0, mc0 = Math.Abs(u0) + Math.Abs(v0);
        double u1 = a20 * a32, v1 = a22 * a30, c1 = u1 - v1, mc1 = Math.Abs(u1) + Math.Abs(v1);
        double u2 = a20 * a33, v2 = a23 * a30, c2 = u2 - v2, mc2 = Math.Abs(u2) + Math.Abs(v2);
        double u3 = a21 * a32, v3 = a22 * a31, c3 = u3 - v3, mc3 = Math.Abs(u3) + Math.Abs(v3);
        double u4 = a21 * a33, v4 = a23 * a31, c4 = u4 - v4, mc4 = Math.Abs(u4) + Math.Abs(v4);
        double u5 = a22 * a33, v5 = a23 * a32, c5 = u5 - v5, mc5 = Math.Abs(u5) + Math.Abs(v5);

        var determinant = s0 * c5 - s1 * c4 + s2 * c3 + s3 * c2 - s4 * c1 + s5 * c0;
        var magnitude = ms0 * mc5 + ms1 * mc4 + ms2 * mc3 + ms3 * mc2 + ms4 * mc1 + ms5 * mc0;
        const double roundingError = 1.0 / (1L << 48);
        if (!(Math.Abs(determinant) > magnitude * roundingError))
        {
            result = default;
            return false;
        }

        if (Math.Abs(determinant) < Math.ScaleB(1.0, -500))
        {
            return TryInvertExtreme(out result);
        }

        // Since A = S * M, M^-1 = A^-1 * S: column j of adj(A) is scaled by s_j / det(A).
        var detVector = Vector128.Create(determinant);
        var scaleLow = Vector128.Create(s0Row, s1Row) / detVector;
        var scaleHigh = Vector128.Create(s2Row, s3Row) / detVector;

        // Adding zero turns -0.0 into +0.0 without changing any other value.
        var zero = Vector128<double>.Zero;
        var inv0Low = (Vector128.Create(a11 * c5 - a12 * c4 + a13 * c3, -a01 * c5 + a02 * c4 - a03 * c3) * scaleLow) + zero;
        var inv0High = (Vector128.Create(a31 * s5 - a32 * s4 + a33 * s3, -a21 * s5 + a22 * s4 - a23 * s3) * scaleHigh) + zero;
        var inv1Low = (Vector128.Create(-a10 * c5 + a12 * c2 - a13 * c1, a00 * c5 - a02 * c2 + a03 * c1) * scaleLow) + zero;
        var inv1High = (Vector128.Create(-a30 * s5 + a32 * s2 - a33 * s1, a20 * s5 - a22 * s2 + a23 * s1) * scaleHigh) + zero;
        var inv2Low = (Vector128.Create(a10 * c4 - a11 * c2 + a13 * c0, -a00 * c4 + a01 * c2 - a03 * c0) * scaleLow) + zero;
        var inv2High = (Vector128.Create(a30 * s4 - a31 * s2 + a33 * s0, -a20 * s4 + a21 * s2 - a23 * s0) * scaleHigh) + zero;
        var inv3Low = (Vector128.Create(-a10 * c3 + a11 * c1 - a12 * c0, a00 * c3 - a01 * c1 + a02 * c0) * scaleLow) + zero;
        var inv3High = (Vector128.Create(-a30 * s3 + a31 * s1 - a32 * s0, a20 * s3 - a21 * s1 + a22 * s0) * scaleHigh) + zero;

        var inverse = new Matrix4x4F64(inv0Low, inv0High, inv1Low, inv1High, inv2Low, inv2High, inv3Low, inv3High);
        var isFinite = inverse.IsFinite;
        result = isFinite ? inverse : default;
        return isFinite;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<double> IsSafeRange(Vector128<double> value, Vector128<double> minSafe, Vector128<double> maxSafe)
        {
            var abs = Vector128.Abs(value);
            return Vector128.Equals(abs, Vector128<double>.Zero) | (Vector128.GreaterThanOrEqual(abs, minSafe) & Vector128.LessThanOrEqual(abs, maxSafe));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double RowMaxAbs(Vector128<double> low, Vector128<double> high)
        {
            var max = Vector128.MaxNative(Vector128.Abs(low), Vector128.Abs(high));
            return double.MaxNative(max.ToScalar(), max.GetElement(1));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double InvPowerOfTwo(double value)
        {
            var exponent = Math.Clamp(Math.ILogB(value), -1022, 1022);
            return BitConverter.Int64BitsToDouble((long)(1023 - exponent) << 52);
        }
    }

    // Exponent-separated fallback for matrices with extreme scales, tiny non-zero entries, or tiny determinants:
    // no intermediate product or division can overflow or underflow.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryInvertExtreme(out Matrix4x4F64 result)
    {
        if (!IsFinite)
        {
            result = default;
            return false;
        }

        ScaledDouble a00 = ScaledDouble.From(M11), a01 = ScaledDouble.From(M12), a02 = ScaledDouble.From(M13), a03 = ScaledDouble.From(M14);
        ScaledDouble a10 = ScaledDouble.From(M21), a11 = ScaledDouble.From(M22), a12 = ScaledDouble.From(M23), a13 = ScaledDouble.From(M24);
        ScaledDouble a20 = ScaledDouble.From(M31), a21 = ScaledDouble.From(M32), a22 = ScaledDouble.From(M33), a23 = ScaledDouble.From(M34);
        ScaledDouble a30 = ScaledDouble.From(M41), a31 = ScaledDouble.From(M42), a32 = ScaledDouble.From(M43), a33 = ScaledDouble.From(M44);

        var (s0, ms0) = Minor(a00, a11, a01, a10);
        var (s1, ms1) = Minor(a00, a12, a02, a10);
        var (s2, ms2) = Minor(a00, a13, a03, a10);
        var (s3, ms3) = Minor(a01, a12, a02, a11);
        var (s4, ms4) = Minor(a01, a13, a03, a11);
        var (s5, ms5) = Minor(a02, a13, a03, a12);

        var (c0, mc0) = Minor(a20, a31, a21, a30);
        var (c1, mc1) = Minor(a20, a32, a22, a30);
        var (c2, mc2) = Minor(a20, a33, a23, a30);
        var (c3, mc3) = Minor(a21, a32, a22, a31);
        var (c4, mc4) = Minor(a21, a33, a23, a31);
        var (c5, mc5) = Minor(a22, a33, a23, a32);

        var determinant = s0 * c5 - s1 * c4 + s2 * c3 + s3 * c2 - s4 * c1 + s5 * c0;
        var magnitude = ms0 * mc5 + ms1 * mc4 + ms2 * mc3 + ms3 * mc2 + ms4 * mc1 + ms5 * mc0;
        if (determinant.Mantissa == 0 || !determinant.AbsGreaterThan(magnitude.ScaleExponent(-48)))
        {
            result = default;
            return false;
        }

        var inverse = new Matrix4x4F64(
            Cell(a11 * c5 - a12 * c4 + a13 * c3, determinant),
            Cell(-a01 * c5 + a02 * c4 - a03 * c3, determinant),
            Cell(a31 * s5 - a32 * s4 + a33 * s3, determinant),
            Cell(-a21 * s5 + a22 * s4 - a23 * s3, determinant),
            Cell(-a10 * c5 + a12 * c2 - a13 * c1, determinant),
            Cell(a00 * c5 - a02 * c2 + a03 * c1, determinant),
            Cell(-a30 * s5 + a32 * s2 - a33 * s1, determinant),
            Cell(a20 * s5 - a22 * s2 + a23 * s1, determinant),
            Cell(a10 * c4 - a11 * c2 + a13 * c0, determinant),
            Cell(-a00 * c4 + a01 * c2 - a03 * c0, determinant),
            Cell(a30 * s4 - a31 * s2 + a33 * s0, determinant),
            Cell(-a20 * s4 + a21 * s2 - a23 * s0, determinant),
            Cell(-a10 * c3 + a11 * c1 - a12 * c0, determinant),
            Cell(a00 * c3 - a01 * c1 + a02 * c0, determinant),
            Cell(-a30 * s3 + a31 * s1 - a32 * s0, determinant),
            Cell(a20 * s3 - a21 * s1 + a22 * s0, determinant));

        var isFinite = inverse.IsFinite;
        result = isFinite ? inverse : default;
        return isFinite;

        static (ScaledDouble Value, ScaledDouble Bound) Minor(ScaledDouble x0, ScaledDouble y0, ScaledDouble x1, ScaledDouble y1)
        {
            var p = x0 * y0;
            var q = x1 * y1;
            return (p - q, p.Abs() + q.Abs());
        }

        static double Cell(ScaledDouble cofactor, ScaledDouble det) => 0 + (cofactor / det).ToDouble();
    }

    private readonly struct ScaledDouble(double mantissa, int exponent)
    {
        public readonly double Mantissa = mantissa;
        public readonly int Exponent = exponent;

        public static ScaledDouble From(double value)
        {
            if (value == 0)
            {
                return default;
            }
            var exponent = Math.ILogB(value);
            return new(Math.ScaleB(value, -exponent), exponent);
        }

        public ScaledDouble Abs() => new(Math.Abs(Mantissa), Exponent);

        public ScaledDouble ScaleExponent(int delta) => Mantissa == 0 ? default : new(Mantissa, Exponent + delta);

        public bool AbsGreaterThan(ScaledDouble other)
        {
            var leftAbs = Math.Abs(Mantissa);
            var rightAbs = Math.Abs(other.Mantissa);
            if (leftAbs == 0)
            {
                return false;
            }
            if (rightAbs == 0)
            {
                return true;
            }
            return Exponent != other.Exponent ? Exponent > other.Exponent : leftAbs > rightAbs;
        }

        public double ToDouble() => Mantissa == 0 ? 0 : Math.ScaleB(Mantissa, Exponent);

        public static ScaledDouble operator -(ScaledDouble value) => new(-value.Mantissa, value.Exponent);

        public static ScaledDouble operator +(ScaledDouble left, ScaledDouble right)
        {
            if (left.Mantissa == 0)
            {
                return right;
            }
            if (right.Mantissa == 0)
            {
                return left;
            }
            if (left.Exponent < right.Exponent)
            {
                (left, right) = (right, left);
            }
            var difference = left.Exponent - right.Exponent;
            if (difference > 60)
            {
                return left;
            }
            var sum = left.Mantissa + Math.ScaleB(right.Mantissa, -difference);
            if (sum == 0)
            {
                return default;
            }
            var shift = Math.ILogB(sum);
            return new(Math.ScaleB(sum, -shift), left.Exponent + shift);
        }

        public static ScaledDouble operator -(ScaledDouble left, ScaledDouble right) => left + (-right);

        public static ScaledDouble operator *(ScaledDouble left, ScaledDouble right)
        {
            if (left.Mantissa == 0 || right.Mantissa == 0)
            {
                return default;
            }
            var product = left.Mantissa * right.Mantissa;
            var exponent = left.Exponent + right.Exponent;
            if (Math.Abs(product) >= 2.0)
            {
                product *= 0.5;
                exponent++;
            }
            return new(product, exponent);
        }

        public static ScaledDouble operator /(ScaledDouble left, ScaledDouble right)
        {
            if (left.Mantissa == 0)
            {
                return default;
            }
            var quotient = left.Mantissa / right.Mantissa;
            var exponent = left.Exponent - right.Exponent;
            if (Math.Abs(quotient) < 1.0)
            {
                quotient *= 2.0;
                exponent--;
            }
            return new(quotient, exponent);
        }
    }

    /// <summary>Compares the numbers of this matrix with those of another one.</summary>
    /// <remarks>As for every number in .NET, <c>NaN</c> equals <c>NaN</c> here, but not with the operator <c>==</c>.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Matrix4x4F64 other)
    {
        var equal = EqualOrNaN(_row0Low, other._row0Low)
            & EqualOrNaN(_row0High, other._row0High)
            & EqualOrNaN(_row1Low, other._row1Low)
            & EqualOrNaN(_row1High, other._row1High)
            & EqualOrNaN(_row2Low, other._row2Low)
            & EqualOrNaN(_row2High, other._row2High)
            & EqualOrNaN(_row3Low, other._row3Low)
            & EqualOrNaN(_row3High, other._row3High);
        return VectorHelper.IsAllTrue(equal);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<double> EqualOrNaN(Vector128<double> left, Vector128<double> right)
            => Vector128.Equals(left, right) | ~(Vector128.Equals(left, left) | Vector128.Equals(right, right));
    }

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is Matrix4x4F64 other && Equals(other);

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode() => HashCode.Combine(
        HashCode.Combine(M11, M12, M13, M14, M21, M22, M23, M24),
        HashCode.Combine(M31, M32, M33, M34, M41, M42, M43, M44));

    /// <summary>
    /// Returns the text of this value, as sixteen numbers separated by commas. It is the same in every culture, and <see cref="Parse(string)"/> reads it.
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

    /// <summary>Reads a value from a text of sixteen numbers separated by commas.</summary>
    /// <param name="s">Sixteen numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is null.</exception>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static Matrix4x4F64 Parse(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan());
    }

    /// <summary>Reads a value from a text of sixteen numbers separated by commas.</summary>
    /// <param name="s">Sixteen numbers in the invariant culture, with commas between them.</param>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static Matrix4x4F64 Parse(ReadOnlySpan<char> s)
    {
        if (!TryParse(s, out var result))
        {
            ValueText.ThrowInvalidFormat(s, nameof(Matrix4x4F64), "m11, m12, m13, m14, m21, m22, m23, m24, m31, m32, m33, m34, m41, m42, m43, m44");
        }
        return result;
    }

    /// <summary>Reads a value from a text of sixteen numbers separated by commas.</summary>
    /// <param name="s">Sixteen numbers in the invariant culture, with commas between them.</param>
    /// <param name="result">The value, or the default one if the text has another form.</param>
    /// <returns><c>false</c> if the text has another form.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, out Matrix4x4F64 result)
    {
        Span<double> values = stackalloc double[16];
        var success = ValueText.TryParse(s, values);
        result = success
            ? new(
                values[0], values[1], values[2], values[3],
                values[4], values[5], values[6], values[7],
                values[8], values[9], values[10], values[11],
                values[12], values[13], values[14], values[15])
            : default;
        return success;
    }

    static Matrix4x4F64 IParsable<Matrix4x4F64>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<Matrix4x4F64>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Matrix4x4F64 result) => TryParse(s, out result);

    static Matrix4x4F64 ISpanParsable<Matrix4x4F64>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Parse(s);

    static bool ISpanParsable<Matrix4x4F64>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Matrix4x4F64 result) => TryParse(s, out result);

    // The slow methods take the value, not its address: a value with a known address would stay in memory in the whole method that calls them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string ToString(Matrix4x4F64 value, string? format) => ValueText.Format(
        [value.M11, value.M12, value.M13, value.M14, value.M21, value.M22, value.M23, value.M24, value.M31, value.M32, value.M33, value.M34, value.M41, value.M42, value.M43, value.M44],
        format);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryFormat(Matrix4x4F64 value, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format) => ValueText.TryFormat(
        [value.M11, value.M12, value.M13, value.M14, value.M21, value.M22, value.M23, value.M24, value.M31, value.M32, value.M33, value.M34, value.M41, value.M42, value.M43, value.M44],
        destination,
        out charsWritten,
        format);

    /// <summary>Compares the numbers of two matrices. <c>NaN</c> is never equal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(in Matrix4x4F64 left, in Matrix4x4F64 right)
    {
        var equal = Vector128.Equals(left._row0Low, right._row0Low)
            & Vector128.Equals(left._row0High, right._row0High)
            & Vector128.Equals(left._row1Low, right._row1Low)
            & Vector128.Equals(left._row1High, right._row1High)
            & Vector128.Equals(left._row2Low, right._row2Low)
            & Vector128.Equals(left._row2High, right._row2High)
            & Vector128.Equals(left._row3Low, right._row3Low)
            & Vector128.Equals(left._row3High, right._row3High);
        return VectorHelper.IsAllTrue(equal);
    }

    /// <summary>Compares the numbers of two matrices.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(in Matrix4x4F64 left, in Matrix4x4F64 right) => !(left == right);

    /// <summary>Combines two transforms.</summary>
    /// <param name="left">The transform that is done first.</param>
    /// <param name="right">The transform that is done second.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Matrix4x4F64 operator *(in Matrix4x4F64 left, in Matrix4x4F64 right)
        => Avx.IsSupported ? MultiplyVector256(left, right) : MultiplyVector128(left, right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Matrix4x4F64 MultiplyVector256(in Matrix4x4F64 left, in Matrix4x4F64 right)
    {
        var r0 = Vector256.Create(right._row0Low, right._row0High);
        var r1 = Vector256.Create(right._row1Low, right._row1High);
        var r2 = Vector256.Create(right._row2Low, right._row2High);
        var r3 = Vector256.Create(right._row3Low, right._row3High);

        var row0 = r0 * left.M11 + r1 * left.M12 + r2 * left.M13 + r3 * left.M14;
        var row1 = r0 * left.M21 + r1 * left.M22 + r2 * left.M23 + r3 * left.M24;
        var row2 = r0 * left.M31 + r1 * left.M32 + r2 * left.M33 + r3 * left.M34;
        var row3 = r0 * left.M41 + r1 * left.M42 + r2 * left.M43 + r3 * left.M44;

        return new(
            row0.GetLower(), row0.GetUpper(),
            row1.GetLower(), row1.GetUpper(),
            row2.GetLower(), row2.GetUpper(),
            row3.GetLower(), row3.GetUpper());
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Matrix4x4F64 MultiplyVector128(in Matrix4x4F64 left, in Matrix4x4F64 right)
    {
        // Row by row so each row's scalars die before the next row starts, avoiding vector spills on x64 without AVX.
        var row0Low = MultiplyHalf(left._row0Low, left._row0High, right._row0Low, right._row1Low, right._row2Low, right._row3Low);
        var row0High = MultiplyHalf(left._row0Low, left._row0High, right._row0High, right._row1High, right._row2High, right._row3High);
        var row1Low = MultiplyHalf(left._row1Low, left._row1High, right._row0Low, right._row1Low, right._row2Low, right._row3Low);
        var row1High = MultiplyHalf(left._row1Low, left._row1High, right._row0High, right._row1High, right._row2High, right._row3High);
        var row2Low = MultiplyHalf(left._row2Low, left._row2High, right._row0Low, right._row1Low, right._row2Low, right._row3Low);
        var row2High = MultiplyHalf(left._row2Low, left._row2High, right._row0High, right._row1High, right._row2High, right._row3High);
        var row3Low = MultiplyHalf(left._row3Low, left._row3High, right._row0Low, right._row1Low, right._row2Low, right._row3Low);
        var row3High = MultiplyHalf(left._row3Low, left._row3High, right._row0High, right._row1High, right._row2High, right._row3High);
        return new(row0Low, row0High, row1Low, row1High, row2Low, row2High, row3Low, row3High);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<double> MultiplyHalf(
            Vector128<double> leftLow, Vector128<double> leftHigh,
            Vector128<double> r0, Vector128<double> r1, Vector128<double> r2, Vector128<double> r3)
            => r0 * leftLow.ToScalar() + r1 * leftLow.GetElement(1) + r2 * leftHigh.ToScalar() + r3 * leftHigh.GetElement(1);
    }

    /// <summary>Converts a 2D transform to a 4×4 matrix in the plane <c>z = 0</c>, without a loss.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator Matrix4x4F64(in Matrix3x2F64 value) => new(
        value.Row0, default,
        value.Row1, default,
        default, Vector128.Create(1.0, 0.0),
        value.Row2, Vector128.Create(0.0, 1.0));

    /// <summary>Converts to a <see cref="Matrix4x4"/>. Each number becomes the nearest <see cref="float"/>, and an infinite one if it is too large.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Matrix4x4(in Matrix4x4F64 value) => new(
        (float)value.M11, (float)value.M12, (float)value.M13, (float)value.M14,
        (float)value.M21, (float)value.M22, (float)value.M23, (float)value.M24,
        (float)value.M31, (float)value.M32, (float)value.M33, (float)value.M34,
        (float)value.M41, (float)value.M42, (float)value.M43, (float)value.M44);

    /// <summary>Converts from a <see cref="Matrix4x4"/>, without a loss.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static explicit operator Matrix4x4F64(in Matrix4x4 value) => new(
        value.M11, value.M12, value.M13, value.M14,
        value.M21, value.M22, value.M23, value.M24,
        value.M31, value.M32, value.M33, value.M34,
        value.M41, value.M42, value.M43, value.M44);
}
