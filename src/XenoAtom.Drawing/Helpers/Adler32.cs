// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>The checksum at the end of data that zlib has compressed, as RFC 1950 defines it.</summary>
internal static class Adler32
{
    /// <summary>The checksum of nothing.</summary>
    public const uint Start = 1;

    private const uint Prime = 65521;

    // The sums for each of the 16 columns have 16 bits, enough for 257 bytes of 255.
    private const int BlockLength = 256 * 16;

    /// <summary>Continues a checksum with more bytes.</summary>
    /// <param name="checksum">The checksum until now, <see cref="Start"/> at the start.</param>
    /// <param name="bytes">The next bytes.</param>
    public static uint Append(uint checksum, ReadOnlySpan<byte> bytes)
    {
        // The first one is the sum of all bytes. The second one is the sum of the first one after each byte.
        var (sum, sumOfSums) = (checksum & 0xFFFF, checksum >> 16);
        while (!bytes.IsEmpty)
        {
            var block = bytes[..Math.Min(bytes.Length, BlockLength)];
            bytes = bytes[block.Length..];
            if (Vector128.IsHardwareAccelerated)
            {
                var vectors = MemoryMarshal.Cast<byte, Vector128<byte>>(block);
                AppendVectors(ref sum, ref sumOfSums, vectors);
                block = block[(vectors.Length * 16)..];
            }
            foreach (var value in block)
            {
                sum += value;
                sumOfSums += sum;
            }
            sum %= Prime;
            sumOfSums %= Prime;
        }
        return sumOfSums << 16 | sum;
    }

    private static void AppendVectors(ref uint sum, ref uint sumOfSums, ReadOnlySpan<Vector128<byte>> vectors)
    {
        // The sum of all bytes before each vector counts for its 16 bytes. In the vector, the first byte counts 16 times and the last one once.
        var sums = Vector128<uint>.Zero;
        var sumsBefore = Vector128<uint>.Zero;
        var (columnsLow, columnsHigh) = (Vector128<ushort>.Zero, Vector128<ushort>.Zero);
        foreach (var vector in vectors)
        {
            var (low, high) = Vector128.Widen(vector);
            columnsLow += low;
            columnsHigh += high;
            sumsBefore += sums;
            var pairs = (low + high).AsUInt32();
            sums += (pairs & Vector128.Create(0xFFFFu)) + (pairs >>> 16);
        }

        var total = (ulong)sumOfSums + (ulong)sum * (uint)(vectors.Length * 16) + 16 * (ulong)Vector128.Sum(sumsBefore);
        for (var i = 0; i < 8; i++)
        {
            total += (uint)((16 - i) * columnsLow[i] + (8 - i) * columnsHigh[i]);
        }
        sum += Vector128.Sum(sums);
        sumOfSums = (uint)(total % Prime);
    }
}
