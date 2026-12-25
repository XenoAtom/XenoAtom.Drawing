// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;
using ArmCrc32 = System.Runtime.Intrinsics.Arm.Crc32;

namespace XenoAtom.Drawing.Helpers;

/// <summary>The checksum of PNG and zip files: CRC-32 with the polynomial of ISO 3309.</summary>
internal static class Crc32
{
    // The table at 0 is for one byte. The others are for a byte with 1 to 7 more bytes after it.
    private static readonly uint[] s_tables = CreateTables();

    /// <summary>Computes the checksum of bytes.</summary>
    public static uint Compute(ReadOnlySpan<byte> bytes) => Append(0, bytes);

    /// <summary>Continues a checksum with more bytes.</summary>
    /// <param name="crc">The checksum until now, 0 at the start.</param>
    /// <param name="bytes">The next bytes.</param>
    public static uint Append(uint crc, ReadOnlySpan<byte> bytes) => ArmCrc32.Arm64.IsSupported ? AppendArm64(crc, bytes) : AppendTables(crc, bytes);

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
