// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Sorts numbers in a frame. The sort of .NET without a comparison allocates a delegate each time.</summary>
internal static class NumberSort
{
    /// <summary>Sorts numbers, the smallest one first. None of them is NaN.</summary>
    public static void SortNumbers<T>(this Span<T> numbers) where T : unmanaged, IComparisonOperators<T, T, bool>
    {
        var comparer = new Comparer<T>();
        numbers.SortByRef(in comparer);
    }

    /// <summary>Sorts the crossings of a sharp edge or the parts of a clip, which can number in the millions.</summary>
    public static void SortNumbers(this Span<ulong> numbers, FrameCancellation? cancellation)
    {
        if (cancellation is null || numbers.Length < FrameCancellation.Interval)
        {
            numbers.SortNumbers();
            return;
        }
        var comparer = new CheckedComparer(cancellation);
        numbers.SortByRef(in comparer);
    }

    private readonly struct CheckedComparer(FrameCancellation cancellation) : IComparerByRef<ulong>
    {
        public bool LessThan(in ulong left, in ulong right)
        {
            cancellation.Check();
            return left < right;
        }
    }

    private readonly struct Comparer<T> : IComparerByRef<T> where T : unmanaged, IComparisonOperators<T, T, bool>
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool LessThan(in T left, in T right) => left < right;
    }
}
