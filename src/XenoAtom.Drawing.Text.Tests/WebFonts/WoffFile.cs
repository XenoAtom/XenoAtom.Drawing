using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace XenoAtom.Drawing.Text.Tests.WebFonts;

/// <summary>Writes files in the format WOFF, and changes them.</summary>
internal static class WoffFile
{
    private const int HeaderLength = 44, EntryLength = 20;

    /// <summary>Packs a font.</summary>
    /// <param name="tables">Its tables.</param>
    /// <param name="blocks">What follows them: something for people and something of the maker, if they are not empty.</param>
    public static byte[] Create(IReadOnlyDictionary<string, byte[]> tables, params ReadOnlySpan<byte[]> blocks)
    {
        List<byte> file = [.. new byte[HeaderLength + EntryLength * tables.Count]];
        var header = new byte[file.Count];
        var unpackedLength = 12 + 16 * tables.Count;
        "wOFF"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(12), (ushort)tables.Count);
        var entry = HeaderLength;
        foreach (var (tag, table) in tables)
        {
            var packed = Compress(table);
            if (packed.Length >= table.Length)
            {
                packed = table; // As it is
            }
            Encoding.Latin1.GetBytes(tag, header.AsSpan(entry));
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(entry + 4), file.Count);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(entry + 8), packed.Length);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(entry + 12), table.Length);
            entry += EntryLength;
            unpackedLength += table.Length + 3 & ~3;
            Add(packed);
        }
        for (var i = 0; i < blocks.Length; i++)
        {
            if (blocks[i].Length > 0)
            {
                BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(24 + 12 * i), file.Count);
                BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(28 + 12 * i), blocks[i].Length);
                Add(blocks[i]);
            }
        }
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(8), file.Count);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(16), unpackedLength);
        byte[] result = [.. file];
        header.CopyTo(result, 0);
        return result;

        void Add(byte[] data)
        {
            file.AddRange(data);
            file.AddRange(new byte[-file.Count & 3]);
        }
    }

    /// <summary>Compresses a table as a file has it.</summary>
    public static byte[] Compress(byte[] table)
    {
        using var packed = new MemoryStream();
        using (var stream = new ZLibStream(packed, CompressionLevel.Optimal))
        {
            stream.Write(table);
        }
        return packed.ToArray();
    }

    /// <summary>Gets where the entry of a table begins: its tag, its place, and its length in the file and in the font.</summary>
    public static int GetEntry(byte[] file, int table) => HeaderLength + EntryLength * table;

    /// <summary>Adds to one of the numbers of a file.</summary>
    public static void Add(byte[] file, int place, int value)
        => BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(place), BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(place)) + value);

    /// <summary>Puts zeros into a file and moves everything behind them, so that all places in the file are right.</summary>
    public static byte[] Insert(byte[] file, int place, int count)
    {
        byte[] result = [.. file[..place], .. new byte[count], .. file[place..]];
        Add(result, 8, count);
        int[] places = [24, 36, .. Enumerable.Range(0, BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(12))).Select(i => GetEntry(file, i) + 4)];
        foreach (var number in places)
        {
            if (BinaryPrimitives.ReadInt32BigEndian(result.AsSpan(number)) >= place)
            {
                Add(result, number, count);
            }
        }
        return result;
    }
}
