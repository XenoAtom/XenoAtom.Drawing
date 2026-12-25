// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>Where the lines of a text stand between the left and the right side.</summary>
public enum TextAlignment
{
    /// <summary>On the side where the paragraph starts: left, or right for a paragraph from right to left.</summary>
    Start,

    /// <summary>On the side where the paragraph ends.</summary>
    End,

    /// <summary>On the left side.</summary>
    Left,

    /// <summary>On the right side.</summary>
    Right,

    /// <summary>In the middle.</summary>
    Center,

    /// <summary>On both sides, with wider spaces. The last line of a paragraph, and a line without spaces, stand at the start.</summary>
    Justify,
}
