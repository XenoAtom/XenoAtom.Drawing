// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace XenoAtom.Drawing.Helpers;

/// <summary>What several values compute with vectors.</summary>
internal static class VectorHelper
{
    /// <summary>
    /// Interpolates from the nearer end, so that the result is exact at both ends and when both values are equal.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<double> Lerp(Vector128<double> from, Vector128<double> to, double amount)
    {
        // Before the branch, so that the processor subtracts while it finds out where to go.
        var difference = to - from;
        return amount < 0.5 ? from + difference * amount : to + difference * (amount - 1);
    }

    /// <inheritdoc cref="Lerp(Vector128{double}, Vector128{double}, double)"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> Lerp(Vector128<float> from, Vector128<float> to, float amount)
    {
        var difference = to - from;
        return amount < 0.5f ? from + difference * amount : to + difference * (amount - 1);
    }

    /// <summary>
    /// Takes the lower half of one vector and the upper half of another one. <see cref="Vector128.ConditionalSelect"/> with a constant
    /// would do the same, but without AVX its instruction only works with one certain register, and the JIT moves values to the stack for it.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Combine<T>(Vector128<T> lower, Vector128<T> upper) => upper.AsDouble().WithElement(0, lower.AsDouble().ToScalar()).As<double, T>();

    /// <summary>Copies the first number into both lanes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<double> RepeatFirst(Vector128<double> value) => Vector128.Shuffle(value, Vector128.Create(0L, 0L));

    /// <summary>Copies the second number into both lanes. The JIT does not find the one instruction for a <c>Create</c> with this number.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<double> RepeatSecond(Vector128<double> value) => Vector128.Shuffle(value, Vector128.Create(1L, 1L));

    /// <summary>Exchanges both numbers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<double> Swap(Vector128<double> value) => Vector128.Shuffle(value, Vector128.Create(1L, 0L));

    /// <summary>
    /// Multiplies with the first of two factors. On ARM64, one instruction multiplies with one number of a vector. The JIT does not find it by
    /// itself.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<double> MultiplyByFirst(Vector128<double> value, Vector128<double> factors)
        => AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.MultiplyBySelectedScalar(value, factors, 0) : value * RepeatFirst(factors);

    /// <summary>Multiplies with the second of two factors.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<double> MultiplyBySecond(Vector128<double> value, Vector128<double> factors)
        => AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.MultiplyBySelectedScalar(value, factors, 1) : value * RepeatSecond(factors);

    /// <summary>Multiplies a row of two numbers with a matrix of two rows.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<double> MultiplyRow(Vector128<double> row, Vector128<double> row0, Vector128<double> row1)
        => MultiplyByFirst(row0, row) + MultiplyBySecond(row1, row);

    /// <summary>Adds the two numbers of each vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<double> SumPairs(Vector128<double> left, Vector128<double> right)
        => AdvSimd.Arm64.IsSupported
            ? AdvSimd.Arm64.AddPairwise(left, right)
            : ZipLower(left, right) + ZipUpper(left, right);

    /// <summary>Subtracts the second number of each vector from its first one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<double> SubtractPairs(Vector128<double> left, Vector128<double> right) => ZipLower(left, right) - ZipUpper(left, right);

    /// <summary>Takes the first number of each vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<double> ZipLower(Vector128<double> left, Vector128<double> right)
        => Sse2.IsSupported ? Sse2.UnpackLow(left, right) : AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.ZipLow(left, right) : Vector128.Create(left.ToScalar(), right.ToScalar());

    /// <summary>Takes the second number of each vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<double> ZipUpper(Vector128<double> left, Vector128<double> right)
        => Sse2.IsSupported ? Sse2.UnpackHigh(left, right) : AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.ZipHigh(left, right) : Vector128.Create(left.GetElement(1), right.GetElement(1));

    /// <summary>Converts to <see cref="float"/>. The upper half of the result means nothing.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> NarrowLower(Vector128<double> value)
        => Sse2.IsSupported ? Sse2.ConvertToVector128Single(value) : AdvSimd.Arm64.IsSupported ? AdvSimd.Arm64.ConvertToSingleLower(value).ToVector128Unsafe() : Vector128.Narrow(value, value);

    /// <summary>
    /// Gets the smaller number of each lane, and exactly the same as <see cref="Math.Min(double, double)"/>, also for NaN and zeros with a sign.
    /// </summary>
    /// <remarks>
    /// The instruction of x64 gives its second operand if one is NaN, or if both are zero. The JIT corrects this with about 13 instructions. The
    /// bits of both orders together say the same with 3 operations: a zero with a sign and NaN win.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<double> Min(Vector128<double> left, Vector128<double> right)
        => Sse2.IsSupported ? Sse2.Min(left, right) | Sse2.Min(right, left) : Vector128.Min(left, right);

    /// <inheritdoc cref="Min(Vector128{double}, Vector128{double})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> Min(Vector128<float> left, Vector128<float> right)
        => Sse.IsSupported ? Sse.Min(left, right) | Sse.Min(right, left) : Vector128.Min(left, right);

    /// <inheritdoc cref="Min(Vector128{double}, Vector128{double})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Min(double left, double right)
    {
        if (Sse2.IsSupported)
        {
            Vector128<double> a = Vector128.CreateScalarUnsafe(left), b = Vector128.CreateScalarUnsafe(right);
            return (Sse2.MinScalar(a, b) | Sse2.MinScalar(b, a)).ToScalar();
        }
        return Math.Min(left, right);
    }

    /// <summary>
    /// Gets the larger number of each lane, and exactly the same as <see cref="Math.Max(double, double)"/>, also for NaN and zeros with a sign.
    /// </summary>
    /// <remarks>
    /// As for the minimum, but here a zero without a sign wins: the result has a sign only if both orders have one. The other bits are joined, so
    /// that a NaN stays NaN. A subtraction would need one operation less, but takes longer than all of these.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<double> Max(Vector128<double> left, Vector128<double> right)
    {
        if (Sse2.IsSupported)
        {
            Vector128<double> first = Sse2.Max(left, right), second = Sse2.Max(right, left);
            return (first & second) | Vector128.Abs(first | second);
        }
        return Vector128.Max(left, right);
    }

    /// <inheritdoc cref="Max(Vector128{double}, Vector128{double})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> Max(Vector128<float> left, Vector128<float> right)
    {
        if (Sse.IsSupported)
        {
            Vector128<float> first = Sse.Max(left, right), second = Sse.Max(right, left);
            return (first & second) | Vector128.Abs(first | second);
        }
        return Vector128.Max(left, right);
    }

    /// <inheritdoc cref="Max(Vector128{double}, Vector128{double})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Max(double left, double right)
    {
        if (Sse2.IsSupported)
        {
            Vector128<double> a = Vector128.CreateScalarUnsafe(left), b = Vector128.CreateScalarUnsafe(right);
            Vector128<double> first = Sse2.MaxScalar(a, b), second = Sse2.MaxScalar(b, a);
            return ((first & second) | Vector128.Abs(first | second)).ToScalar();
        }
        return Math.Max(left, right);
    }

    /// <summary>Returns whether a comparison is true in one lane.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsTrue(Vector128<double> comparison, int lane)
        => X86Base.IsSupported ? (comparison.ExtractMostSignificantBits() >> lane & 1) != 0 : comparison.AsInt64().GetElement(lane) != 0;

    /// <summary>Joins the lower halves of two vectors.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> JoinLower<T>(Vector128<T> lower, Vector128<T> upper) => ZipLower(lower.AsDouble(), upper.AsDouble()).As<double, T>();

    /// <summary>Copies the upper half of a vector into both halves.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> RepeatUpper<T>(Vector128<T> value) => RepeatSecond(value.AsDouble()).As<double, T>();

    /// <summary>Converts the two integers of the lower half to <see cref="double"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<double> ToDouble(Vector128<int> value)
        => Sse2.IsSupported ? Sse2.ConvertToVector128Double(value) : Vector128.ConvertToDouble(Vector128.WidenLower(value));

    /// <summary>
    /// Converts two numbers to <see cref="int"/> as C# does: the digits after the point are cut off, a number that is too large becomes the
    /// largest or the smallest one, and NaN becomes 0. The upper half of the result means nothing.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<int> ToInt32(Vector128<double> value)
    {
        if (Sse2.IsSupported)
        {
            // The instruction gives the smallest integer for all that it cannot convert.
            var number = value & Vector128.Equals(value, value);
            return Sse2.ConvertToVector128Int32WithTruncation(Vector128.MinNative(number, Vector128.Create((double)int.MaxValue)));
        }
        return AdvSimd.Arm64.IsSupported
            ? AdvSimd.ExtractNarrowingSaturateLower(AdvSimd.Arm64.ConvertToInt64RoundToZero(value)).ToVector128Unsafe()
            : Vector128.Create((int)value.ToScalar(), (int)value.GetElement(1), 0, 0);
    }

    /// <summary>Finds out whether a comparison is true in all lanes of the lower half.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsLowerTrue<T>(Vector128<T> comparison) => comparison.AsInt64().ToScalar() == -1;

    /// <summary>
    /// Finds out whether a comparison is true in all lanes. On x64, the signs of the lanes say it with the fewest instructions. With AVX-512, the
    /// JIT would need six of them for the other way. On ARM64, the smallest of all integers has all bits only if each lane has them.
    /// </summary>
    /// <remarks>
    /// For several comparisons joined with <c>&amp;</c>, this makes one branch, which is shorter and does not have to guess which one fails. A single
    /// comparison is best with the methods of .NET, such as <see cref="Vector128.EqualsAll{T}(Vector128{T}, Vector128{T})"/>.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsAllTrue<T>(Vector128<T> comparison)
    {
        if (AdvSimd.Arm64.IsSupported)
        {
            var bitsOfLanes = comparison.AsUInt32();
            return IsLowerTrue(AdvSimd.Arm64.MinPairwise(bitsOfLanes, bitsOfLanes));
        }
        if (!X86Base.IsSupported)
        {
            return Vector128.EqualsAll(comparison.AsInt64(), Vector128<long>.AllBitsSet);
        }

        var lanes = (1u << Vector128<T>.Count) - 1;
        var bits = comparison.ExtractMostSignificantBits();
        if (Avx512F.VL.IsSupported)
        {
            // Where a comparison is negated, the JIT of .NET 11 also sets the bits above those of the lanes.
            bits &= lanes;
        }
        return bits == lanes;
    }

    /// <summary>Compares as <see cref="double.Equals(double)"/> does: NaN equals NaN.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EqualsAllOrNaN(Vector128<double> left, Vector128<double> right)
        => IsAllTrue(Vector128.Equals(left, right) | ~(Vector128.Equals(left, left) | Vector128.Equals(right, right)));

    /// <inheritdoc cref="EqualsAllOrNaN(Vector128{double}, Vector128{double})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EqualsAllOrNaN(Vector128<float> left, Vector128<float> right)
        => IsAllTrue(Vector128.Equals(left, right) | ~(Vector128.Equals(left, left) | Vector128.Equals(right, right)));

    /// <summary>Compares the lower halves as <see cref="float.Equals(float)"/> does: NaN equals NaN.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EqualsLowerOrNaN(Vector128<float> left, Vector128<float> right)
        => IsLowerTrue(Vector128.Equals(left, right) | ~(Vector128.Equals(left, left) | Vector128.Equals(right, right)));
}
