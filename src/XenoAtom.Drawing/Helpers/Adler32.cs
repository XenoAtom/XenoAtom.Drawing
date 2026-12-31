// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace XenoAtom.Drawing.Helpers;

/// <summary>The checksum at the end of data that zlib has compressed, as RFC 1950 defines it.</summary>
internal static class Adler32
{
    /// <summary>The checksum of nothing.</summary>
    public const uint Start = 1;

    private const uint Prime = 65521;

    // Even with unreduced 16-bit sums, 65535 * (n + 1) + 255 * n * (n + 1) / 2 fits in uint through n = 5552.
    // Round down to whole vectors. Before scaling by the vector width, the largest horizontal sum
    // of preceding bytes is 16 * 255 * 347 * 346 / 2; the largest weighted sum is 86 * 255 * (64 * 65 / 2).
    private const int BlockLength64 = 5504;
    private const int BlockLength32 = 5536;
    private const int BlockLength16 = 5552;

    // The sums for each of the 16 columns in the generic Vector128 fallback have 16 bits, enough for 256 bytes of 255.
    private const int BlockLengthGeneric = 256 * 16;

    /// <summary>Continues a checksum with more bytes.</summary>
    /// <param name="checksum">The checksum until now, <see cref="Start"/> at the start.</param>
    /// <param name="bytes">The next bytes.</param>
    public static uint Append(uint checksum, ReadOnlySpan<byte> bytes)
    {
        if (Avx512BW.IsSupported && bytes.Length >= 64)
        {
            return AppendAvx512(checksum, bytes);
        }
        if (Avx2.IsSupported && bytes.Length >= 32)
        {
            return AppendAvx2(checksum, bytes);
        }
        if (Dp.IsSupported && bytes.Length >= 64)
        {
            return AppendArm64DotProd(checksum, bytes);
        }
        if (Ssse3.IsSupported && bytes.Length >= 16)
        {
            return AppendSsse3(checksum, bytes);
        }
        if (Vector128.IsHardwareAccelerated && bytes.Length >= 16)
        {
            return AppendVector128(checksum, bytes);
        }
        return AppendScalar(checksum, bytes);
    }

    internal static uint AppendScalar(uint checksum, ReadOnlySpan<byte> bytes)
    {
        var (sum, sumOfSums) = (checksum & 0xFFFF, checksum >> 16);
        while (!bytes.IsEmpty)
        {
            var block = bytes[..Math.Min(bytes.Length, BlockLength16)];
            bytes = bytes[block.Length..];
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

    internal static uint AppendVector128(uint checksum, ReadOnlySpan<byte> bytes)
    {
        var (sum, sumOfSums) = (checksum & 0xFFFF, checksum >> 16);
        while (!bytes.IsEmpty)
        {
            var block = bytes[..Math.Min(bytes.Length, BlockLengthGeneric)];
            bytes = bytes[block.Length..];
            var vectors = MemoryMarshal.Cast<byte, Vector128<byte>>(block);
            if (!vectors.IsEmpty)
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

    internal static uint AppendSsse3(uint checksum, ReadOnlySpan<byte> bytes)
    {
        var (sum, sumOfSums) = (checksum & 0xFFFF, checksum >> 16);
        var zero = Vector128<byte>.Zero;
        var ones = Vector128<short>.One;
        var weights = Vector128.Create((sbyte)16, 15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1);

        while (!bytes.IsEmpty)
        {
            var block = bytes[..Math.Min(bytes.Length, BlockLength16)];
            bytes = bytes[block.Length..];
            var vectorCount = block.Length / 16;
            if (vectorCount > 0)
            {
                ref var ptr = ref MemoryMarshal.GetReference(block);
                var vSum = Vector128<uint>.Zero;
                var vSumBefore = Vector128<uint>.Zero;
                var vWeighted = Vector128<uint>.Zero;
                var end = (nuint)(vectorCount * 16);
                for (nuint i = 0; i < end; i += 16)
                {
                    var v = Vector128.LoadUnsafe(ref ptr, i);
                    vSumBefore += vSum;
                    vSum += Sse2.SumAbsoluteDifferences(v, zero).AsUInt32();
                    vWeighted += Sse2.MultiplyAddAdjacent(Ssse3.MultiplyAddAdjacent(v, weights), ones).AsUInt32();
                }
                var total = (ulong)sumOfSums + (ulong)sum * (uint)(vectorCount * 16) + ((ulong)Vector128.Sum(vSumBefore) << 4) + Vector128.Sum(vWeighted);
                sum += Vector128.Sum(vSum);
                sumOfSums = (uint)(total % Prime);
                block = block[(vectorCount * 16)..];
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

    internal static uint AppendAvx2(uint checksum, ReadOnlySpan<byte> bytes)
    {
        var (sum, sumOfSums) = (checksum & 0xFFFF, checksum >> 16);
        var zero = Vector256<byte>.Zero;
        var ones = Vector256<short>.One;
        var weights = Vector256.Create(
            (sbyte)32, 31, 30, 29, 28, 27, 26, 25, 24, 23, 22, 21, 20, 19, 18, 17,
            16, 15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1);

        while (bytes.Length >= 32)
        {
            var blockLength = Math.Min(bytes.Length, BlockLength32);
            var vectorCount = blockLength / 32;
            var processed = vectorCount * 32;
            ref var ptr = ref MemoryMarshal.GetReference(bytes);
            var vSum = Vector256<uint>.Zero;
            var vSumBefore = Vector256<uint>.Zero;
            var vWeighted = Vector256<uint>.Zero;
            var end = (nuint)processed;
            for (nuint i = 0; i < end; i += 32)
            {
                var v = Vector256.LoadUnsafe(ref ptr, i);
                vSumBefore += vSum;
                vSum += Avx2.SumAbsoluteDifferences(v, zero).AsUInt32();
                if (AvxVnni.IsSupported)
                {
                    vWeighted = AvxVnni.MultiplyWideningAndAdd(vWeighted.AsInt32(), v, weights).AsUInt32();
                }
                else
                {
                    vWeighted += Avx2.MultiplyAddAdjacent(Avx2.MultiplyAddAdjacent(v, weights), ones).AsUInt32();
                }
            }
            var total = (ulong)sumOfSums + (ulong)sum * (uint)processed + ((ulong)Vector256.Sum(vSumBefore) << 5) + Vector256.Sum(vWeighted);
            sum = (sum + Vector256.Sum(vSum)) % Prime;
            sumOfSums = (uint)(total % Prime);
            bytes = bytes[processed..];
        }
        return bytes.IsEmpty ? (sumOfSums << 16 | sum) : AppendScalar(sumOfSums << 16 | sum, bytes);
    }

    internal static uint AppendAvx512(uint checksum, ReadOnlySpan<byte> bytes)
    {
        var (sum, sumOfSums) = (checksum & 0xFFFF, checksum >> 16);
        var zero = Vector512<byte>.Zero;
        var ones = Vector512<short>.One;
        // Max adjacent pair product: 255 * (64 + 63) = 32,385 <= short.MaxValue (32,767), so vpmaddubsw never saturates.
        var weights = Vector512.Create(
            (sbyte)64, 63, 62, 61, 60, 59, 58, 57, 56, 55, 54, 53, 52, 51, 50, 49,
            48, 47, 46, 45, 44, 43, 42, 41, 40, 39, 38, 37, 36, 35, 34, 33,
            32, 31, 30, 29, 28, 27, 26, 25, 24, 23, 22, 21, 20, 19, 18, 17,
            16, 15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1);

        while (bytes.Length >= 64)
        {
            var blockLength = Math.Min(bytes.Length, BlockLength64);
            var vectorCount = blockLength / 64;
            var processed = vectorCount * 64;
            ref var ptr = ref MemoryMarshal.GetReference(bytes);
            var vSum = Vector512<uint>.Zero;
            var vSumBefore = Vector512<uint>.Zero;
            var vWeighted = Vector512<uint>.Zero;
            var end = (nuint)processed;
            for (nuint i = 0; i < end; i += 64)
            {
                var v = Vector512.LoadUnsafe(ref ptr, i);
                vSumBefore += vSum;
                vSum += Avx512BW.SumAbsoluteDifferences(v, zero).AsUInt32();
                vWeighted += Avx512BW.MultiplyAddAdjacent(Avx512BW.MultiplyAddAdjacent(v, weights), ones).AsUInt32();
            }
            var total = (ulong)sumOfSums + (ulong)sum * (uint)processed + ((ulong)Vector512.Sum(vSumBefore) << 6) + Vector512.Sum(vWeighted);
            sum = (sum + Vector512.Sum(vSum)) % Prime;
            sumOfSums = (uint)(total % Prime);
            bytes = bytes[processed..];
        }
        return bytes.IsEmpty ? (sumOfSums << 16 | sum) : AppendScalar(sumOfSums << 16 | sum, bytes);
    }

    internal static uint AppendArm64DotProd(uint checksum, ReadOnlySpan<byte> bytes)
    {
        var (sum, sumOfSums) = (checksum & 0xFFFF, checksum >> 16);
        var ones = Vector128<byte>.One;
        var w0 = Vector128.Create((byte)64, 63, 62, 61, 60, 59, 58, 57, 56, 55, 54, 53, 52, 51, 50, 49);
        var w1 = Vector128.Create((byte)48, 47, 46, 45, 44, 43, 42, 41, 40, 39, 38, 37, 36, 35, 34, 33);
        var w2 = Vector128.Create((byte)32, 31, 30, 29, 28, 27, 26, 25, 24, 23, 22, 21, 20, 19, 18, 17);
        var w3 = Vector128.Create((byte)16, 15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1);

        while (bytes.Length >= 64)
        {
            var blockLength = Math.Min(bytes.Length, BlockLength64);
            var chunkCount = blockLength / 64;
            var processed = chunkCount * 64;
            ref var ptr = ref MemoryMarshal.GetReference(bytes);
            var (vSum0, vSum1, vSum2, vSum3) = (Vector128<uint>.Zero, Vector128<uint>.Zero, Vector128<uint>.Zero, Vector128<uint>.Zero);
            var (vSumBefore0, vSumBefore1) = (Vector128<uint>.Zero, Vector128<uint>.Zero);
            var (vWeighted0, vWeighted1, vWeighted2, vWeighted3) = (Vector128<uint>.Zero, Vector128<uint>.Zero, Vector128<uint>.Zero, Vector128<uint>.Zero);
            var end = (nuint)processed;
            for (nuint i = 0; i < end; i += 64)
            {
                var v0 = Vector128.LoadUnsafe(ref ptr, i);
                var v1 = Vector128.LoadUnsafe(ref ptr, i + 16);
                var v2 = Vector128.LoadUnsafe(ref ptr, i + 32);
                var v3 = Vector128.LoadUnsafe(ref ptr, i + 48);
                vSumBefore0 += vSum0 + vSum1;
                vSumBefore1 += vSum2 + vSum3;
                vSum0 = Dp.DotProduct(vSum0, v0, ones);
                vSum1 = Dp.DotProduct(vSum1, v1, ones);
                vSum2 = Dp.DotProduct(vSum2, v2, ones);
                vSum3 = Dp.DotProduct(vSum3, v3, ones);
                vWeighted0 = Dp.DotProduct(vWeighted0, v0, w0);
                vWeighted1 = Dp.DotProduct(vWeighted1, v1, w1);
                vWeighted2 = Dp.DotProduct(vWeighted2, v2, w2);
                vWeighted3 = Dp.DotProduct(vWeighted3, v3, w3);
            }
            var vSum = (vSum0 + vSum1) + (vSum2 + vSum3);
            var vSumBefore = vSumBefore0 + vSumBefore1;
            var vWeighted = (vWeighted0 + vWeighted1) + (vWeighted2 + vWeighted3);
            var total = (ulong)sumOfSums + (ulong)sum * (uint)processed + ((ulong)Vector128.Sum(vSumBefore) << 6) + Vector128.Sum(vWeighted);
            sum = (sum + Vector128.Sum(vSum)) % Prime;
            sumOfSums = (uint)(total % Prime);
            bytes = bytes[processed..];
        }
        return bytes.IsEmpty ? (sumOfSums << 16 | sum) : AppendScalar(sumOfSums << 16 | sum, bytes);
    }
}
