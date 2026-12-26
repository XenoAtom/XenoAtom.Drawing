// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>Guesses the pixels of a block from those above and to the left of it.</summary>
/// <remarks>
/// All methods get the first pixel of the block in a buffer with the distance <see cref="Stride"/> between two rows. The pixels above and to the
/// left are in the same buffer, also at the edges of the image, where they are constants.
/// </remarks>
internal static class Vp8Predictor
{
    // The modes, with the numbers that select their probabilities. Only blocks of 4 × 4 pixels have those after the first four.
    public const int Dc = 0;
    public const int Gradient = 1;
    public const int Vertical = 2;
    public const int Horizontal = 3;
    public const int LeftDown = 4;
    public const int RightDown = 5;
    public const int VerticalRight = 6;
    public const int VerticalLeft = 7;
    public const int HorizontalDown = 8;
    public const int HorizontalUp = 9;

    /// <summary>The number of bytes from one row to the next.</summary>
    public const int Stride = 32;

    /// <summary>Guesses 16 × 16 pixels.</summary>
    /// <param name="mode">One of the first four modes.</param>
    /// <param name="block">The first pixel.</param>
    /// <param name="hasAbove">Whether the image has pixels above.</param>
    /// <param name="hasLeft">Whether the image has pixels to the left.</param>
    public static void Predict16(int mode, ref byte block, bool hasAbove, bool hasLeft)
    {
        ref var above = ref Unsafe.Subtract(ref block, Stride);
        switch (mode)
        {
            case Dc:
                Fill16(ref block, Vector128.Create(GetAverage(ref block, 16, hasAbove, hasLeft)));
                break;

            case Vertical:
                Fill16(ref block, Vector128.LoadUnsafe(ref above));
                break;

            case Horizontal:
                for (var y = 0; y < 16; y++)
                {
                    ref var row = ref Unsafe.Add(ref block, y * Stride);
                    Vector128.Create(Unsafe.Subtract(ref row, 1)).StoreUnsafe(ref row);
                }
                break;

            default:
                var pixels = Vector128.LoadUnsafe(ref above);
                var corner = Vector128.Create((short)Unsafe.Subtract(ref above, 1));
                var (lower, upper) = (Vector128.WidenLower(pixels).AsInt16() - corner, Vector128.WidenUpper(pixels).AsInt16() - corner);
                for (var y = 0; y < 16; y++)
                {
                    ref var row = ref Unsafe.Add(ref block, y * Stride);
                    var left = Vector128.Create((short)Unsafe.Subtract(ref row, 1));
                    Vector128Helper.NarrowToBytes(lower + left, upper + left).StoreUnsafe(ref row);
                }
                break;
        }

        static void Fill16(ref byte block, Vector128<byte> row)
        {
            for (var y = 0; y < 16; y++)
            {
                row.StoreUnsafe(ref block, (nuint)(y * Stride));
            }
        }
    }

    /// <summary>Guesses 8 × 8 pixels.</summary>
    /// <inheritdoc cref="Predict16"/>
    public static void Predict8(int mode, ref byte block, bool hasAbove, bool hasLeft)
    {
        ref var above = ref Unsafe.Subtract(ref block, Stride);
        switch (mode)
        {
            case Dc:
                Fill8(ref block, GetAverage(ref block, 8, hasAbove, hasLeft) * 0x0101010101010101ul);
                break;

            case Vertical:
                Fill8(ref block, Unsafe.ReadUnaligned<ulong>(ref above));
                break;

            case Horizontal:
                for (var y = 0; y < 8; y++)
                {
                    ref var row = ref Unsafe.Add(ref block, y * Stride);
                    Unsafe.WriteUnaligned(ref row, Unsafe.Subtract(ref row, 1) * 0x0101010101010101ul);
                }
                break;

            default:
                var pixels = Vector128.WidenLower(Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<ulong>(ref above)).AsByte()).AsInt16();
                var differences = pixels - Vector128.Create((short)Unsafe.Subtract(ref above, 1));
                for (var y = 0; y < 8; y += 2)
                {
                    ref var row = ref Unsafe.Add(ref block, y * Stride);
                    ref var next = ref Unsafe.Add(ref row, Stride);
                    var bytes = Vector128Helper.NarrowToBytes(differences + Vector128.Create((short)Unsafe.Subtract(ref row, 1)), differences + Vector128.Create((short)Unsafe.Subtract(ref next, 1)));
                    Vector128Helper.StoreLower(bytes, ref row);
                    Vector128Helper.StoreUpper(bytes, ref next);
                }
                break;
        }

        static void Fill8(ref byte block, ulong row)
        {
            for (var y = 0; y < 8; y++)
            {
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref block, y * Stride), row);
            }
        }
    }

    /// <summary>Guesses 4 × 4 pixels. They can depend on 8 pixels above, and all of them are in the buffer.</summary>
    public static void Predict4(int mode, ref byte block)
    {
        ref var aboveRow = ref Unsafe.Subtract(ref block, Stride);
        var above = Unsafe.ReadUnaligned<ulong>(ref aboveRow);

        // The pixels to the left from the bottom to the top, and the one in the corner
        var left = Unsafe.Add(ref block, 3 * Stride - 1) | (uint)Unsafe.Add(ref block, 2 * Stride - 1) << 8 | (uint)Unsafe.Add(ref block, Stride - 1) << 16
            | (ulong)Unsafe.Subtract(ref block, 1) << 24 | (ulong)Unsafe.Subtract(ref aboveRow, 1) << 32;
        ulong average2, average3;
        switch (mode)
        {
            case Dc:
                var sum = GetSum((uint)above) + GetSum((uint)left);
                Fill4(ref block, ((sum + 4) >> 3) * 0x01010101u);
                break;

            case Gradient:
                var differences = Vector128.WidenLower(Vector128.CreateScalarUnsafe((uint)above).AsByte()).AsInt16() - Vector128.Create((short)(left >> 32));
                for (var y = 0; y < 4; y++)
                {
                    ref var row = ref Unsafe.Add(ref block, y * Stride);
                    var values = differences + Vector128.Create((short)Unsafe.Subtract(ref row, 1));
                    Unsafe.WriteUnaligned(ref row, Vector128Helper.NarrowToBytes(values, values).AsUInt32().ToScalar());
                }
                break;

            case Vertical:
                Fill4(ref block, (uint)Average(above << 8 | left >> 32, above, above >> 8));
                break;

            case Horizontal:
                average3 = Average(left << 8 | left & 0xFF, left, left >> 8);
                Store4(ref block, (uint)(average3 >> 24 & 0xFF) * 0x01010101, (uint)(average3 >> 16 & 0xFF) * 0x01010101, (uint)(average3 >> 8 & 0xFF) * 0x01010101, (uint)(average3 & 0xFF) * 0x01010101);
                break;

            case LeftDown:
                average3 = Average(above, above >> 8, above >> 16 | above >> 56 << 48);
                Store4(ref block, (uint)average3, (uint)(average3 >> 8), (uint)(average3 >> 16), (uint)(average3 >> 24));
                break;

            case RightDown:
                average3 = Average(left | above << 40, left >> 8 | above << 32, left >> 16 | above << 24);
                Store4(ref block, (uint)(average3 >> 24), (uint)(average3 >> 16), (uint)(average3 >> 8), (uint)average3);
                break;

            case VerticalRight:
                // The rows below continue the first two, half a pixel lower on each second one.
                average3 = Average(left | above << 40, left >> 8 | above << 32, left >> 16 | above << 24);
                average2 = Average(left >> 32 | above << 8, above);
                Store4(ref block, (uint)average2, (uint)(average3 >> 24), (uint)(average2 << 8 | average3 >> 16 & 0xFF), (uint)(average3 >> 24 << 8 | average3 >> 8 & 0xFF));
                break;

            case VerticalLeft:
                average3 = Average(above, above >> 8, above >> 16);
                average2 = Average(above, above >> 8);
                Store4(ref block, (uint)average2, (uint)average3, (uint)(average2 >> 8 & 0xFFFFFF | (average3 >> 32 & 0xFF) << 24), (uint)(average3 >> 8 & 0xFFFFFF | (average3 >> 40 & 0xFF) << 24));
                break;

            case HorizontalDown:
                average3 = Average(left | above << 40, left >> 8 | above << 32, left >> 16 | above << 24);
                average2 = Average(left, left >> 8);
                var steps = Interleave((uint)average2, (uint)average3);
                Store4(ref block, (uint)(steps >> 48 | (average3 >> 32 & 0xFFFF) << 16), (uint)(steps >> 32), (uint)(steps >> 16), (uint)steps);
                break;

            default:
                // From the top to the bottom, where the last pixel repeats
                var down = left >> 24 & 0xFF | (left >> 16 & 0xFF) << 8 | (left >> 8 & 0xFF) << 16 | (left & 0xFF) * 0x0101010101000000;
                steps = Interleave((uint)Average(down, down >> 8), (uint)Average(down, down >> 8, down >> 16));
                var last = (uint)(left & 0xFF) * 0x01010101;
                Store4(ref block, (uint)steps, (uint)(steps >> 16), (uint)(steps >> 32), last);
                break;
        }

        static uint GetSum(uint pixels)
        {
            var pairs = (pixels & 0xFF00FF) + (pixels >> 8 & 0xFF00FF);
            return (pairs & 0xFFFF) + (pairs >> 16);
        }

        static void Fill4(ref byte block, uint row) => Store4(ref block, row, row, row, row);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Store4(ref byte block, uint row0, uint row1, uint row2, uint row3)
    {
        Unsafe.WriteUnaligned(ref block, row0);
        Unsafe.WriteUnaligned(ref Unsafe.Add(ref block, Stride), row1);
        Unsafe.WriteUnaligned(ref Unsafe.Add(ref block, 2 * Stride), row2);
        Unsafe.WriteUnaligned(ref Unsafe.Add(ref block, 3 * Stride), row3);
    }

    // The average of all pixels above and to the left that the image has
    private static byte GetAverage(ref byte block, int size, bool hasAbove, bool hasLeft)
    {
        if (!hasAbove && !hasLeft)
        {
            return 128;
        }
        var sum = 0;
        for (var i = 0; i < size; i++)
        {
            sum += hasAbove ? Unsafe.Add(ref block, i - Stride) : 0;
            sum += hasLeft ? Unsafe.Add(ref block, i * Stride - 1) : 0;
        }
        var count = hasAbove && hasLeft ? size * 2 : size;
        return (byte)((sum + count / 2) / count);
    }

    // (a + b + 1) / 2 for each byte
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Average(ulong a, ulong b) => (a | b) - ((a ^ b) >> 1 & 0x7F7F7F7F7F7F7F7F);

    // (a + 2 · b + c + 2) / 4 for each byte
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Average(ulong a, ulong b, ulong c) => Average((a & c) + ((a ^ c) >> 1 & 0x7F7F7F7F7F7F7F7F), b);

    // Takes the bytes of both in turn: a0, b0, a1, b1...
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Interleave(uint a, uint b)
        => Vector128Helper.ZipLower(Vector128.CreateScalarUnsafe(a).AsByte(), Vector128.CreateScalarUnsafe(b).AsByte()).AsUInt64().ToScalar();
}
