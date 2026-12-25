// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What a <see cref="GlyphSource"/> has to show for a glyph.</summary>
public enum GlyphKind
{
    /// <summary>Nothing. A space is such a glyph, and one that the font does not have.</summary>
    Empty,

    /// <summary>An outline, which is filled with the paint of the text.</summary>
    Outline,

    /// <summary>A painting with colors of its own, such as an emoji.</summary>
    Painting,
}
