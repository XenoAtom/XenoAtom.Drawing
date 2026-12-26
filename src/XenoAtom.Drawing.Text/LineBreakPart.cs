// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>A part of a text with options of its own, such as an element with another <c>word-break</c>.</summary>
/// <remarks>
/// Each character follows the options of its part. At the border of two parts, a line can end if one of them has
/// <see cref="LineBreakStrictness.Anywhere"/>, and two letters stay together if both have <see cref="WordBreakMode.KeepAll"/>.
/// </remarks>
/// <param name="Range">The part of the text.</param>
/// <param name="Options">Its options.</param>
public readonly record struct LineBreakPart(TextRange Range, LineBreakOptions Options);
