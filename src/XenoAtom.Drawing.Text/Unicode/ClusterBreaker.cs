// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>Finds the extended grapheme clusters of UAX #29: what a reader takes for one character.</summary>
internal static class ClusterBreaker
{
    /// <summary>Where the text before a place is in the sequence of rule GB11.</summary>
    private enum EmojiSequence
    {
        None,
        Emoji,
        Joined,
    }

    /// <summary>Adds <see cref="TextBoundaries.Character"/> to each place where a cluster starts or ends.</summary>
    /// <param name="text">The properties of the text.</param>
    /// <param name="boundaries">One value more than <paramref name="text"/>: one before each unit, and one for the end.</param>
    public static void Find(ReadOnlySpan<CharacterProperties> text, Span<TextBoundaries> boundaries)
    {
        if (text.IsEmpty)
        {
            return;
        }

        var before = GraphemeBreakClass.Control; // There is a boundary at the start (GB1), as there is after a control character.
        var isConjunct = false;
        var emoji = EmojiSequence.None;
        var isOddIndicator = false;
        for (var i = 0; i < text.Length; i++)
        {
            var properties = text[i];
            if (properties.IsPlainCluster && before == GraphemeBreakClass.Other)
            {
                // Most characters are like this. Nothing before them matters to what follows.
                boundaries[i] |= TextBoundaries.Character; // GB999
                isConjunct = false;
                emoji = EmojiSequence.None;
                isOddIndicator = false;
                continue;
            }
            if (properties.IsTrailingUnit)
            {
                continue;
            }

            var after = properties.GraphemeBreak;
            var conjunctBreak = properties.IndicConjunctBreak;
            var isEmoji = properties.IsExtendedPictographic;

            var isJoined = isConjunct && conjunctBreak == IndicConjunctBreak.Consonant // GB9c
                || emoji == EmojiSequence.Joined && isEmoji // GB11
                || isOddIndicator && after == GraphemeBreakClass.RegionalIndicator; // GB12, GB13
            if (IsBoundary(before, after, isJoined))
            {
                boundaries[i] |= TextBoundaries.Character;
            }

            isConjunct = conjunctBreak == IndicConjunctBreak.Linker || isConjunct && conjunctBreak == IndicConjunctBreak.Extend;
            emoji = isEmoji ? EmojiSequence.Emoji
                : emoji == EmojiSequence.Emoji && after == GraphemeBreakClass.Extend ? EmojiSequence.Emoji
                : emoji == EmojiSequence.Emoji && after == GraphemeBreakClass.ZWJ ? EmojiSequence.Joined
                : EmojiSequence.None;
            isOddIndicator = after == GraphemeBreakClass.RegionalIndicator && !isOddIndicator;
            before = after;
        }
        boundaries[text.Length] |= TextBoundaries.Character; // GB2
    }

    private static bool IsBoundary(GraphemeBreakClass before, GraphemeBreakClass after, bool isJoined)
    {
        // GB3 to GB5
        if (before == GraphemeBreakClass.CR && after == GraphemeBreakClass.LF)
        {
            return false;
        }
        if (before is GraphemeBreakClass.Control or GraphemeBreakClass.CR or GraphemeBreakClass.LF
            || after is GraphemeBreakClass.Control or GraphemeBreakClass.CR or GraphemeBreakClass.LF)
        {
            return true;
        }

        return !(isJoined
            || after is GraphemeBreakClass.Extend or GraphemeBreakClass.ZWJ or GraphemeBreakClass.SpacingMark // GB9, GB9a
            || before switch
            {
                GraphemeBreakClass.L => after is GraphemeBreakClass.L or GraphemeBreakClass.V or GraphemeBreakClass.LV or GraphemeBreakClass.LVT, // GB6
                GraphemeBreakClass.LV or GraphemeBreakClass.V => after is GraphemeBreakClass.V or GraphemeBreakClass.T, // GB7
                GraphemeBreakClass.LVT or GraphemeBreakClass.T => after == GraphemeBreakClass.T, // GB8
                GraphemeBreakClass.Prepend => true, // GB9b
                _ => false, // GB999
            });
    }
}
