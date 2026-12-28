using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.MachineCode;

/// <summary>Operations on matrices. They get references, so that no calling convention moves a value through the stack.</summary>
public static class MatrixCallers
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void TransformPoint(ref Matrix3x2F64 matrix, ref PointF64 point) => point = matrix.Transform(point);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void TransformVector(ref Matrix3x2F64 matrix, ref SizeF64 vector) => vector = matrix.Transform(vector);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Multiply(ref Matrix3x2F64 left, ref Matrix3x2F64 right) => left = left * right;

    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(65)]
    public static void Lerp(ref Matrix3x2F64 from, ref Matrix3x2F64 to, double amount) => from = Matrix3x2F64.Lerp(from, to, amount);

    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(65)]
    public static void LerpParts(ref MatrixPartsF64 from, ref MatrixPartsF64 to, double amount) => from = MatrixPartsF64.Lerp(from, to, amount);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void PartsWithRotation(ref MatrixPartsF64 parts, double rotation) => parts = parts with { Rotation = rotation };

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool IsTranslation(ref Matrix3x2F64 matrix) => matrix.IsTranslation;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool IsScaleTranslation(ref Matrix3x2F64 matrix) => matrix.IsScaleTranslation;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool IsAxisAligned(ref Matrix3x2F64 matrix) => matrix.IsAxisAligned;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool IsIdentity(ref Matrix3x2F64 matrix) => matrix.IsIdentity;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Equality(ref Matrix3x2F64 left, ref Matrix3x2F64 right) => left == right;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ToMatrix3x2F32(ref Matrix3x2F64 matrix, ref Matrix3x2F32 result) => result = (Matrix3x2F32)matrix;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void TransformPointF32(ref Matrix3x2F32 matrix, ref PointF32 point) => point = matrix.Transform(point);

    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(75)]
    public static void MoveAndTransform(ref Matrix3x2F64 matrix, ref SizeF64 offset, ref PointF64 point)
        => point = (Matrix3x2F64.CreateTranslation(offset) * matrix * Matrix3x2F64.CreateScale(2)).Transform(point);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void TransformPoints(ref Matrix3x2F64 matrix, PointF64[] points)
    {
        var local = matrix;
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = local.Transform(points[i]);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(95)]
    [StackLimit("Infinite edges are computed in a method of their own, which gets copies of the matrix and the rectangle.", Calls = 1, Arm64 = 16, UnixX64 = 16, WindowsX64 = 20)]
    public static void TransformBounds(ref Matrix3x2F64 matrix, ref RectF64 rect) => rect = matrix.TransformBounds(rect);

    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(190)]
    [StackLimit("Without AVX, x64 has 16 vector registers for 8 output and 8 right half-rows; ARM64 and x64 with AVX use none.", X64WithoutAvx = 4)]
    public static void Multiply4x4(ref Matrix4x4F64 left, ref Matrix4x4F64 right, ref Matrix4x4F64 result) => result = left * right;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static double TransformPoint4x4(ref Matrix4x4F64 matrix, ref PointF64 point)
    {
        var (x, y, z, w) = matrix.Transform(point);
        return x + y + z + w;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool IsIdentity4x4(ref Matrix4x4F64 matrix) => matrix.IsIdentity;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool IsFinite4x4(ref Matrix4x4F64 matrix) => matrix.IsFinite;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Equality4x4(ref Matrix4x4F64 left, ref Matrix4x4F64 right) => left == right;
}
