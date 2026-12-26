// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>Finds the word boundaries of UAX #29.</summary>
internal static class WordBreaker
{
    /// <summary>Adds <see cref="TextBoundaries.Word"/> to each place where a word, or what is between two words, starts or ends.</summary>
    /// <param name="text">The properties of the text.</param>
    /// <param name="boundaries">One value more than <paramref name="text"/>: one before each unit, and one for the end.</param>
    public static void Find(ReadOnlySpan<CharacterProperties> text, Span<TextBoundaries> boundaries)
    {
        if (text.IsEmpty)
        {
            return;
        }

        // The class of the character just before, and those of the last two characters that rule WB4 does not skip.
        var previous = WordBreakClass.Newline; // There is a boundary at the start (WB1), as there is after a new line.
        var before = WordBreakClass.Other;
        var beforeBefore = WordBreakClass.Other;
        var isOddIndicator = false;
        for (var i = 0; i < text.Length; i++)
        {
            var properties = text[i];
            if (properties.IsTrailingUnit)
            {
                continue;
            }

            var after = properties.WordBreak;
            bool isBoundary;
            if (IsNewLine(previous) || IsNewLine(after)) // WB3 to WB3b
            {
                isBoundary = !(previous == WordBreakClass.CR && after == WordBreakClass.LF);
            }
            else if (IsSkipped(after)) // WB4
            {
                previous = after;
                continue;
            }
            else
            {
                isBoundary = !(previous == WordBreakClass.ZWJ && properties.IsExtendedPictographic // WB3c
                    || previous == WordBreakClass.WSegSpace && after == WordBreakClass.WSegSpace // WB3d
                    || isOddIndicator && after == WordBreakClass.RegionalIndicator // WB15, WB16
                    || IsInsideWord(beforeBefore, before, after, text[(i + 1)..]));
            }

            if (isBoundary)
            {
                boundaries[i] |= TextBoundaries.Word;
            }
            isOddIndicator = after == WordBreakClass.RegionalIndicator && !isOddIndicator;
            beforeBefore = before;
            before = after;
            previous = after;
        }
        boundaries[text.Length] |= TextBoundaries.Word; // WB2
    }

    // WB5 to WB13b
    private static bool IsInsideWord(WordBreakClass beforeBefore, WordBreakClass before, WordBreakClass after, ReadOnlySpan<CharacterProperties> next)
    {
        switch (after)
        {
            case WordBreakClass.ALetter or WordBreakClass.HebrewLetter:
                return IsLetter(before) // WB5
                    || before is WordBreakClass.Numeric or WordBreakClass.ExtendNumLet // WB10, WB13b
                    || IsLetter(beforeBefore) && IsInsideLetters(before) // WB7
                    || after == WordBreakClass.HebrewLetter && before == WordBreakClass.DoubleQuote && beforeBefore == WordBreakClass.HebrewLetter; // WB7c

            case WordBreakClass.Numeric:
                return before is WordBreakClass.Numeric or WordBreakClass.ExtendNumLet || IsLetter(before) // WB8, WB13b, WB9
                    || beforeBefore == WordBreakClass.Numeric && IsInsideNumber(before); // WB11

            case WordBreakClass.Katakana:
                return before is WordBreakClass.Katakana or WordBreakClass.ExtendNumLet; // WB13, WB13b

            case WordBreakClass.ExtendNumLet:
                return before is WordBreakClass.Numeric or WordBreakClass.Katakana or WordBreakClass.ExtendNumLet || IsLetter(before); // WB13a

            case WordBreakClass.DoubleQuote:
                return before == WordBreakClass.HebrewLetter && GetNext(next) == WordBreakClass.HebrewLetter; // WB7b

            case WordBreakClass.SingleQuote when before == WordBreakClass.HebrewLetter: // WB7a
                return true;

            case WordBreakClass.MidLetter or WordBreakClass.MidNum or WordBreakClass.MidNumLet or WordBreakClass.SingleQuote:
                return IsLetter(before) && IsInsideLetters(after) && IsLetter(GetNext(next)) // WB6
                    || before == WordBreakClass.Numeric && IsInsideNumber(after) && GetNext(next) == WordBreakClass.Numeric; // WB12

            default:
                return false; // WB999
        }
    }

    /// <summary>Tests whether there is always a boundary before and after a character, except inside of <c>\r\n</c>.</summary>
    public static bool IsNewLine(WordBreakClass value) => value is WordBreakClass.Newline or WordBreakClass.CR or WordBreakClass.LF;

    private static bool IsSkipped(WordBreakClass value) => value is WordBreakClass.Extend or WordBreakClass.Format or WordBreakClass.ZWJ;

    private static bool IsLetter(WordBreakClass value) => value is WordBreakClass.ALetter or WordBreakClass.HebrewLetter;

    private static bool IsInsideLetters(WordBreakClass value) => value is WordBreakClass.MidLetter or WordBreakClass.MidNumLet or WordBreakClass.SingleQuote;

    private static bool IsInsideNumber(WordBreakClass value) => value is WordBreakClass.MidNum or WordBreakClass.MidNumLet or WordBreakClass.SingleQuote;

    private static WordBreakClass GetNext(ReadOnlySpan<CharacterProperties> text)
    {
        foreach (var properties in text)
        {
            if (!properties.IsTrailingUnit && !IsSkipped(properties.WordBreak))
            {
                return properties.WordBreak;
            }
        }
        return WordBreakClass.Other;
    }
}
