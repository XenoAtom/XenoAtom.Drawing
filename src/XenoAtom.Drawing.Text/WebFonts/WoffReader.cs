// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.IO.Compression;

namespace XenoAtom.Drawing.Text.WebFonts;

/// <summary>Unpacks files of the format <see href="https://www.w3.org/TR/WOFF/">WOFF</see>. It has each table by itself, most of them compressed.</summary>
internal static class WoffReader
{
    /// <summary>The compression cannot make data shorter than this part of it.</summary>
    private const long MaxRatio = 1032;

    /// <inheritdoc cref="WebFont.Unpack"/>
    public static byte[] Unpack(ReadOnlySpan<byte> data, int limit)
    {
        var reader = new FontDataReader(data);
        reader.Read(4);
        var version = reader.ReadUInt32();
        var length = reader.ReadUInt32();
        var count = reader.ReadUInt16();
        var reserved = reader.ReadUInt16();
        var unpackedLength = reader.ReadUInt32();
        reader.Read(4); // The version of the font for people
        var blocks = reader.Read(20);
        if (length != data.Length || reserved != 0)
        {
            throw new InvalidDataException("The header of the font is damaged.");
        }

        // For each table: where it is, and how many bytes it has in the file.
        var entries = new FontDataReader(reader.Read(20u * count));
        var tables = new FontTable[count];
        var parts = new (uint Start, uint Length)[count];
        var expectedLength = 12 + 16L * count;
        for (var i = 0; i < count; i++)
        {
            tables[i].Tag = entries.ReadUInt32();
            parts[i] = (entries.ReadUInt32(), entries.ReadUInt32());
            var tableLength = entries.ReadUInt32();
            entries.Read(4); // A sum of the table. It is computed again.
            if (tableLength < parts[i].Length || tableLength > parts[i].Length * MaxRatio || tableLength > int.MaxValue)
            {
                throw new InvalidDataException("The font has a table with a wrong length.");
            }
            tables[i].Length = (int)tableLength;
            expectedLength += FontFileWriter.Align(tableLength);
        }
        if (unpackedLength != expectedLength)
        {
            throw new InvalidDataException("The header of the font has a wrong length.");
        }
        CheckPlaces(parts, 44 + 20L * count, blocks, data.Length);

        // No length was believed until here that the bytes in the file do not allow. Now there is memory for all of them.
        var numbers = new int[count];
        for (var i = 0; i < count; i++)
        {
            numbers[i] = i;
        }
        var writer = new FontFileWriter([FontContent.Create(version, numbers, tables)], tables, isCollection: false, limit);
        using var decoder = new ZLibDecoder();
        for (var i = 0; i < count; i++)
        {
            var packed = data.Slice((int)parts[i].Start, (int)parts[i].Length);
            var table = writer.GetTable(i);
            if (packed.Length == table.Length)
            {
                packed.CopyTo(table);
                continue;
            }

            decoder.Reset();
            if (decoder.Decompress(packed, table, out _, out var written) != OperationStatus.Done || written != table.Length)
            {
                throw new InvalidDataException("The font has a table that cannot be decompressed.");
            }
        }
        return writer.Finish();
    }

    // The tables follow each other in any order, without a gap.
    private static void CheckPlaces(ReadOnlySpan<(uint Start, uint Length)> parts, long end, ReadOnlySpan<byte> blocks, int length)
    {
        var sorted = parts.ToArray();
        Array.Sort(sorted);
        foreach (var part in sorted)
        {
            if (part.Start != FontFileWriter.Align(end))
            {
                throw new InvalidDataException("The tables of the font do not follow each other.");
            }
            end = (long)part.Start + part.Length;
        }
        WebFont.CheckEnd(end, blocks, length);
    }
}
