using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.MachineCode;

/// <summary>Operations on rectangles and insets. They get references, so that no calling convention moves a value through the stack.</summary>
public static class RectCallers
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF64Intersect(ref RectF64 left, ref RectF64 right) => left = RectF64.Intersect(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF64Union(ref RectF64 left, ref RectF64 right) => left = RectF64.Union(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool RectF64IntersectsWith(ref RectF64 left, ref RectF64 right) => left.IntersectsWith(right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool RectF64ContainsPoint(ref RectF64 rect, ref PointF64 point) => rect.Contains(point);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool RectF64ContainsRect(ref RectF64 left, ref RectF64 right) => left.Contains(right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool RectF64IsEmpty(ref RectF64 rect) => rect.IsEmpty;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static double RectF64Area(ref RectF64 rect) => rect.Width * rect.Height;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF64Inflate(ref RectF64 rect, double amount) => rect = rect.Inflate(amount);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF64Offset(ref RectF64 rect, ref SizeF64 offset) => rect = rect.Offset(offset);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF64FromCornerAndSize(ref PointF64 corner, ref SizeF64 size, ref RectF64 result) => result = new RectF64(corner, size);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF64FromPoints(ref PointF64 first, ref PointF64 second, ref RectF64 result) => result = RectF64.FromPoints(first, second);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool RectF64Equality(ref RectF64 left, ref RectF64 right) => left == right;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool RectF64Equals(ref RectF64 left, ref RectF64 right) => left.Equals(right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF64Lerp(ref RectF64 from, ref RectF64 to, double amount) => from = RectF64.Lerp(from, to, amount);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF64Center(ref RectF64 rect, ref PointF64 result) => result = rect.Center;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF64RoundOut(ref RectF64 rect, ref Rect32 result) => result = rect.RoundOut();

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool RectF64IsFinite(ref RectF64 rect) => rect.IsFinite;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF64Scale(ref RectF64 rect, double scale) => rect *= scale;

    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(85)]
    public static void RectF64Clip(RectF64[] rects, ref RectF64 clip)
    {
        // A local value in a loop is where a layout shows its faults.
        var bounds = RectF64.Empty;
        var current = clip;
        foreach (var rect in rects)
        {
            bounds = RectF64.Union(bounds, RectF64.Intersect(rect, current));
        }
        clip = bounds;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF32Intersect(ref RectF32 left, ref RectF32 right) => left = RectF32.Intersect(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF32Union(ref RectF32 left, ref RectF32 right) => left = RectF32.Union(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool RectF32IntersectsWith(ref RectF32 left, ref RectF32 right) => left.IntersectsWith(right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool RectF32ContainsPoint(ref RectF32 rect, ref PointF32 point) => rect.Contains(point);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool RectF32ContainsRect(ref RectF32 left, ref RectF32 right) => left.Contains(right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool RectF32IsEmpty(ref RectF32 rect) => rect.IsEmpty;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static float RectF32Area(ref RectF32 rect) => rect.Width * rect.Height;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF32Inflate(ref RectF32 rect, float amount) => rect = rect.Inflate(amount);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF32Offset(ref RectF32 rect, ref SizeF32 offset) => rect = rect.Offset(offset);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF32FromCornerAndSize(ref PointF32 corner, ref SizeF32 size, ref RectF32 result) => result = new RectF32(corner, size);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF32FromPoints(ref PointF32 first, ref PointF32 second, ref RectF32 result) => result = RectF32.FromPoints(first, second);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool RectF32Equality(ref RectF32 left, ref RectF32 right) => left == right;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool RectF32Equals(ref RectF32 left, ref RectF32 right) => left.Equals(right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF32Lerp(ref RectF32 from, ref RectF32 to, float amount) => from = RectF32.Lerp(from, to, amount);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF32Center(ref RectF32 rect, ref PointF32 result) => result = rect.Center;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF32RoundOut(ref RectF32 rect, ref Rect32 result) => result = rect.RoundOut();

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool RectF32IsFinite(ref RectF32 rect) => rect.IsFinite;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF32Scale(ref RectF32 rect, float scale) => rect *= scale;

    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(95)]
    public static void RectF32Clip(RectF32[] rects, ref RectF32 clip)
    {
        // A local value in a loop is where a layout shows its faults.
        var bounds = RectF32.Empty;
        var current = clip;
        foreach (var rect in rects)
        {
            bounds = RectF32.Union(bounds, RectF32.Intersect(rect, current));
        }
        clip = bounds;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Rect32Intersect(ref Rect32 left, ref Rect32 right) => left = Rect32.Intersect(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Rect32Union(ref Rect32 left, ref Rect32 right) => left = Rect32.Union(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Rect32IntersectsWith(ref Rect32 left, ref Rect32 right) => left.IntersectsWith(right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Rect32ContainsPoint(ref Rect32 rect, ref Point32 point) => rect.Contains(point);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Rect32ContainsRect(ref Rect32 left, ref Rect32 right) => left.Contains(right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Rect32IsEmpty(ref Rect32 rect) => rect.IsEmpty;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int Rect32Area(ref Rect32 rect) => rect.Width * rect.Height;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Rect32Inflate(ref Rect32 rect, int amount) => rect = rect.Inflate(amount);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Rect32Offset(ref Rect32 rect, ref Size32 offset) => rect = rect.Offset(offset);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Rect32FromCornerAndSize(ref Point32 corner, ref Size32 size, ref Rect32 result) => result = new Rect32(corner, size);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Rect32FromPoints(ref Point32 first, ref Point32 second, ref Rect32 result) => result = Rect32.FromPoints(first, second);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Rect32Equality(ref Rect32 left, ref Rect32 right) => left == right;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool Rect32Equals(ref Rect32 left, ref Rect32 right) => left.Equals(right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(75)]
    public static void Rect32Clip(Rect32[] rects, ref Rect32 clip)
    {
        // A local value in a loop is where a layout shows its faults.
        var bounds = Rect32.Empty;
        var current = clip;
        foreach (var rect in rects)
        {
            bounds = Rect32.Union(bounds, Rect32.Intersect(rect, current));
        }
        clip = bounds;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF64Deflate(ref RectF64 rect, ref InsetsF64 insets) => rect = rect.Deflate(insets);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF64DeflateAll(ref RectF64 rect, double amount) => rect = rect.Deflate(amount);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void InsetsF64Add(ref InsetsF64 left, ref InsetsF64 right) => left = left + right * 2;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void InsetsF64Size(ref InsetsF64 insets, ref SizeF64 result) => result = insets.Size;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF64ToRectF32(ref RectF64 rect, ref RectF32 result) => result = (RectF32)rect;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RectF32ToRectF64(ref RectF32 rect, ref RectF64 result) => result = rect;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Rect32ToRectF64(ref Rect32 rect, ref RectF64 result) => result = rect;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool RoundedRectIsRect(ref RoundedRectF64 shape) => shape.IsRect;
}
