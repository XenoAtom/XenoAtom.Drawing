// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>Finds the words of languages that are written without spaces between them, such as Thai.</summary>
/// <remarks>Several threads can use one at the same time.</remarks>
public interface IWordSegmenter
{
    /// <summary>Finds where the words of a text start.</summary>
    /// <param name="text">Letters of one script with their marks, and nothing else: no spaces and no punctuation.</param>
    /// <param name="script">The script.</param>
    /// <param name="language">The language as a BCP 47 tag, or <see langword="null"/> if it is not known.</param>
    /// <param name="isWordStart">
    /// Receives one value for each UTF-16 unit of <paramref name="text"/>: <see langword="true"/> where a word starts, and <see langword="false"/>
    /// elsewhere. When the method returns <see langword="true"/>, every value for <paramref name="text"/> is set and what comes after it stays as it
    /// was. The first one does not matter, and neither does one inside of a character.
    /// </param>
    /// <returns>
    /// <see langword="false"/> if the words of this script or language are not known. Then the content of <paramref name="isWordStart"/> is undefined,
    /// and a line can end between any two characters, as without a segmenter.
    /// </returns>
    bool TryFindWords(ReadOnlySpan<char> text, UnicodeScript script, string? language, Span<bool> isWordStart);
}
