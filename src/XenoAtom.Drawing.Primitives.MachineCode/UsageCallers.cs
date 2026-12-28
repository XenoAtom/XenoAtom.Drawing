using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.MachineCode;

/// <summary>
/// What programs do with the values: several operations in a row, in loops, with values in fields and across calls. A member that is good
/// alone can still be bad here, because the JIT has more values to keep in registers.
/// </summary>
public static class UsageCallers
{
    /// <summary>An element of a user interface.</summary>
    public sealed class Element
    {
        /// <summary>Gets or sets the place of the element.</summary>
        public RectF64 Bounds { get; set; }

        /// <summary>Gets or sets the space around it.</summary>
        public InsetsF64 Margin { get; set; }

        /// <summary>Gets or sets the size that it asks for.</summary>
        public SizeF64 DesiredSize { get; set; }
    }

    /// <summary>Puts elements below each other.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(150)]
    public static void Stack(SizeF64[] sizes, ref RectF64 area, ref InsetsF64 margin, RectF64[] results)
    {
        var rest = area;
        var space = margin;
        for (var i = 0; i < sizes.Length && i < results.Length; i++)
        {
            var slot = new RectF64(rest.TopLeft, new SizeF64(rest.Width, sizes[i].Height)).Deflate(space);
            results[i] = RectF64.Intersect(slot, rest);
            rest = new RectF64(rest.Left, slot.Bottom, rest.Right, rest.Bottom);
        }
    }

    /// <summary>Moves an element.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Arrange(Element element, ref PointF64 origin) => element.Bounds = new RectF64(origin, element.DesiredSize).Deflate(element.Margin);

    /// <summary>Finds the last rectangle that contains a point.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(60)]
    public static int HitTest(RectF64[] rects, ref PointF64 point)
    {
        var place = point;
        for (var i = rects.Length - 1; i >= 0; i--)
        {
            if (rects[i].Contains(place))
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>Counts the items that are visible after scrolling.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int CountVisible(RectF64[] items, ref RectF64 view, ref SizeF64 scroll)
    {
        var (visible, offset, count) = (view, -scroll, 0);
        foreach (var item in items)
        {
            count += visible.IntersectsWith(item.Offset(offset)) ? 1 : 0;
        }
        return count;
    }

    /// <summary>Gets the bounds of points after a transform.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(70)]
    public static void TransformedBounds(PointF64[] points, ref Matrix3x2F64 matrix, ref RectF64 result)
    {
        var local = matrix;
        var (min, max) = (new PointF64(double.PositiveInfinity, double.PositiveInfinity), new PointF64(double.NegativeInfinity, double.NegativeInfinity));
        foreach (var point in points)
        {
            var place = local.Transform(point);
            (min, max) = (PointF64.Min(min, place), PointF64.Max(max, place));
        }
        result = RectF64.FromPoints(min, max);
    }

    /// <summary>Gets the area of a polygon.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackLimit("An empty array has no last point.", Calls = 1)]
    public static double PolygonArea(PointF64[] points)
    {
        var area = 0.0;
        var last = points[^1] - PointF64.Zero;
        foreach (var point in points)
        {
            var next = point - PointF64.Zero;
            area += SizeF64.Cross(last, next);
            last = next;
        }
        return area / 2;
    }

    /// <summary>Gets how far a point is from a line between two points.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(55)]
    public static double DistanceToLine(ref PointF64 point, ref PointF64 start, ref PointF64 end)
    {
        var way = end - start;
        var place = SizeF64.Dot(point - start, way) / way.LengthSquared;
        return PointF64.Distance(point, start + way * Math.Clamp(place, 0, 1));
    }

    /// <summary>Uses the numbers of a rectangle, as code that knows nothing of vectors does.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static double Numbers(ref RectF64 rect) => (rect.Left + rect.Width * 0.25) * rect.Top + rect.Right * (rect.Bottom - rect.Height * 0.75);

    /// <summary>Makes a rectangle of numbers.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackLimit("Windows passes the fifth argument in memory", WindowsX64 = 1)]
    public static void FromNumbers(double left, double top, double right, double bottom, ref RectF64 result) => result = new RectF64(left + 1, top + 1, right - 1, bottom - 1);

    /// <summary>Hands a rectangle over to a method, and needs it afterwards.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackLimit("The rectangle must survive a call. Whole vector registers do so only on Windows, where the method itself saves them.", Calls = 2, Arm64 = 12, UnixX64 = 12, WindowsX64 = 12)]
    public static double AcrossCalls(ref RectF64 rect, ref SizeF64 offset)
    {
        var local = rect.Offset(offset);
        var first = GetArea(local);
        var second = GetArea(local.Inflate(1));
        return first + second * local.Width;
    }

    /// <summary>Moves a rectangle on its way to another one, so that its center stays at a place.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    [InstructionLimit(65)]
    [StackLimit("Windows passes the fifth argument in memory", WindowsX64 = 1)]
    public static void Animate(ref RectF64 from, ref RectF64 to, ref PointF64 center, double time, ref RectF64 result)
    {
        var rect = RectF64.Lerp(from, to, Math.Min(time, 1));
        result = rect.Offset(center - rect.Center);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double GetArea(RectF64 rect) => rect.Width * rect.Height;
}
