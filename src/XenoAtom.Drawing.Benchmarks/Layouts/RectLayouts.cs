using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Benchmarks.Layouts;

/// <summary>What the study does with a rectangle, whatever its layout is.</summary>
internal interface IRectLayout<TSelf> where TSelf : struct, IRectLayout<TSelf>
{
    static abstract TSelf Create(double left, double top, double right, double bottom);
    static abstract double Width(TSelf rect);
    static abstract double Height(TSelf rect);
    static abstract bool Contains(TSelf rect, double x, double y);
    static abstract TSelf Intersect(TSelf left, TSelf right);
    static abstract TSelf Offset(TSelf rect, double x, double y);
}

/// <summary>Four <see cref="double"/>: the two corners.</summary>
internal readonly struct FourDoubles(double left, double top, double right, double bottom) : IRectLayout<FourDoubles>
{
    private readonly double _left = left;
    private readonly double _top = top;
    private readonly double _right = right;
    private readonly double _bottom = bottom;

    public static FourDoubles Create(double left, double top, double right, double bottom) => new(left, top, right, bottom);
    public static double Width(FourDoubles rect) => rect._right - rect._left;
    public static double Height(FourDoubles rect) => rect._bottom - rect._top;
    public static bool Contains(FourDoubles rect, double x, double y) => x >= rect._left && x < rect._right && y >= rect._top && y < rect._bottom;
    public static FourDoubles Intersect(FourDoubles left, FourDoubles right) => new(Math.Max(left._left, right._left), Math.Max(left._top, right._top), Math.Min(left._right, right._right), Math.Min(left._bottom, right._bottom));
    public static FourDoubles Offset(FourDoubles rect, double x, double y) => new(rect._left + x, rect._top + y, rect._right + x, rect._bottom + y);
}

/// <summary>Four <see cref="double"/>: the two corners, computed in vectors made from them.</summary>
internal readonly struct FourDoublesPacked(double left, double top, double right, double bottom) : IRectLayout<FourDoublesPacked>
{
    private readonly double _left = left;
    private readonly double _top = top;
    private readonly double _right = right;
    private readonly double _bottom = bottom;

    private Vector128<double> LeftTop => Vector128.Create(_left, _top);
    private Vector128<double> RightBottom => Vector128.Create(_right, _bottom);
    private static FourDoublesPacked R(Vector128<double> leftTop, Vector128<double> rightBottom) => new(leftTop.ToScalar(), leftTop.GetElement(1), rightBottom.ToScalar(), rightBottom.GetElement(1));

    public static FourDoublesPacked Create(double left, double top, double right, double bottom) => new(left, top, right, bottom);
    public static double Width(FourDoublesPacked rect) => rect._right - rect._left;
    public static double Height(FourDoublesPacked rect) => rect._bottom - rect._top;
    public static bool Contains(FourDoublesPacked rect, double x, double y) => x >= rect._left && x < rect._right && y >= rect._top && y < rect._bottom;
    public static FourDoublesPacked Intersect(FourDoublesPacked left, FourDoublesPacked right) => R(Vector128.Max(left.LeftTop, right.LeftTop), Vector128.Min(left.RightBottom, right.RightBottom));
    public static FourDoublesPacked Offset(FourDoublesPacked rect, double x, double y) => new(rect._left + x, rect._top + y, rect._right + x, rect._bottom + y);
}

/// <summary>Four <see cref="double"/>: the position and the size.</summary>
internal readonly struct FourDoublesWithSize(double x, double y, double width, double height) : IRectLayout<FourDoublesWithSize>
{
    private readonly double _x = x;
    private readonly double _y = y;
    private readonly double _width = width;
    private readonly double _height = height;

    public static FourDoublesWithSize Create(double left, double top, double right, double bottom) => new(left, top, right - left, bottom - top);
    public static double Width(FourDoublesWithSize rect) => rect._width;
    public static double Height(FourDoublesWithSize rect) => rect._height;
    public static bool Contains(FourDoublesWithSize rect, double x, double y) => x >= rect._x && x < rect._x + rect._width && y >= rect._y && y < rect._y + rect._height;
    public static FourDoublesWithSize Intersect(FourDoublesWithSize left, FourDoublesWithSize right) => Create(Math.Max(left._x, right._x), Math.Max(left._y, right._y), Math.Min(left._x + left._width, right._x + right._width), Math.Min(left._y + left._height, right._y + right._height));
    public static FourDoublesWithSize Offset(FourDoublesWithSize rect, double x, double y) => new(rect._x + x, rect._y + y, rect._width, rect._height);
}

/// <summary>Two points of two <see cref="double"/>: the two corners.</summary>
internal readonly struct TwoPoints(TwoDoubles leftTop, TwoDoubles rightBottom) : IRectLayout<TwoPoints>
{
    private readonly TwoDoubles _leftTop = leftTop;
    private readonly TwoDoubles _rightBottom = rightBottom;

    public static TwoPoints Create(double left, double top, double right, double bottom) => new(new(left, top), new(right, bottom));
    public static double Width(TwoPoints rect) => TwoDoubles.X(rect._rightBottom) - TwoDoubles.X(rect._leftTop);
    public static double Height(TwoPoints rect) => TwoDoubles.Y(rect._rightBottom) - TwoDoubles.Y(rect._leftTop);
    public static bool Contains(TwoPoints rect, double x, double y) => x >= TwoDoubles.X(rect._leftTop) && x < TwoDoubles.X(rect._rightBottom) && y >= TwoDoubles.Y(rect._leftTop) && y < TwoDoubles.Y(rect._rightBottom);
    public static TwoPoints Intersect(TwoPoints left, TwoPoints right) => Create(
        Math.Max(TwoDoubles.X(left._leftTop), TwoDoubles.X(right._leftTop)), Math.Max(TwoDoubles.Y(left._leftTop), TwoDoubles.Y(right._leftTop)),
        Math.Min(TwoDoubles.X(left._rightBottom), TwoDoubles.X(right._rightBottom)), Math.Min(TwoDoubles.Y(left._rightBottom), TwoDoubles.Y(right._rightBottom)));
    public static TwoPoints Offset(TwoPoints rect, double x, double y) => new(rect._leftTop + new TwoDoubles(x, y), rect._rightBottom + new TwoDoubles(x, y));
}

/// <summary>Two <see cref="Vector128{T}"/>: the prototype.</summary>
internal readonly struct TwoVectors128 : IRectLayout<TwoVectors128>
{
    private readonly Vector128<double> _leftTop;
    private readonly Vector128<double> _rightBottom;

    private TwoVectors128(Vector128<double> leftTop, Vector128<double> rightBottom)
    {
        _leftTop = leftTop;
        _rightBottom = rightBottom;
    }

    public static TwoVectors128 Create(double left, double top, double right, double bottom) => new(Vector128.Create(left, top), Vector128.Create(right, bottom));
    public static double Width(TwoVectors128 rect) => (rect._rightBottom - rect._leftTop).ToScalar();
    public static double Height(TwoVectors128 rect) => (rect._rightBottom - rect._leftTop).GetElement(1);
    public static bool Contains(TwoVectors128 rect, double x, double y)
    {
        var point = Vector128.Create(x, y);
        return Vector128.GreaterThanOrEqualAll(point, rect._leftTop) && Vector128.LessThanAll(point, rect._rightBottom);
    }
    public static TwoVectors128 Intersect(TwoVectors128 left, TwoVectors128 right) => new(Vector128.Max(left._leftTop, right._leftTop), Vector128.Min(left._rightBottom, right._rightBottom));
    public static TwoVectors128 Offset(TwoVectors128 rect, double x, double y) => new(rect._leftTop + Vector128.Create(x, y), rect._rightBottom + Vector128.Create(x, y));
}

/// <summary>One <see cref="Vector256{T}"/>, with the right and bottom edges negated so that an intersection is one instruction.</summary>
internal readonly struct OneVector256 : IRectLayout<OneVector256>
{
    private readonly Vector256<double> _value;

    private OneVector256(Vector256<double> value) => _value = value;

    public static OneVector256 Create(double left, double top, double right, double bottom) => new(Vector256.Create(left, top, -right, -bottom));
    public static double Width(OneVector256 rect) => -rect._value.GetElement(2) - rect._value.ToScalar();
    public static double Height(OneVector256 rect) => -rect._value.GetElement(3) - rect._value.GetElement(1);
    public static bool Contains(OneVector256 rect, double x, double y) => x >= rect._value.ToScalar() && -x > rect._value.GetElement(2) && y >= rect._value.GetElement(1) && -y > rect._value.GetElement(3);
    public static OneVector256 Intersect(OneVector256 left, OneVector256 right) => new(Vector256.Max(left._value, right._value));
    public static OneVector256 Offset(OneVector256 rect, double x, double y) => new(rect._value + Vector256.Create(x, y, -x, -y));
}

/// <summary>What the study measures with a rectangle.</summary>
internal static class RectCallers<T> where T : struct, IRectLayout<T>
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T Leaf(T a, T b) => T.Intersect(a, b);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T LeafIn(in T a, in T b) => T.Intersect(a, b);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T Call(T a, T b) => Leaf(T.Offset(Leaf(a, b), 1, 2), b);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T CallIn(in T a, in T b) => LeafIn(T.Offset(LeafIn(a, b), 1, 2), b);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static double Read(T rect, double x, double y) => T.Contains(rect, x, y) ? T.Width(rect) * T.Height(rect) : 0;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Field(Holder<T> holder) => holder.A = T.Intersect(holder.A, holder.B);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T Loop(T a, double x, double y, int count)
    {
        for (var i = 0; i < count; i++)
        {
            a = T.Offset(a, x, y);
        }
        return a;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T Bounds(T[] rects)
    {
        var bounds = rects[0];
        foreach (var rect in rects)
        {
            bounds = T.Intersect(bounds, rect);
        }
        return bounds;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Array(T[] a, T[] b, T[] result)
    {
        for (var i = 0; i < a.Length && i < b.Length && i < result.Length; i++)
        {
            result[i] = T.Intersect(a[i], b[i]);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int Hits(T[] rects, double x, double y)
    {
        var count = 0;
        foreach (var rect in rects)
        {
            if (T.Contains(rect, x, y))
            {
                count++;
            }
        }
        return count;
    }
}
