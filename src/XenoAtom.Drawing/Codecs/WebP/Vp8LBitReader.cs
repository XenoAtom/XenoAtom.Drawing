// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>Reads the bits of a lossless image, where the lowest bit of a byte comes first.</summary>
/// <remarks>
/// After the end of the data come zeros, and <see cref="IsExhausted"/> tells that some of them were used. A copy of the reader is a place to come
/// back to. In a loop, use a local copy, which stays in registers.
/// </remarks>
/// <param name="position">Where the bits start.</param>
internal struct Vp8LBitReader(int position)
{
    // The next bits, the lowest one first. Behind those that count can be more that are already the right ones. Never more than 63 count, because nothing
    // can be added at place 64: the shift would begin at 0 again.
    private ulong _bits;
    private int _count;
    private int _position = position;

    /// <summary>Gets whether more bits were used than there are.</summary>
    public readonly bool IsExhausted => _count < 0;

    /// <summary>Gets the number of bits that can be read without <see cref="Fill"/>.</summary>
    public readonly int Count => _count;

    /// <summary>Gets the next bits, without going over them.</summary>
    public readonly uint Bits => (uint)_bits;

    /// <summary>Gets whether the data has at least 64 more bits, so that it ends in no pixel.</summary>
    public readonly bool HasMany(ReadOnlySpan<byte> data) => (data.Length - _position) * 8L + _count >= 64;

    /// <summary>Brings at least 56 bits, or all that there are.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Fill(ReadOnlySpan<byte> data)
    {
        if (data.Length - _position >= sizeof(ulong))
        {
            var next = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref MemoryMarshal.GetReference(data), _position));
            _bits |= (BitConverter.IsLittleEndian ? next : BinaryPrimitives.ReverseEndianness(next)) << _count;
            _position += (63 - _count) >> 3;
            _count |= 56;
        }
        else
        {
            // Only the copy has an address, so this reader stays in registers.
            var copy = this;
            copy.FillAtEnd(data);
            this = copy;
        }
    }

    /// <summary>Goes over some of the bits that were filled.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Skip(int count)
    {
        _bits >>= count;
        _count -= count;
    }

    /// <summary>Takes some of the bits that were filled, 31 at most.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Take(int count)
    {
        var result = (int)_bits & ((1 << count) - 1);
        Skip(count);
        return result;
    }

    /// <summary>Reads a number of 31 bits at most.</summary>
    public int Read(ReadOnlySpan<byte> data, int count)
    {
        if (_count < count)
        {
            Fill(data);
        }
        return Take(count);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void FillAtEnd(ReadOnlySpan<byte> data)
    {
        while (_count is >= 0 and < 56 && _position < data.Length)
        {
            _bits |= (ulong)data[_position++] << _count;
            _count += 8;
        }
    }
}
