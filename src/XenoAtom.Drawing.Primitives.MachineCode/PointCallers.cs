using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.MachineCode;

/// <summary>Operations on points and sizes. They get references, so that no calling convention moves a value through the stack.</summary>
public static class PointCallers
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void PointF64Move(ref PointF64 point, ref SizeF64 size) => point = point + size * 2 - size;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void PointF64Difference(ref PointF64 left, ref PointF64 right, ref SizeF64 result) => result = -(left - right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool PointF64Equality(ref PointF64 left, ref PointF64 right) => left == right;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool PointF64Equals(ref PointF64 left, ref PointF64 right) => left.Equals(right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void PointF64MinMax(ref PointF64 left, ref PointF64 right, ref SizeF64 result) => result = PointF64.Max(left, right) - PointF64.Min(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool SizeF64Equality(ref SizeF64 left, ref SizeF64 right) => left == right;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool SizeF64IsEmpty(ref SizeF64 size) => size.IsEmpty;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void PointF64Lerp(ref PointF64 from, ref PointF64 to, double amount) => from = PointF64.Lerp(from, to, amount);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void SizeF64Lerp(ref SizeF64 from, ref SizeF64 to, double amount) => from = SizeF64.Lerp(from, to, amount);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static double PointF64Distance(ref PointF64 left, ref PointF64 right) => PointF64.Distance(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static double SizeF64Products(ref SizeF64 left, ref SizeF64 right) => SizeF64.Dot(left, right) + SizeF64.Cross(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool PointF64IsFinite(ref PointF64 point) => point.IsFinite;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static double PointF64Deconstruct(ref PointF64 point)
    {
        var (x, y) = point;
        return x * y;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void PointF64Sum(PointF64[] points, ref SizeF64 result)
    {
        var sum = SizeF64.Zero;
        foreach (var point in points)
        {
            sum += point - PointF64.Zero;
        }
        result = sum;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void PointF32Move(ref PointF32 point, ref SizeF32 size) => point = point + size * 2 - size;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void PointF32Difference(ref PointF32 left, ref PointF32 right, ref SizeF32 result) => result = -(left - right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool PointF32Equality(ref PointF32 left, ref PointF32 right) => left == right;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool PointF32Equals(ref PointF32 left, ref PointF32 right) => left.Equals(right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void PointF32MinMax(ref PointF32 left, ref PointF32 right, ref SizeF32 result) => result = PointF32.Max(left, right) - PointF32.Min(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool SizeF32Equality(ref SizeF32 left, ref SizeF32 right) => left == right;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool SizeF32IsEmpty(ref SizeF32 size) => size.IsEmpty;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void PointF32Lerp(ref PointF32 from, ref PointF32 to, float amount) => from = PointF32.Lerp(from, to, amount);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void SizeF32Lerp(ref SizeF32 from, ref SizeF32 to, float amount) => from = SizeF32.Lerp(from, to, amount);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static float PointF32Distance(ref PointF32 left, ref PointF32 right) => PointF32.Distance(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static float SizeF32Products(ref SizeF32 left, ref SizeF32 right) => SizeF32.Dot(left, right) + SizeF32.Cross(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool PointF32IsFinite(ref PointF32 point) => point.IsFinite;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static float PointF32Deconstruct(ref PointF32 point)
    {
        var (x, y) = point;
        return x * y;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void PointF32Sum(PointF32[] points, ref SizeF32 result)
    {
        var sum = SizeF32.Zero;
        foreach (var point in points)
        {
            sum += point - PointF32.Zero;
        }
        result = sum;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Point32Move(ref Point32 point, ref Size32 size) => point = point + size * 2 - size;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Point32Difference(ref Point32 left, ref Point32 right, ref Size32 result) => result = -(left - right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Point32Equality(ref Point32 left, ref Point32 right) => left == right;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Point32Equals(ref Point32 left, ref Point32 right) => left.Equals(right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Point32MinMax(ref Point32 left, ref Point32 right, ref Size32 result) => result = Point32.Max(left, right) - Point32.Min(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Size32Equality(ref Size32 left, ref Size32 right) => left == right;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Size32IsEmpty(ref Size32 size) => size.IsEmpty;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Point32Sum(Point32[] points, ref Size32 result)
    {
        var sum = Size32.Zero;
        foreach (var point in points)
        {
            sum += point - Point32.Zero;
        }
        result = sum;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void PointF64ToPointF32(ref PointF64 point, ref PointF32 result) => result = (PointF32)point;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void PointF64ToPoint32(ref PointF64 point, ref Point32 result) => result = (Point32)point;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void PointF32ToPointF64(ref PointF32 point, ref PointF64 result) => result = point;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Point32ToPointF64(ref Point32 point, ref PointF64 result) => result = point;

    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackLimit("The text is made in a branch that never runs. The point must not leave its registers for it, except in that branch.", Calls = 1, Arm64 = 2, UnixX64 = 4, WindowsX64 = 5)]
    public static string? PointF64ToString(ref PointF64 start, ref SizeF64 step, int count)
    {
        string? text = null;
        var point = start;
        for (var i = 0; i < count; i++)
        {
            point += step;
            if (point.X > 1000)
            {
                text = point.ToString();
            }
        }
        start = point;
        return text;
    }
}
