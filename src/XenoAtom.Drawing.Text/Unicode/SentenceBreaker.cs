// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>Finds the sentences of UAX #29.</summary>
internal static class SentenceBreaker
{
    /// <summary>What is before a place: the end of a sentence, with what can still belong to it.</summary>
    private enum State
    {
        /// <summary>The inside of a sentence.</summary>
        None,

        /// <summary><c>SATerm</c></summary>
        Terminator,

        /// <summary><c>SATerm Close+</c></summary>
        Closed,

        /// <summary><c>SATerm Close* Sp+</c></summary>
        Spaced,
    }

    /// <summary>Adds <see cref="TextBoundaries.Sentence"/> to each place where a sentence starts or ends.</summary>
    /// <param name="text">The properties of the text.</param>
    /// <param name="boundaries">One value more than <paramref name="text"/>: one before each unit, and one for the end.</param>
    public static void Find(ReadOnlySpan<CharacterProperties> text, Span<TextBoundaries> boundaries)
    {
        if (text.IsEmpty)
        {
            return;
        }

        var state = State.None;
        var isPeriod = false;
        var isPeriodAfterLetter = false;
        var before = SentenceBreakClass.Sep; // There is a boundary at the start (SB1), as there is after a new line.
        var decisive = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i].IsTrailingUnit)
            {
                continue;
            }

            var after = text[i].SentenceBreak;
            if (IsNewLine(before))
            {
                if (!(before == SentenceBreakClass.CR && after == SentenceBreakClass.LF)) // SB3, SB4
                {
                    boundaries[i] |= TextBoundaries.Sentence;
                }
            }
            else if (after is SentenceBreakClass.Extend or SentenceBreakClass.Format) // SB5
            {
                continue;
            }
            else if (state != State.None)
            {
                var isSameSentence = after switch
                {
                    SentenceBreakClass.SContinue or SentenceBreakClass.ATerm or SentenceBreakClass.STerm => true, // SB8a
                    SentenceBreakClass.Sp or SentenceBreakClass.Sep or SentenceBreakClass.CR or SentenceBreakClass.LF => true, // SB9, SB10
                    SentenceBreakClass.Close when state != State.Spaced => true, // SB9
                    SentenceBreakClass.Numeric when state == State.Terminator && isPeriod => true, // SB6
                    SentenceBreakClass.Upper when state == State.Terminator && isPeriod && isPeriodAfterLetter => true, // SB7
                    _ => isPeriod && IsLowerNext(text, i, ref decisive), // SB8
                };
                if (!isSameSentence)
                {
                    boundaries[i] |= TextBoundaries.Sentence; // SB11
                }
            }

            switch (after)
            {
                case SentenceBreakClass.ATerm or SentenceBreakClass.STerm:
                    state = State.Terminator;
                    isPeriod = after == SentenceBreakClass.ATerm;
                    isPeriodAfterLetter = before is SentenceBreakClass.Upper or SentenceBreakClass.Lower;
                    break;
                case SentenceBreakClass.Close when state is State.Terminator or State.Closed:
                    state = State.Closed;
                    break;
                case SentenceBreakClass.Sp when state != State.None:
                    state = State.Spaced;
                    break;
                default:
                    state = State.None;
                    break;
            }
            before = after;
        }
        boundaries[text.Length] |= TextBoundaries.Sentence; // SB2
    }

    /// <summary>Tests whether the next character that says something about the sentence is a lowercase letter.</summary>
    /// <param name="text">The properties of the text.</param>
    /// <param name="start">Where the search starts.</param>
    /// <param name="decisive">Where the last search ended, so that no part of the text is searched twice.</param>
    private static bool IsLowerNext(ReadOnlySpan<CharacterProperties> text, int start, ref int decisive)
    {
        decisive = Math.Max(decisive, start);
        for (; decisive < text.Length; decisive++)
        {
            if (!text[decisive].IsTrailingUnit
                && text[decisive].SentenceBreak is var value
                && (value is SentenceBreakClass.OLetter or SentenceBreakClass.Upper or SentenceBreakClass.Lower or SentenceBreakClass.ATerm or SentenceBreakClass.STerm
                    || IsNewLine(value)))
            {
                return value == SentenceBreakClass.Lower;
            }
        }
        return false;
    }

    private static bool IsNewLine(SentenceBreakClass value) => value is SentenceBreakClass.Sep or SentenceBreakClass.CR or SentenceBreakClass.LF;
}
