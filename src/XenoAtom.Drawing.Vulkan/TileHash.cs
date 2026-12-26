// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Makes the hash codes of the keys of tiles, with random numbers that no file can know.</summary>
/// <remarks>
/// <para>
/// A file from the web chooses its shapes, and with many keys of the same hash code, each lookup would be slow. So each part of a key has a random number: the
/// two halves of the number are added to the two halves of the part, and the hash code is the sum of the products of these halves. Two different keys, whatever
/// they are, have the same sum for at most one of 2^32 choices of the random numbers. This is the hash NH, of the message code UMAC.
/// </para>
/// <para>
/// A random start for a chain of multiplications is not enough. If the highest bits of one part change, and the right ones of the next part too, such a chain
/// can give the same hash code for every start.
/// </para>
/// </remarks>
internal readonly struct TileHash
{
    /// <summary>The most parts that a key can have.</summary>
    public const int MaxParts = 20;

    private readonly Randoms _randoms;

    /// <summary>Chooses the random numbers.</summary>
    public TileHash() : this(Random.Shared)
    {
    }

    /// <summary>Takes the random numbers from a source, so that a test has the same ones each time.</summary>
    public TileHash(Random random) => random.NextBytes(MemoryMarshal.AsBytes((Span<ulong>)_randoms));

    /// <summary>Gets what a part adds to the sum.</summary>
    /// <param name="place">The place of the part in its key, below <see cref="MaxParts"/>.</param>
    /// <param name="part">The part.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong Get(int place, ulong part)
    {
        var random = _randoms[place];
        return (ulong)((uint)part + (uint)random) * ((uint)(part >> 32) + (uint)(random >> 32));
    }

    /// <summary>Gets the same for a number. 0 and -0 are equal, so they give the same.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong Get(int place, double part) => Get(place, BitConverter.DoubleToUInt64Bits(part + 0.0));

    /// <summary>Gets the hash code from the sum.</summary>
    /// <remarks>
    /// Usual numbers such as 10 or 20.5 end with many zeros. Then the low bits of the sum are the same for all keys, and keys in a regular order have sums in a
    /// regular order, whatever the random numbers are. After this, <see cref="ulong.GetHashCode"/>, from which a dictionary takes the place of a key, has good
    /// bits everywhere. The low bits alone have not.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Finish(ulong sum) => (sum ^ (sum >> 32)) * 0x9E3779B97F4A7C15;

    [InlineArray(MaxParts)]
    private struct Randoms
    {
        private ulong _first;
    }
}
