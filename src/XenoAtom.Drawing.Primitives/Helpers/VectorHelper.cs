// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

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
    /// Finds out whether a comparison is true in all lanes. Its bits are compared as integers, because a true lane is not a number.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsAllTrue<T>(Vector128<T> comparison) => Vector128.EqualsAll(comparison.AsInt64(), Vector128<long>.AllBitsSet);

    /// <summary>Compares as <see cref="double.Equals(double)"/> does: what is not a number equals itself.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EqualsAllOrNaN(Vector128<double> left, Vector128<double> right)
        => IsAllTrue(Vector128.Equals(left, right) | ~(Vector128.Equals(left, left) | Vector128.Equals(right, right)));

    /// <inheritdoc cref="EqualsAllOrNaN(Vector128{double}, Vector128{double})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EqualsAllOrNaN(Vector128<float> left, Vector128<float> right)
        => IsAllTrue(Vector128.Equals(left, right) | ~(Vector128.Equals(left, left) | Vector128.Equals(right, right)));
}
