// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>Lines that belong to a text.</summary>
[Flags]
public enum TextDecorations
{
    /// <summary>No line.</summary>
    None = 0,

    /// <summary>A line below the text.</summary>
    Underline = 1,

    /// <summary>A line through the text.</summary>
    Strikethrough = 2,
}
