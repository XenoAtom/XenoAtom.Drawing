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
public readonly record struct TextPosition(int Index)
{
    /// <summary>
    /// Gets whether the caret stands beside the character before the place. By default, it is <see langword="false"/>: the caret stands beside the
    /// character after it.
    /// </summary>
    public bool IsAfterPrevious { get; init; }
}
