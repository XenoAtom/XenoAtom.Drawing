// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>The property <c>Line_Break</c>, with the names of UAX #14, after rule LB1.</summary>
/// <remarks>
/// The generator of the tables does what LB1 says for <c>AI</c>, <c>CJ</c>, <c>SG</c> and <c>XX</c>, so these do not exist here. It also splits the
/// classes where a rule asks for another property too, so that the rules need no second lookup.
/// </remarks>
internal enum LineBreakClass : byte
{
    /// <summary>Ordinary letters and symbols.</summary>
    AL,

    /// <summary>As <see cref="AL"/>, but not assigned yet and reserved for emoji (<c>Extended_Pictographic</c>), which rule LB30b names.</summary>
    ALPictographic,

    /// <summary>Hebrew letters.</summary>
    HL,

    /// <summary>Letters of a script that needs a dictionary, such as Thai. LB1 makes AL of them.</summary>
    SA,

    /// <summary>As <see cref="SA"/>, but a vowel that is written before its consonant (<c>Logical_Order_Exception</c>).</summary>
    SAPrevowel,

    /// <summary>Digits.</summary>
    NU,

    /// <summary>Space.</summary>
    SP,

    /// <summary>Combining marks, also those of <see cref="SA"/>.</summary>
    CM,

    /// <summary>Zero width joiner.</summary>
    ZWJ,

    /// <summary>Mandatory break.</summary>
    BK,

    /// <summary>Carriage return.</summary>
    CR,

    /// <summary>Line feed.</summary>
    LF,

    /// <summary>Next line.</summary>
    NL,

    /// <summary>Zero width space.</summary>
    ZW,

    /// <summary>Word joiner.</summary>
    WJ,

    /// <summary>Glue, such as the no-break space.</summary>
    GL,

    /// <summary>Opening punctuation.</summary>
    OP,

    /// <summary>Closing punctuation.</summary>
    CL,

    /// <summary>Closing parenthesis.</summary>
    CP,

    /// <summary>Exclamation and interrogation.</summary>
    EX,

    /// <summary>Symbols that allow a break after, such as the slash.</summary>
    SY,

    /// <summary>Infix numeric separator, such as the comma.</summary>
    IS,

    /// <summary>Quotation marks that are neither in <see cref="QUInitial"/> nor in <see cref="QUFinal"/>.</summary>
    QU,

    /// <summary>Quotation marks with the general category <c>Pi</c>.</summary>
    QUInitial,

    /// <summary>Quotation marks with the general category <c>Pf</c>.</summary>
    QUFinal,

    /// <summary>Nonstarters, such as small kana.</summary>
    NS,

    /// <summary>Break opportunity before and after, such as the em dash.</summary>
    B2,

    /// <summary>Break after.</summary>
    BA,

    /// <summary>Break before.</summary>
    BB,

    /// <summary>Hyphen-minus.</summary>
    HY,

    /// <summary>Other hyphens.</summary>
    HH,

    /// <summary>Contingent break: an object inside of the text.</summary>
    CB,

    /// <summary>Inseparable, such as leaders.</summary>
    IN,

    /// <summary>Prefix of a number, such as a currency.</summary>
    PR,

    /// <summary>Postfix of a number, such as the percent sign.</summary>
    PO,

    /// <summary>Ideographs.</summary>
    ID,

    /// <summary>Base of an emoji. Also ideographs that are not assigned yet and reserved for emoji: only rule LB30b tells <see cref="EB"/> and
    /// <see cref="ID"/> apart, and it treats these as <see cref="EB"/>.</summary>
    EB,

    /// <summary>Emoji modifier.</summary>
    EM,

    /// <summary>Regional indicator: half of a flag.</summary>
    RI,

    /// <summary>Hangul syllable of two parts.</summary>
    H2,

    /// <summary>Hangul syllable of three parts.</summary>
    H3,

    /// <summary>Leading Hangul consonant.</summary>
    JL,

    /// <summary>Hangul vowel.</summary>
    JV,

    /// <summary>Trailing Hangul consonant.</summary>
    JT,

    /// <summary>Aksara: a consonant of a Brahmic script.</summary>
    AK,

    /// <summary>Aksara prebase.</summary>
    AP,

    /// <summary>Aksara start.</summary>
    AS,

    /// <summary>Virama final.</summary>
    VF,

    /// <summary>Virama.</summary>
    VI,

    /// <summary>The dotted circle, U+25CC, which rule LB28a names.</summary>
    DottedCircle,
}
