// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace XenoAtom.Drawing.Helpers;

/// <summary>
/// The way between linear light and sRGB with 8 bits. Both directions are exact: the linear light of a value is the nearest <see cref="float"/>,
/// and the value of a linear light is the one that the exact curve is rounded to.
/// </summary>
internal static class SrgbKernels
{
    // How many floats beside the middle of two values EncodeOpaque calls near.
    private const uint NearMiddle = 128;

    // Numbers for 0 and 255 that are far from the middle of two values: in the middle of the first piece of the table, and of the last one.
    private const uint BlackBits = SrgbTables.LowestBits | 1 << (SrgbTables.BucketShift - 1);
    private const uint WhiteBits = SrgbTables.HighestBits & ~0u << (SrgbTables.BucketShift - 1);

    /// <summary>Gets the linear light of a color.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<float> Decode(uint rgba)
    {
        ref var linear = ref MemoryMarshal.GetReference(SrgbTables.Linear);
        return Vector128.Create(
            Unsafe.Add(ref linear, (nuint)(byte)rgba),
            Unsafe.Add(ref linear, (nuint)(byte)(rgba >> 8)),
            Unsafe.Add(ref linear, (nuint)(byte)(rgba >> 16)),
            Unsafe.Add(ref MemoryMarshal.GetReference(SrgbTables.Alpha), (nuint)(rgba >> 24)));
    }

    /// <summary>Gets the nearest color with 8 bits. What is outside of 0 to 1 is clipped, and NaN is 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Encode(Vector128<float> color)
    {
        color = Clip(color, SrgbTables.LowestBits, SrgbTables.HighestBits);
        var redGreen = color.AsUInt64().ToScalar();
        var blue = color.AsUInt32().GetElement(2);

        // The product is exact with double. With float, some numbers beside the middle of two values would be rounded to the middle first.
        var alpha = (uint)double.ConvertToIntegerNative<int>(color.GetElement(3) * 255.0 + 0.5);
        return GetStep((uint)redGreen) >> 16 | GetStep((uint)(redGreen >> 32)) >> 8 & 0xFF00 | GetStep(blue) & 0xFF0000 | alpha << 24;
    }

    /// <summary>Gets the nearest opaque color with 8 bits, and whether a formula for the curve can give another one.</summary>
    /// <param name="color">The color. Its alpha is not read.</param>
    /// <param name="isNearMiddle">
    /// Whether one of its numbers is at most 128 floats beside the middle of two values. It is also true for a few others, but never for 0 and 1.
    /// </param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint EncodeOpaque(Vector128<float> color, out bool isNearMiddle)
    {
        color = Clip(color, BlackBits, WhiteBits);
        var redGreen = color.AsUInt64().ToScalar();
        uint red = GetStep((uint)redGreen), green = GetStep((uint)(redGreen >> 32)), blue = GetStep(color.AsUInt32().GetElement(2));

        // The low bits overflow in the middle.
        isNearMiddle = (ushort)(red + NearMiddle) < 2 * NearMiddle | (ushort)(green + NearMiddle) < 2 * NearMiddle | (ushort)(blue + NearMiddle) < 2 * NearMiddle;
        return red >> 16 | green >> 8 & 0xFF00 | blue & 0xFF0000 | 0xFF000000;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Clip(Vector128<float> color, uint lowestBits, uint highestBits)
    {
        // NaN is 0 too, so all that follows is about ordinary numbers. On x64, the second number is the result when one of the two is NaN.
        var lowest = Vector128.Create(lowestBits).AsSingle();
        color = Sse.IsSupported ? Sse.Max(color, lowest) : Vector128.MaxNative(color & Vector128.GreaterThan(color, Vector128<float>.Zero), lowest);
        return Vector128.MinNative(color, Vector128.Create(highestBits).AsSingle());
    }

    // The value, in the bits from 16 on. The bits are between the lowest and the highest ones, so no index is outside of the table. Its first
    // index is subtracted with 64 bits on x64, where it becomes a part of the address. On ARM64, that takes two instructions more than with 32
    // bits, where the shift is a part of the subtraction and the extension to 64 bits a part of the address.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint GetStep(uint bits)
        => Unsafe.Add(ref MemoryMarshal.GetReference(SrgbTables.Steps), Sse.IsSupported
            ? (nint)(bits >> SrgbTables.BucketShift) - (nint)(SrgbTables.LowestBits >> SrgbTables.BucketShift)
            : (nint)((bits >> SrgbTables.BucketShift) - (SrgbTables.LowestBits >> SrgbTables.BucketShift))) + bits;

    public static void Decode(ReadOnlySpan<ColorRgba8> colors, Span<Color> result)
    {
        ref var source = ref Unsafe.As<ColorRgba8, uint>(ref MemoryMarshal.GetReference(colors));
        ref var destination = ref Unsafe.As<Color, float>(ref MemoryMarshal.GetReference(result));
        for (nuint i = 0; i < (nuint)colors.Length; i++)
        {
            Decode(Unsafe.Add(ref source, i)).StoreUnsafe(ref destination, i * 4);
        }
    }

    /// <summary>Gets the linear light of opaque colors.</summary>
    /// <param name="colors">The colors. Their fourth byte is not read.</param>
    /// <param name="isBlueFirst">Whether the first byte is blue and the third one red.</param>
    /// <param name="result">Gets as many colors, with an alpha of 1.</param>
    public static void DecodeOpaque(ReadOnlySpan<uint> colors, bool isBlueFirst, Span<Vector4> result)
    {
        ref var linear = ref MemoryMarshal.GetReference(SrgbTables.Linear);
        result = result[..colors.Length];
        if (isBlueFirst)
        {
            for (var i = 0; i < colors.Length; i++)
            {
                result[i] = Decode(ref linear, colors[i] >> 16, colors[i] >> 8, colors[i]);
            }
        }
        else
        {
            for (var i = 0; i < colors.Length; i++)
            {
                result[i] = Decode(ref linear, colors[i], colors[i] >> 8, colors[i] >> 16);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector4 Decode(ref float linear, uint red, uint green, uint blue)
            => Vector128.Create(Unsafe.Add(ref linear, (nuint)(byte)red), Unsafe.Add(ref linear, (nuint)(byte)green), Unsafe.Add(ref linear, (nuint)(byte)blue), 1).AsVector4();
    }

    /// <summary>Gets the nearest colors with 8 bits, as <see cref="Encode(Vector128{float})"/> does.</summary>
    /// <remarks>
    /// Without vectors that are wider than one color, the tables are faster than any formula. With them, a formula gives several colors at once,
    /// but not exactly. If a number is so near to the middle of two values that the formula can miss it, the tables decide.
    /// </remarks>
    public static void Encode(ReadOnlySpan<Color> colors, Span<ColorRgba8> result)
    {
        ref var source = ref Unsafe.As<Color, float>(ref MemoryMarshal.GetReference(colors));
        ref var destination = ref Unsafe.As<ColorRgba8, uint>(ref MemoryMarshal.GetReference(result));
        var length = (nuint)colors.Length;
        nuint i = 0;
        if (Vector512.IsHardwareAccelerated)
        {
            for (; i + 4 <= length; i += 4)
            {
                if (SrgbCurve.TryEncode(Vector512.LoadUnsafe(ref source, i * 4), out var values))
                {
                    Avx512F.ConvertToVector128Byte(values).AsUInt32().StoreUnsafe(ref destination, i);
                }
                else
                {
                    EncodeOneByOne(ref source, ref destination, i, 4);
                }
            }
        }
        else if (Vector256.IsHardwareAccelerated)
        {
            // Not four colors at once here: there are not enough registers for them.
            for (; i + 2 <= length; i += 2)
            {
                if (SrgbCurve.TryEncode(Vector256.LoadUnsafe(ref source, i * 4), out var values))
                {
                    var narrow = Sse2.PackSignedSaturate(values.GetLower(), values.GetUpper());

                    // As one number of 8 bytes. A Vector64 has no register on x64, so it would go over the stack.
                    Unsafe.WriteUnaligned(ref Unsafe.As<uint, byte>(ref Unsafe.Add(ref destination, i)), Sse2.PackUnsignedSaturate(narrow, narrow).AsDouble().ToScalar());
                }
                else
                {
                    EncodeOneByOne(ref source, ref destination, i, 2);
                }
            }
        }
        EncodeOneByOne(ref source, ref destination, i, length - i);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EncodeOneByOne(ref float source, ref uint destination, nuint start, nuint count)
    {
        for (var i = start; i < start + count; i++)
        {
            Unsafe.Add(ref destination, i) = Encode(Vector128.LoadUnsafe(ref source, i * 4));
        }
    }
}
