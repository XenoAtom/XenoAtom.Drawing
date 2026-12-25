using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Benchmarks.Layouts;

/// <summary>What the study does with a color of four <see cref="float"/>, whatever its layout is.</summary>
internal interface IColorLayout<TSelf> where TSelf : struct, IColorLayout<TSelf>
{
    static abstract TSelf Create(float r, float g, float b, float a);
    static abstract float A(TSelf color);
    static abstract float Luminance(TSelf color);
    static abstract TSelf Lerp(TSelf from, TSelf to, float t);
    static abstract TSelf Premultiply(TSelf color);
}

/// <summary>Four <see cref="float"/>, computed one by one.</summary>
internal readonly struct FourFloats(float r, float g, float b, float a) : IColorLayout<FourFloats>
{
    private readonly float _r = r;
    private readonly float _g = g;
    private readonly float _b = b;
    private readonly float _a = a;

    public static FourFloats Create(float r, float g, float b, float a) => new(r, g, b, a);
    public static float A(FourFloats color) => color._a;
    public static float Luminance(FourFloats color) => color._r * 0.2126f + color._g * 0.7152f + color._b * 0.0722f;
    public static FourFloats Lerp(FourFloats from, FourFloats to, float t) => new(from._r + (to._r - from._r) * t, from._g + (to._g - from._g) * t, from._b + (to._b - from._b) * t, from._a + (to._a - from._a) * t);
    public static FourFloats Premultiply(FourFloats color) => new(color._r * color._a, color._g * color._a, color._b * color._a, color._a);
}

/// <summary>Four <see cref="float"/>, computed together in a vector made from them.</summary>
internal readonly struct FourFloatsAsVector(float r, float g, float b, float a) : IColorLayout<FourFloatsAsVector>
{
    private readonly float _r = r;
    private readonly float _g = g;
    private readonly float _b = b;
    private readonly float _a = a;

    private static Vector128<float> V(FourFloatsAsVector color) => Unsafe.BitCast<FourFloatsAsVector, Vector128<float>>(color);
    private static FourFloatsAsVector C(Vector128<float> vector) => Unsafe.BitCast<Vector128<float>, FourFloatsAsVector>(vector);

    public static FourFloatsAsVector Create(float r, float g, float b, float a) => new(r, g, b, a);
    public static float A(FourFloatsAsVector color) => color._a;
    public static float Luminance(FourFloatsAsVector color) => color._r * 0.2126f + color._g * 0.7152f + color._b * 0.0722f;
    public static FourFloatsAsVector Lerp(FourFloatsAsVector from, FourFloatsAsVector to, float t) => C(V(from) + (V(to) - V(from)) * t);
    public static FourFloatsAsVector Premultiply(FourFloatsAsVector color) => C(V(color) * Vector128.Create(color._a, color._a, color._a, 1));
}

/// <summary>One <see cref="Vector4"/>.</summary>
internal readonly struct OneVector4 : IColorLayout<OneVector4>
{
    private readonly Vector4 _value;

    private OneVector4(Vector4 value) => _value = value;

    public static OneVector4 Create(float r, float g, float b, float a) => new(new Vector4(r, g, b, a));
    public static float A(OneVector4 color) => color._value.W;
    public static float Luminance(OneVector4 color) => Vector4.Dot(color._value, new Vector4(0.2126f, 0.7152f, 0.0722f, 0));
    public static OneVector4 Lerp(OneVector4 from, OneVector4 to, float t) => new(from._value + (to._value - from._value) * t);
    public static OneVector4 Premultiply(OneVector4 color) => new(color._value * new Vector4(new Vector3(color._value.W), 1));
}

/// <summary>One <see cref="Vector128{T}"/>.</summary>
internal readonly struct OneVector128Float : IColorLayout<OneVector128Float>
{
    private readonly Vector128<float> _value;

    private OneVector128Float(Vector128<float> value) => _value = value;

    public static OneVector128Float Create(float r, float g, float b, float a) => new(Vector128.Create(r, g, b, a));
    public static float A(OneVector128Float color) => color._value.GetElement(3);
    public static float Luminance(OneVector128Float color) => Vector128.Dot(color._value, Vector128.Create(0.2126f, 0.7152f, 0.0722f, 0));
    public static OneVector128Float Lerp(OneVector128Float from, OneVector128Float to, float t) => new(from._value + (to._value - from._value) * t);
    public static OneVector128Float Premultiply(OneVector128Float color) => new(color._value * Vector128.Shuffle(color._value, Vector128.Create(3, 3, 3, 3)).WithElement(3, 1));
}

/// <summary>What the study measures with a color.</summary>
internal static class ColorCallers<T> where T : struct, IColorLayout<T>
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T Leaf(T a, T b, float t) => T.Lerp(a, b, t);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T Call(T a, T b, float t) => T.Premultiply(Leaf(Leaf(a, b, t), b, t));

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static float Read(T color) => T.Luminance(color) * T.A(color);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Field(Holder<T> holder, float t) => holder.A = T.Lerp(holder.A, holder.B, t);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T Loop(T a, T b, float t, int count)
    {
        for (var i = 0; i < count; i++)
        {
            a = T.Lerp(a, b, t);
        }
        return a;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Array(T[] a, T[] b, T[] result, float t)
    {
        for (var i = 0; i < a.Length && i < b.Length && i < result.Length; i++)
        {
            result[i] = T.Lerp(a[i], b[i], t);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Premultiply(T[] a, T[] result)
    {
        for (var i = 0; i < a.Length && i < result.Length; i++)
        {
            result[i] = T.Premultiply(a[i]);
        }
    }
}
