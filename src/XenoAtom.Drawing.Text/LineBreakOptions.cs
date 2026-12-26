// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>Where lines and words can end. The default has the rules of Unicode, as a <see cref="TextLayout"/>.</summary>
public readonly record struct LineBreakOptions
{
    /// <summary>Gets how strict the rules are.</summary>
    public LineBreakStrictness Strictness { get; init; }

    /// <summary>Gets whether a line can end inside of a word.</summary>
    public WordBreakMode WordBreak { get; init; }

    /// <summary>
    /// Gets the language as a BCP 47 tag, such as <c>ja</c>, or <see langword="null"/>. It decides whether the rules for Chinese and Japanese apply, and
    /// <see cref="Segmenter"/> gets it.
    /// </summary>
    public string? Language { get; init; }

    /// <summary>
    /// Gets what knows the words of a script without spaces, such as Thai. It also decides about <see cref="TextBoundaries.Word"/>. Without it, a line
    /// can end between any two characters of such a script, but not after a vowel that is written before its consonant.
    /// </summary>
    public IWordSegmenter? Segmenter { get; init; }
}
