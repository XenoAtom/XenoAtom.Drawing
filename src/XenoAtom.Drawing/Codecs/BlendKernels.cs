// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Codecs;

/// <summary>Mixes pixels with 8 bits as browsers do it for the frames of an animation: with the numbers of the file, not with linear light.</summary>
internal static class BlendKernels
{
    private const uint AlphaMask = 0xFF000000;

    /// <summary>Draws pixels over others. All have straight alpha. Each result is the exact one, rounded to the nearest number.</summary>
    /// <param name="source">The pixels on top, as red, green, blue and alpha.</param>
    /// <param name="target">The pixels below, which get the result.</param>
    public static void DrawOver(ReadOnlySpan<byte> source, Span<byte> target)
    {
        Debug.Assert(source.Length == target.Length && source.Length % 4 == 0);
        var from = MemoryMarshal.Cast<byte, uint>(source);
        var to = MemoryMarshal.Cast<byte, uint>(target);
        var i = 0;
        for (; i + Vector128<uint>.Count <= from.Length; i += Vector128<uint>.Count)
        {
            var top = Vector128.Create(from[i..]);
            var alpha = top & Vector128.Create(AlphaMask);
            if (alpha == Vector128<uint>.Zero)
            {
                continue;
            }
            if (alpha == Vector128.Create(AlphaMask))
            {
                top.CopyTo(to[i..]);
                continue;
            }

            var below = Vector128.Create(to[i..]);
            if ((below & Vector128.Create(AlphaMask)) == Vector128.Create(AlphaMask))
            {
                DrawOverOpaque(top, below).CopyTo(to[i..]);
                continue;
            }
            for (var j = i; j < i + Vector128<uint>.Count; j++)
            {
                to[j] = DrawOver(from[j], to[j]);
            }
        }
        for (; i < from.Length; i++)
        {
            to[i] = DrawOver(from[i], to[i]);
        }
    }

    /// <summary>Draws one pixel over another.</summary>
    public static uint DrawOver(uint top, uint below)
    {
        var topAlpha = top >> 24;
        var belowAlpha = below >> 24;
        if (topAlpha == 255 || belowAlpha == 0)
        {
            // Without anything below, the color stays. If both are transparent, no color can be seen.
            return topAlpha == 0 ? below : top;
        }
        if (topAlpha == 0)
        {
            return below;
        }

        // The shares of both colors, and their sum, which is the alpha of the result. All are 255 times larger than usual.
        var topShare = topAlpha * 255;
        var belowShare = belowAlpha * (255 - topAlpha);
        var sum = topShare + belowShare;
        var result = (sum + 127) / 255 << 24;
        for (var shift = 0; shift < 24; shift += 8)
        {
            var value = (top >> shift & 0xFF) * topShare + (below >> shift & 0xFF) * belowShare;
            result |= (value + sum / 2) / sum << shift;
        }
        return result;
    }

    // Four pixels over opaque ones
    private static Vector128<uint> DrawOverOpaque(Vector128<uint> top, Vector128<uint> below)
    {
        // The alpha of a pixel for each of its four bytes. The alpha of the result is 255 as the one below, because 255 is also taken for the one above.
        var alpha = Vector128.Shuffle(top.AsByte(), Vector128.Create((byte)3, 3, 3, 3, 7, 7, 7, 7, 11, 11, 11, 11, 15, 15, 15, 15));
        var color = top.AsByte() | Vector128.Create(AlphaMask).AsByte();
        var low = Mix(Vector128.WidenLower(color), Vector128.WidenLower(below.AsByte()), Vector128.WidenLower(alpha));
        var high = Mix(Vector128.WidenUpper(color), Vector128.WidenUpper(below.AsByte()), Vector128.WidenUpper(alpha));
        return Vector128.Narrow(low, high).AsUInt32();
    }

    // (a · alpha + b · (255 − alpha)) / 255, rounded. The sum is at most 255², and the two shifts give the exact quotient for all such numbers.
    private static Vector128<ushort> Mix(Vector128<ushort> a, Vector128<ushort> b, Vector128<ushort> alpha)
    {
        var sum = a * alpha + b * (Vector128.Create((ushort)255) - alpha) + Vector128.Create((ushort)128);
        return (sum + (sum >> 8)) >> 8;
    }
}
