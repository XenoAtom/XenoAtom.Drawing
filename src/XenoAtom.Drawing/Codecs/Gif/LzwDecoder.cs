// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Codecs.Gif;

/// <summary>Decompresses the pixels of a GIF frame, one block of the file after the other.</summary>
/// <remarks>
/// <para>
/// A code stands for a string of pixels: either a single one, or the string of an earlier code and the first pixel after it. So each string is
/// somewhere in the pixels that are already there, and a code only needs its place and its length.
/// </para>
/// <para>
/// The copy uses references without checks. A string starts before the pixels that are written, because its code was made from them, and the end was
/// checked. Vectors can read and write up to <see cref="Margin"/> bytes behind the end, which the caller has to have.
/// </para>
/// </remarks>
internal sealed class LzwDecoder
{
    /// <summary>The number of bytes that have to be there after the pixels.</summary>
    public const int Margin = 32;

    /// <summary>The largest number of pixels that a block of 255 bytes can give: 170 codes with 12 bits, each for at most 4096 pixels.</summary>
    public const int MaxBlockPixelCount = 255 * 8 / 12 * MaxCodeCount;

    /// <summary>
    /// The largest number of bits of a pixel that a file can name. No color has more than 8, but browsers show such files, and forget the other bits.
    /// </summary>
    public const int MaxPixelSize = MaxCodeSize - 1;

    private const int MaxCodeCount = 4096;
    private const int MaxCodeSize = 12;

    private readonly (int Start, int Length)[] _strings = new (int, int)[MaxCodeCount];

    // The next bits of the file, the first one at the bottom
    private ulong _bits;
    private int _bitCount;

    private int _clearCode;
    private int _codeSize;
    private int _nextCode;

    // The string of the last code
    private int _lastStart;
    private int _lastLength;

    /// <summary>Gets whether the code for the end was found.</summary>
    public bool IsAtEnd { get; private set; }

    /// <summary>Begins with another frame.</summary>
    /// <param name="pixelSize">The number of bits of a pixel, from 1 to <see cref="MaxPixelSize"/>.</param>
    public void Start(int pixelSize)
    {
        Debug.Assert(pixelSize is >= 1 and <= MaxPixelSize);
        _bits = 0;
        _bitCount = 0;
        _clearCode = 1 << pixelSize;
        IsAtEnd = false;
        Clear();
    }

    /// <summary>Decompresses a block.</summary>
    /// <param name="block">The bytes, without the one that tells their number.</param>
    /// <param name="pixels">All pixels of the frame, or the first ones, and <see cref="Margin"/> bytes more. Those that were written are read again.</param>
    /// <param name="count">The number of pixels that were written.</param>
    /// <returns><c>false</c> if there is a code that does not exist.</returns>
    public bool Decode(ReadOnlySpan<byte> block, Span<byte> pixels, ref int count)
    {
        ref var output = ref MemoryMarshal.GetReference(pixels);
        var end = pixels.Length - Margin;
        var strings = _strings;
        var bits = _bits;
        var bitCount = _bitCount;
        var codeSize = _codeSize;
        var nextCode = _nextCode;
        var (lastStart, lastLength) = (_lastStart, _lastLength);
        var position = count;
        var clearCode = _clearCode;
        var isValid = true;
        while (position < end)
        {
            if (bitCount < codeSize)
            {
                if (block.Length >= 8)
                {
                    bits |= BinaryPrimitives.ReadUInt64LittleEndian(block) << bitCount;

                    // Above the bits that count can be some of the next byte. They are the right ones, and are added once more with this byte.
                    var byteCount = (63 - bitCount) >> 3;
                    block = block[byteCount..];
                    bitCount += byteCount * 8;
                }
                else if (!block.IsEmpty)
                {
                    bits |= (ulong)block[0] << bitCount;
                    block = block[1..];
                    bitCount += 8;
                    continue;
                }
                else
                {
                    break;
                }
            }

            var code = (int)bits & ((1 << codeSize) - 1);
            bits >>= codeSize;
            bitCount -= codeSize;
            if ((uint)(code - clearCode) <= 1)
            {
                if (code != clearCode)
                {
                    IsAtEnd = true;
                    break;
                }
                codeSize = int.Log2(clearCode) + 1;
                nextCode = clearCode + 1;
                continue;
            }

            // The new string ends with the first pixel of this code, which is written now. After the table was cleared, there is no last string. The
            // first code then only counts, and what it adds is at the place of the end, where nobody looks.
            if (nextCode < strings.Length)
            {
                strings[nextCode] = (lastStart, lastLength + 1);
                nextCode++;
                if (nextCode == 1 << codeSize && codeSize < MaxCodeSize)
                {
                    codeSize++;
                }
            }

            lastStart = position;
            if (code < clearCode)
            {
                Unsafe.Add(ref output, position) = (byte)code;
                lastLength = 1;
                position++;
                continue;
            }
            if (code >= nextCode)
            {
                isValid = false;
                break;
            }

            var (start, length) = strings[code];
            Debug.Assert(start < position && start + length <= position + 1);
            length = Math.Min(length, end - position);
            lastLength = length;
            ref var from = ref Unsafe.Add(ref output, start);
            ref var to = ref Unsafe.Add(ref output, position);
            Vector128.LoadUnsafe(ref from).StoreUnsafe(ref to);
            for (var i = Vector128<byte>.Count; i < length; i += Vector128<byte>.Count)
            {
                Vector128.LoadUnsafe(ref from, (nuint)i).StoreUnsafe(ref to, (nuint)i);
            }

            // The string can end with its own first pixel, which was not there when it was copied.
            Unsafe.Add(ref to, length - 1) = Unsafe.Add(ref from, length - 1);
            position += length;
        }

        _bits = bits;
        _bitCount = bitCount;
        _codeSize = codeSize;
        _nextCode = nextCode;
        _lastStart = lastStart;
        _lastLength = lastLength;
        count = position;
        return isValid;
    }

    private void Clear()
    {
        _codeSize = int.Log2(_clearCode) + 1;
        _nextCode = _clearCode + 1;
    }
}
