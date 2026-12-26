// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>The property <c>Sentence_Break</c> of UAX #29.</summary>
internal enum SentenceBreakClass : byte
{
    /// <summary>All others.</summary>
    Other,

    /// <summary>Carriage return.</summary>
    CR,

    /// <summary>Line feed.</summary>
    LF,

    /// <summary>Other characters that end a paragraph.</summary>
    Sep,

    /// <summary>Marks.</summary>
    Extend,

    /// <summary>Invisible formatting characters.</summary>
    Format,

    /// <summary>Spaces.</summary>
    Sp,

    /// <summary>Lowercase letters.</summary>
    Lower,

    /// <summary>Uppercase letters.</summary>
    Upper,

    /// <summary>Letters of scripts without case.</summary>
    OLetter,

    /// <summary>Digits.</summary>
    Numeric,

    /// <summary>The period, which can also stand after a short form or in a number.</summary>
    ATerm,

    /// <summary>Punctuation inside of a sentence.</summary>
    SContinue,

    /// <summary>Punctuation that ends a sentence.</summary>
    STerm,

    /// <summary>What closes, such as quotation marks and brackets, and what opens.</summary>
    Close,
}
