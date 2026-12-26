// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>Writes the coefficients of blocks as bits.</summary>
internal ref struct JpegBitWriter
{
    // A block has at most 64 codes of 16 bits with numbers of 11 bits, and each byte can need a second one.
    private const int MaxBlockLength = 64 * 27 / 8 * 2;
    private const int BufferLength = 64 * 1024;

    private readonly IBufferWriter<byte> _destination;
    private Span<byte> _buffer;
    private int _length;

    // The bits that are not written yet are the lowest ones, fewer than 32 between two codes.
    private ulong _bits;
    private int _count;

    public JpegBitWriter(IBufferWriter<byte> destination)
    {
        _destination = destination;
        _buffer = destination.GetSpan(BufferLength);
    }

    // The index in zigzag order for each one in the order of rows.
    private static ReadOnlySpan<byte> ZigzagIndices =>
    [
        0, 1, 5, 6, 14, 15, 27, 28, 2, 4, 7, 13, 16, 26, 29, 42,
        3, 8, 12, 17, 25, 30, 41, 43, 9, 11, 18, 24, 31, 40, 44, 53,
        10, 19, 23, 32, 39, 45, 52, 54, 20, 22, 33, 38, 46, 51, 55, 60,
        21, 34, 37, 47, 50, 56, 59, 61, 35, 36, 48, 49, 57, 58, 62, 63,
    ];

    /// <summary>Writes a block.</summary>
    /// <param name="block">64 coefficients in the order of rows.</param>
    /// <param name="previousDc">The first coefficient of the block before, which gets the one of this block.</param>
    /// <param name="dcCodes">The codes of the first coefficient, 256 of them.</param>
    /// <param name="acCodes">The codes of the others, 256 of them.</param>
    public void WriteBlock(scoped ReadOnlySpan<short> block, scoped ref int previousDc, uint[] dcCodes, uint[] acCodes)
    {
        if (_buffer.Length - _length < MaxBlockLength + sizeof(ulong))
        {
            Flush();
        }

        var difference = block[0] - previousDc;
        previousDc = block[0];
        var size = GetSize(difference);
        var code = dcCodes[size];
        Write(code >> 8, (int)(code & 0xFF));
        Write(GetBits(difference, size), size);

        // One bit for each coefficient that is not 0, in zigzag order.
        var rest = GetNonZeros(block) & ~1UL;
        var mask = 0UL;
        while (rest != 0)
        {
            mask |= 1UL << ZigzagIndices[BitOperations.TrailingZeroCount(rest)];
            rest &= rest - 1;
        }

        var order = JpegReader.NaturalOrder;
        var last = 0;
        while (mask != 0)
        {
            var index = BitOperations.TrailingZeroCount(mask);
            mask &= mask - 1;
            var zeros = index - last - 1;
            last = index;
            while (zeros >= 16)
            {
                // A code for 16 zeros.
                code = acCodes[0xF0];
                Write(code >> 8, (int)(code & 0xFF));
                zeros -= 16;
            }

            // The code and the number have at most 26 bits.
            int value = block[order[index]];
            size = GetSize(value);
            code = acCodes[(zeros << 4 | size) & 0xFF];
            Write(code >> 8 << size | GetBits(value, size), (int)(code & 0xFF) + size);
        }
        if (last < 63)
        {
            // The rest is 0.
            code = acCodes[0];
            Write(code >> 8, (int)(code & 0xFF));
        }
    }

    /// <summary>Fills the last byte with ones, and gives all bytes to the destination.</summary>
    public void Complete()
    {
        var free = -_count & 7;
        Write((1u << free) - 1, free);
        while (_count > 0)
        {
            _count -= 8;
            WriteByte((byte)(_bits >> _count));
        }
        _destination.Advance(_length);
        _buffer = default;
        _length = 0;
    }

    private static ulong GetNonZeros(scoped ReadOnlySpan<short> block)
    {
        var rows = MemoryMarshal.Cast<short, Vector128<short>>(block[..64]);
        ulong zeros = Get(rows[0], rows[1]) | (ulong)Get(rows[2], rows[3]) << 16 | (ulong)Get(rows[4], rows[5]) << 32 | (ulong)Get(rows[6], rows[7]) << 48;
        return ~zeros;

        // The numbers with bytes that are all ones stay so when they get narrow.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static uint Get(Vector128<short> a, Vector128<short> b)
            => Vector128.NarrowWithSaturation(Vector128.Equals(a, Vector128<short>.Zero), Vector128.Equals(b, Vector128<short>.Zero)).ExtractMostSignificantBits();
    }

    // The number of bits without the sign. A branch for the sign, as in Math.Abs, would be mispredicted half of the time.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetSize(int value)
    {
        var sign = value >> 31;
        return BitOperations.Log2((uint)((value ^ sign) - sign) << 1);
    }

    // Negative numbers are stored as their complement, so that their first bit is 0.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint GetBits(int value, int size) => (uint)(value + (value >> 31)) & ((1u << size) - 1);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Write(uint bits, int count)
    {
        _bits = _bits << count | bits;
        _count += count;
        if (_count >= 32)
        {
            _count -= 32;
            Write32((uint)(_bits >> _count));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Write32(uint bits)
    {
        if (((bits & ~(bits + 0x01010101)) & 0x80808080) == 0)
        {
            BinaryPrimitives.WriteUInt32BigEndian(_buffer[_length..], bits);
            _length += 4;
        }
        else
        {
            WriteBytes(bits);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void WriteBytes(uint bits)
    {
        for (var shift = 24; shift >= 0; shift -= 8)
        {
            WriteByte((byte)(bits >> shift));
        }
    }

    // A byte FF starts a mark, unless a 0 follows.
    private void WriteByte(byte value)
    {
        _buffer[_length++] = value;
        if (value == 0xFF)
        {
            _buffer[_length++] = 0;
        }
    }

    private void Flush()
    {
        _destination.Advance(_length);
        _buffer = _destination.GetSpan(BufferLength);
        _length = 0;
    }
}
