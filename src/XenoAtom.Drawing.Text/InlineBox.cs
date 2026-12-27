// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>The place of something in a line that is not text, such as an image. See <see cref="TextLayoutBuilder.AppendInlineBox"/>.</summary>
public readonly record struct InlineBox
{
    internal InlineBox(int index, RectF64 bounds) => (Index, Bounds) = (index, bounds);

    /// <summary>Gets the place in the text. The box is one character there, <c>U+FFFC</c>.</summary>
    public int Index { get; }

    /// <summary>Gets the place in the layout.</summary>
    public RectF64 Bounds { get; }
}
