// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Words;

/// <summary>
/// A step from one letter of a word to the next one, in the graph of a list. The steps that can follow the same letters stand beside each other. The program
/// eng/words compiles this file too.
/// </summary>
internal readonly struct WordEdge(byte label, bool isWordEnd, bool isLast, int offset)
{
    public const char FirstThaiLetter = '\u0E00';
    public const char FirstLaoLetter = '\u0E80';
    public const char FirstKhmerLetter = '\u1780';
    public const char FirstBurmeseLetter = '\u1000';

    /// <summary>The label of a character that is in no word.</summary>
    public const byte NoLabel = 0xFD;

    private const int LetterCount = 0xA0; // Of the largest block, the Burmese one

    // The label, two flags, and the offset in the highest 22 bits.
    private readonly uint _bits = label | (isWordEnd ? 1u << 8 : 0) | (isLast ? 1u << 9 : 0) | (uint)offset << 10;

    /// <summary>Gets the letter, see <see cref="GetLabel"/>.</summary>
    public byte Label => (byte)_bits;

    /// <summary>Tests whether the letters up to this one are a word. A longer one can go on behind it.</summary>
    public bool IsWordEnd => (_bits & 1 << 8) != 0;

    /// <summary>Tests for the last of the steps beside each other.</summary>
    public bool IsLast => (_bits & 1 << 9) != 0;

    /// <summary>Gets how far the first step for the next letter is behind this one, or 0 if no word goes on.</summary>
    public int Offset => (int)_bits >> 10;

    /// <summary>Gets the number of a letter: its place in the block of its script. Some words also have a character that joins letters or not.</summary>
    public static byte GetLabel(char letter, char firstLetter) => letter switch
    {
        '\u200C' => 0xFE,
        '\u200D' => 0xFF,
        _ => (uint)(letter - firstLetter) < LetterCount ? (byte)(letter - firstLetter) : NoLabel,
    };
}
