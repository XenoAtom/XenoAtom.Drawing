// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Numerics;

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>The characters that a font has, or several fonts together: one bit for each. Groups of 256 characters without any take no memory.</summary>
internal sealed class FontCoverage
{
    /// <summary>The number of words that <see cref="Create"/> gives to its caller: one bit for each code point.</summary>
    private const int WordCount = 0x110000 / 64;

    private readonly ulong[] _groups; // One bit for each group that has a character
    private readonly ushort[] _starts; // For each word of _groups, how many groups are before it
    private readonly ulong[] _characters; // Four words for each group

    private FontCoverage(ReadOnlySpan<ulong> characters)
    {
        var length = characters.LastIndexOfAnyExcept(0UL) + 1;
        _groups = new ulong[(length + 255) / 256];
        _starts = new ushort[_groups.Length];
        var count = 0;
        for (var group = 0; group * 4 < length; group++)
        {
            if ((group & 63) == 0)
            {
                _starts[group >> 6] = (ushort)count;
            }
            if (characters.Slice(group * 4, 4).ContainsAnyExcept(0UL))
            {
                _groups[group >> 6] |= 1UL << group;
                count++;
            }
        }

        _characters = new ulong[4 * count];
        var place = 0;
        for (var group = 0; group * 4 < length; group++)
        {
            if ((_groups[group >> 6] >> group & 1) != 0)
            {
                characters.Slice(group * 4, 4).CopyTo(_characters.AsSpan(place));
                place += 4;
            }
        }
    }

    /// <summary>Creates the coverage of what a callback adds.</summary>
    /// <param name="state">What the callback gets.</param>
    /// <param name="add">Sets the bit of each character, with <see cref="AddRange"/> or <see cref="AddTo"/>.</param>
    public static FontCoverage Create<T>(T state, Action<T, ulong[]> add)
    {
        var characters = ArrayPool<ulong>.Shared.Rent(WordCount);
        characters.AsSpan(0, WordCount).Clear();
        add(state, characters);
        var coverage = new FontCoverage(characters.AsSpan(0, WordCount));
        ArrayPool<ulong>.Shared.Return(characters);
        return coverage;
    }

    /// <summary>Sets the bits of some characters. What is not a code point is left out.</summary>
    public static void AddRange(Span<ulong> characters, uint first, uint last)
    {
        last = Math.Min(last, 0x10FFFF);
        for (var word = first >> 6; first <= last; first = ++word << 6)
        {
            var end = Math.Min(last, word << 6 | 63);
            characters[(int)word] |= ulong.MaxValue >> (int)(63 - (end - first)) << (int)(first & 63);
        }
    }

    /// <summary>Sets the bits of all characters that this font has.</summary>
    public void AddTo(Span<ulong> characters)
    {
        var place = 0;
        for (var word = 0; word < _groups.Length; word++)
        {
            for (var groups = _groups[word]; groups != 0; groups &= groups - 1)
            {
                var group = word * 64 + BitOperations.TrailingZeroCount(groups);
                for (var i = 0; i < 4; i++)
                {
                    characters[group * 4 + i] |= _characters[place++];
                }
            }
        }
    }

    /// <summary>Tests whether the font has a character.</summary>
    /// <param name="codePoint">The character, from 0 to 0x10FFFF.</param>
    public bool Contains(int codePoint)
    {
        var group = codePoint >> 8;
        if (group >> 6 >= _groups.Length)
        {
            return false;
        }
        var groups = _groups[group >> 6];
        var bit = 1UL << group;
        if ((groups & bit) == 0)
        {
            return false;
        }
        var place = _starts[group >> 6] + BitOperations.PopCount(groups & (bit - 1));
        return (_characters[place * 4 + (codePoint >> 6 & 3)] >> codePoint & 1) != 0;
    }

    /// <summary>Tests whether the font has all characters of a list.</summary>
    public bool ContainsAll(ReadOnlySpan<int> codePoints)
    {
        foreach (var codePoint in codePoints)
        {
            if (!Contains(codePoint))
            {
                return false;
            }
        }
        return true;
    }
}
