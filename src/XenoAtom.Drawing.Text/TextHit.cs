// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>What a layout has at a point.</summary>
public readonly record struct TextHit
{
    internal TextHit(TextPosition position, TextRange character, bool isInside)
        => (Position, Character, IsInside) = (position, character, isInside);

    /// <summary>Gets the nearest place for a caret, also for a point outside of the text.</summary>
    public TextPosition Position { get; }

    /// <summary>Gets what a reader takes for one character at the point, or the nearest one in the line. It is empty in a line without characters.</summary>
    public TextRange Character { get; }

    /// <summary>Gets whether the point is on the character, and not beside, above or below the text.</summary>
    public bool IsInside { get; }
}
