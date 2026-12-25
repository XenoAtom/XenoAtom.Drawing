using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Benchmarks.Layouts;

/// <summary>What the study does with a point, whatever its layout is.</summary>
internal interface IPointLayout<TSelf, TScalar> where TSelf : struct, IPointLayout<TSelf, TScalar>
{
    static abstract TSelf Create(TScalar x, TScalar y);
    static abstract TScalar X(TSelf point);
    static abstract TScalar Y(TSelf point);
    static abstract TSelf Min(TSelf left, TSelf right);
    static abstract TSelf operator +(TSelf left, TSelf right);
    static abstract TSelf operator -(TSelf left, TSelf right);
    static abstract TSelf operator *(TSelf left, TScalar right);
}

/// <summary>Two <see cref="double"/>, computed one by one.</summary>
internal readonly struct TwoDoubles(double x, double y) : IPointLayout<TwoDoubles, double>
{
    private readonly double _x = x;
    private readonly double _y = y;

    public static TwoDoubles Create(double x, double y) => new(x, y);
    public static double X(TwoDoubles point) => point._x;
    public static double Y(TwoDoubles point) => point._y;
    public static TwoDoubles Min(TwoDoubles left, TwoDoubles right) => new(Math.Min(left._x, right._x), Math.Min(left._y, right._y));
    public static TwoDoubles operator +(TwoDoubles left, TwoDoubles right) => new(left._x + right._x, left._y + right._y);
    public static TwoDoubles operator -(TwoDoubles left, TwoDoubles right) => new(left._x - right._x, left._y - right._y);
    public static TwoDoubles operator *(TwoDoubles left, double right) => new(left._x * right, left._y * right);
}

/// <summary>Two <see cref="double"/>, computed together by looking at them as a vector.</summary>
internal readonly struct TwoDoublesAsVector(double x, double y) : IPointLayout<TwoDoublesAsVector, double>
{
    private readonly double _x = x;
    private readonly double _y = y;

    private static Vector128<double> V(TwoDoublesAsVector point) => Unsafe.BitCast<TwoDoublesAsVector, Vector128<double>>(point);
    private static TwoDoublesAsVector P(Vector128<double> vector) => Unsafe.BitCast<Vector128<double>, TwoDoublesAsVector>(vector);

    public static TwoDoublesAsVector Create(double x, double y) => new(x, y);
    public static double X(TwoDoublesAsVector point) => point._x;
    public static double Y(TwoDoublesAsVector point) => point._y;
    public static TwoDoublesAsVector Min(TwoDoublesAsVector left, TwoDoublesAsVector right) => P(Vector128.Min(V(left), V(right)));
    public static TwoDoublesAsVector operator +(TwoDoublesAsVector left, TwoDoublesAsVector right) => P(V(left) + V(right));
    public static TwoDoublesAsVector operator -(TwoDoublesAsVector left, TwoDoublesAsVector right) => P(V(left) - V(right));
    public static TwoDoublesAsVector operator *(TwoDoublesAsVector left, double right) => P(V(left) * right);
}

/// <summary>One <see cref="Vector128{T}"/>: the prototype.</summary>
internal readonly struct OneVector128Double : IPointLayout<OneVector128Double, double>
{
    private readonly Vector128<double> _value;

    private OneVector128Double(Vector128<double> value) => _value = value;

    public static OneVector128Double Create(double x, double y) => new(Vector128.Create(x, y));
    public static double X(OneVector128Double point) => point._value.ToScalar();
    public static double Y(OneVector128Double point) => point._value.GetElement(1);
    public static OneVector128Double Min(OneVector128Double left, OneVector128Double right) => new(Vector128.Min(left._value, right._value));
    public static OneVector128Double operator +(OneVector128Double left, OneVector128Double right) => new(left._value + right._value);
    public static OneVector128Double operator -(OneVector128Double left, OneVector128Double right) => new(left._value - right._value);
    public static OneVector128Double operator *(OneVector128Double left, double right) => new(left._value * right);
}

/// <summary>Two <see cref="float"/>, computed one by one.</summary>
internal readonly struct TwoFloats(float x, float y) : IPointLayout<TwoFloats, float>
{
    private readonly float _x = x;
    private readonly float _y = y;

    public static TwoFloats Create(float x, float y) => new(x, y);
    public static float X(TwoFloats point) => point._x;
    public static float Y(TwoFloats point) => point._y;
    public static TwoFloats Min(TwoFloats left, TwoFloats right) => new(MathF.Min(left._x, right._x), MathF.Min(left._y, right._y));
    public static TwoFloats operator +(TwoFloats left, TwoFloats right) => new(left._x + right._x, left._y + right._y);
    public static TwoFloats operator -(TwoFloats left, TwoFloats right) => new(left._x - right._x, left._y - right._y);
    public static TwoFloats operator *(TwoFloats left, float right) => new(left._x * right, left._y * right);
}

/// <summary>Two <see cref="float"/>, computed together by looking at them as a vector.</summary>
internal readonly struct TwoFloatsAsVector(float x, float y) : IPointLayout<TwoFloatsAsVector, float>
{
    private readonly float _x = x;
    private readonly float _y = y;

    private static Vector2 V(TwoFloatsAsVector point) => Unsafe.BitCast<TwoFloatsAsVector, Vector2>(point);
    private static TwoFloatsAsVector P(Vector2 vector) => Unsafe.BitCast<Vector2, TwoFloatsAsVector>(vector);

    public static TwoFloatsAsVector Create(float x, float y) => new(x, y);
    public static float X(TwoFloatsAsVector point) => point._x;
    public static float Y(TwoFloatsAsVector point) => point._y;
    public static TwoFloatsAsVector Min(TwoFloatsAsVector left, TwoFloatsAsVector right) => P(Vector2.Min(V(left), V(right)));
    public static TwoFloatsAsVector operator +(TwoFloatsAsVector left, TwoFloatsAsVector right) => P(V(left) + V(right));
    public static TwoFloatsAsVector operator -(TwoFloatsAsVector left, TwoFloatsAsVector right) => P(V(left) - V(right));
    public static TwoFloatsAsVector operator *(TwoFloatsAsVector left, float right) => P(V(left) * right);
}

/// <summary>One <see cref="Vector2"/>.</summary>
internal readonly struct OneVector2 : IPointLayout<OneVector2, float>
{
    private readonly Vector2 _value;

    private OneVector2(Vector2 value) => _value = value;

    public static OneVector2 Create(float x, float y) => new(new Vector2(x, y));
    public static float X(OneVector2 point) => point._value.X;
    public static float Y(OneVector2 point) => point._value.Y;
    public static OneVector2 Min(OneVector2 left, OneVector2 right) => new(Vector2.Min(left._value, right._value));
    public static OneVector2 operator +(OneVector2 left, OneVector2 right) => new(left._value + right._value);
    public static OneVector2 operator -(OneVector2 left, OneVector2 right) => new(left._value - right._value);
    public static OneVector2 operator *(OneVector2 left, float right) => new(left._value * right);
}

/// <summary>One <see cref="long"/>, computed in a vector: the prototype.</summary>
internal readonly struct OneLong : IPointLayout<OneLong, float>
{
    private readonly long _value;

    private OneLong(Vector128<float> value) => _value = value.AsInt64().ToScalar();
    private OneLong(float x, float y) => _value = BitConverter.SingleToUInt32Bits(x) | ((long)BitConverter.SingleToUInt32Bits(y) << 32);

    private static Vector128<float> V(OneLong point) => Vector128.CreateScalar(point._value).AsSingle();

    public static OneLong Create(float x, float y) => new(x, y);
    public static float X(OneLong point) => BitConverter.Int32BitsToSingle((int)point._value);
    public static float Y(OneLong point) => BitConverter.Int32BitsToSingle((int)(point._value >> 32));
    public static OneLong Min(OneLong left, OneLong right) => new(Vector128.Min(V(left), V(right)));
    public static OneLong operator +(OneLong left, OneLong right) => new(V(left) + V(right));
    public static OneLong operator -(OneLong left, OneLong right) => new(V(left) - V(right));
    public static OneLong operator *(OneLong left, float right) => new(V(left) * right);
}

/// <summary>What the study measures with a point.</summary>
internal static class PointCallers<T, TScalar> where T : struct, IPointLayout<T, TScalar> where TScalar : struct, IFloatingPointIeee754<TScalar>
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T Leaf(T a, T b, TScalar t) => a + (b - a) * t;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T Call(T a, T b, TScalar t) => Leaf(Leaf(a, b, t), b, t) + a;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static TScalar Read(T a, T b)
    {
        var d = b - a;
        return T.X(d) * T.X(d) + T.Y(d) * T.Y(d);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Field(Holder<T> holder, TScalar t) => holder.A += (holder.B - holder.A) * t;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T Loop(T a, T b, TScalar t, int count)
    {
        for (var i = 0; i < count; i++)
        {
            a += b;
            b *= t;
        }
        return a;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T Bounds(T[] points)
    {
        var min = points[0];
        foreach (var point in points)
        {
            min = T.Min(min, point);
        }
        return min;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Array(T[] a, T[] b, T[] result, TScalar t)
    {
        for (var i = 0; i < a.Length && i < b.Length && i < result.Length; i++)
        {
            result[i] = a[i] + (b[i] - a[i]) * t;
        }
    }
}

/// <summary>An object with two values.</summary>
internal sealed class Holder<T>
{
    public T A = default!;
    public T B = default!;
}
