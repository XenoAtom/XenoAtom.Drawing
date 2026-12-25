// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>
/// The way between linear light and sRGB with 8 bits. Both directions are exact: the linear light of a value is the nearest <see cref="float"/>,
/// and the value of a linear light is the one that the exact curve is rounded to.
/// </summary>
internal static class SrgbKernels
{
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
        // NaN is not greater than 0, so it becomes 0 here, and all that follows is about ordinary numbers.
        color &= Vector128.GreaterThan(color, Vector128<float>.Zero);
        color = Vector128.MinNative(Vector128.MaxNative(color, Vector128.Create(SrgbTables.LowestBits).AsSingle()), Vector128.Create(SrgbTables.HighestBits).AsSingle());
        var redGreen = color.AsUInt64().ToScalar();
        var blue = color.AsUInt32().GetElement(2);

        // The product is exact with double. With float, some numbers beside the middle of two values would be rounded to the middle first.
        var alpha = (uint)(int)(color.GetElement(3) * 255.0 + 0.5);
        return EncodeChannel((uint)redGreen) | EncodeChannel((uint)(redGreen >> 32)) << 8 | EncodeChannel(blue) << 16 | alpha << 24;
    }

    // The bits are between the lowest and the highest ones, so no index is outside of a table.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint EncodeChannel(uint bits)
    {
        uint upper = Unsafe.Add(ref MemoryMarshal.GetReference(SrgbTables.Upper), (nuint)((bits >> SrgbTables.BucketShift) - (SrgbTables.LowestBits >> SrgbTables.BucketShift)));
        var threshold = Unsafe.Add(ref MemoryMarshal.GetReference(SrgbTables.Thresholds), (nuint)upper);

        // Minus 1 if the bits are below the threshold: the difference is negative then.
        return upper - ((bits - threshold) >> 31);
    }

    public static void Decode(ReadOnlySpan<ColorRgba8> colors, Span<Color> result)
    {
        ref var source = ref Unsafe.As<ColorRgba8, uint>(ref MemoryMarshal.GetReference(colors));
        ref var destination = ref Unsafe.As<Color, float>(ref MemoryMarshal.GetReference(result));
        for (nuint i = 0; i < (nuint)colors.Length; i++)
        {
            Decode(Unsafe.Add(ref source, i)).StoreUnsafe(ref destination, i * 4);
        }
    }

    public static void Encode(ReadOnlySpan<Color> colors, Span<ColorRgba8> result)
    {
        ref var source = ref Unsafe.As<Color, float>(ref MemoryMarshal.GetReference(colors));
        ref var destination = ref Unsafe.As<ColorRgba8, uint>(ref MemoryMarshal.GetReference(result));
        for (nuint i = 0; i < (nuint)colors.Length; i++)
        {
            Unsafe.Add(ref destination, i) = Encode(Vector128.LoadUnsafe(ref source, i * 4));
        }
    }
}
