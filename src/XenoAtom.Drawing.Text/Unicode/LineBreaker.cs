// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using static XenoAtom.Drawing.Text.Unicode.LineBreakClass;

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>Finds where a line may or must end, with the rules of UAX #14.</summary>
internal ref struct LineBreaker
{
    // The start and the end of the text, which some rules name.
    private const LineBreakClass Edge = (LineBreakClass)byte.MaxValue;

    // Shorter pieces are not worth the way in and out of the loop for plain text.
    private const int ShortestPlainText = 5;

    /// <summary>A character with the marks that follow it, which rule LB9 makes one.</summary>
    private readonly struct Unit(int start, LineBreakClass original, bool isEastAsian, bool endsWithJoiner)
    {
        public readonly int Start = start;

        /// <summary>The class before LB1 made <see cref="AL"/> of it.</summary>
        public readonly LineBreakClass Original = original;

        public readonly LineBreakClass Class = original is SA or SAPrevowel or ALPictographic or DottedCircle ? AL : original;

        public readonly bool IsEastAsian = isEastAsian;

        public readonly bool EndsWithJoiner = endsWithJoiner;

        public bool IsQuotation => Class is QU or QUInitial or QUFinal;

        public bool IsLetter => Class is AL or HL;

        public bool IsIdeograph => Class is ID or EB or EM;

        public bool IsHangul => Class is JL or JV or JT or H2 or H3;

        /// <summary>Gets whether this is <c>AK | [◌] | AS</c> of rule LB28a.</summary>
        public bool IsAksara => Original is AK or AS or DottedCircle;

        public bool NeedsDictionary => Original is SA or SAPrevowel;
    }

    /// <summary>Where the text before a place is in the sequence <c>NU (SY | IS)* (CL | CP)?</c> of rule LB25.</summary>
    private enum Number
    {
        None,
        Open,
        Closed,
    }

    private readonly ReadOnlySpan<CharacterProperties> _text;
    private int _position;

    // The units around the place to decide: it is between _before and _after.
    private Unit _beforeBefore;
    private Unit _before;
    private Unit _after;
    private Unit _next;
    private Unit _nextNext;

    // The last class that is not a space, and what rules keep in mind about the text before the place.
    private LineBreakClass _beforeSpaces;
    private bool _isAfterInitialQuotation;
    private bool _isOddIndicator;
    private Number _number;

    private LineBreaker(ReadOnlySpan<CharacterProperties> text)
    {
        _text = text;
        var edge = new Unit(-1, Edge, isEastAsian: false, endsWithJoiner: false);
        _beforeBefore = edge;
        _before = edge;
        _beforeSpaces = Edge;
        _after = ReadUnit();
        _next = ReadUnit();
        _nextNext = ReadUnit();
    }

    /// <summary>Adds <see cref="TextBoundaries.Line"/> and <see cref="TextBoundaries.MandatoryLine"/> to the places where a line may or must end.</summary>
    /// <param name="text">The properties of the text.</param>
    /// <param name="boundaries">One value more than <paramref name="text"/>: one before each unit, and one for the end. The clusters are already in it.</param>
    /// <param name="breakBetweenClusters">
    /// Whether a line may end between any two clusters of Thai, Lao, Khmer, Burmese and other scripts without spaces, but not after a vowel that is
    /// written before its consonant. Otherwise, their letters stay together until a space, as LB1 has it for programs without a dictionary.
    /// </param>
    public static void Find(ReadOnlySpan<CharacterProperties> text, Span<TextBoundaries> boundaries, bool breakBetweenClusters)
    {
        if (text.IsEmpty)
        {
            return;
        }

        var breaker = new LineBreaker(text);
        breaker.MoveNext(); // LB2: no break at the start
        var plainEnd = 0;
        while (breaker._after.Class != Edge)
        {
            if (breaker._before.Start >= plainEnd)
            {
                plainEnd = FindInPlainText(text, boundaries, breaker._before.Start);
                if (plainEnd - breaker._before.Start >= ShortestPlainText)
                {
                    breaker.JumpTo(plainEnd - 1);
                }
                plainEnd++; // No plain text starts at what ended this one.
            }

            var start = breaker._after.Start;
            if (breakBetweenClusters && breaker._before.NeedsDictionary && breaker._after.NeedsDictionary)
            {
                if (breaker._before.Original != SAPrevowel && !breaker._before.EndsWithJoiner && (boundaries[start] & TextBoundaries.Character) != 0)
                {
                    boundaries[start] |= TextBoundaries.Line;
                }
            }
            else
            {
                boundaries[start] |= breaker.GetBreak();
            }
            breaker.MoveNext();
        }
        boundaries[text.Length] |= TextBoundaries.Line | TextBoundaries.MandatoryLine; // LB3
    }

    /// <summary>Finds the places in plain text, which most text is: letters, ideographs, spaces, commas and periods.</summary>
    /// <remarks>
    /// It starts with a letter or an ideograph, so nothing before it matters. Then only these rules are about it: LB7 and LB15d (no break before a
    /// space, a comma or a period), LB18 (a break after spaces), LB28 and LB29 (no break before a letter that is after another one, a comma or a
    /// period) and LB31 (a break everywhere else). Only the place before its last character can depend on what follows (LB15c).
    /// </remarks>
    /// <param name="text">The properties of the text.</param>
    /// <param name="boundaries">Gets <see cref="TextBoundaries.Line"/> where a line may end after <paramref name="start"/>.</param>
    /// <param name="start">The start of a character.</param>
    /// <returns>The end of the plain text, which is <paramref name="start"/> if there is none.</returns>
    private static int FindInPlainText(ReadOnlySpan<CharacterProperties> text, Span<TextBoundaries> boundaries, int start)
    {
        boundaries = boundaries[..text.Length];
        var before = text[start].LineBreak;
        if (before is not (AL or HL or ID))
        {
            return start;
        }

        var i = start + 1;
        for (; i < text.Length; i++)
        {
            var after = text[i].LineBreak;
            if (after is not (AL or HL or ID or SP or IS) || text[i].IsTrailingUnit)
            {
                break;
            }
            if (after is ID || after is AL or HL && before is ID or SP)
            {
                boundaries[i] |= TextBoundaries.Line;
            }
            before = after;
        }
        return i;
    }

    /// <summary>
    /// Goes to a place in the plain text that starts at <see cref="_before"/>, with at least two characters between them. What the rules keep in mind
    /// about the text before stays as it is: a letter, an ideograph, a comma or a period changes nothing in it.
    /// </summary>
    private void JumpTo(int position)
    {
        _position = position - 2;
        _beforeBefore = ReadUnit();
        _before = ReadUnit();
        _after = ReadUnit();
        _next = ReadUnit();
        _nextNext = ReadUnit();
    }

    private Unit ReadUnit()
    {
        if (_position == _text.Length)
        {
            return new Unit(_position, Edge, isEastAsian: false, endsWithJoiner: false);
        }

        var start = _position++;
        var properties = _text[start];
        var original = properties.LineBreak;
        var isEastAsian = properties.IsEastAsian;
        var endsWithJoiner = original == ZWJ;
        if (original is BK or CR or LF or NL or SP or ZW)
        {
            return new Unit(start, original, isEastAsian, endsWithJoiner);
        }
        if (original is CM or ZWJ) // LB10
        {
            original = AL;
            isEastAsian = false;
        }

        // LB9
        for (; _position < _text.Length; _position++)
        {
            properties = _text[_position];
            if (properties.IsTrailingUnit)
            {
                continue;
            }
            if (properties.LineBreak is not (CM or ZWJ))
            {
                break;
            }
            endsWithJoiner = properties.LineBreak == ZWJ;
        }
        return new Unit(start, original, isEastAsian, endsWithJoiner);
    }

    private void MoveNext()
    {
        var passed = _after.Class;
        if (passed != SP)
        {
            _isAfterInitialQuotation = passed == QUInitial
                && _before.Class is Edge or BK or CR or LF or NL or OP or QU or QUInitial or QUFinal or GL or SP or ZW;
            _beforeSpaces = passed;
        }
        _isOddIndicator = passed == RI && !_isOddIndicator;
        _number = passed switch
        {
            NU => Number.Open,
            SY or IS when _number == Number.Open => Number.Open,
            CL or CP when _number == Number.Open => Number.Closed,
            _ => Number.None,
        };

        _beforeBefore = _before;
        _before = _after;
        _after = _next;
        _next = _nextNext;
        _nextNext = ReadUnit();
    }

    // The rules in their order: the first one that applies decides.
    private readonly TextBoundaries GetBreak()
    {
        const TextBoundaries NoBreak = TextBoundaries.None;
        const TextBoundaries Break = TextBoundaries.Line;
        const TextBoundaries MustBreak = TextBoundaries.Line | TextBoundaries.MandatoryLine;

        var before = _before.Class;
        var after = _after.Class;

        // Most places are between two letters. No rule before LB28 allows a break there.
        if (before == AL && after == AL)
        {
            return NoBreak;
        }

        // LB4, LB5
        if (before is BK or CR or LF or NL)
        {
            return before == CR && after == LF ? NoBreak : MustBreak;
        }

        // LB6, LB7
        if (after is BK or CR or LF or NL or SP or ZW)
        {
            return NoBreak;
        }

        // LB8
        if (_beforeSpaces == ZW)
        {
            return Break;
        }

        if (_before.EndsWithJoiner // LB8a
            || before == WJ || after == WJ // LB11
            || before == GL // LB12
            || after == GL && before is not (SP or HY or HH) // LB12a
            || after is CL or CP or EX or SY // LB13
            || _beforeSpaces == OP // LB14
            || _isAfterInitialQuotation // LB15a
            || after == QUFinal && (_next.IsQuotation || _next.Class is Edge or SP or GL or WJ or CL or CP or EX or IS or SY or BK or CR or LF or NL or ZW)) // LB15b
        {
            return NoBreak;
        }

        // LB15c, LB15d
        if (after == IS)
        {
            return before == SP && _next.Class == NU ? Break : NoBreak;
        }

        if (_beforeSpaces is CL or CP && after == NS // LB16
            || _beforeSpaces == B2 && after == B2) // LB17
        {
            return NoBreak;
        }

        // LB18
        if (before == SP)
        {
            return Break;
        }

        if (after is QU or QUFinal || before is QU or QUInitial // LB19
            || _after.IsQuotation && (!_before.IsEastAsian || !_next.IsEastAsian) // LB19a
            || _before.IsQuotation && (!_after.IsEastAsian || !_beforeBefore.IsEastAsian)) // LB19a
        {
            return NoBreak;
        }

        // LB20
        if (before == CB || after == CB)
        {
            return Break;
        }

        return before is HY or HH && _after.IsLetter && _beforeBefore.Class is Edge or BK or CR or LF or NL or SP or ZW or CB or GL // LB20a
            || after is BA or HH or HY or NS || before == BB // LB21
            || _beforeBefore.Class == HL && before is HY or HH && after != HL // LB21a
            || before == SY && after == HL // LB21b
            || after == IN // LB22
            || _before.IsLetter && after == NU || before == NU && _after.IsLetter // LB23
            || before == PR && _after.IsIdeograph || _before.IsIdeograph && after == PO // LB23a
            || before is PR or PO && _after.IsLetter || _before.IsLetter && after is PR or PO // LB24
            || IsInsideNumber() // LB25
            || before == JL && after is JL or JV or H2 or H3 // LB26
            || before is JV or H2 && after is JV or JT // LB26
            || before is JT or H3 && after == JT // LB26
            || _before.IsHangul && after == PO || before == PR && _after.IsHangul // LB27
            || _before.IsLetter && _after.IsLetter // LB28
            || before == AP && _after.IsAksara // LB28a
            || _before.IsAksara && after is VF or VI // LB28a
            || _beforeBefore.IsAksara && before == VI && _after.Original is AK or DottedCircle // LB28a
            || _before.IsAksara && _after.IsAksara && _next.Class == VF // LB28a
            || before == IS && _after.IsLetter // LB29
            || (_before.IsLetter || before == NU) && after == OP && !_after.IsEastAsian // LB30
            || before == CP && !_before.IsEastAsian && (_after.IsLetter || after == NU) // LB30
            || _isOddIndicator && after == RI // LB30a
            || _before.Original is EB or ALPictographic && after == EM // LB30b
            ? NoBreak
            : Break; // LB31
    }

    private readonly bool IsInsideNumber()
    {
        var before = _before.Class;
        return _after.Class switch
        {
            PO or PR => _number != Number.None,
            NU => _number == Number.Open || before is PO or PR or HY or IS,
            OP => before is PO or PR && (_next.Class == NU || _next.Class == IS && _nextNext.Class == NU),
            _ => false,
        };
    }
}
