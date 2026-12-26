// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.WebFonts;

/// <summary>One font of a file.</summary>
/// <param name="Version">The first four bytes of the font, which say what kind it is.</param>
/// <param name="Tables">The numbers of its tables among those of the file, in the order of their tags.</param>
internal readonly record struct FontContent(uint Version, int[] Tables)
{
    /// <summary>The first four bytes of a file with several fonts.</summary>
    public const uint Collection = 0x74746366; // ttcf

    /// <summary>Creates a font from its tables in any order.</summary>
    /// <param name="version">The first four bytes of the font.</param>
    /// <param name="numbers">The numbers of the tables. They become the ones of the font, and are sorted.</param>
    /// <param name="tables">All tables of the file.</param>
    /// <exception cref="InvalidDataException">The font has no table, two with the same tag, or is of a kind that cannot be used.</exception>
    public static FontContent Create(uint version, int[] numbers, ReadOnlySpan<FontTable> tables)
    {
        // Only a single font. Each other version, such as the one of a collection, would let the content of the file count as something else.
        if (version is not (0x00010000 or 0x4F54544F or 0x74727565 or 0x74797031)) // TrueType, OTTO, true and typ1
        {
            throw new InvalidDataException("The font is neither of the format TrueType nor OpenType.");
        }
        if (numbers.Length == 0)
        {
            throw new InvalidDataException("The font has no tables.");
        }

        var tags = new uint[numbers.Length];
        for (var i = 0; i < numbers.Length; i++)
        {
            tags[i] = tables[numbers[i]].Tag;
        }
        Array.Sort(tags, numbers);
        for (var i = 1; i < tags.Length; i++)
        {
            if (tags[i] == tags[i - 1])
            {
                throw new InvalidDataException("The font has a table twice.");
            }
        }
        return new FontContent(version, numbers);
    }

    /// <summary>Finds a table by its tag.</summary>
    /// <returns>Its number among the tables of the file, or -1.</returns>
    public int Find(uint tag, ReadOnlySpan<FontTable> tables)
    {
        foreach (var number in Tables)
        {
            if (tables[number].Tag == tag)
            {
                return number;
            }
        }
        return -1;
    }
}
