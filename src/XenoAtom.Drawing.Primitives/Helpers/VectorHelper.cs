// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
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

    /// <summary>
    /// Finds out whether a comparison is true in all lanes. On x64, the signs of the lanes say it with the fewest instructions. With AVX-512, the
    /// JIT would need six of them for the other way. On ARM64, the bits are compared as integers, because a true lane is NaN.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsAllTrue<T>(Vector128<T> comparison)
    {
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
}
