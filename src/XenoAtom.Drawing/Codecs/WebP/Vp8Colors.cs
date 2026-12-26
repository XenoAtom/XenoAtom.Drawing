// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>Makes rows of colors out of the brightness of each pixel, and two color differences for each 2 × 2 of them.</summary>
/// <remarks>All results are those of libwebp, bit by bit.</remarks>
internal static class Vp8Colors
{
    // How many pixels are done at once. The rows have to be valid until the next multiple of it.
    public const int BlockWidth = 16;

    private const int FractionBits = 6;

    /// <summary>Converts a row.</summary>
    /// <param name="y">The brightness of the pixels.</param>
    /// <param name="nearU">The first difference in the nearest row. The sample i is at i + 1, and one before the first and after the last repeats them.</param>
    /// <param name="farU">The first difference in the row on the other side of the pixels.</param>
    /// <param name="nearV">The second difference in the nearest row.</param>
    /// <param name="farV">The second difference in the other row.</param>
    /// <param name="alpha">The alpha of the pixels, or nothing if they are opaque.</param>
    /// <param name="target">Gets the pixels as red, green, blue and alpha.</param>
    public static void Convert(ReadOnlySpan<byte> y, ReadOnlySpan<byte> nearU, ReadOnlySpan<byte> farU, ReadOnlySpan<byte> nearV, ReadOnlySpan<byte> farV, ReadOnlySpan<byte> alpha, Span<byte> target)
    {
        var width = target.Length / 4;
        var roundedWidth = (width + BlockWidth - 1) & -BlockWidth;
        ArgumentOutOfRangeException.ThrowIfLessThan(y.Length, roundedWidth);
        var sampleCount = roundedWidth / 2 + 2;
        ArgumentOutOfRangeException.ThrowIfLessThan(nearU.Length, sampleCount);
        ArgumentOutOfRangeException.ThrowIfLessThan(farU.Length, sampleCount);
        ArgumentOutOfRangeException.ThrowIfLessThan(nearV.Length, sampleCount);
        ArgumentOutOfRangeException.ThrowIfLessThan(farV.Length, sampleCount);
        if (!alpha.IsEmpty)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(alpha.Length, width);
        }

        ref var fromY = ref MemoryMarshal.GetReference(y);
        ref var fromNearU = ref MemoryMarshal.GetReference(nearU);
        ref var fromFarU = ref MemoryMarshal.GetReference(farU);
        ref var fromNearV = ref MemoryMarshal.GetReference(nearV);
        ref var fromFarV = ref MemoryMarshal.GetReference(farV);
        ref var to = ref MemoryMarshal.GetReference(target);
        var opaque = Vector128<byte>.AllBitsSet;
        var x = 0;
        for (; x + BlockWidth <= width; x += BlockWidth)
        {
            var values = alpha.IsEmpty ? opaque : Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(alpha), (nuint)x);
            Convert16(ref fromY, ref fromNearU, ref fromFarU, ref fromNearV, ref fromFarV, x, values, ref Unsafe.Add(ref to, x * 4));
        }
        if (x < width)
        {
            Span<byte> last = stackalloc byte[BlockWidth * 5];
            var values = opaque;
            if (!alpha.IsEmpty)
            {
                var rest = last[(BlockWidth * 4)..];
                alpha[x..width].CopyTo(rest);
                values = Vector128.Create(rest);
            }
            Convert16(ref fromY, ref fromNearU, ref fromFarU, ref fromNearV, ref fromFarV, x, values, ref MemoryMarshal.GetReference(last));
            last[..((width - x) * 4)].CopyTo(target[(x * 4)..]);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Convert16(ref byte y, ref byte nearU, ref byte farU, ref byte nearV, ref byte farV, int x, Vector128<byte> alpha, ref byte target)
    {
        var brightness = Vector128.LoadUnsafe(ref y, (nuint)x);
        var (evenU, oddU) = Enlarge(ref nearU, ref farU, x / 2);
        var (evenV, oddV) = Enlarge(ref nearV, ref farV, x / 2);

        // Two pixels beside each other have the same position in the two vectors of the differences.
        var (r0, g0, b0) = ToColors(Vector128.WidenLower(brightness), Vector128Helper.ZipLower(evenU, oddU), Vector128Helper.ZipLower(evenV, oddV));
        var (r1, g1, b1) = ToColors(Vector128.WidenUpper(brightness), Vector128Helper.ZipUpper(evenU, oddU), Vector128Helper.ZipUpper(evenV, oddV));
        var red = Vector128Helper.NarrowToBytes(r0, r1, FractionBits);
        var green = Vector128Helper.NarrowToBytes(g0, g1, FractionBits);
        var blue = Vector128Helper.NarrowToBytes(b0, b1, FractionBits);
        var (redGreen0, redGreen1) = (Vector128Helper.ZipLower(red, green).AsUInt16(), Vector128Helper.ZipUpper(red, green).AsUInt16());
        var (blueAlpha0, blueAlpha1) = (Vector128Helper.ZipLower(blue, alpha).AsUInt16(), Vector128Helper.ZipUpper(blue, alpha).AsUInt16());
        Vector128Helper.ZipLower(redGreen0, blueAlpha0).AsByte().StoreUnsafe(ref target);
        Vector128Helper.ZipUpper(redGreen0, blueAlpha0).AsByte().StoreUnsafe(ref target, 16);
        Vector128Helper.ZipLower(redGreen1, blueAlpha1).AsByte().StoreUnsafe(ref target, 32);
        Vector128Helper.ZipUpper(redGreen1, blueAlpha1).AsByte().StoreUnsafe(ref target, 48);
    }

    // Each pixel gets 9/16 of the nearest sample, 3/16 of the next ones beside it and in the other row, and 1/16 of the one between these. The nearest
    // sample is the same for two pixels, of which the even one is nearer to the sample before, and the odd one to the sample after it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector128<ushort> Even, Vector128<ushort> Odd) Enlarge(ref byte near, ref byte far, int index)
    {
        near = ref Unsafe.Add(ref near, index);
        far = ref Unsafe.Add(ref far, index);
        var before = Mix(ref near, ref far, 0, 3, 1);
        var center = Mix(ref near, ref far, 1, 9, 3) + Vector128.Create((ushort)8);
        var after = Mix(ref near, ref far, 2, 3, 1);
        return ((center + before) >>> 4, (center + after) >>> 4);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<ushort> Mix(ref byte near, ref byte far, int offset, byte nearFactor, byte farFactor)
            => Vector128Helper.MultiplyAddLower(Vector128Helper.Load8Bytes(ref Unsafe.Add(ref near, offset)), Vector128Helper.Load8Bytes(ref Unsafe.Add(ref far, offset)), nearFactor, farFactor);
    }

    // The formula of libwebp. The results have FractionBits bits after the point. Those of blue are too large for a sign, so they are cut at 0 instead.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static (Vector128<short> Red, Vector128<short> Green, Vector128<ushort> Blue) ToColors(Vector128<ushort> y, Vector128<ushort> u, Vector128<ushort> v)
    {
        var brightness = Vector128Helper.MultiplyByte(y, 19077);
        var red = brightness + Vector128Helper.MultiplyByte(v, 26149) - Vector128.Create((ushort)14234);
        var green = brightness + Vector128.Create((ushort)8708) - Vector128Helper.MultiplyByte(u, 6419) - Vector128Helper.MultiplyByte(v, 13320);
        var blue = Vector128.SubtractSaturate(brightness + Vector128Helper.MultiplyByte(u, 33050), Vector128.Create((ushort)17685));
        return (red.AsInt16(), green.AsInt16(), blue);
    }
}
