// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>What is at a place of a text: before a UTF-16 unit, or at the end. See <see cref="TextAnalysis"/>.</summary>
[Flags]
public enum TextBoundaries : byte
{
    /// <summary>The place is inside of a character.</summary>
    None = 0,

    /// <summary>Between two characters as a reader sees them, such as a letter with its accents or a whole emoji. A caret can stand here.</summary>
    Character = 1,

    /// <summary>Between two words, or between a word and the spaces or the punctuation around it.</summary>
    Word = 2,

    /// <summary>A line may end here. The spaces before this place belong to the line, and take no room in it.</summary>
    Line = 4,

    /// <summary>A line must end here. <see cref="Line"/> is set too.</summary>
    MandatoryLine = 8,

    /// <summary>Between two sentences. The spaces after a sentence belong to it.</summary>
    Sentence = 16,
}
