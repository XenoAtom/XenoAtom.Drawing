// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>The property <c>Vertical_Orientation</c> of UAX #50: how a character stands in a vertical line.</summary>
internal enum VerticalOrientation : byte
{
    /// <summary>Rotated by 90 degrees clockwise, such as Latin letters.</summary>
    R,

    /// <summary>Upright, such as ideographs.</summary>
    U,

    /// <summary>With another glyph, or else upright, such as small kana.</summary>
    Tu,

    /// <summary>With another glyph, or else rotated, such as brackets.</summary>
    Tr,
}
