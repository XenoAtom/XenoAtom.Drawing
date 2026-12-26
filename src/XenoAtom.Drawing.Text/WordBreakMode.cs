// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>Whether a line can end inside of a word, as <c>word-break</c> of CSS has it.</summary>
public enum WordBreakMode
{
    /// <summary>As usual for each script: between two ideographs or two syllables of Hangul, but not between two Latin letters.</summary>
    Normal,

    /// <summary>
    /// Between all letters and digits, as if they were ideographs. The rules for punctuation stay. Small kana are letters, so a line can start with them
    /// too, also with <see cref="LineBreakStrictness.Strict"/>.
    /// </summary>
    BreakAll,

    /// <summary>
    /// Not between two letters, also not between two ideographs or two syllables of Hangul. Words of a script without spaces, such as Thai, are still
    /// words.
    /// </summary>
    KeepAll,
}
