// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>Reads the bits of a scan, and decodes blocks of coefficients from them.</summary>
/// <remarks>
/// <para>
/// The next bit is the highest one of <see cref="_bits"/>. A byte FF is followed by 00 in the file, and by something else only when it is a mark,
/// which ends the bits. After that, there are only zeros, and <see cref="IsExhausted"/> tells whether some of them were used.
/// </para>
/// <para>
/// The methods for blocks copy the fields to local variables, which stay in registers. They use references without checks for three things:
/// a table of 1024 entries with an index of 10 bits; the order of coefficients, which has 80 entries, with an index below 64 plus at most 15;
/// and a block of 64 coefficients, with an index from that order, which is below 64.
/// </para>
/// </remarks>
internal ref struct JpegBitReader
{
    private readonly ReadOnlySpan<byte> _data;
    private int _position;
    private ulong _bits;

    // The number of bits that are valid in _bits. Behind them can be more that are already the right ones.
    private int _count;

    // How many zeros were added after the end.
    private int _addedCount;

    // The number of blocks that follow without any coefficient in the current band. Only progressive files have it.
    private int _emptyBlocks;

    public JpegBitReader(ReadOnlySpan<byte> data, int position)
    {
        _data = data;
        _position = position;
    }

    /// <summary>Goes on where another reader was, with the same data or with more.</summary>
    public JpegBitReader(ReadOnlySpan<byte> data, State state)
    {
        _data = data;
        _position = state.Position;
        _bits = state.Bits;
        _count = state.Count;
    }

    /// <summary>Where a reader is between two blocks of a file that is not progressive.</summary>
    /// <param name="Position">The position of the next byte.</param>
    /// <param name="Bits">The next bits, of which the first is the highest one.</param>
    /// <param name="Count">How many bits there are.</param>
    public readonly record struct State(int Position, ulong Bits, int Count);

    /// <summary>Gets a position from which to look for the next mark.</summary>
    public readonly int Position => _position;

    /// <summary>Gets whether more bits were used than there are.</summary>
    public readonly bool IsExhausted => _addedCount > _count;

    /// <summary>Gets whether the data ends before the next mark, so that more data can bring more bits, or the mark that was not found.</summary>
    public readonly bool IsAtEndOfData => _position >= _data.Length - 1;

    /// <summary>Gets where the reader is, without the zeros that were added. Not more bits were used than there are.</summary>
    public readonly State Save()
    {
        Debug.Assert(!IsExhausted && _emptyBlocks == 0);
        return new(_position, _bits, _count - _addedCount);
    }

    /// <summary>Goes to the mark of a new start, and forgets the bits before it.</summary>
    /// <param name="index">The number of the mark, from 0 to 7.</param>
    /// <returns><c>false</c> if the next mark is another one, or there is none.</returns>
    public bool TryRestart(int index)
    {
        if (IsExhausted)
        {
            return false;
        }

        while (true)
        {
            var start = _data[_position..].IndexOf((byte)0xFF);
            _position = start < 0 ? _data.Length : _position + start;
            if (IsAtEndOfData)
            {
                return false;
            }

            // Bytes of bits that nobody needs can come before the mark.
            var mark = _data[_position + 1];
            if (mark == 0xD0 + index)
            {
                break;
            }
            if (mark is not (0x00 or 0xFF))
            {
                return false;
            }
            _position++;
        }

        _position += 2;
        _bits = 0;
        _count = 0;
        _addedCount = 0;
        _emptyBlocks = 0;
        return true;
    }

    /// <summary>Decodes a block of a file that is not progressive.</summary>
    /// <param name="block">64 coefficients in the order of rows, all 0.</param>
    /// <param name="previousDc">The first coefficient of the block before, which gets the one of this block.</param>
    /// <param name="dcTable">The table of the first coefficient.</param>
    /// <param name="acTable">The table of the others.</param>
    /// <returns>The zigzag index of the last coefficient that is not 0, or -1 if the block is damaged.</returns>
    public int ReadBlock(scoped Span<short> block, scoped ref int previousDc, JpegHuffmanTable dcTable, JpegHuffmanTable acTable)
    {
        Debug.Assert(block.Length == 64);
        ref var coefficients = ref MemoryMarshal.GetReference(block);
        ref var order = ref MemoryMarshal.GetReference(JpegReader.NaturalOrder);
        ref var dataRef = ref MemoryMarshal.GetReference(_data);
        var dataLimit = _data.Length - 8;
        var position = _position;
        var bits = _bits;
        var count = _count;
        if (count < 16)
        {
            Fill(ref this, ref dataRef, dataLimit, ref position, ref bits, ref count);
        }

        // The first coefficient is the difference to the one of the block before.
        var entry = Unsafe.Add(ref dcTable.Lookup, (nint)(bits >> (64 - JpegHuffmanTable.LookupBits)));
        var value = entry >> 16;
        if (value == 0)
        {
            if (entry == 0 && (entry = dcTable.Find((int)(bits >> 48))) == 0)
            {
                _position = position;
                _bits = bits;
                _count = count;
                return -1;
            }
            var length = entry & 0xFF;
            bits <<= length;
            count -= length;
            var size = entry >> 8;
            if (size > 0)
            {
                if (count < size)
                {
                    Fill(ref this, ref dataRef, dataLimit, ref position, ref bits, ref count);
                }
                value = Extend(bits, size);
                bits <<= size;
                count -= size;
            }
        }
        else
        {
            bits <<= entry;
            count -= entry & 0xFF;
        }
        value += previousDc;
        previousDc = value;
        coefficients = (short)value;

        ref var lookup = ref acTable.Lookup;
        var last = 0;
        var k = 1;
        do
        {
            // Fast-path entries consume at most LookupBits (10) bits, and Find needs 16 bits.
            if (count < 16)
            {
                Fill(ref this, ref dataRef, dataLimit, ref position, ref bits, ref count);
            }

            entry = Unsafe.Add(ref lookup, (nint)(bits >> (64 - JpegHuffmanTable.LookupBits)));
            value = entry >> 16;
            if (value != 0)
            {
                bits <<= entry;
                count -= entry & 0xFF;
                k += (entry >> 8) & 0xFF;
                last = k;
                Unsafe.Add(ref coefficients, (nint)Unsafe.Add(ref order, k)) = (short)value;
                k++;
                continue;
            }

            // EOB (symbol 0) has length in 1..LookupBits and upper bytes 0.
            if ((uint)(entry - 1) < 0xFF)
            {
                bits <<= entry;
                count -= entry;
                break;
            }

            if (entry == 0 && (entry = acTable.Find((int)(bits >> 48))) == 0)
            {
                _position = position;
                _bits = bits;
                _count = count;
                return -1;
            }
            var length = entry & 0xFF;
            bits <<= length;
            count -= length;
            var zeros = entry >> 12;
            var size = (entry >> 8) & 15;
            if (size == 0)
            {
                if (zeros < 15)
                {
                    // The rest of the block is 0.
                    break;
                }
                k += 16;
                continue;
            }

            if (count < size)
            {
                Fill(ref this, ref dataRef, dataLimit, ref position, ref bits, ref count);
            }
            k += zeros;
            last = k;
            Unsafe.Add(ref coefficients, (nint)Unsafe.Add(ref order, k)) = (short)Extend(bits, size);
            bits <<= size;
            count -= size;
            k++;
        }
        while (k < 64);

        _position = position;
        _bits = bits;
        _count = count;
        return k <= 64 ? last : -1;
    }

    /// <summary>Decodes the first bits of the first coefficient in a progressive file.</summary>
    /// <returns><c>false</c> if the block is damaged.</returns>
    public bool ReadDcFirst(scoped ref short coefficient, scoped ref int previousDc, JpegHuffmanTable table, int low)
    {
        var bits = _bits;
        var count = _count;
        if (count < 32)
        {
            Fill(ref this, ref bits, ref count);
        }

        var entry = Unsafe.Add(ref table.Lookup, (nint)(bits >> (64 - JpegHuffmanTable.LookupBits)));
        var value = entry >> 16;
        if (value == 0)
        {
            if (entry == 0 && (entry = table.Find((int)(bits >> 48))) == 0)
            {
                _bits = bits;
                _count = count;
                return false;
            }
            var size = entry >> 8;
            if (size > 0)
            {
                value = Extend(bits << (entry & 0xFF), size);
                entry += size;
            }
        }
        _bits = bits << (entry & 0xFF);
        _count = count - (entry & 0xFF);
        value += previousDc;
        previousDc = value;
        coefficient = (short)(value << low);
        return true;
    }

    /// <summary>Decodes one more bit of the first coefficient in a progressive file.</summary>
    public void ReadDcNext(scoped ref short coefficient, int low)
    {
        if (ReadBit())
        {
            coefficient |= (short)(1 << low);
        }
    }

    /// <summary>Decodes the first bits of some coefficients in a progressive file.</summary>
    /// <param name="block">64 coefficients in the order of rows.</param>
    /// <param name="table">The table.</param>
    /// <param name="first">The first coefficient, in zigzag order, at least 1.</param>
    /// <param name="end">The one after the last coefficient, at most 64.</param>
    /// <param name="low">The lowest bit that is in this scan.</param>
    /// <returns><c>false</c> if the block is damaged.</returns>
    public bool ReadAcFirst(scoped Span<short> block, JpegHuffmanTable table, int first, int end, int low)
    {
        Debug.Assert(block.Length == 64 && first > 0 && end <= 64);
        if (_emptyBlocks > 0)
        {
            _emptyBlocks--;
            return true;
        }

        ref var coefficients = ref MemoryMarshal.GetReference(block);
        ref var order = ref MemoryMarshal.GetReference(JpegReader.NaturalOrder);
        ref var lookup = ref table.Lookup;
        ref var dataRef = ref MemoryMarshal.GetReference(_data);
        var dataLimit = _data.Length - 8;
        var position = _position;
        var bits = _bits;
        var count = _count;
        var k = first;
        do
        {
            if (count < 16)
            {
                Fill(ref this, ref dataRef, dataLimit, ref position, ref bits, ref count);
            }

            var entry = Unsafe.Add(ref lookup, (nint)(bits >> (64 - JpegHuffmanTable.LookupBits)));
            var value = entry >> 16;
            if (value != 0)
            {
                bits <<= entry;
                count -= entry & 0xFF;
                k += (entry >> 8) & 0xFF;
                Unsafe.Add(ref coefficients, (nint)Unsafe.Add(ref order, k)) = (short)(value << low);
                k++;
                continue;
            }

            if (entry == 0 && (entry = table.Find((int)(bits >> 48))) == 0)
            {
                _position = position;
                _bits = bits;
                _count = count;
                return false;
            }
            var length = entry & 0xFF;
            bits <<= length;
            count -= length;
            var zeros = entry >> 12;
            var size = (entry >> 8) & 15;
            if (size == 0)
            {
                if (zeros < 15)
                {
                    // This block and some after it have no more coefficients.
                    _emptyBlocks = (1 << zeros) - 1;
                    if (zeros > 0)
                    {
                        if (count < zeros)
                        {
                            Fill(ref this, ref dataRef, dataLimit, ref position, ref bits, ref count);
                        }
                        _emptyBlocks += (int)(bits >> (64 - zeros));
                        bits <<= zeros;
                        count -= zeros;
                    }
                    break;
                }
                k += 16;
                continue;
            }

            if (count < size)
            {
                Fill(ref this, ref dataRef, dataLimit, ref position, ref bits, ref count);
            }
            k += zeros;
            Unsafe.Add(ref coefficients, (nint)Unsafe.Add(ref order, k)) = (short)(Extend(bits, size) << low);
            bits <<= size;
            count -= size;
            k++;
        }
        while (k < end);

        _position = position;
        _bits = bits;
        _count = count;
        return k <= end;
    }

    /// <summary>Decodes one more bit of some coefficients in a progressive file, and finds those that are not 0 any more.</summary>
    /// <param name="block">64 coefficients in the order of rows.</param>
    /// <param name="table">The table.</param>
    /// <param name="first">The first coefficient, in zigzag order, at least 1.</param>
    /// <param name="end">The one after the last coefficient, at most 64.</param>
    /// <param name="low">The bit that is in this scan.</param>
    /// <returns><c>false</c> if the block is damaged.</returns>
    public bool ReadAcNext(scoped Span<short> block, JpegHuffmanTable table, int first, int end, int low)
    {
        Debug.Assert(block.Length == 64 && first > 0 && end <= 64);
        var order = JpegReader.NaturalOrder;
        var bit = (short)(1 << low);
        var k = first;
        if (_emptyBlocks == 0)
        {
            for (; k < end; k++)
            {
                var code = ReadSymbol(table);
                if (code < 0)
                {
                    return false;
                }
                var zeros = code >> 4;
                var size = code & 15;
                short value = 0;
                if (size == 0)
                {
                    if (zeros < 15)
                    {
                        _emptyBlocks = 1 << zeros;
                        if (zeros > 0)
                        {
                            _emptyBlocks += ReadBits(zeros);
                        }
                        break;
                    }
                }
                else if (size == 1)
                {
                    // A new coefficient has only its lowest bit now, and a sign.
                    value = ReadBit() ? bit : (short)-bit;
                }
                else
                {
                    return false;
                }

                // Go over some coefficients that are still 0. Each other one on the way gets its next bit.
                for (; k < end; k++)
                {
                    ref var coefficient = ref block[order[k]];
                    if (coefficient != 0)
                    {
                        AddBit(ref coefficient, bit);
                    }
                    else if (--zeros < 0)
                    {
                        coefficient = value;
                        break;
                    }
                }
                if (k == end && zeros >= 0 && size != 0)
                {
                    return false;
                }
            }
        }

        if (_emptyBlocks > 0)
        {
            for (; k < end; k++)
            {
                ref var coefficient = ref block[order[k]];
                if (coefficient != 0)
                {
                    AddBit(ref coefficient, bit);
                }
            }
            _emptyBlocks--;
        }
        return true;
    }

    private void AddBit(ref short coefficient, short bit)
    {
        // The bit can be there already only in a damaged file.
        if (ReadBit() && (coefficient & bit) == 0)
        {
            coefficient += coefficient > 0 ? bit : (short)-bit;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool ReadBit()
    {
        if (_count < 1)
        {
            FillFields();
        }
        var bit = (long)_bits < 0;
        _bits <<= 1;
        _count--;
        return bit;
    }

    // From 1 to 16 bits.
    private int ReadBits(int count)
    {
        if (_count < count)
        {
            FillFields();
        }
        var value = (int)(_bits >> (64 - count));
        _bits <<= count;
        _count -= count;
        return value;
    }

    // Returns -1 if there is no such code.
    private int ReadSymbol(JpegHuffmanTable table)
    {
        if (_count < 16)
        {
            FillFields();
        }

        // The lookup may already have the number after the symbol, so it is of no use here for symbols with one.
        var entry = Unsafe.Add(ref table.Lookup, (nint)(_bits >> (64 - JpegHuffmanTable.LookupBits)));
        int symbol, length;
        if (entry >> 16 is var value and not 0)
        {
            var size = 32 - int.LeadingZeroCount(Math.Abs(value));
            symbol = (entry >> 8 & 0xFF) << 4 | size;
            length = (entry & 0xFF) - size;
        }
        else
        {
            if (entry == 0 && (entry = table.Find((int)(_bits >> 48))) == 0)
            {
                return -1;
            }
            symbol = entry >> 8;
            length = entry & 0xFF;
        }
        _bits <<= length;
        _count -= length;
        return symbol;
    }

    // The number with a size: the upper half of its values is positive, the lower one negative.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Extend(ulong bits, int size)
    {
        var value = (int)(bits >> (64 - size));
        return value - (((1 << size) - 1) & ~(int)((long)bits >> 63));
    }

    /// <summary>Adds bits until there are at least 56. The variables of the caller must not get an address, so they come back as copies.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Fill(ref JpegBitReader reader, ref byte dataRef, int dataLimit, ref int position, ref ulong bits, ref int count)
    {
        if (position <= dataLimit && count >= 0)
        {
            var raw = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref dataRef, (nint)position));

            // Without a byte FF, all bytes are bits. The test is byte-order independent, so it runs in parallel with endian reversal.
            if (((~raw - 0x0101010101010101UL) & raw & 0x8080808080808080UL) == 0)
            {
                var next = BitConverter.IsLittleEndian ? BinaryPrimitives.ReverseEndianness(raw) : raw;
                bits |= next >> count;
                position += (63 - count) >> 3;
                count |= 56;
                return;
            }
        }

        reader._position = position;
        reader._bits = bits;
        reader._count = count;
        reader.FillFields();
        position = reader._position;
        bits = reader._bits;
        count = reader._count;
    }

    /// <summary>Adds bits until there are at least 56. The variables of the caller must not get an address, so they come back as copies.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Fill(ref JpegBitReader reader, ref ulong bits, ref int count)
    {
        var position = reader._position;
        ref var dataRef = ref MemoryMarshal.GetReference(reader._data);
        Fill(ref reader, ref dataRef, reader._data.Length - 8, ref position, ref bits, ref count);
        reader._position = position;
    }

    /// <summary>Adds bits to the fields, one byte after the other.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void FillFields()
    {
        while (_count <= 56)
        {
            if (_position >= _data.Length)
            {
                AddZeros();
                return;
            }

            var next = _data[_position];
            if (next == 0xFF)
            {
                if (IsAtEndOfData || _data[_position + 1] != 0)
                {
                    AddZeros();
                    return;
                }
                _position++;
            }
            _position++;

            // The place can already have the same bits.
            _bits |= (ulong)next << (56 - _count);
            _count += 8;
        }
    }

    private void AddZeros()
    {
        _addedCount += 64 - _count;
        _count = 64;
    }
}
