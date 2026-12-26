// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>The characters that the rules of CSS Text for <c>line-break</c> name, beside those of a whole <see cref="LineBreakClass"/>.</summary>
internal enum LineBreakGroup : byte
{
    /// <summary>All others.</summary>
    None,

    /// <summary>Small kana and the sign that makes a vowel longer: the class <c>CJ</c> of UAX #14, which is <see cref="LineBreakClass.NS"/> here.</summary>
    SmallKana,

    /// <summary>Marks that repeat the character before them, such as U+3005.</summary>
    IterationMark,

    /// <summary>Punctuation in the middle of a wide cell, such as U+30FB.</summary>
    CenteredPunctuation,

    /// <summary>U+301C and U+30A0.</summary>
    EastAsianHyphen,

    /// <summary>U+2010 and U+2013.</summary>
    Hyphen,

    /// <summary>The characters of <see cref="LineBreakClass.PR"/> and <see cref="LineBreakClass.PO"/> with an <c>East_Asian_Width</c> of <c>A</c>, <c>F</c>
    /// or <c>W</c>.</summary>
    WideAffix,

    /// <summary>The exclamation mark, the slash and the vertical line of ASCII: browsers do not break between them and a letter.</summary>
    KeepsLetter,
}
