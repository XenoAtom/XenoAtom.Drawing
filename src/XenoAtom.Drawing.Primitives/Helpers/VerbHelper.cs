// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Finds the lines of a path that follow each other.</summary>
internal static class VerbHelper
{
    /// <summary>Returns whether there are at least 8 lines from an index on.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool HasManyLines(ReadOnlySpan<PathVerb> verbs, int start)
        => verbs.Length - start >= sizeof(ulong)
           && Unsafe.ReadUnaligned<ulong>(ref Unsafe.As<PathVerb, byte>(ref Unsafe.Add(ref MemoryMarshal.GetReference(verbs), start))) == (byte)PathVerb.Line * 0x0101010101010101UL;

    /// <summary>Counts the lines from the index of a line on.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int CountLines(ReadOnlySpan<PathVerb> verbs, int start)
    {
        if (HasManyLines(verbs, start))
        {
            return CountManyLines(verbs[start..]);
        }
        var end = start + 1;
        while (end < verbs.Length && verbs[end] == PathVerb.Line)
        {
            end++;
        }
        return end - start;
    }

    // A search with vectors is a call that takes as long as a few lines one by one.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int CountManyLines(ReadOnlySpan<PathVerb> verbs)
    {
        var count = MemoryMarshal.Cast<PathVerb, byte>(verbs).IndexOfAnyExcept((byte)PathVerb.Line);
        return count < 0 ? verbs.Length : count;
    }
}
