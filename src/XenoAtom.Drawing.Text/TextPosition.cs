// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>A place between two characters of a text, where a caret can stand.</summary>
/// <remarks>
/// One place in the text can be two places on the screen: the end of a line and the start of the next one, or where the direction changes.
/// <see cref="IsAfterPrevious"/> chooses between them.
/// </remarks>
/// <param name="Index">The number of UTF-16 units before the place.</param>
/// <param name="IsAfterPrevious">
/// <see langword="true"/> for a caret beside the character before the place, <see langword="false"/> for one beside the character after it.
/// </param>
public readonly record struct TextPosition(int Index, bool IsAfterPrevious)
{
    /// <summary>Creates a position beside the character after the place.</summary>
    /// <param name="index">The number of UTF-16 units before the place.</param>
    public TextPosition(int index)
        : this(index, false)
    {
    }
}
