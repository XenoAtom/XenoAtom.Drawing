// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Conversions between <see cref="float"/> and <see cref="Half"/> for four numbers at once.</summary>
/// <remarks>
/// They give the same as the casts, except for the bits inside of a NaN. The methods are those of Fabian Giesen,
/// https://gist.github.com/rygorous/2156668, which are in the public domain.
/// </remarks>
internal static class HalfKernels
{
    /// <summary>Rounds four numbers to the nearest <see cref="Half"/>, and to the even one in the middle.</summary>
    /// <returns>The bits, each in 32 bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<uint> ToHalf(Vector128<float> value)
    {
        const int smallestNormal = (127 - 14) << 23;
        const int infinity = (127 + 16) << 23;

        var sign = value.AsInt32() & Vector128.Create(int.MinValue);
        var absolute = value.AsInt32() ^ sign;

        // Small results have no exponent. Adding a large number leaves only the bits that they have, rounded.
        var magic = Vector128.Create((127 - 15 + 23 - 10 + 1) << 23);
        var small = (absolute.AsSingle() + magic.AsSingle()).AsInt32() - magic;

        // The others get another exponent, and lose 13 bits. An odd result is rounded up in the middle.
        var odd = (absolute << (31 - 13)) >> 31;
        var normal = (absolute + Vector128.Create(0xFFF - ((127 - 15) << 23)) - odd) >>> 13;

        var special = Vector128.Create(0x7C00) | (Vector128.GreaterThan(absolute, Vector128.Create(0x7F800000)) & Vector128.Create(0x200));
        var result = Vector128.ConditionalSelect(Vector128.LessThan(absolute, Vector128.Create(smallestNormal)), small, normal);
        result = Vector128.ConditionalSelect(Vector128.LessThan(absolute, Vector128.Create(infinity)), result, special);
        return (result | (sign >>> 16)).AsUInt32();
    }

    /// <summary>Converts the bits of four <see cref="Half"/>, each in 32 bits. This is exact.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> ToSingle(Vector128<uint> bits)
    {
        var absolute = bits & Vector128.Create(0x7FFFu);
        var sign = (bits ^ absolute) << 16;

        // The multiplication corrects the exponent, also of the numbers that have none.
        var scaled = ((absolute << 13).AsSingle() * Vector128.Create((254 - 15) << 23).AsSingle()).AsUInt32();
        var special = Vector128.GreaterThan(absolute, Vector128.Create(0x7BFFu)) & Vector128.Create(0x7F800000u);
        return (scaled | special | sign).AsSingle();
    }
}
