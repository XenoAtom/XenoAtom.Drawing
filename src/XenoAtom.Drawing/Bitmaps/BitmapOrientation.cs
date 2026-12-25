// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How the stored pixels have to be turned to show an image upright. The numbers are those of EXIF.</summary>
/// <remarks>A camera stores the pixels as its sensor has them, and writes down how it was held.</remarks>
public enum BitmapOrientation
{
    /// <summary>The stored pixels are upright.</summary>
    Normal = 1,

    /// <summary>Left and right are exchanged.</summary>
    MirrorHorizontal = 2,

    /// <summary>Turn the stored pixels by 180°.</summary>
    Rotate180 = 3,

    /// <summary>Top and bottom are exchanged.</summary>
    MirrorVertical = 4,

    /// <summary>Rows and columns are exchanged: the first stored row is the left column.</summary>
    Transpose = 5,

    /// <summary>Turn the stored pixels by 90° clockwise: the first stored row is the right column.</summary>
    Rotate90 = 6,

    /// <summary>Rows and columns are exchanged, from the other corner: the first stored row is the right column, from bottom to top.</summary>
    Transverse = 7,

    /// <summary>Turn the stored pixels by 270° clockwise: the first stored row is the left column, from bottom to top.</summary>
    Rotate270 = 8,
}
