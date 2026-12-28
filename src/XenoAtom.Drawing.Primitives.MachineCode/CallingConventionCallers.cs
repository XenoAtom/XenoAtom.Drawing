using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.MachineCode;

/// <summary>
/// Methods that get and return values. The calling convention of the platform decides what stays in registers, and the limits say what is
/// known of each one. All others in this project get references.
/// </summary>
public static class CallingConventionCallers
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackLimit("System V passes a struct with vectors in memory", UnixX64 = 2)]
    public static PointF64 PointF64(PointF64 from, PointF64 to, double amount) => from + (to - from) * amount;

    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackLimit("ARM64 returns two floats in two registers", Arm64 = 2)]
    public static PointF32 PointF32(PointF32 from, PointF32 to, float amount) => from + (to - from) * amount;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Point32 Point32(Point32 from, Size32 offset) => from + offset + offset;

    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackLimit("System V passes a struct with vectors in memory", UnixX64 = 3)]
    public static RectF64 RectF64(RectF64 rect, SizeF64 offset) => rect.Offset(offset);

    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackLimit("System V passes a struct with vectors in memory", UnixX64 = 4)]
    public static RectF64 RectF64Intersect(RectF64 left, RectF64 right) => Drawing.RectF64.Intersect(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackLimit("System V passes a struct with vectors in memory", UnixX64 = 3)]
    public static bool RectF64Contains(RectF64 rect, PointF64 point) => rect.Contains(point);

    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackLimit("System V passes a struct with vectors in memory", UnixX64 = 1)]
    public static RectF32 RectF32(RectF32 rect, SizeF32 offset) => rect.Offset(offset);

    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackLimit("System V passes a struct with vectors in memory", UnixX64 = 2)]
    public static Rect32 Rect32(Rect32 left, Rect32 right) => Drawing.Rect32.Intersect(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackLimit("System V passes a struct with vectors in memory", UnixX64 = 4)]
    public static RectF64 InsetsF64(RectF64 rect, InsetsF64 insets) => rect.Deflate(insets);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Matrix3x2F64 Matrix3x2F64(in Matrix3x2F64 left, in Matrix3x2F64 right) => left * right;

    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackLimit("The JIT exchanges the two registers of the result through memory", UnixX64 = 2)]
    public static PointF64 Matrix3x2F64Transform(in Matrix3x2F64 matrix, PointF64 point) => matrix.Transform(point);

    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(190)]
    [StackLimit("Without AVX, x64 has 16 vector registers for 8 output and 8 right half-rows; ARM64 and x64 with AVX use none.", X64WithoutAvx = 4)]
    public static Matrix4x4F64 Matrix4x4F64(in Matrix4x4F64 left, in Matrix4x4F64 right) => left * right;

    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackLimit("System V passes a struct with vectors in memory", UnixX64 = 1)]
    public static double Matrix4x4F64Transform(in Matrix4x4F64 matrix, PointF64 point)
    {
        var (x, y, z, w) = matrix.Transform(point);
        return (x + y + z) / w;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(70)]
    [StackLimit("System V passes a struct with vectors in memory", UnixX64 = 2)]
    public static Color Color(Color from, Color to, double amount) => Drawing.Color.Lerp(from, to, amount);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static ColorRgba8 ColorRgba8(ColorRgba8 color, byte alpha) => color.WithAlpha(alpha);
}
