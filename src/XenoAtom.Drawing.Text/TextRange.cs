// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>A piece of a text, in UTF-16 units as in <see cref="string"/>.</summary>
/// <param name="Start">The place of the first unit.</param>
/// <param name="End">The place after the last unit.</param>
public readonly record struct TextRange(int Start, int End)
{
    /// <summary>Gets the number of units. It is negative when the end is before the start.</summary>
    public int Length => End - Start;

    /// <summary>Tests whether a place is in the piece.</summary>
    /// <param name="index">The place of a unit.</param>
    /// <returns><see langword="true"/> from the start up to the end, without the end.</returns>
    public bool Contains(int index) => index >= Start && index < End;
}
