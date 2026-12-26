// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using ArmCrc32 = System.Runtime.Intrinsics.Arm.Crc32;

namespace XenoAtom.Drawing.Helpers;

/// <summary>The checksum of PNG and zip files: CRC-32 with the polynomial of ISO 3309.</summary>
internal static class Crc32
{
    // The fewest bytes for the vectors of x64.
    internal const int MinVectorLength = 4 * 16;

    // The table at 0 is for one byte. The others are for a byte with 1 to 7 more bytes after it.
    private static readonly uint[] s_tables = CreateTables();

    /// <summary>Computes the checksum of bytes.</summary>
    public static uint Compute(ReadOnlySpan<byte> bytes) => Append(0, bytes);

    /// <summary>Continues a checksum with more bytes.</summary>
    /// <param name="crc">The checksum until now, 0 at the start.</param>
    /// <param name="bytes">The next bytes.</param>
    public static uint Append(uint crc, ReadOnlySpan<byte> bytes)
        => ArmCrc32.Arm64.IsSupported ? AppendArm64(crc, bytes)
            : Pclmulqdq.IsSupported && bytes.Length >= MinVectorLength ? AppendX64(crc, bytes)
            : AppendTables(crc, bytes);

    internal static uint AppendArm64(uint crc, ReadOnlySpan<byte> bytes)
    {
        crc = ~crc;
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
        var fourVectorsLater = Vector128.Create(0x1_5444_2BD4ul, 0x1_C6E4_1596);
        while (vectors.Length >= 4)
        {
            v0 = Fold(v0, fourVectorsLater) ^ vectors[0];
            v1 = Fold(v1, fourVectorsLater) ^ vectors[1];
            v2 = Fold(v2, fourVectorsLater) ^ vectors[2];
            v3 = Fold(v3, fourVectorsLater) ^ vectors[3];
            vectors = vectors[4..];
        }

        var oneVectorLater = Vector128.Create(0x1_7519_97D0ul, 0x0_CCAA_009E);
        v3 ^= Fold(v2 ^ Fold(v1 ^ Fold(v0, oneVectorLater), oneVectorLater), oneVectorLater);
        foreach (var vector in vectors)
        {
            v3 = Fold(v3, oneVectorLater) ^ vector;
        }

        // The old checksum is in the vector already. This is a copy, because a variable with an address does not stay in a register.
        var last = v3;
        return AppendTables(AppendTables(uint.MaxValue, MemoryMarshal.AsBytes(new ReadOnlySpan<Vector128<ulong>>(in last))), rest);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<ulong> Fold(Vector128<ulong> value, Vector128<ulong> factors)
            => Pclmulqdq.CarrylessMultiply(value, factors, 0x00) ^ Pclmulqdq.CarrylessMultiply(value, factors, 0x11);
    }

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
