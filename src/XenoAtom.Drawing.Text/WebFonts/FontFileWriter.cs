// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;

namespace XenoAtom.Drawing.Text.WebFonts;

/// <summary>Writes a file of the format OpenType, with one font or with several that can share tables.</summary>
internal sealed class FontFileWriter
{
    private const uint Head = 0x68656164; // head

    private readonly byte[] _file;
    private readonly FontContent[] _fonts;
    private readonly FontTable[] _tables;
    private readonly bool _isCollection;

    /// <summary>Creates a file. Each table still has to be written.</summary>
    /// <param name="fonts">The fonts.</param>
    /// <param name="tables">The tags and lengths of all tables. The array gets the place of each one in the file.</param>
    /// <param name="isCollection">Whether the file is a collection. It can be one with a single font.</param>
    /// <param name="limit">The largest number of bytes.</param>
    /// <exception cref="InvalidDataException">The file would be larger.</exception>
    public FontFileWriter(FontContent[] fonts, FontTable[] tables, bool isCollection, int limit)
    {
        (_fonts, _tables, _isCollection) = (fonts, tables, isCollection);
        long length = isCollection ? 12 + 4L * fonts.Length : 0;
        foreach (var font in fonts)
        {
            length += GetHeaderLength(font.Tables.Length);
        }

        foreach (ref var table in tables.AsSpan())
        {
            // Only the last one can be too large for this number, and then the file is.
            table.Start = (int)Math.Min(length, int.MaxValue);
            length += Align(table.Length);
            if (length > limit)
            {
                throw GrowingBytes.CreateLimitException(limit);
            }
        }
        _file = new byte[length];
    }

    /// <summary>Gets the place of a table.</summary>
    public Span<byte> GetTable(int number) => _file.AsSpan(_tables[number].Start, _tables[number].Length);

    /// <summary>Writes what belongs to the tables once they are there: where they are, and the sums that prove them.</summary>
    /// <returns>The file. Nothing changes it any more.</returns>
    public byte[] Finish()
    {
        var sums = new uint[_tables.Length];
        for (var i = 0; i < sums.Length; i++)
        {
            // The sum of the whole font is a part of this table, and does not count for the sums. A collection has none.
            if (_tables[i].Tag == Head && _tables[i].Length >= 12)
            {
                GetTable(i).Slice(8, 4).Clear();
            }
            sums[i] = GetSum(_file.AsSpan(_tables[i].Start, (int)Align(_tables[i].Length)));
        }

        var position = 0;
        if (_isCollection)
        {
            // The first version of a collection, which has no signature: it would be wrong.
            Write(0, FontContent.Collection);
            Write(4, 0x00010000);
            Write(8, (uint)_fonts.Length);
            position = 12 + 4 * _fonts.Length;
        }
        for (var i = 0; i < _fonts.Length; i++)
        {
            if (_isCollection)
            {
                Write(12 + 4 * i, (uint)position);
            }
            WriteHeader(position, _fonts[i], sums);
            position += GetHeaderLength(_fonts[i].Tables.Length);
        }

        if (!_isCollection && _fonts[0].Find(Head, _tables) is >= 0 and var head && _tables[head].Length >= 12)
        {
            var sum = GetSum(_file.AsSpan(0, position));
            foreach (var number in _fonts[0].Tables)
            {
                sum += sums[number];
            }
            Write(_tables[head].Start + 8, 0xB1B0AFBA - sum);
        }
        return _file;
    }

    private void WriteHeader(int position, in FontContent font, ReadOnlySpan<uint> sums)
    {
        // Three numbers help to find a table with halving steps.
        var count = font.Tables.Length;
        var steps = BitOperations.Log2((uint)count);
        Write(position, font.Version);
        Write(position + 4, (uint)count << 16 | (ushort)(16 << steps));
        Write(position + 8, (uint)steps << 16 | (ushort)(16 * count - (16 << steps)));
        position += 12;
        foreach (var number in font.Tables)
        {
            ref readonly var table = ref _tables[number];
            Write(position, table.Tag);
            Write(position + 4, sums[number]);
            Write(position + 8, (uint)table.Start);
            Write(position + 12, (uint)table.Length);
            position += 16;
        }
    }

    private void Write(int position, uint value) => BinaryPrimitives.WriteUInt32BigEndian(_file.AsSpan(position), value);

    /// <summary>Gets how many bytes stand before the tables for a font with this number of them.</summary>
    public static int GetHeaderLength(int tableCount) => 12 + 16 * tableCount;

    /// <summary>Gets the length with the zeros behind a table, because each one starts at a multiple of four bytes.</summary>
    public static long Align(long length) => length + 3 & ~3;

    // The sum of the numbers with 32 bits. The length is a multiple of four.
    private static uint GetSum(ReadOnlySpan<byte> data)
    {
        var sum = 0u;
        for (; data.Length >= 4; data = data[4..])
        {
            sum += BinaryPrimitives.ReadUInt32BigEndian(data);
        }
        return sum;
    }
}
