// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>The place of something in a line that is not text, such as an image. See <see cref="TextLayoutBuilder.AppendInlineBox"/>.</summary>
/// <param name="Index">The place in the text. The box is one character there, <c>U+FFFC</c>.</param>
/// <param name="Bounds">The place in the layout.</param>
public readonly record struct InlineBox(int Index, RectF64 Bounds);
