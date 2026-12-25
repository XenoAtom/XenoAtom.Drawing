// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Checks the spans of the methods for many values.</summary>
internal static class SpanHelper
{
    /// <summary>Checks a result with values of another type than the source: it is long enough, and shares no byte with it.</summary>
    /// <exception cref="ArgumentException">The result is too short, or overlaps with the source.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void CheckResult<TSource, TResult>(ReadOnlySpan<TSource> source, Span<TResult> result) where TSource : unmanaged where TResult : unmanaged
    {
        if (result.Length < source.Length)
        {
            ThrowTooShort();
        }
        if (Overlap(source, result, out _))
        {
            ThrowOverlap();
        }
    }

    /// <summary>Checks a result with values of the type of the source: it is long enough, and starts at the same byte or shares none with it.</summary>
    /// <exception cref="ArgumentException">The result is too short, or overlaps with the source at another place.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void CheckSameOrOther<T>(ReadOnlySpan<T> source, Span<T> result) where T : unmanaged
    {
        if (result.Length < source.Length)
        {
            ThrowTooShort();
        }
        if (Overlap(source, result, out var distance) && distance != 0)
        {
            ThrowOverlap();
        }
    }

    // Spans of bytes would do it too, but they end at 2 GB: a large image with linear colors has more. A distance below zero is a huge one here.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Overlap<TSource, TResult>(ReadOnlySpan<TSource> source, Span<TResult> result, out nuint distance) where TSource : unmanaged where TResult : unmanaged
    {
        distance = (nuint)Unsafe.ByteOffset(ref Unsafe.As<TSource, byte>(ref MemoryMarshal.GetReference(source)), ref Unsafe.As<TResult, byte>(ref MemoryMarshal.GetReference(result)));
        var isInSource = distance < (nuint)source.Length * (nuint)Unsafe.SizeOf<TSource>();
        var isSourceInResult = (nuint)0 - distance < (nuint)result.Length * (nuint)Unsafe.SizeOf<TResult>();
        return (isInSource || isSourceInResult) && !source.IsEmpty;
    }

    [DoesNotReturn]
    public static void ThrowTooShort() => throw new ArgumentException("The result is shorter than the source.", "result");

    [DoesNotReturn]
    public static void ThrowOverlap() => throw new ArgumentException("The result overlaps with the source.", "result");
}
