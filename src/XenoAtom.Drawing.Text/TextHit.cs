// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>What a layout has at a point.</summary>
/// <param name="Position">The nearest place for a caret, also for a point outside of the text.</param>
/// <param name="Character">What a reader takes for one character at the point, or the nearest one in the line. It is empty in a line without characters.</param>
/// <param name="IsInside">Whether the point is on the character, and not beside, above or below the text.</param>
public readonly record struct TextHit(TextPosition Position, TextRange Character, bool IsInside);
