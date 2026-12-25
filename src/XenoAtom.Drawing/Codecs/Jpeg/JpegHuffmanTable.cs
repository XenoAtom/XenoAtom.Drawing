// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>Finds the symbol of a Huffman code, usually together with the number that follows it.</summary>
internal sealed class JpegHuffmanTable
{
    /// <summary>How many bits are looked up at once. Most codes are shorter, and their numbers too.</summary>
    public const int LookupBits = 10;

    // For each value of the next bits, one of
    // - bits 0-7: the length of the code with its number, bits 8-15: the number of zeros before it, bits 16-31: the number, not 0;
    // - bits 0-7: the length of the code, bits 8-15: the symbol, bits 16-31: 0;
    // - 0: the code is longer, or there is none.
    private readonly int[] _lookup = new int[1 << LookupBits];

    // For the longer codes: the first code that is too large for each length, with 16 bits, and what to add to a code to get its index.
    private readonly int[] _limits = new int[18];
    private readonly int[] _offsets = new int[17];
    private readonly byte[] _symbols = new byte[256];

    private JpegHuffmanTable()
    {
    }

    /// <summary>Creates a table as a file has it.</summary>
    /// <param name="counts">The number of codes of each length, from 1 to 16.</param>
    /// <param name="symbols">The symbols, in the order of their codes.</param>
    /// <returns><c>null</c> if there are more codes than the lengths allow.</returns>
    public static JpegHuffmanTable? TryCreate(ReadOnlySpan<byte> counts, ReadOnlySpan<byte> symbols)
    {
        var table = new JpegHuffmanTable();
        symbols.CopyTo(table._symbols);
        var code = 0;
        var index = 0;
        for (var length = 1; length <= 16; length++)
        {
            table._offsets[length] = index - code;
            for (var i = 0; i < counts[length - 1]; i++)
            {
                if (code >= 1 << length)
                {
                    return null;
                }
                if (length <= LookupBits)
                {
                    table.FillLookup(code, length, symbols[index]);
                }
                code++;
                index++;
            }
            table._limits[length] = code << (16 - length);
            code <<= 1;
        }

        // Ends the search for a code that does not exist.
        table._limits[17] = int.MaxValue;
        return table;
    }

    /// <summary>Gets the first entry of the lookup. There are 1024 of them.</summary>
    public ref int Lookup
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ref System.Runtime.InteropServices.MemoryMarshal.GetArrayDataReference(_lookup);
    }

    /// <summary>Finds the symbol of a code that is not in the lookup.</summary>
    /// <param name="next">The next 16 bits.</param>
    /// <returns>The length of the code in bits 0-7, the symbol in bits 8-15. 0 if there is no such code.</returns>
    public int Find(int next)
    {
        var length = LookupBits + 1;
        while (next >= _limits[length])
        {
            length++;
        }
        return length > 16 ? 0 : length | _symbols[((next >> (16 - length)) + _offsets[length]) & 255] << 8;
    }

    // All values of the next bits that start with a code.
    private void FillLookup(int code, int length, byte symbol)
    {
        var restLength = LookupBits - length;
        var zeros = symbol >> 4;
        var size = symbol & 15;
        for (var rest = 0; rest < 1 << restLength; rest++)
        {
            var entry = length | symbol << 8;
            if (size > 0 && size <= restLength)
            {
                var number = rest >> (restLength - size);
                if (number < 1 << (size - 1))
                {
                    number -= (1 << size) - 1;
                }
                entry = (length + size) | zeros << 8 | number << 16;
            }
            _lookup[code << restLength | rest] = entry;
        }
    }
}
