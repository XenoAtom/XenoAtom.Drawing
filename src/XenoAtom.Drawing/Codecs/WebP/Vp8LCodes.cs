// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>The prefix codes of a lossless image. They come in groups of five, and each part of the image uses one group.</summary>
internal sealed class Vp8LCodes : IDisposable
{
    /// <summary>The number of symbols for a green component, or for a length after them. Those for the cache of colors follow.</summary>
    public const int GreenCount = 256 + LengthCount;

    /// <summary>The number of symbols for the length of a copy.</summary>
    public const int LengthCount = 24;

    private const int ComponentCount = 256;
    private const int DistanceCount = 40;
    private const int MaxLength = 15;
    private const int MaxCacheSize = 1 << 11;

    // The number of bits that select an entry of the first table. Longer codes have a second one.
    private const int FirstBits = 8;

    // The tables of all codes. An entry has the length of the code in its lowest 8 bits, and the symbol above. For longer codes, it has the number of
    // all bits instead, and the place of the second table relative to the first one.
    private PooledBuffer<int> _tables;
    private int _tableLength;
    private UnsafeList<Group> _groups = new();

    private readonly byte[] _lengths = new byte[GreenCount + MaxCacheSize];
    private readonly ushort[] _symbols = new ushort[GreenCount + MaxCacheSize];

    /// <summary>Gets all tables. The codes tell their places in it.</summary>
    public Span<int> Tables => _tables.Span;

    private static ReadOnlySpan<byte> LengthOrder => [17, 18, 0, 1, 2, 3, 4, 5, 16, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];

    /// <summary>Where the first table of a code is, and which of the next bits select its entry.</summary>
    public readonly record struct Code(int Start, int Mask);

    /// <summary>The codes for the pixels of one part of an image.</summary>
    public struct Group
    {
        public Code Green;
        public Code Red;
        public Code Blue;
        public Code Alpha;
        public Code Distance;

        /// <summary>Whether red, blue and alpha are always the same, so that they need no bits.</summary>
        public bool HasConstantColor;

        /// <summary>The constant alpha, and also red and blue when <see cref="HasConstantColor"/> is true. Other bytes are zero.</summary>
        public uint ConstantChannels;
    }

    public ref readonly Group GetGroup(int index) => ref _groups[index];

    /// <summary>Decodes a symbol. The reader has at least 15 bits, or all that there are.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Read(ref Vp8LBitReader reader, ref int tables, Code code)
    {
        ref var table = ref Unsafe.Add(ref tables, code.Start);
        var entry = Unsafe.Add(ref table, reader.Bits & (uint)code.Mask);
        var length = entry & 0xFF;
        if (length > FirstBits)
        {
            reader.Skip(FirstBits);
            entry = Unsafe.Add(ref table, (entry >> 8) + (int)(reader.Bits & ((1u << (length - FirstBits)) - 1)));
            length = entry & 0xFF;
        }
        reader.Skip(length);
        return entry >> 8;
    }

    /// <summary>Reads groups of codes, and forgets those from before.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="data">The data of the image.</param>
    /// <param name="count">The number of groups.</param>
    /// <param name="usedGroups">Tells which groups are used. The others are only read, because a file can have many. Empty if all are used.</param>
    /// <param name="cacheSize">The number of colors in the cache.</param>
    /// <param name="maxMemory">The number of bytes that the groups and their tables can need, also while the tables grow.</param>
    /// <returns><c>false</c> if the data ends before.</returns>
    /// <exception cref="BitmapDecodeException">A code is damaged, or the tables need too much memory.</exception>
    public bool TryRead(ref Vp8LBitReader reader, ReadOnlySpan<byte> data, int count, ReadOnlySpan<bool> usedGroups, int cacheSize, long maxMemory)
    {
        _groups.Clear();
        _tableLength = 0;
        maxMemory -= count * (long)Unsafe.SizeOf<Group>();
        if (maxMemory < 0)
        {
            throw TooMuchMemory();
        }
        for (var i = 0; i < count; i++)
        {
            var isUsed = usedGroups.IsEmpty || usedGroups[i];
            var group = default(Group);
            if (!TryReadCode(ref reader, data, GreenCount + cacheSize, isUsed, maxMemory, out group.Green)
                || !TryReadCode(ref reader, data, ComponentCount, isUsed, maxMemory, out group.Red)
                || !TryReadCode(ref reader, data, ComponentCount, isUsed, maxMemory, out group.Blue)
                || !TryReadCode(ref reader, data, ComponentCount, isUsed, maxMemory, out group.Alpha)
                || !TryReadCode(ref reader, data, DistanceCount, isUsed, maxMemory, out group.Distance))
            {
                return false;
            }
            if (isUsed && group.Alpha.Mask == 0)
            {
                // In a photo the alpha often needs no bits even when every pixel has a different color.
                var tables = _tables.Span;
                group.ConstantChannels = (uint)(tables[group.Alpha.Start] >> 8) << 24;
                if ((group.Red.Mask | group.Blue.Mask) == 0)
                {
                    group.HasConstantColor = true;
                    group.ConstantChannels |= (uint)(tables[group.Red.Start] >> 8) << 16 | (uint)(tables[group.Blue.Start] >> 8);
                }
            }
            _groups.Add(group);
        }
        return true;
    }

    public void Dispose() => _tables.Dispose();

    private static BitmapDecodeException Damaged() => WebPHeader.Damaged("Its pixels have a wrong prefix code.");

    private static BitmapDecodeException TooMuchMemory()
        => new(BitmapDecodeError.LimitExceeded, $"The prefix codes of the WebP file need more memory than {nameof(BitmapDecodeOptions)}.{nameof(BitmapDecodeOptions.MaxBytes)} allows.");

    // A code is wrong if the data has it. Behind the end of the data are only zeros, which can look like one.
    private static bool Fail(in Vp8LBitReader reader) => reader.IsExhausted ? false : throw Damaged();

    private bool TryReadCode(ref Vp8LBitReader reader, ReadOnlySpan<byte> data, int symbolCount, bool isUsed, long maxMemory, out Code code)
    {
        code = default;
        var lengths = _lengths.AsSpan(0, symbolCount);
        lengths.Clear();
        if (reader.Read(data, 1) != 0)
        {
            // One or two symbols. There are only 40 distances, but such a code can name more. As in browsers, these are left out.
            var hasTwo = reader.Read(data, 1) != 0;
            var first = reader.Read(data, reader.Read(data, 1) != 0 ? 8 : 1);
            var second = hasTwo ? reader.Read(data, 8) : first;
            foreach (var symbol in (ReadOnlySpan<int>)[first, second])
            {
                if (symbol < symbolCount)
                {
                    lengths[symbol] = 1;
                }
            }
        }
        else if (!TryReadLengths(ref reader, data, lengths, maxMemory))
        {
            return false;
        }
        if (reader.IsExhausted)
        {
            return false;
        }
        return CreateTables(lengths, isUsed, maxMemory, out code) ? true : throw Damaged();
    }

    // The lengths of the codes have a code themselves.
    private bool TryReadLengths(ref Vp8LBitReader reader, ReadOnlySpan<byte> data, Span<byte> lengths, long maxMemory)
    {
        Span<byte> lengthLengths = stackalloc byte[LengthOrder.Length];
        lengthLengths.Clear();
        var count = 4 + reader.Read(data, 4);
        for (var i = 0; i < count; i++)
        {
            lengthLengths[LengthOrder[i]] = (byte)reader.Read(data, 3);
        }

        var tableLength = _tableLength;
        if (reader.IsExhausted || !CreateTables(lengthLengths, isUsed: true, maxMemory, out var code))
        {
            return Fail(reader);
        }

        // The number of symbols of this code, if not all lengths follow
        var rest = lengths.Length;
        if (reader.Read(data, 1) != 0)
        {
            rest = 2 + reader.Read(data, 2 + 2 * reader.Read(data, 3));
            if (rest > lengths.Length)
            {
                return Fail(reader);
            }
        }

        byte previous = 8;
        ref var tables = ref _tables.Span[0];
        for (var i = 0; i < lengths.Length && rest > 0; rest--)
        {
            reader.Fill(data);
            var symbol = Read(ref reader, ref tables, code);
            if (reader.IsExhausted)
            {
                return false;
            }
            if (symbol < 16)
            {
                lengths[i++] = (byte)symbol;
                previous = symbol != 0 ? (byte)symbol : previous;
                continue;
            }
            var (repeatCount, length) = symbol switch
            {
                16 => (3 + reader.Take(2), previous),
                17 => (3 + reader.Take(3), (byte)0),
                _ => (11 + reader.Take(7), (byte)0),
            };
            if (repeatCount > lengths.Length - i)
            {
                return Fail(reader);
            }
            lengths.Slice(i, repeatCount).Fill(length);
            i += repeatCount;
        }

        // Its table is not needed any more.
        _tableLength = tableLength;
        return true;
    }

    // Returns false if the lengths are not those of a complete code. A single symbol needs no bits, whatever its length is.
    private bool CreateTables(ReadOnlySpan<byte> lengths, bool isUsed, long maxMemory, out Code code)
    {
        code = default;
        Span<int> counts = stackalloc int[MaxLength + 1];
        counts.Clear();
        foreach (var length in lengths)
        {
            counts[length]++;
        }
        var symbolCount = lengths.Length - counts[0];
        counts[0] = 0;
        if (symbolCount == 0)
        {
            return false;
        }
        if (symbolCount == 1)
        {
            if (isUsed)
            {
                code = new(_tableLength, 0);
                GetTable(1, maxMemory)[0] = lengths.IndexOfAnyExcept((byte)0) << 8;
            }
            return true;
        }

        var openCount = 1;
        var maxLength = 0;
        for (var length = 1; length <= MaxLength; length++)
        {
            openCount = openCount * 2 - counts[length];
            if (openCount < 0)
            {
                return false;
            }
            maxLength = counts[length] > 0 ? length : maxLength;
        }
        if (openCount != 0 || !isUsed)
        {
            return openCount == 0;
        }

        // The symbols in the order of their codes
        Span<int> positions = stackalloc int[MaxLength + 2];
        positions[1] = 0;
        for (var length = 1; length <= MaxLength; length++)
        {
            positions[length + 1] = positions[length] + counts[length];
        }
        for (var symbol = 0; symbol < lengths.Length; symbol++)
        {
            if (lengths[symbol] != 0)
            {
                _symbols[positions[lengths[symbol]]++] = (ushort)symbol;
            }
        }

        var firstBits = Math.Min(FirstBits, maxLength);
        code = new(_tableLength, (1 << firstBits) - 1);
        var table = GetTable(1 << firstBits, maxMemory);
        var (value, index) = (0u, 0);
        for (var length = 1; length <= firstBits; length++, value <<= 1)
        {
            for (var i = counts[length]; i > 0; i--)
            {
                Fill(table, Reverse(value++, length), length, _symbols[index++] << 8 | length);
            }
        }

        var place = -1;
        Span<int> second = default;
        for (var length = firstBits + 1; length <= maxLength; length++, value <<= 1)
        {
            for (; counts[length] > 0; counts[length]--)
            {
                var bits = Reverse(value++, length);
                if ((bits & code.Mask) != place)
                {
                    // The next table is so large that all codes fit which begin with the same bits.
                    place = bits & code.Mask;
                    var secondBits = length - FirstBits;
                    for (var free = 1 << secondBits; secondBits + FirstBits < maxLength; secondBits++)
                    {
                        free -= counts[secondBits + FirstBits];
                        if (free <= 0)
                        {
                            break;
                        }
                        free <<= 1;
                    }
                    var start = _tableLength;
                    second = GetTable(1 << secondBits, maxMemory);
                    _tables.Span[code.Start + place] = (start - code.Start) << 8 | (FirstBits + secondBits);
                }
                Fill(second, bits >> FirstBits, length - FirstBits, _symbols[index++] << 8 | (length - FirstBits));
            }
        }
        return true;

        static void Fill(Span<int> table, int start, int length, int entry)
        {
            for (var i = start; i < table.Length; i += 1 << length)
            {
                table[i] = entry;
            }
        }

        static int Reverse(uint value, int length)
        {
            value = (value & 0x5555) << 1 | value >> 1 & 0x5555;
            value = (value & 0x3333) << 2 | value >> 2 & 0x3333;
            value = (value & 0x0F0F) << 4 | value >> 4 & 0x0F0F;
            value = (value & 0x00FF) << 8 | value >> 8;
            return (int)(value >> (16 - length));
        }
    }

    // Gets the next entries. The memory grows with the file, so a small one cannot ask for much.
    private Span<int> GetTable(int length, long maxMemory)
    {
        // The sum always fits. The first table of a code has 256 entries at most. The second ones have one for each symbol if all their symbols need the same
        // number of bits. At most 6 of them mix numbers, and these have up to 128 entries. So the 5 codes of a group, with 3,136 symbols, have less than
        // 8,300 entries, and the 65,536 groups that an image can have less than 544 million.
        var end = _tableLength + length;

        // While they are copied, the old tables and the new ones are there. So only half of the memory can be used. This does not depend on the length of
        // the array, because the pool can give a longer one.
        if (end * 2L * sizeof(int) > maxMemory || end > PooledBuffer<int>.MaxLength)
        {
            throw TooMuchMemory();
        }
        if (end > _tables.Length)
        {
            var maxLength = Math.Min(maxMemory / sizeof(int) - _tables.Length, PooledBuffer<int>.MaxLength);
            var larger = new PooledBuffer<int>((int)Math.Max(end, Math.Min(Math.Max(1024, end * 2L), maxLength)));
            _tables.Span[.._tableLength].CopyTo(larger.Span);
            _tables.Dispose();
            _tables = larger;
        }
        var table = _tables.Span.Slice(_tableLength, length);
        _tableLength = end;
        return table;
    }
}
