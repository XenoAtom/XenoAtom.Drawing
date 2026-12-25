// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>The property <c>Word_Break</c> of UAX #29.</summary>
internal enum WordBreakClass : byte
{
    /// <summary>All others.</summary>
    Other,

    /// <summary>Carriage return.</summary>
    CR,

    /// <summary>Line feed.</summary>
    LF,

    /// <summary>Other characters that end a line.</summary>
    Newline,

    /// <summary>Marks.</summary>
    Extend,

    /// <summary>Zero width joiner.</summary>
    ZWJ,

    /// <summary>Invisible formatting characters.</summary>
    Format,

    /// <summary>Half of a flag.</summary>
    RegionalIndicator,

    /// <summary>Katakana.</summary>
    Katakana,

    /// <summary>Hebrew letters.</summary>
    HebrewLetter,

    /// <summary>All other letters.</summary>
    ALetter,

    /// <summary>Apostrophe.</summary>
    SingleQuote,

    /// <summary>Quotation mark.</summary>
    DoubleQuote,

    /// <summary>Punctuation inside of words and numbers.</summary>
    MidNumLet,

    /// <summary>Punctuation inside of words.</summary>
    MidLetter,

    /// <summary>Punctuation inside of numbers.</summary>
    MidNum,

    /// <summary>Digits.</summary>
    Numeric,

    /// <summary>Connectors, such as the underscore.</summary>
    ExtendNumLet,

    /// <summary>Spaces between words.</summary>
    WSegSpace,
}
