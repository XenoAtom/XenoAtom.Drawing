// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using ArmAes = System.Runtime.Intrinsics.Arm.Aes;
using ArmCrc32 = System.Runtime.Intrinsics.Arm.Crc32;

namespace XenoAtom.Drawing.Helpers;

/// <summary>The checksum of PNG and zip files: CRC-32 with the polynomial of ISO 3309.</summary>
internal static class Crc32
{
    // The fewest bytes for the vectors of x64.
    internal const int MinVectorLength = 4 * 16;
    internal const int MinVector256Length = 4 * 32;
    internal const int MinVector512Length = 4 * 64;

    // The table at 0 is for one byte. The others are for a byte with 1 to 7 more bytes after it.
    private static readonly uint[] s_tables = CreateTables();

    /// <summary>Computes the checksum of bytes.</summary>
    public static uint Compute(ReadOnlySpan<byte> bytes) => Append(0, bytes);

    /// <summary>Continues a checksum with more bytes.</summary>
    /// <param name="crc">The checksum until now, 0 at the start.</param>
    /// <param name="bytes">The next bytes.</param>
    public static uint Append(uint crc, ReadOnlySpan<byte> bytes)
        // The hardware paths read native words with the first byte in the least significant bits.
        => !BitConverter.IsLittleEndian ? AppendTables(crc, bytes)
            : ArmCrc32.Arm64.IsSupported ? AppendArm64(crc, bytes)
            : Avx512F.IsSupported && Pclmulqdq.V512.IsSupported && bytes.Length >= MinVector512Length ? AppendX64V512(crc, bytes)
            : Avx2.IsSupported && Pclmulqdq.V256.IsSupported && bytes.Length >= MinVector256Length ? AppendX64V256(crc, bytes)
            : Pclmulqdq.IsSupported && bytes.Length >= MinVectorLength ? AppendX64(crc, bytes)
            : AppendTables(crc, bytes);

    internal static uint AppendArm64(uint crc, ReadOnlySpan<byte> bytes)
    {
        crc = ~crc;
        if (ArmAes.IsSupported && bytes.Length >= 3 * 256)
        {
            // Three independent crc32x streams break the serial 3-cycle dependency chain, combined with PMULL + crc32x.
            crc = AppendArm64Parallel(crc, ref bytes, chunkBytes: 1024, k1: 0xBBF2F6D6u, k2: 0x7B4AA8B7u);
            crc = AppendArm64Parallel(crc, ref bytes, chunkBytes: 256, k1: 0xE95C1271u, k2: 0x0C30F51Du);
        }
        var words = MemoryMarshal.Cast<byte, ulong>(bytes);
        foreach (var word in words)
        {
            crc = ArmCrc32.Arm64.ComputeCrc32(crc, word);
        }
        foreach (var value in bytes[(words.Length * 8)..])
        {
            crc = ArmCrc32.ComputeCrc32(crc, value);
        }
        return ~crc;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint AppendArm64Parallel(uint crc, ref ReadOnlySpan<byte> bytes, int chunkBytes, uint k1, uint k2)
    {
        var blockBytes = chunkBytes * 3;
        var wordCount = (nuint)(chunkBytes / 8);
        var vk1 = Vector64.CreateScalar((ulong)k1);
        var vk2 = Vector64.CreateScalar((ulong)k2);
        while (bytes.Length >= blockBytes)
        {
            ref var p0 = ref Unsafe.As<byte, ulong>(ref MemoryMarshal.GetReference(bytes));
            ref var p1 = ref Unsafe.Add(ref p0, wordCount);
            ref var p2 = ref Unsafe.Add(ref p1, wordCount);
            var (c0, c1, c2) = (crc, 0u, 0u);
            for (nuint i = 0; i < wordCount; i++)
            {
                c0 = ArmCrc32.Arm64.ComputeCrc32(c0, Unsafe.Add(ref p0, i));
                c1 = ArmCrc32.Arm64.ComputeCrc32(c1, Unsafe.Add(ref p1, i));
                c2 = ArmCrc32.Arm64.ComputeCrc32(c2, Unsafe.Add(ref p2, i));
            }
            var m0 = ArmAes.PolynomialMultiplyWideningLower(Vector64.CreateScalar((ulong)c0), vk2).ToScalar();
            var m1 = ArmAes.PolynomialMultiplyWideningLower(Vector64.CreateScalar((ulong)c1), vk1).ToScalar();
            crc = ArmCrc32.Arm64.ComputeCrc32(0, m0) ^ ArmCrc32.Arm64.ComputeCrc32(0, m1) ^ c2;
            bytes = bytes[blockBytes..];
        }
        return crc;
    }

    /// <summary>Folds four 512-bit vectors (256 bytes) per iteration using VPCLMULQDQ, then reduces to 128 bits.</summary>
    internal static uint AppendX64V512(uint crc, ReadOnlySpan<byte> bytes)
    {
        var vectors = MemoryMarshal.Cast<byte, Vector512<ulong>>(bytes);
        var rest = bytes[(vectors.Length * 64)..];
        var (v0, v1, v2, v3) = (vectors[0] ^ Vector512.CreateScalar((ulong)~crc), vectors[1], vectors[2], vectors[3]);
        vectors = vectors[4..];
        var fourVectorsLater = Vector512.Create(0x1_1542_778Aul, 0x1_322D_1430ul, 0x1_1542_778Aul, 0x1_322D_1430ul, 0x1_1542_778Aul, 0x1_322D_1430ul, 0x1_1542_778Aul, 0x1_322D_1430ul);
        while (vectors.Length >= 4)
        {
            v0 = Fold512(v0, fourVectorsLater) ^ vectors[0];
            v1 = Fold512(v1, fourVectorsLater) ^ vectors[1];
            v2 = Fold512(v2, fourVectorsLater) ^ vectors[2];
            v3 = Fold512(v3, fourVectorsLater) ^ vectors[3];
            vectors = vectors[4..];
        }

        var oneVectorLater = Vector512.Create(0x1_5444_2BD4ul, 0x1_C6E4_1596ul, 0x1_5444_2BD4ul, 0x1_C6E4_1596ul, 0x1_5444_2BD4ul, 0x1_C6E4_1596ul, 0x1_5444_2BD4ul, 0x1_C6E4_1596ul);
        v3 ^= Fold512(v2 ^ Fold512(v1 ^ Fold512(v0, oneVectorLater), oneVectorLater), oneVectorLater);
        foreach (var vector in vectors)
        {
            v3 = Fold512(v3, oneVectorLater) ^ vector;
        }

        var oneVec128 = Vector128.Create(0x1_7519_97D0ul, 0x0_CCAA_009Eul);
        var lower256 = v3.GetLower();
        var upper256 = v3.GetUpper();
        var acc = upper256.GetUpper() ^ Fold128(upper256.GetLower() ^ Fold128(lower256.GetUpper() ^ Fold128(lower256.GetLower(), oneVec128), oneVec128), oneVec128);
        return FinishX64(acc, rest);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector512<ulong> Fold512(Vector512<ulong> value, Vector512<ulong> factors)
            => Pclmulqdq.V512.CarrylessMultiply(value, factors, 0x00) ^ Pclmulqdq.V512.CarrylessMultiply(value, factors, 0x11);
    }

    /// <summary>Folds four 256-bit vectors (128 bytes) per iteration using VPCLMULQDQ, then reduces to 128 bits.</summary>
    internal static uint AppendX64V256(uint crc, ReadOnlySpan<byte> bytes)
    {
        // .NET 11 NativeAOT with AVX-512 but no 512-bit VPCLMULQDQ can assign a multiply to
        // ymm16 and encode it as ymm0. Use the 128-bit fold until the compiler handles that combination.
        if (Avx512F.IsSupported && !Pclmulqdq.V512.IsSupported)
        {
            return AppendX64(crc, bytes);
        }

        var vectors = MemoryMarshal.Cast<byte, Vector256<ulong>>(bytes);
        var rest = bytes[(vectors.Length * 32)..];
        var (v0, v1, v2, v3) = (vectors[0] ^ Vector256.CreateScalar((ulong)~crc), vectors[1], vectors[2], vectors[3]);
        vectors = vectors[4..];
        var fourVectorsLater = Vector256.Create(0x1_E88E_F372ul, 0x1_4A7F_E880ul, 0x1_E88E_F372ul, 0x1_4A7F_E880ul);
        while (vectors.Length >= 4)
        {
            v0 = Fold256(v0, fourVectorsLater) ^ vectors[0];
            v1 = Fold256(v1, fourVectorsLater) ^ vectors[1];
            v2 = Fold256(v2, fourVectorsLater) ^ vectors[2];
            v3 = Fold256(v3, fourVectorsLater) ^ vectors[3];
            vectors = vectors[4..];
        }

        var oneVectorLater = Vector256.Create(0x0_F1DA_05AAul, 0x1_5A54_6366ul, 0x0_F1DA_05AAul, 0x1_5A54_6366ul);
        v3 ^= Fold256(v2 ^ Fold256(v1 ^ Fold256(v0, oneVectorLater), oneVectorLater), oneVectorLater);
        foreach (var vector in vectors)
        {
            v3 = Fold256(v3, oneVectorLater) ^ vector;
        }

        var oneVec128 = Vector128.Create(0x1_7519_97D0ul, 0x0_CCAA_009Eul);
        var acc = v3.GetUpper() ^ Fold128(v3.GetLower(), oneVec128);
        return FinishX64(acc, rest);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector256<ulong> Fold256(Vector256<ulong> value, Vector256<ulong> factors)
            => Pclmulqdq.V256.CarrylessMultiply(value, factors, 0x00) ^ Pclmulqdq.V256.CarrylessMultiply(value, factors, 0x11);
    }

    /// <summary>
    /// Folds vectors, as in "Fast CRC Computation for Generic Polynomials Using PCLMULQDQ Instruction" by Gopal and others: the bits are the factors of
    /// a polynomial, and the checksum is its remainder. Half of a vector has the same remainder as its product with a number of 33 bits, some
    /// vectors later. So each vector can be added to a later one, until only one is left.
    /// </summary>
    /// <param name="crc">The checksum until now.</param>
    /// <param name="bytes">At least <see cref="MinVectorLength"/> bytes.</param>
    internal static uint AppendX64(uint crc, ReadOnlySpan<byte> bytes)
    {
        var vectors = MemoryMarshal.Cast<byte, Vector128<ulong>>(bytes);
        var rest = bytes[(vectors.Length * 16)..];
        var (v0, v1, v2, v3) = (vectors[0] ^ Vector128.CreateScalar((ulong)~crc), vectors[1], vectors[2], vectors[3]);
        vectors = vectors[4..];
        var fourVectorsLater = Vector128.Create(0x1_5444_2BD4ul, 0x1_C6E4_1596ul);
        while (vectors.Length >= 4)
        {
            v0 = Fold128(v0, fourVectorsLater) ^ vectors[0];
            v1 = Fold128(v1, fourVectorsLater) ^ vectors[1];
            v2 = Fold128(v2, fourVectorsLater) ^ vectors[2];
            v3 = Fold128(v3, fourVectorsLater) ^ vectors[3];
            vectors = vectors[4..];
        }

        var oneVectorLater = Vector128.Create(0x1_7519_97D0ul, 0x0_CCAA_009Eul);
        v3 ^= Fold128(v2 ^ Fold128(v1 ^ Fold128(v0, oneVectorLater), oneVectorLater), oneVectorLater);
        foreach (var vector in vectors)
        {
            v3 = Fold128(v3, oneVectorLater) ^ vector;
        }
        return FinishX64(v3, rest);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint FinishX64(Vector128<ulong> acc, ReadOnlySpan<byte> rest)
    {
        var oneVectorLater = Vector128.Create(0x1_7519_97D0ul, 0x0_CCAA_009Eul);
        var tailVectors = MemoryMarshal.Cast<byte, Vector128<ulong>>(rest);
        foreach (var vector in tailVectors)
        {
            acc = Fold128(acc, oneVectorLater) ^ vector;
        }
        rest = rest[(tailVectors.Length * 16)..];

        // The old checksum is in the vector already. This is a copy, because a variable with an address does not stay in a register.
        var last = acc;
        return AppendTables(AppendTables(uint.MaxValue, MemoryMarshal.AsBytes(new ReadOnlySpan<Vector128<ulong>>(in last))), rest);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ulong> Fold128(Vector128<ulong> value, Vector128<ulong> factors)
        => Pclmulqdq.CarrylessMultiply(value, factors, 0x00) ^ Pclmulqdq.CarrylessMultiply(value, factors, 0x11);

    internal static uint AppendTables(uint crc, ReadOnlySpan<byte> bytes)
    {
        crc = ~crc;
        var tables = s_tables.AsSpan(0, 8 * 256);
        while (bytes.Length >= 8)
        {
            var low = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes) ^ crc;
            var high = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
            crc = tables[7 * 256 + (int)(low & 0xFF)] ^ tables[6 * 256 + (int)(low >> 8 & 0xFF)]
                ^ tables[5 * 256 + (int)(low >> 16 & 0xFF)] ^ tables[4 * 256 + (int)(low >> 24)]
                ^ tables[3 * 256 + (int)(high & 0xFF)] ^ tables[2 * 256 + (int)(high >> 8 & 0xFF)]
                ^ tables[256 + (int)(high >> 16 & 0xFF)] ^ tables[(int)(high >> 24)];
            bytes = bytes[8..];
        }
        foreach (var value in bytes)
        {
            crc = tables[(int)((crc ^ value) & 0xFF)] ^ crc >> 8;
        }
        return ~crc;
    }

    private static uint[] CreateTables()
    {
        var tables = new uint[8 * 256];
        for (var i = 0u; i < 256; i++)
        {
            var crc = i;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320 ^ crc >> 1 : crc >> 1;
            }
            tables[i] = crc;
        }
        for (var i = 256; i < tables.Length; i++)
        {
            var crc = tables[i - 256];
            tables[i] = tables[(int)(crc & 0xFF)] ^ crc >> 8;
        }
        return tables;
    }
}
