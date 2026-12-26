// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Conversions between <see cref="float"/> and <see cref="Half"/> for several numbers at once.</summary>
/// <remarks>
/// They give the same as the casts, except for the bits inside of a NaN and for numbers that are too large. The methods are those of Fabian Giesen,
/// https://gist.github.com/rygorous/2156668, which are in the public domain.
/// </remarks>
internal static class HalfKernels
{
    // The largest number, 65504.
    private const int Largest = 0x477FE000;
    private const int SmallestNormal = (127 - 14) << 23;
    private const int Infinity = 0x7F800000;

    // Adding this large number to a small one leaves only the bits that it has as a half, rounded.
    private const int Magic = (127 - 15 + 23 - 10 + 1) << 23;

    // Another exponent, and what rounds the 13 bits that get lost. An odd result is rounded up in the middle.
    private const int Normal = 0xFFF - ((127 - 15) << 23);

    // From the bits of the largest number to those of NaN.
    private const int LargestToNaN = 0x7BFF ^ 0x7E00;

    /// <summary>
    /// Rounds eight numbers to the nearest <see cref="Half"/>, and to the even one in the middle. A number that is too large becomes the largest one:
    /// it would be infinite otherwise, and something transparent over it not a number.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<ushort> ToFiniteHalf(Vector128<float> lower, Vector128<float> upper)
    {
        return Vector128Helper.NarrowFitting(Convert(lower), Convert(upper));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<uint> Convert(Vector128<float> value)
        {
            var sign = value.AsInt32() & Vector128.Create(int.MinValue);
            var absolute = value.AsInt32() ^ sign;
            var isNaN = Vector128.GreaterThan(absolute, Vector128.Create(Infinity));
            absolute = Vector128.Min(absolute, Vector128.Create(Largest));

            // Small results have no exponent.
            var small = (absolute.AsSingle() + Vector128.Create(Magic).AsSingle()).AsInt32() - Vector128.Create(Magic);
            var odd = (absolute << (31 - 13)) >> 31;
            var normal = (absolute + Vector128.Create(Normal) - odd) >>> 13;
            var result = Vector128.ConditionalSelect(Vector128.LessThan(absolute, Vector128.Create(SmallestNormal)), small, normal);
            return (result ^ (isNaN & Vector128.Create(LargestToNaN)) | (sign >>> 16)).AsUInt32();
        }
    }

    /// <inheritdoc cref="ToFiniteHalf(Vector128{float}, Vector128{float})"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<ushort> ToFiniteHalf(Vector256<float> value)
    {
        var sign = value.AsInt32() & Vector256.Create(int.MinValue);
        var absolute = value.AsInt32() ^ sign;
        var isNaN = Vector256.GreaterThan(absolute, Vector256.Create(Infinity));
        absolute = Vector256.Min(absolute, Vector256.Create(Largest));
        var small = (absolute.AsSingle() + Vector256.Create(Magic).AsSingle()).AsInt32() - Vector256.Create(Magic);
        var odd = (absolute << (31 - 13)) >> 31;
        var normal = (absolute + Vector256.Create(Normal) - odd) >>> 13;
        var result = Vector256.ConditionalSelect(Vector256.LessThan(absolute, Vector256.Create(SmallestNormal)), small, normal);
        result = result ^ (isNaN & Vector256.Create(LargestToNaN)) | (sign >>> 16);
        return Vector128Helper.NarrowFitting(result.GetLower().AsUInt32(), result.GetUpper().AsUInt32());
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

    /// <summary>Converts eight <see cref="Half"/>, as <see cref="ToSingle(Vector128{uint})"/> does.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<float> ToSingle(Vector128<ushort> halves)
    {
        var bits = Vector256.WidenLower(halves.ToVector256Unsafe());
        var absolute = bits & Vector256.Create(0x7FFFu);
        var sign = (bits ^ absolute) << 16;
        var scaled = ((absolute << 13).AsSingle() * Vector256.Create((254 - 15) << 23).AsSingle()).AsUInt32();
        var special = Vector256.GreaterThan(absolute, Vector256.Create(0x7BFFu)) & Vector256.Create(0x7F800000u);
        return (scaled | special | sign).AsSingle();
    }
}
