using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Benchmarks.Layouts;

/// <summary>What the study does with a matrix of 3x2 <see cref="double"/>, whatever its layout is.</summary>
internal interface IMatrixLayout<TSelf> where TSelf : struct, IMatrixLayout<TSelf>
{
    static abstract TSelf Create(double m11, double m12, double m21, double m22, double m31, double m32);
    static abstract TwoDoubles Transform(in TSelf matrix, TwoDoubles point);
    static abstract TSelf Multiply(in TSelf left, in TSelf right);
}

/// <summary>Six <see cref="double"/>.</summary>
internal readonly struct SixDoubles(double m11, double m12, double m21, double m22, double m31, double m32) : IMatrixLayout<SixDoubles>
{
    private readonly double _m11 = m11;
    private readonly double _m12 = m12;
    private readonly double _m21 = m21;
    private readonly double _m22 = m22;
    private readonly double _m31 = m31;
    private readonly double _m32 = m32;

    public static SixDoubles Create(double m11, double m12, double m21, double m22, double m31, double m32) => new(m11, m12, m21, m22, m31, m32);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TwoDoubles Transform(in SixDoubles matrix, TwoDoubles point)
    {
        var x = TwoDoubles.X(point);
        var y = TwoDoubles.Y(point);
        return new(x * matrix._m11 + y * matrix._m21 + matrix._m31, x * matrix._m12 + y * matrix._m22 + matrix._m32);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SixDoubles Multiply(in SixDoubles left, in SixDoubles right) => new(
        left._m11 * right._m11 + left._m12 * right._m21, left._m11 * right._m12 + left._m12 * right._m22,
        left._m21 * right._m11 + left._m22 * right._m21, left._m21 * right._m12 + left._m22 * right._m22,
        left._m31 * right._m11 + left._m32 * right._m21 + right._m31, left._m31 * right._m12 + left._m32 * right._m22 + right._m32);
}

/// <summary>Three points of two <see cref="double"/>.</summary>
internal readonly struct ThreePoints(TwoDoubles row0, TwoDoubles row1, TwoDoubles translation) : IMatrixLayout<ThreePoints>
{
    private readonly TwoDoubles _row0 = row0;
    private readonly TwoDoubles _row1 = row1;
    private readonly TwoDoubles _translation = translation;

    public static ThreePoints Create(double m11, double m12, double m21, double m22, double m31, double m32) => new(new(m11, m12), new(m21, m22), new(m31, m32));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TwoDoubles Transform(in ThreePoints matrix, TwoDoubles point) => matrix._row0 * TwoDoubles.X(point) + matrix._row1 * TwoDoubles.Y(point) + matrix._translation;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ThreePoints Multiply(in ThreePoints left, in ThreePoints right) => new(
        right._row0 * TwoDoubles.X(left._row0) + right._row1 * TwoDoubles.Y(left._row0),
        right._row0 * TwoDoubles.X(left._row1) + right._row1 * TwoDoubles.Y(left._row1),
        right._row0 * TwoDoubles.X(left._translation) + right._row1 * TwoDoubles.Y(left._translation) + right._translation);
}

/// <summary>Three <see cref="Vector128{T}"/>: the prototype.</summary>
internal readonly struct ThreeVectors128(Vector128<double> row0, Vector128<double> row1, Vector128<double> translation) : IMatrixLayout<ThreeVectors128>
{
    private readonly Vector128<double> _row0 = row0;
    private readonly Vector128<double> _row1 = row1;
    private readonly Vector128<double> _translation = translation;

    public static ThreeVectors128 Create(double m11, double m12, double m21, double m22, double m31, double m32) => new(Vector128.Create(m11, m12), Vector128.Create(m21, m22), Vector128.Create(m31, m32));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TwoDoubles Transform(in ThreeVectors128 matrix, TwoDoubles point)
    {
        var result = matrix._row0 * TwoDoubles.X(point) + matrix._row1 * TwoDoubles.Y(point) + matrix._translation;
        return new(result.ToScalar(), result.GetElement(1));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ThreeVectors128 Multiply(in ThreeVectors128 left, in ThreeVectors128 right) => new(
        right._row0 * left._row0.ToScalar() + right._row1 * left._row0.GetElement(1),
        right._row0 * left._row1.ToScalar() + right._row1 * left._row1.GetElement(1),
        right._row0 * left._translation.ToScalar() + right._row1 * left._translation.GetElement(1) + right._translation);
}

/// <summary>Three <see cref="Vector128{T}"/>, where a number is spread over a vector without becoming a scalar in between.</summary>
internal readonly struct ThreeVectors128Shuffled(Vector128<double> row0, Vector128<double> row1, Vector128<double> translation) : IMatrixLayout<ThreeVectors128Shuffled>
{
    private readonly Vector128<double> _row0 = row0;
    private readonly Vector128<double> _row1 = row1;
    private readonly Vector128<double> _translation = translation;

    private static Vector128<double> X(Vector128<double> vector) => Vector128.Shuffle(vector, Vector128.Create(0L, 0L));
    private static Vector128<double> Y(Vector128<double> vector) => Vector128.Shuffle(vector, Vector128.Create(1L, 1L));

    public static ThreeVectors128Shuffled Create(double m11, double m12, double m21, double m22, double m31, double m32) => new(Vector128.Create(m11, m12), Vector128.Create(m21, m22), Vector128.Create(m31, m32));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TwoDoubles Transform(in ThreeVectors128Shuffled matrix, TwoDoubles point)
    {
        var result = matrix._row0 * TwoDoubles.X(point) + matrix._row1 * TwoDoubles.Y(point) + matrix._translation;
        return new(result.ToScalar(), result.GetElement(1));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ThreeVectors128Shuffled Multiply(in ThreeVectors128Shuffled left, in ThreeVectors128Shuffled right) => new(
        right._row0 * X(left._row0) + right._row1 * Y(left._row0),
        right._row0 * X(left._row1) + right._row1 * Y(left._row1),
        right._row0 * X(left._translation) + right._row1 * Y(left._translation) + right._translation);
}

/// <summary>What the study measures with a matrix.</summary>
internal static class MatrixCallers<T> where T : struct, IMatrixLayout<T>
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static TwoDoubles Leaf(T matrix, TwoDoubles point) => T.Transform(matrix, point);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static TwoDoubles LeafIn(in T matrix, TwoDoubles point) => T.Transform(matrix, point);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T Call(in T left, in T right) => T.Multiply(left, right);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static TwoDoubles Read(T left, T right, TwoDoubles point) => T.Transform(T.Multiply(left, right), point);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Field(Holder<T> holder) => holder.A = T.Multiply(holder.A, holder.B);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T Loop(T a, T b, int count)
    {
        for (var i = 0; i < count; i++)
        {
            a = T.Multiply(a, b);
        }
        return a;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Array(T[] left, T[] right, T[] result)
    {
        for (var i = 0; i < left.Length && i < right.Length && i < result.Length; i++)
        {
            result[i] = T.Multiply(left[i], right[i]);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Points(T matrix, TwoDoubles[] points, TwoDoubles[] result)
    {
        for (var i = 0; i < points.Length && i < result.Length; i++)
        {
            result[i] = T.Transform(matrix, points[i]);
        }
    }
}
