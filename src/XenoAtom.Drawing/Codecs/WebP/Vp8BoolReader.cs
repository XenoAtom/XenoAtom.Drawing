// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>Reads the arithmetic code of VP8, in which each bit has the probability of being 0, from 1 to 255.</summary>
/// <remarks>
/// <para>
/// The next bits are the highest ones of <see cref="_value"/>. After the end of the data come zeros, and <see cref="IsExhausted"/> tells that some
/// of them were needed. A copy of the reader is a place to come back to.
/// </para>
/// <para>
/// The methods for blocks copy the fields to local variables, which stay in registers. They use references without checks for the probabilities of a
/// plane, with a position from 0 to 16, a context below 3 and a node below 11; and for a block of 16 coefficients, with a position below 16.
/// </para>
/// </remarks>
/// <param name="position">Where the code starts.</param>
/// <param name="end">Where it ends, also if the data has not arrived until there.</param>
internal struct Vp8BoolReader(int position, int end)
{
    /// <summary>The distance between the probabilities of two positions in a block.</summary>
    public const int PositionStride = Vp8Tables.ContextCount * Vp8Tables.NodeCount;

    private ulong _value;

    // From 128 to 255
    private uint _range = 255;

    // The number of bits that are valid in _value after the first 8. Behind them can be more that are already the right ones.
    private int _count = -8;
    private int _position = position;
    private readonly int _end = end;

    /// <summary>Gets whether more bits were used than there are.</summary>
    public bool IsExhausted { get; private set; }

    public bool ReadBit(ReadOnlySpan<byte> data, int probability)
    {
        var (value, range, count) = (_value, _range, _count);
        var bit = ReadBit(data, ref value, ref range, ref count, (uint)probability);
        (_value, _range, _count) = (value, range, count);
        return bit;
    }

    /// <summary>Reads a bit that is 0 or 1 with the same probability.</summary>
    public bool ReadBit(ReadOnlySpan<byte> data) => ReadBit(data, 128);

    /// <summary>Reads a number, whose highest bit comes first.</summary>
    public int ReadBits(ReadOnlySpan<byte> data, int count)
    {
        var result = 0;
        while (--count >= 0)
        {
            result = result * 2 + (ReadBit(data) ? 1 : 0);
        }
        return result;
    }

    /// <summary>Reads a bit that tells whether a number and its sign follow. Without them, it is 0.</summary>
    public int ReadOptionalSigned(ReadOnlySpan<byte> data, int count)
    {
        if (!ReadBit(data))
        {
            return 0;
        }
        var value = ReadBits(data, count);
        return ReadBit(data) ? -value : value;
    }

    /// <summary>Reads the modes of the 16 blocks of a macroblock.</summary>
    /// <param name="data">The data of the image.</param>
    /// <param name="above">The modes of the four blocks above, which become those of the last row.</param>
    /// <param name="left">The modes of the four blocks to the left, which become those of the last column.</param>
    /// <param name="modes">The result.</param>
    public void ReadBlockModes(ReadOnlySpan<byte> data, Span<byte> above, Span<byte> left, Span<byte> modes)
    {
        var (value, range, count) = (_value, _range, _count);
        for (var y = 0; y < 4; y++)
        {
            int mode = left[y];
            for (var x = 0; x < 4; x++)
            {
                var nodes = Vp8Tables.BlockModeProbabilities.Slice((above[x] * Vp8Tables.BlockModeCount + mode) * (Vp8Tables.BlockModeCount - 1), Vp8Tables.BlockModeCount - 1);
                if (!ReadBit(data, ref value, ref range, ref count, nodes[0]))
                {
                    mode = Vp8Predictor.Dc;
                }
                else if (!ReadBit(data, ref value, ref range, ref count, nodes[1]))
                {
                    mode = Vp8Predictor.Gradient;
                }
                else if (!ReadBit(data, ref value, ref range, ref count, nodes[2]))
                {
                    mode = Vp8Predictor.Vertical;
                }
                else if (!ReadBit(data, ref value, ref range, ref count, nodes[3]))
                {
                    mode = !ReadBit(data, ref value, ref range, ref count, nodes[4]) ? Vp8Predictor.Horizontal
                        : !ReadBit(data, ref value, ref range, ref count, nodes[5]) ? Vp8Predictor.RightDown : Vp8Predictor.VerticalRight;
                }
                else
                {
                    mode = !ReadBit(data, ref value, ref range, ref count, nodes[6]) ? Vp8Predictor.LeftDown
                        : !ReadBit(data, ref value, ref range, ref count, nodes[7]) ? Vp8Predictor.VerticalLeft
                        : !ReadBit(data, ref value, ref range, ref count, nodes[8]) ? Vp8Predictor.HorizontalDown : Vp8Predictor.HorizontalUp;
                }
                above[x] = (byte)mode;
                modes[y * 4 + x] = (byte)mode;
            }
            left[y] = (byte)mode;
        }
        (_value, _range, _count) = (value, range, count);
    }

    /// <summary>Reads the coefficients of a block.</summary>
    /// <param name="data">The data of the image.</param>
    /// <param name="probabilities">The probabilities of the plane, for each of 17 positions, context and node.</param>
    /// <param name="first">The first position that the block has.</param>
    /// <param name="context">How many of the blocks above and to the left have coefficients.</param>
    /// <param name="dcFactor">What the coefficient at position 0 is multiplied by.</param>
    /// <param name="acFactor">What all others are multiplied by.</param>
    /// <param name="block">The coefficients in the order of rows, all 0.</param>
    /// <returns>The position after the last one that was read. It is <paramref name="first"/> if there is none.</returns>
    /// <remarks>This is a call of its own, so that all registers are free for its loop.</remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public int ReadBlock(ReadOnlySpan<byte> data, ref byte probabilities, int first, int context, int dcFactor, int acFactor, ref short block)
    {
        ref var order = ref MemoryMarshal.GetReference(Vp8Tables.Order);
        ref var nodes = ref Unsafe.Add(ref probabilities, first * PositionStride + context * Vp8Tables.NodeCount);
        var (value, range, count) = (_value, _range, _count);
        var position = first;
        while (position < 16 && ReadBit(data, ref value, ref range, ref count, nodes))
        {
            while (!ReadBit(data, ref value, ref range, ref count, Unsafe.Add(ref nodes, 1)))
            {
                // The end cannot follow after a 0.
                nodes = ref Unsafe.Add(ref probabilities, ++position * PositionStride);
                if (position == 16)
                {
                    goto End;
                }
            }

            ref var next = ref Unsafe.Add(ref probabilities, (position + 1) * PositionStride);
            var coefficient = 1;
            if (!ReadBit(data, ref value, ref range, ref count, Unsafe.Add(ref nodes, 2)))
            {
                nodes = ref Unsafe.Add(ref next, Vp8Tables.NodeCount);
            }
            else
            {
                (_value, _range, _count) = (value, range, count);
                coefficient = ReadLarge(data, ref nodes);
                (value, range, count) = (_value, _range, _count);
                nodes = ref Unsafe.Add(ref next, 2 * Vp8Tables.NodeCount);
            }

            // Nobody can guess the sign, so there is no branch. The range halves, and is never 255 here, so it always needs one more bit.
            if (count < 0)
            {
                (_value, _count) = (value, count);
                Fill(data);
                (value, count) = (_value, _count);
            }
            var split = (range + 1) >> 1;
            var limit = (ulong)split << 56;
            var sign = value >= limit ? -1 : 0;
            range = (sign == 0 ? split : range - split) << 1;
            value = (value - (limit & (ulong)(long)sign)) << 1;
            count--;
            coefficient = (coefficient ^ sign) - sign;
            Unsafe.Add(ref block, Unsafe.Add(ref order, position)) = (short)(coefficient * (position == 0 ? dcFactor : acFactor));
            position++;
        }
    End:
        (_value, _range, _count) = (value, range, count);
        return position;
    }

    // Reads the size of a coefficient that is larger than 1.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int ReadLarge(ReadOnlySpan<byte> data, ref byte nodes)
    {
        var (value, range, count) = (_value, _range, _count);
        int result;
        if (!ReadBit(data, ref value, ref range, ref count, Unsafe.Add(ref nodes, 3)))
        {
            result = !ReadBit(data, ref value, ref range, ref count, Unsafe.Add(ref nodes, 4)) ? 2
                : !ReadBit(data, ref value, ref range, ref count, Unsafe.Add(ref nodes, 5)) ? 3 : 4;
        }
        else if (!ReadBit(data, ref value, ref range, ref count, Unsafe.Add(ref nodes, 6)))
        {
            if (!ReadBit(data, ref value, ref range, ref count, Unsafe.Add(ref nodes, 7)))
            {
                result = !ReadBit(data, ref value, ref range, ref count, 159) ? 5 : 6;
            }
            else
            {
                result = !ReadBit(data, ref value, ref range, ref count, 165) ? 7 : 9;
                result += ReadBit(data, ref value, ref range, ref count, 145) ? 1 : 0;
            }
        }
        else
        {
            // One of four groups, with 3, 4, 5 or 11 more bits
            var group = ReadBit(data, ref value, ref range, ref count, Unsafe.Add(ref nodes, 8)) ? 2 : 0;
            group += ReadBit(data, ref value, ref range, ref count, Unsafe.Add(ref nodes, 9 + group / 2)) ? 1 : 0;
            var rest = 0;
            for (var i = group switch { 0 => 0, 1 => 4, 2 => 9, _ => 15 }; Vp8Tables.LargeProbabilities[i] != 0; i++)
            {
                rest = rest * 2 + (ReadBit(data, ref value, ref range, ref count, Vp8Tables.LargeProbabilities[i]) ? 1 : 0);
            }
            result = 3 + (8 << group) + rest;
        }
        (_value, _range, _count) = (value, range, count);
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool ReadBit(ReadOnlySpan<byte> data, ref ulong value, ref uint range, ref int count, uint probability)
    {
        if (count < 0)
        {
            (_value, _count) = (value, count);
            Fill(data);
            (value, count) = (_value, _count);
        }
        var split = 1 + ((range - 1) * probability >> 8);
        var limit = (ulong)split << 56;
        var bit = value >= limit;
        if (bit)
        {
            range -= split;
            value -= limit;
        }
        else
        {
            range = split;
        }
        var shift = BitOperations.LeadingZeroCount(range) - 24;
        range <<= shift;
        value <<= shift;
        count -= shift;
        return bit;
    }

    // Brings at least 8 bits, of which at least one is missing.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Fill(ReadOnlySpan<byte> data)
    {
        var end = Math.Min(_end, data.Length);
        var validCount = _count + 8;
        if (end - _position >= sizeof(ulong))
        {
            _value |= BinaryPrimitives.ReadUInt64BigEndian(data[_position..]) >> validCount;
            var byteCount = (64 - validCount) / 8;
            _position += byteCount;
            _count += byteCount * 8;
        }
        else if (_position < end)
        {
            for (; validCount <= 56 && _position < end; validCount += 8)
            {
                _value |= (ulong)data[_position++] << (56 - validCount);
            }
            _count = validCount - 8;
        }
        else
        {
            // Only zeros from now on
            IsExhausted = true;
            _count = int.MaxValue / 2;
        }
    }
}
