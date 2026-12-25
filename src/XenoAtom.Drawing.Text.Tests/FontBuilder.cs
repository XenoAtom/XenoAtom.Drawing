using System.Buffers.Binary;
using System.Text;

namespace XenoAtom.Drawing.Text.Tests;

/// <summary>Makes fonts that the folder of the test fonts does not have, from the ones it has.</summary>
internal static class FontBuilder
{
    /// <summary>Puts fonts together in one file, as a <c>.ttc</c> has them.</summary>
    public static byte[] CreateCollection(params ReadOnlySpan<byte[]> fonts)
    {
        var headerSize = 12 + 4 * fonts.Length;
        var collection = new byte[headerSize + fonts.ToArray().Sum(font => Align(font.Length))];
        "ttcf"u8.CopyTo(collection);
        BinaryPrimitives.WriteUInt32BigEndian(collection.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteInt32BigEndian(collection.AsSpan(8), fonts.Length);

        var offset = headerSize;
        for (var i = 0; i < fonts.Length; i++)
        {
            BinaryPrimitives.WriteInt32BigEndian(collection.AsSpan(12 + 4 * i), offset);
            var font = collection.AsSpan(offset, fonts[i].Length);
            fonts[i].CopyTo(font);
            for (var table = 0; table < GetTableCount(font); table++)
            {
                // The offsets of the tables start at the beginning of the file.
                var tableOffset = font[(12 + 16 * table + 8)..];
                BinaryPrimitives.WriteInt32BigEndian(tableOffset, BinaryPrimitives.ReadInt32BigEndian(tableOffset) + offset);
            }
            offset += Align(font.Length);
        }
        return collection;
    }

    /// <summary>Adds a table to a font, or replaces the one that it has.</summary>
    public static byte[] WithTable(byte[] font, string tag, byte[] data)
    {
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        for (var i = 0; i < GetTableCount(font); i++)
        {
            var record = font.AsSpan(12 + 16 * i, 16);
            var start = BinaryPrimitives.ReadInt32BigEndian(record[8..]);
            var length = BinaryPrimitives.ReadInt32BigEndian(record[12..]);
            tables[Encoding.Latin1.GetString(record[..4])] = font[start..(start + length)];
        }
        tables[tag] = data;

        var result = new byte[12 + 16 * tables.Count + tables.Values.Sum(table => Align(table.Length))];
        font.AsSpan(0, 12).CopyTo(result);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(4), (ushort)tables.Count);
        var place = 12;
        var offset = 12 + 16 * tables.Count;
        foreach (var (name, table) in tables)
        {
            Encoding.Latin1.GetBytes(name, result.AsSpan(place));
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(place + 8), offset);
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(place + 12), table.Length);
            table.CopyTo(result, offset);
            place += 16;
            offset += Align(table.Length);
        }
        return result;
    }

    /// <summary>Creates a table <c>trak</c>: more space between the letters at small sizes, as fonts of Apple have it.</summary>
    /// <param name="units">The space in units of the font at the size 10. It goes down to 0 at the size 20.</param>
    public static byte[] CreateTracking(short units)
    {
        var data = new byte[48];
        var span = data.AsSpan();
        BinaryPrimitives.WriteUInt32BigEndian(span, 0x00010000); // Version
        BinaryPrimitives.WriteUInt16BigEndian(span[6..], 12); // The offset of the horizontal data. There is no vertical one.
        BinaryPrimitives.WriteUInt16BigEndian(span[12..], 1); // The number of tracks
        BinaryPrimitives.WriteUInt16BigEndian(span[14..], 2); // The number of sizes
        BinaryPrimitives.WriteUInt32BigEndian(span[16..], 28); // The offset of the sizes
        BinaryPrimitives.WriteUInt32BigEndian(span[20..], 0); // The track 0 is the normal one.
        BinaryPrimitives.WriteUInt16BigEndian(span[24..], 256); // Its name
        BinaryPrimitives.WriteUInt16BigEndian(span[26..], 36); // The offset of its values
        BinaryPrimitives.WriteUInt32BigEndian(span[28..], 10 << 16);
        BinaryPrimitives.WriteUInt32BigEndian(span[32..], 20 << 16);
        BinaryPrimitives.WriteInt16BigEndian(span[36..], units);
        BinaryPrimitives.WriteInt16BigEndian(span[38..], 0);
        return data;
    }

    private static int GetTableCount(ReadOnlySpan<byte> font) => BinaryPrimitives.ReadUInt16BigEndian(font[4..]);

    private static int Align(int length) => length + 3 & ~3;
}
