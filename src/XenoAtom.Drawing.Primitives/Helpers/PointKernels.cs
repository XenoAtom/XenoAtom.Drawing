// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Loops over many points. Vectors of all sizes, and no vectors at all, give the same numbers. Only the sign of a zero in the bounds can differ.</summary>
/// <remarks>
/// The loops are always inlined into the method of the matrix. Most calls have a few points, and take as long for each call on the way. A
/// profile tells the JIT so, but NativeAOT has none.
/// </remarks>
internal static class PointKernels
{
    /// <summary>What a loop does with each point. It is a struct, so that the JIT makes a loop of its own for each one.</summary>
    private interface ITransform
    {
        Vector128<double> Transform(Vector128<double> point);

        Vector256<double> Transform(Vector256<double> points);
    }

    private readonly struct Translation(Vector128<double> offset) : ITransform
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector128<double> Transform(Vector128<double> point) => point + offset;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<double> Transform(Vector256<double> points) => points + Vector256.Create(offset, offset);
    }

    private readonly struct ScaleTranslation(Vector128<double> scale, Vector128<double> offset) : ITransform
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector128<double> Transform(Vector128<double> point) => point * scale + offset;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<double> Transform(Vector256<double> points) => points * Vector256.Create(scale, scale) + Vector256.Create(offset, offset);
    }

    // The same operations in the same order as Matrix3x2F64.Transform, so the same rounding.
    private readonly struct Affine(Vector128<double> row0, Vector128<double> row1, Vector128<double> row2) : ITransform
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector128<double> Transform(Vector128<double> point)
        {
            if (AdvSimd.Arm64.IsSupported)
            {
                // One instruction multiplies by one number of a vector. The JIT does not find it by itself.
                return AdvSimd.Arm64.MultiplyBySelectedScalar(row0, point, 0) + AdvSimd.Arm64.MultiplyBySelectedScalar(row1, point, 1) + row2;
            }
            return row0 * point.ToScalar() + row1 * point.GetElement(1) + row2;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<double> Transform(Vector256<double> points)
        {
            var x = Vector256.Shuffle(points, Vector256.Create(0L, 0, 2, 2));
            var y = Vector256.Shuffle(points, Vector256.Create(1L, 1, 3, 3));
            return Vector256.Create(row0, row0) * x + Vector256.Create(row1, row1) * y + Vector256.Create(row2, row2);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Transform(in Matrix3x2F64 matrix, ReadOnlySpan<PointF64> points, Span<PointF64> result)
    {
        ref var source = ref Unsafe.As<PointF64, double>(ref MemoryMarshal.GetReference(points));
        ref var destination = ref Unsafe.As<PointF64, double>(ref MemoryMarshal.GetReference(result));
        var length = (nuint)points.Length * 2;
        if (matrix.IsTranslation)
        {
            Transform(new Translation(matrix.Row2), ref source, ref destination, length);
        }
        else if (matrix.IsScaleTranslation)
        {
            Transform(new ScaleTranslation(Vector128.Create(matrix.M11, matrix.M22), matrix.Row2), ref source, ref destination, length);
        }
        else
        {
            Transform(new Affine(matrix.Row0, matrix.Row1, matrix.Row2), ref source, ref destination, length);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Transform(in Matrix3x2F64 matrix, ReadOnlySpan<PointF64> points, Span<PointF32> result)
    {
        ref var source = ref Unsafe.As<PointF64, double>(ref MemoryMarshal.GetReference(points));
        ref var destination = ref Unsafe.As<PointF32, float>(ref MemoryMarshal.GetReference(result));
        var length = (nuint)points.Length * 2;
        if (matrix.IsTranslation)
        {
            Transform(new Translation(matrix.Row2), ref source, ref destination, length);
        }
        else if (matrix.IsScaleTranslation)
        {
            Transform(new ScaleTranslation(Vector128.Create(matrix.M11, matrix.M22), matrix.Row2), ref source, ref destination, length);
        }
        else
        {
            Transform(new Affine(matrix.Row0, matrix.Row1, matrix.Row2), ref source, ref destination, length);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Transform<T>(T transform, ref double source, ref double destination, nuint length) where T : struct, ITransform
    {
        nuint i = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            for (; i + 8 <= length; i += 8)
            {
                var a = transform.Transform(Vector256.LoadUnsafe(ref source, i));
                var b = transform.Transform(Vector256.LoadUnsafe(ref source, i + 4));
                a.StoreUnsafe(ref destination, i);
                b.StoreUnsafe(ref destination, i + 4);
            }
        }
        else
        {
            for (; i + 8 <= length; i += 8)
            {
                var a = transform.Transform(Vector128.LoadUnsafe(ref source, i));
                var b = transform.Transform(Vector128.LoadUnsafe(ref source, i + 2));
                var c = transform.Transform(Vector128.LoadUnsafe(ref source, i + 4));
                var d = transform.Transform(Vector128.LoadUnsafe(ref source, i + 6));
                a.StoreUnsafe(ref destination, i);
                b.StoreUnsafe(ref destination, i + 2);
                c.StoreUnsafe(ref destination, i + 4);
                d.StoreUnsafe(ref destination, i + 6);
            }
        }

        for (; i < length; i += 2)
        {
            transform.Transform(Vector128.LoadUnsafe(ref source, i)).StoreUnsafe(ref destination, i);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Transform<T>(T transform, ref double source, ref float destination, nuint length) where T : struct, ITransform
    {
        nuint i = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            for (; i + 8 <= length; i += 8)
            {
                var a = transform.Transform(Vector256.LoadUnsafe(ref source, i));
                var b = transform.Transform(Vector256.LoadUnsafe(ref source, i + 4));
                Vector256.Narrow(a, b).StoreUnsafe(ref destination, i);
            }
        }
        else
        {
            for (; i + 8 <= length; i += 8)
            {
                var a = transform.Transform(Vector128.LoadUnsafe(ref source, i));
                var b = transform.Transform(Vector128.LoadUnsafe(ref source, i + 2));
                var c = transform.Transform(Vector128.LoadUnsafe(ref source, i + 4));
                var d = transform.Transform(Vector128.LoadUnsafe(ref source, i + 6));
                Vector128.Narrow(a, b).StoreUnsafe(ref destination, i);
                Vector128.Narrow(c, d).StoreUnsafe(ref destination, i + 4);
            }
        }

        for (; i < length; i += 2)
        {
            var point = transform.Transform(Vector128.LoadUnsafe(ref source, i));
            Unsafe.Add(ref destination, i) = (float)point.ToScalar();
            Unsafe.Add(ref destination, i + 1) = (float)point.GetElement(1);
        }
    }

    /// <summary>Gets the smallest and the largest coordinates. If one is NaN, both edges in its direction are.</summary>
    /// <param name="points">The points, at least one.</param>
    public static RectF64 GetBounds(ReadOnlySpan<PointF64> points)
    {
        ref var source = ref Unsafe.As<PointF64, double>(ref MemoryMarshal.GetReference(points));
        var length = (nuint)points.Length * 2;
        var min = Vector128.LoadUnsafe(ref source);
        var max = min;

        // The fast minimum and maximum can lose NaN, so it is looked for apart.
        var isNumber = Vector128.Equals(min, min);
        nuint i = 0;
        if (Vector256.IsHardwareAccelerated && length >= 8)
        {
            var min0 = Vector256.Create(min, min);
            var (min1, max0, max1) = (min0, min0, min0);
            var isNumbers = Vector256<double>.AllBitsSet;
            for (; i + 8 <= length; i += 8)
            {
                var a = Vector256.LoadUnsafe(ref source, i);
                var b = Vector256.LoadUnsafe(ref source, i + 4);
                min0 = Vector256.MinNative(min0, a);
                min1 = Vector256.MinNative(min1, b);
                max0 = Vector256.MaxNative(max0, a);
                max1 = Vector256.MaxNative(max1, b);
                isNumbers &= Vector256.Equals(a, a) & Vector256.Equals(b, b);
            }
            min0 = Vector256.MinNative(min0, min1);
            max0 = Vector256.MaxNative(max0, max1);
            min = Vector128.MinNative(min0.GetLower(), min0.GetUpper());
            max = Vector128.MaxNative(max0.GetLower(), max0.GetUpper());
            isNumber &= isNumbers.GetLower() & isNumbers.GetUpper();
        }
        else if (length >= 8)
        {
            var (min1, min2, min3) = (min, min, min);
            var (max1, max2, max3) = (min, min, min);
            for (; i + 8 <= length; i += 8)
            {
                var a = Vector128.LoadUnsafe(ref source, i);
                var b = Vector128.LoadUnsafe(ref source, i + 2);
                var c = Vector128.LoadUnsafe(ref source, i + 4);
                var d = Vector128.LoadUnsafe(ref source, i + 6);
                min = Vector128.MinNative(min, a);
                min1 = Vector128.MinNative(min1, b);
                min2 = Vector128.MinNative(min2, c);
                min3 = Vector128.MinNative(min3, d);
                max = Vector128.MaxNative(max, a);
                max1 = Vector128.MaxNative(max1, b);
                max2 = Vector128.MaxNative(max2, c);
                max3 = Vector128.MaxNative(max3, d);
                isNumber &= Vector128.Equals(a, a) & Vector128.Equals(b, b) & Vector128.Equals(c, c) & Vector128.Equals(d, d);
            }
            min = Vector128.MinNative(Vector128.MinNative(min, min1), Vector128.MinNative(min2, min3));
            max = Vector128.MaxNative(Vector128.MaxNative(max, max1), Vector128.MaxNative(max2, max3));
        }

        for (; i < length; i += 2)
        {
            var a = Vector128.LoadUnsafe(ref source, i);
            min = Vector128.MinNative(min, a);
            max = Vector128.MaxNative(max, a);
            isNumber &= Vector128.Equals(a, a);
        }

        // A lane with all bits set is NaN.
        return RectF64.FromEdges(min | ~isNumber, max | ~isNumber);
    }
}
