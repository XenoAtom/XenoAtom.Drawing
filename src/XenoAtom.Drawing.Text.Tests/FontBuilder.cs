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
        var tables = ReadTables(font);
        tables[tag] = data;
        return Create(font, tables);
    }

    /// <summary>Removes tables of a font.</summary>
    public static byte[] WithoutTables(byte[] font, params ReadOnlySpan<string> tags)
    {
        var tables = ReadTables(font);
        foreach (var tag in tags)
        {
            tables.Remove(tag);
        }
        return Create(font, tables);
    }

    /// <summary>Gives a font a family and a style. A variable font loses its axes.</summary>
    /// <param name="font">The font.</param>
    /// <param name="family">The name of the family.</param>
    /// <param name="weight">The weight, from 1 to 1000.</param>
    /// <param name="widthClass">The width, from 1 for 50 % over 5 for 100 % to 9 for 200 %.</param>
    /// <param name="slant">Whether the letters say that they lean. They do not change.</param>
    public static byte[] WithStyle(byte[] font, string family, int weight = 400, int widthClass = 5, FontSlant slant = FontSlant.Upright)
    {
        var tables = ReadTables(font);
        foreach (var tag in (ReadOnlySpan<string>)["fvar", "avar", "gvar", "cvar", "HVAR", "MVAR", "STAT"])
        {
            tables.Remove(tag);
        }

        var metrics = tables["OS/2"].AsSpan();
        BinaryPrimitives.WriteUInt16BigEndian(metrics[4..], (ushort)weight);
        BinaryPrimitives.WriteUInt16BigEndian(metrics[6..], (ushort)widthClass);
        BinaryPrimitives.WriteUInt16BigEndian(metrics[62..], (ushort)(slant == FontSlant.Italic ? 1 : 0));
        BinaryPrimitives.WriteUInt16BigEndian(tables["head"].AsSpan(44), (ushort)(slant == FontSlant.Italic ? 2 : 0));
        BinaryPrimitives.WriteInt32BigEndian(tables["post"].AsSpan(4), slant == FontSlant.Upright ? 0 : -12 << 16);
        tables["name"] = CreateNames((1, English, family), (6, English, $"{family.Replace(" ", "")}-{weight}"));
        return Create(font, tables);
    }

    /// <summary>The number that Windows gives to a language.</summary>
    public const int English = 0x409;

    /// <inheritdoc cref="English"/>
    public const int Japanese = 0x411;

    /// <summary>Creates a table <c>name</c>.</summary>
    /// <param name="names">The number of each name, its language and its text.</param>
    public static byte[] CreateNames(params ReadOnlySpan<(int Id, int Language, string Text)> names)
    {
        var sorted = names.ToArray().OrderBy(name => name.Language).ThenBy(name => name.Id).ToArray();
        var textStart = 6 + 12 * sorted.Length;
        var data = new byte[textStart + sorted.Sum(name => 2 * name.Text.Length)];
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(2), (ushort)sorted.Length);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(4), (ushort)textStart);
        var offset = 0;
        for (var i = 0; i < sorted.Length; i++)
        {
            var record = data.AsSpan(6 + 12 * i);
            var length = Encoding.BigEndianUnicode.GetBytes(sorted[i].Text, data.AsSpan(textStart + offset));
            BinaryPrimitives.WriteUInt16BigEndian(record, 3); // Windows
            BinaryPrimitives.WriteUInt16BigEndian(record[2..], 1); // UTF-16
            BinaryPrimitives.WriteUInt16BigEndian(record[4..], (ushort)sorted[i].Language);
            BinaryPrimitives.WriteUInt16BigEndian(record[6..], (ushort)sorted[i].Id);
            BinaryPrimitives.WriteUInt16BigEndian(record[8..], (ushort)length);
            BinaryPrimitives.WriteUInt16BigEndian(record[10..], (ushort)offset);
            offset += length;
        }
        return data;
    }

    /// <summary>Creates a table <c>fvar</c>. Without a table <c>gvar</c>, the axes do not change the glyphs.</summary>
    public static byte[] CreateAxes(params ReadOnlySpan<(string Tag, int Minimum, int Default, int Maximum)> axes)
    {
        var data = new byte[16 + 20 * axes.Length];
        var span = data.AsSpan();
        BinaryPrimitives.WriteUInt32BigEndian(span, 0x00010000); // Version
        BinaryPrimitives.WriteUInt16BigEndian(span[4..], 16); // The offset of the axes
        BinaryPrimitives.WriteUInt16BigEndian(span[6..], 2);
        BinaryPrimitives.WriteUInt16BigEndian(span[8..], (ushort)axes.Length);
        BinaryPrimitives.WriteUInt16BigEndian(span[10..], 20); // The size of an axis
        BinaryPrimitives.WriteUInt16BigEndian(span[14..], (ushort)(4 + 4 * axes.Length)); // The size of an instance. There is none.
        for (var i = 0; i < axes.Length; i++)
        {
            var axis = span[(16 + 20 * i)..];
            Encoding.Latin1.GetBytes(axes[i].Tag, axis);
            BinaryPrimitives.WriteInt32BigEndian(axis[4..], axes[i].Minimum << 16);
            BinaryPrimitives.WriteInt32BigEndian(axis[8..], axes[i].Default << 16);
            BinaryPrimitives.WriteInt32BigEndian(axis[12..], axes[i].Maximum << 16);
        }
        return data;
    }

    /// <summary>Creates a table <c>cmap</c>.</summary>
    /// <param name="characters">Each character with its glyph.</param>
    public static byte[] CreateCharacters(params ReadOnlySpan<(int Character, int Glyph)> characters)
    {
        var data = new byte[12 + 16 + 12 * characters.Length];
        var span = data.AsSpan();
        BinaryPrimitives.WriteUInt16BigEndian(span[2..], 1); // The number of tables
        BinaryPrimitives.WriteUInt16BigEndian(span[4..], 3); // Windows
        BinaryPrimitives.WriteUInt16BigEndian(span[6..], 10); // UTF-32
        BinaryPrimitives.WriteUInt32BigEndian(span[8..], 12); // The offset of the table
        BinaryPrimitives.WriteUInt16BigEndian(span[12..], 12); // The format 12: groups of characters
        BinaryPrimitives.WriteInt32BigEndian(span[16..], data.Length - 12);
        BinaryPrimitives.WriteInt32BigEndian(span[24..], characters.Length);
        var place = 28;
        foreach (var (character, glyph) in characters.ToArray().OrderBy(pair => pair.Item1))
        {
            BinaryPrimitives.WriteInt32BigEndian(span[place..], character);
            BinaryPrimitives.WriteInt32BigEndian(span[(place + 4)..], character);
            BinaryPrimitives.WriteInt32BigEndian(span[(place + 8)..], glyph);
            place += 12;
        }
        return data;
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

    private static SortedDictionary<string, byte[]> ReadTables(byte[] font)
    {
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        for (var i = 0; i < GetTableCount(font); i++)
        {
            var record = font.AsSpan(12 + 16 * i, 16);
            var start = BinaryPrimitives.ReadInt32BigEndian(record[8..]);
            var length = BinaryPrimitives.ReadInt32BigEndian(record[12..]);
            tables[Encoding.Latin1.GetString(record[..4])] = font[start..(start + length)];
        }
        return tables;
    }

    private static byte[] Create(byte[] font, SortedDictionary<string, byte[]> tables)
    {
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

    private static int GetTableCount(ReadOnlySpan<byte> font) => BinaryPrimitives.ReadUInt16BigEndian(font[4..]);

    private static int Align(int length) => length + 3 & ~3;
}
