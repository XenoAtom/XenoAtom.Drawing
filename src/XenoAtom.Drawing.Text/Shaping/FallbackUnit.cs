// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>What must have one font: one character with its marks, or the letters of a word when they can join.</summary>
internal static class FallbackUnit
{
    /// <summary>Finds the end of the unit that starts at a place.</summary>
    /// <param name="properties">The properties of the text.</param>
    /// <param name="boundaries">Where its characters start.</param>
    /// <param name="start">The place, where a character starts.</param>
    /// <param name="end">The end of the search.</param>
    public static int GetEnd(ReadOnlySpan<CharacterProperties> properties, ReadOnlySpan<TextBoundaries> boundaries, int start, int end)
    {
        var next = GetCharacterEnd(boundaries, start, end);
        var script = properties[start].Script;
        if (properties[start].IsLetter && TextShaper.CanJoin(script))
        {
            // The line that makes an Arabic word longer is a letter for several scripts.
            while (next < end && properties[next].IsLetter
                && (properties[next].Script == script || properties[next].Script == UnicodeScript.Common && properties[next].Joining == JoiningKind.Joins))
            {
                next = GetCharacterEnd(boundaries, next, end);
            }
        }
        return next;
    }

    /// <summary>Finds the first private character. Each font has another picture for it, so only the font that somebody chose is right.</summary>
    /// <returns>Its place, or -1.</returns>
    public static int FindPrivateUse(ReadOnlySpan<char> text)
    {
        var place = text.IndexOfAnyInRange('\uE000', '\uF8FF');
        var before = place < 0 ? text : text[..place];

        // These are the first halves of all pairs for the planes 15 and 16, which have nothing else. Half of a pair alone is only a damaged text.
        for (var start = 0; before[start..].IndexOfAnyInRange('\uDB80', '\uDBFF') is >= 0 and var offset; start += offset + 1)
        {
            var other = start + offset;
            if (other + 1 < before.Length && char.IsLowSurrogate(before[other + 1]))
            {
                return other;
            }
        }
        return place;
    }

    private static int GetCharacterEnd(ReadOnlySpan<TextBoundaries> boundaries, int start, int end)
    {
        do
        {
            start++;
        }
        while (start < end && (boundaries[start] & TextBoundaries.Character) == 0);
        return start;
    }
}
